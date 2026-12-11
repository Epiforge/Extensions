namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// A change of a member an element's last evaluation did not read, made by a getter while a change of what the lambda shares is taken, compared between a query observing its elements itself and one building an observation of each
/// </summary>
[TestClass]
public class UnheededChangesWithinATake
{
    static void AssertAlike(Func<bool, string> announcements) =>
        Assert.AreEqual(announcements(false), announcements(true), "observing its elements itself, the query did not announce what one observing each element announces, in its order");

    static string Describe(NotifyCollectionChangedEventArgs e) =>
        $"{e.Action} {e.OldStartingIndex}>{e.NewStartingIndex} [{string.Join(",", (e.OldItems?.Cast<SharedChangeRuns.Counted>() ?? []).Select(counted => counted.Label))}]>[{string.Join(",", (e.NewItems?.Cast<SharedChangeRuns.Counted>() ?? []).Select(counted => counted.Label))}]";

    /// <summary>
    /// What an ordering announces whose key is the shared rank for the element labeled d and whether an element's rank exceeds it for the rest, as the shared rank changes while a getter read for b changes d's rank, which d's key does not read, followed by what it holds
    /// </summary>
    static string OrderingAnnouncements(bool observesElementsDirectly)
    {
        var shared = new ElementChangeClaims.Claimed(0);
        var byLabel = new[] { ("a", 5), ("b", 5), ("c", 5), ("d", 5), ("e", 20) }.Select(pair => new SharedChangeRuns.Counted(pair.Item1, pair.Item2)).ToDictionary(counted => counted.Label);
        var source = new ObservableRangeCollection<SharedChangeRuns.Counted>(byLabel.Values);
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        using var query = sourceQuery.ObserveOrderBy(counted => counted.Label == "d" ? shared.Rank : counted.Rank > shared.Rank ? 0 : 1);
        OrderingObservedDirectly.AssertObserves(query, observesElementsDirectly);
        var log = new List<string>();
        query.CollectionChanged += (_, e) => log.Add(Describe(e));
        byLabel["b"].OnNextRankRead(() => byLabel["d"].Rank = 10);
        shared.Rank = 6;
        log.Add(string.Join(",", query.Select(counted => counted.Label)));
        return string.Join(" ", log);
    }

    [TestMethod]
    public void AnOrderingsSharedChangeWhereAGetterChangesAMemberAWaitingKeyDoesNotRead() =>
        AssertAlike(OrderingAnnouncements);

    /// <summary>
    /// What a filter announces whose predicate is whether the shared rank exceeds three for the element labeled d and whether an element's rank exceeds the shared rank for the rest, as the shared rank changes while a getter read for b changes d's rank, which d's predicate does not read, d standing beyond a stretch of places from b, followed by what it holds
    /// </summary>
    static string FilterAnnouncements(bool observesElementsDirectly)
    {
        var shared = new ElementChangeClaims.Claimed(0);
        var elements = new List<SharedChangeRuns.Counted> { new("a", 5), new("b", 5), new("c", 5) };
        elements.AddRange(Enumerable.Range(0, 40).Select(i => new SharedChangeRuns.Counted($"f{i}", 20)));
        elements.Add(new("d", 5));
        var byLabel = elements.ToDictionary(counted => counted.Label);
        var source = new ObservableRangeCollection<SharedChangeRuns.Counted>(elements);
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        using var query = sourceQuery.ObserveWhere(counted => (counted.Label == "d" ? shared.Rank : counted.Rank - shared.Rank + 3) > 3);
        ElementObservation.AssertObserves(query, observesElementsDirectly);
        var log = new List<string>();
        query.CollectionChanged += (_, e) => log.Add(Describe(e));
        byLabel["b"].OnNextRankRead(() => byLabel["d"].Rank = 10);
        shared.Rank = 6;
        log.Add(string.Join(",", query.Select(counted => counted.Label)));
        return string.Join(" ", log);
    }

    [TestMethod]
    public void AFiltersSharedChangeWhereAGetterChangesAMemberAWaitingPredicateDoesNotRead() =>
        AssertAlike(FilterAnnouncements);
}
