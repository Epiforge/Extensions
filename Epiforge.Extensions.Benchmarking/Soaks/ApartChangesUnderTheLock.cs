namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

public partial class ApartChangesUnderTheLock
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
        using var query = Filtered(sourceQuery);
        ElementObservation.AssertObserves(query, observesElementsDirectly);
        for (var round = 0; round < rounds; ++round)
        {
            var partnerRank = partner.Rank == 3 ? 6 : 3;
            var rank = element.Rank == 5 ? 4 : 5;
            Together(() => partner.Rank = partnerRank, () => element.Rank = rank);
            AssertHolds(source, query, $"in round {round} the filter does not hold what its source does once what an element reaches and the element changed at once");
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
        using var query = Filtered(sourceQuery);
        ElementObservation.AssertObserves(query, observesElementsDirectly);
        for (var round = 0; round < rounds; ++round)
        {
            var firstRank = first.Rank == 3 ? 6 : 3;
            Together(() => first.Rank = firstRank, () => element.Partner = element.Partner == first ? second : first);
            AssertHolds(source, query, $"in round {round} the filter does not hold what its source does once what an element reaches changed on two threads");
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
        using var query = Filtered(sourceQuery);
        ElementObservation.AssertObserves(query, observesElementsDirectly);
        for (var round = 0; round < rounds; ++round)
        {
            var partnerRank = partner.Rank == 3 ? 6 : 3;
            Together(() => partner.Rank = partnerRank, () =>
            {
                source.Remove(element);
                source.Add(element);
            });
            AssertHolds(source, query, $"in round {round} the filter does not hold what its source does once an element left and came back as what it reaches changed");
        }
    }
}
