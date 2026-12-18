namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// A filter building an observation of each occurrence, holding occurrences of an element which refused its handler, as the element is heard again
/// </summary>
[TestClass]
public class UnheardFilterOccurrences
{
    static Exception? Caught(Action action)
    {
        try
        {
            action();
            return null;
        }
        catch (Exception ex)
        {
            return ex;
        }
    }

    /// <summary>
    /// A filter building an observation of each occurrence, disposed of by a getter read as the first of several arriving elements is observed, the last of which refuses its handler, keeps no handler on any element or on what the predicate shares with the others once the change has ended
    /// </summary>
    [TestMethod]
    public void AFilterDisposedOfByAGetterAsElementsArriveKeepsNoHandlerOnThemOrOnWhatItsPredicateShares()
    {
        var gate = new UnheardOccurrences.Gate { Value = 1 };
        var source = new ObservableRangeCollection<QueryConstructionPastThrows.Fragile>(new[] { new QueryConstructionPastThrows.Fragile(5) });
        using var sourceQuery = ElementObservation.Observer(false).ObserveReadOnlyList(source);
        var query = sourceQuery.ObserveWhere(fragile => fragile.Rank + gate.Value > 4);
        var a = new QueryConstructionPastThrows.Fragile(5);
        var b = new QueryConstructionPastThrows.Fragile(5);
        var r = new QueryConstructionPastThrows.Fragile(3);
        var disposed = false;
        a.OnNextRead(() =>
        {
            disposed = true;
            query.Dispose();
        });
        r.ThrowOnNextAdd();
        using var reported = QueryConstructionPastThrows.ExpectRefusals(r);
        Caught(() => source.AddRange(new[] { a, b, r }));
        query.Dispose();
        Assert.IsTrue(disposed, "no getter disposed of the filter as the elements arrived, so this row does not try what it is for");
        Assert.AreEqual(0, a.HandlerCount, "the filter kept a handler on the element whose getter disposed of it");
        Assert.AreEqual(0, b.HandlerCount, "the filter kept a handler on an element which arrived after it was disposed of");
        Assert.AreEqual(0, r.HandlerCount, "the filter kept a handler on the element which refused one");
        Assert.AreEqual(0, gate.HandlerCount, "the filter kept a handler on what its predicate shares with the others");
    }
}
