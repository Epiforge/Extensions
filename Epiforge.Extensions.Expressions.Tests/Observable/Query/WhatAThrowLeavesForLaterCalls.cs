namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// What an exception the consumer's code throws once, or something it does from inside its own event accessor, leaves behind for the calls into the library which follow
/// </summary>
[TestClass]
[DoNotParallelize]
public class WhatAThrowLeavesForLaterCalls
{
    static readonly TimeSpan patience = TimeSpan.FromSeconds(10);

    sealed class Ranked(int rank) :
        INotifyPropertyChanged
    {
        PropertyChangedEventHandler? handlers;
        int rank = rank;

        public bool Flag { get; set; }

        public int Handlers =>
            handlers?.GetInvocationList().Length ?? 0;

        /// <summary>
        /// What an accessor does the next time it is called, by when: before a handler is added, once it is, before one is removed and once it is
        /// </summary>
        public (string When, Action Do)? Within { get; set; }

        public Ranked? Next { get; set; }

        public int Rank
        {
            get => rank;
            set
            {
                rank = value;
                Raise(nameof(Rank));
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged
        {
            add
            {
                Reach("before adding");
                handlers += value;
                Reach("once added");
            }
            remove
            {
                Reach("before removing");
                handlers -= value;
                Reach("once removed");
            }
        }

        public void Raise(string propertyName) =>
            handlers?.Invoke(this, new(propertyName));

        void Reach(string when)
        {
            if (Within is not { } within || within.When != when)
                return;
            Within = null;
            within.Do();
        }
    }

    sealed class Refusing :
        INotifyCollectionChanged
    {
        public int Rank =>
            1;

        public event NotifyCollectionChangedEventHandler? CollectionChanged
        {
            add => throw new InvalidOperationException("refused to add");
            remove { }
        }
    }

    sealed class Hop(object access)
    {
        public int Calls;
        public bool IsThrowing;

        public void Run(IEnumerable collection, object? context, Action accessMethod, bool writeAccess)
        {
            Interlocked.Increment(ref Calls);
            if (IsThrowing)
            {
                IsThrowing = false;
                throw new InvalidOperationException("the callback threw");
            }
            using var done = new ManualResetEventSlim();
            ThreadPool.UnsafeQueueUserWorkItem(_ =>
            {
                lock (access)
                    accessMethod();
                done.Set();
            }, null);
            Assert.IsTrue(done.Wait(patience + patience), "the callback waited for its thread longer than its reader was given");
        }
    }

    static bool OnItsOwnThread(Action act)
    {
        Exception? thrown = null;
        var thread = new Thread(() =>
        {
            try
            {
                act();
            }
            catch (Exception ex)
            {
                thrown = ex;
            }
        }) { IsBackground = true };
        thread.Start();
        var isDone = thread.Join(patience);
        Assert.IsNull(thrown, $"{thrown}");
        return isDone;
    }

    static CollectionObserver Observer(ConcurrentQueue<string> reports, string way = "directly")
    {
        var expressionObserver = new ExpressionObserver(new ExpressionObserverOptions
        {
            ObservesElementsDirectly = way == "directly",
            UseObservationAcceleration = way != "on the graph"
        });
        void hear(object? sender, ObserverUnhandledExceptionEventArgs e)
        {
            e.Handled = true;
            reports.Enqueue($"{e.Kind}: {e.Exception.Message}");
        }
        expressionObserver.UnhandledException += hear;
        var observer = new CollectionObserver(expressionObserver);
        observer.UnhandledException += hear;
        return observer;
    }

    static readonly string[] ways = ["accelerated", "directly", "on the graph"];

    static INotifyCollectionChanged Make(string kind, IObservableCollectionQuery<Ranked> root) =>
        kind switch
        {
            "Select" => root.ObserveSelect(element => element.Rank),
            "Where" => root.ObserveWhere(element => element.Rank > 0),
            _ => root.ObserveOrderBy(element => element.Rank)
        };

    static int[] Ranks(object query) =>
        [.. ((IEnumerable)query).Cast<object>().Select(each => each is Ranked element ? element.Rank : (int)each)];

    /// <summary>
    /// Where the callback threw as a change was delivered, any other use of the library by a thread holding the lock the callback has its own thread take returns, calling the callback not at all, and the source's next change delivers both
    /// </summary>
    [TestMethod]
    [DataRow("read the query's count")]
    [DataRow("read the query's elements")]
    [DataRow("read the query's fault")]
    [DataRow("read its source")]
    [DataRow("read another query")]
    [DataRow("read an observation")]
    [DataRow("make a query over its source")]
    [DataRow("make a query over another collection")]
    [DataRow("make an observation")]
    [DataRow("add a handler to the query")]
    [DataRow("remove a handler from the query")]
    [DataRow("add a handler to another query")]
    [DataRow("remove a handler from another query")]
    [DataRow("add a handler to an observation")]
    [DataRow("remove a handler from an observation")]
    [DataRow("dispose of another query")]
    [DataRow("dispose of an observation")]
    [DataRow("change another collection")]
    [DataRow("change another collection's element")]
    public void ADeliveryTheCallbackRefusedIsMadeByTheSourcesNextChangeRatherThanByAnyOtherUse(string use)
    {
        var reports = new ConcurrentQueue<string>();
        var observer = Observer(reports);
        var source = new ObservableRangeCollection<Ranked>([new(1), new(2), new(3)]);
        var watched = new Ranked(7);
        using var root = observer.ObserveReadOnlyList(source);
        using var ranks = root.ObserveSelect(element => element.Rank);
        using var sum = root.ObserveSum(element => element.Rank);
        using var observation = observer.ExpressionObserver.Observe(() => watched.Rank);
        var other = new ObservableRangeCollection<Ranked>([watched]);
        using var otherRoot = observer.ObserveReadOnlyList(other);
        using var otherRanks = otherRoot.ObserveSelect(element => element.Rank);
        using var disposed = otherRoot.ObserveSelect(element => element.Rank + 1);
        var disposedObservation = observer.ExpressionObserver.Observe(() => watched.Rank + 2);
        IDisposable? made = null;
        void changed(object? sender, NotifyCollectionChangedEventArgs e)
        {
        }
        void told(object? sender, PropertyChangedEventArgs e)
        {
        }
        var access = new object();
        var hop = new Hop(access);
        using var query = ranks.ObserveUsingSynchronizationCallback(access, hop.Run);
        query.CollectionChanged += changed;
        otherRanks.CollectionChanged += changed;
        observation.PropertyChanged += told;
        hop.IsThrowing = true;
        Assert.IsTrue(OnItsOwnThread(() => source.Add(new(4))), "the change never ended");
        Assert.AreEqual($"{ObserverFaultKind.ConsumerSynchronization}: the callback threw", string.Join(" ##### ", reports));
        var calls = Volatile.Read(ref hop.Calls);
        Assert.AreEqual(1, calls);
        string? contents = null;
        Assert.IsTrue(OnItsOwnThread(() =>
        {
            lock (access)
            {
                switch (use)
                {
                    case "read the query's count":
                        _ = query.Count;
                        break;
                    case "read the query's elements":
                        _ = query.Sum();
                        break;
                    case "read the query's fault":
                        _ = query.OperationFault;
                        break;
                    case "read its source":
                        _ = ranks.Count;
                        break;
                    case "read another query":
                        _ = sum.Evaluation.Result;
                        break;
                    case "read an observation":
                        _ = observation.Evaluation.Result;
                        break;
                    case "make a query over its source":
                        made = ranks.ObserveWhere(rank => rank > 1);
                        break;
                    case "make a query over another collection":
                        made = otherRoot.ObserveWhere(element => element.Rank > 1);
                        break;
                    case "make an observation":
                        made = observer.ExpressionObserver.Observe(() => watched.Rank + 3);
                        break;
                    case "add a handler to the query":
                        query.CollectionChanged += changed;
                        break;
                    case "remove a handler from the query":
                        query.CollectionChanged -= changed;
                        break;
                    case "add a handler to another query":
                        otherRanks.CollectionChanged += changed;
                        break;
                    case "remove a handler from another query":
                        otherRanks.CollectionChanged -= changed;
                        break;
                    case "add a handler to an observation":
                        observation.PropertyChanged += told;
                        break;
                    case "remove a handler from an observation":
                        observation.PropertyChanged -= told;
                        break;
                    case "dispose of another query":
                        disposed.Dispose();
                        break;
                    case "dispose of an observation":
                        disposedObservation.Dispose();
                        break;
                    case "change another collection":
                        other.Add(new(8));
                        break;
                    case "change another collection's element":
                        watched.Rank = 8;
                        break;
                    default:
                        Assert.Fail(use);
                        break;
                }
                contents = string.Join(",", query);
            }
        }), "the use never ended");
        Assert.AreEqual(calls, Volatile.Read(ref hop.Calls), "the use called the callback");
        made?.Dispose();
        Assert.AreEqual("1,2,3", contents);
        Assert.IsTrue(OnItsOwnThread(() => source.Add(new(5))), "the next change never ended");
        lock (access)
            Assert.AreEqual("1,2,3,4,5", string.Join(",", query));
        Assert.AreEqual(1, reports.Count, string.Join(" ##### ", reports));
    }

    static IEnumerable<object[]> AccessorRows =>
        from kind in new[] { "Select", "Where", "OrderBy" }
        from way in ways
        from when in new[] { "before adding", "once added", "before removing", "once removed" }
        from putsBack in new[] { false, true }
        select new object[] { kind, way, when, putsBack };

    /// <summary>
    /// An element taken out of its source, or put back into it, from inside its own event accessor as the query adds or removes a handler, is heard once where it is kept and not at all where it is not
    /// </summary>
    [TestMethod]
    [DynamicData(nameof(AccessorRows))]
    public void AnElementMovedWithinItsOwnAccessorIsHeardOnlyWhereItIsKept(string kind, string way, string when, bool putsBack)
    {
        var reports = new ConcurrentQueue<string>();
        var element = new Ranked(2);
        var elements = new ObservableRangeCollection<Ranked>([new(1)]);
        using var root = Observer(reports, way).ObserveReadOnlyList(elements);
        var query = Make(kind, root);
        var leaves = when is "before removing" or "once removed";
        if (leaves)
            elements.Add(element);
        var hasMoved = false;
        element.Within = (when, () =>
        {
            hasMoved = true;
            if (!leaves)
                elements.Remove(element);
            if (putsBack)
                elements.Add(element);
        });
        if (leaves)
            elements.Remove(element);
        else
            elements.Add(element);
        Assert.IsTrue(hasMoved);
        Assert.AreEqual(putsBack, elements.Contains(element));
        Assert.AreEqual(0, reports.Count, string.Join(" ##### ", reports));
        element.Rank = 77;
        elements.Add(new(3));
        CollectionAssert.AreEquivalent(elements.Select(each => each.Rank).ToArray(), Ranks(query));
        Assert.AreEqual(putsBack ? 1 : 0, element.Handlers);
        ((IDisposable)query).Dispose();
        Assert.AreEqual(0, element.Handlers, "a handler was left");
    }

    static IEnumerable<object[]> RefusedRows =>
        from kind in new[] { "Select", "Where", "OrderBy" }
        from way in ways
        from when in new[] { "before adding", "once added" }
        from putsBack in new[] { false, true }
        select new object[] { kind, way, when, putsBack };

    /// <summary>
    /// An element whose accessor threw as a handler was added to it, taken out and put back by a handler of the query told of its arrival, is heard as often as its accessor kept a handler, the throw being reported, and is held rightly
    /// </summary>
    [TestMethod]
    [DynamicData(nameof(RefusedRows))]
    public void AnElementWhichRefusedItsHandlerIsHeardOnceItIsPutBack(string kind, string way, string when, bool putsBack)
    {
        var reports = new ConcurrentQueue<string>();
        var element = new Ranked(2);
        var elements = new ObservableRangeCollection<Ranked>([new(1)]);
        using var root = Observer(reports, way).ObserveReadOnlyList(elements);
        var query = Make(kind, root);
        var hasAnnounced = false;
        query.CollectionChanged += (_, _) =>
        {
            if (hasAnnounced)
                return;
            hasAnnounced = true;
            elements.Remove(element);
            if (putsBack)
                elements.Add(element);
        };
        element.Within = (when, () => throw new InvalidOperationException("the accessor threw"));
        elements.Add(element);
        Assert.IsTrue(hasAnnounced);
        Assert.AreEqual($"{ObserverFaultKind.EventAccessor}: the accessor threw", string.Join(" ##### ", reports));
        var kept = when == "once added" ? 1 : 0;
        Assert.AreEqual(kept + (putsBack ? 1 : 0), element.Handlers);
        element.Rank = 77;
        elements.Add(new(3));
        CollectionAssert.AreEquivalent(elements.Select(each => each.Rank).ToArray(), Ranks(query));
        ((IDisposable)query).Dispose();
        Assert.AreEqual(kept, element.Handlers, "a handler was left");
    }

    /// <summary>
    /// An observation disposed of from inside the accessor of what it has come to read leaves no handler on it
    /// </summary>
    [TestMethod]
    [DataRow("accelerated", "before adding")]
    [DataRow("accelerated", "once added")]
    public void AnObservationDisposedOfWithinAnAccessorItCallsLeavesNoHandler(string way, string when)
    {
        var reports = new ConcurrentQueue<string>();
        var next = new Ranked(2);
        var element = new Ranked(1) { Next = new(3) };
        var observation = Observer(reports, way).ExpressionObserver.Observe<Ranked, int>(ranked => ranked.Next!.Rank, element);
        var isDisposed = false;
        next.Within = (when, () =>
        {
            isDisposed = true;
            observation.Dispose();
        });
        element.Next = next;
        element.Raise(nameof(Ranked.Next));
        Assert.IsTrue(isDisposed);
        Assert.AreEqual(0, reports.Count, string.Join(" ##### ", reports));
        Assert.AreEqual(0, next.Handlers + element.Handlers);
    }

    /// <summary>
    /// What a constant in an arm not taken throws as a handler is added to it leaves the call which made the observation where that adds it, nothing being left heard, and is the observation's fault as the arm is taken where that does
    /// </summary>
    [TestMethod]
    [DataRow("accelerated")]
    [DataRow("on the graph")]
    public void AConstantInAnArmNotTakenWhichRefusesItsHandlerIsThrownOrShown(string way)
    {
        var reports = new ConcurrentQueue<string>();
        var parameter = Expression.Parameter(typeof(Ranked));
        var lambda = Expression.Lambda<Func<Ranked, int>>(Expression.Condition(Expression.Property(parameter, nameof(Ranked.Flag)), Expression.Property(Expression.Constant(new Refusing()), nameof(Refusing.Rank)), Expression.Property(parameter, nameof(Ranked.Rank))), parameter);
        var element = new Ranked(5);
        var observer = Observer(reports, way).ExpressionObserver;
        if (way == "on the graph")
        {
            Assert.AreEqual("refused to add", Assert.ThrowsExactly<InvalidOperationException>(() => observer.Observe(lambda, element)).Message);
            Assert.AreEqual(0, element.Handlers, "a handler was left");
            Assert.AreEqual(0, reports.Count, string.Join(" ##### ", reports));
            return;
        }
        var observation = observer.Observe(lambda, element);
        Assert.AreEqual(5, observation.Evaluation.Result);
        element.Flag = true;
        element.Raise(nameof(Ranked.Flag));
        Assert.AreEqual("refused to add", observation.Evaluation.Fault?.Message);
        Assert.AreEqual(0, reports.Count, string.Join(" ##### ", reports));
        observation.Dispose();
        Assert.AreEqual(0, element.Handlers, "a handler was left");
    }

    sealed class Announced :
        List<int>,
        INotifyCollectionChanged
    {
        public event NotifyCollectionChangedEventHandler? CollectionChanged;

        public void Announce(NotifyCollectionChangedEventArgs e) =>
            CollectionChanged?.Invoke(this, e);
    }

    sealed class Unreadable(int item) :
        ArrayList(new[] { item })
    {
        int reads;

        public override object? this[int index]
        {
            get => ++reads == 1 ? throw new InvalidOperationException("unreadable") : base[index];
            set => base[index] = value;
        }

        public override IEnumerator GetEnumerator() =>
            ++reads == 1 ? throw new InvalidOperationException("unreadable") : base.GetEnumerator();

        public override void CopyTo(int index, Array array, int arrayIndex, int count)
        {
            if (++reads == 1)
                throw new InvalidOperationException("unreadable");
            base.CopyTo(index, array, arrayIndex, count);
        }
    }

    /// <summary>
    /// What an announcement throws as an observer reads what it names leaves the source's own change, as what any handler of the source's throws does, and the source's next reset is taken by each of its observers
    /// </summary>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AnAnnouncementWhichThrowsAsItIsReadLeavesTheChangeAndHarmsNoLaterOne(bool isSequence)
    {
        var reports = new ConcurrentQueue<string>();
        var source = new Announced { 1, 2 };
        IObservableCollectionQuery<int> observe() =>
            isSequence ? Observer(reports).ObserveEnumerable(source) : Observer(reports).ObserveReadOnlyList(source);
        using var first = observe();
        using var second = observe();
        source.Add(3);
        Exception? thrown = null;
        try
        {
            source.Announce(new(NotifyCollectionChangedAction.Add, new Unreadable(3), 2));
        }
        catch (InvalidOperationException ex)
        {
            thrown = ex;
        }
        Assert.AreEqual("unreadable", thrown?.Message);
        source.Add(4);
        source.Announce(new(NotifyCollectionChangedAction.Reset));
        CollectionAssert.AreEqual(source, first.ToArray());
        CollectionAssert.AreEqual(source, second.ToArray());
        Assert.AreEqual(0, reports.Count, string.Join(" ##### ", reports));
    }
}
