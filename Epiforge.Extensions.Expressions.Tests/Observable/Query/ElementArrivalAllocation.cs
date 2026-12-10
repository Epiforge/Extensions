namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// What a query observing its elements itself allocates as an element arrives, measured as what adding elements allocates with the query over the source beyond what it allocates without, so that an allocation the arrival path should not make is seen
/// </summary>
[TestClass]
public class ElementArrivalAllocation
{
    const int arrivals = 1000;

    static long AllocatedByArrivals(ObservableRangeCollection<ThrowsMidChange.Labeled> source, ThrowsMidChange.Labeled[] arriving)
    {
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < arriving.Length; ++i)
            source.Add(arriving[i]);
        return GC.GetAllocatedBytesForCurrentThread() - before;
    }

    static ThrowsMidChange.Labeled[] Arriving(string prefix)
    {
        var arriving = new ThrowsMidChange.Labeled[arrivals];
        for (var i = 0; i < arriving.Length; ++i)
            arriving[i] = new ThrowsMidChange.Labeled($"{prefix}{i}", i);
        return arriving;
    }

    [TestMethod]
    [DataRow("where", 176, 200)]
    [DataRow("select", 240, 264)]
    public void AnArrivingElementAllocatesWithinItsCeiling(string kind, int ceiling, int ceilingWithoutDynamicCode)
    {
        var bare = new ObservableRangeCollection<ThrowsMidChange.Labeled>();
        AllocatedByArrivals(bare, Arriving("w"));
        bare.Clear();
        var without = AllocatedByArrivals(bare, Arriving("b"));
        var source = new ObservableRangeCollection<ThrowsMidChange.Labeled>();
        using var sourceQuery = ElementObservation.Observer(true).ObserveReadOnlyList(source);
        using var query = kind == "where" ? (IDisposable)sourceQuery.ObserveWhere(labeled => labeled.Rank >= 0) : sourceQuery.ObserveSelect(labeled => labeled.Rank);
        AllocatedByArrivals(source, Arriving("w"));
        source.Clear();
        var with = AllocatedByArrivals(source, Arriving("q"));
        var perArrival = (with - without) / (double)arrivals;
        var allowed = RuntimeFeature.IsDynamicCodeSupported ? ceiling : ceilingWithoutDynamicCode;
        Assert.IsTrue(perArrival <= allowed, $"an element arriving at a {kind} observing its elements itself allocated {perArrival:0.0} B, more than the {allowed} B it may");
    }

    [TestMethod]
    [DataRow("first", 328, 328)]
    [DataRow("again", 176, 176)]
    public void AnElementArrivingAtAnOrderingAllocatesWithinItsCeiling(string occurrence, int ceiling, int ceilingWithoutDynamicCode)
    {
        var bare = new ObservableRangeCollection<ThrowsMidChange.Labeled>();
        AllocatedByArrivals(bare, Arriving("w"));
        bare.Clear();
        var arrivingAtBare = Arriving("b");
        if (occurrence == "again")
            bare.AddRange(arrivingAtBare);
        var without = AllocatedByArrivals(bare, arrivingAtBare);
        var source = new ObservableRangeCollection<ThrowsMidChange.Labeled>();
        using var sourceQuery = ElementObservation.Observer(true).ObserveReadOnlyList(source);
        using var query = sourceQuery.ObserveOrderBy(labeled => (IComparable)labeled.Rank);
        AllocatedByArrivals(source, Arriving("w"));
        source.Clear();
        var arriving = Arriving("q");
        if (occurrence == "again")
            source.AddRange(arriving);
        var with = AllocatedByArrivals(source, arriving);
        var perArrival = (with - without) / (double)arrivals;
        var allowed = RuntimeFeature.IsDynamicCodeSupported ? ceiling : ceilingWithoutDynamicCode;
        Assert.IsTrue(perArrival <= allowed, $"an element arriving {(occurrence == "again" ? "again " : string.Empty)}at an ordering observing its elements itself allocated {perArrival:0.0} B, more than the {allowed} B it may");
    }
}
