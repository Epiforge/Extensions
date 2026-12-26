namespace Epiforge.Extensions.Expressions.Tests.Observable;

/// <summary>
/// An exception which escapes the building of a graph reaches whoever asked for the observation, whatever letting go of what was built throws besides, and leaves everything built so far let go of once: what another observation reads stays with it, and what none does is not listened to any longer
/// </summary>
[TestClass]
public class GraphBuildPastThrows
{
    /// <summary>
    /// A collection which refuses its handlers, which no one can be told of but whoever observes it, since the graph listens to it as it is built
    /// </summary>
    public sealed class Refusing :
        INotifyCollectionChanged
    {
        public int Zero =>
            0;

        public event NotifyCollectionChangedEventHandler? CollectionChanged
        {
            add => throw new RefusedException();
            remove
            {
            }
        }
    }

    public sealed class RefusedException :
        Exception
    {
    }

    public sealed class RemovalException :
        Exception
    {
    }

    public sealed class Pair(int a, int b)
    {
        public int A { get; set; } = a;

        public int B { get; set; } = b;
    }

    public sealed class Source :
        INotifyPropertyChanged
    {
        PropertyChangedEventHandler? handlers;
        int value = 1;

        public int HandlerCount =>
            handlers?.GetInvocationList().Length ?? 0;

        public int this[int a, int b] =>
            a + b;

        public Source Self =>
            this;

        public bool ThrowsOnRemove { get; set; }

        public int Value
        {
            get => value;
            set
            {
                this.value = value;
                handlers?.Invoke(this, new PropertyChangedEventArgs(nameof(Value)));
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged
        {
            add => handlers += value;
            remove
            {
                handlers -= value;
                if (ThrowsOnRemove)
                    throw new RemovalException();
            }
        }

        public int Add(int a, int b) =>
            a + b;
    }

    /// <summary>
    /// Records what is written of an exception at the level of a warning
    /// </summary>
    sealed class Warnings :
        Microsoft.Extensions.Logging.ILogger
    {
        public ConcurrentQueue<Exception?> Entries { get; } = new();

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull =>
            null;

        public bool IsEnabled(Microsoft.Extensions.Logging.LogLevel logLevel) =>
            logLevel >= Microsoft.Extensions.Logging.LogLevel.Warning;

        public void Log<TState>(Microsoft.Extensions.Logging.LogLevel logLevel, Microsoft.Extensions.Logging.EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            Entries.Enqueue(exception);
    }

    /// <summary>
    /// Measures how far down the thread's stack the observer has ever been as it wrote to its logger, which it does as it lets go of each node
    /// </summary>
    sealed class StackDepths :
        Microsoft.Extensions.Logging.ILogger
    {
        public long Lowest { get; private set; } = long.MaxValue;

        public static long Here()
        {
            byte local = 0;
            return (long)Unsafe.ByteOffset(ref Unsafe.NullRef<byte>(), ref local);
        }

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull =>
            null;

        public bool IsEnabled(Microsoft.Extensions.Logging.LogLevel logLevel) =>
            true;

        public void Log<TState>(Microsoft.Extensions.Logging.LogLevel logLevel, Microsoft.Extensions.Logging.EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            Lowest = Math.Min(Lowest, Here());
    }

    static Expression<Func<Source, object>> LambdaOf(string kind, Refusing refusing) =>
        kind switch
        {
            "binary" => s => s.Value + refusing.Zero,
            "coalesce" => s => (int?)s.Value ?? refusing.Zero,
            "conditional" => s => s.Value > 0 ? refusing.Zero : 0,
            "construction" => s => new Pair(s.Value, refusing.Zero),
            "index" => s => s.Self[s.Value, refusing.Zero],
            "initialization" => s => new Pair(s.Value, 0) { A = s.Value, B = refusing.Zero },
            "invocation" => Invocation(refusing),
            "logical" => s => s.Value > 0 && refusing.Zero > 0,
            "method call" => s => s.Self.Add(s.Value, refusing.Zero),
            "new array" => s => new int[] { s.Value, refusing.Zero },
            _ => Try(refusing)
        };

    static Expression<Func<Source, object>> Invocation(Refusing refusing)
    {
        Expression<Func<int, int, object>> body = (a, b) => a + b;
        Expression<Func<Source, int>> first = s => s.Value;
        Expression<Func<Source, int>> second = s => refusing.Zero;
        return Expression.Lambda<Func<Source, object>>(Expression.Invoke(body, first.Body, second.Body), first.Parameters);
    }

    static Expression<Func<Source, object>> Try(Refusing refusing)
    {
        Expression<Func<Source, object>> body = s => s.Value;
        Expression<Func<Source, object>> handler = s => refusing.Zero;
        return Expression.Lambda<Func<Source, object>>(Expression.TryCatch(body.Body, Expression.Catch(typeof(FormatException), handler.Body)), body.Parameters);
    }

    /// <summary>
    /// Puts the collection itself where a lambda captured the variable holding it, so that the graph's node of it is a constant's, which listens to it
    /// </summary>
    sealed class Uncaptured :
        ExpressionVisitor
    {
        protected override Expression VisitMember(MemberExpression node) =>
            node.Type == typeof(Refusing) && node is { Expression: ConstantExpression { Value: { } closure }, Member: FieldInfo field } ? Expression.Constant(field.GetValue(closure)) : base.VisitMember(node);
    }

    static Expression<Func<Source, object>> Refused(string kind) =>
        (Expression<Func<Source, object>>)new Uncaptured().Visit(LambdaOf(kind, new Refusing()));

    static ExpressionObserver Observer(Microsoft.Extensions.Logging.ILogger? logger = null) =>
        new(new ExpressionObserverOptions { Logger = logger, UseObservationAcceleration = false });

    [TestMethod]
    [DataRow("binary")]
    [DataRow("coalesce")]
    [DataRow("conditional")]
    [DataRow("construction")]
    [DataRow("index")]
    [DataRow("initialization")]
    [DataRow("invocation")]
    [DataRow("logical")]
    [DataRow("method call")]
    [DataRow("new array")]
    [DataRow("try")]
    public void AnOperandAnotherObservationReadsStaysWithIt(string kind)
    {
        var source = new Source();
        var observer = Observer();
        using (var observation = observer.Observe(s => s.Value, source))
        {
            Assert.AreEqual(1, observation.Evaluation.Result);
            var cached = observer.CachedObservableExpressions;
            Assert.AreNotEqual(0, cached, "the observation was not built by the graph, so this row does not try what it is for");
            Assert.ThrowsExactly<RefusedException>(() => observer.Observe(Refused(kind), source));
            Assert.AreEqual(1, source.HandlerCount, "the other observation is not listening to its source as it was");
            Assert.AreEqual(cached, observer.CachedObservableExpressions, "the nodes cached are not those of the other observation");
            source.Value = 2;
            Assert.AreEqual(2, observation.Evaluation.Result, "the other observation did not take a change after the building which threw");
        }
        Assert.AreEqual(0, source.HandlerCount);
        Assert.AreEqual(0, observer.CachedObservableExpressions);
    }

    [TestMethod]
    [DataRow("binary")]
    [DataRow("coalesce")]
    [DataRow("conditional")]
    [DataRow("construction")]
    [DataRow("index")]
    [DataRow("initialization")]
    [DataRow("invocation")]
    [DataRow("logical")]
    [DataRow("method call")]
    [DataRow("new array")]
    [DataRow("try")]
    public void WhatLettingGoThrowsNeitherHidesWhatBuildingThrewNorIsLost(string kind)
    {
        var source = new Source { ThrowsOnRemove = true };
        var warnings = new Warnings();
        var observer = Observer(warnings);
        Assert.ThrowsExactly<RefusedException>(() => observer.Observe(Refused(kind), source));
        Assert.AreEqual(0, source.HandlerCount);
        Assert.AreEqual(0, observer.CachedObservableExpressions);
        Assert.AreEqual(1, warnings.Entries.Count(exception => exception is RemovalException), "what letting go threw was not told of once");
    }

    static long LowestObserving(int levels)
    {
        var body = (Expression)Expression.Property(Expression.Constant(new Refusing()), nameof(Refusing.Zero));
        for (var i = 1; i <= levels; ++i)
            body = Expression.Add(body, Expression.Constant(i));
        var lambda = Expression.Lambda<Func<int>>(body);
        long depth = 0;
        ExceptionDispatchInfo? thrown = null;
        var thread = new Thread(() =>
        {
            try
            {
                var depths = new StackDepths();
                var observer = Observer(depths);
                var top = StackDepths.Here();
                Assert.ThrowsExactly<RefusedException>(() => observer.Observe(lambda));
                Assert.AreNotEqual(long.MaxValue, depths.Lowest, "nothing was written to the logger, so this row measures nothing");
                depth = top - depths.Lowest;
            }
            catch (Exception ex)
            {
                thrown = ExceptionDispatchInfo.Capture(ex);
            }
        }, 256 * 1024 * 1024);
        thread.Start();
        thread.Join();
        thrown?.Throw();
        return depth;
    }

    /// <summary>
    /// Measures the stack between a shallow expression and a deep one whose innermost operand throws as it is built, on a thread with far more stack than either needs, so that nothing can overflow it
    /// </summary>
    [TestMethod]
    public void EachLevelCostsLittleStackAsAnExceptionEscapesIt()
    {
        LowestObserving(10);
        var each = (LowestObserving(210) - LowestObserving(10)) / 200;
        Console.WriteLine($"{each} bytes of stack for each level");
        Assert.IsTrue(each < 4096, $"each level cost {each} bytes of stack");
    }
}
