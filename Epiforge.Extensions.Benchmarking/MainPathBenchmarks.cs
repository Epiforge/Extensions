namespace Epiforge.Extensions.Benchmarking;

/// <summary>
/// Prices what apps do most with a query somebody listens to: a change which alters it, one which doesn't, an element which comes and goes, and making it
/// </summary>
[MemoryDiagnoser]
[AgainstReleasedExpressions("8.0.0")]
public class MainPathBenchmarks
{
    const int plays = 4096;

    static long told;

    static readonly NotifyCollectionChangedEventHandler handler = static (_, _) => ++told;

    BenchmarkPerson added = null!;
    IObservableCollectionQuery<BenchmarkPerson> all = null!;
    int at;
    IDisposable[] made = null!;
    ObservableRangeCollection<BenchmarkPerson> people = null!;
    int[] ranks = null!;
    BenchmarkPerson[] whom = null!;

    [Params(10, 1000)]
    public int ElementCount { get; set; }

    [Params("filter", "ordering", "ordering of a filter", "projection", "grouping")]
    public string Query { get; set; } = null!;

    [Benchmark]
    public void AddAndRemove()
    {
        people.Add(added);
        people.RemoveAt(people.Count - 1);
    }

    [Benchmark]
    public void Change()
    {
        var play = at++;
        var person = whom[play & plays - 1];
        person.Rank = Query is "ordering" ? ranks[play + play / plays & plays - 1] : person.Rank ^ 1;
    }

    /// <summary>
    /// Changes what no lambda reads
    /// </summary>
    [Benchmark]
    public void ChangeOfAnotherProperty()
    {
        var person = whom[at++ & plays - 1];
        person.Name = person.Name is "one" ? "other" : "one";
    }

    /// <summary>
    /// Changes what the lambda reads, but not what it yields, except for an ordering, which orders by nothing else
    /// </summary>
    [Benchmark]
    public void ChangeWithoutEffect()
    {
        var person = whom[at++ & plays - 1];
        person.Rank ^= 2;
    }

    [GlobalCleanup]
    public void Cleanup()
    {
        Dispose(made);
        all.Dispose();
    }

    static void Dispose(IDisposable[] queries)
    {
        for (var i = queries.Length - 1; i >= 0; --i)
            queries[i].Dispose();
    }

    IDisposable[] Make()
    {
        static T heard<T>(T query)
            where T : INotifyCollectionChanged
        {
            query.CollectionChanged += handler;
            return query;
        }
        switch (Query)
        {
            case "filter":
                return [heard(all.ObserveWhere(person => person.Rank % 2 == 0))];
            case "ordering":
                return [heard(all.ObserveOrderBy(person => person.Rank))];
            case "ordering of a filter":
                var filter = all.ObserveWhere(person => person.Rank % 2 == 0);
                return [filter, heard(filter.ObserveOrderBy(person => person.Rank / 4))];
            case "projection":
                return [heard(all.ObserveSelect(person => person.Rank % 2))];
            default:
                return [heard(all.ObserveGroupBy(person => person.Rank % 2))];
        }
    }

    [Benchmark]
    public void MakeAndDispose() =>
        Dispose(Make());

    [GlobalSetup]
    public void Setup()
    {
        var random = new Random(7);
        people = BenchmarkPerson.CreateCollection(ElementCount);
        foreach (var person in people)
            person.Rank = random.Next(ElementCount) * 4;
        added = new("added", ElementCount * 2);
        whom = [.. Enumerable.Range(0, plays).Select(_ => people[random.Next(ElementCount)])];
        ranks = [.. Enumerable.Range(0, plays).Select(_ => random.Next(ElementCount) * 4)];
#if RELEASED_EXPRESSIONS
        all = new CollectionObserver(new ExpressionObserver()).ObserveReadOnlyList(people);
#else
        all = new CollectionObserver().ObserveReadOnlyList(people);
#endif
        made = Make();
    }
}
