namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

public partial class OrderingObservedDirectly
{
    static readonly TimeSpan patience = TimeSpan.FromSeconds(10);

    const int rounds = 200;

    static IObservableCollectionQuery<ElementChangeClaims.Claimed> OrderedByPartner(IObservableCollectionQuery<ElementChangeClaims.Claimed> sourceQuery) =>
        sourceQuery.ObserveOrderBy(claimed => claimed.Rank - claimed.Partner!.Rank);

    static void AssertHolds(ObservableRangeCollection<ElementChangeClaims.Claimed> source, IObservableCollectionQuery<ElementChangeClaims.Claimed> query, string message)
    {
        var held = query.ToList();
        CollectionAssert.AreEquivalent(source.ToList(), held, message);
        CollectionAssert.AreEqual(source.Select(claimed => claimed.Rank - claimed.Partner!.Rank).OrderBy(key => key).ToList(), held.Select(claimed => claimed.Rank - claimed.Partner!.Rank).ToList(), message);
        Assert.IsNull(query.OperationFault, message);
    }

    static ElementChangeClaims.Claimed Partnered(int rank, ElementChangeClaims.Claimed partner) =>
        new(rank) { Partner = partner };

    static Task OnAnotherThread(Action action) =>
        Task.Factory.StartNew(action, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);

    /// <summary>
    /// Runs one step on another thread and one on this one, each beginning as the other does, and waits for both
    /// </summary>
    static void Together(Action there, Action here)
    {
        using var ready = new Barrier(2);
        var other = OnAnotherThread(() =>
        {
            if (ready.SignalAndWait(patience))
                there();
        });
        Assert.IsTrue(ready.SignalAndWait(patience), "the other thread never came to begin its step");
        here();
        Assert.IsTrue(other.Wait(patience), "the step on the other thread never finished");
    }

    [Soak]
    [DataRow(true)]
    [DataRow(false)]
    [Timeout(30000)]
    public void AnOrderingsChangeOfWhatAKeyReachesRacingAChangeOfTheElementLosesNeither(bool observesElementsDirectly)
    {
        var partner = new ElementChangeClaims.Claimed(3);
        var element = Partnered(5, partner);
        var source = new ObservableRangeCollection<ElementChangeClaims.Claimed>(new[] { element, Partnered(4, partner), Partnered(7, partner) });
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        using var query = OrderedByPartner(sourceQuery);
        AssertObserves(query, observesElementsDirectly);
        for (var round = 0; round < rounds; ++round)
        {
            var partnerRank = partner.Rank == 3 ? 6 : 3;
            var rank = element.Rank == 5 ? 9 : 5;
            Together(() => partner.Rank = partnerRank, () => element.Rank = rank);
            AssertHolds(source, query, $"in round {round} the ordering does not hold what its source does, ordered, once what a key reaches and the element changed at once");
        }
    }

    [Soak]
    [DataRow(true)]
    [DataRow(false)]
    [Timeout(30000)]
    public void AnOrderingsChangeOfWhatItsKeysShareRacingAChangeOfWhatAKeyReachesLeavesTheLaterReading(bool observesElementsDirectly)
    {
        var offset = new ElementChangeClaims.Claimed(0);
        var partner = new ElementChangeClaims.Claimed(3);
        var source = new ObservableRangeCollection<ElementChangeClaims.Claimed>(new[] { Partnered(5, partner), Partnered(4, partner), Partnered(7, new ElementChangeClaims.Claimed(0)), Partnered(6, partner) });
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        using var query = sourceQuery.ObserveOrderBy(claimed => claimed.Rank - claimed.Partner!.Rank + offset.Rank);
        AssertObserves(query, observesElementsDirectly);
        for (var round = 0; round < rounds; ++round)
        {
            var offsetRank = offset.Rank == 0 ? 1 : 0;
            var partnerRank = partner.Rank == 3 ? 6 : 3;
            Together(() => offset.Rank = offsetRank, () => partner.Rank = partnerRank);
            AssertHolds(source, query, $"in round {round} the ordering does not hold what its source does, ordered, once what its keys share and what a key reaches changed at once");
        }
    }

    [Soak]
    [DataRow(true)]
    [DataRow(false)]
    [Timeout(30000)]
    public void AnOrderingsChangesOfWhatAKeyReachesOnTwoThreadsLeaveTheLaterReading(bool observesElementsDirectly)
    {
        var first = new ElementChangeClaims.Claimed(3);
        var second = new ElementChangeClaims.Claimed(3);
        var element = Partnered(5, first);
        var source = new ObservableRangeCollection<ElementChangeClaims.Claimed>(new[] { element, Partnered(4, second), Partnered(7, second) });
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        using var query = OrderedByPartner(sourceQuery);
        AssertObserves(query, observesElementsDirectly);
        for (var round = 0; round < rounds; ++round)
        {
            var firstRank = first.Rank == 3 ? 6 : 3;
            Together(() => first.Rank = firstRank, () => element.Partner = element.Partner == first ? second : first);
            AssertHolds(source, query, $"in round {round} the ordering does not hold what its source does, ordered, once what a key reaches changed on two threads");
        }
    }

    [Soak]
    [DataRow(true)]
    [DataRow(false)]
    [Timeout(30000)]
    public void AnOrderingsChangeOfWhatAKeyReachesAsItsElementLeavesAndComesBackIsTaken(bool observesElementsDirectly)
    {
        var partner = new ElementChangeClaims.Claimed(3);
        var element = Partnered(5, partner);
        var source = new ObservableRangeCollection<ElementChangeClaims.Claimed>(new[] { element, Partnered(4, partner), Partnered(7, new ElementChangeClaims.Claimed(0)) });
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        using var query = OrderedByPartner(sourceQuery);
        AssertObserves(query, observesElementsDirectly);
        for (var round = 0; round < rounds; ++round)
        {
            var partnerRank = partner.Rank == 3 ? 6 : 3;
            Together(() => partner.Rank = partnerRank, () =>
            {
                source.Remove(element);
                source.Add(element);
            });
            AssertHolds(source, query, $"in round {round} the ordering does not hold what its source does, ordered, once an element left and came back as what its key reaches changed");
        }
    }

    static void AssertHoldsByRank(ObservableRangeCollection<SharedChangeRuns.Counted> source, IObservableCollectionQuery<SharedChangeRuns.Counted> query, string message)
    {
        var held = query.ToList();
        CollectionAssert.AreEquivalent(source.ToList(), held, message);
        CollectionAssert.AreEqual(source.Select(counted => counted.Rank).OrderBy(rank => rank).ToList(), held.Select(counted => counted.Rank).ToList(), message);
        Assert.IsNull(query.OperationFault, message);
    }

    [Soak]
    [DataRow(true)]
    [DataRow(false)]
    [Timeout(30000)]
    public void AnOrderingsChangeOfAnElementRacingAnotherOccurrenceOfItArrivingAndLeavingLosesNeither(bool observesElementsDirectly)
    {
        var element = new SharedChangeRuns.Counted("m", 5);
        var source = new ObservableRangeCollection<SharedChangeRuns.Counted>(new[] { new SharedChangeRuns.Counted("a", 4), element, new SharedChangeRuns.Counted("b", 7) });
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        using var query = sourceQuery.ObserveOrderBy(counted => counted.Rank);
        AssertObserves(query, observesElementsDirectly);
        for (var round = 0; round < rounds; ++round)
        {
            var rank = element.Rank == 5 ? 9 : 5;
            Together(() => element.Rank = rank, () =>
            {
                if (round % 2 == 0)
                    source.Add(element);
                else
                    source.RemoveAt(source.Count - 1);
            });
            AssertHoldsByRank(source, query, $"in round {round} the ordering does not hold what its source does, ordered, once an element changed as another occurrence of it arrived or left");
        }
    }

    [Soak]
    [DataRow(true)]
    [DataRow(false)]
    [Timeout(30000)]
    public void AnOrderingsChangeOfAnElementRacingItsLeavingAndComingBackLosesNeither(bool observesElementsDirectly)
    {
        var element = new SharedChangeRuns.Counted("m", 5);
        var source = new ObservableRangeCollection<SharedChangeRuns.Counted>(new[] { new SharedChangeRuns.Counted("a", 4), element, new SharedChangeRuns.Counted("b", 7) });
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        using var query = sourceQuery.ObserveOrderBy(counted => counted.Rank);
        AssertObserves(query, observesElementsDirectly);
        for (var round = 0; round < rounds; ++round)
        {
            var rank = element.Rank == 5 ? 9 : 5;
            Together(() => element.Rank = rank, () =>
            {
                source.Remove(element);
                source.Insert(1, element);
            });
            AssertHoldsByRank(source, query, $"in round {round} the ordering does not hold what its source does, ordered, once an element changed as it left and came back");
        }
    }

    [Soak]
    [DataRow(true)]
    [DataRow(false)]
    [Timeout(60000)]
    public void AnOrderingsChangesOfElementsOnSeveralThreadsLeaveItOrderedAsItsSource(bool observesElementsDirectly)
    {
        var elements = Enumerable.Range(0, 24).Select(i => new SharedChangeRuns.Counted($"e{i}", i % 5)).ToList();
        var source = new ObservableRangeCollection<SharedChangeRuns.Counted>(elements);
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        using var query = sourceQuery.ObserveOrderBy(counted => counted.Rank);
        AssertObserves(query, observesElementsDirectly);
        const int threads = 4;
        using var ready = new Barrier(threads);
        var changing = Enumerable.Range(0, threads).Select(thread => OnAnotherThread(() =>
        {
            if (!ready.SignalAndWait(patience))
                return;
            var random = new Random(thread);
            for (var i = 0; i < 2000; ++i)
                elements[random.Next(elements.Count)].Rank = random.Next(8);
        })).ToArray();
        Assert.IsTrue(Task.WaitAll(changing, TimeSpan.FromSeconds(45)), "the threads changing elements never finished");
        AssertHoldsByRank(source, query, "the ordering does not hold what its source does, ordered, once elements changed on several threads at once");
    }

    [Soak]
    [DataRow(true)]
    [DataRow(false)]
    [Timeout(30000)]
    public void AnOrderingsChangeOfAnElementRacingAResetOfItsSourceLosesNeither(bool observesElementsDirectly)
    {
        var element = new SharedChangeRuns.Counted("m", 5);
        var others = new[] { new SharedChangeRuns.Counted("a", 4), new SharedChangeRuns.Counted("b", 7) };
        var source = new ObservableRangeCollection<SharedChangeRuns.Counted>(new[] { others[0], element, others[1] });
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        using var query = sourceQuery.ObserveOrderBy(counted => counted.Rank);
        AssertObserves(query, observesElementsDirectly);
        for (var round = 0; round < rounds; ++round)
        {
            var rank = element.Rank == 5 ? 9 : 5;
            Together(() => element.Rank = rank, () => source.Reset(round % 2 == 0 ? new[] { element, others[1], others[0] } : new[] { others[0], element, others[1] }));
            AssertHoldsByRank(source, query, $"in round {round} the ordering does not hold what its source does, ordered, once an element changed as its source was reset");
        }
    }

    [Soak]
    [DataRow(true)]
    [DataRow(false)]
    [Timeout(30000)]
    public void AnOrderingDisposedOnAnotherThreadAsAnElementChangesThrowsNothing(bool observesElementsDirectly)
    {
        var element = new SharedChangeRuns.Counted("m", 5);
        var source = new ObservableRangeCollection<SharedChangeRuns.Counted>(new[] { new SharedChangeRuns.Counted("a", 4), element, new SharedChangeRuns.Counted("b", 7) });
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        for (var round = 0; round < rounds; ++round)
        {
            var query = sourceQuery.ObserveOrderBy(counted => counted.Rank);
            AssertObserves(query, observesElementsDirectly);
            var rank = element.Rank == 5 ? 9 : 5;
            Together(query.Dispose, () => element.Rank = rank);
        }
        using var after = sourceQuery.ObserveOrderBy(counted => counted.Rank);
        AssertHoldsByRank(source, after, "an ordering built after others were disposed as an element changed does not hold what its source does, ordered");
    }
}
