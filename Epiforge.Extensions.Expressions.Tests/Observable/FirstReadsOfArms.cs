namespace Epiforge.Extensions.Expressions.Tests.Observable;

/// <summary>
/// The arms of the graph's expressions, which are the operands an expression reads only where another says to: the branches of a conditional, the right operands of <c>&amp;&amp;</c>, <c>||</c> and <c>??</c>, and the handlers of a try; no observation is given anything but what an arm evaluates to, however many threads are inside its first read, and taking an arm for the first time in the course of a change leaves that change, its faults and its disposals what they are anywhere else
/// </summary>
[TestClass]
public class FirstReadsOfArms
{
    static readonly TimeSpan patience = TimeSpan.FromSeconds(10);

    public interface IRow :
        INotifyPropertyChanged
    {
    }

    public interface ISlowRow :
        IRow
    {
        Pair Range { get; }
    }

    public readonly record struct Pair(int Start, int End);

    /// <summary>
    /// Holds the first thread to pass, once armed, until it is released, and lets every other through
    /// </summary>
    public sealed class Gate
    {
        int armed;
        int passed;

        public ManualResetEventSlim Entered { get; } = new();

        public int Passed =>
            Volatile.Read(ref passed);

        public ManualResetEventSlim Released { get; } = new();

        public void Arm() =>
            Volatile.Write(ref armed, 1);

        public void Pass()
        {
            Interlocked.Increment(ref passed);
            if (Interlocked.Exchange(ref armed, 0) == 0)
                return;
            Entered.Set();
            if (!Released.Wait(patience))
                throw new TimeoutException("the row never released a held read");
        }
    }

    /// <summary>
    /// What is slow to read the first time, counting its handlers and its reads
    /// </summary>
    public sealed class Source :
        ISlowRow
    {
        readonly object access = new();
        int handlers;
        Action? intercept;
        PropertyChangedEventHandler? propertyChanged;
        int slow = 5;

        public Gate Gate { get; } = new();

        public int Handlers =>
            Volatile.Read(ref handlers);

        public Source Inner =>
            this;

        public Pair Range =>
            new(Slow, 0);

        /// <summary>
        /// Whether each read takes long enough for another thread to arrive during it
        /// </summary>
        public bool Lingers { get; init; }

        public Exception? RemovalThrows { get; set; }

        public int Slow
        {
            get
            {
                Gate.Pass();
                var read = Volatile.Read(ref slow);
                Interlocked.Exchange(ref intercept, null)?.Invoke();
                if (Lingers)
                    Thread.Sleep(1);
                return read;
            }
            set
            {
                Volatile.Write(ref slow, value);
                Volatile.Read(ref propertyChanged)?.Invoke(this, new PropertyChangedEventArgs(nameof(Slow)));
            }
        }

        public string SlowText =>
            Slow == 0 ? string.Empty : "slow";

        public bool SlowYes =>
            Slow != 0;

        public event PropertyChangedEventHandler? PropertyChanged
        {
            add
            {
                lock (access)
                {
                    propertyChanged += value;
                    ++handlers;
                }
            }
            remove
            {
                lock (access)
                {
                    propertyChanged -= value;
                    --handlers;
                }
                if (RemovalThrows is { } throws)
                    throw throws;
            }
        }

        public void Intercept(Action action) =>
            Volatile.Write(ref intercept, action);
    }

    public sealed class Subject :
        INotifyPropertyChanged
    {
        bool flag;

        public int Faulting =>
            flag ? throw new FormatException() : 1;

        public bool Flag
        {
            get => Volatile.Read(ref flag);
            set
            {
                Volatile.Write(ref flag, value);
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(null));
            }
        }

        public int? Number =>
            Flag ? null : 0;

        public string? Text =>
            Flag ? null : string.Empty;

        public event PropertyChangedEventHandler? PropertyChanged;
    }

    /// <summary>
    /// A constant whose hash code, which the graph asks for to look its node up, throws while it is told to
    /// </summary>
    public sealed class Moody
    {
        int refused;

        public int Refused =>
            Volatile.Read(ref refused);

        public Exception? Throws { get; set; }

        public int Zero =>
            0;

        public override bool Equals(object? obj) =>
            ReferenceEquals(this, obj);

        public override int GetHashCode()
        {
            if (Throws is not { } throws)
                return 1;
            Interlocked.Increment(ref refused);
            throw throws;
        }
    }

    public sealed class MoodyException :
        Exception
    {
    }

    /// <summary>
    /// A value made in an arm, which tells how often it was disposed of
    /// </summary>
    public sealed class Made :
        IDisposable
    {
        int disposals;

        public int Disposals =>
            Volatile.Read(ref disposals);

        public Exception? Throws { get; init; }

        public int Value { get; init; }

        public void Dispose()
        {
            Interlocked.Increment(ref disposals);
            if (Throws is { } throws)
                throw throws;
        }
    }

    /// <summary>
    /// Makes values, passing a gate as it does
    /// </summary>
    public sealed class Maker
    {
        public Gate Gate { get; } = new();

        public ConcurrentQueue<Made> Made { get; } = new();

        /// <summary>
        /// Whether the values made by the thread which passes the gate first throw as they are disposed of
        /// </summary>
        public Exception? FirstThrows { get; set; }

        [return: DisposeWhenDiscarded]
        public Made Make(int value)
        {
            var isFirst = Gate.Passed == 0;
            Gate.Pass();
            var made = new Made { Throws = isFirst ? FirstThrows : null, Value = value };
            Made.Enqueue(made);
            return made;
        }
    }

    public static object Wrap(int value) =>
        value;

    static readonly MethodInfo wrap = typeof(FirstReadsOfArms).GetMethod(nameof(Wrap))!;

    static ExpressionObserver Graph(bool isThreadSafe = true, Microsoft.Extensions.Logging.ILogger? logger = null) =>
        new(new ExpressionObserverOptions { IsThreadSafe = isThreadSafe, Logger = logger, UseObservationAcceleration = false });

    static Expression<Func<Subject, object>> Wrapped(Expression<Func<Subject, int>> lambda) =>
        Expression.Lambda<Func<Subject, object>>(Expression.Call(wrap, lambda.Body), lambda.Parameters);

    static Expression<Func<Subject, object>> Tried(Expression<Func<Subject, int>> body, Expression<Func<Subject, int>> handler) =>
        Expression.Lambda<Func<Subject, object>>(Expression.Call(wrap, Expression.TryCatch(body.Body, Expression.Catch(typeof(FormatException), new Replacing(handler.Parameters[0], body.Parameters[0]).Visit(handler.Body)))), body.Parameters);

    static Expression<Func<Subject, object>> Let(Source source, int more)
    {
        Expression<Func<Source, bool, int>> body = (bound, flag) => flag ? bound.Slow + more : 0;
        Expression<Func<Subject, bool>> argument = s => s.Flag;
        return Expression.Lambda<Func<Subject, object>>(Expression.Call(wrap, Expression.Invoke(body, Expression.Constant(source), argument.Body)), argument.Parameters);
    }

    /// <summary>
    /// A body which is itself a let whose body reads what is slow, taken where the flag is set
    /// </summary>
    static Expression<Func<Subject, object>> LetInAnArm(Source source)
    {
        Expression<Func<Source, int>> body = bound => bound.Slow;
        Expression<Func<Subject, Source>> argument = s => source.Inner;
        Expression<Func<Subject, bool>> test = s => s.Flag;
        return Expression.Lambda<Func<Subject, object>>(Expression.Call(wrap, Expression.Condition(test.Body, Expression.Invoke(body, argument.Body), Expression.Constant(0))), test.Parameters);
    }

    /// <summary>
    /// An expression with more arms reading something of their own than an accelerated observation keeps track of
    /// </summary>
    static Expression<Func<Subject, object>> OverMoreThanSixtyFourArms(Source source, IReadOnlyList<Source> others)
    {
        var subject = Expression.Parameter(typeof(Subject));
        Expression ArmReading(Source read) =>
            Expression.Condition(Expression.Property(subject, nameof(Subject.Flag)), Expression.Property(Expression.Constant(read), nameof(Source.Slow)), Expression.Constant(0));
        return Expression.Lambda<Func<Subject, object>>(Expression.Convert(others.Select(ArmReading).Aggregate(ArmReading(source), Expression.Add), typeof(object)), subject);
    }

    sealed class Replacing(Expression replaced, Expression replacement) :
        ExpressionVisitor
    {
        [return: NotNullIfNotNull(nameof(node))]
        public override Expression? Visit(Expression? node) =>
            ReferenceEquals(node, replaced) ? replacement : base.Visit(node);
    }

    /// <summary>
    /// Yields the lambda whose first read of what is slow is held, the one read meanwhile, and what the latter evaluates to where the flag is set
    /// </summary>
    static (Expression<Func<Subject, object>> Held, Expression<Func<Subject, object>> Read, object Expected) Shape(string shape, Source source)
    {
        var others = Enumerable.Range(0, 70).Select(_ => new Source { Slow = 0 }).ToArray();
        return shape switch
        {
            "arms" => (s => Wrap(s.Flag ? source.Slow : 0), s => Wrap(s.Flag ? source.Slow : 0), 5),
            "arms of different expressions" => (s => Wrap(s.Flag ? source.Slow : 0), s => Wrap(s.Flag ? source.Slow + 100 : 0), 105),
            "more than 64 arms" => (OverMoreThanSixtyFourArms(source, others), OverMoreThanSixtyFourArms(source, others), 5),
            "an arm and outside any" => (s => Wrap(s.Flag ? source.Slow : 0), s => Wrap(source.Slow + 100), 105),
            "an arm and a whole body" => (s => s.Flag ? Wrap(source.Slow) : string.Empty, s => Wrap(source.Slow), 5),
            "nested arms" => (s => Wrap(s.Flag ? s.Flag ? source.Slow : 1 : 0), s => Wrap(s.Flag ? s.Flag ? source.Slow + 100 : 1 : 0), 105),
            "a nested arm and an arm" => (s => Wrap(s.Flag ? s.Flag ? source.Slow : 1 : 0), s => Wrap(s.Flag ? source.Slow + 100 : 0), 105),
            "and" => (s => Wrap(s.Flag && source.SlowYes ? 5 : 0), s => Wrap(s.Flag && source.SlowYes ? 105 : 0), 105),
            "or" => (s => Wrap(!s.Flag || source.SlowYes ? 5 : 0), s => Wrap(!s.Flag || source.SlowYes ? 105 : 0), 105),
            "coalesce" => (s => Wrap((s.Text ?? source.SlowText).Length), s => Wrap((s.Text ?? source.SlowText).Length + 100), 104),
            "try" => (Tried(s => s.Faulting, s => source.Slow), Tried(s => s.Faulting, s => source.Slow + 100), 105),
            "a let whose body has an arm" => (Let(source, 0), Let(source, 100), 105),
            "a let in an arm" => (LetInAnArm(source), LetInAnArm(source), 5),
            _ => throw new ArgumentOutOfRangeException(nameof(shape))
        };
    }

    static void Join(Thread thread, string what)
    {
        if (!thread.Join(patience))
            Assert.Fail($"{what} never finished");
    }

    static Thread Start(Action action, ConcurrentQueue<Exception> thrown)
    {
        var thread = new Thread(() =>
        {
            try
            {
                action();
            }
            catch (Exception ex)
            {
                thrown.Enqueue(ex);
            }
        })
        {
            IsBackground = true
        };
        thread.Start();
        return thread;
    }

    static object? Read<TArgument, TResult>(IObservableExpression<TArgument, TResult> observation) =>
        observation.Evaluation is var (fault, result) && fault is not null ? fault : result;

    [TestMethod]
    [DataRow("arms", false)]
    [DataRow("arms", true)]
    [DataRow("arms of different expressions", false)]
    [DataRow("arms of different expressions", true)]
    [DataRow("more than 64 arms", false)]
    [DataRow("more than 64 arms", true)]
    [DataRow("an arm and outside any", false)]
    [DataRow("an arm and outside any", true)]
    [DataRow("an arm and a whole body", false)]
    [DataRow("an arm and a whole body", true)]
    [DataRow("nested arms", false)]
    [DataRow("nested arms", true)]
    [DataRow("a nested arm and an arm", false)]
    [DataRow("a nested arm and an arm", true)]
    [DataRow("and", false)]
    [DataRow("and", true)]
    [DataRow("or", false)]
    [DataRow("or", true)]
    [DataRow("coalesce", false)]
    [DataRow("coalesce", true)]
    [DataRow("try", false)]
    [DataRow("try", true)]
    [DataRow("a let whose body has an arm", false)]
    [DataRow("a let whose body has an arm", true)]
    [DataRow("a let in an arm", false)]
    [DataRow("a let in an arm", true)]
    public void WhatIsReadOnceWhileAnotherThreadIsInsideTheFirstReadIsWhatTheArmEvaluatesTo(string shape, bool switchedToByAChange)
    {
        var source = new Source();
        var (held, read, expected) = Shape(shape, source);
        var observer = new ExpressionObserver(new ExpressionObserverOptions());
        var first = new Subject { Flag = !switchedToByAChange };
        var second = new Subject { Flag = !switchedToByAChange };
        IObservableExpression<Subject, object>? holding = null;
        IObservableExpression<Subject, object>? reading = null;
        var isReadInAnArm = shape is not ("an arm and outside any" or "an arm and a whole body");
        if (switchedToByAChange)
        {
            holding = observer.Observe(held, first);
            if (isReadInAnArm)
                reading = observer.Observe(read, second);
        }
        source.Gate.Arm();
        object? once = null;
        var thrown = new ConcurrentQueue<Exception>();
        var holder = Start(() =>
        {
            if (switchedToByAChange)
                first.Flag = true;
            else
                holding = observer.Observe(held, first);
        }, thrown);
        Assert.IsTrue(source.Gate.Entered.Wait(patience), "nothing ever read what is slow");
        try
        {
            Assert.AreNotEqual(0, observer.CachedObservableExpressions, "the observation was not made by the graph, so this row does not try what it is for");
            var reader = Start(() =>
            {
                if (reading is null)
                    reading = observer.Observe(read, second);
                else
                    second.Flag = true;
                once = Read(reading);
                reading.Dispose();
            }, thrown);
            Join(reader, "the second observation");
        }
        finally
        {
            source.Gate.Released.Set();
        }
        Join(holder, "the first observation");
        Assert.IsTrue(thrown.IsEmpty, string.Join("; ", thrown));
        Assert.AreEqual(expected, once, "the observation read once showed what the arm does not evaluate to");
        Assert.AreEqual(5, shape is "coalesce" ? 1 + (int)Read(holding!)! : Read(holding!), "the first observation");
        holding!.Dispose();
        Assert.AreEqual(0, observer.CachedObservableExpressions);
        Assert.AreEqual(0, source.Handlers);
    }

    /// <summary>
    /// The very same subject, whose whole expression another thread is still building
    /// </summary>
    [TestMethod]
    public void WhatIsReadOnceOfTheSameSubjectIsWhatTheArmEvaluatesTo()
    {
        var source = new Source();
        var observer = new ExpressionObserver(new ExpressionObserverOptions());
        IObservableExpression<Source, object> Observe() =>
            observer.Observe(s => Wrap(s.Inner != null ? s.Slow : 0), source);
        source.Gate.Arm();
        var thrown = new ConcurrentQueue<Exception>();
        IObservableExpression<Source, object>? holding = null;
        var holder = Start(() => holding = Observe(), thrown);
        Assert.IsTrue(source.Gate.Entered.Wait(patience));
        object? once = null;
        try
        {
            Join(Start(() =>
            {
                using var reading = Observe();
                once = Read(reading);
            }, thrown), "the second observation");
        }
        finally
        {
            source.Gate.Released.Set();
        }
        Join(holder, "the first observation");
        Assert.IsTrue(thrown.IsEmpty, string.Join("; ", thrown));
        Assert.AreEqual(5, once);
        holding!.Dispose();
        Assert.AreEqual(0, observer.CachedObservableExpressions);
        Assert.AreEqual(0, source.Handlers);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void WhatIsReadOnceWithAccelerationOffIsWhatTheArmEvaluatesTo(bool switchedToByAChange)
    {
        var source = new Source();
        var observer = Graph();
        var first = new Subject { Flag = !switchedToByAChange };
        var second = new Subject { Flag = !switchedToByAChange };
        var holding = switchedToByAChange ? observer.Observe(s => s.Flag ? source.Slow : 0, first) : null;
        var reading = switchedToByAChange ? observer.Observe(s => s.Flag ? source.Slow : 0, second) : null;
        source.Gate.Arm();
        var thrown = new ConcurrentQueue<Exception>();
        var holder = Start(() =>
        {
            if (holding is null)
                holding = observer.Observe(s => s.Flag ? source.Slow : 0, first);
            else
                first.Flag = true;
        }, thrown);
        Assert.IsTrue(source.Gate.Entered.Wait(patience));
        object? once = null;
        try
        {
            Join(Start(() =>
            {
                if (reading is null)
                    reading = observer.Observe(s => s.Flag ? source.Slow : 0, second);
                else
                    second.Flag = true;
                once = Read(reading);
                reading.Dispose();
            }, thrown), "the second observation");
        }
        finally
        {
            source.Gate.Released.Set();
        }
        Join(holder, "the first observation");
        Assert.IsTrue(thrown.IsEmpty, string.Join("; ", thrown));
        Assert.AreEqual(5, once);
        holding!.Dispose();
        Assert.AreEqual(0, observer.CachedObservableExpressions);
        Assert.AreEqual(0, source.Handlers);
    }

    /// <summary>
    /// A row's own value read through invoked lambdas where the row is of an interface, as a formula engine writes it
    /// </summary>
    [TestMethod]
    public void WhatIsReadOnceOfARowsOwnValueIsWhatTheArmEvaluatesTo()
    {
        Expression<Func<IRow, int>> start = row => ((ISlowRow)row).Range.Start;
        Expression<Func<IRow, object>> Reading(int more)
        {
            var row = Expression.Parameter(typeof(IRow));
            var bound = Expression.Parameter(typeof(IRow));
            var read = Expression.Invoke(Expression.Lambda<Func<IRow, int>>(Expression.Condition(Expression.TypeIs(bound, typeof(ISlowRow)), Expression.Invoke(start, bound), Expression.Constant(-1)), bound), row);
            return Expression.Lambda<Func<IRow, object>>(Expression.Call(wrap, Expression.Add(read, Expression.Constant(more))), row);
        }
        var source = new Source();
        var observer = new ExpressionObserver(new ExpressionObserverOptions());
        source.Gate.Arm();
        var thrown = new ConcurrentQueue<Exception>();
        IObservableExpression<IRow, object>? holding = null;
        var holder = Start(() => holding = observer.Observe(Reading(0), source), thrown);
        Assert.IsTrue(source.Gate.Entered.Wait(patience));
        object? once = null;
        try
        {
            Join(Start(() =>
            {
                using var reading = observer.Observe(Reading(100), source);
                once = Read(reading);
            }, thrown), "the second observation");
        }
        finally
        {
            source.Gate.Released.Set();
        }
        Join(holder, "the first observation");
        Assert.IsTrue(thrown.IsEmpty, string.Join("; ", thrown));
        Assert.AreEqual(105, once);
        Assert.AreEqual(5, Read(holding!));
        holding!.Dispose();
        Assert.AreEqual(0, observer.CachedObservableExpressions);
        Assert.AreEqual(0, source.Handlers);
    }

    [TestMethod]
    public void WhatAnElementShowsWhileAnotherQuerysElementIsInsideTheFirstReadIsWhatTheArmEvaluatesTo()
    {
        var source = new Source();
        var expressionObserver = new ExpressionObserver(new ExpressionObserverOptions());
        var observer = new CollectionObserver(expressionObserver);
        var held = new ObservableCollection<Subject>();
        var read = new ObservableCollection<Subject>();
        var holding = observer.ObserveReadOnlyList<Subject>(held).ObserveSelect(s => Wrap(s.Flag ? source.Slow : 0));
        var reading = observer.ObserveReadOnlyList<Subject>(read).ObserveSelect(s => Wrap(s.Flag ? source.Slow + 100 : 0));
        source.Gate.Arm();
        var thrown = new ConcurrentQueue<Exception>();
        var holder = Start(() => held.Add(new Subject { Flag = true }), thrown);
        Assert.IsTrue(source.Gate.Entered.Wait(patience));
        object? once = null;
        try
        {
            Join(Start(() =>
            {
                read.Add(new Subject { Flag = true });
                once = reading[0];
            }, thrown), "the second query");
        }
        finally
        {
            source.Gate.Released.Set();
        }
        Join(holder, "the first query");
        Assert.IsTrue(thrown.IsEmpty, string.Join("; ", thrown));
        Assert.AreEqual(105, once);
        Assert.AreEqual(5, holding[0]);
        reading.Dispose();
        holding.Dispose();
        Assert.AreEqual(0, expressionObserver.CachedObservableExpressions);
        Assert.AreEqual(0, source.Handlers);
    }

    /// <summary>
    /// An arm nothing has taken is not read because another observation reads what it is read through
    /// </summary>
    [TestMethod]
    [DataRow("conditional")]
    [DataRow("and")]
    [DataRow("or")]
    [DataRow("coalesce")]
    [DataRow("try")]
    public void AnArmNotTakenIsNotReadAsAnotherObservationReadsWhatItIsReadThrough(string kind)
    {
        var source = new Source();
        var subject = new Subject();
        var observer = Graph();
        Expression<Func<Subject, object>> lambda = kind switch
        {
            "conditional" => s => Wrap(s.Flag ? source.Inner.Slow : 0),
            "and" => s => Wrap(s.Flag && source.Inner.SlowYes ? 5 : 0),
            "or" => s => Wrap(!s.Flag || source.Inner.SlowYes ? 5 : 0),
            "coalesce" => s => Wrap((s.Text ?? source.Inner.SlowText).Length),
            _ => Tried(s => s.Faulting, s => source.Inner.Slow)
        };
        using (observer.Observe(lambda, subject))
        using (observer.Observe(s => source.Inner, subject))
            Assert.AreEqual(0, source.Gate.Passed, "the arm was read though nothing took it");
        Assert.AreEqual(0, observer.CachedObservableExpressions);
        Assert.AreEqual(0, source.Handlers);
    }

    static Expression<Func<Subject, object>> Moodily(string kind, Source source, Moody moody)
    {
        var parameter = Expression.Parameter(typeof(Subject));
        var flag = Expression.Property(parameter, nameof(Subject.Flag));
        var faulting = Expression.Property(parameter, nameof(Subject.Faulting));
        var arm = Expression.Add(Expression.Property(Expression.Constant(source), nameof(Source.Slow)), Expression.Property(Expression.Constant(moody), nameof(Moody.Zero)));
        var zero = Expression.Constant(0);
        Expression body = kind switch
        {
            "conditional" => Expression.Condition(flag, arm, zero),
            "nested" => Expression.Condition(flag, Expression.Condition(flag, arm, zero), zero),
            "and" => Expression.Condition(Expression.AndAlso(flag, Expression.Equal(arm, Expression.Constant(5))), Expression.Constant(5), zero),
            "or" => Expression.Condition(Expression.OrElse(Expression.Not(flag), Expression.Equal(arm, Expression.Constant(4))), zero, Expression.Constant(5)),
            "coalesce" => Expression.Coalesce(Expression.Property(parameter, nameof(Subject.Number)), arm),
            _ => Expression.TryCatch(Expression.Subtract(faulting, Expression.Constant(1)), Expression.Catch(typeof(FormatException), arm))
        };
        return Expression.Lambda<Func<Subject, object>>(Expression.Call(wrap, body), parameter);
    }

    /// <summary>
    /// What building an arm throws in the course of a change is the observation's fault, announced as any is, rather than thrown into the change; it is built again at the next evaluation which takes it; and nothing half built is left
    /// </summary>
    [TestMethod]
    [DataRow("conditional", true)]
    [DataRow("conditional", false)]
    [DataRow("nested", true)]
    [DataRow("nested", false)]
    [DataRow("and", true)]
    [DataRow("and", false)]
    [DataRow("or", true)]
    [DataRow("or", false)]
    [DataRow("coalesce", true)]
    [DataRow("coalesce", false)]
    [DataRow("try", true)]
    [DataRow("try", false)]
    public void AnArmWhichFailsToBeBuiltDuringAChangeIsAFaultAndIsBuiltAgain(string kind, bool isThreadSafe)
    {
        var source = new Source();
        var moody = new Moody();
        var subject = new Subject();
        var observer = Graph(isThreadSafe);
        using (var observation = observer.Observe(Moodily(kind, source, moody), subject))
        {
            Assert.AreEqual(0, Read(observation));
            var cached = observer.CachedObservableExpressions;
            var announced = new List<object?>();
            observation.PropertyChanged += (sender, e) =>
            {
                if (e.PropertyName == nameof(observation.Evaluation))
                    announced.Add(Read(observation));
            };
            moody.Throws = new MoodyException();
            subject.Flag = true;
            Assert.AreNotEqual(0, moody.Refused, "nothing was built during the change, so this row does not try what it is for");
            Assert.AreSame(moody.Throws, observation.Evaluation.Fault);
            Assert.AreEqual(1, announced.Count);
            Assert.AreSame(moody.Throws, announced[0]);
            Assert.AreEqual(0, source.Handlers, "what was built of the arm is still listening");
            Assert.AreEqual(cached, observer.CachedObservableExpressions, "what was built of the arm is still cached");
            moody.Throws = null;
            subject.Flag = false;
            Assert.AreEqual(0, Read(observation));
            subject.Flag = true;
            Assert.AreEqual(5, Read(observation), "the arm was not built again");
            source.Slow = kind is "and" or "or" ? 4 : 6;
            Assert.AreEqual(kind is "and" or "or" ? 0 : 6, Read(observation), "the arm built again is not followed");
            Assert.AreEqual(4, announced.Count);
        }
        Assert.AreEqual(0, source.Handlers);
        Assert.AreEqual(0, observer.CachedObservableExpressions);
    }

    /// <summary>
    /// What building an arm throws as the observation is made is thrown to whoever asked for it
    /// </summary>
    [TestMethod]
    [DataRow("conditional")]
    [DataRow("nested")]
    [DataRow("and")]
    [DataRow("or")]
    [DataRow("coalesce")]
    [DataRow("try")]
    public void AnArmWhichFailsToBeBuiltAsTheObservationIsMadeIsThrown(string kind)
    {
        var source = new Source();
        var moody = new Moody { Throws = new MoodyException() };
        var observer = Graph();
        Assert.ThrowsExactly<MoodyException>(() => observer.Observe(Moodily(kind, source, moody), new Subject { Flag = true }));
        Assert.AreEqual(0, source.Handlers);
        Assert.AreEqual(0, observer.CachedObservableExpressions);
    }

    static Expression Unobservable(bool isNested)
    {
        Expression unobservable = Expression.ListInit(Expression.New(typeof(List<int>)), Expression.Constant(1));
        unobservable = Expression.Property(unobservable, nameof(List<int>.Count));
        return isNested ? Expression.Condition(Expression.Constant(false), unobservable, Expression.Constant(0)) : unobservable;
    }

    /// <summary>
    /// What the observer refuses in an arm is refused as the observation is asked for, though nothing takes the arm
    /// </summary>
    [TestMethod]
    [DataRow("true branch", false)]
    [DataRow("true branch", true)]
    [DataRow("false branch", false)]
    [DataRow("false branch", true)]
    [DataRow("and", false)]
    [DataRow("and", true)]
    [DataRow("or", false)]
    [DataRow("or", true)]
    [DataRow("coalesce", false)]
    [DataRow("coalesce", true)]
    [DataRow("try", false)]
    [DataRow("try", true)]
    [DataRow("let", false)]
    [DataRow("let", true)]
    [DataRow("division by an assignment", false)]
    public void WhatIsRefusedInAnArmNotTakenIsRefusedAtOnce(string kind, bool isNested)
    {
        var source = new Source();
        var slow = Expression.Property(Expression.Constant(source), nameof(Source.Slow));
        var arm = Unobservable(isNested);
        var yes = Expression.Constant(true);
        Expression body = kind switch
        {
            "true branch" => Expression.Condition(Expression.Constant(false), arm, slow),
            "false branch" => Expression.Condition(yes, slow, arm),
            "and" => Expression.AndAlso(Expression.Equal(slow, Expression.Constant(0)), Expression.Equal(arm, slow)),
            "or" => Expression.OrElse(Expression.NotEqual(slow, Expression.Constant(0)), Expression.Equal(arm, slow)),
            "coalesce" => Expression.Coalesce(Expression.Convert(slow, typeof(int?)), arm),
            "try" => Expression.TryCatch(slow, Expression.Catch(typeof(FormatException), arm)),
            "let" => Expression.Condition(yes, slow, Expression.Invoke(Expression.Lambda<Func<int, int>>(arm, Expression.Parameter(typeof(int))), slow)),
            _ => Expression.Condition(yes, slow, Expression.AddAssign(Expression.Field(Expression.Constant(new StrongBox<int>()), nameof(StrongBox<int>.Value)), slow))
        };
        var observer = Graph();
        Assert.ThrowsExactly<NotSupportedException>(() => observer.Observe<object>(Expression.Lambda(Expression.Convert(body, typeof(object)))));
        Assert.AreEqual(0, source.Handlers);
        Assert.AreEqual(0, observer.CachedObservableExpressions);
    }

    /// <summary>
    /// A constant collection is listened to from the start, once, though only an arm reads it, and is let go of with the observation
    /// </summary>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AConstantInAnArmIsListenedToOnceFromTheStart(bool isTaken)
    {
        var log = new SubscriptionLog();
        var items = new RecordedCollection(log);
        var subject = new Subject();
        var observer = Graph();
        using (var observation = observer.Observe(Expression.Lambda<Func<Subject, object>>(Expression.Call(wrap, Expression.Condition(Expression.Property(Expression.Parameter(typeof(Subject)) is var parameter ? parameter : null!, nameof(Subject.Flag)), Expression.Property(Expression.Constant(items), "Count"), Expression.Constant(0))), parameter), subject))
        {
            Assert.AreEqual(1, log.Attachments().Count);
            if (isTaken)
            {
                subject.Flag = true;
                Assert.AreEqual(1, log.Attachments().Count(attachment => Equals(attachment, log.Describe(items, "CollectionChanged"))));
            }
        }
        Assert.AreEqual(0, log.Outstanding);
        Assert.AreEqual(0, observer.CachedObservableExpressions);
    }

    /// <summary>
    /// A collection which, as it is first listened to, interrupts the thread, and refuses to be listened to again
    /// </summary>
    public sealed class Interrupting :
        INotifyCollectionChanged
    {
        int additions;

        public int Additions =>
            additions;

        public InvalidOperationException Refusal { get; } = new("an accessor refuses");

        public int Zero =>
            0;

        public event NotifyCollectionChangedEventHandler? CollectionChanged
        {
            add
            {
                if (++additions > 1)
                    throw Refusal;
                Thread.CurrentThread.Interrupt();
                Thread.Sleep(Timeout.Infinite);
            }
            remove
            {
            }
        }
    }

    /// <summary>
    /// What a constant in an arm not taken throws as it is listened to again, an interrupt having kept it from being listened to, is reported naming the observation
    /// </summary>
    [TestMethodOnItsOwnThread]
    public void WhatAConstantInAnArmNotTakenThrowsLaterIsReported()
    {
        var items = new Interrupting();
        var parameter = Expression.Parameter(typeof(Subject));
        var lambda = Expression.Lambda<Func<Subject, int>>(Expression.Condition(Expression.Property(parameter, nameof(Subject.Flag)), Expression.Property(Expression.Constant(items), nameof(Interrupting.Zero)), Expression.Constant(1)), parameter);
        var observer = Graph();
        var reports = new List<ObserverUnhandledExceptionEventArgs>();
        observer.UnhandledException += (sender, e) =>
        {
            reports.Add(e);
            e.Handled = true;
        };
        using (var observation = observer.Observe(lambda, new Subject()))
        {
            Assert.ThrowsExactly<ThreadInterruptedException>(() => Thread.Sleep(patience), "the thread was not given its interrupt back");
            Assert.AreEqual(1, Read(observation));
            Assert.AreEqual(2, items.Additions, "the constant was not listened to again");
            Assert.AreEqual(1, reports.Count);
            Assert.AreSame(items.Refusal, reports[0].Exception);
            Assert.AreEqual(ObserverFaultKind.EventAccessor, reports[0].Kind);
        }
        Assert.AreEqual(0, observer.CachedObservableExpressions);
    }

    /// <summary>
    /// Two threads inside an arm's first read each make a value, one of which no observation comes to hold: each is disposed of once
    /// </summary>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void EachValueMadeInAnArmByTwoThreadsAtOnceIsDisposedOfOnce(bool switchedToByAChange)
    {
        var maker = new Maker();
        var observer = Graph();
        var first = new Subject { Flag = !switchedToByAChange };
        var second = new Subject { Flag = !switchedToByAChange };
        IObservableExpression<Subject, int> Observe(Subject subject) =>
            observer.Observe(s => s.Flag ? maker.Make(5).Value : 0, subject);
        var holding = switchedToByAChange ? Observe(first) : null;
        var reading = switchedToByAChange ? Observe(second) : null;
        maker.Gate.Arm();
        var thrown = new ConcurrentQueue<Exception>();
        var holder = Start(() =>
        {
            if (holding is null)
                holding = Observe(first);
            else
                first.Flag = true;
        }, thrown);
        Assert.IsTrue(maker.Gate.Entered.Wait(patience));
        try
        {
            Join(Start(() =>
            {
                if (reading is null)
                    reading = Observe(second);
                else
                    second.Flag = true;
            }, thrown), "the second observation");
            Assert.AreEqual(5, Read(reading!));
        }
        finally
        {
            maker.Gate.Released.Set();
        }
        Join(holder, "the first observation");
        Assert.IsTrue(thrown.IsEmpty, string.Join("; ", thrown));
        Assert.AreEqual(5, Read(holding!));
        Assert.AreEqual(2, maker.Made.Count);
        Assert.AreEqual(1, maker.Made.Sum(made => made.Disposals), "the value which nothing holds");
        holding!.Dispose();
        Assert.AreEqual(1, maker.Made.Sum(made => made.Disposals), "the value the other observation holds");
        reading!.Dispose();
        Assert.IsTrue(maker.Made.All(made => made.Disposals == 1), "each value is to be disposed of once");
        Assert.AreEqual(0, observer.CachedObservableExpressions);
    }

    /// <summary>
    /// What disposing of a value throws as an arm is first taken is reported by its kind, naming the value and the observation, and neither thrown into the change nor held as the observation's fault
    /// </summary>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void WhatDisposingOfAValueThrowsAsAnArmIsTakenIsReported(bool switchedToByAChange)
    {
        var throws = new InvalidOperationException("a value refuses to be disposed of");
        var maker = new Maker { FirstThrows = throws };
        var observer = Graph();
        var reports = new ConcurrentQueue<ObserverUnhandledExceptionEventArgs>();
        observer.UnhandledException += (sender, e) =>
        {
            reports.Enqueue(e);
            e.Handled = true;
        };
        var first = new Subject { Flag = !switchedToByAChange };
        IObservableExpression<Subject, int> Observe(Subject subject) =>
            observer.Observe(s => s.Flag ? maker.Make(5).Value : 0, subject);
        var holding = switchedToByAChange ? Observe(first) : null;
        maker.Gate.Arm();
        var thrown = new ConcurrentQueue<Exception>();
        var holder = Start(() =>
        {
            if (holding is null)
                holding = Observe(first);
            else
                first.Flag = true;
        }, thrown);
        Assert.IsTrue(maker.Gate.Entered.Wait(patience));
        IObservableExpression<Subject, int>? reading = null;
        try
        {
            Join(Start(() => reading = Observe(new Subject { Flag = true }), thrown), "the second observation");
        }
        finally
        {
            maker.Gate.Released.Set();
        }
        Join(holder, "the first observation");
        Assert.IsTrue(thrown.IsEmpty, string.Join("; ", thrown));
        Assert.AreEqual(5, Read(holding!));
        Assert.AreEqual(1, reports.Count);
        Assert.IsTrue(reports.TryPeek(out var report));
        Assert.AreSame(throws, report.Exception);
        Assert.AreEqual(ObserverFaultKind.ValueDisposal, report.Kind);
        holding!.Dispose();
        reading!.Dispose();
        Assert.AreEqual(0, observer.CachedObservableExpressions);
    }

    /// <summary>
    /// An observation let go of by the very read which first takes an arm leaves nothing listening or cached, and what removing a handler throws meanwhile is reported as that
    /// </summary>
    [TestMethod]
    [DataRow("conditional", true, false)]
    [DataRow("conditional", false, false)]
    [DataRow("conditional", true, true)]
    [DataRow("and", true, false)]
    [DataRow("or", true, false)]
    [DataRow("coalesce", true, false)]
    [DataRow("try", true, false)]
    public void AnObservationDisposedOfByAnArmsFirstReadLeavesNothing(string kind, bool isThreadSafe, bool removalThrows)
    {
        var source = new Source();
        var subject = new Subject();
        var observer = Graph(isThreadSafe);
        var reports = new List<ObserverUnhandledExceptionEventArgs>();
        observer.UnhandledException += (sender, e) =>
        {
            reports.Add(e);
            e.Handled = true;
        };
        var observation = observer.Observe(Moodily(kind, source, new Moody()), subject);
        source.Intercept(observation.Dispose);
        source.RemovalThrows = removalThrows ? new InvalidOperationException("an accessor refuses") : null;
        subject.Flag = true;
        Assert.AreNotEqual(0, source.Gate.Passed, "the arm was never read");
        Assert.IsTrue(observation.IsDisposed);
        Assert.AreEqual(0, source.Handlers);
        Assert.AreEqual(0, observer.CachedObservableExpressions);
        Assert.AreEqual(removalThrows ? 1 : 0, reports.Count);
        if (removalThrows)
        {
            Assert.AreSame(source.RemovalThrows, reports[0].Exception);
            Assert.AreEqual(ObserverFaultKind.EventAccessor, reports[0].Kind);
        }
    }

    /// <summary>
    /// An observation let go of on another thread while a change is inside an arm's first read leaves nothing listening or cached once that change is made
    /// </summary>
    [TestMethod]
    public void AnObservationDisposedOfOnAnotherThreadDuringAnArmsFirstReadLeavesNothing()
    {
        var source = new Source();
        var subject = new Subject();
        var observer = Graph();
        var observation = observer.Observe(s => s.Flag ? source.Slow : 0, subject);
        source.Gate.Arm();
        var thrown = new ConcurrentQueue<Exception>();
        var changing = Start(() => subject.Flag = true, thrown);
        Assert.IsTrue(source.Gate.Entered.Wait(patience));
        try
        {
            Join(Start(observation.Dispose, thrown), "the disposal");
        }
        finally
        {
            source.Gate.Released.Set();
        }
        Join(changing, "the change");
        Assert.IsTrue(thrown.IsEmpty, string.Join("; ", thrown));
        Assert.AreEqual(0, source.Handlers);
        Assert.AreEqual(0, observer.CachedObservableExpressions);
    }

    /// <summary>
    /// Two threads, each inside the first read of an arm which observes the expression the other is reading, both finish
    /// </summary>
    [TestMethod]
    public void TwoArmsWhoseFirstReadsObserveEachOtherAreBothRead()
    {
        var one = new Source();
        var two = new Source { Slow = 7 };
        var flagged = new Subject { Flag = true };
        var observer = Graph();
        var inside = new Barrier(2);
        var inner = new ConcurrentQueue<object?>();
        one.Intercept(() =>
        {
            inside.SignalAndWait(patience);
            using var other = observer.Observe(s => s.Flag ? two.Slow : 0, flagged);
            inner.Enqueue(Read(other));
        });
        two.Intercept(() =>
        {
            inside.SignalAndWait(patience);
            using var other = observer.Observe(s => s.Flag ? one.Slow : 0, flagged);
            inner.Enqueue(Read(other));
        });
        var thrown = new ConcurrentQueue<Exception>();
        IObservableExpression<Subject, int>? overOne = null;
        IObservableExpression<Subject, int>? overTwo = null;
        var first = Start(() => overOne = observer.Observe(s => s.Flag ? one.Slow : 0, flagged), thrown);
        var second = Start(() => overTwo = observer.Observe(s => s.Flag ? two.Slow : 0, flagged), thrown);
        Join(first, "the first");
        Join(second, "the second");
        Assert.IsTrue(thrown.IsEmpty, string.Join("; ", thrown));
        CollectionAssert.AreEquivalent(new object?[] { 5, 7 }, inner.ToArray());
        Assert.AreEqual(5, Read(overOne!));
        Assert.AreEqual(7, Read(overTwo!));
        overOne!.Dispose();
        overTwo!.Dispose();
        Assert.AreEqual(0, observer.CachedObservableExpressions);
        Assert.AreEqual(0, one.Handlers + two.Handlers);
    }

    /// <summary>
    /// A getter which, the first time it is read, observes the expression whose arm reads it is given what the arm evaluates to, on its own thread or another
    /// </summary>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AGetterWhichOnceObservesTheExpressionItIsPartOfReadsWhatTheArmEvaluatesTo(bool onAnotherThread)
    {
        var source = new Source();
        var subject = new Subject { Flag = true };
        var observer = Graph();
        object? inner = null;
        void Observe()
        {
            using var observation = observer.Observe(s => s.Flag ? source.Slow : 0, subject);
            inner = Read(observation);
        }
        var thrown = new ConcurrentQueue<Exception>();
        source.Intercept(() =>
        {
            if (onAnotherThread)
                Join(Start(Observe, thrown), "the inner observation");
            else
                Observe();
        });
        using (var observation = observer.Observe(s => s.Flag ? source.Slow : 0, subject))
        {
            Assert.IsTrue(thrown.IsEmpty, string.Join("; ", thrown));
            Assert.AreEqual(5, inner);
            Assert.AreEqual(5, Read(observation));
        }
        Assert.AreEqual(0, observer.CachedObservableExpressions);
        Assert.AreEqual(0, source.Handlers);
    }

    /// <summary>
    /// A source which announces its change as it is first read in the course of the change which takes the arm is read again, and what it announces afterward is followed
    /// </summary>
    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void AnArmTakenByAChangeWhileItsSourceChangesShowsTheLastValue(bool isThreadSafe)
    {
        var source = new Source();
        var subject = new Subject();
        var observer = Graph(isThreadSafe);
        using (var observation = observer.Observe(s => s.Flag ? source.Slow : 0, subject))
        {
            var announced = new List<object?>();
            observation.PropertyChanged += (sender, e) => announced.Add(Read(observation));
            source.Intercept(() => source.Slow = 6);
            subject.Flag = true;
            Assert.AreEqual(6, Read(observation));
            source.Slow = 7;
            CollectionAssert.AreEqual(new object?[] { 6, 7 }, announced);
        }
        Assert.AreEqual(0, observer.CachedObservableExpressions);
        Assert.AreEqual(0, source.Handlers);
    }

    /// <summary>
    /// An interrupt of the thread as an arm is first read in the course of a change is given back to the thread, and the arm is read again
    /// </summary>
    [TestMethodOnItsOwnThread]
    public void AnArmWhoseFirstReadIsInterruptedIsReadAgain()
    {
        var source = new Source();
        var subject = new Subject();
        var observer = Graph();
        using (var observation = observer.Observe(s => s.Flag ? source.Slow : 0, subject))
        {
            source.Intercept(() =>
            {
                Thread.CurrentThread.Interrupt();
                Thread.Sleep(Timeout.Infinite);
            });
            subject.Flag = true;
            Assert.ThrowsExactly<ThreadInterruptedException>(() => Thread.Sleep(patience), "the thread was not given its interrupt back");
            Assert.AreEqual(5, Read(observation));
            source.Slow = 6;
            Assert.AreEqual(6, Read(observation));
        }
        Assert.AreEqual(0, observer.CachedObservableExpressions);
        Assert.AreEqual(0, source.Handlers);
    }

    /// <summary>
    /// An interrupt which ends the building of an arm rather than a read is given back to the thread, and the arm is built again
    /// </summary>
    [TestMethodOnItsOwnThread]
    public void AnArmWhoseBuildingIsInterruptedIsBuiltAgain()
    {
        var source = new Source();
        var moody = new Moody();
        var subject = new Subject();
        var observer = Graph();
        using (var observation = observer.Observe(Moodily("conditional", source, moody), subject))
        {
            ThreadInterruptedException? interrupt = null;
            try
            {
                Thread.CurrentThread.Interrupt();
                Thread.Sleep(Timeout.Infinite);
            }
            catch (ThreadInterruptedException ex)
            {
                interrupt = ex;
            }
            moody.Throws = interrupt;
            subject.Flag = true;
            moody.Throws = null;
            Assert.AreEqual(1, moody.Refused);
            Assert.ThrowsExactly<ThreadInterruptedException>(() => Thread.Sleep(patience), "the thread was not given its interrupt back");
            Assert.AreEqual(5, Read(observation));
        }
        Assert.AreEqual(0, observer.CachedObservableExpressions);
        Assert.AreEqual(0, source.Handlers);
    }

    /// <summary>
    /// Threads which make, change, read once and dispose of observations sharing what their arms read are never given anything the sources never held together, and leave the last value of each to be shown
    /// </summary>
    [TestMethod]
    public void ObservationsMadeAndSwitchedOnSeveralThreadsNeverShowADefault()
    {
        var observer = new ExpressionObserver(new ExpressionObserverOptions());
        var wrong = new ConcurrentQueue<string>();
        var thrown = new ConcurrentQueue<Exception>();
        for (var round = 0; round < 60 && wrong.IsEmpty && thrown.IsEmpty; ++round)
        {
            var source = new Source { Lingers = true, Slow = 1000 };
            Expression<Func<Subject, object>> inAnArm = s => Wrap(s.Flag ? source.Slow + 1 : 0);
            Expression<Func<Subject, object>> outsideAny = s => Wrap(source.Slow + 1);
            Expression<Func<Subject, object>> alone = s => Wrap(s.Flag ? source.Slow : 0);
            var starting = new Barrier(4);
            Thread Observing(int kind) =>
                Start(() =>
                {
                    var subject = new Subject { Flag = kind == 0 };
                    starting.SignalAndWait(patience);
                    using var observation = observer.Observe(kind == 2 ? outsideAny : inAnArm, subject);
                    subject.Flag = true;
                    if (Read(observation) is not int read || read < 1001)
                        wrong.Enqueue($"round {round}, kind {kind}: {Read(observation)}");
                }, thrown);
            var threads = new[] { Observing(0), Observing(1), Observing(2) };
            var last = new Subject();
            using (var lasting = observer.Observe(alone, last))
            {
                starting.SignalAndWait(patience);
                last.Flag = true;
                for (var value = 1001; value < 1004; ++value)
                    source.Slow = value;
                foreach (var thread in threads)
                    Join(thread, "a round");
                if (!Equals(Read(lasting), 1003))
                    wrong.Enqueue($"round {round}, last: {Read(lasting)}");
            }
            if (observer.CachedObservableExpressions != 0 || source.Handlers != 0)
                wrong.Enqueue($"round {round}: {observer.CachedObservableExpressions} nodes and {source.Handlers} handlers left");
        }
        Assert.IsTrue(thrown.IsEmpty, string.Join("; ", thrown));
        Assert.IsTrue(wrong.IsEmpty, string.Join("; ", wrong));
    }
}