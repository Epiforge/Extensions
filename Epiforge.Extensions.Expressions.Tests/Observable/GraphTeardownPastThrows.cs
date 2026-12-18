namespace Epiforge.Extensions.Expressions.Tests.Observable;

/// <summary>
/// A graph node of each kind which reads two sources through its operands, let go of while removing a handler from either source throws, still lets go of both, and what letting go of each threw is reported, not thrown into the Dispose
/// </summary>
[TestClass]
public class GraphTeardownPastThrows
{
    public sealed class Calls
    {
        public int Fail(int value) =>
            value > 0 ? throw new InvalidOperationException("this fails for a positive value") : value;
    }

    public sealed class Pair
    {
        public Pair()
        {
        }

        public Pair(int a, int b)
        {
            A = a;
            B = b;
        }

        public int A { get; set; }

        public int B { get; set; }
    }

    /// <summary>
    /// A source which counts its handlers and, once armed, throws as each handler is removed, once it is removed
    /// </summary>
    public sealed class Source(int value) :
        INotifyPropertyChanged
    {
        int handlerCount;
        PropertyChangedEventHandler? handlers;
        ThrownOnPurpose? onPurpose;
        int throwsOnRemove;

        public int HandlerCount =>
            Volatile.Read(ref handlerCount);

        public int this[int index] =>
            value + index;

        public Source Self =>
            this;

        public int Value =>
            value;

        public event PropertyChangedEventHandler? PropertyChanged
        {
            add
            {
                lock (this)
                {
                    handlers += value;
                    ++handlerCount;
                }
            }
            remove
            {
                lock (this)
                {
                    var before = handlers;
                    handlers -= value;
                    if (!ReferenceEquals(before, handlers))
                        --handlerCount;
                }
                if (Volatile.Read(ref throwsOnRemove) != 0)
                    throw Volatile.Read(ref onPurpose)!.Keep(new SourceRemovalException(), this);
            }
        }

        internal void ThrowOnEveryRemove(ThrownOnPurpose keeping)
        {
            Volatile.Write(ref onPurpose, keeping);
            Volatile.Write(ref throwsOnRemove, 1);
        }
    }

    public sealed class SourceRemovalException :
        Exception
    {
    }

    sealed class TraceRecorder :
        Microsoft.Extensions.Logging.ILogger
    {
        public ConcurrentQueue<(string EventName, string Message)> Entries { get; } = new();

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull =>
            null;

        public bool IsEnabled(Microsoft.Extensions.Logging.LogLevel logLevel) =>
            true;

        public void Log<TState>(Microsoft.Extensions.Logging.LogLevel logLevel, Microsoft.Extensions.Logging.EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            Entries.Enqueue((eventId.Name ?? string.Empty, formatter(state, exception)));
    }

    static void LetGo<TResult>(ExpressionObserver observer, Expression<Func<Source, TResult>> lambda, Source read, Source other, TraceRecorder? recorder = null, string? letGoOf = null)
    {
        var observation = observer.Observe(lambda, read);
        Assert.AreNotEqual(0, read.HandlerCount, "nothing subscribed to the argument, so this row does not try what it is for");
        Assert.AreNotEqual(0, other.HandlerCount, "nothing subscribed to the other source, so this row does not try what it is for");
        Assert.AreNotEqual(0, observer.CachedObservableExpressions, "the observation was not built by the graph, so this row does not try what it is for");
        var onPurpose = new ThrownOnPurpose(ObserverFaultKind.EventAccessor);
        onPurpose.About(read);
        onPurpose.About(other);
        using var reported = onPurpose.Expect();
        read.ThrowOnEveryRemove(onPurpose);
        other.ThrowOnEveryRemove(onPurpose);
        Exception? reached = null;
        try
        {
            observation.Dispose();
        }
        catch (Exception ex)
        {
            reached = ex;
        }
        onPurpose.AssertReported(reported, reached, "letting go");
        var thrown = onPurpose.Thrown[0];
        Assert.AreEqual(0, read.HandlerCount, $"the observation kept a handler on the argument; what was thrown: {thrown.StackTrace}");
        Assert.AreEqual(0, other.HandlerCount, $"the observation kept a handler on the other source, letting go of one operand having thrown; what was thrown: {thrown.StackTrace}");
        if (recorder is not null)
            Assert.IsTrue(recorder.Entries.Any(entry => entry.EventName == "Epiforge_Extensions_Expressions_ExpressionDisposed" && entry.Message.Contains(letGoOf!, StringComparison.Ordinal)), $"the node of the kind tried did not finish being let go of, letting go of its operand having thrown; the nodes let go of were [{string.Join(" / ", recorder.Entries.Where(entry => entry.EventName == "Epiforge_Extensions_Expressions_ExpressionDisposed").Select(entry => entry.Message))}]");
    }

    [TestMethod]
    [DataRow("conditional")]
    [DataRow("index")]
    [DataRow("method call")]
    [DataRow("invocation")]
    [DataRow("member init")]
    [DataRow("new")]
    [DataRow("new array init")]
    [DataRow("try")]
    [DataRow("type binary")]
    [DataRow("unary")]
    public void ANodeLetsGoOfBothOperandsThoughLettingGoOfOneThrows(string kind)
    {
        var read = new Source(5);
        var other = new Source(7);
        var calls = new Calls();
        Func<int, int, int> sum = (a, b) => a + b;
        var recorder = new TraceRecorder();
        var observer = ExpressionObserverHelpers.Create(false, new ExpressionObserverOptions { Logger = recorder });
        switch (kind)
        {
            case "conditional":
                LetGo(observer, x => x.Value > 0 ? other.Value : 0, read, other);
                break;
            case "index":
                LetGo(observer, x => x.Self[other.Value], read, other);
                break;
            case "method call":
                LetGo(observer, x => Math.Max(x.Value, other.Value), read, other);
                break;
            case "invocation":
                LetGo(observer, x => sum(x.Value, other.Value), read, other);
                break;
            case "member init":
                LetGo(observer, x => new Pair { A = x.Value, B = other.Value }, read, other);
                break;
            case "new":
                LetGo(observer, x => new Pair(x.Value, other.Value), read, other);
                break;
            case "new array init":
                LetGo(observer, x => new[] { x.Value, other.Value }, read, other);
                break;
            case "try":
                var parameter = Expression.Parameter(typeof(Source), "x");
                var body = Expression.Call(Expression.Constant(calls), typeof(Calls).GetMethod(nameof(Calls.Fail))!, Expression.Property(parameter, nameof(Source.Value)));
                Expression<Func<int>> handler = () => other.Value;
                LetGo(observer, Expression.Lambda<Func<Source, int>>(Expression.TryCatch(body, Expression.Catch(typeof(InvalidOperationException), handler.Body)), parameter), read, other);
                break;
            case "type binary":
                LetGo(observer, x => (object)(x.Value + other.Value) is int, read, other, recorder, " Is Int32)");
                break;
            default:
                LetGo(observer, x => -(x.Value + other.Value), read, other, recorder, "observation of -(");
                break;
        }
    }
}
