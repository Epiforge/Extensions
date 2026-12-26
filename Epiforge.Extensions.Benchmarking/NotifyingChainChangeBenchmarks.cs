namespace Epiforge.Extensions.Benchmarking;

/// <summary>
/// Prices a change at the end of a notifying chain under a thousand standing observations, one change to each observation's own partner
/// </summary>
/// <remarks>
/// Each arm holds its own thousand observations over its own people, so that no arm's raises reach another's observations. The change moves each partner's rank by one and back on the next invocation, so that every observation evaluates again and none changes its value. On the fast path the chain's step through the partner is a link, so the direct arm is the re-evaluation of a linking observation
/// </remarks>
[MemoryDiagnoser]
public class NotifyingChainChangeBenchmarks
{
    const int observationCount = 1000;

    static readonly Expression<Func<BenchmarkPersonWithPartner, bool>> notifyingChain = person => person.Partner!.Rank > 0;

    BenchmarkPersonWithPartner[] directPartners = null!;
    BenchmarkPersonWithPartner[] graphPartners = null!;
    readonly List<IDisposable> observations = [];
    int step;

    static void Advance(BenchmarkPersonWithPartner[] partners, int step)
    {
        for (var i = 0; i < partners.Length; ++i)
            partners[i].Rank += step;
    }

    BenchmarkPersonWithPartner[] Observed(ExpressionObserver observer)
    {
        var partners = new BenchmarkPersonWithPartner[observationCount];
        for (var i = 0; i < observationCount; ++i)
        {
            partners[i] = new($"Q{i}", i + 1);
            observations.Add(observer.Observe(notifyingChain, new BenchmarkPersonWithPartner($"P{i}", i) { Partner = partners[i] }));
        }
        return partners;
    }

    [GlobalCleanup]
    public void Cleanup()
    {
        foreach (var observation in observations)
            observation.Dispose();
        observations.Clear();
    }

    [Benchmark]
    public void Direct() =>
        Advance(directPartners, step = -step);

    [Benchmark(Baseline = true)]
    public void Graph() =>
        Advance(graphPartners, step = -step);

    [GlobalSetup]
    public void Setup()
    {
        var direct = new ExpressionObserver(new ExpressionObserverOptions { UseObservationAcceleration = true });
        var graph = new ExpressionObserver(new ExpressionObserverOptions { UseObservationAcceleration = false });
        step = -1;
        directPartners = Observed(direct);
        graphPartners = Observed(graph);
    }
}
