namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// A projection given a change which moves several of its places, an element occurring more than once or what its selector shares, where a handler or a getter changes an element meanwhile, compared between a projection observing its elements itself and one building an observation of each
/// </summary>
[TestClass]
public class ProjectionTakes
{
    static void AssertAlike(Func<bool, string> announcements) =>
        Assert.AreEqual(announcements(false), announcements(true), "observing its elements itself, the projection did not announce what one observing each element announces, in its order");

    static void AssertAlike(string? announcedDirectly, Func<bool, string> announcements)
    {
        if (announcedDirectly is null)
        {
            AssertAlike(announcements);
            return;
        }
        announcements(false);
        Assert.AreEqual(announcedDirectly, announcements(true), "observing its elements itself, the projection did not announce, in its order, what it announces taking each change at its turn");
    }

    /// <summary>
    /// What a projection of elements to a new row each time announces, in order, as an element occurring twice changes its rank and a handler of the first announcement does what is specified, followed by what it holds
    /// </summary>
    static string TwiceAnnouncements(bool observesElementsDirectly, Action<Dictionary<string, SharedChangeRuns.EchoingPartnered>> onFirst)
    {
        var byLabel = new Dictionary<string, SharedChangeRuns.EchoingPartnered>
        {
            ["a"] = new(3),
            ["m"] = new(5),
            ["b"] = new(9)
        };
        var labels = byLabel.ToDictionary(pair => pair.Value, pair => pair.Key);
        var source = new ObservableRangeCollection<SharedChangeRuns.EchoingPartnered>(new[] { byLabel["a"], byLabel["m"], byLabel["b"], byLabel["m"] });
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        using var query = sourceQuery.ObserveSelect(element => new SharedChangeRuns.ProjectedRow(element, element.Rank));
        ElementObservation.AssertObserves(query, observesElementsDirectly);
        string Describe(SharedChangeRuns.ProjectedRow? row) =>
            row is null ? "none" : $"{labels[row.Element]}:{row.Value}";
        var log = new List<string>();
        var done = false;
        query.CollectionChanged += (_, e) =>
        {
            log.Add($"{e.Action} {e.OldStartingIndex}>{e.NewStartingIndex} [{string.Join(",", (e.OldItems?.Cast<SharedChangeRuns.ProjectedRow?>() ?? []).Select(Describe))}]>[{string.Join(",", (e.NewItems?.Cast<SharedChangeRuns.ProjectedRow?>() ?? []).Select(Describe))}]");
            if (!done)
            {
                done = true;
                onFirst(byLabel);
            }
        };
        byLabel["m"].Rank = 10;
        log.Add(string.Join(",", query.Select(Describe)));
        return string.Join(" ", log);
    }

    [TestMethod]
    [DataRow(7)]
    [DataRow(10)]
    public void AHandlersChangeWithinTheAnnouncementOfAnElementOccurringTwiceIsAnnouncedAsAProjectionObservingEachElementAnnouncesIt(int changedRank) =>
        AssertAlike(changedRank switch
        {
            10 => "Replace 1>1 [m:5]>[m:10] Replace 3>3 [m:5]>[m:10] Replace 1>1 [m:10]>[m:10] Replace 3>3 [m:10]>[m:10] a:3,m:10,b:9,m:10",
            7 => "Replace 1>1 [m:5]>[m:10] Replace 3>3 [m:5]>[m:10] Replace 1>1 [m:10]>[m:7] Replace 3>3 [m:10]>[m:7] a:3,m:7,b:9,m:7",
            _ => null
        }, direct => TwiceAnnouncements(direct, byLabel => byLabel["m"].Rank = changedRank));

    [TestMethod]
    public void AHandlersChangeOfAnotherElementWithinTheAnnouncementOfAnElementOccurringTwiceIsAnnouncedAsAProjectionObservingEachElementAnnouncesIt() =>
        AssertAlike("Replace 1>1 [m:5]>[m:10] Replace 3>3 [m:5]>[m:10] Replace 2>2 [b:9]>[b:1] a:3,m:10,b:1,m:10", direct => TwiceAnnouncements(direct, byLabel => byLabel["b"].Rank = 1));

    /// <summary>
    /// What a projection of labeled elements to whether their rank passes a shared rank announces, in order, as the shared rank changes and a handler of the first announcement and a getter do what is specified, followed by what it holds
    /// </summary>
    static string SharedAnnouncements(bool observesElementsDirectly, string[] labels, Action<Dictionary<string, SharedChangeRuns.Counted>>? onFirst, Action<Dictionary<string, SharedChangeRuns.Counted>>? before = null)
    {
        var shared = new ElementChangeClaims.Claimed(0);
        var byLabel = new Dictionary<string, SharedChangeRuns.Counted>();
        var elements = new List<SharedChangeRuns.Counted>();
        foreach (var label in labels)
        {
            if (!byLabel.TryGetValue(label, out var element))
                byLabel[label] = element = new(label, 5);
            elements.Add(element);
        }
        var source = new ObservableRangeCollection<SharedChangeRuns.Counted>(elements);
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        using var query = sourceQuery.ObserveSelect(counted => $"{counted.Label}:{(counted.Rank > shared.Rank ? 1 : 0)}");
        ElementObservation.AssertObserves(query, observesElementsDirectly);
        var log = new List<string>();
        var done = false;
        query.CollectionChanged += (_, e) =>
        {
            log.Add($"{e.Action} {e.OldStartingIndex}>{e.NewStartingIndex} [{string.Join(",", e.OldItems?.Cast<string?>() ?? [])}]>[{string.Join(",", e.NewItems?.Cast<string?>() ?? [])}]");
            if (!done && onFirst is not null)
            {
                done = true;
                onFirst(byLabel);
            }
        };
        before?.Invoke(byLabel);
        shared.Rank = 6;
        log.Add(query.OperationFault is null ? "no fault" : "fault");
        log.Add(string.Join(",", query));
        return string.Join(" ", log);
    }

    [TestMethod]
    [DataRow(4)]
    [DataRow(10)]
    public void AHandlersChangeOfAnElementOccurringTwiceInASharedChangeIsAnnouncedAsAProjectionObservingEachElementAnnouncesIt(int changedRank) =>
        AssertAlike(changedRank switch
        {
            4 => "Replace 0>0 [a:1]>[a:0] Replace 1>1 [m:1]>[m:0] Replace 3>3 [m:1]>[m:0] Replace 2>2 [b:1]>[b:0] Replace 4>4 [c:1]>[c:0] no fault a:0,m:0,b:0,m:0,c:0",
            _ => null
        }, direct => SharedAnnouncements(direct, ["a", "m", "b", "m", "c"], byLabel => byLabel["m"].Rank = changedRank));

    [TestMethod]
    [DataRow(1)]
    [DataRow(38)]
    public void AGettersChangeOfALaterPlaceInASharedChangeIsAnnouncedAsAProjectionObservingEachElementAnnouncesIt(int later) =>
        AssertAlike(direct => SharedAnnouncements(direct, [.. Enumerable.Range(0, 40).Select(i => $"f{i}")], null, byLabel => byLabel["f0"].OnNextRankRead(() => byLabel[$"f{later + 1}"].Rank = 10)));

    [TestMethod]
    public void AHandlersChangeOfAPlaceFarDownASharedChangeLeavingItAsTheChangeMadeItKeepsItsTurn() =>
        AssertAlike(direct => SharedAnnouncements(direct, [.. Enumerable.Range(0, 40).Select(i => $"f{i}")], byLabel => byLabel["f38"].Rank = 4));

    [TestMethod]
    public void AProjectionAsksOnceForEachOccurrenceWhetherItsResultIsTheOneItHasAsAnElementOccurringTwiceChanges()
    {
        var tally = new ResultComparisonCounts.Tally();
        var twice = new ResultComparisonCounts.Ranked(2, tally);
        var source = new ObservableRangeCollection<ResultComparisonCounts.Ranked>(new[] { new ResultComparisonCounts.Ranked(1, tally), twice, new ResultComparisonCounts.Ranked(3, tally), twice });
        using var sourceQuery = ElementObservation.Observer(true).ObserveReadOnlyList(source);
        using var query = sourceQuery.ObserveSelect(ranked => ranked.Result);
        ElementObservation.AssertObserves(query, true);
        var askedBefore = tally.Asked;
        twice.Rank = 5;
        var asked = tally.Asked - askedBefore;
        Assert.AreEqual("1,5,3,5", string.Join(",", query.Select(result => result.Value)), "the projection did not take the change");
        Assert.AreEqual(1, asked, "the projection did not ask once for the element whether its result is the one it has");
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void AGetterChangingItsOwnElementAsASharedChangeEvaluatesItIsProjectedAsTheSourceIs(bool observesElementsDirectly)
    {
        var shared = new ElementChangeClaims.Claimed(0);
        var x = new ElementChangeClaims.Claimed(2);
        var source = new ObservableRangeCollection<ElementChangeClaims.Claimed>(new[] { new ElementChangeClaims.Claimed(1), x, new ElementChangeClaims.Claimed(3) });
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        using var query = sourceQuery.ObserveSelect(claimed => claimed.Other + claimed.Rank + shared.Rank);
        ElementObservation.AssertObserves(query, observesElementsDirectly);
        x.ReenterOnRankRead(5);
        shared.Rank = 10;
        CollectionAssert.AreEqual(source.Select(claimed => claimed.Other + claimed.Rank + shared.Rank).ToList(), query.ToList(), "the projection does not hold what its source does once a getter changed its own element as a shared change evaluated it");
    }

    /// <summary>
    /// What a projection of labeled elements to their rank against a shared rank announces, in order, as the shared rank changes and a handler of the first announcement adds an element twice and changes it, a getter read for it then changing a place the shared change has waiting, followed by what it holds
    /// </summary>
    static string NestedTakeAnnouncements(bool observesElementsDirectly)
    {
        var shared = new ElementChangeClaims.Claimed(0);
        var byLabel = new Dictionary<string, SharedChangeRuns.Counted>();
        foreach (var label in new[] { "a", "b", "g", "c", "e" })
            byLabel[label] = new(label, 5);
        var source = new ObservableRangeCollection<SharedChangeRuns.Counted>(new[] { byLabel["a"], byLabel["b"], byLabel["g"], byLabel["c"] });
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        using var query = sourceQuery.ObserveSelect(counted => $"{counted.Label}:{counted.Rank - shared.Rank}");
        ElementObservation.AssertObserves(query, observesElementsDirectly);
        var log = new List<string>();
        var done = false;
        query.CollectionChanged += (_, e) =>
        {
            log.Add($"{e.Action} {e.OldStartingIndex}>{e.NewStartingIndex} [{string.Join(",", e.OldItems?.Cast<string?>() ?? [])}]>[{string.Join(",", e.NewItems?.Cast<string?>() ?? [])}]");
            if (!done)
            {
                done = true;
                source.AddRange(new[] { byLabel["e"], byLabel["e"] });
                byLabel["e"].OnNextRankRead(() => byLabel["g"].Rank = 3);
                byLabel["e"].Rank = 20;
            }
        };
        shared.Rank = 6;
        log.Add(string.Join(",", query));
        return string.Join(" ", log);
    }

    [TestMethod]
    [DataRow(false, "Replace 0>0 [a:5]>[a:-1] Add -1>4 []>[e:-1,e:-1] Replace 2>2 [g:5]>[g:-3] Replace 4>4 [e:-1]>[e:14] Replace 5>5 [e:-1]>[e:14] Replace 1>1 [b:5]>[b:-1] Replace 3>3 [c:5]>[c:-1] a:-1,b:-1,g:-3,c:-1,e:14,e:14")]
    [DataRow(true, "Replace 0>0 [a:5]>[a:-1] Replace 1>1 [b:5]>[b:-1] Replace 2>2 [g:5]>[g:-1] Replace 3>3 [c:5]>[c:-1] Add -1>4 []>[e:14,e:14] Replace 2>2 [g:-1]>[g:-3] a:-1,b:-1,g:-3,c:-1,e:14,e:14")]
    public void AChangeOfAWaitingPlaceMadeWithinATakeAHandlerOfASharedChangeBeganIsAnnouncedAtOnceByAnObservationOfEachElementAndAtItsTurnObservingElementsDirectlyAsTheExceptionForCodeOutsideTheTakeAllows(bool observesElementsDirectly, string announced) =>
        Assert.AreEqual(announced, NestedTakeAnnouncements(observesElementsDirectly), "a change of a place a shared change has waiting, made by a getter within a take of an element a handler of that change began, was not announced at once by an observation of each element, or at its turn observing elements directly, as the exception for code outside the take allows");

    /// <summary>
    /// What a projection announces whose selector yields the shared rank for the element labeled d and an element's rank against the shared rank for the rest, as the shared rank changes while a getter read for b changes d's rank, which d's selector does not read, d standing first or the specified number of places after c, followed by what it holds
    /// </summary>
    static string UnheededAnnouncements(bool observesElementsDirectly, int between, bool first)
    {
        var shared = new ElementChangeClaims.Claimed(0);
        var elements = new List<SharedChangeRuns.Counted> { new("a", 5), new("b", 5), new("c", 5) };
        elements.AddRange(Enumerable.Range(0, between).Select(i => new SharedChangeRuns.Counted($"f{i}", 20)));
        elements.Insert(first ? 0 : elements.Count, new("d", 5));
        var byLabel = elements.ToDictionary(counted => counted.Label);
        var source = new ObservableRangeCollection<SharedChangeRuns.Counted>(elements);
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        using var query = sourceQuery.ObserveSelect(counted => counted.Label == "d" ? shared.Rank : counted.Rank - shared.Rank);
        ElementObservation.AssertObserves(query, observesElementsDirectly);
        var log = new List<string>();
        query.CollectionChanged += (_, e) => log.Add($"{e.Action} {e.OldStartingIndex}>{e.NewStartingIndex} [{string.Join(",", e.OldItems?.Cast<int>() ?? [])}]>[{string.Join(",", e.NewItems?.Cast<int>() ?? [])}]");
        byLabel["b"].OnNextRankRead(() => byLabel["d"].Rank = 10);
        shared.Rank = 6;
        log.Add(string.Join(",", query));
        return string.Join(" ", log);
    }

    [TestMethod]
    [DataRow(0, false)]
    [DataRow(40, false)]
    [DataRow(0, true)]
    public void AProjectionsSharedChangeWhereAGetterChangesAMemberAWaitingSelectorDoesNotRead(int between, bool first) =>
        AssertAlike(direct => UnheededAnnouncements(direct, between, first));

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AMirrorOfAProjectionsAnnouncementsHoldsWhatItDoesOnceAGetterChangesAWaitingPlaceWithinATakeAHandlerOfASharedChangeBegan(bool observesElementsDirectly)
    {
        var shared = new ElementChangeClaims.Claimed(0);
        var byLabel = new Dictionary<string, SharedChangeRuns.Counted>();
        foreach (var label in new[] { "a", "b", "g", "c", "e" })
            byLabel[label] = new(label, 5);
        var source = new ObservableRangeCollection<SharedChangeRuns.Counted>(new[] { byLabel["a"], byLabel["b"], byLabel["g"], byLabel["c"] });
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        using var query = sourceQuery.ObserveSelect(counted => $"{counted.Label}:{counted.Rank - shared.Rank}");
        ElementObservation.AssertObserves(query, observesElementsDirectly);
        var mirror = new AnnouncementMirror<string>(query, projected => projected);
        var log = new List<string>();
        var done = false;
        query.CollectionChanged += (_, e) =>
        {
            mirror.Apply(e, query);
            log.Add($"{e.Action} {e.OldStartingIndex}>{e.NewStartingIndex} [{string.Join(",", e.OldItems?.Cast<string?>() ?? [])}]>[{string.Join(",", e.NewItems?.Cast<string?>() ?? [])}]");
            if (!done)
            {
                done = true;
                source.AddRange(new[] { byLabel["e"], byLabel["e"] });
                byLabel["e"].OnNextRankRead(() => byLabel["g"].Rank = 3);
                byLabel["e"].Rank = 20;
            }
        };
        shared.Rank = 6;
        var held = string.Join(",", query);
        var announced = string.Join(" ", log);
        Console.WriteLine($"{(observesElementsDirectly ? "observing elements directly" : "by an observation of each element")}: {announced} => held {held}, mirror {mirror.Held}");
        Assert.IsNull(mirror.Divergence, $"the announcements disagreed with what a mirror of them held: {mirror.Divergence}; announced {announced}");
        Assert.AreEqual(held, mirror.Held, $"a mirror of the announcements does not hold what the projection does; announced {announced}");
    }
}
