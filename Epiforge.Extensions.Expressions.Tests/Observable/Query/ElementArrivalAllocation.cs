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

    static long AllocatedByAnotherOccurrenceComingAndGoing(ObservableRangeCollection<ThrowsMidChange.Labeled> source, ThrowsMidChange.Labeled element)
    {
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < arrivals; ++i)
        {
            source.Add(element);
            source.RemoveAt(source.Count - 1);
        }
        return GC.GetAllocatedBytesForCurrentThread() - before;
    }

    [TestMethod]
    [DataRow(224, 248)]
    public void AnotherOccurrenceComingAndGoingAllocatesWithinItsCeiling(int ceiling, int ceilingWithoutDynamicCode)
    {
        var bare = new ObservableRangeCollection<ThrowsMidChange.Labeled>(Arriving("b"));
        AllocatedByAnotherOccurrenceComingAndGoing(bare, bare[0]);
        var without = AllocatedByAnotherOccurrenceComingAndGoing(bare, bare[0]);
        var source = new ObservableRangeCollection<ThrowsMidChange.Labeled>(Arriving("q"));
        using var sourceQuery = ElementObservation.Observer(true).ObserveReadOnlyList(source);
        using var query = sourceQuery.ObserveWhere(labeled => labeled.Rank >= 0);
        ElementObservation.AssertObserves(query, true);
        AllocatedByAnotherOccurrenceComingAndGoing(source, source[0]);
        var with = AllocatedByAnotherOccurrenceComingAndGoing(source, source[0]);
        var perOccurrence = (with - without) / (double)arrivals;
        var allowed = RuntimeFeature.IsDynamicCodeSupported ? ceiling : ceilingWithoutDynamicCode;
        Assert.IsTrue(perOccurrence <= allowed, $"another occurrence of an element coming to and going from a where observing its elements itself allocated {perOccurrence:0.0} B, more than the {allowed} B it may");
    }

    static long AllocatedByAnElementComingAndGoing(ObservableRangeCollection<ThrowsMidChange.Labeled> source, ThrowsMidChange.Labeled element, int times)
    {
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < times; ++i)
        {
            source.Add(element);
            source.RemoveAt(source.Count - 1);
        }
        return GC.GetAllocatedBytesForCurrentThread() - before;
    }

    [TestMethod]
    [DataRow(224, 248)]
    public void AnElementComingAndGoingAllocatesWithinItsCeiling(int ceiling, int ceilingWithoutDynamicCode)
    {
        const int times = 10_000;
        var coming = new ThrowsMidChange.Labeled("c", arrivals);
        var bare = new ObservableRangeCollection<ThrowsMidChange.Labeled>(Arriving("b"));
        AllocatedByAnElementComingAndGoing(bare, coming, times);
        var without = AllocatedByAnElementComingAndGoing(bare, coming, times);
        var source = new ObservableRangeCollection<ThrowsMidChange.Labeled>(Arriving("q"));
        using var sourceQuery = ElementObservation.Observer(true).ObserveReadOnlyList(source);
        using var query = sourceQuery.ObserveWhere(labeled => labeled.Rank >= 0);
        ElementObservation.AssertObserves(query, true);
        AllocatedByAnElementComingAndGoing(source, coming, times);
        var with = AllocatedByAnElementComingAndGoing(source, coming, times);
        var perVisit = (with - without) / (double)times;
        var allowed = RuntimeFeature.IsDynamicCodeSupported ? ceiling : ceilingWithoutDynamicCode;
        Assert.IsTrue(perVisit <= allowed, $"an element coming to and going from a where observing its elements itself allocated {perVisit:0.0} B, more than the {allowed} B it may");
    }

    [TestMethod]
    [DataRow(272, 288)]
    public void BuildingAWhereOverItsElementsAllocatesWithinItsCeiling(int ceiling, int ceilingWithoutDynamicCode)
    {
        var source = new ObservableRangeCollection<ThrowsMidChange.Labeled>(Arriving("b"));
        using var sourceQuery = ElementObservation.Observer(true).ObserveReadOnlyList(source);
        sourceQuery.ObserveWhere(labeled => labeled.Rank >= 0).Dispose();
        var before = GC.GetAllocatedBytesForCurrentThread();
        var query = sourceQuery.ObserveWhere(labeled => labeled.Rank >= 0);
        ElementObservation.AssertObserves(query, true);
        var building = GC.GetAllocatedBytesForCurrentThread() - before;
        query.Dispose();
        var perElement = building / (double)arrivals;
        var allowed = RuntimeFeature.IsDynamicCodeSupported ? ceiling : ceilingWithoutDynamicCode;
        Assert.IsTrue(perElement <= allowed, $"building a where observing its elements itself over {arrivals} elements allocated {perElement:0.0} B an element, more than the {allowed} B it may");
    }

    [TestMethod]
    [DataRow(432, 448)]
    public void BuildingAnOrderingOverItsElementsAllocatesWithinItsCeiling(int ceiling, int ceilingWithoutDynamicCode)
    {
        var source = new ObservableRangeCollection<ThrowsMidChange.Labeled>(Arriving("b"));
        using var sourceQuery = ElementObservation.Observer(true).ObserveReadOnlyList(source);
        sourceQuery.ObserveOrderBy(labeled => labeled.Rank).Dispose();
        var before = GC.GetAllocatedBytesForCurrentThread();
        var query = sourceQuery.ObserveOrderBy(labeled => labeled.Rank);
        OrderingObservedDirectly.AssertObserves(query, true);
        var building = GC.GetAllocatedBytesForCurrentThread() - before;
        query.Dispose();
        var perElement = building / (double)arrivals;
        var allowed = RuntimeFeature.IsDynamicCodeSupported ? ceiling : ceilingWithoutDynamicCode;
        Assert.IsTrue(perElement <= allowed, $"building an ordering observing its elements itself over {arrivals} elements allocated {perElement:0.0} B an element, more than the {allowed} B it may");
    }

    [TestMethod]
    [DataRow(136, 152)]
    public void BuildingAWhereOverElementsItCannotListenToAllocatesWithinItsCeiling(int ceiling, int ceilingWithoutDynamicCode)
    {
        var owner = new ThrowsMidChange.Labeled("o", 0);
        var source = new ObservableRangeCollection<ThrowsMidChange.LabeledKey>(Enumerable.Range(0, arrivals).Select(i => new ThrowsMidChange.LabeledKey(i, owner)));
        using var sourceQuery = ElementObservation.Observer(true).ObserveReadOnlyList(source);
        sourceQuery.ObserveWhere(key => key.Rank >= 0).Dispose();
        var before = GC.GetAllocatedBytesForCurrentThread();
        var query = sourceQuery.ObserveWhere(key => key.Rank >= 0);
        ElementObservation.AssertObserves(query, true);
        var building = GC.GetAllocatedBytesForCurrentThread() - before;
        query.Dispose();
        var perElement = building / (double)arrivals;
        var allowed = RuntimeFeature.IsDynamicCodeSupported ? ceiling : ceilingWithoutDynamicCode;
        Assert.IsTrue(perElement <= allowed, $"building a where observing its elements itself over {arrivals} elements it cannot listen to allocated {perElement:0.0} B an element, more than the {allowed} B it may");
    }

    [TestMethod]
    [DataRow(168, 192)]
    public void ResettingAWhereFromAFewElementsToManyAllocatesWithinItsCeiling(int ceiling, int ceilingWithoutDynamicCode)
    {
        var source = new ObservableRangeCollection<ThrowsMidChange.Labeled>(Arriving("f").Take(3));
        using var sourceQuery = ElementObservation.Observer(true).ObserveReadOnlyList(source);
        using var query = sourceQuery.ObserveWhere(labeled => labeled.Rank >= 0);
        ElementObservation.AssertObserves(query, true);
        source.Reset(Arriving("w"));
        source.Reset(Arriving("v").Take(250));
        var many = Arriving("m");
        var before = GC.GetAllocatedBytesForCurrentThread();
        source.Reset(many);
        var resetting = GC.GetAllocatedBytesForCurrentThread() - before;
        var perElement = resetting / (double)arrivals;
        var allowed = RuntimeFeature.IsDynamicCodeSupported ? ceiling : ceilingWithoutDynamicCode;
        Assert.IsTrue(perElement <= allowed, $"resetting a where observing its elements itself from a few elements to {arrivals} allocated {perElement:0.0} B an element, more than the {allowed} B it may");
    }

    [TestMethod]
    public void AWhereWhichHeldManyElementsAllocatesLittleToEmptyItselfOnceItHoldsFew()
    {
        var source = new ObservableRangeCollection<ThrowsMidChange.Labeled>(Enumerable.Range(0, 100_000).Select(i => new ThrowsMidChange.Labeled($"m{i}", i)));
        using var sourceQuery = ElementObservation.Observer(true).ObserveReadOnlyList(source);
        var query = sourceQuery.ObserveWhere(labeled => labeled.Rank >= 0);
        ElementObservation.AssertObserves(query, true);
        source.Reset(Arriving("f").Take(3));
        var few = Arriving("g").Take(3).ToList();
        var before = GC.GetAllocatedBytesForCurrentThread();
        source.Reset(few);
        var resetting = GC.GetAllocatedBytesForCurrentThread() - before;
        before = GC.GetAllocatedBytesForCurrentThread();
        query.Dispose();
        var disposing = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.IsTrue(resetting < 65_536, $"a where which held many elements allocated {resetting} B to be reset from a few to a few");
        Assert.IsTrue(disposing < 65_536, $"a where which held many elements allocated {disposing} B to be disposed of");
    }

    [TestMethod]
    public void AWhereHoldingManyElementsAllocatesLittleToBeDisposedOf()
    {
        var source = new ObservableRangeCollection<ThrowsMidChange.Labeled>(Enumerable.Range(0, 100_000).Select(i => new ThrowsMidChange.Labeled($"m{i}", i)));
        using var sourceQuery = ElementObservation.Observer(true).ObserveReadOnlyList(source);
        var query = sourceQuery.ObserveWhere(labeled => labeled.Rank >= 0);
        ElementObservation.AssertObserves(query, true);
        var before = GC.GetAllocatedBytesForCurrentThread();
        query.Dispose();
        var disposing = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.IsTrue(disposing < 65_536, $"a where holding many elements allocated {disposing} B to be disposed of");
    }

#if NET10_0_OR_GREATER
    static (ObservableRangeCollection<FaultsOfCarriedWork.Part> Source, FaultsOfCarriedWork.Part[] Items, CollectionObserver Observer) Begin()
    {
        var items = new[] { new FaultsOfCarriedWork.Part("a", 5), new FaultsOfCarriedWork.Part("b", 1), new FaultsOfCarriedWork.Part("c", 3) };
        return (new(items), items, ElementObservation.Observer(true));
    }

    /// <summary>
    /// Reading with nothing owed allocates nothing
    /// </summary>
    [TestMethod]
    public void AReadWithNothingOwedAllocatesNothing()
    {
        var (source, _, observer) = Begin();
        using var root = observer.ObserveReadOnlyList(source);
        using var select = root.ObserveSelect(item => item.Rank);
        using var sum = root.ObserveSum(item => item.Rank);
        using var dictionary = root.ObserveToDictionary(item => item.Label, item => item.Rank);
        var read = 0;
        void reads()
        {
            for (var i = 0; i < 1000; ++i)
                read += select.Count + select[1] + sum.Evaluation.Result + dictionary.Count + dictionary["a"];
        }
        reads();
        var before = GC.GetAllocatedBytesForCurrentThread();
        reads();
        Assert.AreEqual(0, GC.GetAllocatedBytesForCurrentThread() - before, $"{read}");
    }
#endif
}
