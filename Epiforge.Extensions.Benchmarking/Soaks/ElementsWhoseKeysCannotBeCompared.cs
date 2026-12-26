namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

public partial class ElementsWhoseKeysCannotBeCompared
{
    /// <summary>
    /// Yields what is shown without which of the pairs whose keys clash it is, since that depends on the order in which they came to
    /// </summary>
    static string WithoutWhichClashes(string shown, string view) =>
        view == "select of keys which clash" ? string.Join(", ", shown.Split(", ").Where(part => part.StartsWith('['))) : shown;

    [Soak]
    [DynamicData(nameof(Views))]
    public void AtRestAViewIsRightOrShowsTheFaultWhereTwoThreadsChangeElementsAndTheDictionary(string view, bool observesElementsDirectly)
    {
        var faults = 0;
        for (var seed = 0; seed < 30; ++seed)
        {
            var comparer = new Touchy();
            var source = CreateSource(comparer);
            var (observer, _) = Observer(observesElementsDirectly);
            using var query = observer.ObserveReadOnlyDictionary(source);
            using var observed = views[view](query);
            var items = source.Values.ToList();
            using var start = new Barrier(2);
            using var isDictionaryAtRest = new ManualResetEventSlim();
            var elements = new Thread(() =>
            {
                var random = new Random(seed);
                start.SignalAndWait();
                for (var step = 0; step < 80; ++step)
                {
                    if (step == 40)
                    {
                        isDictionaryAtRest.Wait(TimeSpan.FromMinutes(1));
                        comparer.UntilItThrowsOnce = -1;
                    }
                    if (random.Next(6) == 0)
                        comparer.UntilItThrowsOnce = random.Next(12);
                    items[random.Next(items.Count)].Score = random.Next(-4, 12);
                }
                if (seed != 0)
                    return;
                comparer.UntilItThrowsOnce = -1;
                items[1].Score = -4;
                comparer.IsThrowing = true;
                items[1].Score = 20;
                comparer.IsThrowing = false;
            });
            elements.Start();
            start.SignalAndWait();
            for (var step = 0; step < 10; ++step)
            {
                source.Add($"e{step}", new(step - 5));
                if (step % 3 == 2)
                    source.Remove($"e{step - 1}");
            }
            isDictionaryAtRest.Set();
            Assert.IsTrue(elements.Join(TimeSpan.FromMinutes(1)));
            comparer.UntilItThrowsOnce = -1;
            string ShownAnew() =>
                WithoutWhichClashes(ShowAnew(source, view, observesElementsDirectly).Shown, view);
            SpinWait.SpinUntil(() => query.OperationFault is not null || ShownAnew() == WithoutWhichClashes(Show(observed).Shown, view), TimeSpan.FromSeconds(5));
            var actual = Show(observed);
            if (query.OperationFault is not null)
            {
                Assert.IsNotNull(actual.Fault, $"{seed}");
                ++faults;
            }
            else
                Assert.AreEqual(WithoutWhichClashes(ShowAnew(source, view, observesElementsDirectly).Shown, view), WithoutWhichClashes(actual.Shown, view), $"{seed}");
            source.Add("f", new(3));
            Assert.IsNull(query.OperationFault, $"{seed}");
            Assert.AreEqual(WithoutWhichClashes(ShowAnew(source, view, observesElementsDirectly).Shown, view), WithoutWhichClashes(Show(observed).Shown, view), $"{seed}");
        }
        Assert.IsTrue(faults > 0);
    }
}
