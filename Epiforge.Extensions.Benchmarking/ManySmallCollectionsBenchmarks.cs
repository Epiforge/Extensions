namespace Epiforge.Extensions.Benchmarking;

/// <summary>
/// Prices a filter over each of a thousand small collections, with a lambda kept in a field and with one which C# makes anew for each
/// </summary>
[MemoryDiagnoser]
[AgainstReleasedExpressions("8.0.0")]
public class ManySmallCollectionsBenchmarks
{
    const int collectionCount = 1000;
    const int elementCount = 10;

    static readonly Expression<Func<BenchmarkPerson, bool>> kept = person => person.Rank % 2 == 0;

    readonly IObservableCollectionQuery<BenchmarkPerson>[] made = new IObservableCollectionQuery<BenchmarkPerson>[collectionCount];
    IObservableCollectionQuery<BenchmarkPerson>[] queries = null!;

    [GlobalCleanup]
    public void Cleanup()
    {
        foreach (var query in queries)
            query.Dispose();
    }

    void Dispose()
    {
        foreach (var query in made)
            query.Dispose();
    }

    [Benchmark]
    public void MakeAndDisposeWithLambdaKept()
    {
        for (var i = 0; i < collectionCount; ++i)
            made[i] = queries[i].ObserveWhere(kept);
        Dispose();
    }

    [Benchmark]
    public void MakeAndDisposeWithLambdaInline()
    {
        for (var i = 0; i < collectionCount; ++i)
            made[i] = queries[i].ObserveWhere(person => person.Rank % 2 == 0);
        Dispose();
    }

    [GlobalSetup]
    public void Setup()
    {
#if RELEASED_EXPRESSIONS
        var observer = new CollectionObserver(new ExpressionObserver());
#else
        var observer = new CollectionObserver();
#endif
        queries = [.. Enumerable.Range(0, collectionCount).Select(_ => observer.ObserveReadOnlyList(BenchmarkPerson.CreateCollection(elementCount)))];
    }
}
