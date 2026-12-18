namespace Epiforge.Extensions.Expressions.Tests.Observable;

/// <summary>
/// What many observations of one lambda do with a subexpression which reads none of the lambda's parameters, such as a window computed from a clock against which each element is compared
/// </summary>
/// <remarks>
/// The graph caches a node per expression, so every observation of the lambda reads one node for that subexpression, which is evaluated once per change of what it reads and announces to the observations only when its value moves. These pin that the fast path does the same, and that sharing it changes nothing an observation reports: it is taken only once an evaluation reaches it, faults exactly the observations reading it, lives exactly as long as one of them holds it, and is evaluated inside the raise which changed it
/// </remarks>
[TestClass]
public class SharedSubexpressions
{
    public sealed class Calls
    {
        public int Comparisons;
        public int EndFaultYear;
        public int FaultYear;
        public int Windows;

        /// <summary>
        /// Computes the end of a window from the clock, faulting in the year it is told to, which the start does not
        /// </summary>
        public DateTime EndOfDay(DateTime now)
        {
            ++Windows;
            if (now.Year == EndFaultYear)
                throw new InvalidOperationException("there is no end to the window in this year");
            return now.Date.AddDays(1);
        }

        /// <summary>
        /// Determines whether an element starts within a day, counting each comparison
        /// </summary>
        public bool Within(DateTime start, DateTime day)
        {
            ++Comparisons;
            return start >= day && start < day.AddDays(1);
        }

        /// <summary>
        /// Compares an element against a window, counting each comparison, which is how many times an element was evaluated
        /// </summary>
        public bool Overlaps(DateTime start, DateTime from, DateTime to)
        {
            ++Comparisons;
            return start >= from && start < to;
        }

        /// <summary>
        /// Computes the start of a window from the clock, counting each computation and faulting in the year it is told to
        /// </summary>
        public DateTime StartOfDay(DateTime now)
        {
            ++Windows;
            if (now.Year == FaultYear)
                throw new InvalidOperationException("there is no window in this year");
            return now.Date;
        }
    }

    public sealed class Clock :
        INotifyPropertyChanged
    {
        DateTime now = new(2026, 11, 27, 9, 0, 0);
        PropertyChangedEventHandler? propertyChanged;

        public int Handlers;

        public DateTime Now
        {
            get => now;
            set
            {
                now = value;
                propertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Now)));
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged
        {
            add
            {
                propertyChanged += value;
                ++Handlers;
            }
            remove
            {
                propertyChanged -= value;
                --Handlers;
            }
        }
    }

    /// <summary>
    /// Moves the clock a day ahead the first time it is called once armed, yielding false so that what it is combined with by exclusive or is unchanged
    /// </summary>
    public sealed class Nudge(Clock clock)
    {
        public bool Armed;

        public bool Move()
        {
            if (Armed)
            {
                Armed = false;
                clock.Now = clock.Now.AddDays(1);
            }
            return false;
        }
    }

    public sealed class Slice(DateTime start) :
        INotifyPropertyChanged
    {
        bool faults;
        bool included = true;

        /// <summary>
        /// Gets the start, throwing instead while the slice faults
        /// </summary>
        public DateTime Begins =>
            faults ? throw new InvalidOperationException("the slice has no start") : Start;

        /// <summary>
        /// Gets or sets whether reading <see cref="Begins"/> throws, announcing a change of <see cref="Begins"/>
        /// </summary>
        public bool Faults
        {
            get => faults;
            set
            {
                faults = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Begins)));
            }
        }

        public bool Included
        {
            get => included;
            set
            {
                included = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Included)));
            }
        }

        public DateTime Start { get; } = start;

        public event PropertyChangedEventHandler? PropertyChanged;
    }

    static readonly DateTime today = new(2026, 11, 27);

    /// <summary>
    /// Builds the predicate as a formula engine composes one, each function an invocation of a small lambda over the expressions of its arguments, so that what is shared is found in the tree the invocations reduce to
    /// </summary>
    static Expression<Func<Slice, bool>> ComposedPredicate(Clock clock, Calls calls)
    {
        Expression<Func<DateTime>> startOfToday = () => calls.StartOfDay(clock.Now);
        Expression<Func<DateTime, int, DateTime>> addDays = (day, days) => day.AddDays(days);
        Expression<Func<DateTime, DateTime, DateTime, bool>> overlaps = (start, from, to) => calls.Overlaps(start, from, to);
        var slice = Expression.Parameter(typeof(Slice), "slice");
        return Expression.Lambda<Func<Slice, bool>>(Expression.Invoke(overlaps, Expression.Property(slice, nameof(Slice.Start)), Expression.Invoke(startOfToday), Expression.Invoke(addDays, Expression.Invoke(startOfToday), Expression.Constant(1))), slice);
    }

    /// <summary>
    /// Builds the composed predicate over where the slice begins, which can throw ahead of the window, and calls the nudge after the window has been read, by an exclusive or, which no optimization cuts short
    /// </summary>
    static Expression<Func<Slice, bool>> NudgedPredicate(Clock clock, Calls calls, Nudge nudge)
    {
        Expression<Func<DateTime>> startOfToday = () => calls.StartOfDay(clock.Now);
        Expression<Func<DateTime, int, DateTime>> addDays = (day, days) => day.AddDays(days);
        Expression<Func<DateTime, DateTime, DateTime, bool>> overlaps = (start, from, to) => calls.Overlaps(start, from, to);
        var slice = Expression.Parameter(typeof(Slice), "slice");
        var compared = Expression.Invoke(overlaps, Expression.Property(slice, nameof(Slice.Begins)), Expression.Invoke(startOfToday), Expression.Invoke(addDays, Expression.Invoke(startOfToday), Expression.Constant(1)));
        return Expression.Lambda<Func<Slice, bool>>(Expression.ExclusiveOr(compared, Expression.Call(Expression.Constant(nudge), typeof(Nudge).GetMethod(nameof(Nudge.Move))!)), slice);
    }

    static Slice[] SlicesOverDays(int count)
    {
        var slices = new Slice[count];
        for (var i = 0; i < count; ++i)
            slices[i] = new(today.AddDays(i % 3 - 1).AddHours(12));
        return slices;
    }

    static IObservableExpression<Slice, bool>[] ObserveEach(ExpressionObserver observer, Expression<Func<Slice, bool>> predicate, Slice[] slices)
    {
        var observations = new IObservableExpression<Slice, bool>[slices.Length];
        for (var i = 0; i < slices.Length; ++i)
            observations[i] = observer.Observe(predicate, slices[i]);
        return observations;
    }

    static void DisposeEach(IObservableExpression<Slice, bool>[] observations)
    {
        for (var i = 0; i < observations.Length; ++i)
            observations[i].Dispose();
    }

    static void AssertFollowTheClock(IObservableExpression<Slice, bool>[] observations, Clock clock)
    {
        var day = clock.Now.Date;
        for (var i = 0; i < observations.Length; ++i)
        {
            var (fault, result) = observations[i].Evaluation;
            Assert.IsNull(fault, $"observation {i} faulted");
            var start = observations[i].Argument.Start;
            Assert.AreEqual(start >= day && start < day.AddDays(1), result, $"observation {i} is not comparing against the window of {day:d}");
        }
    }

    static (int Still, int Moving) WindowsPerTick(bool useDirectSubscription, int count)
    {
        var clock = new Clock();
        var calls = new Calls();
        var observer = ExpressionObserverHelpers.Create(useDirectSubscription);
        var observations = ObserveEach(observer, ComposedPredicate(clock, calls), SlicesOverDays(count));
        try
        {
            var before = calls.Windows;
            clock.Now = clock.Now.AddSeconds(1);
            var still = calls.Windows - before;
            before = calls.Windows;
            clock.Now = clock.Now.AddDays(1);
            var moving = calls.Windows - before;
            AssertFollowTheClock(observations, clock);
            return (still, moving);
        }
        finally
        {
            DisposeEach(observations);
        }
    }

    /// <summary>
    /// A window read by every observation is computed as many times per tick whether ten observations read it or one, because it is computed once for all of them
    /// </summary>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void TheWindowIsComputedAsOftenForTenObservationsAsForOne(bool useDirectSubscription)
    {
        var one = WindowsPerTick(useDirectSubscription, 1);
        var ten = WindowsPerTick(useDirectSubscription, 10);
        Assert.AreEqual(one.Still, ten.Still, "a tick which did not move the window computed it again for each observation");
        Assert.AreEqual(one.Moving, ten.Moving, "a tick which moved the window computed it again for each observation");
    }

    /// <summary>
    /// An observation is evaluated once as it is built and not at all on a tick which leaves the window where it was; on a tick which moves both ends of the window, the fast path evaluates it once and the graph once for each end, since each is a node announcing to it
    /// </summary>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AnObservationIsEvaluatedOnlyWhenTheWindowMoves(bool useDirectSubscription)
    {
        const int count = 10;
        var clock = new Clock();
        var calls = new Calls();
        var observer = ExpressionObserverHelpers.Create(useDirectSubscription);
        var observations = ObserveEach(observer, ComposedPredicate(clock, calls), SlicesOverDays(count));
        try
        {
            Assert.AreEqual(count, calls.Comparisons, "building the observations did not evaluate each of them exactly once");
            if (useDirectSubscription)
                Assert.AreEqual(0, observer.CachedObservableExpressions, "an observation was built by the graph");
            for (var tick = 0; tick < 3; ++tick)
                clock.Now = clock.Now.AddSeconds(1);
            Assert.AreEqual(count, calls.Comparisons, "a tick which left the window where it was evaluated an observation again");
            clock.Now = clock.Now.AddDays(1);
            Assert.AreEqual((useDirectSubscription ? 2 : 3) * count, calls.Comparisons, "a tick which moved the window did not evaluate each observation as many times as the mechanism has things announcing a moved window to it");
            AssertFollowTheClock(observations, clock);
        }
        finally
        {
            DisposeEach(observations);
        }
        Assert.AreEqual(0, clock.Handlers, "something is still attached to the clock");
    }

    /// <summary>
    /// A change to what the window reads, made by the evaluation which first reached the window after that evaluation read it, is heard on the fast path, which subscribes to the window before reading it rather than evaluating again, whether the window was first reached as the observation was built or once an earlier operand stopped throwing
    /// </summary>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AChangeMadeAfterTheEvaluationFirstReachingTheWindowReadItIsHeard(bool reachedPastAFault)
    {
        var clock = new Clock();
        var calls = new Calls();
        var nudge = new Nudge(clock) { Armed = !reachedPastAFault };
        var slices = new Slice[] { new(today.AddDays(1).AddHours(12)) { Faults = reachedPastAFault } };
        var observer = ExpressionObserverHelpers.Create(true);
        var observations = ObserveEach(observer, NudgedPredicate(clock, calls, nudge), slices);
        try
        {
            Assert.AreEqual(0, observer.CachedObservableExpressions, "an observation was built by the graph");
            if (reachedPastAFault)
            {
                Assert.IsNotNull(observations[0].Evaluation.Fault, "the slice did not fault ahead of the window");
                nudge.Armed = true;
                slices[0].Faults = false;
            }
            Assert.IsFalse(nudge.Armed, "no evaluation called the nudge");
            AssertFollowTheClock(observations, clock);
            clock.Now = clock.Now.AddDays(1);
            AssertFollowTheClock(observations, clock);
        }
        finally
        {
            DisposeEach(observations);
        }
        Assert.AreEqual(0, clock.Handlers, "something is still attached to the clock");
    }

    /// <summary>
    /// A window inside an operand no evaluation has reached is not computed and attaches nothing until one observation reaches it, and on the fast path it then lives exactly as long as an observation which reached it, as the subscriptions of a deferred operand did before it was shared
    /// </summary>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void NothingReadsTheClockUntilAnEvaluationReachesTheWindow(bool useDirectSubscription)
    {
        var clock = new Clock();
        var calls = new Calls();
        var observer = ExpressionObserverHelpers.Create(useDirectSubscription);
        var slices = SlicesOverDays(6);
        foreach (var slice in slices)
            slice.Included = false;
        var observations = ObserveEach(observer, slice => slice.Included && calls.Overlaps(slice.Start, calls.StartOfDay(clock.Now), calls.StartOfDay(clock.Now).AddDays(1)), slices);
        try
        {
            Assert.AreEqual(0, calls.Windows, "the window was computed though no evaluation reached it");
            Assert.AreEqual(0, clock.Handlers, "the clock was attached to though no evaluation reached the window");
            slices[1].Included = true;
            Assert.AreEqual(1, clock.Handlers, "reaching the window did not attach to the clock exactly once");
            AssertFollowTheClock([observations[1]], clock);
            observations[1].Dispose();
            if (useDirectSubscription)
                Assert.AreEqual(0, clock.Handlers, "the window outlived the only observation which reached it");
            for (var i = 0; i < observations.Length; ++i)
                Assert.IsFalse(observations[i].Evaluation.Result && i != 1, $"observation {i} included what it excludes");
        }
        finally
        {
            DisposeEach(observations);
        }
        Assert.AreEqual(0, clock.Handlers, "something is still attached to the clock");
    }

    /// <summary>
    /// A window which faults faults exactly the observations whose evaluation reads it, each with the fault the window raised, and they recover with it
    /// </summary>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AFaultingWindowFaultsExactlyTheObservationsReadingIt(bool useDirectSubscription)
    {
        var clock = new Clock();
        var calls = new Calls { FaultYear = 2027 };
        var observer = ExpressionObserverHelpers.Create(useDirectSubscription);
        var slices = SlicesOverDays(6);
        for (var i = 0; i < slices.Length; i += 2)
            slices[i].Included = false;
        var observations = ObserveEach(observer, slice => slice.Included && calls.Overlaps(slice.Start, calls.StartOfDay(clock.Now), calls.StartOfDay(clock.Now).AddDays(1)), slices);
        try
        {
            clock.Now = clock.Now.AddYears(1);
            for (var i = 0; i < observations.Length; ++i)
            {
                var (fault, result) = observations[i].Evaluation;
                if (slices[i].Included)
                {
                    Assert.IsInstanceOfType<InvalidOperationException>(fault, $"observation {i} read the window and did not fault as it did");
                    Assert.AreEqual("there is no window in this year", fault!.Message);
                }
                else
                {
                    Assert.IsNull(fault, $"observation {i} faulted without reading the window");
                    Assert.IsFalse(result);
                }
            }
            clock.Now = clock.Now.AddYears(-1);
            for (var i = 0; i < observations.Length; ++i)
                Assert.IsNull(observations[i].Evaluation.Fault, $"observation {i} did not recover with the window");
            AssertFollowTheClock([.. observations.Where(observation => observation.Argument.Included)], clock);
        }
        finally
        {
            DisposeEach(observations);
        }
        Assert.AreEqual(0, clock.Handlers, "something is still attached to the clock");
    }

    /// <summary>
    /// Where one of two subexpressions every observation reads faults and an observation catches that fault, the other is still read for its value, not for its neighbor's fault
    /// </summary>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AFaultInOneSharedSubexpressionLeavesTheOtherReadable(bool useDirectSubscription)
    {
        var clock = new Clock();
        var calls = new Calls { EndFaultYear = 2027 };
        var observer = ExpressionObserverHelpers.Create(useDirectSubscription);
        var callsConstant = Expression.Constant(calls);
        var slice = Expression.Parameter(typeof(Slice), "slice");
        var start = Expression.Property(slice, nameof(Slice.Start));
        Expression<Func<DateTime>> startOfDay = () => calls.StartOfDay(clock.Now);
        Expression<Func<DateTime>> endOfDay = () => calls.EndOfDay(clock.Now);
        var overlaps = Expression.Call(callsConstant, typeof(Calls).GetMethod(nameof(Calls.Overlaps))!, start, startOfDay.Body, endOfDay.Body);
        var within = Expression.Call(callsConstant, typeof(Calls).GetMethod(nameof(Calls.Within))!, start, startOfDay.Body);
        var predicate = Expression.Lambda<Func<Slice, bool>>(Expression.TryCatch(overlaps, Expression.Catch(typeof(InvalidOperationException), within)), slice);
        var observations = ObserveEach(observer, predicate, SlicesOverDays(6));
        try
        {
            AssertFollowTheClock(observations, clock);
            clock.Now = clock.Now.AddYears(1);
            AssertFollowTheClock(observations, clock);
            clock.Now = clock.Now.AddYears(-1);
            AssertFollowTheClock(observations, clock);
        }
        finally
        {
            DisposeEach(observations);
        }
        Assert.AreEqual(0, clock.Handlers, "something is still attached to the clock");
    }

    /// <summary>
    /// The window stays attached while any observation reading it remains, goes with the last, and is computed afresh for an observation made after that
    /// </summary>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void TheWindowGoesWithTheLastObservationReadingIt(bool useDirectSubscription)
    {
        var clock = new Clock();
        var calls = new Calls();
        var observer = ExpressionObserverHelpers.Create(useDirectSubscription);
        var predicate = ComposedPredicate(clock, calls);
        var slices = SlicesOverDays(5);
        var observations = ObserveEach(observer, predicate, slices);
        for (var i = 0; i < observations.Length - 1; ++i)
        {
            observations[i].Dispose();
            Assert.AreEqual(1, clock.Handlers, "the window went while an observation reading it remained");
        }
        observations[^1].Dispose();
        Assert.AreEqual(0, clock.Handlers, "the window outlived the last observation reading it");
        var windows = calls.Windows;
        clock.Now = clock.Now.AddDays(1);
        Assert.AreEqual(windows, calls.Windows, "a window nothing reads was computed");
        using var again = observer.Observe(predicate, slices[0]);
        Assert.AreEqual(1, clock.Handlers, "a new observation did not attach to the clock");
        Assert.IsTrue(calls.Windows > windows, "a new observation read a window nobody computed for it");
        AssertFollowTheClock([again], clock);
    }

    /// <summary>
    /// Every evaluation a tick causes, and every announcement it makes, happens on the thread raising the change and before the raise returns, where the raising thread holds a lock throughout
    /// </summary>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void EveryEvaluationATickCausesHappensInsideTheRaise(bool useDirectSubscription)
    {
        var clock = new Clock();
        var calls = new Calls();
        var observer = ExpressionObserverHelpers.Create(useDirectSubscription);
        var observations = ObserveEach(observer, ComposedPredicate(clock, calls), SlicesOverDays(6));
        var gate = new object();
        var raising = false;
        var announcements = new List<(int Thread, bool Raising, bool Locked)>();
        void evaluationChanged(object? sender, PropertyChangedEventArgs e) =>
            announcements.Add((Environment.CurrentManagedThreadId, raising, Monitor.IsEntered(gate)));
        foreach (var observation in observations)
            observation.PropertyChanged += evaluationChanged;
        try
        {
            var comparisons = calls.Comparisons;
            int raised;
            lock (gate)
            {
                raising = true;
                clock.Now = clock.Now.AddDays(1);
                raising = false;
                raised = calls.Comparisons;
                Assert.IsTrue(raised - comparisons >= observations.Length, "the raise returned before every observation was evaluated");
            }
            Thread.Sleep(50);
            Assert.AreEqual(raised, calls.Comparisons, "an observation was evaluated after the raise returned");
            Assert.AreEqual(4, announcements.Count, "the observations whose value moved did not each announce once");
            foreach (var (thread, wasRaising, locked) in announcements)
            {
                Assert.AreEqual(Environment.CurrentManagedThreadId, thread, "an announcement was made on another thread");
                Assert.IsTrue(wasRaising && locked, "an announcement was made outside the raise");
            }
            AssertFollowTheClock(observations, clock);
        }
        finally
        {
            foreach (var observation in observations)
                observation.PropertyChanged -= evaluationChanged;
            DisposeEach(observations);
        }
    }

    /// <summary>
    /// Observations of one lambda built on many threads at once read one window, leave nothing behind of any window built for one of them and then given up for another thread's, and release it with the last of them
    /// </summary>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ObservationsBuiltOnManyThreadsShareTheWindowAndReleaseIt(bool useDirectSubscription)
    {
        var clock = new Clock();
        var calls = new Calls();
        var observer = ExpressionObserverHelpers.Create(useDirectSubscription);
        var predicate = ComposedPredicate(clock, calls);
        var slices = SlicesOverDays(64);
        var observations = new IObservableExpression<Slice, bool>[slices.Length];
        Parallel.For(0, slices.Length, new ParallelOptions { MaxDegreeOfParallelism = 8 }, i => observations[i] = observer.Observe(predicate, slices[i]));
        try
        {
            Assert.AreEqual(1, clock.Handlers, "the clock was not attached to exactly once");
            clock.Now = clock.Now.AddDays(1);
            AssertFollowTheClock(observations, clock);
        }
        finally
        {
            Parallel.For(0, observations.Length, new ParallelOptions { MaxDegreeOfParallelism = 8 }, i => observations[i].Dispose());
        }
        Assert.AreEqual(0, clock.Handlers, "a window outlived the observations reading it");
    }

    /// <summary>
    /// Two observations share the window only where what they pinned when they were built is the same, so one built after a captured variable was given another clock follows that clock, as it did when it computed the window itself
    /// </summary>
    [TestMethod]
    public void ObservationsShareTheWindowOnlyWhereTheyPinnedTheSameClock()
    {
        var first = new Clock();
        var second = new Clock();
        var calls = new Calls();
        var observer = ExpressionObserverHelpers.Create(true);
        var clock = first;
        Expression<Func<Slice, bool>> predicate = slice => calls.Overlaps(slice.Start, calls.StartOfDay(clock.Now), calls.StartOfDay(clock.Now).AddDays(1));
        var slice = new Slice(today.AddHours(12));
        using var followingFirst = observer.Observe(predicate, slice);
        clock = second;
        using var followingSecond = observer.Observe(predicate, slice);
        Assert.AreEqual(1, first.Handlers);
        Assert.AreEqual(1, second.Handlers);
        first.Now = first.Now.AddDays(1);
        Assert.IsFalse(followingFirst.Evaluation.Result, "the observation built over the first clock did not follow it");
        Assert.IsTrue(followingSecond.Evaluation.Result, "the observation built over the second clock followed the first");
        second.Now = second.Now.AddDays(1);
        Assert.IsFalse(followingSecond.Evaluation.Result, "the observation built over the second clock did not follow it");
    }

    /// <summary>
    /// A filtered query, which observes its predicate once per element, computes the window as often per tick at ten elements as at one, and counts what it should
    /// </summary>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AFilteredQueryComputesTheWindowAsOftenForTenElementsAsForOne(bool useDirectSubscription)
    {
        (int Still, int Moving) windowsPerTick(int count)
        {
            var clock = new Clock();
            var calls = new Calls();
            var source = new ObservableRangeCollection<Slice>(SlicesOverDays(count));
            var collectionObserver = new CollectionObserver(ExpressionObserverHelpers.Create(useDirectSubscription));
            using var sourceQuery = collectionObserver.ObserveReadOnlyList(source);
            using var countQuery = sourceQuery.ObserveWhere(ComposedPredicate(clock, calls)).ObserveCount();
            var before = calls.Windows;
            clock.Now = clock.Now.AddSeconds(1);
            var still = calls.Windows - before;
            before = calls.Windows;
            clock.Now = clock.Now.AddDays(1);
            var moving = calls.Windows - before;
            Assert.AreEqual(source.Count(slice => slice.Start >= clock.Now.Date && slice.Start < clock.Now.Date.AddDays(1)), countQuery.Evaluation.Result, "the query did not count what falls in the window");
            return (still, moving);
        }

        var one = windowsPerTick(1);
        var ten = windowsPerTick(10);
        Assert.AreEqual(one.Still, ten.Still, "a tick which did not move the window computed it again for each element");
        Assert.AreEqual(one.Moving, ten.Moving, "a tick which moved the window computed it again for each element");
    }
}
