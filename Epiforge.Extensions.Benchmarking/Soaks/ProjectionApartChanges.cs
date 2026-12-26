namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

public partial class ProjectionApartChanges
{
    const int rounds = 200;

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
    public void AChangeOfWhatAnElementReachesRacingAChangeOfTheElementLosesNeither(bool observesElementsDirectly)
    {
        var partner = new ElementChangeClaims.Claimed(3);
        var element = Partnered(5, partner);
        var source = new ObservableRangeCollection<ElementChangeClaims.Claimed>(new[] { element, Partnered(7, partner) });
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        using var query = Projected(sourceQuery);
        ElementObservation.AssertObserves(query, observesElementsDirectly);
        for (var round = 0; round < rounds; ++round)
        {
            var partnerRank = partner.Rank == 3 ? 6 : 3;
            var rank = element.Rank == 5 ? 4 : 5;
            Together(() => partner.Rank = partnerRank, () => element.Rank = rank);
            AssertHolds(source, query, $"in round {round} the projection does not hold what its source does once what an element reaches and the element changed at once");
        }
    }

    [Soak]
    [DataRow(true)]
    [DataRow(false)]
    [Timeout(30000)]
    public void ChangesOfWhatAnElementReachesOnTwoThreadsLeaveTheLaterReading(bool observesElementsDirectly)
    {
        var first = new ElementChangeClaims.Claimed(3);
        var second = new ElementChangeClaims.Claimed(3);
        var element = Partnered(5, first);
        var source = new ObservableRangeCollection<ElementChangeClaims.Claimed>(new[] { element, Partnered(7, second) });
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        using var query = Projected(sourceQuery);
        ElementObservation.AssertObserves(query, observesElementsDirectly);
        for (var round = 0; round < rounds; ++round)
        {
            var firstRank = first.Rank == 3 ? 6 : 3;
            Together(() => first.Rank = firstRank, () => element.Partner = element.Partner == first ? second : first);
            AssertHolds(source, query, $"in round {round} the projection does not hold what its source does once what an element reaches changed on two threads");
        }
    }

    [Soak]
    [DataRow(true)]
    [DataRow(false)]
    [Timeout(30000)]
    public void AChangeOfWhatAnElementReachesAsItsPlaceLeavesAndComesBackIsTaken(bool observesElementsDirectly)
    {
        var partner = new ElementChangeClaims.Claimed(3);
        var element = Partnered(5, partner);
        var source = new ObservableRangeCollection<ElementChangeClaims.Claimed>(new[] { element, Partnered(7, new ElementChangeClaims.Claimed(0)) });
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        using var query = Projected(sourceQuery);
        ElementObservation.AssertObserves(query, observesElementsDirectly);
        for (var round = 0; round < rounds; ++round)
        {
            var partnerRank = partner.Rank == 3 ? 6 : 3;
            Together(() => partner.Rank = partnerRank, () =>
            {
                source.Remove(element);
                source.Add(element);
            });
            AssertHolds(source, query, $"in round {round} the projection does not hold what its source does once an element left and came back as what it reaches changed");
        }
    }

    [Soak]
    [DataRow(true)]
    [DataRow(false)]
    [Timeout(60000)]
    public void AChangeOfWhatElementsReachRacingAChangeOfWhatTheSelectorSharesLosesNeither(bool observesElementsDirectly)
    {
        var shared = new ElementChangeClaims.Claimed(0);
        var partner = new ElementChangeClaims.Claimed(3);
        var source = new ObservableRangeCollection<ElementChangeClaims.Claimed>(Enumerable.Range(0, 64).Select(i => Partnered(i, partner)));
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        using var query = sourceQuery.ObserveSelect(claimed => claimed.Rank - claimed.Partner!.Rank + shared.Rank);
        ElementObservation.AssertObserves(query, observesElementsDirectly);
        for (var round = 0; round < rounds * 5; ++round)
        {
            var sharedRank = shared.Rank == 0 ? 100 : 0;
            var partnerRank = partner.Rank == 3 ? 6 : 3;
            Together(() => shared.Rank = sharedRank, () => partner.Rank = partnerRank);
            CollectionAssert.AreEqual(source.Select(claimed => claimed.Rank - claimed.Partner!.Rank + shared.Rank).ToList(), query.ToList(), $"in round {round} the projection does not hold what its source does once what its elements reach and what its selector shares changed at once");
            Assert.IsNull(query.OperationFault, $"in round {round} the projection holds a fault");
        }
    }

    [Soak]
    [DataRow(true)]
    [DataRow(false)]
    [Timeout(60000)]
    public void AChangeOfWhatElementsReachAndBackRacingAChangeOfWhatTheSelectorSharesEndsAsTheSourceIs(bool observesElementsDirectly)
    {
        var shared = new ElementChangeClaims.Claimed(0);
        var partner = new ElementChangeClaims.Claimed(3);
        var source = new ObservableRangeCollection<ElementChangeClaims.Claimed>(Enumerable.Range(0, 64).Select(i => Partnered(i, partner)));
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        using var query = sourceQuery.ObserveSelect(claimed => claimed.Rank - claimed.Partner!.Rank + shared.Rank);
        ElementObservation.AssertObserves(query, observesElementsDirectly);
        for (var round = 0; round < rounds * 5; ++round)
        {
            var sharedRank = shared.Rank == 0 ? 100 : 0;
            Together(() => shared.Rank = sharedRank, () =>
            {
                for (var i = 0; i < 8; ++i)
                {
                    partner.Rank = 6;
                    partner.Rank = 3;
                }
            });
            CollectionAssert.AreEqual(source.Select(claimed => claimed.Rank - claimed.Partner!.Rank + shared.Rank).ToList(), query.ToList(), $"in round {round} the projection does not hold what its source does once what its elements reach changed and changed back as what its selector shares changed");
            Assert.IsNull(query.OperationFault, $"in round {round} the projection holds a fault");
        }
    }
}
