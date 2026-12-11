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
    /// A filter building an observation of each occurrence, holding two occurrences of an element which refused its handler, which changed while unheard, takes what every occurrence evaluates to once the element is heard again even where letting go of what the occurrences heard throws, throws that once the change has been taken, and keeps no handler on the element or on what the predicate shares once disposed of
    /// </summary>
    [TestMethod]
    public void AFilterWhoseOccurrencesHeldForARefusingElementThrowLettingGoAsItIsHeardAgainTakesEveryOccurrence()
    {
        var gate = new UnheardOccurrences.Gate { Value = 1 };
        var source = new ObservableRangeCollection<QueryConstructionPastThrows.Fragile>(new[] { new QueryConstructionPastThrows.Fragile(5) });
        var sourceQuery = ElementObservation.Observer(false).ObserveReadOnlyList(source);
        var query = sourceQuery.ObserveWhere(fragile => fragile.Rank + gate.Value > 4);
        List<int> Expected() =>
            [.. source.Where(fragile => fragile.Rank + gate.Value > 4).Select(fragile => fragile.Rank)];
        List<int> Held() =>
            [.. query.Select(fragile => fragile.Rank)];
        var refusing = new QueryConstructionPastThrows.Fragile(3);
        try
        {
            refusing.ThrowOnNextAdd();
            Assert.IsInstanceOfType<QueryConstructionPastThrows.FragileAdditionException>(Caught(() => source.Add(refusing)), "the first arrival did not throw what the element's accessor threw, so this row does not try what it is for");
            refusing.ThrowOnNextAdd();
            Assert.IsInstanceOfType<QueryConstructionPastThrows.FragileAdditionException>(Caught(() => source.Add(refusing)), "the second arrival did not throw what the element's accessor threw, so this row does not try what it is for");
            refusing.Rank = 7;
            gate.ThrowOnNextRemove();
            var thrown = Caught(() => source.Add(refusing));
            Assert.IsInstanceOfType<UnheardOccurrences.GateRemovalException>(thrown, $"the arrival by which the element was heard again did not throw what letting go of what its occurrences heard threw, so this row does not try what it is for; it threw {thrown?.GetType().Name ?? "nothing"}");
            CollectionAssert.AreEqual(Expected(), Held(), $"the filter does not hold what its source does once the element was heard again; it holds [{string.Join(",", Held())}]");
            refusing.Rank = 2;
            CollectionAssert.AreEqual(Expected(), Held(), $"the filter does not follow every occurrence of the element once it was heard again; it holds [{string.Join(",", Held())}]");
            gate.Value = 3;
            CollectionAssert.AreEqual(Expected(), Held(), $"the filter does not follow a change of what its predicate shares once the element was heard again; it holds [{string.Join(",", Held())}]");
        }
        finally
        {
            query.Dispose();
            sourceQuery.Dispose();
        }
        Assert.AreEqual(0, refusing.HandlerCount, "something kept a handler on the element which refused one, once the filter was disposed of");
        Assert.AreEqual(0, gate.HandlerCount, "something kept a handler on what the predicate shares with the others, once the filter was disposed of");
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
        Caught(() => source.AddRange(new[] { a, b, r }));
        query.Dispose();
        Assert.IsTrue(disposed, "no getter disposed of the filter as the elements arrived, so this row does not try what it is for");
        Assert.AreEqual(0, a.HandlerCount, "the filter kept a handler on the element whose getter disposed of it");
        Assert.AreEqual(0, b.HandlerCount, "the filter kept a handler on an element which arrived after it was disposed of");
        Assert.AreEqual(0, r.HandlerCount, "the filter kept a handler on the element which refused one");
        Assert.AreEqual(0, gate.HandlerCount, "the filter kept a handler on what its predicate shares with the others");
    }
}
