namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// The thread making a change is interrupted in code of the consumer which a query observing its elements itself runs for it: nothing is reported, the call returns, the thread meets the interrupt once at its next wait, and what was interrupted is made again in the query's next turn
/// </summary>
[TestClass]
public class InterruptedEvaluations
{
    /// <summary>
    /// Something which, once armed, interrupts the thread which next trips it and has it wait
    /// </summary>
    public abstract class Tripping
    {
        bool armed;
        Action? before;

        public void Arm(Action? before = null)
        {
            armed = true;
            this.before = before;
        }

        protected void Trip()
        {
            if (!armed)
                return;
            armed = false;
            before?.Invoke();
            Thread.CurrentThread.Interrupt();
            Thread.Sleep(Timeout.Infinite);
        }
    }

    /// <summary>
    /// A value nothing announces
    /// </summary>
    public sealed class Plain(int value) :
        Tripping
    {
        public int Value
        {
            get
            {
                Trip();
                return value;
            }
        }
    }

    /// <summary>
    /// A value whose equality and order can be interrupted
    /// </summary>
    public sealed class Compared(int value) :
        Tripping,
        IComparable
    {
        public int Value { get; } = value;

        public int CompareTo(object? obj)
        {
            Trip();
            return Value.CompareTo(((Compared)obj!).Value);
        }

        public override bool Equals(object? obj)
        {
            Trip();
            return obj is Compared other && other.Value == Value;
        }

        public override int GetHashCode() =>
            Value;
    }

    /// <summary>
    /// A collection announcing its contents, and what is made from them, which can be interrupted as it is made
    /// </summary>
    public sealed class Contents(params int[] values) :
        ObservableCollection<int>(values)
    {
        public Plain Read { get; } = new(0);
    }

    public sealed class Made :
        IDisposable
    {
        public Made(Contents contents) =>
            Total = contents.Sum() + contents.Read.Value;

        public int Total { get; }

        public void Dispose()
        {
        }
    }

    /// <summary>
    /// A value nothing announces, which an observation pins as it first reads it
    /// </summary>
    static class Shelf
    {
        internal static Plain Kept { get; set; } = new(100);

        internal static int Value =>
            Kept.Value;
    }

    public sealed class Item(int rank) :
        Tripping,
        INotifyPropertyChanged
    {
        Compared compared = new(rank);
        int other;
        int rank = rank;

        public Compared Compared
        {
            get => compared;
            set
            {
                compared = value;
                Raise(nameof(Compared));
            }
        }

        public int Other
        {
            get => other;
            set
            {
                other = value;
                Raise(nameof(Other));
            }
        }

        public Item? Partner { get; init; }

        public Plain Plain { get; } = new(100);

        public int Rank
        {
            get
            {
                Trip();
                return rank;
            }
            set
            {
                rank = value;
                Raise(nameof(Rank));
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged;

        void Raise(string propertyName) =>
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }

    static int InterruptsMet()
    {
        var met = 0;
        for (var i = 0; i < 2; ++i)
            try
            {
                Thread.Sleep(1);
            }
            catch (ThreadInterruptedException)
            {
                ++met;
            }
        return met;
    }

    static (CollectionObserver Observer, List<Exception> Reports) Observer()
    {
        var options = new ExpressionObserverOptions { ObservesElementsDirectly = true };
        options.AddConstructedTypeDisposal(typeof(Made), typeof(Contents));
        var observer = new CollectionObserver(new ExpressionObserver(options));
        var reports = new List<Exception>();
        observer.UnhandledException += (_, e) =>
        {
            reports.Add(e.Exception);
            e.Handled = true;
        };
        return (observer, reports);
    }

    static IObservableQuery Over(string kind, IObservableCollectionQuery<Item> source, Expression<Func<Item, int>> value)
    {
        IObservableQuery query = kind switch
        {
            "Where" => source.ObserveWhere(Expression.Lambda<Func<Item, bool>>(Expression.GreaterThan(value.Body, Expression.Constant(threshold)), value.Parameters)),
            "Select" => source.ObserveSelect(value),
            _ => source.ObserveOrderBy(Expression.Lambda<Func<Item, IComparable>>(Expression.Convert(value.Body, typeof(IComparable)), value.Parameters))
        };
        if (kind == "OrderBy")
            OrderingObservedDirectly.AssertObserves(query, true);
        else
            ElementObservation.AssertObserves(query, true);
        return query;
    }

    static object[] Expected(string kind, IEnumerable<Item> source, Func<Item, int> value) =>
        kind switch
        {
            "Where" => [.. source.Where(item => value(item) > threshold)],
            "Select" => [.. source.Select(value).Cast<object>()],
            _ => [.. source.OrderBy(value)]
        };

    static object[] Held(IObservableQuery query) =>
        [.. ((IEnumerable)query).Cast<object>()];

    static Exception? Fault(object query) =>
        (Exception?)query.GetType().GetProperty("OperationFault")!.GetValue(query);

    const int threshold = 40;

    /// <summary>
    /// A getter interrupted as a change is taken is read again as the query is read next, once the thread has met the interrupt, so that a read gives what the source does, with no fault
    /// </summary>
    [TestMethodOnItsOwnThread]
    [DataRow("Where", "element")]
    [DataRow("Where", "shared")]
    [DataRow("Where", "shared together")]
    [DataRow("Where", "apart")]
    [DataRow("Select", "element")]
    [DataRow("Select", "shared")]
    [DataRow("Select", "apart")]
    [DataRow("OrderBy", "element")]
    [DataRow("OrderBy", "shared")]
    [DataRow("OrderBy", "apart")]
    public void AGetterInterruptedForAChangeIsReadAgainAsTheQueryIsRead(string kind, string reads)
    {
        var (observer, reports) = Observer();
        var partner = new Item(0);
        var gate = new Item(0);
        var otherGate = new Item(0);
        var a = new Item(10) { Partner = partner };
        var b = new Item(50) { Partner = partner };
        var source = new ObservableRangeCollection<Item>([a, b]);
        Expression<Func<Item, int>> value = reads switch
        {
            "element" => item => item.Rank,
            "shared" => item => item.Rank * (gate.Rank > 0 ? -1 : 1) + 2 * gate.Rank,
            "shared together" => item => item.Rank + gate.Rank + otherGate.Rank,
            _ => item => item.Rank + (item.Other == 0 ? 0 : item.Partner!.Rank)
        };
        using var sourceQuery = observer.ObserveReadOnlyList(source);
        using var query = Over(kind, sourceQuery, value);
        if (reads == "apart")
            a.Other = 1;
        var tripped = reads switch
        {
            "element" => a,
            "shared" or "shared together" => gate,
            _ => partner
        };
        tripped.Arm();
        tripped.Rank = 70;
        Assert.AreEqual(1, InterruptsMet(), "the thread did not meet the interrupt once");
        Assert.AreEqual(0, reports.Count, string.Join(" | ", reports));
        CollectionAssert.AreEqual(Expected(kind, source, value.Compile()), Held(query), "what was interrupted was not read again as the query was read");
        Assert.IsNull(Fault(query), $"the query is faulted: {Fault(query)}");
        source.Add(new Item(45) { Partner = partner });
        CollectionAssert.AreEqual(Expected(kind, source, value.Compile()), Held(query), "what was interrupted was not read again in the next turn");
        Assert.IsNull(Fault(query), $"the query is faulted: {Fault(query)}");
        Assert.AreEqual(0, reports.Count, string.Join(" | ", reports));
        Assert.AreEqual(0, InterruptsMet(), "the thread met an interrupt which was not sent");
    }

    static readonly Dictionary<string, Func<IObservableCollectionQuery<Item>, IObservableQuery>> readers = new()
    {
        ["All"] = source => source.ObserveAll(item => item.Rank > 20),
        ["Any"] = source => source.ObserveAny(item => item.Rank > 60),
        ["Average"] = source => source.ObserveAverage(item => item.Rank),
        ["Concat"] = source => source.ObserveWhere(item => item.Rank > threshold).ObserveConcat(source),
        ["Count"] = source => source.ObserveCount(item => item.Rank > threshold),
        ["Dictionary"] = source => source.ObserveToDictionary(item => item, item => item.Rank),
        ["Distinct"] = source => source.ObserveSelect(item => item.Rank).ObserveDistinct(),
        ["First"] = source => source.ObserveFirst(item => item.Rank > 20),
        ["GroupBy"] = source => source.ObserveGroupBy(item => item.Rank),
        ["Lookup"] = source => source.ObserveToLookup(item => item.Rank),
        ["Max"] = source => source.ObserveMax(item => item.Rank),
        ["Min"] = source => source.ObserveMin(item => item.Rank),
        ["OrderBy"] = source => source.ObserveOrderBy(item => item.Rank),
        ["OrderBy of Select"] = source => source.ObserveSelect(item => item.Rank).ObserveOrderBy(rank => -rank),
        ["Select"] = source => source.ObserveSelect(item => item.Rank),
        ["SelectMany"] = source => source.ObserveSelectMany(item => Enumerable.Repeat(item, item.Rank / 10)),
        ["Skip of OrderBy"] = source => source.ObserveOrderBy(item => item.Rank).ObserveSkip(1),
        ["Sum"] = source => source.ObserveSum(item => item.Rank),
        ["SyncRoot"] = source => source.ObserveSelect(item => item.Rank).ObserveUsingSyncRoot(new object()),
        ["Where"] = source => source.ObserveWhere(item => item.Rank > threshold)
    };

    static string Shown(IObservableQuery query)
    {
        static string one(object? value) =>
            value switch
            {
                Item item => $"item {RuntimeHelpers.GetHashCode(item)}",
                IEnumerable many and not string => $"{many.GetType().GetProperty("Key")?.GetValue(many)}:[{string.Join(",", many.Cast<object>().Select(one))}]",
                _ => $"{value}"
            };
        if (query is not IEnumerable contents)
        {
            var evaluation = (ITuple)query.GetType().GetInterfaces().Single(type => type.IsGenericType && type.GetGenericTypeDefinition() == typeof(IObservableScalarQuery<>)).GetProperty("Evaluation")!.GetValue(query)!;
            return evaluation[0] is Exception fault ? fault.GetType().Name : one(evaluation[1]);
        }
        return string.Join(",", contents.Cast<object>().Select(one).Where(text => !text.EndsWith("[]", StringComparison.Ordinal)));
    }

    public static IEnumerable<object[]> ReaderRows =>
        from reader in readers.Keys from interruptions in new[] { 0, 2 } from isReadElsewhere in new[] { false, true } select new object[] { reader, interruptions, isReadElsewhere };

    /// <summary>
    /// A getter interrupted as a change is taken is read again as any query which reads it through others is read next, whichever thread reads it, and is owed still where a thread is interrupted again as it does, as many times as it is
    /// </summary>
    [TestMethodOnItsOwnThread]
    [DynamicData(nameof(ReaderRows))]
    public void AGetterInterruptedForAChangeIsReadAgainAsAnyQueryOverItIsRead(string reader, int interruptions, bool isReadElsewhere)
    {
        var (observer, reports) = Observer();
        var items = new Item[] { new(10), new(50), new(30) };
        using var sourceQuery = observer.ObserveReadOnlyList(new ObservableRangeCollection<Item>(items));
        using var query = readers[reader](sourceQuery);
        var held = Shown(query);
        items[0].Arm();
        items[0].Rank = 70;
        Assert.AreEqual(1, InterruptsMet(), "the thread did not meet the interrupt once");
        var shown = "";
        var met = 0;
        void read()
        {
            for (var i = 0; i < interruptions; ++i)
            {
                items[0].Arm();
                if (query is IEnumerable contents)
                    (contents.GetEnumerator() as IDisposable)?.Dispose();
                else
                    _ = Shown(query);
                met += InterruptsMet();
            }
            shown = Shown(query);
        }
        if (isReadElsewhere)
        {
            var reading = new Thread(read) { IsBackground = true };
            reading.Start();
            Assert.IsTrue(reading.Join(30000), "the thread did not end");
        }
        else
            read();
        var (freshObserver, _) = Observer();
        using var freshSource = freshObserver.ObserveReadOnlyList(new ObservableRangeCollection<Item>(items));
        using var fresh = readers[reader](freshSource);
        Assert.AreEqual(interruptions, met, "a thread did not meet once each interrupt it was sent as it read");
        string inOrder(string text) =>
            reader is "Distinct" or "GroupBy" or "Lookup" ? string.Join(",", text.Split(',').OrderBy(part => part, StringComparer.Ordinal)) : text;
        Assert.AreEqual(inOrder(Shown(fresh)), inOrder(shown));
        Assert.AreNotEqual(held, shown, "the change is none the query shows");
        Assert.AreEqual(0, reports.Count, string.Join(" | ", reports));
        Assert.AreEqual(0, InterruptsMet(), "the thread met an interrupt which was not sent");
    }

    /// <summary>
    /// A getter interrupted as an element is first read is read again as the query is read next, once the thread has met the interrupt, unreported and leaving the element with no fault, whatever value nothing announces the interrupt kept from being read included
    /// </summary>
    [TestMethodOnItsOwnThread]
    [DataRow("Where", "element")]
    [DataRow("Where", "unit")]
    [DataRow("Where", "pinned")]
    [DataRow("Where", "shared pin")]
    [DataRow("Where", "captured")]
    [DataRow("Select", "element")]
    [DataRow("Select", "unit")]
    [DataRow("Select", "pinned")]
    [DataRow("Select", "shared pin")]
    [DataRow("Select", "captured")]
    [DataRow("OrderBy", "element")]
    [DataRow("OrderBy", "unit")]
    [DataRow("OrderBy", "pinned")]
    [DataRow("OrderBy", "shared pin")]
    [DataRow("OrderBy", "captured")]
    public void AGetterInterruptedAsAnElementArrivesIsReadAgainAsTheQueryIsRead(string kind, string reads)
    {
        var (observer, reports) = Observer();
        var gate = new Item(0);
        var plain = new Plain(100);
        Shelf.Kept = plain;
        var a = new Item(10);
        var b = new Item(50);
        var source = new ObservableRangeCollection<Item>([a]);
        Expression<Func<Item, int>> value = reads switch
        {
            "element" => item => item.Rank,
            "unit" => item => item.Rank + item.Plain.Value,
            "pinned" => item => item.Rank < 20 ? item.Rank : item.Rank + Shelf.Value,
            "shared pin" => item => item.Rank < 20 ? item.Rank : item.Rank + gate.Rank * Shelf.Value,
            _ => item => item.Rank < 20 ? item.Rank : item.Rank + gate.Rank + plain.Value
        };
        using var sourceQuery = observer.ObserveReadOnlyList(source);
        using var query = Over(kind, sourceQuery, value);
        Tripping tripped = reads switch
        {
            "element" => b,
            "unit" => b.Plain,
            _ => plain
        };
        tripped.Arm();
        source.Add(b);
        Assert.AreEqual(1, InterruptsMet(), "the thread did not meet the interrupt once");
        Assert.AreEqual(0, reports.Count, string.Join(" | ", reports));
        Assert.IsNull(Fault(query), $"the element is held faulted by the interrupt: {Fault(query)}");
        source.Add(new Item(45));
        CollectionAssert.AreEqual(Expected(kind, source, value.Compile()), Held(query), "what was interrupted was not read again in the next turn");
        Assert.IsNull(Fault(query), $"the query is faulted: {Fault(query)}");
        Assert.AreEqual(0, reports.Count, string.Join(" | ", reports));
        Assert.AreEqual(0, InterruptsMet(), "the thread met an interrupt which was not sent");
    }

    static void WithEvaluatingSeam(Action<object?> seam, Action action)
    {
        var field = typeof(ExpressionObserverOptions).Assembly.GetType("Epiforge.Extensions.Expressions.Observable.Query.ElementListenerSeams")!.GetField("Evaluating", BindingFlags.Static | BindingFlags.NonPublic)!;
        field.SetValue(null, seam);
        try
        {
            action();
        }
        finally
        {
            field.SetValue(null, null);
        }
    }

    /// <summary>
    /// An evaluation interrupted past the lambda, as in a wait of the library's own, is no defect: nothing is reported, and it is made again in the query's next turn
    /// </summary>
    [TestMethodOnItsOwnThread]
    [DoNotParallelize]
    [DataRow("Where", false)]
    [DataRow("Where", true)]
    [DataRow("Select", false)]
    [DataRow("Select", true)]
    [DataRow("OrderBy", false)]
    [DataRow("OrderBy", true)]
    public void AnEvaluationInterruptedPastTheLambdaIsMadeAgainInTheNextTurn(string kind, bool arrives)
    {
        var (observer, reports) = Observer();
        var a = new Item(10);
        var b = new Item(70);
        var source = new ObservableRangeCollection<Item>([a]);
        Expression<Func<Item, int>> value = item => item.Rank;
        using var sourceQuery = observer.ObserveReadOnlyList(source);
        using var query = Over(kind, sourceQuery, value);
        var interrupting = new Plain(0);
        WithEvaluatingSeam(element =>
        {
            if (ReferenceEquals(element, arrives ? b : a))
                _ = interrupting.Value;
        }, () =>
        {
            interrupting.Arm();
            if (arrives)
                source.Add(b);
            else
                a.Rank = 60;
            Assert.AreEqual(1, InterruptsMet(), "the thread did not meet the interrupt once");
            Assert.AreEqual(0, reports.Count, string.Join(" | ", reports));
            source.Add(new Item(45));
        });
        CollectionAssert.AreEqual(Expected(kind, source, value.Compile()), Held(query), "what was interrupted was not evaluated again in the next turn");
        Assert.IsNull(Fault(query), $"the query is faulted: {Fault(query)}");
        Assert.AreEqual(0, reports.Count, string.Join(" | ", reports));
    }

    /// <summary>
    /// A thread interrupted as it waits to note a change of what a lambda shares, which the library waits for only for a few statements, waits on and loses no change
    /// </summary>
    [TestMethod]
    [DataRow("Where")]
    [DataRow("Select")]
    public void AnInterruptedWaitToNoteASharedChangeCostsNoChange(string kind)
    {
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        var (observer, reports) = Observer();
        var gate = new Item(0);
        var source = new ObservableRangeCollection<Item>([new(10), new(50)]);
        Expression<Func<Item, int>> value = item => item.Rank + gate.Rank;
        using var sourceQuery = observer.ObserveReadOnlyList(source);
        using var query = Over(kind, sourceQuery, value);
        var built = query.GetType().GetField("query", flags)?.GetValue(query) ?? query;
        var listener = built.GetType().GetField("listener", flags)!.GetValue(built)!;
        var pendingAccess = listener.GetType().GetField("pendingAccess", flags)!.GetValue(listener)!;
        Exception? thrown = null;
        var met = 0;
        var changing = new Thread(() =>
        {
            try
            {
                gate.Rank = 35;
            }
            catch (Exception ex)
            {
                thrown = ex;
            }
            met = InterruptsMet();
        })
        { IsBackground = true };
        var isLock = pendingAccess.GetType().FullName == "System.Threading.Lock";
        if (isLock)
            pendingAccess.GetType().GetMethod("Enter", Type.EmptyTypes)!.Invoke(pendingAccess, null);
        else
            Monitor.Enter(pendingAccess);
        try
        {
            changing.Start();
            Assert.IsTrue(SpinWait.SpinUntil(() => (changing.ThreadState & System.Threading.ThreadState.WaitSleepJoin) != 0, 10000), "the thread never waited");
            changing.Interrupt();
            Assert.IsFalse(changing.Join(300), "the thread left its change");
        }
        finally
        {
            if (isLock)
                pendingAccess.GetType().GetMethod("Exit", Type.EmptyTypes)!.Invoke(pendingAccess, null);
            else
                Monitor.Exit(pendingAccess);
        }
        Assert.IsTrue(changing.Join(10000), "the thread never returned");
        Assert.IsNull(thrown, $"the change threw: {thrown}");
        Assert.AreEqual(1, met, "the thread did not meet the interrupt once");
        CollectionAssert.AreEqual(Expected(kind, source, value.Compile()), Held(query), "the change was lost");
        Assert.AreEqual(0, reports.Count, string.Join(" | ", reports));
    }

    /// <summary>
    /// A thread interrupted as it waits to leave its change for the thread with the query's turn, which the library waits for only for a few statements, waits on and loses no change
    /// </summary>
    [TestMethod]
    [DataRow("Where")]
    [DataRow("Select")]
    [DataRow("OrderBy")]
    public void AnInterruptedWaitToLeaveAChangeForTheTurnCostsNoChange(string kind)
    {
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        var (observer, reports) = Observer();
        var a = new Item(10);
        var b = new Item(50);
        var source = new ObservableRangeCollection<Item>([a, b]);
        Expression<Func<Item, int>> value = item => item.Rank;
        using var sourceQuery = observer.ObserveReadOnlyList(source);
        using var query = Over(kind, sourceQuery, value);
        var built = query.GetType().GetField("query", flags)?.GetValue(query) ?? query;
        var turn = built.GetType().GetField("turn", flags)!.GetValue(built)!;
        var inboxAccess = turn.GetType().GetField("inboxAccess", flags)!.GetValue(turn)!;
        var isLock = inboxAccess.GetType().FullName == "System.Threading.Lock";
        Exception? thrown = null;
        var met = 0;
        var handled = 0;
        var returned = 0;
        var waited = false;
        var left = true;
        var changing = new Thread(() =>
        {
            try
            {
                b.Rank = 5;
            }
            catch (Exception ex)
            {
                thrown = ex;
            }
            Volatile.Write(ref returned, 1);
            met = InterruptsMet();
        })
        { IsBackground = true };
        ((INotifyCollectionChanged)query).CollectionChanged += (_, _) =>
        {
            if (++handled != 1)
                return;
            if (isLock)
                inboxAccess.GetType().GetMethod("Enter", Type.EmptyTypes)!.Invoke(inboxAccess, null);
            else
                Monitor.Enter(inboxAccess);
            try
            {
                changing.Start();
                waited = SpinWait.SpinUntil(() => (changing.ThreadState & System.Threading.ThreadState.WaitSleepJoin) != 0, 10000) && Volatile.Read(ref returned) == 0;
                changing.Interrupt();
                left = SpinWait.SpinUntil(() => Volatile.Read(ref returned) == 1, 300);
            }
            finally
            {
                if (isLock)
                    inboxAccess.GetType().GetMethod("Exit", Type.EmptyTypes)!.Invoke(inboxAccess, null);
                else
                    Monitor.Exit(inboxAccess);
            }
        };
        a.Rank = 70;
        Assert.IsTrue(waited, "the thread never waited to leave its change, so this row does not try what it is for");
        Assert.IsTrue(changing.Join(10000), "the thread never returned");
        Assert.IsFalse(left, "the thread left its change");
        Assert.IsNull(thrown, $"the change threw: {thrown}");
        Assert.AreEqual(1, met, "the thread did not meet the interrupt once");
        CollectionAssert.AreEqual(Expected(kind, source, value.Compile()), Held(query), "the change was lost");
        Assert.AreEqual(0, reports.Count, string.Join(" | ", reports));
    }

    /// <summary>
    /// A handler of reports interrupted as it takes a report has its thread meet the interrupt
    /// </summary>
    [TestMethodOnItsOwnThread]
    public void AHandlerOfReportsInterruptedHasItsThreadMeetTheInterrupt()
    {
        var observer = ElementObservation.Observer(true);
        var interrupting = new Plain(0);
        var a = new Item(10);
        var source = new ObservableRangeCollection<Item>([a]);
        using var sourceQuery = observer.ObserveReadOnlyList(source);
        using var query = sourceQuery.ObserveSelect(item => item.Rank);
        query.CollectionChanged += (_, _) => throw new InvalidOperationException("the handler throws");
        observer.UnhandledException += (_, _) => _ = interrupting.Value;
        interrupting.Arm();
        using (UnhandledReports.Expect(report => report.Exception is InvalidOperationException))
            a.Rank = 20;
        Assert.AreEqual(1, InterruptsMet(), "the thread did not meet the interrupt once");
    }

    /// <summary>
    /// A value made from an element's contents, interrupted as a change of the contents makes it again, is made again as the query is read next
    /// </summary>
    [TestMethodOnItsOwnThread]
    public void AValueInterruptedAsItIsMadeAgainIsMadeAsTheQueryIsRead()
    {
        var (observer, reports) = Observer();
        var a = new Contents(1);
        var source = new ObservableRangeCollection<Contents>([a]);
        using var sourceQuery = observer.ObserveReadOnlyList(source);
        using var query = sourceQuery.ObserveSelect(contents => new Made(contents).Total);
        ElementObservation.AssertObserves(query, true);
        a.Read.Arm();
        a.Add(2);
        Assert.AreEqual(1, InterruptsMet(), "the thread did not meet the interrupt once");
        Assert.AreEqual("3", string.Join(",", query));
        source.Add(new(5));
        Assert.AreEqual("3,5", string.Join(",", query), "the value was not made again in the next turn");
        Assert.IsNull(Fault(query), $"the query is faulted: {Fault(query)}");
        Assert.AreEqual(0, reports.Count, string.Join(" | ", reports));
    }

    /// <summary>
    /// An element whose getter was interrupted, having changed another element first, is read again as the query is read next, which then holds both changes
    /// </summary>
    [TestMethodOnItsOwnThread]
    [DataRow("Where")]
    [DataRow("Select")]
    [DataRow("OrderBy")]
    public void AnInterruptedGetterWhichChangedAnotherElementIsReadAgainAsTheQueryIsRead(string kind)
    {
        var (observer, reports) = Observer();
        var a = new Item(10);
        var b = new Item(50);
        var source = new ObservableRangeCollection<Item>([a, b]);
        Expression<Func<Item, int>> value = item => item.Rank;
        using var sourceQuery = observer.ObserveReadOnlyList(source);
        using var query = Over(kind, sourceQuery, value);
        a.Arm(() => b.Rank = 5);
        a.Rank = 70;
        Assert.AreEqual(1, InterruptsMet(), "the thread did not meet the interrupt once");
        CollectionAssert.AreEqual(kind switch
        {
            "Where" => new object[] { a },
            "Select" => [70, 5],
            _ => new object[] { b, a }
        }, Held(query), "the query does not hold the interrupted element's change and the other's");
        b.Rank = 60;
        CollectionAssert.AreEqual(Expected(kind, source, value.Compile()), Held(query), "what was interrupted was not read again in the next turn");
        Assert.AreEqual(0, reports.Count, string.Join(" | ", reports));
    }

    /// <summary>
    /// A thread interrupted as it waits, within its take, for the lock of the query whose turn it has waits on, commits its change, and meets the interrupt once its call has returned
    /// </summary>
    [TestMethod]
    [DataRow("Where")]
    [DataRow("Select")]
    [DataRow("OrderBy")]
    public void AnInterruptedWaitForTheQuerysOwnLockCostsNoChange(string kind)
    {
        var (observer, reports) = Observer();
        var a = new Item(10);
        var source = new ObservableRangeCollection<Item>([a, new(50)]);
        Expression<Func<Item, int>> value = item => item.Rank;
        using var sourceQuery = observer.ObserveReadOnlyList(source);
        using var query = Over(kind, sourceQuery, value);
        var built = query.GetType().GetField("query", BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(query) ?? query;
        Exception? thrown = null;
        var met = 0;
        var changing = new Thread(() =>
        {
            try
            {
                a.Rank = 70;
            }
            catch (Exception ex)
            {
                thrown = ex;
            }
            met = InterruptsMet();
        })
        { IsBackground = true };
        built.GetType().GetMethod("EnterChangeLock", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(built, null);
        try
        {
            changing.Start();
            Assert.IsTrue(SpinWait.SpinUntil(() => (changing.ThreadState & System.Threading.ThreadState.WaitSleepJoin) != 0, 10000), "the thread never waited for the lock");
            changing.Interrupt();
            Assert.IsFalse(changing.Join(300), "the thread left its change");
        }
        finally
        {
            built.GetType().GetMethod("ExitChangeLock", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(built, null);
        }
        Assert.IsTrue(changing.Join(10000), "the thread never returned");
        Assert.IsNull(thrown, $"the change threw: {thrown}");
        Assert.AreEqual(1, met, "the thread did not meet the interrupt once");
        CollectionAssert.AreEqual(Expected(kind, source, value.Compile()), Held(query), "the change was lost");
        Assert.AreEqual(0, reports.Count, string.Join(" | ", reports));
    }

    /// <summary>
    /// A comparison interrupted as a result is compared with the one held: the result is taken as another
    /// </summary>
    [TestMethodOnItsOwnThread]
    public void AComparisonOfResultsInterruptedTakesTheResult()
    {
        var (observer, reports) = Observer();
        var a = new Item(10);
        var source = new ObservableRangeCollection<Item>([a]);
        using var sourceQuery = observer.ObserveReadOnlyList(source);
        using var query = sourceQuery.ObserveSelect(item => item.Compared);
        ElementObservation.AssertObserves(query, true);
        var next = new Compared(20);
        a.Compared.Arm();
        next.Arm();
        a.Compared = next;
        Assert.AreEqual(1, InterruptsMet(), "the thread did not meet the interrupt once");
        Assert.AreEqual(0, reports.Count, string.Join(" | ", reports));
        Assert.AreSame(next, query[0]);
        Assert.IsNull(Fault(query), $"the query is faulted: {Fault(query)}");
    }

    /// <summary>
    /// A comparison interrupted as elements arriving together are sorted: the interrupt is met and the ordering is right, unfaulted, after the query's next turn
    /// </summary>
    [TestMethodOnItsOwnThread]
    public void ASortOfArrivalsInterruptedIsRightAfterTheNextTurn()
    {
        var (observer, reports) = Observer();
        var source = new ObservableRangeCollection<Item>([new(50)]);
        using var sourceQuery = observer.ObserveReadOnlyList(source);
        using var query = sourceQuery.ObserveOrderBy(item => item.Compared);
        OrderingObservedDirectly.AssertObserves(query, true);
        var arriving = new Item[] { new(40), new(10), new(30), new(20), new(60) };
        arriving[2].Compared.Arm();
        source.AddRange(arriving);
        Assert.AreEqual(1, InterruptsMet(), "the thread did not meet the interrupt once");
        Assert.AreEqual(0, reports.Count, string.Join(" | ", reports));
        source.Add(new Item(5));
        CollectionAssert.AreEqual(source.OrderBy(item => item.Compared.Value).ToList(), query.ToList());
        Assert.IsNull(Fault(query), $"the query is faulted: {Fault(query)}");
    }

    /// <summary>
    /// A comparison interrupted as the place of an element which arrives alone is looked for: the thread meets the interrupt, and the element is in its place after the query's next turn
    /// </summary>
    [TestMethodOnItsOwnThread]
    public void ASearchForThePlaceOfAnArrivalInterruptedIsMadeAgainInTheNextTurn()
    {
        var (observer, reports) = Observer();
        var source = new ObservableRangeCollection<Item>([new(10), new(20), new(30), new(40)]);
        using var sourceQuery = observer.ObserveReadOnlyList(source);
        using var query = sourceQuery.ObserveOrderBy(item => item.Compared);
        OrderingObservedDirectly.AssertObserves(query, true);
        var arriving = new Item(25);
        arriving.Compared.Arm();
        source.Add(arriving);
        Assert.AreEqual(1, InterruptsMet(), "the thread did not meet the interrupt once");
        Assert.AreEqual(0, reports.Count, string.Join(" | ", reports));
        source.Add(new Item(5));
        CollectionAssert.AreEqual(source.OrderBy(item => item.Compared.Value).ToList(), query.ToList(), "the ordering is not right after the next turn");
        Assert.IsNull(Fault(query), $"the query is faulted: {Fault(query)}");
        Assert.AreEqual(0, reports.Count, string.Join(" | ", reports));
    }

    /// <summary>
    /// A comparison interrupted as an element's new place is looked for is made again as the query is read next, which then has the element in its new place, unfaulted
    /// </summary>
    [TestMethodOnItsOwnThread]
    public void ASearchForANewPlaceInterruptedIsMadeAgainAsTheQueryIsRead()
    {
        var (observer, reports) = Observer();
        var source = new ObservableRangeCollection<Item>([new(10), new(20), new(30), new(40)]);
        using var sourceQuery = observer.ObserveReadOnlyList(source);
        using var query = sourceQuery.ObserveOrderBy(item => item.Compared);
        OrderingObservedDirectly.AssertObserves(query, true);
        var next = new Compared(35);
        next.Arm();
        source[0].Compared = next;
        Assert.AreEqual(1, InterruptsMet(), "the thread did not meet the interrupt once");
        CollectionAssert.AreEqual(source.OrderBy(item => item.Compared.Value).ToList(), query.ToList(), "the element is not in its new place");
        Assert.IsNull(Fault(query), $"the query is faulted: {Fault(query)}");
        source.Add(new Item(5));
        CollectionAssert.AreEqual(source.OrderBy(item => item.Compared.Value).ToList(), query.ToList());
        Assert.AreEqual(0, reports.Count, string.Join(" | ", reports));
    }

    /// <summary>
    /// A handler which throws again an interrupt its thread has met already has the thread owed nothing more, and is reported as one which throws anything else
    /// </summary>
    [TestMethodOnItsOwnThread]
    public void AnInterruptThrownAgainIsMetOnce()
    {
        var (observer, reports) = Observer();
        var a = new Item(10);
        var source = new ObservableRangeCollection<Item>([a]);
        using var sourceQuery = observer.ObserveReadOnlyList(source);
        using var query = sourceQuery.ObserveSelect(item => item.Rank);
        ElementObservation.AssertObserves(query, true);
        var interrupting = new Plain(0);
        ThreadInterruptedException? met = null;
        ((INotifyCollectionChanged)query).CollectionChanged += (_, _) =>
        {
            if (met is not null)
                throw met;
            try
            {
                _ = interrupting.Value;
            }
            catch (ThreadInterruptedException ex)
            {
                met = ex;
                throw;
            }
        };
        interrupting.Arm();
        a.Rank = 20;
        Assert.AreEqual(1, InterruptsMet(), "the thread did not meet the interrupt once");
        a.Rank = 30;
        Assert.AreEqual(0, InterruptsMet(), "the thread met an interrupt which was not sent");
        Assert.AreEqual(1, reports.Count, string.Join(" | ", reports));
    }

    /// <summary>
    /// An interrupt its thread has met already, thrown again by a handler of anything which announces changes, is reported once each time it is thrown, whether or not the thread is owed another just then
    /// </summary>
    [TestMethodOnItsOwnThread]
    [DataRow("collection", false)]
    [DataRow("collection", true)]
    [DataRow("observation", false)]
    [DataRow("observation", true)]
    [DataRow("scalar", false)]
    [DataRow("scalar", true)]
    public void AHandlerThrowingAKeptInterruptAgainIsReported(string announcing, bool isOwedAnother)
    {
        var (observer, reports) = Observer();
        ((ExpressionObserver)observer.ExpressionObserver).UnhandledException += (_, e) =>
        {
            e.Handled = true;
            reports.Add(e.Exception);
        };
        var interrupting = new Plain(0);
        ThreadInterruptedException? met = null;
        interrupting.Arm();
        try
        {
            _ = interrupting.Value;
        }
        catch (ThreadInterruptedException ex)
        {
            met = ex;
        }
        var kept = false;
        void handle()
        {
            kept = true;
            throw met!;
        }
        void interrupt()
        {
            if (kept && isOwedAnother)
                _ = interrupting.Value;
        }
        static void when(PropertyChangedEventArgs e, Action act)
        {
            if (e.PropertyName == "Evaluation")
                act();
        }
        var a = new Item(10);
        var source = new ObservableRangeCollection<Item>([a]);
        using var sourceQuery = observer.ObserveReadOnlyList(source);
        IDisposable observed;
        switch (announcing)
        {
            case "collection":
                var query = sourceQuery.ObserveSelect(item => item.Rank);
                ((INotifyCollectionChanged)query).CollectionChanged += (_, _) => interrupt();
                ((INotifyCollectionChanged)query).CollectionChanged += (_, _) => handle();
                observed = query;
                break;
            case "observation":
                var observation = observer.ExpressionObserver.Observe(item => item.Rank, a);
                observation.PropertyChanged += (_, e) => when(e, interrupt);
                observation.PropertyChanged += (_, e) => when(e, handle);
                observed = observation;
                break;
            default:
                var scalar = sourceQuery.ObserveSum(item => item.Rank);
                scalar.PropertyChanged += (_, e) => when(e, interrupt);
                scalar.PropertyChanged += (_, e) => when(e, handle);
                observed = scalar;
                break;
        }
        using (observed)
        {
            a.Rank = 20;
            Assert.AreEqual(1, InterruptsMet(), "the thread did not meet once the interrupt a handler threw first");
            Assert.AreEqual(0, reports.Count, string.Join(" | ", reports));
            if (isOwedAnother)
                interrupting.Arm();
            a.Rank = 30;
            Assert.AreEqual(isOwedAnother ? 1 : 0, InterruptsMet(), "the thread did not meet what it was sent");
            Assert.AreEqual(1, reports.Count, string.Join(" | ", reports));
        }
    }

    /// <summary>
    /// A thread interrupted as it waits for the lock on values being let go of, in disposing of an observation no query has, meets the interrupt at its next wait rather than after a later call into the library
    /// </summary>
    [TestMethod]
    public void ADisposalInterruptedHasItsThreadMeetTheInterruptAtItsNextWait()
    {
        var remake = typeof(ExpressionObserver).Assembly.GetType("Epiforge.Extensions.Expressions.Observable.DirectRemake")!;
        var access = remake.GetField("retiringAccess", BindingFlags.NonPublic | BindingFlags.Static)!.GetValue(null)!;
        var count = remake.GetField("retiringCount", BindingFlags.NonPublic | BindingFlags.Static)!;
        var options = new ExpressionObserverOptions();
        options.AddConstructedTypeDisposal(typeof(Made), typeof(Contents));
        var observation = new ExpressionObserver(options).Observe<Contents, Made>(contents => new Made(contents), new Contents(1, 2));
        using var held = new ManualResetEventSlim();
        using var letGo = new ManualResetEventSlim();
        var holding = new Thread(() =>
        {
#if NET9_0_OR_GREATER
            using (((Lock)access).EnterScope())
#else
            lock (access)
#endif
            {
                held.Set();
                letGo.Wait(10000);
            }
        });
        holding.Start();
        held.Wait();
        count.SetValue(null, (int)count.GetValue(null)! + 1);
        var met = 0;
        var releasing = new Thread(() =>
        {
            observation.Dispose();
            met = InterruptsMet();
        });
        try
        {
            releasing.Start();
            SpinWait.SpinUntil(() => (releasing.ThreadState & ThreadState.WaitSleepJoin) != 0, 10000);
            releasing.Interrupt();
            Thread.Sleep(50);
            letGo.Set();
            Assert.IsTrue(releasing.Join(10000), "the observation was not let go of");
        }
        finally
        {
            letGo.Set();
            holding.Join();
            count.SetValue(null, (int)count.GetValue(null)! - 1);
        }
        Assert.AreEqual(1, met, "the thread did not meet the interrupt once");
    }

    /// <summary>
    /// A getter which throws one interrupt it kept every time it is read faults what reads it, once its thread has met the interrupt, as one which throws any other exception does
    /// </summary>
    [TestMethodOnItsOwnThread]
    [DataRow("Where", false)]
    [DataRow("Where", true)]
    [DataRow("Select", false)]
    [DataRow("Select", true)]
    [DataRow("OrderBy", false)]
    [DataRow("OrderBy", true)]
    [DataRow("single", false)]
    public void AnInterruptAGetterKeptAndThrowsEveryTimeFaultsWhatReadsIt(string kind, bool arrives)
    {
        var (observer, reports) = Observer();
        var keeping = new Keeping(5);
        var other = new Keeping(6);
        var source = new ObservableRangeCollection<Keeping>(arrives ? [other] : [keeping, other]);
        using var sourceQuery = observer.ObserveReadOnlyList(source);
        IObservableExpression<Keeping, int>? single = null;
        using IDisposable query = kind switch
        {
            "Where" => sourceQuery.ObserveWhere(item => item.Rank > 0),
            "Select" => sourceQuery.ObserveSelect(item => item.Rank),
            "OrderBy" => sourceQuery.ObserveOrderBy(item => item.Rank),
            _ => single = observer.ExpressionObserver.Observe<Keeping, int>(item => item.Rank, keeping)
        };
        keeping.Keep();
        if (arrives)
            source.Add(keeping);
        else
            keeping.Rank = 7;
        InterruptsMet();
        other.Rank = 8;
        keeping.Rank = 9;
        Assert.AreEqual(0, InterruptsMet(), "the thread met an interrupt it was not sent");
        var fault = single is not null ? single.Evaluation.Fault : Fault(query);
        while (fault is { InnerException: { } inner })
            fault = inner;
        Assert.AreSame(keeping.Kept, fault, "what the getter throws is not shown");
        keeping.Forget();
        keeping.Rank = 10;
        Assert.IsNull(single is not null ? single.Evaluation.Fault : Fault(query), "what the getter threw is shown yet");
        Assert.AreEqual(0, reports.Count, string.Join(" | ", reports));
    }

    /// <summary>
    /// A getter which throws again the interrupt it kept, as the evaluation the interrupt ended is made again, is read no more until its property changes
    /// </summary>
    [TestMethodOnItsOwnThread]
    [DataRow(false)]
    [DataRow(true)]
    public void AnInterruptAGetterKeptIsNotMadeAgainAtEveryUse(bool throughAValue)
    {
        var (observer, _) = Observer();
        var keeping = new Keeping(5);
        using var observation = throughAValue ? observer.ExpressionObserver.Observe<Keeping, int>(item => item.Value.Rank, keeping) : observer.ExpressionObserver.Observe<Keeping, int>(item => item.Rank, keeping);
        keeping.Keep();
        keeping.Rank = 7;
        InterruptsMet();
        Assert.AreSame(keeping.Kept, observation.Evaluation.Fault);
        var reads = keeping.Reads;
        Assert.AreSame(keeping.Kept, observation.Evaluation.Fault);
        Assert.AreSame(keeping.Kept, observation.Evaluation.Fault);
        Assert.AreEqual(reads, keeping.Reads);
    }

    /// <summary>
    /// A value through which an element's rank is read, which is observed through the graph of observable expressions
    /// </summary>
    public readonly struct KeepingValue(Keeping keeping) :
        INotifyPropertyChanged
    {
        public int Rank =>
            keeping.Rank;

        public event PropertyChangedEventHandler? PropertyChanged
        {
            add => keeping.PropertyChanged += value;
            remove => keeping.PropertyChanged -= value;
        }
    }

    /// <summary>
    /// An element whose getter throws every time it is read the interrupt which ended its first read since it was told to
    /// </summary>
    public sealed class Keeping(int rank) :
        INotifyPropertyChanged
    {
        bool keeps;
        int rank = rank;

        public ThreadInterruptedException? Kept { get; private set; }

        public int Reads { get; private set; }

        public KeepingValue Value =>
            new(this);

        public int Rank
        {
            get
            {
                ++Reads;
                if (!keeps)
                    return rank;
                if (Kept is not null)
                    throw Kept;
                try
                {
                    Thread.CurrentThread.Interrupt();
                    Thread.Sleep(1000);
                }
                catch (ThreadInterruptedException ex)
                {
                    Kept = ex;
                    throw;
                }
                return rank;
            }
            set
            {
                rank = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Rank)));
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged;

        public void Forget() =>
            keeps = false;

        public void Keep() =>
            keeps = true;
    }

    /// <summary>
    /// A comparison interrupted as an element is placed by a key: the ordering is right, unfaulted, after the query's next turn
    /// </summary>
    [TestMethodOnItsOwnThread]
    [DataRow(false)]
    [DataRow(true)]
    public void AComparisonOfKeysInterruptedIsMadeAgainInTheNextTurn(bool arrives)
    {
        var (observer, reports) = Observer();
        var source = new ObservableRangeCollection<Item>([new(10), new(20), new(30), new(40)]);
        using var sourceQuery = observer.ObserveReadOnlyList(source);
        using var query = sourceQuery.ObserveOrderBy(item => item.Compared);
        OrderingObservedDirectly.AssertObserves(query, true);
        foreach (var item in source)
            item.Compared.Arm();
        if (arrives)
            source.Add(new Item(25));
        else
            source[0].Compared = new Compared(35);
        foreach (var item in source)
            item.Compared = new Compared(item.Compared.Value);
        var met = InterruptsMet();
        Assert.AreEqual(1, met, "the thread did not meet the interrupt once");
        Assert.AreEqual(0, reports.Count, string.Join(" | ", reports));
        source.Add(new Item(5));
        CollectionAssert.AreEqual(source.OrderBy(item => item.Compared.Value).ToList(), query.ToList(), "the ordering is not right after the next turn");
        Assert.IsNull(Fault(query), $"the query is faulted: {Fault(query)}");
        Assert.AreEqual(0, reports.Count, string.Join(" | ", reports));
    }

    /// <summary>
    /// A handler interrupted: the other handlers are called, nothing is reported, and the queries hold what their source gives with no further change
    /// </summary>
    [TestMethodOnItsOwnThread]
    [DataRow("Where")]
    [DataRow("Select")]
    [DataRow("OrderBy")]
    public void AHandlerInterruptedCostsNoOtherHandlerItsCall(string kind)
    {
        var (observer, reports) = Observer();
        var a = new Item(10);
        var source = new ObservableRangeCollection<Item>([a, new(50)]);
        Expression<Func<Item, int>> value = item => item.Rank;
        using var sourceQuery = observer.ObserveReadOnlyList(source);
        using var query = Over(kind, sourceQuery, value);
        using var other = Over(kind, sourceQuery, value);
        var interrupting = new Plain(0);
        var called = 0;
        ((INotifyCollectionChanged)query).CollectionChanged += (_, _) => _ = interrupting.Value;
        ((INotifyCollectionChanged)query).CollectionChanged += (_, _) => ++called;
        interrupting.Arm();
        a.Rank = 70;
        Assert.AreEqual(1, InterruptsMet(), "the thread did not meet the interrupt once");
        Assert.AreEqual(1, called, "the second handler was not called once");
        Assert.AreEqual(0, reports.Count, string.Join(" | ", reports));
        CollectionAssert.AreEqual(Expected(kind, source, value.Compile()), Held(query));
        CollectionAssert.AreEqual(Expected(kind, source, value.Compile()), Held(other), "the other query missed the change");
    }
}
