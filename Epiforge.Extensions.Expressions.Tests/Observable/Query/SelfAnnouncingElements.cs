namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// An element whose getter announces a change to what it is reading, as an observation or a query evaluates it
/// </summary>
[TestClass]
public class SelfAnnouncingElements
{
    /// <summary>
    /// An element whose rank, when told to, announces a change of itself as it is read, a set number of times, and can hold a read part way
    /// </summary>
    public sealed class Echoing :
        INotifyPropertyChanged
    {
        public Echoing(int rank) =>
            this.rank = rank;

        int armedRead;
        int echoesLeft;
        PropertyChangedEventHandler? handlers;
        int other;
        int rank;
        int reads;

        public int Other
        {
            get => other;
            set
            {
                other = value;
                Raise(nameof(Other));
            }
        }

        public int Rank
        {
            get
            {
                var value = rank;
                var read = Interlocked.Increment(ref reads);
                if (read == Volatile.Read(ref armedRead))
                {
                    ReadingRank.Set();
                    ReleasedRank.Wait(patience);
                }
                if (Volatile.Read(ref echoesLeft) > 0 && Interlocked.Decrement(ref echoesLeft) >= 0)
                    Raise(nameof(Rank));
                return value;
            }
            set
            {
                rank = value;
                Raise(nameof(Rank));
            }
        }

        /// <summary>
        /// Gets the rank without reading it as the lambda does, so that a row looking at it neither counts as a read nor announces
        /// </summary>
        public int PeekRank =>
            Volatile.Read(ref rank);

        public ManualResetEventSlim ReadingRank { get; } = new();

        public int Reads =>
            Volatile.Read(ref reads);

        public ManualResetEventSlim ReleasedRank { get; } = new();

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

        /// <summary>
        /// Has the specified read of <see cref="Rank"/>, counting from now, wait to be released before yielding
        /// </summary>
        public void HoldRead(int read) =>
            Volatile.Write(ref armedRead, Reads + read);

        /// <summary>
        /// Has each of the next reads of <see cref="Rank"/> announce a change of it, the specified number of times
        /// </summary>
        public void Echo(int times) =>
            Volatile.Write(ref echoesLeft, times);

        void Raise(string propertyName)
        {
            Interlocked.MemoryBarrier();
            Volatile.Read(ref handlers)?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }

        public override string ToString() =>
            $"({rank}, {other})";
    }

    sealed class RecordingLogger :
        Microsoft.Extensions.Logging.ILogger
    {
        public ConcurrentQueue<(Microsoft.Extensions.Logging.LogLevel Level, Microsoft.Extensions.Logging.EventId EventId, string Message)> Entries { get; } = new();

        public IReadOnlyList<(Microsoft.Extensions.Logging.LogLevel Level, Microsoft.Extensions.Logging.EventId EventId, string Message)> Warnings =>
            [.. Entries.Where(entry => entry.Level >= Microsoft.Extensions.Logging.LogLevel.Warning)];

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull =>
            null;

        public bool IsEnabled(Microsoft.Extensions.Logging.LogLevel logLevel) =>
            true;

        public void Log<TState>(Microsoft.Extensions.Logging.LogLevel logLevel, Microsoft.Extensions.Logging.EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            Entries.Enqueue((logLevel, eventId, formatter(state, exception)));
    }

    /// <summary>
    /// How many times an element told to announce as it is read does so in the rows below, enough that a path which evaluated again for each would be seen to, and few enough that it finishes
    /// </summary>
    const int endlessEchoes = 1000;

    static readonly TimeSpan patience = TimeSpan.FromSeconds(10);

    /// <summary>
    /// What is built of the specified kind over one element, and what it holds of that element and its fault
    /// </summary>
    sealed class Built :
        IDisposable
    {
        public Built(string kind, bool direct, Echoing element, RecordingLogger logger)
        {
            source = new ObservableRangeCollection<Echoing>(new[] { element });
            var expressionObserver = ExpressionObserverHelpers.Create(new ExpressionObserverOptions { Logger = logger, ObservesElementsDirectly = direct });
            if (kind == "observation")
            {
                var observation = expressionObserver.Observe(echoing => echoing.Rank + echoing.Other, element);
                disposables.Add(observation);
                read = () => (observation.Evaluation.Fault, observation.Evaluation.Result is int value ? value : -1);
                return;
            }
            var sourceQuery = new CollectionObserver(expressionObserver).ObserveReadOnlyList(source);
            disposables.Add(sourceQuery);
            switch (kind)
            {
                case "where":
                    var where = sourceQuery.ObserveWhere(echoing => echoing.Rank + echoing.Other > 3);
                    disposables.Insert(0, where);
                    read = () => (where.OperationFault, where.Count == 1 ? element.PeekRank + element.Other : 0);
                    break;
                case "select":
                    var select = sourceQuery.ObserveSelect(echoing => echoing.Rank + echoing.Other);
                    disposables.Insert(0, select);
                    read = () => (select.OperationFault, select.Count == 1 ? select[0] : -1);
                    break;
                default:
                    var orderBy = sourceQuery.ObserveOrderBy(echoing => (IComparable)(echoing.Rank + echoing.Other));
                    disposables.Insert(0, orderBy);
                    read = () => (orderBy.OperationFault, orderBy.Count == 1 ? orderBy[0].PeekRank + orderBy[0].Other : -1);
                    break;
            }
        }

        readonly List<IDisposable> disposables = [];
        readonly Func<(Exception? Fault, int Value)> read;
        readonly ObservableRangeCollection<Echoing> source;

        public Exception? Fault =>
            read().Fault;

        public int Value =>
            read().Value;

        public void Dispose()
        {
            foreach (var disposable in disposables)
                disposable.Dispose();
        }
    }

    static bool NamesNeverSettling(Exception? fault)
    {
        for (var current = fault; current is not null; current = current.InnerException)
            if (current.Message.Contains("never settled", StringComparison.Ordinal))
                return true;
        return false;
    }

    static void ChangeOnAnotherThread(Action change, string what) =>
        Assert.IsTrue(Task.Factory.StartNew(change, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default).Wait(patience), what);

    [TestMethod]
    [DataRow("observation", false)]
    [DataRow("where", true)]
    [DataRow("select", true)]
    [DataRow("order by", true)]
    [DataRow("where", false)]
    [DataRow("select", false)]
    [DataRow("order by", false)]
    public void AnElementWhichAnnouncesItselfEveryTimeItIsReadFaultsRatherThanBeingEvaluatedWithoutEnd(string kind, bool direct)
    {
        var element = new Echoing(5);
        var logger = new RecordingLogger();
        using var built = new Built(kind, direct, element, logger);
        Assert.IsNull(built.Fault);
        var reads = element.Reads;
        element.Echo(endlessEchoes);
        ChangeOnAnotherThread(() => element.Rank = 6, "the change of an element which announces itself as it is read never finished");
        Assert.IsTrue(element.Reads - reads < 20, $"the element was read {element.Reads - reads} times for one change, evaluated again for each of its own announcements");
        Assert.IsTrue(NamesNeverSettling(built.Fault), $"the fault was {built.Fault?.ToString() ?? "none"}");
        var warnings = logger.Warnings.Where(warning => warning.EventId.Name == "Epiforge_Extensions_Expressions_EvaluationNeverSettled").ToList();
        Assert.AreEqual(1, warnings.Count, $"the warnings were [{string.Join(" / ", logger.Warnings.Select(warning => warning.Message))}]");
        element.Echo(0);
    }

    [TestMethod]
    [DataRow("observation", false, 1)]
    [DataRow("where", true, 1)]
    [DataRow("select", true, 1)]
    [DataRow("order by", true, 1)]
    [DataRow("where", false, 1)]
    [DataRow("select", false, 1)]
    [DataRow("order by", false, 1)]
    [DataRow("observation", false, 2)]
    [DataRow("where", true, 2)]
    [DataRow("select", true, 2)]
    [DataRow("order by", true, 2)]
    public void AnElementWhichAnnouncesItselfOnlyAsItFirstReadsSettles(string kind, bool direct, int echoes)
    {
        var element = new Echoing(5);
        var logger = new RecordingLogger();
        using var built = new Built(kind, direct, element, logger);
        element.Echo(echoes);
        ChangeOnAnotherThread(() => element.Rank = 6, "the change never finished");
        Assert.IsNull(built.Fault, $"the fault was {built.Fault}");
        Assert.AreEqual(6, built.Value);
        Assert.AreEqual(0, logger.Warnings.Count(warning => warning.EventId.Name == "Epiforge_Extensions_Expressions_EvaluationNeverSettled"));
    }

    [TestMethod]
    [DataRow("observation", false, 7, false)]
    [DataRow("where", true, 7, false)]
    [DataRow("select", true, 7, false)]
    [DataRow("order by", true, 7, false)]
    [DataRow("where", false, 7, false)]
    [DataRow("select", false, 7, false)]
    [DataRow("order by", false, 7, false)]
    [DataRow("observation", false, 8, true)]
    [DataRow("where", true, 8, true)]
    [DataRow("select", true, 8, true)]
    [DataRow("order by", true, 8, true)]
    [DataRow("where", false, 8, true)]
    [DataRow("select", false, 8, true)]
    [DataRow("order by", false, 8, true)]
    public void AnElementAnnouncingItselfOnSevenReadsInARowSettlesAndOnEightFaults(string kind, bool direct, int echoes, bool faults)
    {
        var element = new Echoing(5);
        var logger = new RecordingLogger();
        using var built = new Built(kind, direct, element, logger);
        element.Echo(echoes);
        ChangeOnAnotherThread(() => element.Rank = 6, "the change never finished");
        element.Echo(0);
        Assert.AreEqual(faults, NamesNeverSettling(built.Fault), $"the fault was {built.Fault?.ToString() ?? "none"}");
        if (!faults)
            Assert.AreEqual(6, built.Value);
    }

    [TestMethod]
    [DataRow("observation", false)]
    [DataRow("where", true)]
    [DataRow("select", true)]
    [DataRow("order by", true)]
    public void AChangeAnotherThreadMakesDuringAnEvaluationIsNotTakenForTheElementAnnouncingItself(string kind, bool direct)
    {
        var element = new Echoing(5);
        var logger = new RecordingLogger();
        using var built = new Built(kind, direct, element, logger);
        element.Echo(2);
        element.HoldRead(3);
        var changing = Task.Factory.StartNew(() => element.Rank = 6, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
        Assert.IsTrue(element.ReadingRank.Wait(patience), "the third evaluation never read the element");
        ChangeOnAnotherThread(() => element.Other = 1, "a change made on another thread during an evaluation never finished");
        element.ReleasedRank.Set();
        Assert.IsTrue(changing.Wait(patience), "the change never finished");
        Assert.IsNull(built.Fault, $"a change made on another thread was taken for the element announcing itself; the fault was {built.Fault}");
        Assert.AreEqual(7, built.Value);
    }

    [TestMethod]
    [DataRow("observation", false)]
    [DataRow("where", true)]
    [DataRow("select", true)]
    [DataRow("order by", true)]
    [DataRow("where", false)]
    [DataRow("select", false)]
    [DataRow("order by", false)]
    public void TheFaultOfAnElementWhichAnnouncedItselfEveryTimeClearsOnceItStops(string kind, bool direct)
    {
        var element = new Echoing(5);
        var logger = new RecordingLogger();
        using var built = new Built(kind, direct, element, logger);
        element.Echo(endlessEchoes);
        ChangeOnAnotherThread(() => element.Rank = 6, "the change of an element which announces itself as it is read never finished");
        Assert.IsTrue(NamesNeverSettling(built.Fault), $"the fault was {built.Fault?.ToString() ?? "none"}, so this row does not try what it is for");
        element.Echo(0);
        ChangeOnAnotherThread(() => element.Rank = 7, "the change after the element stopped announcing itself never finished");
        Assert.IsNull(built.Fault, $"the fault was {built.Fault}");
        Assert.AreEqual(7, built.Value);
    }

    /// <summary>
    /// An element announcing itself on each of its next reads, as many times as specified, is changed on another thread while the specified read of it is under way; that change asks for an evaluation, which counts as none of the element's own, so the element settles where the reads it announced on after that change are fewer than the bound, however many it announced on before
    /// </summary>
    [TestMethod]
    [DataRow("observation", false, 7, 4)]
    [DataRow("where", true, 7, 4)]
    [DataRow("select", true, 7, 4)]
    [DataRow("order by", true, 7, 4)]
    [DataRow("where", false, 7, 4)]
    [DataRow("select", false, 7, 4)]
    [DataRow("order by", false, 7, 4)]
    [DataRow("observation", false, 12, 7)]
    [DataRow("where", true, 12, 7)]
    [DataRow("select", true, 12, 7)]
    [DataRow("order by", true, 12, 7)]
    [DataRow("where", false, 12, 7)]
    [DataRow("select", false, 12, 7)]
    [DataRow("order by", false, 12, 7)]
    public void AnElementAnnouncingItselfSettlesWhereAChangeFromAnotherThreadBrokeTheRunOfItsOwnAnnouncements(string kind, bool direct, int echoes, int heldRead)
    {
        var element = new Echoing(5);
        var logger = new RecordingLogger();
        using var built = new Built(kind, direct, element, logger);
        element.Echo(echoes);
        element.HoldRead(heldRead);
        var changing = Task.Factory.StartNew(() => element.Rank = 6, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
        Assert.IsTrue(element.ReadingRank.Wait(patience), $"read {heldRead} of the element never came, so this row does not try what it is for");
        ChangeOnAnotherThread(() => element.Other = 1, "a change made on another thread during an evaluation never finished");
        element.ReleasedRank.Set();
        Assert.IsTrue(changing.Wait(patience), "the change never finished");
        element.Echo(0);
        Assert.IsNull(built.Fault, $"a change made on another thread was counted with the element's own announcements; the fault was {built.Fault}");
        Assert.AreEqual(7, built.Value);
    }

    /// <summary>
    /// Over the graph, an element which announces itself every time it is read is held as faulted rather than evaluated without end, as it is where observations subscribe directly, and the fault clears once the element stops and the member it announced changes again, the graph keeping the fault in the node reading that member
    /// </summary>
    [TestMethod]
    [DataRow("observation")]
    [DataRow("where")]
    [DataRow("select")]
    [DataRow("order by")]
    public void OnTheGraphAnElementWhichAnnouncesItselfEveryTimeItIsReadFaultsUntilItStops(string kind)
    {
        var element = new Echoing(5);
        var expressionObserver = ExpressionObserverHelpers.Create(false);
        var disposables = new List<IDisposable>();
        Func<(Exception? Fault, int Value)> held;
        if (kind == "observation")
        {
            var observation = expressionObserver.Observe(echoing => echoing.Rank + echoing.Other, element);
            disposables.Add(observation);
            held = () => observation.Evaluation;
        }
        else
        {
            var sourceQuery = new CollectionObserver(expressionObserver).ObserveReadOnlyList(new ObservableRangeCollection<Echoing>(new[] { element }));
            disposables.Add(sourceQuery);
            switch (kind)
            {
                case "where":
                    var where = sourceQuery.ObserveWhere(echoing => echoing.Rank + echoing.Other > 3);
                    disposables.Insert(0, where);
                    held = () => (where.OperationFault, where.Count == 1 ? element.PeekRank + element.Other : 0);
                    break;
                case "select":
                    var select = sourceQuery.ObserveSelect(echoing => echoing.Rank + echoing.Other);
                    disposables.Insert(0, select);
                    held = () => (select.OperationFault, select.Count == 1 ? select[0] : -1);
                    break;
                default:
                    var orderBy = sourceQuery.ObserveOrderBy(echoing => (IComparable)(echoing.Rank + echoing.Other));
                    disposables.Insert(0, orderBy);
                    held = () => (orderBy.OperationFault, orderBy.Count == 1 ? orderBy[0].PeekRank + orderBy[0].Other : -1);
                    break;
            }
        }
        try
        {
            Assert.AreNotEqual(0, expressionObserver.CachedObservableExpressions, "nothing was built by the graph, so this row does not try what it is for");
            element.Echo(endlessEchoes);
            ChangeOnAnotherThread(() => element.Rank = 6, "the change never finished");
            element.Echo(0);
            Assert.IsTrue(element.Reads < endlessEchoes, $"the element was read {element.Reads} times for one change");
            Assert.IsTrue(NamesNeverSettling(held().Fault), $"the fault was {held().Fault?.ToString() ?? "none"}");
            ChangeOnAnotherThread(() => element.Rank = 7, "the change after the element stopped never finished");
            Assert.AreEqual((null, 7), held(), "the fault did not clear once the element stopped announcing itself and changed again");
        }
        finally
        {
            foreach (var disposable in disposables)
                disposable.Dispose();
        }
    }
}
