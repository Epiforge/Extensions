namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// Holds a query to taking a change of an element which arrives while another change of that element is being evaluated and brings back what the query held before the first, whether it observes its elements itself or builds an observation of each
/// </summary>
[TestClass]
public class ElementChangeBroughtBack
{
    static readonly TimeSpan patience = TimeSpan.FromSeconds(10);

    static bool IsObservedDirectly(ElementChangeClaims.Claimed element) =>
        element.Subscribers.Any(subscriber => subscriber.StartsWith("ElementListener", StringComparison.Ordinal) || subscriber.StartsWith("ObservableCollectionElement", StringComparison.Ordinal));

    [TestMethod]
    [DataRow("where", true)]
    [DataRow("where", false)]
    [DataRow("select", true)]
    [DataRow("select", false)]
    [DataRow("order by", true)]
    [DataRow("order by", false)]
    public void AChangeArrivingWhileAnotherOfTheSameElementIsEvaluatedWhichBringsBackWhatWasHeldIsTaken(string kind, bool observesElementsDirectly)
    {
        var element = new ElementChangeClaims.Claimed(5);
        var other = new ElementChangeClaims.Claimed(3);
        var source = new ObservableRangeCollection<ElementChangeClaims.Claimed>(new[] { element, other });
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        var query = kind switch
        {
            "select" => (IDisposable)sourceQuery.ObserveSelect(claimed => claimed.Rank * 10),
            "where" => (IDisposable)sourceQuery.ObserveWhere(claimed => claimed.Rank > 3),
            _ => (IDisposable)sourceQuery.ObserveOrderBy(claimed => (IComparable)claimed.Rank)
        };
        using (query)
        {
            Assert.AreEqual(observesElementsDirectly, IsObservedDirectly(element));
            element.ArmRank();
            var setting = Task.Factory.StartNew(() => element.Rank = 1, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
            Assert.IsTrue(element.ReadingRank.Wait(patience), "the first change of the element's rank was never evaluated");
            element.Rank = 5;
            element.ReleasedRank.Set();
            Assert.IsTrue(setting.Wait(patience), "the first change never finished");
            if (kind == "select")
                CollectionAssert.AreEqual(new[] { 50, 30 }, ((IObservableCollectionQuery<int>)query).ToList(), "the projection did not hold what the element held once the change which brought its rank back had been taken");
            else
                CollectionAssert.AreEqual(kind == "where" ? new[] { element } : new[] { other, element }, ((IObservableCollectionQuery<ElementChangeClaims.Claimed>)query).ToList(), "the query did not hold what the element held once the change which brought its rank back had been taken");
            element.Rank = 0;
            if (kind == "select")
                CollectionAssert.AreEqual(new[] { 0, 30 }, ((IObservableCollectionQuery<int>)query).ToList(), "the projection did not take a change of the element made after both changes had been taken");
            else
                CollectionAssert.AreEqual(kind == "where" ? Array.Empty<ElementChangeClaims.Claimed>() : new[] { element, other }, ((IObservableCollectionQuery<ElementChangeClaims.Claimed>)query).ToList(), "the query did not take a change of the element made after both changes had been taken");
        }
    }
}
