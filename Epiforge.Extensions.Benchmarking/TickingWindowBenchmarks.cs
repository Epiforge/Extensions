namespace Epiforge.Extensions.Benchmarking;

/// <summary>
/// Prices one tick of a clock against a filtered query of a thousand and of ten thousand elements, whose predicate compares each element against a window computed from the clock, here and in the last release
/// </summary>
/// <remarks>
/// The predicate is composed as a formula engine composes one, each function an invocation of a small lambda over the expressions of its arguments: the window runs from the start of today to the start of tomorrow, and today is the clock's time truncated to its day. The window reads nothing of the element, so it changes only at midnight, while the clock announces every second. A still tick moves the clock within the day and leaves the window where it was; a moving tick moves it a day and moves the window, so that the elements of two of the thirty days the elements are spread over change membership. The control ticks a clock nothing observes, which is the floor every other arm stands on
/// </remarks>
/// <remarks>
/// The separate-ends arm passes the window's two ends to the comparison as two arguments rather than one value, so that each element reads two subexpressions which a moving tick moves together, which prices an element waiting for both before it is evaluated
/// </remarks>
/// <remarks>
/// The substituted arms also require of each element a disposable query opened through an interface on a captured core, and observe the predicate after substituting the core's own method for the interface's, as a consumer swapping in its implementations does, which casts what the call is made on
/// </remarks>
[AgainstReleasedExpressions("7.1.8")]
[MemoryDiagnoser]
public class TickingWindowBenchmarks
{
    public interface ISliceCore
    {
        [return: DisposeWhenDiscarded]
        SliceQuery Open(BenchmarkSlice slice);
    }

    public sealed class SliceCore :
        ISliceCore
    {
        [return: DisposeWhenDiscarded]
        public SliceQuery Open(BenchmarkSlice slice) =>
            new();
    }

    /// <summary>
    /// Stands in for a query an element's predicate opens and disposes of, which releases nothing
    /// </summary>
    public sealed class SliceQuery :
        IDisposable
    {
        public bool Included =>
            true;

        public void Dispose()
        {
        }
    }

    sealed class Ticking :
        IDisposable
    {
        static readonly PropertyInfo endProperty = typeof(BenchmarkSlice).GetProperty(nameof(BenchmarkSlice.End))!;
        static readonly MethodInfo interfaceOpen = typeof(ISliceCore).GetMethod(nameof(ISliceCore.Open))!;
        static readonly DateTimeOffset noon = new(2026, 11, 27, 12, 0, 0, TimeSpan.Zero);
        static readonly MethodInfo sealedOpen = typeof(SliceCore).GetMethod(nameof(SliceCore.Open))!;
        static readonly PropertyInfo startProperty = typeof(BenchmarkSlice).GetProperty(nameof(BenchmarkSlice.Start))!;

        static Expression<Func<BenchmarkSlice, bool>> Substituted(BenchmarkClock clock)
        {
            ISliceCore core = new SliceCore();
            Expression<Func<BenchmarkSlice, bool>> included = slice => core.Open(slice).Included;
            var predicate = Predicate(clock, false);
            var parameter = predicate.Parameters[0];
            return (Expression<Func<BenchmarkSlice, bool>>)Expression.Lambda<Func<BenchmarkSlice, bool>>(Expression.And(Expression.Invoke(included, parameter), predicate.Body), parameter).SubstituteMethods((interfaceOpen, sealedOpen));
        }

        static Expression<Func<BenchmarkSlice, bool>> Predicate(BenchmarkClock clock, bool separateEnds)
        {
            Expression<Func<long>> today = () => BenchmarkWindow.StartOfDay(clock.Now);
            Expression<Func<long, int, long>> addDays = (day, days) => day + days * TimeSpan.TicksPerDay;
            Expression<Func<long, long, BenchmarkWindow>> toWindow = (from, to) => new BenchmarkWindow(from, to);
            Expression<Func<long, long, BenchmarkWindow, bool>> overlaps = (start, end, window) => window.Overlaps(start, end);
            Expression<Func<long, long, long, long, bool>> overlapsEnds = (start, end, from, to) => start < to & end > from;
            var slice = Expression.Parameter(typeof(BenchmarkSlice), "slice");
            if (separateEnds)
                return Expression.Lambda<Func<BenchmarkSlice, bool>>(Expression.Invoke(overlapsEnds, Expression.Property(slice, startProperty), Expression.Property(slice, endProperty), Expression.Invoke(today), Expression.Invoke(addDays, Expression.Invoke(today), Expression.Constant(1))), slice);
            return Expression.Lambda<Func<BenchmarkSlice, bool>>(Expression.Invoke(overlaps, Expression.Property(slice, startProperty), Expression.Property(slice, endProperty), Expression.Invoke(toWindow, Expression.Invoke(today), Expression.Invoke(addDays, Expression.Invoke(today), Expression.Constant(1)))), slice);
        }

        internal Ticking(int elementCount, bool observed, bool separateEnds = false, bool substituted = false)
        {
            Clock.Set(noon);
            if (!observed)
                return;
            var slices = new BenchmarkSlice[elementCount];
            for (var i = 0; i < elementCount; ++i)
            {
                var start = noon.Date.AddDays(i % 30 - 15).AddHours(11).Ticks;
                slices[i] = new BenchmarkSlice { Start = start, End = start + 2 * TimeSpan.TicksPerHour };
            }
            source = new ObservableRangeCollection<BenchmarkSlice>(slices);
            var observer = new CollectionObserver(new ExpressionObserver(new ExpressionObserverOptions { Optimizer = ExpressionOptimizer.tryVisit }));
            sourceQuery = observer.ObserveReadOnlyList(source);
            whereQuery = sourceQuery.ObserveWhere(substituted ? Substituted(Clock) : Predicate(Clock, separateEnds));
        }

        internal readonly BenchmarkClock Clock = new();
        bool moved;
        readonly ObservableRangeCollection<BenchmarkSlice>? source;
        readonly IObservableCollectionQuery<BenchmarkSlice>? sourceQuery;
        readonly IObservableCollectionQuery<BenchmarkSlice>? whereQuery;

        internal int Count =>
            whereQuery!.Count;

        public void Dispose()
        {
            whereQuery?.Dispose();
            sourceQuery?.Dispose();
        }

        /// <summary>
        /// Moves the clock a day forward or back, which moves the window each time
        /// </summary>
        internal void MovingTick()
        {
            moved = !moved;
            Clock.Set(moved ? noon.AddDays(1) : noon);
        }

        /// <summary>
        /// Moves the clock a second forward or back, which leaves the window where it was
        /// </summary>
        internal void StillTick()
        {
            moved = !moved;
            Clock.Set(moved ? noon.AddSeconds(1) : noon);
        }
    }

    Ticking movingAtOneThousand = null!;
    Ticking movingAtTenThousand = null!;
    Ticking movingSeparateEndsAtTenThousand = null!;
    Ticking movingSubstitutedAtTenThousand = null!;
    Ticking stillAtOneThousand = null!;
    Ticking stillAtTenThousand = null!;
    Ticking stillSubstitutedAtTenThousand = null!;
    Ticking unobserved = null!;

    [GlobalCleanup]
    public void Cleanup()
    {
        movingAtOneThousand?.Dispose();
        movingAtTenThousand?.Dispose();
        movingSeparateEndsAtTenThousand?.Dispose();
        movingSubstitutedAtTenThousand?.Dispose();
        stillAtOneThousand?.Dispose();
        stillAtTenThousand?.Dispose();
        stillSubstitutedAtTenThousand?.Dispose();
        unobserved?.Dispose();
    }

    [Benchmark]
    public void MovingTickAtOneThousand() =>
        movingAtOneThousand.MovingTick();

    [Benchmark]
    public void MovingTickAtTenThousand() =>
        movingAtTenThousand.MovingTick();

    [Benchmark]
    public void MovingTickOfSeparateEndsAtTenThousand() =>
        movingSeparateEndsAtTenThousand.MovingTick();

    [Benchmark]
    public void MovingTickSubstitutedAtTenThousand() =>
        movingSubstitutedAtTenThousand.MovingTick();

    [GlobalSetup]
    public void Setup()
    {
        movingAtOneThousand = new(1000, true);
        movingAtTenThousand = new(10000, true);
        movingSeparateEndsAtTenThousand = new(10000, true, true);
        movingSubstitutedAtTenThousand = new(10000, true, substituted: true);
        stillAtOneThousand = new(1000, true);
        stillAtTenThousand = new(10000, true);
        stillSubstitutedAtTenThousand = new(10000, true, substituted: true);
        unobserved = new(0, false);
        if (stillAtOneThousand.Count != 33 || stillAtTenThousand.Count != 333 || movingSeparateEndsAtTenThousand.Count != 333 || stillSubstitutedAtTenThousand.Count != 333)
            throw new InvalidOperationException("the window did not take in exactly the elements of its day");
    }

    [Benchmark]
    public void StillTickAtOneThousand() =>
        stillAtOneThousand.StillTick();

    [Benchmark]
    public void StillTickAtTenThousand() =>
        stillAtTenThousand.StillTick();

    [Benchmark]
    public void StillTickSubstitutedAtTenThousand() =>
        stillSubstitutedAtTenThousand.StillTick();

    [Benchmark(Baseline = true)]
    public void TickUnobserved() =>
        unobserved.StillTick();
}
