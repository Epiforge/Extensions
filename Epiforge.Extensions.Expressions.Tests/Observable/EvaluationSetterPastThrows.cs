namespace Epiforge.Extensions.Expressions.Tests.Observable;

/// <summary>
/// What a node throws as it takes a new value, by telling a node built over it or by disposing of the value it replaced, is reported, not thrown into whatever made the change; it is never held as the node's fault, and the new value is neither replaced by a fault nor disposed of
/// </summary>
[TestClass]
public class EvaluationSetterPastThrows
{
    public sealed class Calls
    {
        public Thing Make(int rank) =>
            new(rank);
    }

    public sealed class Pair
    {
        public int A { get; set; }
    }

    /// <summary>
    /// A value the observer disposes of, which counts how many times it was disposed of and, once armed, throws as it is disposed of
    /// </summary>
    public sealed class Thing(int rank) :
        IDisposable
    {
        int disposals;
        int throwsOnDispose;
        ThrownOnPurpose? onPurpose;

        public int Disposals =>
            Volatile.Read(ref disposals);

        public int Rank =>
            rank;

        public void Dispose()
        {
            Interlocked.Increment(ref disposals);
            if (Interlocked.Exchange(ref throwsOnDispose, 0) != 0)
                throw onPurpose!.Keep(new ThingDisposalException(), this);
        }

        internal void ThrowOnDispose(ThrownOnPurpose onPurpose)
        {
            this.onPurpose = onPurpose;
            Volatile.Write(ref throwsOnDispose, 1);
        }
    }

    public sealed class ThingDisposalException :
        Exception
    {
    }

    public sealed class Source :
        INotifyPropertyChanged
    {
        object? box = 1;
        Thing held = new(1);
        int? maybe = 1;
        int value = 1;

        public object? Box
        {
            get => box;
            set
            {
                box = value;
                Raise(nameof(Box));
            }
        }

        public Thing Held
        {
            get => held;
            set
            {
                held = value;
                Raise(nameof(Held));
            }
        }

        public int? Maybe
        {
            get => maybe;
            set
            {
                maybe = value;
                Raise(nameof(Maybe));
            }
        }

        public int Value
        {
            get => value;
            set
            {
                this.value = value;
                Raise(nameof(Value));
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged;

        void Raise(string propertyName) =>
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }

    static Exception? Caught(Action action)
    {
        try
        {
            action();
            return null;
        }
        catch (Exception ex)
        {
            return ex;
        }
    }

    /// <summary>
    /// Observes a construction of a thing over a node of the kind named, so that the node, taking a change, tells the construction, which throws disposing of the thing it replaces; what that throws must be reported, not thrown into the change, and the observation must hold the new thing, not disposed of, and go on taking changes
    /// </summary>
    [TestMethod]
    [DataRow("member")]
    [DataRow("binary")]
    [DataRow("unary")]
    [DataRow("conditional")]
    [DataRow("method call")]
    [DataRow("index")]
    [DataRow("invocation")]
    [DataRow("new array init")]
    [DataRow("member init")]
    [DataRow("type binary")]
    [DataRow("try")]
    [DataRow("coalesce")]
    public void WhatANodeBuiltOverAnotherThrowsTakingItsChangeReachesTheChange(string kind)
    {
        var options = new ExpressionObserverOptions();
        Assert.IsTrue(options.AddConstructedTypeDisposal(typeof(Thing), typeof(int)), "the thing could not be registered for disposal, so this row does not try what it is for");
        var observer = ExpressionObserverHelpers.Create(false, options);
        var source = new Source();
        var map = new Dictionary<int, int> { [1] = 1, [2] = 2, [3] = 3 };
        Func<int, int> identity = rank => rank;
        Expression<Func<Source, Thing>> lambda;
        Action<int> change = rank => source.Value = rank;
        switch (kind)
        {
            case "member":
                lambda = s => new Thing(s.Value);
                break;
            case "binary":
                lambda = s => new Thing(s.Value * 1);
                break;
            case "unary":
                lambda = s => new Thing(-(-s.Value));
                break;
            case "conditional":
                lambda = s => new Thing(s.Value > 0 ? s.Value : 0);
                break;
            case "method call":
                lambda = s => new Thing(Math.Abs(s.Value));
                break;
            case "index":
                lambda = s => new Thing(map[s.Value]);
                break;
            case "invocation":
                lambda = s => new Thing(identity(s.Value));
                break;
            case "new array init":
                lambda = s => new Thing(new[] { s.Value }[0]);
                break;
            case "member init":
                lambda = s => new Thing(new Pair { A = s.Value }.A);
                break;
            case "type binary":
                lambda = s => new Thing(s.Box is string ? 2 : 1);
                change = rank => source.Box = rank == 1 ? 1 : "boxed";
                break;
            case "try":
                var parameter = Expression.Parameter(typeof(Source), "s");
                lambda = Expression.Lambda<Func<Source, Thing>>(Expression.New(typeof(Thing).GetConstructor([typeof(int)])!, Expression.TryCatch(Expression.Property(parameter, nameof(Source.Value)), Expression.Catch(typeof(InvalidOperationException), Expression.Constant(0)))), parameter);
                break;
            default:
                lambda = s => new Thing(s.Maybe ?? 0);
                change = rank => source.Maybe = rank;
                break;
        }
        using var observation = observer.Observe(lambda, source);
        Assert.AreNotEqual(0, observer.CachedObservableExpressions, "the observation was not built by the graph, so this row does not try what it is for");
        var first = observation.Evaluation.Result!;
        Assert.AreEqual(1, first.Rank);
        var onPurpose = new ThrownOnPurpose(ObserverFaultKind.ValueDisposal);
        onPurpose.About(first);
        using var reported = onPurpose.Expect();
        first.ThrowOnDispose(onPurpose);
        var thrown = Caught(() => change(2));
        onPurpose.AssertReported(reported, thrown, "the change", 1);
        var (fault, second) = observation.Evaluation;
        Assert.IsNull(fault, $"what disposing of the thing replaced threw was held as a fault: {fault}");
        Assert.AreEqual(2, second?.Rank, "the observation does not hold the new thing");
        Assert.AreEqual(0, second!.Disposals, "the new thing was disposed of");
        Assert.AreEqual(1, first.Disposals, "the thing replaced was not disposed of exactly once");
        if (kind != "type binary")
        {
            change(3);
            Assert.AreEqual((null, 3), (observation.Evaluation.Fault, observation.Evaluation.Result?.Rank), "the observation does not take a later change");
            Assert.AreEqual(1, second.Disposals, "the thing replaced later was not disposed of exactly once");
        }
    }

    /// <summary>
    /// A node which itself disposes of the value it replaced, and whose disposing of it throws, keeps the new value, and what disposing threw is reported, not thrown into whatever made the change
    /// </summary>
    [TestMethod]
    [DataRow("new")]
    [DataRow("method call")]
    [DataRow("member")]
    public void WhatANodeThrowsDisposingOfTheValueItReplacedReachesTheChange(string kind)
    {
        var options = new ExpressionObserverOptions();
        var calls = new Calls();
        Expression<Func<Source, Thing>> lambda;
        switch (kind)
        {
            case "new":
                Assert.IsTrue(options.AddConstructedTypeDisposal(typeof(Thing), typeof(int)));
                lambda = s => new Thing(s.Value);
                break;
            case "method call":
                Assert.IsTrue(options.AddMethodReturnValueDisposal(typeof(Calls).GetMethod(nameof(Calls.Make))!));
                lambda = s => calls.Make(s.Value);
                break;
            default:
                Assert.IsTrue(options.AddPropertyValueDisposal(typeof(Source).GetProperty(nameof(Source.Held))!));
                lambda = s => s.Held;
                break;
        }
        var observer = ExpressionObserverHelpers.Create(false, options);
        var source = new Source();
        using var observation = observer.Observe(lambda, source);
        var first = observation.Evaluation.Result!;
        var onPurpose = new ThrownOnPurpose(ObserverFaultKind.ValueDisposal);
        onPurpose.About(first);
        using var reported = onPurpose.Expect();
        first.ThrowOnDispose(onPurpose);
        var thrown = Caught(() =>
        {
            if (kind == "member")
                source.Held = new Thing(2);
            else
                source.Value = 2;
        });
        onPurpose.AssertReported(reported, thrown, "the change", 1);
        var (fault, second) = observation.Evaluation;
        Assert.IsNull(fault, $"what disposing of the value replaced threw was held as a fault: {fault}");
        Assert.AreEqual(2, second?.Rank, "the observation does not hold the new value");
        Assert.AreEqual(0, second!.Disposals, "the new value was disposed of");
    }

    public sealed class Clock :
        INotifyPropertyChanged
    {
        long now = new DateTime(2026, 11, 27, 9, 0, 0).Ticks;

        public DateTime Now
        {
            get => new(Interlocked.Read(ref now));
            set
            {
                Interlocked.Exchange(ref now, value.Ticks);
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Now)));
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged;
    }

    /// <summary>
    /// What an element reaches only once its window opens, whose <see cref="Failing"/> member throws the first time it is read once armed, and whose next handler added once armed throws instead of being added
    /// </summary>
    public sealed class Part :
        INotifyPropertyChanged
    {
        int fails;
        PropertyChangedEventHandler? propertyChanged;
        int throwOnAdd;
        ThrownOnPurpose? onPurpose;

        public bool Failing =>
            Interlocked.Exchange(ref fails, 0) != 0 ? throw new InvalidOperationException("this part fails the first time it is read") : true;

        public event PropertyChangedEventHandler? PropertyChanged
        {
            add
            {
                if (Interlocked.Exchange(ref throwOnAdd, 0) != 0)
                    throw onPurpose!.Keep(new PartAdditionException(), this);
                propertyChanged += value;
            }
            remove => propertyChanged -= value;
        }

        public void FailNextRead() =>
            Volatile.Write(ref fails, 1);

        internal void ThrowOnNextAdd(ThrownOnPurpose onPurpose)
        {
            this.onPurpose = onPurpose;
            Volatile.Write(ref throwOnAdd, 1);
        }
    }

    public sealed class PartAdditionException :
        Exception
    {
    }

    public sealed class Slot(DateTime start) :
        INotifyPropertyChanged
    {
        public Part Partner { get; } = new();

        public DateTime Start { get; } = start;

#pragma warning disable CS0067 // The event is never used
        public event PropertyChangedEventHandler? PropertyChanged;
#pragma warning restore CS0067
    }

    public sealed class Windows
    {
        public bool Within(DateTime start, DateTime day) =>
            start >= day && start < day.AddDays(1);

        public DateTime StartOfDay(DateTime now) =>
            now.Date;
    }

    /// <summary>
    /// A subexpression shared by two observations which tells one of them of its change, whose evaluation then throws, reports that rather than throwing it into whatever made the change, and is not held as faulted: the other observation reading it holds the change
    /// </summary>
    [TestMethod]
    public void WhatAnObservationThrowsTakingAChangeOfASharedSubexpressionReachesTheChange()
    {
        var clock = new Clock();
        var windows = new Windows();
        var observer = ExpressionObserverHelpers.Create(true);
        var windowsConstant = Expression.Constant(windows);
        var slot = Expression.Parameter(typeof(Slot), "slot");
        Expression<Func<DateTime>> startOfDay = () => windows.StartOfDay(clock.Now);
        var within = Expression.Call(windowsConstant, typeof(Windows).GetMethod(nameof(Windows.Within))!, Expression.Property(slot, nameof(Slot.Start)), startOfDay.Body);
        var guarded = Expression.Lambda<Func<Slot, bool>>(Expression.AndAlso(within, Expression.Property(Expression.Property(slot, nameof(Slot.Partner)), nameof(Part.Failing))), slot);
        var plain = Expression.Lambda<Func<Slot, bool>>(within, slot);
        var tomorrow = new DateTime(2026, 11, 28);
        var throwing = new Slot(tomorrow.AddHours(12));
        using var throwingObservation = observer.Observe(guarded, throwing);
        using var plainObservation = observer.Observe(plain, new Slot(tomorrow.AddHours(12)));
        Assert.IsFalse(throwingObservation.Evaluation.Result);
        Assert.IsFalse(plainObservation.Evaluation.Result);
        throwing.Partner.FailNextRead();
        var onPurpose = new ThrownOnPurpose(ObserverFaultKind.EventAccessor);
        onPurpose.About(throwing.Partner);
        using var reported = onPurpose.Expect();
        throwing.Partner.ThrowOnNextAdd(onPurpose);
        var thrown = Caught(() => clock.Now = tomorrow.AddHours(9));
        onPurpose.AssertReported(reported, thrown, "the change", 1);
        Assert.AreEqual((null, true), plainObservation.Evaluation, "an observation of the shared subexpression does not hold the change; what the other observation threw was held as the shared subexpression's fault");
        clock.Now = tomorrow.AddDays(1).AddHours(9);
        Assert.AreEqual((null, false), plainObservation.Evaluation, "an observation of the shared subexpression does not take a later change");
    }
}
