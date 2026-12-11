namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// A filter whose predicate reaches beyond its element, so that each element is observed apart, given changes of what it reaches, of its elements and of its source, on one thread or several, whether it observes its elements itself or builds an observation of each
/// </summary>
[TestClass]
public class ApartChangesUnderTheLock
{
    static readonly TimeSpan patience = TimeSpan.FromSeconds(10);
    const int rounds = 200;

    static void AssertHolds(ObservableRangeCollection<ElementChangeClaims.Claimed> source, IObservableCollectionQuery<ElementChangeClaims.Claimed> query, string message)
    {
        CollectionAssert.AreEqual(source.Where(claimed => claimed.Rank > claimed.Partner!.Rank).ToList(), query.ToList(), message);
        Assert.IsNull(query.OperationFault, message);
    }

    static IObservableCollectionQuery<ElementChangeClaims.Claimed> Filtered(IObservableCollectionQuery<ElementChangeClaims.Claimed> sourceQuery) =>
        sourceQuery.ObserveWhere(claimed => claimed.Rank > claimed.Partner!.Rank);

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

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void AChangeOfWhatAnElementReachesTakesItOutAndBackIn(bool observesElementsDirectly)
    {
        var shared = new ElementChangeClaims.Claimed(3);
        var source = new ObservableRangeCollection<ElementChangeClaims.Claimed>(new[] { Partnered(5, shared), Partnered(2, shared), Partnered(7, new ElementChangeClaims.Claimed(0)) });
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        using var query = Filtered(sourceQuery);
        ElementObservation.AssertObserves(query, observesElementsDirectly);
        shared.Rank = 6;
        AssertHolds(source, query, "the filter did not take a change of what its elements reach which took one out");
        shared.Rank = 1;
        AssertHolds(source, query, "the filter did not take a change of what its elements reach which brought them in");
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void AFaultAChangeOfWhatAnElementReachesEndsIsClearedThoughTheElementStaysOut(bool observesElementsDirectly)
    {
        var element = new ElementChangeClaims.Claimed(5);
        var source = new ObservableRangeCollection<ElementChangeClaims.Claimed>(new[] { element, Partnered(1, new ElementChangeClaims.Claimed(0)) });
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        using var query = Filtered(sourceQuery);
        ElementObservation.AssertObserves(query, observesElementsDirectly);
        Assert.IsNotNull(query.OperationFault, "the filter held no fault for an element whose partner it could not read");
        element.Partner = new ElementChangeClaims.Claimed(9);
        AssertHolds(source, query, "the filter kept a fault a change of what the element reaches ended, the element staying out");
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void AChangeOfWhatOneElementReachesDoesNotWaitForAnotherThreadEvaluatingForAnother(bool observesElementsDirectly)
    {
        var heldPartner = new ElementChangeClaims.Claimed(3);
        var changingPartner = new ElementChangeClaims.Claimed(3);
        var source = new ObservableRangeCollection<ElementChangeClaims.Claimed>(new[] { Partnered(5, heldPartner), Partnered(5, changingPartner) });
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        using var query = Filtered(sourceQuery);
        ElementObservation.AssertObserves(query, observesElementsDirectly);
        heldPartner.ArmRank();
        var holding = OnAnotherThread(() => heldPartner.Rank = 6);
        Assert.IsTrue(heldPartner.ReadingRank.Wait(patience), "the change of what one element reaches was never evaluated");
        try
        {
            Assert.IsTrue(OnAnotherThread(() => changingPartner.Rank = 8).Wait(TimeSpan.FromSeconds(5)), "a change of what one element reaches waited for another thread evaluating for another element");
        }
        finally
        {
            heldPartner.ReleasedRank.Set();
            Assert.IsTrue(holding.Wait(patience), "the held change never finished");
        }
        AssertHolds(source, query, "the filter does not hold what its source does once both changes were taken");
    }

    [TestMethod]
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

    [TestMethod]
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

    [TestMethod]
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
