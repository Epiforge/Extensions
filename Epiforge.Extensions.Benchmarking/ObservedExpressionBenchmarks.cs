namespace Epiforge.Extensions.Benchmarking;

/// <summary>
/// Prices an observed expression somebody listens to: a change of what it reads, and observing it
/// </summary>
[MemoryDiagnoser]
[AgainstReleasedExpressions("8.0.0")]
public class ObservedExpressionBenchmarks
{
    static readonly Expression<Func<BenchmarkPerson, bool>> kept = one => one.Rank % 2 == 0;

    static long told;

    static readonly PropertyChangedEventHandler handler = static (_, _) => ++told;

    IObservableExpression<BenchmarkPerson, bool> observed = null!;
    IObservableExpression<BenchmarkPerson, bool> observedOfKept = null!;
    ExpressionObserver observer = null!;
    readonly BenchmarkPerson another = new("another", 2);
    readonly BenchmarkPerson person = new("one", 1);

    [Benchmark]
    public void Change() =>
        person.Rank ^= 1;

    [GlobalCleanup]
    public void Cleanup()
    {
        observedOfKept.Dispose();
        observed.Dispose();
    }

    IObservableExpression<BenchmarkPerson, bool> Observe()
    {
        var expression = observer.Observe(one => one.Rank % 2 == 0, person);
        expression.PropertyChanged += handler;
        return expression;
    }

    /// <summary>
    /// Observes the same lambda for another argument while it is observed for one, as an app does which has it in a field
    /// </summary>
    [Benchmark]
    public void ObserveAnotherAndDispose() =>
        observer.Observe(kept, another).Dispose();

    [Benchmark]
    public void ObserveAndDispose() =>
        Observe().Dispose();

    [GlobalSetup]
    public void Setup()
    {
        observer = new();
        observed = Observe();
        observedOfKept = observer.Observe(kept, person);
    }
}
