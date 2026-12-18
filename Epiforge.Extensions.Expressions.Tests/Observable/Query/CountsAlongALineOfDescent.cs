namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// Elements whose getters announce changes of one another as they are read are counted along the line of descent of the change that set them going, so that a cycle is faulted at the unit it comes round to the limit for, while a chain or a fan with no cycle in it settles
/// </summary>
[TestClass]
public class CountsAlongALineOfDescent
{
    /// <summary>
    /// An element whose rank, as it is read, announces a change of whichever element a script names for that read, counting the reads since the script was given
    /// </summary>
    public sealed class Announcer(string label, int rank) :
        INotifyPropertyChanged
    {
        PropertyChangedEventHandler? handlers;
        int rank = rank;
        int reads;
        Func<int, Announcer?>? script;
        int scriptedFrom;

        public string Label { get; } = label;

        public int Rank
        {
            get
            {
                var read = Interlocked.Increment(ref reads);
                if (Volatile.Read(ref script) is { } announcing && announcing(read - Volatile.Read(ref scriptedFrom)) is { } announced)
                    announced.Raise(nameof(Rank));
                return Volatile.Read(ref rank);
            }
            set
            {
                Volatile.Write(ref rank, value);
                Raise(nameof(Rank));
            }
        }

        public int Reads =>
            Volatile.Read(ref reads);

        public event PropertyChangedEventHandler? PropertyChanged
        {
            add
            {
                lock (this)
                    handlers += value;
            }
            remove
            {
                lock (this)
                    handlers -= value;
            }
        }

        void Raise(string propertyName)
        {
            Interlocked.MemoryBarrier();
            Volatile.Read(ref handlers)?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }

        /// <summary>
        /// Has each read from here on announce a change of the element the specified script names for it, the reads being counted from one
        /// </summary>
        public void Script(Func<int, Announcer?>? announcing)
        {
            Volatile.Write(ref scriptedFrom, Reads);
            Volatile.Write(ref script, announcing);
        }

        public override string ToString() =>
            Label;
    }

    sealed class RecordingLogger :
        Microsoft.Extensions.Logging.ILogger
    {
        readonly ConcurrentQueue<string> neverSettled = new();

        public IReadOnlyList<string> NeverSettled =>
            [.. neverSettled];

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull =>
            null;

        public bool IsEnabled(Microsoft.Extensions.Logging.LogLevel logLevel) =>
            true;

        public void Log<TState>(Microsoft.Extensions.Logging.LogLevel logLevel, Microsoft.Extensions.Logging.EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (eventId.Name == "Epiforge_Extensions_Expressions_EvaluationNeverSettled")
                neverSettled.Enqueue(formatter(state, exception));
        }
    }

    /// <summary>
    /// A query of the specified kind over announcers, observing its elements itself, whose lambda reads an element's rank and a shared value, with what it holds and its fault read the same way for each kind
    /// </summary>
    sealed class Observed :
        IDisposable
    {
        public Observed(string kind, IReadOnlyList<Announcer> elements, ElementChangeClaims.Claimed shared)
        {
            Logger = new RecordingLogger();
            Source = new ObservableRangeCollection<Announcer>(elements);
            sourceQuery = new CollectionObserver(ExpressionObserverHelpers.Create(true, new ExpressionObserverOptions { Logger = Logger, ObservesElementsDirectly = true })).ObserveReadOnlyList(Source);
            switch (kind)
            {
                case "where":
                    var filter = sourceQuery.ObserveWhere(announcer => announcer.Rank + shared.Rank > 3);
                    ElementObservation.AssertObserves(filter, true);
                    query = filter;
                    fault = () => filter.OperationFault;
                    holds = announcer => filter.Contains(announcer);
                    break;
                case "select":
                    var projection = sourceQuery.ObserveSelect(announcer => announcer.Rank + shared.Rank);
                    ElementObservation.AssertObserves(projection, true);
                    query = projection;
                    fault = () => projection.OperationFault;
                    holds = announcer => projection[Source.IndexOf(announcer)] == announcer.Rank + shared.Rank;
                    break;
                default:
                    var ordering = sourceQuery.ObserveOrderBy(announcer => (IComparable)(announcer.Rank + shared.Rank));
                    OrderingObservedDirectly.AssertObserves(ordering, true);
                    query = ordering;
                    fault = () => ordering.OperationFault;
                    holds = announcer => ordering.Contains(announcer);
                    break;
            }
        }

        readonly Func<Exception?> fault;
        readonly Func<Announcer, bool> holds;
        readonly IDisposable query;
        readonly IObservableCollectionQuery<Announcer> sourceQuery;

        public Exception? Fault =>
            fault();

        public RecordingLogger Logger { get; }

        public ObservableRangeCollection<Announcer> Source { get; }

        public void Dispose()
        {
            query.Dispose();
            sourceQuery.Dispose();
        }

        public bool Holds(Announcer announcer) =>
            holds(announcer);
    }

    static readonly TimeSpan patience = TimeSpan.FromSeconds(10);

    static void ChangeOnAnotherThread(Action change, string what) =>
        Assert.IsTrue(Task.Factory.StartNew(change, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default).Wait(patience), what);

    static IEnumerable<string> NeverSettling(Exception? fault)
    {
        for (var current = fault; current is not null; current = current.InnerException)
        {
            if (current.Message.Contains("never settled", StringComparison.Ordinal))
                yield return current.Message;
            if (current is AggregateException aggregate)
                foreach (var inner in aggregate.InnerExceptions)
                    foreach (var message in NeverSettling(inner))
                        yield return message;
        }
    }

    [TestMethod]
    [DataRow("where")]
    [DataRow("select")]
    [DataRow("order by")]
    public void ACycleWhichDoesNotPassThroughTheUnitItBeganWithFaultsTheUnitItComesRoundTo(string kind)
    {
        var shared = new ElementChangeClaims.Claimed(0);
        var a = new Announcer("A", 5);
        var b = new Announcer("B", 5);
        var c = new Announcer("C", 5);
        using var observed = new Observed(kind, [a, b, c], shared);
        Assert.IsNull(observed.Fault);
        a.Script(read => read == 1 ? b : null);
        b.Script(_ => c);
        c.Script(_ => b);
        var readsOfB = b.Reads;
        ChangeOnAnotherThread(() => a.Rank = 6, "the change of an element which announces one of two elements announcing each other never finished");
        b.Script(null);
        c.Script(null);
        Assert.AreEqual(8, b.Reads - readsOfB, "the element the cycle came round to was not read the limit's number of times");
        var faults = NeverSettling(observed.Fault).ToList();
        Assert.IsTrue(faults.Count > 0 && faults.All(message => message.StartsWith("B ", StringComparison.Ordinal)), $"the fault was {observed.Fault?.ToString() ?? "none"}");
        Assert.AreEqual(1, observed.Logger.NeverSettled.Count, $"the warnings were [{string.Join(" / ", observed.Logger.NeverSettled)}]");
        Assert.IsTrue(observed.Holds(a) && observed.Holds(c), "an element outside the unit the cycle came round to does not hold its value");
    }

    [TestMethod]
    [DataRow("where")]
    [DataRow("select")]
    [DataRow("order by")]
    public void AChainWithNoCycleLongerThanTheLimitSettles(string kind)
    {
        var shared = new ElementChangeClaims.Claimed(0);
        var elements = Enumerable.Range(0, 12).Select(i => new Announcer($"e{i}", 5)).ToArray();
        using var observed = new Observed(kind, elements, shared);
        Assert.IsNull(observed.Fault);
        for (var i = 0; i < elements.Length - 1; ++i)
        {
            var next = elements[i + 1];
            elements[i].Script(read => read == 1 ? next : null);
        }
        var readsOfLast = elements[^1].Reads;
        ChangeOnAnotherThread(() => elements[0].Rank = 6, "the change of the first of a chain of elements each announcing the next never finished");
        Assert.IsTrue(elements[^1].Reads > readsOfLast, "the last element of the chain was never evaluated");
        Assert.IsNull(observed.Fault, $"the fault was {observed.Fault}");
        Assert.AreEqual(0, observed.Logger.NeverSettled.Count, $"the warnings were [{string.Join(" / ", observed.Logger.NeverSettled)}]");
        Assert.IsTrue(elements.All(observed.Holds), "an element of the chain does not hold its value");
    }

    [TestMethod]
    [DataRow("where")]
    [DataRow("select")]
    [DataRow("order by")]
    public void AUnitsOwnAnnouncementsAndTheCycleTheyLeadToAreCountedAlongOneLine(string kind)
    {
        var shared = new ElementChangeClaims.Claimed(0);
        var x = new Announcer("X", 5);
        var y = new Announcer("Y", 5);
        using var observed = new Observed(kind, [x, y], shared);
        Assert.IsNull(observed.Fault);
        x.Script(read => read <= 3 ? x : y);
        y.Script(_ => x);
        var readsOfX = x.Reads;
        ChangeOnAnotherThread(() => x.Rank = 6, "the change of an element which announces itself and then another which announces it back never finished");
        x.Script(null);
        y.Script(null);
        Assert.AreEqual(8, x.Reads - readsOfX, "the element was not read the limit's number of times along the line its own announcements began");
        var faults = NeverSettling(observed.Fault).ToList();
        Assert.IsTrue(faults.Count > 0 && faults.All(message => message.StartsWith("X ", StringComparison.Ordinal)), $"the fault was {observed.Fault?.ToString() ?? "none"}");
        Assert.AreEqual(1, observed.Logger.NeverSettled.Count, $"the warnings were [{string.Join(" / ", observed.Logger.NeverSettled)}]");
    }

    [TestMethod]
    [DataRow("where")]
    [DataRow("select")]
    [DataRow("order by")]
    public void AUnitEachOfManyElementsAnnouncesOnceIsEvaluatedForEachAndNotFaulted(string kind)
    {
        var shared = new ElementChangeClaims.Claimed(0);
        var tenth = new Announcer("t", 5);
        var nine = Enumerable.Range(0, 9).Select(i => new Announcer($"e{i}", 5)).ToArray();
        using var observed = new Observed(kind, [.. nine, tenth], shared);
        Assert.IsNull(observed.Fault);
        foreach (var element in nine)
            element.Script(read => read == 1 ? tenth : null);
        var readsOfTenth = tenth.Reads;
        ChangeOnAnotherThread(() => shared.Rank = 1, "the shared change evaluating nine elements which each announce a tenth never finished");
        Assert.IsTrue(tenth.Reads - readsOfTenth >= 9, $"the tenth element was read {tenth.Reads - readsOfTenth} times, not evaluated for each of the nine changes it heard");
        Assert.IsNull(observed.Fault, $"the fault was {observed.Fault}");
        Assert.AreEqual(0, observed.Logger.NeverSettled.Count, $"the warnings were [{string.Join(" / ", observed.Logger.NeverSettled)}]");
        Assert.IsTrue(observed.Holds(tenth) && nine.All(observed.Holds), "an element does not hold its value");
    }
}
