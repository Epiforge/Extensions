namespace Epiforge.Extensions.Benchmarking;

/// <summary>
/// Prices building a filter, a projection, an ordering and a grouping over a thousand people, and one change of a person's rank as each follows it, with each query observing its elements itself and with it building an observation of each, so that what a query pays to reach what observes its elements can be read for either path
/// </summary>
/// <remarks>
/// Each change arm builds only the query it measures, since every query built over the source would otherwise follow every change made to it. A change toggles a bit no rank starts with, so the person a change reaches leaves the filter's range or moves within the ordering, and the next change of that person puts it back
/// </remarks>
[MemoryDiagnoser]
public class QueryPathBenchmarks
{
    const int elementCount = 1000;

    int cursor;
    CollectionObserver observer = null!;
    IDisposable? query;
    ObservableRangeCollection<BenchmarkPerson> source = null!;
    IObservableCollectionQuery<BenchmarkPerson> sourceQuery = null!;

    [Params(false, true)]
    public bool ObservesElementsDirectly { get; set; }

    [Benchmark]
    public void BuildingAFilter()
    {
        using var built = sourceQuery.ObserveWhere(person => person.Rank < 500);
    }

    [Benchmark]
    public void BuildingAGrouping()
    {
        using var built = sourceQuery.ObserveGroupBy(person => person.Rank % 10);
    }

    [Benchmark]
    public void BuildingAProjection()
    {
        using var built = sourceQuery.ObserveSelect(person => person.Rank * 2);
    }

    [Benchmark]
    public void BuildingAnOrdering()
    {
        using var built = sourceQuery.ObserveOrderBy(person => person.Rank);
    }

    [GlobalCleanup]
    public void Cleanup()
    {
        query?.Dispose();
        sourceQuery?.Dispose();
    }

    [Benchmark]
    public void FilterAfterARankChange() =>
        Next().Rank ^= 1024;

    [Benchmark]
    public void GroupingAfterARankChange() =>
        Next().Rank ^= 1024;

    BenchmarkPerson Next()
    {
        var person = source[cursor];
        cursor = cursor + 1 == elementCount ? 0 : cursor + 1;
        return person;
    }

    [Benchmark]
    public void OrderingAfterARankChange() =>
        Next().Rank ^= 1024;

    [Benchmark]
    public void ProjectionAfterARankChange() =>
        Next().Rank ^= 1024;

    [GlobalSetup(Targets = [nameof(BuildingAFilter), nameof(BuildingAGrouping), nameof(BuildingAProjection), nameof(BuildingAnOrdering)])]
    public void SetUpBuilding() =>
        SetUpSource();

    [GlobalSetup(Target = nameof(FilterAfterARankChange))]
    public void SetUpFilter()
    {
        SetUpSource();
        query = sourceQuery.ObserveWhere(person => person.Rank < 500);
    }

    [GlobalSetup(Target = nameof(GroupingAfterARankChange))]
    public void SetUpGrouping()
    {
        SetUpSource();
        query = sourceQuery.ObserveGroupBy(person => person.Rank % 10);
    }

    [GlobalSetup(Target = nameof(OrderingAfterARankChange))]
    public void SetUpOrdering()
    {
        SetUpSource();
        query = sourceQuery.ObserveOrderBy(person => person.Rank);
    }

    [GlobalSetup(Target = nameof(ProjectionAfterARankChange))]
    public void SetUpProjection()
    {
        SetUpSource();
        query = sourceQuery.ObserveSelect(person => person.Rank * 2);
    }

    void SetUpSource()
    {
        observer = new CollectionObserver(new ExpressionObserver(new ExpressionObserverOptions { ObservesElementsDirectly = ObservesElementsDirectly }));
        var people = new List<BenchmarkPerson>(elementCount);
        for (var i = 0; i < elementCount; ++i)
            people.Add(new BenchmarkPerson($"P{i}", i));
        source = new ObservableRangeCollection<BenchmarkPerson>(people);
        sourceQuery = observer.ObserveReadOnlyList(source);
    }
}
