namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// Threads which wait in a cycle for locks of the library, each holding a lock the next waits for, through code of the consumer that crosses from one query into another: each such cycle is reported once, through the logger, while its threads go on waiting, and the test breaks it afterward by interrupting one thread at a time
/// </summary>
[TestClass]
public class CrossQueryDeadlocks
{
    /// <summary>
    /// A logger keeping the reports of deadlocks it is given
    /// </summary>
    sealed class DeadlockLog :
        Microsoft.Extensions.Logging.ILogger
    {
        public ManualResetEventSlim FirstReport { get; } = new();

        public ConcurrentQueue<string> Reports { get; } = new();

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull =>
            null;

        public bool IsEnabled(Microsoft.Extensions.Logging.LogLevel logLevel) =>
            true;

        public void Log<TState>(Microsoft.Extensions.Logging.LogLevel logLevel, Microsoft.Extensions.Logging.EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (eventId.Id != 16)
                return;
            Reports.Enqueue(formatter(state, exception));
            FirstReport.Set();
        }
    }

    /// <summary>
    /// An element whose rank is announced and whose probe runs an action, once, as it is read
    /// </summary>
    public sealed class Item(string name) :
        INotifyPropertyChanged
    {
        Action? onRead;
        int rank;

        public string Name { get; } = name;

        public Action? OnRead
        {
            get => onRead;
            set => onRead = value;
        }

        public int Probe
        {
            get
            {
                Interlocked.Exchange(ref onRead, null)?.Invoke();
                return 0;
            }
        }

        public int Rank
        {
            get => rank;
            set
            {
                rank = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Rank)));
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged;

        public override string ToString() =>
            Name;
    }

    /// <summary>
    /// A source with a name, for the reader of a test
    /// </summary>
    public sealed class NamedSource(string name) :
        ObservableCollection<Item>
    {
        public override string ToString() =>
            name;
    }

    /// <summary>
    /// What happened to the threads of a run
    /// </summary>
    sealed record Run(bool Reported, int Interrupts, bool AllJoined, Exception?[] Thrown, string[] Reports);

    const int reportLimit = 10000;

    static CollectionObserver CreateObserver(DeadlockLog log, bool observesElementsDirectly) =>
        new(ExpressionObserverHelpers.Create(new ExpressionObserverOptions { Logger = log, ObservesElementsDirectly = observesElementsDirectly }));

    /// <summary>
    /// Runs each action on its own thread, named by its place, and waits for a report; then, while any thread is still alive, interrupts one, beginning at the one specified, and gives the others time to finish
    /// </summary>
    static Run RunMembers(DeadlockLog log, bool expectCycle, int interruptFirst, params Action[] actions)
    {
        var thrown = new Exception?[actions.Length];
        var threads = new Thread[actions.Length];
        for (var i = 0; i < actions.Length; ++i)
        {
            var index = i;
            threads[i] = new Thread(() =>
            {
                try
                {
                    actions[index]();
                }
                catch (Exception ex)
                {
                    thrown[index] = ex;
                }
            })
            { IsBackground = true, Name = $"member {i}" };
        }
        foreach (var thread in threads)
            thread.Start();
        var reported = log.FirstReport.Wait(expectCycle ? reportLimit : 0);
        if (!expectCycle)
            foreach (var thread in threads)
                thread.Join(reportLimit);
        var interrupts = 0;
        var next = interruptFirst;
        while (interrupts < actions.Length * 3 && Array.Exists(threads, thread => thread.IsAlive))
        {
            while (!threads[next].IsAlive)
                next = (next + 1) % threads.Length;
            threads[next].Interrupt();
            ++interrupts;
            next = (next + 1) % threads.Length;
            foreach (var thread in threads)
                thread.Join(3000);
        }
        var allJoined = Array.TrueForAll(threads, thread => thread.Join(5000));
        return new Run(reported || !log.Reports.IsEmpty, interrupts, allJoined, thrown, [.. log.Reports]);
    }

    static string Named(object source) =>
        $"(hash code {source.GetHashCode()})";

    static void AssertReported(Run run, params string[] named)
    {
        Assert.IsTrue(run.Reported, "no report");
        Assert.IsTrue(run.AllJoined, "a thread was left waiting");
        var report = run.Reports[0];
        foreach (var name in named)
            Assert.IsTrue(report.Contains(name, StringComparison.Ordinal), $"the report does not name {name}: {report}");
    }

    /// <summary>
    /// One thread, in an arrival getter of the first filter, sets an element the second follows; the other, in the second filter's handler, enumerates the first
    /// </summary>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AGetterAgainstAHandlerReadingItsQueryIsReported(bool observesElementsDirectly)
    {
        var log = new DeadlockLog();
        var observer = CreateObserver(log, observesElementsDirectly);
        var x = new Item("x") { Rank = 1 };
        var y = new Item("y");
        var z = new Item("z");
        var source1 = new NamedSource("source one");
        var source2 = new NamedSource("source two") { y, z };
        using var sourceQuery1 = observer.ObserveReadOnlyList(source1);
        using var q1 = sourceQuery1.ObserveWhere(e => e.Probe + e.Rank > 0);
        using var sourceQuery2 = observer.ObserveReadOnlyList(source2);
        using var q2 = sourceQuery2.ObserveWhere(e => e.Rank > 0);
        using var meeting = new Barrier(2);
        var once = 0;
        q2.CollectionChanged += (_, _) =>
        {
            if (Interlocked.Exchange(ref once, 1) != 0)
                return;
            meeting.SignalAndWait();
            Thread.Sleep(200);
            foreach (var _ in q1)
                break;
        };
        x.OnRead = () =>
        {
            meeting.SignalAndWait();
            Thread.Sleep(200);
            y.Rank = 1;
        };
        var run = RunMembers(log, true, 0, () => source1.Add(x), () => z.Rank = 1);
        AssertReported(run, Named(source1), Named(source2), "member 0", "member 1");
    }

    /// <summary>
    /// Each filter's handler sets an element the other filter follows
    /// </summary>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void HandlersChangingEachOthersElementsAreReported(bool observesElementsDirectly)
    {
        var log = new DeadlockLog();
        var observer = CreateObserver(log, observesElementsDirectly);
        var a = new Item("a");
        var b = new Item("b");
        var c = new Item("c");
        var d = new Item("d");
        var source1 = new NamedSource("source one") { a, c };
        var source2 = new NamedSource("source two") { b, d };
        using var sourceQuery1 = observer.ObserveReadOnlyList(source1);
        using var q1 = sourceQuery1.ObserveWhere(e => e.Rank > 0);
        using var sourceQuery2 = observer.ObserveReadOnlyList(source2);
        using var q2 = sourceQuery2.ObserveWhere(e => e.Rank > 0);
        using var meeting = new Barrier(2);
        int once1 = 0, once2 = 0;
        q1.CollectionChanged += (_, _) =>
        {
            if (Interlocked.Exchange(ref once1, 1) != 0)
                return;
            meeting.SignalAndWait();
            Thread.Sleep(200);
            d.Rank = 1;
        };
        q2.CollectionChanged += (_, _) =>
        {
            if (Interlocked.Exchange(ref once2, 1) != 0)
                return;
            meeting.SignalAndWait();
            Thread.Sleep(200);
            c.Rank = 1;
        };
        var run = RunMembers(log, true, 0, () => a.Rank = 1, () => b.Rank = 1);
        AssertReported(run, Named(source1), Named(source2), "member 0", "member 1");
    }

    /// <summary>
    /// Each thread, in an arrival getter of its own filter, sets an element the other filter follows
    /// </summary>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void GettersChangingEachOthersElementsAreReported(bool observesElementsDirectly)
    {
        var log = new DeadlockLog();
        var observer = CreateObserver(log, observesElementsDirectly);
        var f1 = new Item("f1");
        var f2 = new Item("f2");
        var source1 = new NamedSource("source one") { f1 };
        var source2 = new NamedSource("source two") { f2 };
        using var sourceQuery1 = observer.ObserveReadOnlyList(source1);
        using var q1 = sourceQuery1.ObserveWhere(e => e.Probe + e.Rank > 0);
        using var sourceQuery2 = observer.ObserveReadOnlyList(source2);
        using var q2 = sourceQuery2.ObserveWhere(e => e.Probe + e.Rank > 0);
        using var meeting = new Barrier(2);
        var a1 = new Item("a1")
        {
            OnRead = () =>
            {
                meeting.SignalAndWait();
                Thread.Sleep(200);
                f2.Rank = 1;
            }
        };
        var a2 = new Item("a2")
        {
            OnRead = () =>
            {
                meeting.SignalAndWait();
                Thread.Sleep(200);
                f1.Rank = 1;
            }
        };
        var run = RunMembers(log, true, 0, () => source1.Add(a1), () => source2.Add(a2));
        AssertReported(run, Named(source1), Named(source2), "member 0", "member 1");
    }

    /// <summary>
    /// A thread building a concatenation holds the first filter's change lock and waits for the second's, while the other, in the second filter's handler, sets an element the first follows; interrupting the builder lets go of both locks of its hold, so the other thread finishes with no further interruption
    /// </summary>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ABuildHoldingTwoChangeLocksAgainstAHandlerIsReportedAndLetsGoOfBothWhenInterrupted(bool observesElementsDirectly)
    {
        var log = new DeadlockLog();
        var observer = CreateObserver(log, observesElementsDirectly);
        var e1 = new Item("e1");
        var source1 = new NamedSource("source one") { e1 };
        var source2 = new NamedSource("source two");
        using var sourceQuery1 = observer.ObserveReadOnlyList(source1);
        using var q1 = sourceQuery1.ObserveWhere(e => e.Rank > 0);
        using var sourceQuery2 = observer.ObserveReadOnlyList(source2);
        using var q2 = sourceQuery2.ObserveWhere(e => e.Rank >= 0);
        using var meeting = new Barrier(2);
        var once = 0;
        q2.CollectionChanged += (_, _) =>
        {
            if (Interlocked.Exchange(ref once, 1) != 0)
                return;
            meeting.SignalAndWait();
            Thread.Sleep(300);
            e1.Rank = 1;
        };
        var run = RunMembers(log, true, 1, () => source2.Add(new Item("n")), () =>
        {
            meeting.SignalAndWait();
            using var concatenation = q1.ObserveConcat(q2);
        });
        AssertReported(run, Named(source1), Named(source2), "member 0", "member 1");
        Assert.AreEqual(1, run.Interrupts);
        Assert.IsNull(run.Thrown[0]);
        Assert.IsInstanceOfType<ThreadInterruptedException>(run.Thrown[1]);
    }

    /// <summary>
    /// A thread building a filter over a concatenation holds the change locks of what the concatenation reads, taken in order, and waits for one of them, while the other, in that query's handler, sets an element the first source's filter follows; interrupting the builder lets go of every lock its hold had taken, so the other thread finishes with no further interruption
    /// </summary>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ABuildHoldingSeveralChangeLocksAgainstAHandlerIsReportedAndLetsGoOfThemAllWhenInterrupted(bool observesElementsDirectly)
    {
        var log = new DeadlockLog();
        var observer = CreateObserver(log, observesElementsDirectly);
        var e1 = new Item("e1");
        var source1 = new NamedSource("source one") { e1 };
        var source2 = new NamedSource("source two");
        using var sourceQuery1 = observer.ObserveReadOnlyList(source1);
        using var q1 = sourceQuery1.ObserveWhere(e => e.Rank > 0);
        using var sourceQuery2 = observer.ObserveReadOnlyList(source2);
        using var q2 = sourceQuery2.ObserveWhere(e => e.Rank >= 0);
        using var concatenation = q1.ObserveConcat(q2);
        using var meeting = new Barrier(2);
        var once = 0;
        q2.CollectionChanged += (_, _) =>
        {
            if (Interlocked.Exchange(ref once, 1) != 0)
                return;
            meeting.SignalAndWait();
            Thread.Sleep(300);
            e1.Rank = 1;
        };
        var run = RunMembers(log, true, 1, () => source2.Add(new Item("n")), () =>
        {
            meeting.SignalAndWait();
            using var built = concatenation.ObserveWhere(e => e.Rank >= 0);
        });
        AssertReported(run, Named(source1), Named(source2), "member 0", "member 1");
        Assert.AreEqual(1, run.Interrupts);
        Assert.IsNull(run.Thrown[0]);
        Assert.IsInstanceOfType<ThreadInterruptedException>(run.Thrown[1]);
    }

    /// <summary>
    /// Each filter's handler builds a query over the other filter
    /// </summary>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void HandlersBuildingOverEachOthersQueriesAreReported(bool observesElementsDirectly)
    {
        var log = new DeadlockLog();
        var observer = CreateObserver(log, observesElementsDirectly);
        var source1 = new NamedSource("source one");
        var source2 = new NamedSource("source two");
        using var sourceQuery1 = observer.ObserveReadOnlyList(source1);
        using var q1 = sourceQuery1.ObserveWhere(e => e.Rank >= 0);
        using var sourceQuery2 = observer.ObserveReadOnlyList(source2);
        using var q2 = sourceQuery2.ObserveWhere(e => e.Rank >= 0);
        using var meeting = new Barrier(2);
        int once1 = 0, once2 = 0;
        q1.CollectionChanged += (_, _) =>
        {
            if (Interlocked.Exchange(ref once1, 1) != 0)
                return;
            meeting.SignalAndWait();
            Thread.Sleep(200);
            using var built = q2.ObserveWhere(e => e.Rank > 100);
        };
        q2.CollectionChanged += (_, _) =>
        {
            if (Interlocked.Exchange(ref once2, 1) != 0)
                return;
            meeting.SignalAndWait();
            Thread.Sleep(200);
            using var built = q1.ObserveWhere(e => e.Rank > 200);
        };
        var run = RunMembers(log, true, 0, () => source1.Add(new Item("a")), () => source2.Add(new Item("b")));
        AssertReported(run, Named(source1), Named(source2), "member 0", "member 1");
    }

    /// <summary>
    /// Three filters, each one's handler setting an element the next follows, the last's an element the first follows
    /// </summary>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ARingOfThreeHandlersIsReportedNamingAllThree(bool observesElementsDirectly)
    {
        var log = new DeadlockLog();
        var observer = CreateObserver(log, observesElementsDirectly);
        var triggers = new[] { new Item("t0"), new Item("t1"), new Item("t2") };
        var targets = new[] { new Item("u0"), new Item("u1"), new Item("u2") };
        var sources = new[] { new NamedSource("source zero") { triggers[0], targets[0] }, new NamedSource("source one") { triggers[1], targets[1] }, new NamedSource("source two") { triggers[2], targets[2] } };
        var sourceQueries = sources.Select(source => observer.ObserveReadOnlyList(source)).ToArray();
        var queries = sourceQueries.Select(sourceQuery => sourceQuery.ObserveWhere(e => e.Rank > 0)).ToArray();
        try
        {
            using var meeting = new Barrier(3);
            var once = new int[3];
            for (var i = 0; i < 3; ++i)
            {
                var index = i;
                queries[i].CollectionChanged += (_, _) =>
                {
                    if (Interlocked.Exchange(ref once[index], 1) != 0)
                        return;
                    meeting.SignalAndWait();
                    Thread.Sleep(200);
                    targets[(index + 1) % 3].Rank = 1;
                };
            }
            var run = RunMembers(log, true, 0, () => triggers[0].Rank = 1, () => triggers[1].Rank = 1, () => triggers[2].Rank = 1);
            AssertReported(run, Named(sources[0]), Named(sources[1]), Named(sources[2]), "member 0", "member 1", "member 2");
        }
        finally
        {
            foreach (var query in queries)
                query.Dispose();
            foreach (var sourceQuery in sourceQueries)
                sourceQuery.Dispose();
        }
    }

    /// <summary>
    /// Only one filter's handler sets an element the other follows: one thread waits for the other, which finishes, and nothing is reported
    /// </summary>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AHandlerChangingTheOtherQuerysElementAloneIsNotReported(bool observesElementsDirectly)
    {
        var log = new DeadlockLog();
        var observer = CreateObserver(log, observesElementsDirectly);
        var a = new Item("a");
        var b = new Item("b");
        var d = new Item("d");
        var source1 = new NamedSource("source one") { a };
        var source2 = new NamedSource("source two") { b, d };
        using var sourceQuery1 = observer.ObserveReadOnlyList(source1);
        using var q1 = sourceQuery1.ObserveWhere(e => e.Rank > 0);
        using var sourceQuery2 = observer.ObserveReadOnlyList(source2);
        using var q2 = sourceQuery2.ObserveWhere(e => e.Rank > 0);
        using var meeting = new Barrier(2);
        int once1 = 0, once2 = 0;
        q1.CollectionChanged += (_, _) =>
        {
            if (Interlocked.Exchange(ref once1, 1) != 0)
                return;
            meeting.SignalAndWait();
            Thread.Sleep(200);
            d.Rank = 1;
        };
        q2.CollectionChanged += (_, _) =>
        {
            if (Interlocked.Exchange(ref once2, 1) != 0)
                return;
            meeting.SignalAndWait();
            Thread.Sleep(400);
        };
        var run = RunMembers(log, false, 0, () => a.Rank = 1, () => b.Rank = 1);
        Assert.AreEqual(0, run.Interrupts);
        Assert.IsFalse(run.Reported);
        Assert.IsTrue(run.AllJoined);
        Assert.IsNull(run.Thrown[0]);
        Assert.IsNull(run.Thrown[1]);
        CollectionAssert.AreEquivalent(new[] { d, b }, q2.ToList());
    }

    /// <summary>
    /// Threads changing elements of one filter whose handler holds its change lock a while, so that each waits for the others long enough to be entered in the table, with no cycle among them: nothing is reported
    /// </summary>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void WritersWaitingLongForOneChangeLockAreNotReported(bool observesElementsDirectly)
    {
        var log = new DeadlockLog();
        var observer = CreateObserver(log, observesElementsDirectly);
        var items = Enumerable.Range(0, 16).Select(i => new Item($"i{i}")).ToList();
        var source = new NamedSource("source one");
        foreach (var item in items)
            source.Add(item);
        using var sourceQuery = observer.ObserveReadOnlyList(source);
        using var query = sourceQuery.ObserveWhere(e => e.Rank > 0);
        query.CollectionChanged += (_, _) => Thread.Sleep(30);
        var writers = Enumerable.Range(0, 4).Select(writer => (Action)(() =>
        {
            for (var change = 0; change < 8; ++change)
            {
                var item = items[writer * 4 + change % 4];
                item.Rank = 1 - item.Rank;
            }
        }));
        var run = RunMembers(log, false, 0, [.. writers]);
        Assert.AreEqual(0, run.Interrupts);
        Assert.IsFalse(run.Reported);
        Assert.IsTrue(run.AllJoined);
        Assert.IsTrue(Array.TrueForAll(run.Thrown, thrown => thrown is null));
        CollectionAssert.AreEquivalent(source.Where(e => e.Rank > 0).ToList(), query.ToList());
    }

    /// <summary>
    /// A thread of a reported cycle is interrupted and leaves the table; the other thread, still in its handler holding its filter's change lock, then waits for a third thread with no cycle, and nothing more is reported
    /// </summary>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AnInterruptedThreadLeavesNothingBehindToBeReported(bool observesElementsDirectly)
    {
        var log = new DeadlockLog();
        var observer = CreateObserver(log, observesElementsDirectly);
        var a = new Item("a");
        var b = new Item("b");
        var c = new Item("c");
        var d = new Item("d");
        var source1 = new NamedSource("source one") { a, c };
        var source2 = new NamedSource("source two") { b, d };
        var source3 = new NamedSource("source three");
        using var sourceQuery1 = observer.ObserveReadOnlyList(source1);
        using var q1 = sourceQuery1.ObserveWhere(e => e.Rank > 0);
        using var sourceQuery2 = observer.ObserveReadOnlyList(source2);
        using var q2 = sourceQuery2.ObserveWhere(e => e.Rank > 0);
        using var sourceQuery3 = observer.ObserveReadOnlyList(source3);
        using var q3 = sourceQuery3.ObserveWhere(e => e.Rank >= 0);
        using var meeting = new Barrier(2);
        using var holding = new ManualResetEventSlim();
        using var released = new ManualResetEventSlim();
        int once1 = 0, once2 = 0, once3 = 0;
        q1.CollectionChanged += (_, _) =>
        {
            if (Interlocked.Exchange(ref once1, 1) != 0)
                return;
            meeting.SignalAndWait();
            Thread.Sleep(200);
            d.Rank = 1;
        };
        q2.CollectionChanged += (_, _) =>
        {
            if (Interlocked.Exchange(ref once2, 1) != 0)
                return;
            meeting.SignalAndWait();
            Thread.Sleep(200);
            c.Rank = 1;
            released.Set();
            holding.Wait(reportLimit);
            source3.Add(new Item("late"));
        };
        q3.CollectionChanged += (_, _) =>
        {
            if (Interlocked.Exchange(ref once3, 1) != 0)
                return;
            holding.Set();
            Thread.Sleep(500);
        };
        var holder = new Thread(() =>
        {
            released.Wait(reportLimit * 2);
            source3.Add(new Item("first"));
        })
        { IsBackground = true };
        holder.Start();
        var run = RunMembers(log, true, 0, () => a.Rank = 1, () => b.Rank = 1);
        Assert.IsTrue(holder.Join(reportLimit));
        AssertReported(run, Named(source1), Named(source2));
        Assert.AreEqual(1, run.Interrupts);
        Assert.IsInstanceOfType<ThreadInterruptedException>(run.Thrown[0]);
        Assert.IsNull(run.Thrown[1]);
        Assert.AreEqual(1, log.Reports.Count, string.Join(" | ", log.Reports));
    }

    /// <summary>
    /// The same two threads deadlock, one is interrupted, and both go on to deadlock again over two other filters; both cycles are reported
    /// </summary>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void TwoThreadsDeadlockingTwiceAreReportedTwice(bool observesElementsDirectly)
    {
        var log = new DeadlockLog();
        var observer = CreateObserver(log, observesElementsDirectly);
        var items = Enumerable.Range(0, 8).Select(i => new Item($"i{i}")).ToArray();
        var sources = new[] { new NamedSource("source one") { items[0], items[1] }, new NamedSource("source two") { items[2], items[3] }, new NamedSource("source three") { items[4], items[5] }, new NamedSource("source four") { items[6], items[7] } };
        var sourceQueries = sources.Select(source => observer.ObserveReadOnlyList(source)).ToArray();
        var queries = sourceQueries.Select(sourceQuery => sourceQuery.ObserveWhere(e => e.Rank > 0)).ToArray();
        try
        {
            using var firstMeeting = new Barrier(2);
            using var secondMeeting = new Barrier(2);
            var once = new int[4];
            void crossOnce(int query, Barrier meeting, Item other) =>
                queries[query].CollectionChanged += (_, _) =>
                {
                    if (Interlocked.Exchange(ref once[query], 1) != 0)
                        return;
                    meeting.SignalAndWait();
                    Thread.Sleep(200);
                    other.Rank = 1;
                };
            crossOnce(0, firstMeeting, items[3]);
            crossOnce(1, firstMeeting, items[1]);
            crossOnce(2, secondMeeting, items[7]);
            crossOnce(3, secondMeeting, items[5]);
            var thrown = new Exception?[2];
            var threads = new Thread[2];
            threads[0] = new Thread(() =>
            {
                try
                {
                    items[0].Rank = 1;
                }
                catch (Exception)
                {
                }
                try
                {
                    items[4].Rank = 1;
                }
                catch (Exception ex)
                {
                    thrown[0] = ex;
                }
            })
            { IsBackground = true, Name = "member 0" };
            threads[1] = new Thread(() =>
            {
                try
                {
                    items[2].Rank = 1;
                    items[6].Rank = 1;
                }
                catch (Exception ex)
                {
                    thrown[1] = ex;
                }
            })
            { IsBackground = true, Name = "member 1" };
            foreach (var thread in threads)
                thread.Start();
            var firstReported = log.FirstReport.Wait(reportLimit);
            threads[0].Interrupt();
            var deadline = DateTime.UtcNow.AddMilliseconds(reportLimit);
            while (log.Reports.Count < 2 && DateTime.UtcNow < deadline)
                Thread.Sleep(20);
            var reports = log.Reports.Count;
            for (var round = 0; round < 6 && Array.Exists(threads, thread => thread.IsAlive); ++round)
            {
                threads[round % 2].Interrupt();
                foreach (var thread in threads)
                    thread.Join(3000);
            }
            Assert.IsTrue(Array.TrueForAll(threads, thread => thread.Join(5000)), "a thread was left waiting");
            Assert.IsTrue(firstReported, "the first cycle was not reported");
            Assert.AreEqual(2, reports, string.Join(" | ", log.Reports));
        }
        finally
        {
            foreach (var query in queries)
                query.Dispose();
            foreach (var sourceQuery in sourceQueries)
                sourceQuery.Dispose();
        }
    }
}
