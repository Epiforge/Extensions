namespace Epiforge.Extensions.Benchmarking;

/// <summary>
/// Prices walking the ten thousand elements of a filter by place and by enumerator
/// </summary>
[MemoryDiagnoser]
public class WalkingBenchmarks
{
    const int elementCount = 10_000;

    IObservableCollectionQuery<BenchmarkPerson> all = null!;
    IObservableCollectionQuery<BenchmarkPerson> filter = null!;

    [GlobalCleanup]
    public void Cleanup()
    {
        filter.Dispose();
        all.Dispose();
    }

    [Benchmark]
    public long ByEnumerator()
    {
        var total = 0L;
        foreach (var person in filter)
            total += person.Rank;
        return total;
    }

    [Benchmark]
    public long ByPlace()
    {
        var total = 0L;
        for (var i = 0; i < filter.Count; ++i)
            total += filter[i].Rank;
        return total;
    }

    [GlobalSetup]
    public void Setup()
    {
        all = new CollectionObserver().ObserveReadOnlyList(BenchmarkPerson.CreateCollection(elementCount));
        filter = all.ObserveWhere(person => person.Rank >= 0);
        if (filter.Count != elementCount)
            throw new InvalidOperationException($"The filter shows {filter.Count} of {elementCount}");
    }
}
