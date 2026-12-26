namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

public partial class SharedChangeHolds
{
    [Soak]
    [DataRow(true, 20)]
    [DataRow(false, 20)]
    [DataRow(true, 70)]
    [DataRow(false, 70)]
    public void SharedFlipsOnOneThreadAndChangesOfPlacesOnAnotherLoseNothing(bool observesElementsDirectly, int count)
    {
        var shared = new ElementChangeClaims.Claimed(-4);
        var elements = Enumerable.Range(0, count).Select(i => new Paced($"e{i}", i)).ToArray();
        var source = new ObservableRangeCollection<Paced>(elements);
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        using var query = sourceQuery.ObserveWhere(paced => paced.Rank > shared.Rank);
        ElementObservation.AssertObserves(query, observesElementsDirectly);
        var random = new Random(count);
        using var start = new Barrier(2);
        for (var round = 0; round < 1000; ++round)
        {
            var element = elements[random.Next(count)];
            var rank = random.Next(2) == 0 ? -10 : count + 10;
            var delay = random.NextDouble() * count;
            var flipping = Task.Run(() =>
            {
                start.SignalAndWait(patience);
                shared.Rank = shared.Rank < 0 ? count : -4;
            });
            var changing = Task.Run(() =>
            {
                start.SignalAndWait(patience);
                var waited = System.Diagnostics.Stopwatch.StartNew();
                while (waited.Elapsed.Ticks / 10.0 < delay)
                    Thread.SpinWait(4);
                element.Rank = rank;
            });
            Assert.IsTrue(Task.WaitAll([flipping, changing], patience), $"the threads of round {round} did not end");
            AssertHoldsWhatItsSourceDoes(source, query, shared);
        }
    }

    [Soak]
    [DataRow(true)]
    [DataRow(false)]
    public void SharedChangesOnTwoThreadsAtOnceLoseNothing(bool observesElementsDirectly)
    {
        var shared = new ElementChangeClaims.Claimed(-4);
        var elements = Enumerable.Range(0, 70).Select(i => new Paced($"e{i}", i)).ToArray();
        var source = new ObservableRangeCollection<Paced>(elements);
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        using var query = sourceQuery.ObserveWhere(paced => paced.Rank > shared.Rank);
        ElementObservation.AssertObserves(query, observesElementsDirectly);
        var random = new Random(70);
        using var start = new Barrier(2);
        for (var round = 0; round < 500; ++round)
        {
            var first = random.Next(-10, 80);
            var second = random.Next(-10, 80);
            var delay = random.NextDouble() * 40;
            var one = Task.Run(() =>
            {
                start.SignalAndWait(patience);
                shared.Rank = first;
            });
            var other = Task.Run(() =>
            {
                start.SignalAndWait(patience);
                var waited = System.Diagnostics.Stopwatch.StartNew();
                while (waited.Elapsed.Ticks / 10.0 < delay)
                    Thread.SpinWait(4);
                shared.Rank = second;
            });
            Assert.IsTrue(Task.WaitAll([one, other], patience), $"the threads of round {round} did not end");
            AssertHoldsWhatItsSourceDoes(source, query, shared);
        }
    }
}
