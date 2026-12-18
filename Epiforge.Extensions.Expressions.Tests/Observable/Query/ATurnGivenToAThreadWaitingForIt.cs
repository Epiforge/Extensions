namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// A thread which hands a query a change while another thread has its turn returns at once with the first change handed since the turn was free, and otherwise waits for its change, within a bound, while the thread with the turn, once it has no change of its own queued, gives the turn to the first thread waiting rather than take that thread's work itself
/// </summary>
/// <remarks>
/// The bound and the moment a thread begins to wait are set and seen through the turn's seams
/// </remarks>
[TestClass]
public class ATurnGivenToAThreadWaitingForIt
{
    public sealed class Ranked(string label, int rank) :
        INotifyPropertyChanged
    {
        int rank = rank;

        public string Label { get; } = label;

        public int Rank
        {
            get => Volatile.Read(ref rank);
            set
            {
                Volatile.Write(ref rank, value);
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Rank)));
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged;

        public override string ToString() =>
            Label;
    }

    /// <summary>
    /// What two echoing elements share: the barrier their reads meet at and whether echoing has stopped, as it does where a meeting times out or reads pass a cap
    /// </summary>
    public sealed class Echoing(int cap)
    {
        internal readonly Barrier Meeting = new(2);
        int stopped;

        public int Cap { get; } = cap;

        public bool Stopped =>
            Volatile.Read(ref stopped) != 0;

        public void Stop() =>
            Volatile.Write(ref stopped, 1);
    }

    /// <summary>
    /// An element whose every read, while echoing, meets its partner's read at a barrier, announces its partner, and meets the partner's read again before yielding, so that each thread keeps its query's turn until the other has announced, and every announcement is handed to a turn the other thread has
    /// </summary>
    public sealed class Meeting(int rank) :
        INotifyPropertyChanged
    {
        Echoing? echoing;
        int rank = rank;
        int reads;

        public Meeting? Partner { get; set; }

        public int Rank
        {
            get
            {
                if (Volatile.Read(ref echoing) is { } shared && !shared.Stopped)
                {
                    if (Interlocked.Increment(ref reads) > shared.Cap || !shared.Meeting.SignalAndWait(TimeSpan.FromSeconds(1)))
                        shared.Stop();
                    else
                    {
                        Partner!.Raise();
                        if (!shared.Meeting.SignalAndWait(TimeSpan.FromSeconds(1)))
                            shared.Stop();
                    }
                }
                return Volatile.Read(ref rank);
            }
            set
            {
                Volatile.Write(ref rank, value);
                Raise();
            }
        }

        public int Reads =>
            Volatile.Read(ref reads);

        public event PropertyChangedEventHandler? PropertyChanged;

        /// <summary>
        /// Has every read from now on meet the partner's and announce it, as the specified echoing allows
        /// </summary>
        public void EchoWith(Echoing shared) =>
            Volatile.Write(ref echoing, shared);

        void Raise() =>
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Rank)));
    }

    static readonly TimeSpan patience = TimeSpan.FromSeconds(10);

    static readonly Type seams = typeof(ExpressionObserverOptions).Assembly.GetType("Epiforge.Extensions.Expressions.Observable.Query.QueryTurnSeams")!;

    static FieldInfo Seam(string name) =>
        seams.GetField(name, BindingFlags.Static | BindingFlags.NonPublic)!;

    /// <summary>
    /// Runs a row with the turn's bound set as specified and the moment a thread begins to wait reported to the specified action, putting both back afterward
    /// </summary>
    static void WithSeams(TimeSpan bound, Action<int>? beganToWait, Action row)
    {
        var boundSeam = Seam("Bound");
        var waitSeam = Seam("BeganToWait");
        var kept = boundSeam.GetValue(null);
        boundSeam.SetValue(null, bound);
        waitSeam.SetValue(null, beganToWait is null ? null : (Action)(() => beganToWait(Environment.CurrentManagedThreadId)));
        try
        {
            row();
        }
        finally
        {
            boundSeam.SetValue(null, kept);
            waitSeam.SetValue(null, null);
        }
    }

    static Thread Start(Action action, Action<Exception> thrown)
    {
        var thread = new Thread(() =>
        {
            try
            {
                action();
            }
            catch (Exception ex)
            {
                thrown(ex);
            }
        })
        {
            IsBackground = true
        };
        thread.Start();
        return thread;
    }

    /// <summary>
    /// Starts a thread which does the specified action and then waits, telling what the action throws from what the wait does
    /// </summary>
    static Thread Start(Action action, Action<Exception> thrown, Action<Exception> thrownByNextWait) =>
        Start(() =>
        {
            action();
            try
            {
                Thread.Sleep(1);
            }
            catch (ThreadInterruptedException ex)
            {
                thrownByNextWait(ex);
            }
        }, thrown);

    [TestMethod]
    public void AThreadWithTheTurnGivesItToTheFirstThreadWaitingRatherThanTakeItsChange()
    {
        WithSeams(patience, null, () =>
        {
            var a = new Ranked("a", 1);
            var b = new Ranked("b", 1);
            var c = new Ranked("c", 1);
            var source = new ObservableRangeCollection<Ranked>([a, b, c]);
            using var sourceQuery = ElementObservation.Observer(true).ObserveReadOnlyList(source);
            using var query = sourceQuery.ObserveWhere(ranked => ranked.Rank > 5);
            ElementObservation.AssertObserves(query, true);
            var waiting = new ManualResetEventSlim();
            var aReturned = new ManualResetEventSlim();
            Seam("BeganToWait").SetValue(null, (Action)(() => waiting.Set()));
            var threadOf = new ConcurrentDictionary<string, int>();
            var cFoundAReturned = false;
            Exception? thrown = null;
            var handled = 0;
            Thread? cThread = null;
            ((INotifyCollectionChanged)query).CollectionChanged += (_, e) =>
            {
                var added = ((Ranked)e.NewItems![0]!).Label;
                threadOf[added] = Environment.CurrentManagedThreadId;
                if (added == "c")
                    cFoundAReturned = aReturned.Wait(patience);
                if (Interlocked.Exchange(ref handled, 1) != 0)
                    return;
                var bThread = Start(() => b.Rank = 9, ex => thrown = ex);
                Assert.IsTrue(bThread.Join(patience), "the thread handing the first change did not return at once");
                cThread = Start(() => c.Rank = 9, ex => thrown = ex);
                Assert.IsTrue(waiting.Wait(patience), "the thread handing the second change never began to wait for it");
            };
            a.Rank = 9;
            aReturned.Set();
            Assert.IsTrue(cThread!.Join(patience), "the thread waiting for its change never returned");
            Assert.IsNull(thrown, $"a thread threw: {thrown}");
            Assert.IsTrue(cFoundAReturned, "the waiting thread's change was taken inside the call of the thread with the turn, which had not returned");
            Assert.AreEqual(threadOf["c"], threadOf["b"], "the change ahead of the waiting thread's was not taken by that thread once it was given the turn");
            Assert.AreEqual(cThread.ManagedThreadId, threadOf["c"], "the waiting thread's change was not taken on its own thread");
            CollectionAssert.AreEqual(new[] { a, b, c }, query.ToList());
        });
    }

    [TestMethod]
    public void AThreadWhoseWaitIsInterruptedSettlesItsChangeBeforeItThrows()
    {
        WithSeams(patience, null, () =>
        {
            var a = new Ranked("a", 1);
            var b = new Ranked("b", 1);
            var c = new Ranked("c", 1);
            var d = new Ranked("d", 1);
            var source = new ObservableRangeCollection<Ranked>([a, b, c, d]);
            using var sourceQuery = ElementObservation.Observer(true).ObserveReadOnlyList(source);
            using var query = sourceQuery.ObserveWhere(ranked => ranked.Rank > 5);
            ElementObservation.AssertObserves(query, true);
            var waiting = new ManualResetEventSlim();
            Seam("BeganToWait").SetValue(null, (Action)(() => waiting.Set()));
            Exception? thrown = null;
            Exception? interrupted = null;
            var handled = 0;
            Thread? cThread = null;
            ((INotifyCollectionChanged)query).CollectionChanged += (_, e) =>
            {
                if (Interlocked.Exchange(ref handled, 1) != 0)
                    return;
                var bThread = Start(() => b.Rank = 9, ex => thrown = ex);
                Assert.IsTrue(bThread.Join(patience), "the thread handing the first change did not return at once");
                cThread = Start(() => c.Rank = 9, ex => thrown = ex, ex => interrupted = ex);
                Assert.IsTrue(waiting.Wait(patience), "the thread handing the second change never began to wait for it");
                cThread.Interrupt();
                Assert.IsTrue(cThread.Join(patience), "the thread whose wait was interrupted never returned");
            };
            a.Rank = 9;
            Assert.IsInstanceOfType<ThreadInterruptedException>(interrupted, "the thread whose wait was interrupted did not meet the interrupt at its next wait");
            Assert.IsNull(thrown, $"a thread threw: {thrown}");
            var dThread = Start(() => d.Rank = 9, ex => thrown = ex);
            Assert.IsTrue(dThread.Join(patience), "a later change never returned");
            Assert.IsNull(thrown, $"a thread threw: {thrown}");
            CollectionAssert.AreEqual(new[] { a, b, c, d }, query.ToList(), "the turn was given to a thread whose wait had ended, so nothing handed after it was taken");
        });
    }

    /// <summary>
    /// A thread whose wait for its change is interrupted, and which is interrupted again as it waits for the inbox's lock to say it left, still says so, rather than leave its change marked as waited for by a thread that has gone, to which the turn would then be given and never taken; the turn goes on taking every change (F4)
    /// </summary>
    [TestMethod]
    public void AThreadInterruptedAgainAsItWaitsForTheInboxAfterItsWaitLeavesTheTurnTakingChanges()
    {
        WithSeams(patience, null, () =>
        {
            var a = new Ranked("a", 1);
            var b = new Ranked("b", 1);
            var c = new Ranked("c", 1);
            var d = new Ranked("d", 1);
            var source = new ObservableRangeCollection<Ranked>([a, b, c, d]);
            using var sourceQuery = ElementObservation.Observer(true).ObserveReadOnlyList(source);
            using var query = sourceQuery.ObserveWhere(ranked => ranked.Rank > 5);
            ElementObservation.AssertObserves(query, true);
            var waiting = new ManualResetEventSlim();
            Seam("BeganToWait").SetValue(null, (Action)(() => waiting.Set()));
            Exception? thrown = null;
            Exception? interrupted = null;
            var blockedOnInbox = false;
            var handled = 0;
            ((INotifyCollectionChanged)query).CollectionChanged += (_, e) =>
            {
                if (Interlocked.Exchange(ref handled, 1) != 0)
                    return;
                var bThread = Start(() => b.Rank = 9, ex => thrown = ex);
                Assert.IsTrue(bThread.Join(patience), "the thread handing the first change did not return at once");
                var cThread = Start(() => c.Rank = 9, ex => thrown = ex, ex => interrupted = ex);
                Assert.IsTrue(waiting.Wait(patience), "the thread handing the second change never began to wait for it");
                using (HoldInbox(query))
                {
                    cThread.Interrupt();
                    Thread.Sleep(300);
                    blockedOnInbox = cThread.IsAlive && (cThread.ThreadState & System.Threading.ThreadState.WaitSleepJoin) != 0;
                    cThread.Interrupt();
                    Thread.Sleep(300);
                }
                Assert.IsTrue(cThread.Join(patience), "the twice interrupted thread never returned");
            };
            a.Rank = 9;
            Assert.IsTrue(blockedOnInbox, "the thread whose wait was interrupted did not wait for the inbox's lock, so this row does not try what it is for");
            Assert.IsInstanceOfType<ThreadInterruptedException>(interrupted, "the interrupted thread did not meet the interrupt at its next wait");
            Assert.IsNull(thrown, $"a thread threw: {thrown}");
            var dThread = Start(() => d.Rank = 9, ex => thrown = ex);
            Assert.IsTrue(dThread.Join(patience), "a later change never returned");
            Assert.IsNull(thrown, $"a thread threw: {thrown}");
            CollectionAssert.AreEqual(new[] { a, b, c, d }, query.ToList(), "the turn stopped taking changes once a thread interrupted at the inbox's lock had gone");
        });
    }

    /// <summary>
    /// Holds the lock of the inbox of a query's turn on the calling thread until disposed of
    /// </summary>
    static IDisposable HoldInbox(object query)
    {
        var built = query.GetType().GetField("query", BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(query) ?? query;
        var turn = built.GetType().GetField("turn", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(built)!;
        var inboxAccess = turn.GetType().GetField("inboxAccess", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(turn)!;
        if (inboxAccess.GetType().FullName == "System.Threading.Lock")
        {
            inboxAccess.GetType().GetMethod("Enter", Type.EmptyTypes)!.Invoke(inboxAccess, null);
            return new Released(() => inboxAccess.GetType().GetMethod("Exit", Type.EmptyTypes)!.Invoke(inboxAccess, null));
        }
        Monitor.Enter(inboxAccess);
        return new Released(() => Monitor.Exit(inboxAccess));
    }

    sealed class Released(Action release) :
        IDisposable
    {
        public void Dispose() =>
            release();
    }

    /// <summary>
    /// Gets the change in the inbox of a query's turn which a thread is waiting for
    /// </summary>
    static object WaitedForEntry(object query)
    {
        var built = query.GetType().GetField("query", BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(query) ?? query;
        var turn = built.GetType().GetField("turn", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(built)!;
        var inbox = (IEnumerable)turn.GetType().GetField("inbox", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(turn)!;
        foreach (var entry in inbox)
            if ((int)entry.GetType().GetField("Mark", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(entry)! == 1)
                return entry;
        throw new InvalidOperationException("no change in the inbox is waited for");
    }

    [TestMethod]
    public void AThreadInterruptedAsItGivesTheTurnLeavesItGiven()
    {
        WithSeams(TimeSpan.FromSeconds(2), null, () =>
        {
            var a = new Ranked("a", 1);
            var b = new Ranked("b", 1);
            var c = new Ranked("c", 1);
            var source = new ObservableRangeCollection<Ranked>([a, b, c]);
            using var sourceQuery = ElementObservation.Observer(true).ObserveReadOnlyList(source);
            using var query = sourceQuery.ObserveWhere(ranked => ranked.Rank > 5);
            ElementObservation.AssertObserves(query, true);
            var waiting = new ManualResetEventSlim();
            Seam("BeganToWait").SetValue(null, (Action)(() => waiting.Set()));
            var entryHeld = new ManualResetEventSlim();
            var handed = new ManualResetEventSlim();
            Exception? thrown = null;
            Exception? interrupted = null;
            Thread? cThread = null;
            object? entry = null;
            var handled = 0;
            ((INotifyCollectionChanged)query).CollectionChanged += (_, args) =>
            {
                if (Interlocked.Exchange(ref handled, 1) != 0)
                    return;
                var bThread = Start(() => b.Rank = 9, ex => thrown = ex);
                Assert.IsTrue(bThread.Join(patience), "the thread handing the first change did not return at once");
                cThread = Start(() => c.Rank = 9, ex => thrown = ex);
                Assert.IsTrue(waiting.Wait(patience), "the thread handing the second change never began to wait for it");
                entry = WaitedForEntry(query);
                handed.Set();
                Assert.IsTrue(entryHeld.Wait(patience), "the waited for change was never held");
            };
            var aThread = Start(() => a.Rank = 9, ex => thrown = ex, ex => interrupted = ex);
            Assert.IsTrue(handed.Wait(patience), "the changes were never handed");
            lock (entry!)
            {
                entryHeld.Set();
                var until = Environment.TickCount64 + 5000;
                while (Environment.TickCount64 < until && (int)entry.GetType().GetField("Mark", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(entry)! != 3)
                    Thread.Sleep(1);
                Thread.Sleep(50);
                aThread.Interrupt();
            }
            Assert.IsTrue(aThread.Join(patience), "the interrupted thread never returned");
            Assert.IsInstanceOfType<ThreadInterruptedException>(interrupted, "the interrupt did not reach the thread with the turn as it gave the turn, so this row does not try what it is for");
            Assert.IsTrue(cThread!.Join(patience), "the thread given the turn never returned");
            Assert.IsNull(thrown, $"a thread threw: {thrown}");
            CollectionAssert.AreEqual(new[] { a, b, c }, query.ToList(), "a thread interrupted as it gave the turn let it go as well, so the thread it had given it to left its change untaken");
        });
    }

    [TestMethod]
    public void AThreadGivenTheTurnBeforeItLooksAtItsChangeTakesItUp()
    {
        const bool observesElementsDirectly = true;
        WithSeams(TimeSpan.FromSeconds(5), null, () =>
        {
            var holding = new Ranked("holding", 1);
            var handedFree = new Ranked("handed free", 1);
            var handedWaited = new Ranked("handed waited", 1);
            var later = new Ranked("later", 1);
            var source = new ObservableRangeCollection<Ranked>([holding, handedFree, handedWaited, later]);
            using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
            using var query = sourceQuery.ObserveWhere(ranked => ranked.Rank % 2 == 0);
            ElementObservation.AssertObserves(query, observesElementsDirectly);
            using var inHandler = new ManualResetEventSlim();
            using var waiterHanded = new ManualResetEventSlim();
            var heldOnce = 0;
            Thread? holder = null;
            var waiterThread = 0;
            ((INotifyCollectionChanged)query).CollectionChanged += (_, _) =>
            {
                if (Environment.CurrentManagedThreadId == holder?.ManagedThreadId && Interlocked.Exchange(ref heldOnce, 1) == 0)
                {
                    inHandler.Set();
                    Assert.IsTrue(waiterHanded.Wait(patience), "the waiting thread never handed its change");
                }
            };
            Exception? thrown = null;
            var handedSeam = Seam("Handed");
            handedSeam.SetValue(null, (Action)(() =>
            {
                if (Environment.CurrentManagedThreadId != Volatile.Read(ref waiterThread))
                    return;
                waiterHanded.Set();
                holder!.Join(patience);
            }));
            try
            {
                holder = new Thread(() =>
                {
                    try
                    {
                        holding.Rank = 2;
                    }
                    catch (Exception ex)
                    {
                        thrown = ex;
                    }
                })
                {
                    IsBackground = true
                };
                holder.Start();
                Assert.IsTrue(inHandler.Wait(patience), "the holding thread never raised");
                var free = Start(() => handedFree.Rank = 2, ex => thrown = ex);
                Assert.IsTrue(free.Join(patience), "the thread handing a change nobody waits for never returned");
                var waiter = Start(() =>
                {
                    Volatile.Write(ref waiterThread, Environment.CurrentManagedThreadId);
                    handedWaited.Rank = 2;
                }, ex => thrown = ex);
                Assert.IsTrue(waiter.Join(patience) && holder.Join(patience), "a thread never returned");
            }
            finally
            {
                handedSeam.SetValue(null, null);
            }
            Assert.IsNull(thrown, $"a thread threw: {thrown}");
            later.Rank = 2;
            CollectionAssert.AreEqual(new[] { holding, handedFree, handedWaited, later }, query.ToList(), "a thread given the turn after it handed its change and before it looked at it returned without taking the turn up, so nothing handed then or later was taken");
        });
    }

    [TestMethod]
    public void AThreadWaitingForItsChangeLeavesItAtTheBound()
    {
        WithSeams(TimeSpan.FromMilliseconds(50), null, () =>
        {
            var a = new Ranked("a", 1);
            var b = new Ranked("b", 1);
            var c = new Ranked("c", 1);
            var source = new ObservableRangeCollection<Ranked>([a, b, c]);
            using var sourceQuery = ElementObservation.Observer(true).ObserveReadOnlyList(source);
            using var query = sourceQuery.ObserveWhere(ranked => ranked.Rank > 5);
            ElementObservation.AssertObserves(query, true);
            Exception? thrown = null;
            var handled = 0;
            var cReturned = false;
            ((INotifyCollectionChanged)query).CollectionChanged += (_, e) =>
            {
                if (Interlocked.Exchange(ref handled, 1) != 0)
                    return;
                var bThread = Start(() => b.Rank = 9, ex => thrown = ex);
                Assert.IsTrue(bThread.Join(patience), "the thread handing the first change did not return at once");
                var cThread = Start(() => c.Rank = 9, ex => thrown = ex);
                cReturned = cThread.Join(patience);
            };
            a.Rank = 9;
            Assert.IsNull(thrown, $"a thread threw: {thrown}");
            Assert.IsTrue(cReturned, "the thread waiting for its change while the thread with the turn was held did not leave at the bound");
            CollectionAssert.AreEqual(new[] { a, b, c }, query.ToList());
        });
    }

    [TestMethod]
    public void AThreadWithTheTurnTakesWhatIsAheadOfItsOwnLaterChangeBeforeItReturns()
    {
        WithSeams(patience, null, () =>
        {
            var a = new Ranked("a", 1);
            var b = new Ranked("b", 1);
            var c = new Ranked("c", 1);
            var d = new Ranked("d", 1);
            var source = new ObservableRangeCollection<Ranked>([a, b, c, d]);
            using var sourceQuery = ElementObservation.Observer(true).ObserveReadOnlyList(source);
            using var query = sourceQuery.ObserveWhere(ranked => ranked.Rank > 5);
            ElementObservation.AssertObserves(query, true);
            var waiting = new ManualResetEventSlim();
            Seam("BeganToWait").SetValue(null, (Action)(() => waiting.Set()));
            var order = new List<string>();
            Exception? thrown = null;
            var handled = 0;
            Thread? cThread = null;
            var aReturned = new ManualResetEventSlim();
            var ownTakenBeforeAReturned = false;
            ((INotifyCollectionChanged)query).CollectionChanged += (_, e) =>
            {
                var added = ((Ranked)e.NewItems![0]!).Label;
                lock (order)
                    order.Add(added);
                if (added == "d")
                    ownTakenBeforeAReturned = !aReturned.IsSet;
                if (Interlocked.Exchange(ref handled, 1) != 0)
                    return;
                var bThread = Start(() => b.Rank = 9, ex => thrown = ex);
                Assert.IsTrue(bThread.Join(patience), "the thread handing the first change did not return at once");
                cThread = Start(() => c.Rank = 9, ex => thrown = ex);
                Assert.IsTrue(waiting.Wait(patience), "the thread handing the second change never began to wait for it");
                d.Rank = 9;
            };
            a.Rank = 9;
            aReturned.Set();
            Assert.IsTrue(cThread!.Join(patience), "the thread waiting for its change never returned");
            Assert.IsNull(thrown, $"a thread threw: {thrown}");
            Assert.IsTrue(ownTakenBeforeAReturned, "the thread with the turn returned before its own later change had been taken");
            CollectionAssert.AreEqual(new[] { a, b, c, d }, query.ToList());
            lock (order)
                Assert.AreEqual("a,b,c,d", string.Join(",", order));
        });
    }

    [TestMethod]
    public void AThreadHandingSeveralChangesToATurnHeldInOneTakeWaitsOnce()
    {
        var waits = 0;
        WithSeams(TimeSpan.FromMilliseconds(50), _ => Interlocked.Increment(ref waits), () =>
        {
            var held = new Ranked("h", 1);
            var handed = Enumerable.Range(0, 5).Select(i => new Ranked($"e{i}", 1)).ToArray();
            var source = new ObservableRangeCollection<Ranked>([held, .. handed]);
            using var sourceQuery = ElementObservation.Observer(true).ObserveReadOnlyList(source);
            using var query = sourceQuery.ObserveWhere(ranked => ranked.Rank > 5);
            ElementObservation.AssertObserves(query, true);
            Exception? thrown = null;
            var handled = 0;
            var order = new List<string>();
            ((INotifyCollectionChanged)query).CollectionChanged += (_, e) =>
            {
                lock (order)
                    order.Add(((Ranked)e.NewItems![0]!).Label);
                if (Interlocked.Exchange(ref handled, 1) != 0)
                    return;
                var hander = Start(() =>
                {
                    foreach (var element in handed)
                        element.Rank = 9;
                }, ex => thrown = ex);
                Assert.IsTrue(hander.Join(patience), "the thread handing five changes never returned");
            };
            held.Rank = 9;
            Assert.IsNull(thrown, $"a thread threw: {thrown}");
            Assert.AreEqual(1, Volatile.Read(ref waits), "the thread handing five changes to a turn held in one take waited other than once");
            lock (order)
                Assert.AreEqual("h,e0,e1,e2,e3,e4", string.Join(",", order));
        });
    }

    [TestMethod]
    public void ElementsOfTwoQueriesWhichAnnounceEachOtherFromTwoThreadsFaultRatherThanGoingRoundWithoutEnd()
    {
        WithSeams(TimeSpan.FromMilliseconds(20), null, () =>
        {
            var echoing = new Echoing(100);
            var first = new Meeting(5);
            var second = new Meeting(6);
            first.Partner = second;
            second.Partner = first;
            var observer = ElementObservation.Observer(true);
            using var firstSource = observer.ObserveReadOnlyList(new ObservableRangeCollection<Meeting>([first]));
            using var secondSource = observer.ObserveReadOnlyList(new ObservableRangeCollection<Meeting>([second]));
            using var where = firstSource.ObserveWhere(meeting => meeting.Rank > 3);
            using var otherWhere = secondSource.ObserveWhere(meeting => meeting.Rank > 4);
            ElementObservation.AssertObserves(where, true);
            ElementObservation.AssertObserves(otherWhere, true);
            first.EchoWith(echoing);
            second.EchoWith(echoing);
            Exception? thrown = null;
            var one = Start(() => first.Rank = 7, ex => thrown = ex);
            var two = Start(() => second.Rank = 8, ex => thrown = ex);
            var returned = one.Join(TimeSpan.FromSeconds(30)) & two.Join(TimeSpan.FromSeconds(30));
            echoing.Stop();
            var reads = $"reads {first.Reads} and {second.Reads}";
            Assert.IsTrue(returned, $"the two threads never both returned; {reads}");
            Assert.IsNull(thrown, $"a thread threw: {thrown}");
            Assert.IsTrue(first.Reads <= echoing.Cap && second.Reads <= echoing.Cap, $"the cycle went round until the row's cap stopped it, with no evaluation held back by the limit; {reads}");
            Assert.IsTrue(NamesNeverSettling(where.OperationFault) || NamesNeverSettling(otherWhere.OperationFault), $"the faults were {where.OperationFault?.ToString() ?? "none"} and {otherWhere.OperationFault?.ToString() ?? "none"}; {reads}");
        });
    }

    static bool NamesNeverSettling(Exception? fault)
    {
        for (var current = fault; current is not null; current = current.InnerException)
        {
            if (current.Message.Contains("never settled", StringComparison.Ordinal))
                return true;
            if (current is AggregateException aggregate && aggregate.InnerExceptions.Any(NamesNeverSettling))
                return true;
        }
        return false;
    }
}
