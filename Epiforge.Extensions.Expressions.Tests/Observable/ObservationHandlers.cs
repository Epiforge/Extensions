namespace Epiforge.Extensions.Expressions.Tests.Observable;

/// <summary>
/// Holds the handlers of an observation's change events to what a multicast delegate does with them: a handler added or removed is taken as its invocation list, removing one removes the last run of handlers equal to that list, and the handlers are called in the order they were added, however many there are at the time
/// </summary>
[TestClass]
public class ObservationHandlers
{
    static THandler Combination<THandler>(THandler[] singles, Random random)
        where THandler : Delegate
    {
        var combined = singles[random.Next(singles.Length)];
        for (var more = random.Next(3); more > 0; --more)
            combined = (THandler)Delegate.Combine(combined, singles[random.Next(singles.Length)]);
        return combined;
    }

    static ExpressionObserver Create(bool useDirectSubscription) =>
        new(new ExpressionObserverOptions { UseObservationAcceleration = useDirectSubscription });

    static THandler Removal<THandler>(THandler? kept, THandler[] singles, Random random)
        where THandler : Delegate
    {
        if (kept is null || random.Next(2) == 0)
            return Combination(singles, random);
        var list = kept.GetInvocationList();
        var start = random.Next(list.Length);
        var run = (THandler)list[start];
        for (int i = 1, length = Math.Min(1 + random.Next(2), list.Length - start); i < length; ++i)
            run = (THandler)Delegate.Combine(run, list[start + i]);
        return run;
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void HandlersAreKeptAndCalledAsAMulticastDelegateKeepsAndCallsThem(bool useDirectSubscription)
    {
        var log = new SubscriptionLog();
        var subject = new Recorded(log) { Rank = 1 };
        var observer = Create(useDirectSubscription);
        var called = new List<int>();
        var changed = new PropertyChangedEventHandler[4];
        var changing = new PropertyChangingEventHandler[4];
        for (var i = 0; i < changed.Length; ++i)
        {
            var id = i;
            changed[i] = (sender, e) => called.Add(id);
            changing[i] = (sender, e) => called.Add(-1 - id);
        }
        PropertyChangedEventHandler? expectedChanged = null;
        PropertyChangingEventHandler? expectedChanging = null;
        var random = new Random(20261209);
        var lone = 0;
        var several = 0;
        using (var observation = observer.Observe(s => s.Rank * 2, subject))
            for (var step = 0; step < 4000; ++step)
            {
                if (random.Next(3) < (expectedChanged?.GetInvocationList().Length ?? 0))
                {
                    var removed = Removal(expectedChanged, changed, random);
                    observation.PropertyChanged -= removed;
                    expectedChanged -= removed;
                }
                else
                {
                    var added = Combination(changed, random);
                    observation.PropertyChanged += added;
                    expectedChanged += added;
                }
                if (random.Next(3) < (expectedChanging?.GetInvocationList().Length ?? 0))
                {
                    var removed = Removal(expectedChanging, changing, random);
                    observation.PropertyChanging -= removed;
                    expectedChanging -= removed;
                }
                else
                {
                    var added = Combination(changing, random);
                    observation.PropertyChanging += added;
                    expectedChanging += added;
                }
                var kept = expectedChanged?.GetInvocationList().Length ?? 0;
                if (kept == 1)
                    ++lone;
                else if (kept > 1)
                    ++several;
                called.Clear();
                subject.Rank = step + 2;
                var actual = called.ToArray();
                called.Clear();
                expectedChanging?.Invoke(observation, new PropertyChangingEventArgs(nameof(observation.Evaluation)));
                expectedChanged?.Invoke(observation, new PropertyChangedEventArgs(nameof(observation.Evaluation)));
                CollectionAssert.AreEqual(called, actual, $"step {step}: expected {string.Join(",", called)}, actual {string.Join(",", actual)}");
            }
        Assert.IsTrue(lone > 100 && several > 100, $"the steps did not keep one handler and several often enough to tell: {lone} and {several}");
        Assert.AreEqual(0, log.Outstanding);
    }
}
