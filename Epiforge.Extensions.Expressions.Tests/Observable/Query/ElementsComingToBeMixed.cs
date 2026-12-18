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
    public void AHandlersChangeWithinTheAnnouncementOfAnElementComingToBeMixedIsAnnouncedAsAQueryObservingEachElementAnnouncesIt(bool select, int occurrences, int variant)
    {
        var announcedByEach = Mixed(false, select, occurrences, variant);
        Assert.AreEqual((select, occurrences, variant) switch
        {
            (false, 2, 0) => "b Add -1>0 []>[m] handled Add -1>2 []>[m] Remove 0>-1 [m]>[] Remove 1>-1 [m]>[] then Add -1>0 []>[m] Add -1>2 []>[m] m,b,m",
            (false, 2, 2) => "b Add -1>0 []>[m] handled Add -1>2 []>[m] Remove 2>-1 [m]>[] Remove 0>-1 [m]>[] then Add -1>0 []>[m] m,b",
            (false, 2, 3) => "b Add -1>0 []>[m] handled Add -1>2 []>[m] Remove 0>-1 [m]>[] Remove 1>-1 [m]>[] then Add -1>0 []>[m] Add -1>2 []>[m] m,b,m",
            (false, 2, 6) => "b Add -1>0 []>[m] handled Add -1>2 []>[m] Remove 0>-1 [m]>[] Remove 1>-1 [m]>[] then Add -1>0 []>[m] Add -1>2 []>[m] m,b,m",
            (false, 3, 0) => "b Add -1>0 []>[m] handled Add -1>2 []>[m] Add -1>3 []>[m] Remove 0>-1 [m]>[] Remove 1>-1 [m]>[] Remove 1>-1 [m]>[] then Add -1>0 []>[m] Add -1>2 []>[m] Add -1>3 []>[m] m,b,m,m",
            (false, 3, 2) => "b Add -1>0 []>[m] handled Add -1>2 []>[m] Add -1>3 []>[m] Remove 2>-1 [m]>[] Remove 0>-1 [m]>[] Remove 1>-1 [m]>[] then Add -1>0 []>[m] Add -1>2 []>[m] m,b,m",
            (false, 3, 6) => "b Add -1>0 []>[m] handled Add -1>2 []>[m] Add -1>3 []>[m] Remove 0>-1 [m]>[] Remove 1>-1 [m]>[] Remove 1>-1 [m]>[] then Add -1>0 []>[m] Add -1>2 []>[m] Add -1>3 []>[m] m,b,m,m",
            (true, 2, 0) => "a:3,m:5,b:9,m:5 Replace 1>1 [m:5]>[m:10] handled Replace 3>3 [m:5]>[m:10] Replace 1>1 [m:10]>[m:5] Replace 3>3 [m:10]>[m:5] then Replace 1>1 [m:5]>[m:10] Replace 3>3 [m:5]>[m:10] a:3,m:10,b:9,m:10",
            (true, 2, 2) => "a:3,m:5,b:9,m:5 Replace 1>1 [m:5]>[m:10] handled Replace 3>3 [m:5]>[m:10] Remove 3>-1 [m:10]>[] Replace 1>1 [m:10]>[m:5] then Replace 1>1 [m:5]>[m:10] a:3,m:10,b:9",
            (true, 2, 3) => "a:3,m:5,b:9,m:5 Replace 1>1 [m:5]>[m:10] handled Replace 3>3 [m:5]>[m:10] Replace 1>1 [m:10]>[m:6] Replace 3>3 [m:10]>[m:6] Replace 1>1 [m:6]>[m:6] Replace 3>3 [m:6]>[m:6] then Replace 1>1 [m:6]>[m:15] Replace 3>3 [m:6]>[m:15] a:3,m:15,b:9,m:15",
            (true, 2, 4) => "a:3,m:5,b:9,m:5 Replace 1>1 [m:5]>[m:10] handled Replace 3>3 [m:5]>[m:10] Replace 1>1 [m:10]>[m:7] Replace 3>3 [m:10]>[m:7] then Replace 1>1 [m:7]>[m:15] Replace 3>3 [m:7]>[m:15] a:3,m:15,b:9,m:15",
            (true, 2, 6) => "a:3,m:5,b:9,m:5 Replace 1>1 [m:5]>[m:10] handled Replace 3>3 [m:5]>[m:10] Replace 1>1 [m:10]>[m:6] Replace 3>3 [m:10]>[m:6] then Replace 1>1 [m:6]>[m:15] Replace 3>3 [m:6]>[m:15] a:3,m:15,b:9,m:15",
            (true, 3, 0) => "a:3,m:5,b:9,m:5,m:5 Replace 1>1 [m:5]>[m:10] handled Replace 3>3 [m:5]>[m:10] Replace 4>4 [m:5]>[m:10] Replace 1>1 [m:10]>[m:5] Replace 3>3 [m:10]>[m:5] Replace 4>4 [m:10]>[m:5] then Replace 1>1 [m:5]>[m:10] Replace 3>3 [m:5]>[m:10] Replace 4>4 [m:5]>[m:10] a:3,m:10,b:9,m:10,m:10",
            (true, 3, 2) => "a:3,m:5,b:9,m:5,m:5 Replace 1>1 [m:5]>[m:10] handled Replace 3>3 [m:5]>[m:10] Replace 4>4 [m:5]>[m:10] Remove 3>-1 [m:10]>[] Replace 1>1 [m:10]>[m:5] Replace 3>3 [m:10]>[m:5] then Replace 1>1 [m:5]>[m:10] Replace 3>3 [m:5]>[m:10] a:3,m:10,b:9,m:10",
            _ => announcedByEach
        }, Mixed(true, select, occurrences, variant));
    }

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
    public void AHandlersChangeWithinASharedChangeOfAnElementComingToBeMixedIsAnnouncedAsAQueryObservingEachElementAnnouncesIt(bool select, int between, int partnerRank, int occurrences)
    {
        var announcedByEach = SharedParting(false, select, between, partnerRank, occurrences);
        Assert.AreEqual((select, between, partnerRank, occurrences) switch
        {
            (true, 0, 5, 2) => "Replace 0>0 [a:1]>[a:0] handled Replace 1>1 [m:1]>[m:1] Replace 3>3 [m:1]>[m:1] Replace 2>2 [z:1]>[z:1] Replace 1>1 [m:1]>[m:1] Replace 3>3 [m:1]>[m:1] then Replace 1>1 [m:1]>[m:1] Replace 3>3 [m:1]>[m:1] a:0,m:1,z:1,m:1",
            (true, 40, 0, 2) => "Replace 0>0 [a:1]>[a:0] handled Replace 1>1 [m:1]>[m:0] Replace 43>43 [m:1]>[m:0] Replace 2>2 [z:1]>[z:1] Replace 3>3 [f0:1]>[f0:1] Replace 4>4 [f1:1]>[f1:1] Replace 5>5 [f2:1]>[f2:1] Replace 6>6 [f3:1]>[f3:1] Replace 7>7 [f4:1]>[f4:1] Replace 8>8 [f5:1]>[f5:1] Replace 9>9 [f6:1]>[f6:1] Replace 10>10 [f7:1]>[f7:1] Replace 11>11 [f8:1]>[f8:1] Replace 12>12 [f9:1]>[f9:1] Replace 13>13 [f10:1]>[f10:1] Replace 14>14 [f11:1]>[f11:1] Replace 15>15 [f12:1]>[f12:1] Replace 16>16 [f13:1]>[f13:1] Replace 17>17 [f14:1]>[f14:1] Replace 18>18 [f15:1]>[f15:1] Replace 19>19 [f16:1]>[f16:1] Replace 20>20 [f17:1]>[f17:1] Replace 21>21 [f18:1]>[f18:1] Replace 22>22 [f19:1]>[f19:1] Replace 23>23 [f20:1]>[f20:1] Replace 24>24 [f21:1]>[f21:1] Replace 25>25 [f22:1]>[f22:1] Replace 26>26 [f23:1]>[f23:1] Replace 27>27 [f24:1]>[f24:1] Replace 28>28 [f25:1]>[f25:1] Replace 29>29 [f26:1]>[f26:1] Replace 30>30 [f27:1]>[f27:1] Replace 31>31 [f28:1]>[f28:1] Replace 32>32 [f29:1]>[f29:1] Replace 33>33 [f30:1]>[f30:1] Replace 34>34 [f31:1]>[f31:1] Replace 35>35 [f32:1]>[f32:1] Replace 36>36 [f33:1]>[f33:1] Replace 37>37 [f34:1]>[f34:1] Replace 38>38 [f35:1]>[f35:1] Replace 39>39 [f36:1]>[f36:1] Replace 40>40 [f37:1]>[f37:1] Replace 41>41 [f38:1]>[f38:1] Replace 42>42 [f39:1]>[f39:1] Replace 1>1 [m:0]>[m:0] Replace 43>43 [m:0]>[m:0] then Replace 1>1 [m:0]>[m:0] Replace 43>43 [m:0]>[m:0] a:0,m:0,z:1,m:0",
            (true, 40, 5, 2) => "Replace 0>0 [a:1]>[a:0] handled Replace 1>1 [m:1]>[m:1] Replace 43>43 [m:1]>[m:1] Replace 2>2 [z:1]>[z:1] Replace 3>3 [f0:1]>[f0:1] Replace 4>4 [f1:1]>[f1:1] Replace 5>5 [f2:1]>[f2:1] Replace 6>6 [f3:1]>[f3:1] Replace 7>7 [f4:1]>[f4:1] Replace 8>8 [f5:1]>[f5:1] Replace 9>9 [f6:1]>[f6:1] Replace 10>10 [f7:1]>[f7:1] Replace 11>11 [f8:1]>[f8:1] Replace 12>12 [f9:1]>[f9:1] Replace 13>13 [f10:1]>[f10:1] Replace 14>14 [f11:1]>[f11:1] Replace 15>15 [f12:1]>[f12:1] Replace 16>16 [f13:1]>[f13:1] Replace 17>17 [f14:1]>[f14:1] Replace 18>18 [f15:1]>[f15:1] Replace 19>19 [f16:1]>[f16:1] Replace 20>20 [f17:1]>[f17:1] Replace 21>21 [f18:1]>[f18:1] Replace 22>22 [f19:1]>[f19:1] Replace 23>23 [f20:1]>[f20:1] Replace 24>24 [f21:1]>[f21:1] Replace 25>25 [f22:1]>[f22:1] Replace 26>26 [f23:1]>[f23:1] Replace 27>27 [f24:1]>[f24:1] Replace 28>28 [f25:1]>[f25:1] Replace 29>29 [f26:1]>[f26:1] Replace 30>30 [f27:1]>[f27:1] Replace 31>31 [f28:1]>[f28:1] Replace 32>32 [f29:1]>[f29:1] Replace 33>33 [f30:1]>[f30:1] Replace 34>34 [f31:1]>[f31:1] Replace 35>35 [f32:1]>[f32:1] Replace 36>36 [f33:1]>[f33:1] Replace 37>37 [f34:1]>[f34:1] Replace 38>38 [f35:1]>[f35:1] Replace 39>39 [f36:1]>[f36:1] Replace 40>40 [f37:1]>[f37:1] Replace 41>41 [f38:1]>[f38:1] Replace 42>42 [f39:1]>[f39:1] Replace 1>1 [m:1]>[m:1] Replace 43>43 [m:1]>[m:1] then Replace 1>1 [m:1]>[m:1] Replace 43>43 [m:1]>[m:1] a:0,m:1,z:1,m:1",
            (true, 40, 5, 3) => "Replace 0>0 [a:1]>[a:0] handled Replace 1>1 [m:1]>[m:1] Replace 43>43 [m:1]>[m:1] Replace 44>44 [m:1]>[m:1] Replace 2>2 [z:1]>[z:1] Replace 3>3 [f0:1]>[f0:1] Replace 4>4 [f1:1]>[f1:1] Replace 5>5 [f2:1]>[f2:1] Replace 6>6 [f3:1]>[f3:1] Replace 7>7 [f4:1]>[f4:1] Replace 8>8 [f5:1]>[f5:1] Replace 9>9 [f6:1]>[f6:1] Replace 10>10 [f7:1]>[f7:1] Replace 11>11 [f8:1]>[f8:1] Replace 12>12 [f9:1]>[f9:1] Replace 13>13 [f10:1]>[f10:1] Replace 14>14 [f11:1]>[f11:1] Replace 15>15 [f12:1]>[f12:1] Replace 16>16 [f13:1]>[f13:1] Replace 17>17 [f14:1]>[f14:1] Replace 18>18 [f15:1]>[f15:1] Replace 19>19 [f16:1]>[f16:1] Replace 20>20 [f17:1]>[f17:1] Replace 21>21 [f18:1]>[f18:1] Replace 22>22 [f19:1]>[f19:1] Replace 23>23 [f20:1]>[f20:1] Replace 24>24 [f21:1]>[f21:1] Replace 25>25 [f22:1]>[f22:1] Replace 26>26 [f23:1]>[f23:1] Replace 27>27 [f24:1]>[f24:1] Replace 28>28 [f25:1]>[f25:1] Replace 29>29 [f26:1]>[f26:1] Replace 30>30 [f27:1]>[f27:1] Replace 31>31 [f28:1]>[f28:1] Replace 32>32 [f29:1]>[f29:1] Replace 33>33 [f30:1]>[f30:1] Replace 34>34 [f31:1]>[f31:1] Replace 35>35 [f32:1]>[f32:1] Replace 36>36 [f33:1]>[f33:1] Replace 37>37 [f34:1]>[f34:1] Replace 38>38 [f35:1]>[f35:1] Replace 39>39 [f36:1]>[f36:1] Replace 40>40 [f37:1]>[f37:1] Replace 41>41 [f38:1]>[f38:1] Replace 42>42 [f39:1]>[f39:1] Replace 1>1 [m:1]>[m:1] Replace 43>43 [m:1]>[m:1] Replace 44>44 [m:1]>[m:1] then Replace 1>1 [m:1]>[m:1] Replace 43>43 [m:1]>[m:1] Replace 44>44 [m:1]>[m:1] a:0,m:1,z:1,m:1,m:1",
            _ => announcedByEach
        }, SharedParting(true, select, between, partnerRank, occurrences));
    }
}
