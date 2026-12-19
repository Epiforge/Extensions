namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// A key whose equality throws as a change of an element is announced, the key having changed again within that change, faults its element rather than escaping the change or going unattributed
/// </summary>
[TestClass]
public class ReentrantKeyEqualityThrows
{
    /// <summary>
    /// An element unflagged again by a getter its key reads, as its unflagging is taken, faults the ordering's element and throws nothing out of the change
    /// </summary>
    [TestMethod]
    [DataRow(false, IgnoreMessage = "waits for the release which has every query fault the element whose own equality, hashing or comparison throws")]
    [DataRow(true)]
    public void AKeyChangedAgainAsItsChangeIsTakenFaultsItsElementWhereItsEqualityThrows(bool observesElementsDirectly)
    {
        var a = new OrderingKeyEqualityThrows.Item("a", 1, true);
        var b = new OrderingKeyEqualityThrows.Item("b", 2, true);
        var c = new OrderingKeyEqualityThrows.Item("c", 3, true);
        var source = new ObservableRangeCollection<OrderingKeyEqualityThrows.Item>([a, b, c]);
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        using var query = sourceQuery.ObserveOrderBy(item => item.Key);
        OrderingObservedDirectly.AssertObserves(query, observesElementsDirectly);
        c.OnNextKeyRead(() => c.Flag = false);
        Exception? thrown = null;
        try
        {
            c.Flag = false;
        }
        catch (Exception ex)
        {
            thrown = ex;
        }
        Assert.IsNull(thrown, $"unflagging the element threw {thrown?.GetType().Name} out of its change");
        Assert.IsTrue(query.OperationFault is EvaluationFaultException { Element: var faulted } && ReferenceEquals(faulted, c) || query.OperationFault is AggregateException aggregate && aggregate.InnerExceptions.OfType<EvaluationFaultException>().Any(fault => ReferenceEquals(fault.Element, c)), $"the ordering did not fault the element whose key's equality threw: {query.OperationFault?.GetType().Name ?? "none"}");
    }
}
