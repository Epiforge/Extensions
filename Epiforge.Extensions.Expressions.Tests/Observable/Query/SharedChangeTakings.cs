namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// Holds a filter to what a change of a value its predicate shares must leave it holding where that change ends an element's fault and leaves the element out, and where a change of an element arrives while the change of what is shared is evaluating that element, whether the filter observes its elements itself or builds an observation of each
/// </summary>
[TestClass]
public class SharedChangeTakings
{
    static readonly TimeSpan patience = TimeSpan.FromSeconds(10);

    static bool IsObservedDirectly(ElementChangeClaims.Claimed element) =>
        element.Subscribers.Any(subscriber => subscriber.StartsWith("ElementListener", StringComparison.Ordinal) || subscriber.StartsWith("ObservableCollectionElement", StringComparison.Ordinal));

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void AFaultWhichAChangeOfWhatThePredicateSharesEndsIsClearedThoughTheElementStaysOut(bool observesElementsDirectly)
    {
        var shared = new ElementObservationAgreement.Unhooking(0);
        var first = new ElementChangeClaims.Claimed(10);
        var second = new ElementChangeClaims.Claimed(20);
        var source = new ObservableRangeCollection<ElementChangeClaims.Claimed>(new[] { first, second });
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        using var query = sourceQuery.ObserveWhere(claimed => claimed.Rank / shared.Rank > 100);
        Assert.AreEqual(observesElementsDirectly, IsObservedDirectly(first));
        Assert.IsNotNull(query.OperationFault, "the filter held no fault while its predicate threw for every element");
        Assert.AreEqual(0, query.Count);
        shared.Rank = 1;
        Assert.IsNull(query.OperationFault, "the filter still held a fault once what its predicate shares had stopped making it throw");
        Assert.AreEqual(0, query.Count);
        shared.Rank = 0;
        Assert.IsNotNull(query.OperationFault, "the filter held no fault once what its predicate shares made it throw again");
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void AChangeOfAnElementArrivingWhileAChangeOfWhatThePredicateSharesEvaluatesItIsTaken(bool observesElementsDirectly)
    {
        var shared = new ElementObservationAgreement.Unhooking(0);
        var element = new ElementChangeClaims.Claimed(5);
        var other = new ElementChangeClaims.Claimed(3);
        var source = new ObservableRangeCollection<ElementChangeClaims.Claimed>(new[] { element, other });
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        using var query = sourceQuery.ObserveWhere(claimed => claimed.Rank > shared.Rank);
        Assert.AreEqual(observesElementsDirectly, IsObservedDirectly(element));
        CollectionAssert.AreEqual(new[] { element, other }, query.ToList());
        element.ArmRank();
        var sharing = Task.Factory.StartNew(() => shared.Rank = 1, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
        Assert.IsTrue(element.ReadingRank.Wait(patience), "the change of what the predicate shares never evaluated the element");
        element.Rank = 1;
        element.ReleasedRank.Set();
        Assert.IsTrue(sharing.Wait(patience), "the change of what the predicate shares never finished");
        CollectionAssert.AreEqual(new[] { other }, query.ToList(), "the filter did not take a change of an element which arrived while a change of what its predicate shares was evaluating that element");
        element.Rank = 7;
        CollectionAssert.AreEqual(new[] { element, other }, query.ToList(), "the filter did not take a change of the element made after both changes had been taken");
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void AChangeOfWhatThePredicateSharesIsTakenForEveryOneOfManyElements(bool observesElementsDirectly)
    {
        var shared = new ElementObservationAgreement.Unhooking(-1);
        var elements = Enumerable.Range(0, 1000).Select(rank => new ElementChangeClaims.Claimed(rank)).ToArray();
        var source = new ObservableRangeCollection<ElementChangeClaims.Claimed>(elements);
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        using var above = sourceQuery.ObserveWhere(claimed => claimed.Rank > shared.Rank);
        using var everyThird = sourceQuery.ObserveWhere(claimed => (claimed.Rank + shared.Rank) % 3 == 0);
        Assert.AreEqual(observesElementsDirectly, IsObservedDirectly(elements[0]));
        foreach (var rank in new[] { 499, -1, 2000, 250, 251, 37, 999, 0, 998, -1 })
        {
            shared.Rank = rank;
            CollectionAssert.AreEqual(elements.Where(claimed => claimed.Rank > rank).ToList(), above.ToList(), $"the filter by a rank above what is shared did not hold what its predicate gives once what is shared was {rank}");
            CollectionAssert.AreEqual(elements.Where(claimed => (claimed.Rank + rank) % 3 == 0).ToList(), everyThird.ToList(), $"the filter by every third rank did not hold what its predicate gives once what is shared was {rank}");
        }
    }
}
