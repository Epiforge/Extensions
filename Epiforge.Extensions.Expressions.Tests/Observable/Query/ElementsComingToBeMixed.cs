namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// An element occurring more than once whose first occurrence comes to be observed apart, given a handler's change of it within an announcement, on its own or within a change of what the lambda shares, whether the query observes its elements itself or builds an observation of each
/// </summary>
[TestClass]
public class ElementsComingToBeMixed
{
    static string Describe(object? item, Dictionary<SharedChangeRuns.EchoingPartnered, string> labels) =>
        item switch
        {
            SharedChangeRuns.EchoingPartnered element => labels[element],
            SharedChangeRuns.ProjectedRow row => $"{labels[row.Element]}:{row.Value}",
            _ => $"{item}"
        };

    /// <summary>
    /// What a filter or a projection announces as an element occurring more than once comes to reach beyond itself and a handler of the first announcement changes it, followed by a change of its rank and what the query holds
    /// </summary>
    static string Mixed(bool direct, bool select, int occurrences, int variant)
    {
        var partner = new SharedChangeRuns.EchoingPartnered(5);
        var a = new SharedChangeRuns.EchoingPartnered(3) { Partner = partner };
        var m = new SharedChangeRuns.EchoingPartnered(5) { Partner = partner };
        var b = new SharedChangeRuns.EchoingPartnered(9) { Partner = partner };
        var labels = new Dictionary<SharedChangeRuns.EchoingPartnered, string> { [a] = "a", [m] = "m", [b] = "b" };
        var items = new List<SharedChangeRuns.EchoingPartnered> { a, m, b };
        for (var i = 1; i < occurrences; ++i)
            items.Add(m);
        var source = new ObservableRangeCollection<SharedChangeRuns.EchoingPartnered>(items);
        using var sourceQuery = ElementObservation.Observer(direct).ObserveReadOnlyList(source);
        using var query = select ? (IDisposable)sourceQuery.ObserveSelect(element => new SharedChangeRuns.ProjectedRow(element, element.Rank + (element.Other == 0 ? 0 : element.Partner!.Rank))) : sourceQuery.ObserveWhere(element => element.Rank + (element.Other == 0 ? 0 : element.Partner!.Rank) > 6);
        ElementObservation.AssertObserves(query, direct);
        var log = new List<string> { string.Join(",", ((IEnumerable)query).Cast<object?>().Select(item => Describe(item, labels))) };
        var done = false;
        ((INotifyCollectionChanged)query).CollectionChanged += (_, e) =>
        {
            log.Add($"{e.Action} {e.OldStartingIndex}>{e.NewStartingIndex} [{string.Join(",", (e.OldItems?.Cast<object?>() ?? []).Select(item => Describe(item, labels)))}]>[{string.Join(",", (e.NewItems?.Cast<object?>() ?? []).Select(item => Describe(item, labels)))}]");
            if (!done)
            {
                done = true;
                if (variant == 2)
                    source.RemoveAt(3);
                if (variant == 4)
                    m.Rank = 2;
                else if (variant == 6)
                    m.Rank = 1;
                else
                {
                    m.Other = variant == 3 ? 2 : 0;
                    if (variant == 3)
                        m.Rank = 1;
                }
                log.Add("handled");
            }
        };
        m.Other = 1;
        log.Add("then");
        m.Rank = 10;
        log.Add(string.Join(",", ((IEnumerable)query).Cast<object?>().Select(item => Describe(item, labels))));
        return string.Join(" ", log);
    }

    [TestMethod]
    [DataRow(false, 2, 0)]
    [DataRow(true, 2, 0)]
    [DataRow(false, 3, 0)]
    [DataRow(true, 3, 0)]
    [DataRow(false, 2, 2)]
    [DataRow(true, 2, 2)]
    [DataRow(false, 3, 2)]
    [DataRow(true, 3, 2)]
    [DataRow(false, 2, 3)]
    [DataRow(true, 2, 3)]
    [DataRow(false, 2, 4)]
    [DataRow(true, 2, 4)]
    [DataRow(false, 2, 6)]
    [DataRow(true, 2, 6)]
    [DataRow(false, 3, 6)]
    public void AHandlersChangeWithinTheAnnouncementOfAnElementComingToBeMixedIsAnnouncedAsAQueryObservingEachElementAnnouncesIt(bool select, int occurrences, int variant) =>
        Assert.AreEqual(Mixed(false, select, occurrences, variant), Mixed(true, select, occurrences, variant));

    /// <summary>
    /// What a filter or a projection announces as a change of what it shares is taken and a handler of the first announcement makes an element occurring more than once reach beyond itself, followed by a change of its rank and what the query holds
    /// </summary>
    static string SharedParting(bool direct, bool select, int between, int partnerRank, int occurrences)
    {
        var shared = new ElementChangeClaims.Claimed(0);
        var partner = new SharedChangeRuns.EchoingPartnered(partnerRank);
        var a = new SharedChangeRuns.EchoingPartnered(5) { Partner = partner };
        var m = new SharedChangeRuns.EchoingPartnered(5) { Partner = partner };
        var z = new SharedChangeRuns.EchoingPartnered(7) { Partner = partner };
        var labels = new Dictionary<SharedChangeRuns.EchoingPartnered, string> { [a] = "a", [m] = "m", [z] = "z" };
        var fillers = Enumerable.Range(0, between).Select(i => new SharedChangeRuns.EchoingPartnered(10) { Partner = partner }).ToList();
        for (var i = 0; i < fillers.Count; ++i)
            labels[fillers[i]] = $"f{i}";
        var items = new[] { a, m, z }.Concat(fillers).ToList();
        for (var i = 1; i < occurrences; ++i)
            items.Add(m);
        var source = new ObservableRangeCollection<SharedChangeRuns.EchoingPartnered>(items);
        using var sourceQuery = ElementObservation.Observer(direct).ObserveReadOnlyList(source);
        using var query = select ? (IDisposable)sourceQuery.ObserveSelect(element => new SharedChangeRuns.ProjectedRow(element, element.Rank + (element.Other == 0 ? 0 : element.Partner!.Rank) > shared.Rank ? 1 : 0)) : sourceQuery.ObserveWhere(element => element.Rank + (element.Other == 0 ? 0 : element.Partner!.Rank) > shared.Rank);
        ElementObservation.AssertObserves(query, direct);
        var log = new List<string>();
        var done = false;
        ((INotifyCollectionChanged)query).CollectionChanged += (_, e) =>
        {
            log.Add($"{e.Action} {e.OldStartingIndex}>{e.NewStartingIndex} [{string.Join(",", (e.OldItems?.Cast<object?>() ?? []).Select(item => Describe(item, labels)))}]>[{string.Join(",", (e.NewItems?.Cast<object?>() ?? []).Select(item => Describe(item, labels)))}]");
            if (!done)
            {
                done = true;
                m.Other = 1;
                log.Add("handled");
            }
        };
        shared.Rank = 6;
        log.Add("then");
        m.Rank = 2;
        log.Add(string.Join(",", ((IEnumerable)query).Cast<object?>().Select(item => Describe(item, labels)).Where(label => !label.StartsWith('f'))));
        return string.Join(" ", log);
    }

    [TestMethod]
    [DataRow(false, 0, 5, 2)]
    [DataRow(false, 40, 5, 2)]
    [DataRow(false, 0, 0, 2)]
    [DataRow(false, 40, 0, 2)]
    [DataRow(false, 40, 5, 3)]
    [DataRow(true, 0, 5, 2)]
    [DataRow(true, 40, 5, 2)]
    [DataRow(true, 40, 0, 2)]
    [DataRow(true, 40, 5, 3)]
    public void AHandlersChangeWithinASharedChangeOfAnElementComingToBeMixedIsAnnouncedAsAQueryObservingEachElementAnnouncesIt(bool select, int between, int partnerRank, int occurrences) =>
        Assert.AreEqual(SharedParting(false, select, between, partnerRank, occurrences), SharedParting(true, select, between, partnerRank, occurrences));
}
