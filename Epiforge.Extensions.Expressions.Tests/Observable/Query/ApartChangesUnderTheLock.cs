namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// A filter whose predicate reaches beyond its element, so that each element is observed apart, given changes of what it reaches, of its elements and of its source, on one thread or several, whether it observes its elements itself or builds an observation of each
/// </summary>
[TestClass]
public partial class ApartChangesUnderTheLock
{
    static readonly TimeSpan patience = TimeSpan.FromSeconds(10);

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
}
