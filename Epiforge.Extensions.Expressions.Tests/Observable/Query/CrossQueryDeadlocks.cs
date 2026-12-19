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

    /// <summary>
    /// Asserts what a run of a shape which deadlocks on the ordinary path comes to on the direct path, where under the turn it does not: nothing reported, no thread interrupted, every thread joined within the bound and nothing thrown (3.8)
    /// </summary>
    static void AssertLive(Run run)
    {
        Assert.IsFalse(run.Reported, $"a cycle was reported: {string.Join(" | ", run.Reports)}");
        Assert.AreEqual(0, run.Interrupts, "a thread was interrupted");
        Assert.IsTrue(run.AllJoined, "a thread was left waiting");
        for (var i = 0; i < run.Thrown.Length; ++i)
            Assert.IsNull(run.Thrown[i], $"member {i} threw");
    }

    static void AssertHolds(IEnumerable<Item> query, params string[] names) =>
        CollectionAssert.AreEquivalent(names, query.Select(item => item.Name).ToArray());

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
        if (observesElementsDirectly)
        {
            AssertLive(RunMembers(log, false, 0, () => source1.Add(x), () => z.Rank = 1));
            AssertHolds(q1, "x");
            AssertHolds(q2, "y", "z");
            return;
        }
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
        if (observesElementsDirectly)
        {
            AssertLive(RunMembers(log, false, 0, () => a.Rank = 1, () => b.Rank = 1));
            AssertHolds(q1, "a", "c");
            AssertHolds(q2, "b", "d");
            return;
        }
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
        if (observesElementsDirectly)
        {
            AssertLive(RunMembers(log, false, 0, () => source1.Add(a1), () => source2.Add(a2)));
            AssertHolds(q1, "f1");
            AssertHolds(q2, "f2");
            return;
        }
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
        if (observesElementsDirectly)
        {
            var disposed = false;
            AssertLive(RunMembers(log, false, 1, () => source2.Add(new Item("n")), () =>
            {
                meeting.SignalAndWait();
                using (q1.ObserveConcat(q2))
                {
                }
                disposed = true;
            }));
            Assert.IsTrue(disposed, "member 1's concatenation was not built and disposed of");
            AssertHolds(q1, "e1");
            AssertHolds(q2, "n");
            return;
        }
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
    /// A thread builds a filter over a concatenation, which keeps what both its operands hold, while another, in a handler of one operand's changes, sets an element the other operand's filter follows; the build holds no change lock of either operand, so neither thread waits for good on the other, and no deadlock is reported and neither thread interrupted
    /// </summary>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ABuildOverAConcatenationAgainstAHandlerOfAnOperandDeadlocksWithNothing(bool observesElementsDirectly)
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
        var disposed = false;
        AssertLive(RunMembers(log, false, 1, () => source2.Add(new Item("n")), () =>
        {
            meeting.SignalAndWait();
            using (concatenation.ObserveWhere(e => e.Rank >= 0))
            {
            }
            disposed = true;
        }));
        Assert.IsTrue(disposed, "member 1's filter over the concatenation was not built and disposed of");
        AssertHolds(q1, "e1");
        AssertHolds(q2, "n");
        AssertHolds(concatenation, "e1", "n");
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
        int once1 = 0, once2 = 0, built1 = 0, built2 = 0;
        q1.CollectionChanged += (_, _) =>
        {
            if (Interlocked.Exchange(ref once1, 1) != 0)
                return;
            meeting.SignalAndWait();
            Thread.Sleep(200);
            using (q2.ObserveWhere(e => e.Rank > 100))
            {
            }
            Volatile.Write(ref built1, 1);
        };
        q2.CollectionChanged += (_, _) =>
        {
            if (Interlocked.Exchange(ref once2, 1) != 0)
                return;
            meeting.SignalAndWait();
            Thread.Sleep(200);
            using (q1.ObserveWhere(e => e.Rank > 200))
            {
            }
            Volatile.Write(ref built2, 1);
        };
        if (observesElementsDirectly)
        {
            AssertLive(RunMembers(log, false, 0, () => source1.Add(new Item("a")), () => source2.Add(new Item("b"))));
            Assert.IsTrue(Volatile.Read(ref built1) == 1 && Volatile.Read(ref built2) == 1, "a handler's nested build was not made and disposed of");
            AssertHolds(q1, "a");
            AssertHolds(q2, "b");
            return;
        }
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
            if (observesElementsDirectly)
            {
                AssertLive(RunMembers(log, false, 0, () => triggers[0].Rank = 1, () => triggers[1].Rank = 1, () => triggers[2].Rank = 1));
                for (var i = 0; i < 3; ++i)
                    AssertHolds(queries[i], $"t{i}", $"u{i}");
                return;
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
    /// A thread of a reported cycle is interrupted and leaves the table; the other thread, still in its handler holding its filter's change lock, then waits for a third thread with no cycle, and nothing more is reported; the setter the interrupted thread was in returns, and the thread meets the interrupt at its next wait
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
        if (observesElementsDirectly)
        {
            AssertLive(RunMembers(log, false, 0, () => a.Rank = 1, () => b.Rank = 1));
            Assert.IsTrue(holder.Join(reportLimit), "the holding thread was left waiting");
            Assert.AreEqual(0, log.Reports.Count, string.Join(" | ", log.Reports));
            AssertHolds(q1, "a", "c");
            AssertHolds(q2, "b", "d");
            AssertHolds(q3, "first", "late");
            return;
        }
        var returned = false;
        var run = RunMembers(log, true, 0, () =>
        {
            a.Rank = 1;
            returned = true;
            Thread.Sleep(reportLimit);
        }, () => b.Rank = 1);
        Assert.IsTrue(holder.Join(reportLimit));
        AssertReported(run, Named(source1), Named(source2));
        Assert.AreEqual(1, run.Interrupts);
        Assert.IsTrue(returned, "the interrupt was thrown out of the setter");
        Assert.IsInstanceOfType<ThreadInterruptedException>(run.Thrown[0], "the interrupt was not met at the thread's next wait");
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
                    Thread.Sleep(1);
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
            if (observesElementsDirectly)
            {
                Assert.IsTrue(Array.TrueForAll(threads, thread => thread.Join(reportLimit)), "a thread was left waiting");
                Assert.AreEqual(0, log.Reports.Count, string.Join(" | ", log.Reports));
                Assert.IsNull(thrown[0], "member 0 threw");
                Assert.IsNull(thrown[1], "member 1 threw");
                for (var i = 0; i < 4; ++i)
                    AssertHolds(queries[i], items[2 * i].Name, items[2 * i + 1].Name);
                return;
            }
            var firstReported = log.FirstReport.Wait(reportLimit);
            if (firstReported)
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

    /// <summary>
    /// f-1: of two handlers of <see cref="CollectionObserver.QueriesDeadlocked"/>, the first throwing, both are called, and the throw is reported once on the observer's <see cref="CollectionObserver.UnhandledException"/> as a handler's, naming no query, while the threads go on waiting
    /// </summary>
    [TestMethod]
    public void AHandlerOfADeadlockWhichThrowsIsReportedAndTheOthersAreCalled()
    {
        var log = new DeadlockLog();
        var observer = CreateObserver(log, false);
        var reports = new ConcurrentQueue<CollectionObserverUnhandledExceptionEventArgs>();
        observer.UnhandledException += (_, e) =>
        {
            reports.Enqueue(e);
            e.Handled = true;
        };
        var thrownByHandler = new InvalidOperationException("the first handler of the deadlock throws");
        var secondCalled = new ManualResetEventSlim();
        observer.QueriesDeadlocked += (_, _) => throw thrownByHandler;
        observer.QueriesDeadlocked += (_, _) => secondCalled.Set();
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
        Assert.IsTrue(run.Reported, "no cycle was found, so this row does not try what it is for");
        Assert.IsTrue(secondCalled.Wait(TimeSpan.FromSeconds(10)), "the handler after the one which threw was not called");
        var handlers = reports.Where(report => ReferenceEquals(report.Exception, thrownByHandler)).ToList();
        Assert.AreEqual(1, handlers.Count, string.Join(" | ", reports.Select(report => $"{report.Kind}: {report.Exception.Message}")));
        Assert.AreEqual(ObserverFaultKind.ConsumerHandler, handlers[0].Kind);
        Assert.IsNull(handlers[0].Query);
    }

    /// <summary>
    /// f-2: a cycle across queries of two observers calls the second observer's handler of <see cref="CollectionObserver.QueriesDeadlocked"/> though the first observer's throws, which is reported on the first observer
    /// </summary>
    [TestMethod]
    public void ADeadlockAcrossTwoObserversCallsTheSecondsHandlerThoughTheFirstsThrows()
    {
        var log = new DeadlockLog();
        var first = CreateObserver(log, false);
        var second = CreateObserver(log, false);
        var reports = new ConcurrentQueue<CollectionObserverUnhandledExceptionEventArgs>();
        foreach (var observer in new[] { first, second })
            observer.UnhandledException += (_, e) =>
            {
                reports.Enqueue(e);
                e.Handled = true;
            };
        var thrownByHandler = new InvalidOperationException("the first observer's handler of the deadlock throws");
        var secondCalled = new ManualResetEventSlim();
        first.QueriesDeadlocked += (_, _) => throw thrownByHandler;
        second.QueriesDeadlocked += (_, _) => secondCalled.Set();
        var x = new Item("x") { Rank = 1 };
        var y = new Item("y");
        var z = new Item("z");
        var source1 = new NamedSource("source one");
        var source2 = new NamedSource("source two") { y, z };
        using var sourceQuery1 = first.ObserveReadOnlyList(source1);
        using var q1 = sourceQuery1.ObserveWhere(e => e.Probe + e.Rank > 0);
        using var sourceQuery2 = second.ObserveReadOnlyList(source2);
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
        Assert.IsTrue(run.Reported, "no cycle was found, so this row does not try what it is for");
        Assert.IsTrue(secondCalled.Wait(TimeSpan.FromSeconds(10)), "the second observer's handler was not called");
        SpinWait.SpinUntil(() => reports.Any(report => ReferenceEquals(report.Exception, thrownByHandler)), TimeSpan.FromSeconds(10));
        Assert.AreEqual(1, reports.Count(report => ReferenceEquals(report.Exception, thrownByHandler) && report.Kind == ObserverFaultKind.ConsumerHandler), string.Join(" | ", reports.Select(report => $"{report.Kind}: {report.Exception.Message}")));
    }

    /// <summary>
    /// Builds two filters on the ordinary path whose handlers, each on its own thread, change an element of the other's source, a cycle broken by interrupting the first member as it waits; the first member then waits once more
    /// </summary>
    static (Run Run, Func<bool> HoldsTheirSources) RunTheInterruptedCycle()
    {
        var log = new DeadlockLog();
        var observer = CreateObserver(log, false);
        var a = new Item("a");
        var b = new Item("b");
        var c = new Item("c");
        var d = new Item("d");
        var source1 = new NamedSource("source one") { a, c };
        var source2 = new NamedSource("source two") { b, d };
        var sourceQuery1 = observer.ObserveReadOnlyList(source1);
        var q1 = sourceQuery1.ObserveWhere(e => e.Rank > 0);
        var sourceQuery2 = observer.ObserveReadOnlyList(source2);
        var q2 = sourceQuery2.ObserveWhere(e => e.Rank > 0);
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
        var run = RunMembers(log, true, 0, () =>
        {
            a.Rank = 1;
            Thread.Sleep(1);
        }, () => b.Rank = 1);
        return (run, () => q1.OrderBy(item => item.Name).Select(item => item.Name).SequenceEqual(source1.Where(item => item.Rank > 0).OrderBy(item => item.Name).Select(item => item.Name)) && q2.OrderBy(item => item.Name).Select(item => item.Name).SequenceEqual(source2.Where(item => item.Rank > 0).OrderBy(item => item.Name).Select(item => item.Name)));
    }

    /// <summary>
    /// A cycle on the ordinary path broken by interrupting a member as it waits to take a change leaves no change dropped: once the cycle has broken, every filter comes to hold what its source does
    /// </summary>
    [TestMethod]
    public void ACycleBrokenByAnInterruptDropsNoChange()
    {
        var (run, holdsTheirSources) = RunTheInterruptedCycle();
        Assert.IsTrue(run.Reported, "no cycle was found, so this row does not try what it is for");
        Assert.IsTrue(run.AllJoined, "a member was left waiting");
        Assert.IsTrue(SpinWait.SpinUntil(holdsTheirSources, TimeSpan.FromSeconds(10)), "a filter does not hold what its source does once the cycle has broken");
    }

    /// <summary>
    /// A member of a cycle on the ordinary path, interrupted as it waits inside a filter's handler, sees the interrupt at its next interruptible wait after its change returns, and nothing reports it
    /// </summary>
    [TestMethod]
    public void AMemberInterruptedInACycleSeesTheInterruptAtItsNextWait()
    {
        var (run, _) = RunTheInterruptedCycle();
        Assert.IsTrue(run.Reported, "no cycle was found, so this row does not try what it is for");
        Assert.IsTrue(run.AllJoined, "a member was left waiting");
        Assert.IsInstanceOfType<ThreadInterruptedException>(run.Thrown[0], $"the interrupted member did not see the interrupt at its next wait: {run.Thrown[0]?.GetType().Name}");
        Assert.IsNull(run.Thrown[1], $"the other member threw {run.Thrown[1]?.GetType().Name}: {run.Thrown[1]?.Message}");
    }

    /// <summary>
    /// A consumer's handler of a filter is interrupted in its own wait; the filter's next handler is still called, and a thread of its own which made the change sees the interrupt at its next interruptible wait, nothing being reported, where on a thread of the pool the interrupt is reported once and the thread sees none
    /// </summary>
    [TestMethod]
    [DataRow(false, KindsOfThread.ItsOwn)]
    [DataRow(true, KindsOfThread.ItsOwn)]
    [DataRow(false, KindsOfThread.ThePools)]
    [DataRow(true, KindsOfThread.ThePools)]
    public void AHandlerInterruptedInItsOwnWaitIsReportedOnThePoolAloneAndElsewhereItsThreadSeesTheInterrupt(bool observesElementsDirectly, string thread) =>
        KindsOfThread.Run(thread, () => InterruptAHandlerInItsOwnWait(observesElementsDirectly, thread == KindsOfThread.ThePools));

    static void InterruptAHandlerInItsOwnWait(bool observesElementsDirectly, bool isPools)
    {
        var reports = new ConcurrentQueue<Exception>();
        var item = new Item("i");
        var source = new NamedSource("source") { item };
        var observer = ElementObservation.Observer(observesElementsDirectly);
        observer.UnhandledException += (_, e) =>
        {
            if (e.Kind != ObserverFaultKind.Interrupt)
                return;
            e.Handled = true;
            reports.Enqueue(e.Exception);
        };
        using var sourceQuery = observer.ObserveReadOnlyList(source);
        using var query = sourceQuery.ObserveWhere(e => e.Rank > 0);
        var interruptedInHandler = false;
        var nextCalled = false;
        query.CollectionChanged += (_, _) =>
        {
            Thread.CurrentThread.Interrupt();
            try
            {
                Thread.Sleep(10);
            }
            catch (ThreadInterruptedException)
            {
                interruptedInHandler = true;
                throw;
            }
        };
        query.CollectionChanged += (_, _) => nextCalled = true;
        Exception? sawInterrupt = null;
        try
        {
            item.Rank = 1;
            Thread.Sleep(1);
        }
        catch (ThreadInterruptedException ex)
        {
            sawInterrupt = ex;
        }
        Assert.IsTrue(interruptedInHandler, "the handler was not interrupted, so this row does not try what it is for");
        Assert.IsTrue(nextCalled, "the filter's next handler was not called");
        if (isPools)
        {
            Assert.IsNull(sawInterrupt, "the pool's thread which made the change saw the interrupt");
            Assert.AreEqual(1, reports.Count, string.Join(Environment.NewLine, reports));
            Assert.IsInstanceOfType<ThreadInterruptedException>(reports.Single().InnerException);
        }
        else
        {
            Assert.IsNotNull(sawInterrupt, "the thread which made the change did not see the interrupt at its next wait");
            Assert.IsTrue(reports.IsEmpty, string.Join(Environment.NewLine, reports));
        }
    }

    /// <summary>
    /// A logger which throws, as it is first told of a deadlock, the interrupt it was given, or one no thread was sent
    /// </summary>
    sealed class InterruptingLog(ThreadInterruptedException? thrown) :
        Microsoft.Extensions.Logging.ILogger
    {
        int threw;

        public bool Threw =>
            Volatile.Read(ref threw) != 0;

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull =>
            null;

        public bool IsEnabled(Microsoft.Extensions.Logging.LogLevel logLevel) =>
            true;

        public void Log<TState>(Microsoft.Extensions.Logging.LogLevel logLevel, Microsoft.Extensions.Logging.EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (eventId.Id == 16 && Interlocked.Exchange(ref threw, 1) == 0)
                throw thrown ?? new ThreadInterruptedException("the logger's own");
        }
    }

    /// <summary>
    /// Yields an interrupt a thread has met, thrown by a handler of the consumer's on a thread of its own which the library set it again on as the thread left the library, so that thrown again it is an exception like any other
    /// </summary>
    static ThreadInterruptedException MetBefore()
    {
        var kept = new ThreadInterruptedException("kept to be thrown again");
        var observer = new CollectionObserver(ExpressionObserverHelpers.Create());
        var list = new ObservableCollection<int>();
        using var root = observer.ObserveReadOnlyList(list);
        using var query = root.ObserveSelect(x => x);
        query.CollectionChanged += (_, _) => throw kept;
        var met = false;
        var thread = new Thread(() =>
        {
            list.Add(1);
            try
            {
                Thread.Sleep(1);
            }
            catch (ThreadInterruptedException)
            {
                met = true;
            }
        });
        thread.Start();
        thread.Join();
        Assert.IsTrue(met, "the kept interrupt was never met, so this row proves nothing");
        return kept;
    }

    /// <summary>
    /// A cycle across queries of two observers, whose first observer's logger, or handler of the deadlock, throws an interrupt as it is told: the second observer's logger and handler are told all the same; an interrupt is met on the thread of the pool which told them and reported once, as an interrupt met there; one its thread met before, thrown again, is an exception like any other, swallowed where a logger threw it, as whatever a logger throws is, and reported once as a handler's where a handler did
    /// </summary>
    [TestMethod]
    [DataRow("a logger", "an interrupt")]
    [DataRow("a logger", "an interrupt its thread met before, thrown again")]
    [DataRow("a handler", "an interrupt")]
    [DataRow("a handler", "an interrupt its thread met before, thrown again")]
    public void AnInterruptThrownAsADeadlockIsToldKeepsTheOthersFromNothingAndIsReportedOnce(string thrower, string thrown)
    {
        var kept = thrown.EndsWith("again", StringComparison.Ordinal) ? MetBefore() : null;
        var isLogger = thrower == "a logger";
        var log = new DeadlockLog();
        var interrupting = new InterruptingLog(kept);
        var first = new CollectionObserver(ExpressionObserverHelpers.Create(new ExpressionObserverOptions { Logger = isLogger ? interrupting : null }));
        var second = CreateObserver(log, false);
        var reports = new ConcurrentQueue<CollectionObserverUnhandledExceptionEventArgs>();
        foreach (var observer in new[] { first, second })
            observer.UnhandledException += (_, e) =>
            {
                reports.Enqueue(e);
                e.Handled = true;
            };
        var handlerThrew = 0;
        if (!isLogger)
            first.QueriesDeadlocked += (_, _) =>
            {
                Interlocked.Exchange(ref handlerThrew, 1);
                throw kept ?? new ThreadInterruptedException("the handler's own");
            };
        var secondCalled = new ManualResetEventSlim();
        second.QueriesDeadlocked += (_, _) => secondCalled.Set();
        var x = new Item("x") { Rank = 1 };
        var y = new Item("y");
        var z = new Item("z");
        var source1 = new NamedSource("source one");
        var source2 = new NamedSource("source two") { y, z };
        using var sourceQuery1 = first.ObserveReadOnlyList(source1);
        using var q1 = sourceQuery1.ObserveWhere(e => e.Probe + e.Rank > 0);
        using var sourceQuery2 = second.ObserveReadOnlyList(source2);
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
        Assert.IsTrue(run.Reported, "the second observer's logger was not told of the cycle");
        Assert.IsTrue(secondCalled.Wait(TimeSpan.FromSeconds(10)), "the second observer's handler was not called");
        Assert.IsTrue(isLogger ? interrupting.Threw : Volatile.Read(ref handlerThrew) != 0, "what throws was never told, so this row proves nothing");
        var expected = isLogger && kept is not null ? 0 : 1;
        SpinWait.SpinUntil(() => reports.Count(report => report.Kind is ObserverFaultKind.Interrupt or ObserverFaultKind.ConsumerHandler) >= Math.Max(expected, 1), TimeSpan.FromSeconds(expected == 0 ? 1 : 10));
        var told = reports.Where(report => report.Kind is ObserverFaultKind.Interrupt or ObserverFaultKind.ConsumerHandler).ToList();
        Assert.AreEqual(expected, told.Count, string.Join(" | ", reports.Select(report => $"{report.Kind}: {report.Exception.Message}")));
        if (expected == 0)
            return;
        if (kept is null)
        {
            Assert.AreEqual(ObserverFaultKind.Interrupt, told[0].Kind);
            Assert.IsInstanceOfType<ThreadInterruptedException>(told[0].Exception.InnerException);
        }
        else
        {
            Assert.AreEqual(ObserverFaultKind.ConsumerHandler, told[0].Kind);
            Assert.AreSame(kept, told[0].Exception);
        }
    }
}
