namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// A thread which hands a query a change leaves it, rather than wait for it, where the thread with the query's turn may itself be waiting for that thread, through a synchronization context, a lock or a callback the query is given to consumers with, as each would otherwise wait for the other until the bound; any other thread waits as ever
/// </summary>
[TestClass]
public class ATurnWhoseThreadWaitsForTheOneHandingItAChange
{
    sealed class Ranked(int id) :
        INotifyPropertyChanged
    {
        int id = id;
        int rank = id;

        /// <summary>
        /// Done as a thread reads the rank
        /// </summary>
        internal Action? Read;

        public int Id
        {
            get => Volatile.Read(ref id);
            set
            {
                Volatile.Write(ref id, value);
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Id)));
            }
        }

        public int Rank
        {
            get
            {
                Volatile.Read(ref Read)?.Invoke();
                return Volatile.Read(ref rank);
            }
            set
            {
                Volatile.Write(ref rank, value);
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Rank)));
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged;
    }

    /// <summary>
    /// A context whose one thread does what it is asked in order, as a user interface's does
    /// </summary>
    sealed class PumpedContext :
        SynchronizationContext,
        IDisposable
    {
        internal PumpedContext(bool isSingleThreadedApartment = false, bool isOnThePool = false)
        {
            if (isOnThePool)
            {
                ThreadPool.UnsafeQueueUserWorkItem(_ => Pump(), null);
                began.Wait();
                return;
            }
            var pumping = new Thread(Pump) { IsBackground = true };
            if (isSingleThreadedApartment && OperatingSystem.IsWindows())
                pumping.SetApartmentState(ApartmentState.STA);
            pumping.Start();
            began.Wait();
        }

        readonly BlockingCollection<Action> asked = new();
        readonly ManualResetEventSlim began = new();
        Thread? thread;

        internal readonly ManualResetEventSlim IsSentTo = new();

        internal int ThreadId =>
            thread!.ManagedThreadId;

        public void Dispose() =>
            asked.CompleteAdding();

        public override void Post(SendOrPostCallback d, object? state) =>
            asked.Add(() => d(state));

        public override void Send(SendOrPostCallback d, object? state)
        {
            if (Thread.CurrentThread == thread)
            {
                d(state);
                return;
            }
            using var done = new ManualResetEventSlim();
            asked.Add(() =>
            {
                d(state);
                done.Set();
            });
            IsSentTo.Set();
            done.Wait();
        }

        void Pump()
        {
            var kept = Current;
            SetSynchronizationContext(this);
            thread = Thread.CurrentThread;
            began.Set();
            try
            {
                foreach (var work in asked.GetConsumingEnumerable())
                    work();
            }
            finally
            {
                SetSynchronizationContext(kept);
            }
        }

        /// <summary>
        /// Has the thread do something, yielding the task of its doing it
        /// </summary>
        internal Task Do(Action work)
        {
            var doing = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            asked.Add(() =>
            {
                try
                {
                    work();
                    doing.SetResult(true);
                }
                catch (Exception ex)
                {
                    doing.SetException(ex);
                }
            });
            return doing.Task;
        }
    }

    /// <summary>
    /// A context other than the one current on the thread it sends to, as a user interface framework which makes one for each piece of work has
    /// </summary>
    sealed class ContextOf(PumpedContext context) :
        SynchronizationContext
    {
        public override void Post(SendOrPostCallback d, object? state) =>
            context.Post(d, state);

        public override void Send(SendOrPostCallback d, object? state) =>
            context.Send(d, state);
    }

    const string aContextOfThePool = "a context a thread of the pool serves";
    const string aContextOfItsOwn = "a context other than the thread's current one";
    const string aCallbackAndAContext = "a callback which sends to a context";
    const string aCallbackAndALock = "a callback which takes a lock";
    const string aContext = "a context";
    const string aLock = "a lock";
    static readonly TimeSpan patience = TimeSpan.FromSeconds(10);
    static readonly Type seams = typeof(ExpressionObserverOptions).Assembly.GetType("Epiforge.Extensions.Expressions.Observable.Query.QueryTurnSeams")!;

    public TestContext TestContext { get; set; } = null!;

    static IEnumerable<object[]> Waits =>
        from way in new[] { aContext, aContextOfThePool, aContextOfItsOwn, aLock, aCallbackAndALock, aCallbackAndAContext }
        from shape in new[] { ("an ordering", false), ("an ordering", true), ("a filter", true), ("a projection", true), ("a filter and an ordering", true) }
        select new object[] { way, shape.Item1, shape.Item2 };

    static FieldInfo Seam(string name) =>
        seams.GetField(name, BindingFlags.Static | BindingFlags.NonPublic)!;

    static void WithSeams(TimeSpan bound, Action<int> beganToWait, Action row)
    {
        var kept = Seam("Bound").GetValue(null);
        Seam("Bound").SetValue(null, bound);
        Seam("BeganToWait").SetValue(null, (Action)(() => beganToWait(Environment.CurrentManagedThreadId)));
        try
        {
            row();
        }
        finally
        {
            Seam("Bound").SetValue(null, kept);
            Seam("BeganToWait").SetValue(null, null);
        }
    }

    static Thread Start(Action action)
    {
        var thread = new Thread(() => action()) { IsBackground = true };
        thread.Start();
        return thread;
    }

    static IObservableCollectionQuery<Ranked> Shape(string shape, IObservableCollectionQuery<Ranked> source) =>
        shape switch
        {
            "a filter" => source.ObserveWhere(ranked => ranked.Rank > 2),
            "a filter and an ordering" => source.ObserveWhere(ranked => ranked.Rank > 2).ObserveOrderBy((ranked => ranked.Rank, false), (ranked => ranked.Id, false)),
            "a projection" => source.ObserveSelect(ranked => ranked.Rank > 2 ? ranked : null!),
            _ => source.ObserveOrderBy((ranked => ranked.Rank, false), (ranked => ranked.Id, false))
        };

    static IEnumerable<Ranked> Expected(string shape, IEnumerable<Ranked> source) =>
        shape switch
        {
            "a filter" => source.Where(ranked => ranked.Rank > 2),
            "a filter and an ordering" => source.Where(ranked => ranked.Rank > 2).OrderBy(ranked => ranked.Rank).ThenBy(ranked => ranked.Id),
            "a projection" => source.Select(ranked => ranked.Rank > 2 ? ranked : null!),
            _ => source.OrderBy(ranked => ranked.Rank).ThenBy(ranked => ranked.Id)
        };

    static string Said(IEnumerable<Ranked?> items) =>
        string.Join(",", items.Select(item => item is null ? "-" : $"{item.Id}:{item.Rank}"));

    static IObservableCollectionQuery<Ranked> View(string way, IObservableCollectionQuery<Ranked> query, PumpedContext context, object access) =>
        way switch
        {
            aContext or aContextOfThePool => query.ObserveUsingSynchronizationContext(context),
            aContextOfItsOwn => query.ObserveUsingSynchronizationContext(new ContextOf(context)),
            aLock => query.ObserveUsingSyncRoot(access),
            aCallbackAndALock => query.ObserveUsingSynchronizationCallback(access, (_, access, act, _) =>
            {
                lock (access)
                    act();
            }),
            _ => query.ObserveUsingSynchronizationCallback(context, (_, context, act, _) => ((SynchronizationContext)context).Send(_ => act(), null))
        };

    /// <summary>
    /// Waits until the specified thread waits for the context, or for a lock
    /// </summary>
    static bool IsWaiting(Thread thread, string way, PumpedContext context)
    {
        if (way is aContext or aContextOfThePool or aContextOfItsOwn or aCallbackAndAContext)
            return context.IsSentTo.Wait(patience);
        var seen = 0;
        return SpinWait.SpinUntil(() =>
        {
            Thread.Sleep(5);
            seen = (thread.ThreadState & System.Threading.ThreadState.WaitSleepJoin) != 0 ? seen + 1 : 0;
            return seen == 10;
        }, patience);
    }

    static void Within(string way, object access, Action act)
    {
        if (way is aLock or aCallbackAndALock)
            lock (access)
                act();
        else
            act();
    }

    [TestMethod]
    [DynamicData(nameof(Waits))]
    public void AThreadTheOneWithTheTurnWaitsForWaitsForNoneOfItsChanges(string way, string shape, bool observesElementsDirectly)
    {
        var waits = new ConcurrentBag<int>();
        WithSeams(TimeSpan.FromMilliseconds(100), waits.Add, () =>
        {
            using var context = new PumpedContext(isOnThePool: way is aContextOfThePool);
            var access = new object();
            var all = Enumerable.Range(0, 8).Select(id => new Ranked(id)).ToArray();
            var source = new ObservableRangeCollection<Ranked>(all.Take(5));
            using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
            using var query = Shape(shape, sourceQuery);
            using var view = View(way, query, context, access);
            Thread? background = null;
            var isWaiting = false;
            var doing = context.Do(() => Within(way, access, () =>
            {
                background = Start(() => all[1].Rank = 20);
                isWaiting = IsWaiting(background, way, context);
                all[2].Rank += 9;
                all[3].Rank += 9;
                source.Add(all[5]);
                source.Add(all[6]);
            }));
            Assert.IsTrue(((IAsyncResult)doing).AsyncWaitHandle.WaitOne(patience), "the context's thread never made its changes");
            doing.GetAwaiter().GetResult();
            Assert.IsTrue(isWaiting, "the thread with the turn never waited for the one handing it changes, so this row does not try what it is for");
            Assert.IsTrue(background!.Join(patience), "the thread with the turn never returned");
            var expected = Said(Expected(shape, source));
            Assert.AreEqual($"{expected}; {expected}", $"{Said(query)}; {Said(view)}");
            Assert.AreEqual(0, waits.Count(thread => thread == context.ThreadId), "how many of its changes the thread waited for");
        });
    }

    [TestMethod]
    public void AThreadTheOneWithTheTurnWaitsForAsItShowsADictionaryWaitsForNoneOfItsChanges()
    {
        var waits = new ConcurrentBag<int>();
        WithSeams(TimeSpan.FromMilliseconds(100), waits.Add, () =>
        {
            using var context = new PumpedContext();
            var all = Enumerable.Range(0, 8).Select(id => new Ranked(id)).ToArray();
            var source = new ObservableRangeCollection<Ranked>(all);
            using var sourceQuery = ElementObservation.Observer(true).ObserveReadOnlyList(source);
            using var query = Shape("a filter", sourceQuery);
            using var dictionary = query.ObserveToDictionary(ranked => ranked.Id);
            using var view = dictionary.ObserveUsingSynchronizationContext(context);
            Thread? background = null;
            var isWaiting = false;
            var doing = context.Do(() =>
            {
                background = Start(() => all[1].Rank = 20);
                isWaiting = IsWaiting(background, aContext, context);
                all[2].Rank += 9;
                all[0].Rank += 9;
            });
            Assert.IsTrue(((IAsyncResult)doing).AsyncWaitHandle.WaitOne(patience), "the context's thread never made its changes");
            doing.GetAwaiter().GetResult();
            Assert.IsTrue(isWaiting, "the thread with the turn never waited for the one handing it changes, so this row does not try what it is for");
            Assert.IsTrue(background!.Join(patience), "the thread with the turn never returned");
            Assert.AreEqual("0,1,2,3,4,5,6,7", string.Join(",", view.Keys.OrderBy(id => id)));
            Assert.AreEqual(0, waits.Count(thread => thread == context.ThreadId), "how many of its changes the thread waited for");
        });
    }

    /// <summary>
    /// A thread already waits for its change as the one with the turn comes to wait for it, and leaves its change then rather than at the bound, which is longer here than the row waits
    /// </summary>
    [TestMethod]
    [DataRow(aContext, false)]
    [DataRow(aContext, true)]
    [DataRow(aLock, false)]
    [DataRow(aCallbackAndALock, false)]
    public void AThreadWaitingForItsChangeLeavesItOnceTheThreadWithTheTurnWaitsForIt(string way, bool isSingleThreadedApartment)
    {
        using var context = new PumpedContext(isSingleThreadedApartment);
        using var isWaited = new ManualResetEventSlim();
        WithSeams(TimeSpan.FromSeconds(15), thread =>
        {
            if (thread == context.ThreadId)
                isWaited.Set();
        }, () =>
        {
            var access = new object();
            var all = Enumerable.Range(0, 5).Select(id => new Ranked(id)).ToArray();
            using var sourceQuery = ElementObservation.Observer(true).ObserveReadOnlyList(new ObservableRangeCollection<Ranked>(all));
            using var query = Shape("a filter", sourceQuery);
            using var view = View(way, query, context, access);
            using var isTaking = new ManualResetEventSlim();
            Thread? background = null;
            all[1].Read = () =>
            {
                if (Thread.CurrentThread != background || isTaking.IsSet)
                    return;
                isTaking.Set();
                isWaited.Wait(patience);
            };
            var doing = context.Do(() => Within(way, access, () =>
            {
                background = new Thread(() => all[1].Rank = 20) { IsBackground = true };
                background.Start();
                isTaking.Wait(patience);
                all[0].Rank = 9;
                all[2].Rank = 9;
            }));
            var returned = ((IAsyncResult)doing).AsyncWaitHandle.WaitOne(TimeSpan.FromSeconds(5));
            ((IAsyncResult)doing).AsyncWaitHandle.WaitOne(TimeSpan.FromSeconds(20));
            Assert.IsTrue(background!.Join(patience), "the thread with the turn never returned");
            Assert.IsTrue(isWaited.IsSet, "the thread never began to wait for its change, so this row does not try what it is for");
            var expected = Said(Expected("a filter", all));
            Assert.AreEqual($"{expected}; {expected}", $"{Said(query)}; {Said(view)}");
            Assert.IsTrue(returned, "the thread waited for its change until the bound");
        });
    }

    /// <summary>
    /// The thread with the turn is held by an element it reads, so that a thread which has a context is not what it waits for: its second change is waited for, as any thread's is
    /// </summary>
    [TestMethod]
    public void AThreadWithAContextWaitsForItsChangeWhereTheThreadWithTheTurnWaitsForNoContext()
    {
        using var context = new PumpedContext();
        using var isWaited = new ManualResetEventSlim();
        WithSeams(TimeSpan.FromSeconds(15), _ => isWaited.Set(), () =>
        {
            var all = Enumerable.Range(0, 5).Select(id => new Ranked(id)).ToArray();
            using var sourceQuery = ElementObservation.Observer(true).ObserveReadOnlyList(new ObservableRangeCollection<Ranked>(all));
            using var query = Shape("a filter", sourceQuery);
            var began = false;
            Thread? background = null;
            Task? doing = null;
            all[1].Read = () =>
            {
                if (Thread.CurrentThread != background || doing is not null)
                    return;
                doing = context.Do(() =>
                {
                    all[0].Rank = 9;
                    all[2].Rank = 9;
                });
                began = isWaited.Wait(TimeSpan.FromSeconds(5));
            };
            background = new Thread(() => all[1].Rank = 20) { IsBackground = true };
            background.Start();
            Assert.IsTrue(background.Join(patience), "the thread with the turn never returned");
            Assert.IsTrue(((IAsyncResult)doing!).AsyncWaitHandle.WaitOne(patience), "the context's thread never made its changes");
            Assert.AreEqual(Said(Expected("a filter", all)), Said(query));
            Assert.IsTrue(began, "a thread with a context never waited for its change");
        });
    }

    /// <summary>
    /// The thread with the turn waits for a context, which a thread with none, or with another, cannot be what keeps from it: that thread's second change is waited for, as ever
    /// </summary>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AThreadOfNoContextOrAnotherWaitsForItsChangeAsTheThreadWithTheTurnWaitsForOne(bool hasAnother)
    {
        using var context = new PumpedContext();
        using var isWaited = new ManualResetEventSlim();
        WithSeams(TimeSpan.FromSeconds(15), _ => isWaited.Set(), () =>
        {
            var all = Enumerable.Range(0, 5).Select(id => new Ranked(id)).ToArray();
            using var sourceQuery = ElementObservation.Observer(true).ObserveReadOnlyList(new ObservableRangeCollection<Ranked>(all));
            using var query = Shape("a filter", sourceQuery);
            using var view = query.ObserveUsingSynchronizationContext(context);
            all[3].Rank = 1;
            context.IsSentTo.Reset();
            var began = false;
            Thread? background = null;
            Thread? other = null;
            var doing = context.Do(() =>
            {
                background = Start(() => all[1].Rank = 20);
                context.IsSentTo.Wait(patience);
                other = Start(() =>
                {
                    if (hasAnother)
                        SynchronizationContext.SetSynchronizationContext(new SynchronizationContext());
                    all[0].Rank = 9;
                    all[2].Rank = 9;
                });
                began = isWaited.Wait(TimeSpan.FromSeconds(5));
            });
            Assert.IsTrue(((IAsyncResult)doing).AsyncWaitHandle.WaitOne(patience), "the context's thread never returned");
            Assert.IsTrue(background!.Join(patience) && other!.Join(patience), "a thread never returned");
            var expected = Said(Expected("a filter", all));
            Assert.AreEqual($"{expected}; {expected}", $"{Said(query)}; {Said(view)}");
            Assert.IsTrue(began, "a thread which the one with the turn did not wait for never waited for its change");
        });
    }

    /// <summary>
    /// The thread with the filter's turn waits for the ordering's, the thread with which waits for the context, whose thread then changes what the filter reads, and waits for neither
    /// </summary>
    [TestMethod]
    public void AThreadWaitedForThroughTheTurnsOfTwoQueriesWaitsForNoneOfItsChanges()
    {
        using var context = new PumpedContext();
        using var isWaited = new ManualResetEventSlim();
        var waits = 0;
        WithSeams(TimeSpan.FromSeconds(3), thread =>
        {
            if (thread == context.ThreadId)
                Interlocked.Increment(ref waits);
            else
                isWaited.Set();
        }, () =>
        {
            var all = Enumerable.Range(0, 8).Select(id => new Ranked(id)).ToArray();
            using var sourceQuery = ElementObservation.Observer(true).ObserveReadOnlyList(new ObservableRangeCollection<Ranked>(all));
            using var filter = sourceQuery.ObserveWhere(ranked => ranked.Rank > 2);
            using var query = filter.ObserveOrderBy((ranked => ranked.Id, false));
            using var view = query.ObserveUsingSynchronizationContext(context);
            Thread? withOrderings = null;
            Thread? first = null;
            Thread? withFilters = null;
            var isBehind = false;
            var doing = context.Do(() =>
            {
                withOrderings = Start(() => all[4].Id = 40);
                context.IsSentTo.Wait(patience);
                first = Start(() => all[5].Id = 50);
                first.Join(patience);
                withFilters = Start(() => all[1].Rank = 20);
                isBehind = isWaited.Wait(patience);
                all[0].Rank = 9;
                all[2].Rank = 9;
            });
            Assert.IsTrue(((IAsyncResult)doing).AsyncWaitHandle.WaitOne(patience), "the context's thread never made its changes");
            Assert.IsTrue(withOrderings!.Join(patience) && first!.Join(patience) && withFilters!.Join(patience), "a thread never returned");
            Assert.IsTrue(isBehind, "the thread with the filter's turn never waited for the ordering's, so this row does not try what it is for");
            var expected = Said(all.Where(ranked => ranked.Rank > 2).OrderBy(ranked => ranked.Id));
            Assert.AreEqual($"{expected}; {expected}", $"{Said(query)}; {Said(view)}");
            Assert.AreEqual(0, waits, "how many of its changes the thread waited for");
        });
    }

    static int Queued(object query)
    {
        const BindingFlags kept = BindingFlags.Instance | BindingFlags.NonPublic;
        var built = query.GetType().GetField("query", kept)?.GetValue(query) ?? query;
        var turn = built.GetType().GetField("turn", kept)!.GetValue(built)!;
        return turn.GetType().GetField("inbox", kept)!.GetValue(turn) is ICollection inbox ? inbox.Count : 0;
    }

    /// <summary>
    /// The context's thread changes elements in every piece of work it does, asking itself for the next at once, as other threads change others without rest: every thread ends, the query and what shows it are right, and no more is queued for the turn than what the context's thread changed, which is all a thread the one with the turn waits for can add, with two changes of each other thread; a change of a rank which takes an element across the filter is queued twice, as the ordering reads the rank and also hears the filter. The bound is longer here than any thread should wait
    /// </summary>
    [TestMethod]
    [DataRow("an ordering", false, 1, 2)]
    [DataRow("an ordering", false, 3, 2)]
    [DataRow("an ordering", true, 3, 2)]
    [DataRow("a filter and an ordering", true, 3, 2)]
    [DataRow("an ordering", false, 3, 10)]
    public void BothSidesChangingWithoutRestEndWithEveryAnswerRight(string shape, bool observesElementsDirectly, int others, int changesAtOnce)
    {
        var waits = new ConcurrentBag<int>();
        WithSeams(patience, waits.Add, () =>
        {
            using var context = new PumpedContext();
            var all = Enumerable.Range(0, 16).Select(id => new Ranked(id)).ToArray();
            var source = new ObservableRangeCollection<Ranked>(all);
            using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
            using var query = Shape(shape, sourceQuery);
            using var view = query.ObserveUsingSynchronizationContext(context);
            var began = Environment.TickCount64;
            var most = 0;
            var isDone = false;
            var changes = 0L;
            using var ended = new ManualResetEventSlim();
            var turn = 0;
            void work()
            {
                for (var i = 0; i < changesAtOnce; ++i)
                    all[i % 4].Rank = (turn * 7 + i) % 19;
                most = Math.Max(most, Queued(query));
                if (++turn < 1000)
                    context.Post(_ => work(), null);
                else
                    ended.Set();
            }
            var threads = Enumerable.Range(0, others).Select(other => Start(() =>
            {
                for (var i = 0; !Volatile.Read(ref isDone); ++i)
                {
                    all[4 + other * 4 + i % 4].Rank = (i * 5 + other) % 23;
                    Interlocked.Increment(ref changes);
                }
            })).ToArray();
            context.Post(_ => work(), null);
            var hasEnded = ended.Wait(TimeSpan.FromSeconds(30));
            Volatile.Write(ref isDone, true);
            var joined = threads.All(thread => thread.Join(TimeSpan.FromSeconds(60)));
            TestContext.WriteLine($"PLAY {shape} {observesElementsDirectly} others={others} at once={changesAtOnce}: turns {turn}, others' changes {Interlocked.Read(ref changes)}, most queued {most}, waits {waits.Count(thread => thread == context.ThreadId)} on the context of {waits.Count}, {Environment.TickCount64 - began} ms");
            Assert.IsTrue(hasEnded, "the context's thread never made its last change");
            Assert.IsTrue(joined, "a thread changing elements never returned");
            var expected = Said(Expected(shape, source));
            Assert.AreEqual($"{expected}; {expected}", $"{Said(query)}; {Said(view)}");
            Assert.IsTrue(most <= turn * changesAtOnce * (shape == "a filter and an ordering" ? 2 : 1) + others * 2, $"{most} changes were queued at once");
        });
    }

    /// <summary>
    /// A context which runs what it is sent on the thread which sends it, as one of the framework's own does, once it has done something there
    /// </summary>
    sealed class InPlaceContext(Action before) :
        SynchronizationContext
    {
        public override void Post(SendOrPostCallback d, object? state) =>
            d(state);

        public override void Send(SendOrPostCallback d, object? state)
        {
            before();
            d(state);
        }
    }

    /// <summary>
    /// A thread with a context delivers a change on itself, and another then has the turn and is kept: by a handler, its delivery having arrived on itself, though the first thread's current context is the one the query is shown through; or on its way to deliver, by the context or by the lock a callback takes, though the first thread was the last to deliver. It is waiting for no thread which hands it changes, so that the first thread returns from one change and waits for the next, as ever
    /// </summary>
    [TestMethod]
    [DataRow("a handler", false)]
    [DataRow("a handler", true)]
    [DataRow("a context", false)]
    [DataRow("a context", true)]
    [DataRow("a lock", false)]
    [DataRow("a lock", true)]
    public void AThreadWhichDeliversAChangeOnItselfWaitsForNoOther(string keeper, bool observesElementsDirectly)
    {
        const int changes = 20;
        using var hasDelivered = new ManualResetEventSlim();
        using var isKept = new ManualResetEventSlim();
        using var hasWaitedOrEnded = new ManualResetEventSlim();
        Thread? handing = null;
        Thread? kept = null;
        var made = 0;
        var madeAsItWaited = -1;
        WithSeams(TimeSpan.FromSeconds(60), thread =>
        {
            if (thread != handing!.ManagedThreadId || hasWaitedOrEnded.IsSet)
                return;
            madeAsItWaited = made;
            hasWaitedOrEnded.Set();
        }, () =>
        {
            void keep(string by)
            {
                if (by != keeper || Thread.CurrentThread != kept || isKept.IsSet)
                    return;
                isKept.Set();
                if (keeper != "a lock")
                    hasWaitedOrEnded.Wait(patience);
            }
            var context = new InPlaceContext(() => keep("a context"));
            var access = new object();
            var all = Enumerable.Range(0, 8).Select(id => new Ranked(id)).ToArray();
            using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(new ObservableRangeCollection<Ranked>(all));
            using var query = Shape("an ordering", sourceQuery);
            using var view = keeper != "a lock" ? query.ObserveUsingSynchronizationContext(context) : query.ObserveUsingSynchronizationCallback(access, (_, access, act, _) =>
            {
                keep("a lock");
                lock (access)
                    act();
            });
            view.CollectionChanged += (_, _) => keep("a handler");
            handing = new Thread(() =>
            {
                SynchronizationContext.SetSynchronizationContext(keeper == "a handler" ? context : new SynchronizationContext());
                all[0].Rank = 30;
                hasDelivered.Set();
                isKept.Wait(patience);
                for (var i = 0; i < changes; ++i)
                {
                    all[1 + i % 3].Rank = 31 + i;
                    ++made;
                }
                hasWaitedOrEnded.Set();
            }) { IsBackground = true };
            kept = new Thread(() => all[4].Rank = 60) { IsBackground = true };
            handing.Start();
            Assert.IsTrue(hasDelivered.Wait(patience), "the first change never returned");
            lock (access)
            {
                kept.Start();
                Assert.IsTrue(isKept.Wait(patience), "the thread with the turn was never kept, so this row does not try what it is for");
                hasWaitedOrEnded.Wait(patience);
            }
            Assert.IsTrue(handing.Join(patience) && kept.Join(patience), "a thread never returned");
            var expected = Said(Expected("an ordering", all));
            Assert.AreEqual($"{expected}; {expected}", $"{Said(query)}; {Said(view)}");
            Assert.AreEqual(1, madeAsItWaited, "how many changes the thread had returned from as it first waited for one, or -1 where it never did");
        });
    }

    /// <summary>
    /// What a thread hashes as it seeks it among the keys of a dictionary
    /// </summary>
    sealed class Sought(Action hashed)
    {
        public override bool Equals(object? obj) =>
            false;

        public override int GetHashCode()
        {
            hashed();
            return 0;
        }
    }

    /// <summary>
    /// The thread with the turn is kept by a handler of a fault it delivered on itself, or by a key it seeks in a read which arrived on itself: a thread whose current context is the one the query is shown through returns from one change and waits for the next, as ever
    /// </summary>
    [TestMethod]
    [DataRow("a collection's fault", false)]
    [DataRow("a collection's fault", true)]
    [DataRow("a fault through a callback", false)]
    [DataRow("a fault through a callback", true)]
    [DataRow("a dictionary's fault", false)]
    [DataRow("a dictionary's fault", true)]
    [DataRow("a read", false)]
    [DataRow("a read", true)]
    public void AThreadToWhichAFaultOrAReadArrivesFromItselfWaitsForNoOther(string arriving, bool observesElementsDirectly)
    {
        const int changes = 20;
        using var isKept = new ManualResetEventSlim();
        using var hasWaitedOrEnded = new ManualResetEventSlim();
        Thread? handing = null;
        Thread? kept = null;
        var made = 0;
        var madeAsItWaited = -1;
        WithSeams(TimeSpan.FromSeconds(60), thread =>
        {
            if (thread != handing!.ManagedThreadId || hasWaitedOrEnded.IsSet)
                return;
            madeAsItWaited = made;
            hasWaitedOrEnded.Set();
        }, () =>
        {
            void keep()
            {
                if (Thread.CurrentThread != kept || isKept.IsSet)
                    return;
                isKept.Set();
                hasWaitedOrEnded.Wait(patience);
            }
            void keepAtAFault(object? sender, PropertyChangedEventArgs e)
            {
                if (arriving != "a read" && e.PropertyName == nameof(IObservableCollectionQuery<Ranked>.OperationFault))
                    keep();
            }
            var context = new InPlaceContext(() => { });
            var all = Enumerable.Range(0, 8).Select(id => new Ranked(id)).ToArray();
            using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(new ObservableRangeCollection<Ranked>(all));
            using var query = Shape("an ordering", sourceQuery);
            using var dictionary = query.ObserveToDictionary(ranked => (object)ranked.Id);
            using var shownDictionary = dictionary.ObserveUsingSynchronizationContext(context);
            using var view = arriving == "a fault through a callback" ? query.ObserveUsingSynchronizationCallback(context, (_, _, act, _) => act()) : query.ObserveUsingSynchronizationContext(context);
            if (arriving == "a dictionary's fault")
                shownDictionary.PropertyChanged += keepAtAFault;
            else
                view.PropertyChanged += keepAtAFault;
            query.CollectionChanged += (_, _) =>
            {
                if (arriving == "a read" && Thread.CurrentThread == kept)
                    shownDictionary.ContainsKey(new Sought(keep));
            };
            handing = new Thread(() =>
            {
                SynchronizationContext.SetSynchronizationContext(context);
                isKept.Wait(patience);
                for (var i = 0; i < changes; ++i)
                {
                    all[1 + i % 3].Rank = 31 + i;
                    ++made;
                }
                hasWaitedOrEnded.Set();
            }) { IsBackground = true };
            kept = new Thread(() =>
            {
                if (arriving != "a read")
                    all[4].Read = () => throw new InvalidOperationException("this rank cannot be read");
                all[4].Rank = 60;
            }) { IsBackground = true };
            handing.Start();
            kept.Start();
            Assert.IsTrue(handing.Join(patience) && kept.Join(patience), "a thread never returned");
            Assert.IsTrue(isKept.IsSet, "the thread with the turn was never kept, so this row does not try what it is for");
            all[4].Read = null;
            all[4].Rank = 61;
            var expected = Said(Expected("an ordering", all));
            Assert.AreEqual($"{expected}; {expected}; 8", $"{Said(query)}; {Said(view)}; {shownDictionary.Count}");
            Assert.AreEqual(1, madeAsItWaited, "how many changes the thread had returned from as it first waited for one, or -1 where it never did");
        });
    }
}
