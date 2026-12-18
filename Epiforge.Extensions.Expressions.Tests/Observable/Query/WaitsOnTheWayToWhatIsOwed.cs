namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

using static MadeValuesHeldOutOfSight;

/// <summary>
/// No wait a thread makes between hearing a change and recording it as owed, or between taking what is owed and having done it, loses the change where an interrupt ends the wait
/// </summary>
[TestClass]
[DoNotParallelize]
public class WaitsOnTheWayToWhatIsOwed
{
    const BindingFlags hidden = BindingFlags.Instance | BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;

    static readonly string[] modes = ["direct", "accelerated", "graph"];

    static object Hidden(object of, string name)
    {
        for (var type = of as Type ?? of.GetType(); type is not null; type = type.BaseType)
        {
            if (type.GetField(name, hidden) is { } field)
                return field.GetValue(field.IsStatic ? null : of)!;
            if (type.GetProperty(name, hidden) is { } property)
                return property.GetValue(of)!;
        }
        throw new MissingMemberException(name);
    }

    static Type Library(string name) =>
        typeof(ExpressionObserver).Assembly.GetType($"Epiforge.Extensions.Expressions.Observable.{name}", true)!;

    static CollectionObserver Observer(string mode)
    {
        var observer = new CollectionObserver(new ExpressionObserver(new ExpressionObserverOptions { ObservesElementsDirectly = mode == "direct", UseObservationAcceleration = mode != "graph" }));
        observer.UnhandledException += (_, e) => e.Handled = true;
        ((ExpressionObserver)observer.ExpressionObserver).UnhandledException += (_, e) => e.Handled = true;
        return observer;
    }

    /// <summary>
    /// An element which announces each change once, so that nothing it says later makes up for a change which was lost
    /// </summary>
    public sealed class Part(int size) :
        INotifyPropertyChanged
    {
        int size = size;

        internal PropertyChangedEventHandler? Heard =>
            PropertyChanged;

        internal bool IsHeard =>
            PropertyChanged is not null;

        public Action? Reading { get; set; }

        public int Size
        {
            get
            {
                Reading?.Invoke();
                return Volatile.Read(ref size);
            }
            set
            {
                Volatile.Write(ref size, value);
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Size)));
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged;
    }

    static void InterruptOnce(Part part)
    {
        var isArmed = 1;
        part.Reading = () =>
        {
            if (Interlocked.Exchange(ref isArmed, 0) == 0)
                return;
            Thread.CurrentThread.Interrupt();
            Thread.Sleep(Timeout.Infinite);
        };
    }

    static void Meeting(Action action)
    {
        try
        {
            action();
            Thread.Sleep(1);
        }
        catch (ThreadInterruptedException)
        {
        }
    }

    /// <summary>
    /// Has a thread do something which waits for a lock this one holds, interrupts it each time it waits, and lets go of the lock
    /// </summary>
    static void InterruptedWaitingFor(object held, Action action)
    {
        Action? joined = null;
        Thread? thread = null;
        Held(held, () =>
        {
            joined = Begun(() =>
            {
                Volatile.Write(ref thread, Thread.CurrentThread);
                Meeting(action);
            });
            Assert.IsTrue(SpinWait.SpinUntil(() => Volatile.Read(ref thread) is not null, 10000), "the thread never began");
            InterruptAsItWaits(thread!);
        });
        joined!();
    }

    /// <summary>
    /// Has a thread already running go on to wait for a lock this one holds, interrupts it each time it waits, and lets go of the lock
    /// </summary>
    static void InterruptedWaitingFor(object held, Thread thread, Action goOn) =>
        Held(held, () =>
        {
            goOn();
            InterruptAsItWaits(thread);
        });

    static void InterruptAsItWaits(Thread thread)
    {
        Assert.IsTrue(SpinWait.SpinUntil(() => (thread.ThreadState & System.Threading.ThreadState.WaitSleepJoin) != 0, 10000), "the thread never waited");
        for (var i = 0; i < 4; ++i)
        {
            Thread.Sleep(30);
            thread.Interrupt();
        }
        Thread.Sleep(30);
    }

    static void Held(object held, Action action)
    {
#if NET9_0_OR_GREATER
        if (held is Lock heldLock)
        {
            using (heldLock.EnterScope())
                action();
            return;
        }
#endif
        lock (held)
            action();
    }

    static IEnumerable<object[]> Sites =>
        from mode in modes from site in new[] { "the account of the interrupt", "what engines owe, as it is recorded", "what engines owe, as a read takes it", "what engines owe, as a change takes it", "what engines owe, as a build takes it" } select new object[] { mode, site };

    [TestMethod]
    [DynamicData(nameof(Sites))]
    public void ASecondInterruptLosesNoChangeOfAnElement(string mode, string site)
    {
        var part = new Part(1);
        var other = new Part(2);
        var source = new ObservableRangeCollection<Part>([part, other]);
        var observer = Observer(mode);
        var query = observer.ObserveReadOnlyList(source).ObserveSelect(each => each.Size).ObserveSelect(size => size);
        var owing = Hidden(Library("OwedWork"), "owing");
        void change() => part.Size = 5;
        InterruptOnce(part);
        switch (site)
        {
            case "the account of the interrupt":
                InterruptedWaitingFor(Hidden(Hidden(Library("OwedInterrupts"), "accounted"), "_lock"), change);
                break;
            case "what engines owe, as it is recorded":
                InterruptedWaitingFor(owing, change);
                break;
            default:
                Begun(() => Meeting(change))();
                InterruptedWaitingFor(owing, site switch
                {
                    "what engines owe, as a read takes it" => () => _ = query[0],
                    "what engines owe, as a change takes it" => () => other.Size = 3,
                    _ => () => observer.ObserveReadOnlyList(source).ObserveSelect(each => each.Size + 1)
                });
                break;
        }
        Assert.AreEqual($"5,{other.Size}", string.Join(",", query));
        InterruptOnce(part);
        Begun(() => Meeting(() => part.Size = 6))();
        Assert.AreEqual($"6,{other.Size}", string.Join(",", query), "a change interrupted later");
    }

    /// <summary>
    /// An element which an interrupt keeps once from taking a handler
    /// </summary>
    sealed class Refusing :
        INotifyPropertyChanged
    {
        PropertyChangedEventHandler? handlers;
        int refusals = 1;
        int value;

        public int Value
        {
            get => Volatile.Read(ref value);
            set
            {
                Volatile.Write(ref this.value, value);
                handlers?.Invoke(this, new PropertyChangedEventArgs(nameof(Value)));
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged
        {
            add
            {
                if (Interlocked.Exchange(ref refusals, 0) != 0)
                {
                    Thread.CurrentThread.Interrupt();
                    Thread.Sleep(Timeout.Infinite);
                }
                handlers += value;
            }
            remove => handlers -= value;
        }
    }

    static IEnumerable<object[]> Registries =>
        from mode in new[] { "accelerated", "graph" } select new object[] { mode };

    static object RegistryAccess(CollectionObserver observer, string mode)
    {
        var engine = Hidden(observer.ExpressionObserver, "Engine");
        return mode is "graph" ? Hidden(Hidden(engine, "SourceNotifications"), "ownersAccess") : Hidden(Hidden(engine, "DirectSubscriptions"), "registrationsAccess");
    }

    /// <summary>
    /// The thread which takes the giving of a handler again, an interrupt having ended it, is itself interrupted as it waits for the registry's lock
    /// </summary>
    [TestMethod]
    [DynamicData(nameof(Registries))]
    public void AnInterruptOfWhatIsBeingDoneAgainHasItDoneAgain(string mode)
    {
        var observer = Observer(mode);
        var source = new Refusing();
        IObservableExpression<Refusing, int>? observation = null;
        Begun(() => Meeting(() => observation = observer.ExpressionObserver.Observe(each => each.Value, source)))();
        InterruptedWaitingFor(RegistryAccess(observer, mode), () => _ = observation!.Evaluation);
        _ = observation!.Evaluation;
        source.Value = 5;
        Assert.AreEqual(5, observation.Evaluation.Result);
    }

    /// <summary>
    /// An operand reached for the first time has the evaluation interrupted as it is read, and then again as the observation waits to listen to it
    /// </summary>
    [TestMethod]
    [DynamicData(nameof(Registries))]
    public void AnInterruptAsWhatWasReachedIsAttachedToLosesNoChange(string mode)
    {
        var observer = Observer(mode);
        var pair = new Pair(new(0), new(1));
        var observation = observer.ExpressionObserver.Observe(each => each.First.Size > 0 && each.Second.Size > 0, pair);
        Assert.IsFalse(observation.Evaluation.Result);
        InterruptOnce(pair.Second);
        InterruptedWaitingFor(RegistryAccess(observer, mode), () => pair.First.Size = 1);
        pair.Second.Reading = null;
        Assert.IsTrue(observation.Evaluation.Result, $"{observation.Evaluation.Fault}");
        pair.Second.Size = 0;
        Assert.IsFalse(observation.Evaluation.Result);
    }

    /// <summary>
    /// Building an observation either ends with the interrupt, leaving no handler behind, or yields one which hears
    /// </summary>
    [TestMethod]
    [DynamicData(nameof(Registries))]
    public void AnInterruptAsAnObservationIsBuiltLeavesNoneWhichHearsNothing(string mode)
    {
        var observer = Observer(mode);
        var part = new Part(1);
        IObservableExpression<Part, int>? observation = null;
        InterruptedWaitingFor(RegistryAccess(observer, mode), () => observation = observer.ExpressionObserver.Observe(each => each.Size, part));
        if (observation is null)
        {
            Assert.IsFalse(part.IsHeard, "a handler was left");
            return;
        }
        part.Size = 7;
        Assert.AreEqual(7, observation.Evaluation.Result, $"{observation.Evaluation.Fault}");
    }

    public sealed class Holder(Part? held) :
        INotifyPropertyChanged
    {
        Part? held = held;

        public Part? Held
        {
            get => Volatile.Read(ref held);
            set
            {
                Volatile.Write(ref held, value);
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Held)));
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged;
    }

    /// <summary>
    /// What a link leads to is replaced, and the thread is interrupted as it waits to listen to what it leads to now, or to listen no longer to what it led to; the observation hears the one it leads to afterward, the first again where it is put back
    /// </summary>
    [TestMethod]
    [DynamicData(nameof(Links))]
    public void AnInterruptAsALinkIsFollowedLosesNoChange(string mode, bool isPutBack)
    {
        var observer = Observer(mode);
        var (one, other) = (new Part(1), new Part(2));
        var holder = new Holder(one);
        var observation = observer.ExpressionObserver.Observe(each => each.Held!.Size, holder);
        Assert.AreEqual(1, observation.Evaluation.Result);
        InterruptedWaitingFor(RegistryAccess(observer, mode), () => holder.Held = other);
        if (isPutBack)
            holder.Held = one;
        else
            Assert.AreEqual(2, observation.Evaluation.Result, $"{observation.Evaluation.Fault}");
        var followed = isPutBack ? one : other;
        followed.Size = 7;
        Assert.AreEqual(7, observation.Evaluation.Result, $"{observation.Evaluation.Fault}");
        observation.Dispose();
        Assert.IsFalse(one.IsHeard || other.IsHeard, "a handler was left");
    }

    /// <summary>
    /// The same of what is indexed, where what the index is of is replaced
    /// </summary>
    [TestMethod]
    [DynamicData(nameof(Registries))]
    public void AnInterruptAsWhatIsIndexedIsFollowedLosesNoChange(string mode)
    {
        var observer = Observer(mode);
        var (one, other) = (new ObservableRangeCollection<int>([1]), new ObservableRangeCollection<int>([2]));
        var lists = new ObservableRangeCollection<ObservableRangeCollection<int>>([one]);
        var observation = observer.ExpressionObserver.Observe(each => each[0][0], lists);
        Assert.AreEqual(1, observation.Evaluation.Result);
        InterruptedWaitingFor(RegistryAccess(observer, "graph"), () => lists[0] = other);
        Assert.AreEqual(2, observation.Evaluation.Result, $"{observation.Evaluation.Fault}");
        other[0] = 7;
        Assert.AreEqual(7, observation.Evaluation.Result, $"{observation.Evaluation.Fault}");
    }

    /// <summary>
    /// A link which led nowhere leads somewhere, so that the one wait there is is the one to listen
    /// </summary>
    [TestMethod]
    [DynamicData(nameof(Registries))]
    public void AnInterruptAsWhatALinkFirstLeadsToIsListenedToLosesNoChange(string mode)
    {
        var observer = Observer(mode);
        var part = new Part(2);
        var holder = new Holder(null);
        var observation = observer.ExpressionObserver.Observe(each => each.Held!.Size, holder);
        Assert.IsInstanceOfType<NullReferenceException>(observation.Evaluation.Fault);
        InterruptedWaitingFor(RegistryAccess(observer, mode), () => holder.Held = part);
        Assert.AreEqual(2, observation.Evaluation.Result, $"{observation.Evaluation.Fault}");
        part.Size = 7;
        Assert.AreEqual(7, observation.Evaluation.Result, $"{observation.Evaluation.Fault}");
    }

    /// <summary>
    /// The same of what is indexed
    /// </summary>
    [TestMethod]
    [DynamicData(nameof(Registries))]
    public void AnInterruptAsWhatIsFirstIndexedIsListenedToLosesNoChange(string mode)
    {
        var observer = Observer(mode);
        var list = new ObservableRangeCollection<int>([2]);
        var lists = new ObservableRangeCollection<ObservableRangeCollection<int>?>([null]);
        var observation = observer.ExpressionObserver.Observe(each => each[0]![0], lists);
        Assert.IsNotNull(observation.Evaluation.Fault);
        InterruptedWaitingFor(RegistryAccess(observer, "graph"), () => lists[0] = list);
        Assert.AreEqual(2, observation.Evaluation.Result, $"{observation.Evaluation.Fault}");
        list[0] = 7;
        Assert.AreEqual(7, observation.Evaluation.Result, $"{observation.Evaluation.Fault}");
    }

    static IEnumerable<object[]> Links =>
        from mode in new[] { "accelerated", "graph" } from isPutBack in new[] { false, true } select new object[] { mode, isPutBack };

    public sealed record Pair(Part First, Part Second);

    /// <summary>
    /// Another thread does what is owed at the instant it is recorded, before the thread which was interrupted has gone on
    /// </summary>
    [TestMethod]
    [DynamicData(nameof(Registries))]
    public void WhatIsOwedCanBeDoneAsSoonAsItIsRecorded(string mode)
    {
        var part = new Part(1);
        var observation = Observer(mode).ExpressionObserver.Observe(each => each.Size, part);
        var recorded = Library("OwedWorkSeams").GetField("Recorded", hidden)!;
        InterruptOnce(part);
        var read = 0;
        recorded.SetValue(null, (Action)(() =>
        {
            if (read++ != 0)
                return;
            var reader = new Thread(() => _ = observation.Evaluation) { IsBackground = true };
            reader.Start();
            while (true)
                try
                {
                    reader.Join(10000);
                    return;
                }
                catch (ThreadInterruptedException)
                {
                }
        }));
        try
        {
            Begun(() => Meeting(() => part.Size = 5))();
        }
        finally
        {
            recorded.SetValue(null, null);
        }
        Assert.IsTrue(read > 0);
        Assert.AreEqual(5, observation.Evaluation.Result, $"{observation.Evaluation.Fault}");
    }

    /// <summary>
    /// Six threads, each changing an element of its own observer and interrupting the change, are interrupted at any moment by another until the time is up, after which every one ends; each change is read by a thread nobody interrupts
    /// </summary>
    [TestMethod]
    [DynamicData(nameof(Modes))]
    public void ManyInterruptsLoseNoChange(string mode)
    {
        var lost = new ConcurrentQueue<string>();
        var parts = Enumerable.Range(0, 6).Select(_ => new Part(1)).ToArray();
        var queries = parts.Select(part => Observer(mode).ObserveReadOnlyList(new ObservableRangeCollection<Part>([part])).ObserveSelect(each => each.Size).ObserveSelect(size => size)).ToArray();
        var (asked, answered, read) = (new int[6], new int[6], new int[6]);
        var end = Environment.TickCount64 + 4000;
        var isDone = false;
        void change(int at)
        {
            for (var i = 2; Environment.TickCount64 < end && lost.IsEmpty; ++i)
            {
                InterruptOnce(parts[at]);
                try
                {
                    parts[at].Size = i;
                }
                catch (ThreadInterruptedException)
                {
                }
                Volatile.Write(ref asked[at], i);
                while (Volatile.Read(ref answered[at]) != i)
                    Thread.SpinWait(20);
                if (read[at] != i)
                    lost.Enqueue($"changed to {i}, reads {read[at]}");
            }
        }
        void answer(int at)
        {
            while (!Volatile.Read(ref isDone))
            {
                if (Volatile.Read(ref asked[at]) is var i && i == answered[at])
                {
                    Thread.SpinWait(20);
                    continue;
                }
                read[at] = queries[at][0];
                Volatile.Write(ref answered[at], i);
            }
        }
        var answering = Enumerable.Range(0, 6).Select(at => Begun(() => answer(at))).ToArray();
        var threads = Enumerable.Range(0, 6).Select(at => new Thread(() => change(at)) { IsBackground = true }).ToArray();
        foreach (var thread in threads)
            thread.Start();
        while (Environment.TickCount64 < end)
        {
            foreach (var thread in threads)
                thread.Interrupt();
            Thread.SpinWait(2000);
        }
        foreach (var thread in threads)
            Assert.IsTrue(thread.Join(30000), "a thread did not end");
        Volatile.Write(ref isDone, true);
        foreach (var joined in answering)
            joined();
        Assert.AreEqual("", string.Join("; ", lost));
    }

    static object NodeOf(Part part) =>
        Hidden(part.Heard!.Target!, "Node");

    /// <summary>
    /// What a source threw as it was given a handler is reported as what it is, though the thread is interrupted as it notes which it is
    /// </summary>
    [TestMethod]
    [DynamicData(nameof(Registries))]
    public void AnInterruptAsAFaultIsNotedLeavesItReportedAsWhatItIs(string mode)
    {
        var expressionObserver = new ExpressionObserver(new ExpressionObserverOptions { UseObservationAcceleration = mode != "graph" });
        var reported = new ConcurrentQueue<ObserverFaultKind>();
        expressionObserver.UnhandledException += (_, e) =>
        {
            reported.Enqueue(e.Kind);
            e.Handled = true;
        };
        IObservableExpression<Throwing, int>? observation = null;
        InterruptedWaitingFor(Hidden(Hidden(Library("HousekeepingFaults"), "roles"), "_lock"), () => observation = expressionObserver.Observe(each => each.Value, new Throwing()));
        Assert.IsNotNull(observation, "the observation was not built");
        Assert.AreEqual(nameof(ObserverFaultKind.EventAccessor), string.Join(",", reported));
    }

    /// <summary>
    /// An element which takes no handler
    /// </summary>
    sealed class Throwing :
        INotifyPropertyChanged
    {
        public int Value => 1;

        public event PropertyChangedEventHandler? PropertyChanged
        {
            add => throw new InvalidOperationException("no handler is taken");
            remove
            {
            }
        }
    }

    /// <summary>
    /// An observation is let go of as another thread evaluates it, which is then to tear it down, and the one or the other thread is interrupted as it waits to leave or take what that is done for
    /// </summary>
    [TestMethod]
    [DynamicData(nameof(Letting))]
    public void AnInterruptAsAnObservationBeingEvaluatedIsLetGoOfLeavesNoHandler(string mode, bool isLetterInterrupted)
    {
        var observer = Observer(mode);
        var part = new Part(1);
        var observation = observer.ExpressionObserver.Observe(each => each.Size, part);
        using var reading = new ManualResetEventSlim();
        var isLetGo = false;
        var isArmed = 1;
        part.Reading = () =>
        {
            if (Interlocked.Exchange(ref isArmed, 0) == 0)
                return;
            reading.Set();
            while (!Volatile.Read(ref isLetGo))
                Thread.SpinWait(20);
        };
        var retiredFor = Hidden(Hidden(Library("ObservableExpression"), "retiredFor"), "_lock");
        void letGo() => observation.Dispose();
        if (isLetterInterrupted)
        {
            var changed = Begun(() => part.Size = 2);
            Assert.IsTrue(reading.Wait(10000));
            InterruptedWaitingFor(retiredFor, letGo);
            Volatile.Write(ref isLetGo, true);
            changed();
        }
        else
        {
            Thread? evaluating = null;
            var changed = Begun(() =>
            {
                Volatile.Write(ref evaluating, Thread.CurrentThread);
                Meeting(() => part.Size = 2);
            });
            Assert.IsTrue(reading.Wait(10000));
            Begun(letGo)();
            InterruptedWaitingFor(retiredFor, evaluating!, () => Volatile.Write(ref isLetGo, true));
            changed();
        }
        Assert.IsFalse(part.IsHeard, "a handler was left");
    }

    static IEnumerable<object[]> Letting =>
        from mode in new[] { "accelerated", "graph" } from isLetterInterrupted in new[] { true, false } select new object[] { mode, isLetterInterrupted };

    /// <summary>
    /// One of two observations which read through one node is let go of, or a third begun, as the thread is interrupted waiting for the node
    /// </summary>
    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void AnInterruptAsASharedNodeIsWaitedForLeavesItHeardAndLetGoOf(bool isLettingGo)
    {
        var observer = Observer("graph").ExpressionObserver;
        var part = new Part(1);
        var one = observer.Observe(each => each.Size + 1, part);
        var other = observer.Observe(each => each.Size + 2, part);
        IObservableExpression<Part, int>? third = null;
        InterruptedWaitingFor(Hidden(NodeOf(part), "dependentsAccess"), isLettingGo ? one.Dispose : () => third = observer.Observe(each => each.Size + 3, part));
        part.Size = 5;
        Assert.AreEqual(7, other.Evaluation.Result);
        if (!isLettingGo)
            Assert.AreEqual(8, third?.Evaluation.Result);
        one.Dispose();
        other.Dispose();
        third?.Dispose();
        Assert.IsFalse(part.IsHeard, "a handler was left");
    }

    /// <summary>
    /// An observation is let go of as the thread is interrupted waiting for where the observer keeps its nodes
    /// </summary>
    [TestMethod]
    public void AnInterruptAsNodesAreLetGoOfLeavesNoHandler()
    {
        var observer = Observer("graph").ExpressionObserver;
        var part = new Part(1);
        var observation = observer.Observe(each => each.Size, part);
        InterruptedWaitingFor(Hidden(observer, "cachedObservableMemberExpressionsAccess"), observation.Dispose);
        Assert.IsFalse(part.IsHeard, "a handler was left");
        Assert.AreEqual(0, observer.CachedObservableExpressions);
    }

    static IEnumerable<object[]> Modes =>
        modes.Select(mode => new object[] { mode });

    public interface IWatchedList :
        IList,
        IList<int>,
        INotifyCollectionChanged,
        INotifyPropertyChanged,
        IReadOnlyList<int>
    {
    }

    public interface IWatchedDictionary :
        INotifyDictionaryChanged<int, int>,
        IReadOnlyDictionary<int, int>
    {
    }

    /// <summary>
    /// Stands for something the consumer owns, counting the handlers its events have, one of whose removals waits and is interrupted before it has taken a handler off
    /// </summary>
    public abstract class Watched(int interruptedRemoval)
    {
        int removals;

        internal int Listeners { get; private set; }

        internal bool WasInterrupted =>
            removals >= interruptedRemoval;

        private protected void Adding() =>
            ++Listeners;

        private protected void Removing()
        {
            if (++removals == interruptedRemoval)
            {
                Thread.CurrentThread.Interrupt();
                Thread.Sleep(Timeout.Infinite);
            }
            --Listeners;
        }
    }

    public sealed class WatchedList(ObservableRangeCollection<int> inner, int interruptedRemoval) :
        Watched(interruptedRemoval),
        IWatchedList
    {
        public event NotifyCollectionChangedEventHandler? CollectionChanged
        {
            add
            {
                Adding();
                inner.CollectionChanged += value;
            }
            remove
            {
                Removing();
                inner.CollectionChanged -= value;
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged
        {
            add
            {
                Adding();
                ((INotifyPropertyChanged)inner).PropertyChanged += value;
            }
            remove
            {
                Removing();
                ((INotifyPropertyChanged)inner).PropertyChanged -= value;
            }
        }

        public int this[int index]
        {
            get => inner[index];
            set => inner[index] = value;
        }

        object? IList.this[int index]
        {
            get => ((IList)inner)[index];
            set => ((IList)inner)[index] = value;
        }

        public int Count =>
            inner.Count;

        public bool IsFixedSize =>
            ((IList)inner).IsFixedSize;

        public bool IsReadOnly =>
            ((IList)inner).IsReadOnly;

        public bool IsSynchronized =>
            ((ICollection)inner).IsSynchronized;

        public object SyncRoot =>
            ((ICollection)inner).SyncRoot;

        public void Add(int item) =>
            inner.Add(item);

        int IList.Add(object? value) =>
            ((IList)inner).Add(value);

        public void Clear() =>
            inner.Clear();

        public bool Contains(int item) =>
            inner.Contains(item);

        bool IList.Contains(object? value) =>
            ((IList)inner).Contains(value);

        public void CopyTo(int[] array, int arrayIndex) =>
            inner.CopyTo(array, arrayIndex);

        public void CopyTo(Array array, int index) =>
            ((ICollection)inner).CopyTo(array, index);

        public IEnumerator<int> GetEnumerator() =>
            inner.GetEnumerator();

        IEnumerator IEnumerable.GetEnumerator() =>
            inner.GetEnumerator();

        public int IndexOf(int item) =>
            inner.IndexOf(item);

        int IList.IndexOf(object? value) =>
            ((IList)inner).IndexOf(value);

        public void Insert(int index, int item) =>
            inner.Insert(index, item);

        void IList.Insert(int index, object? value) =>
            ((IList)inner).Insert(index, value);

        public bool Remove(int item) =>
            inner.Remove(item);

        void IList.Remove(object? value) =>
            ((IList)inner).Remove(value);

        public void RemoveAt(int index) =>
            inner.RemoveAt(index);
    }

    public sealed class WatchedDictionary(ObservableDictionary<int, int> inner, int interruptedRemoval) :
        Watched(interruptedRemoval),
        IWatchedDictionary
    {
        public event EventHandler<NotifyDictionaryChangedEventArgs<int, int>>? DictionaryChanged
        {
            add
            {
                Adding();
                inner.DictionaryChanged += value;
            }
            remove
            {
                Removing();
                inner.DictionaryChanged -= value;
            }
        }

        public int this[int key] =>
            inner[key];

        public IEnumerable<int> Keys =>
            inner.Keys;

        public IEnumerable<int> Values =>
            inner.Values;

        public int Count =>
            inner.Count;

        public bool ContainsKey(int key) =>
            inner.ContainsKey(key);

        public IEnumerator<KeyValuePair<int, int>> GetEnumerator() =>
            inner.GetEnumerator();

        IEnumerator IEnumerable.GetEnumerator() =>
            inner.GetEnumerator();

        public bool TryGetValue(int key, [MaybeNullWhen(false)] out int value) =>
            inner.TryGetValue(key, out value);
    }

    public sealed class WatchedQuery(IObservableCollectionQuery<int> inner, int interruptedRemoval) :
        Watched(interruptedRemoval),
        IObservableCollectionQuery<int>
    {
        public event PropertyChangedEventHandler? PropertyChanged
        {
            add
            {
                Adding();
                inner.PropertyChanged += value;
            }
            remove
            {
                Removing();
                inner.PropertyChanged -= value;
            }
        }

        public event PropertyChangingEventHandler? PropertyChanging
        {
            add
            {
                Adding();
                inner.PropertyChanging += value;
            }
            remove
            {
                Removing();
                inner.PropertyChanging -= value;
            }
        }

        public event NotifyCollectionChangedEventHandler? CollectionChanged
        {
            add
            {
                Adding();
                inner.CollectionChanged += value;
            }
            remove
            {
                Removing();
                inner.CollectionChanged -= value;
            }
        }

        public event EventHandler? Disposed
        {
            add
            {
                Adding();
                inner.Disposed += value;
            }
            remove
            {
                Removing();
                inner.Disposed -= value;
            }
        }

        public event EventHandler? Disposing
        {
            add
            {
                Adding();
                inner.Disposing += value;
            }
            remove
            {
                Removing();
                inner.Disposing -= value;
            }
        }

        public int CachedObservableQueries =>
            inner.CachedObservableQueries;

        public ICollectionObserver CollectionObserver =>
            inner.CollectionObserver;

        public bool IsDisposed =>
            inner.IsDisposed;

        public void Dispose() =>
            inner.Dispose();

        public override string ToString() =>
            inner.ToString() ?? string.Empty;

        public bool IsSynchronized =>
            inner.IsSynchronized;

        public object SyncRoot =>
            inner.SyncRoot;

        public bool Contains(int item) =>
            inner.Contains(item);

        public void CopyTo(Array array, int index) =>
            inner.CopyTo(array, index);

        public void CopyTo(int[] array, int arrayIndex) =>
            inner.CopyTo(array, arrayIndex);

        public IEnumerator<int> GetEnumerator() =>
            inner.GetEnumerator();

        public int IndexOf(int item) =>
            inner.IndexOf(item);

        object? IList.this[int index]
        {
            get => ((IList)inner)[index];
            set => ((IList)inner)[index] = value;
        }

        int IList<int>.this[int index]
        {
            get => ((IList<int>)inner)[index];
            set => ((IList<int>)inner)[index] = value;
        }

        int ICollection.Count =>
            inner.Count;

        int IReadOnlyCollection<int>.Count =>
            inner.Count;

        bool IList.IsFixedSize =>
            ((IList)inner).IsFixedSize;

        bool IList.IsReadOnly =>
            ((IList)inner).IsReadOnly;

        bool ICollection<int>.IsReadOnly =>
            ((ICollection<int>)inner).IsReadOnly;

        bool IList.Contains(object? value) =>
            ((IList)inner).Contains(value);

        IEnumerator IEnumerable.GetEnumerator() =>
            ((IEnumerable)inner).GetEnumerator();

        int IList.IndexOf(object? value) =>
            ((IList)inner).IndexOf(value);

        int IList.Add(object? value) =>
            ((IList)inner).Add(value);

        void ICollection<int>.Add(int item) =>
            ((ICollection<int>)inner).Add(item);

        void IList.Clear() =>
            ((IList)inner).Clear();

        void ICollection<int>.Clear() =>
            ((ICollection<int>)inner).Clear();

        void IList.Insert(int index, object? value) =>
            ((IList)inner).Insert(index, value);

        void IList<int>.Insert(int index, int item) =>
            ((IList<int>)inner).Insert(index, item);

        void IList.Remove(object? value) =>
            ((IList)inner).Remove(value);

        bool ICollection<int>.Remove(int item) =>
            ((ICollection<int>)inner).Remove(item);

        void IList.RemoveAt(int index) =>
            ((IList)inner).RemoveAt(index);

        void IList<int>.RemoveAt(int index) =>
            ((IList<int>)inner).RemoveAt(index);

        public IObservableScalarQuery<TResult> ObserveAggregate<TAccumulate, TResult>(Func<TAccumulate> seedFactory, Func<TAccumulate, int, TAccumulate> func, Func<TAccumulate, TResult> resultSelector) =>
            inner.ObserveAggregate<TAccumulate, TResult>(seedFactory, func, resultSelector);

        public IObservableScalarQuery<bool> ObserveAll(Expression<Func<int, bool>> predicate) =>
            inner.ObserveAll(predicate);

        public IObservableScalarQuery<bool> ObserveAny() =>
            inner.ObserveAny();

        public IObservableScalarQuery<bool> ObserveAny(Expression<Func<int, bool>> predicate) =>
            inner.ObserveAny(predicate);

        public IObservableCollectionQuery<int> ObserveAppend(int element) =>
            inner.ObserveAppend(element);

        public IObservableScalarQuery<int> ObserveAverage() =>
            inner.ObserveAverage();

        public IObservableScalarQuery<TResult> ObserveAverage<TResult>(Expression<Func<int, TResult>> selector) =>
            inner.ObserveAverage<TResult>(selector);

        public IObservableCollectionQuery<TResult> ObserveCast<TResult>() =>
            inner.ObserveCast<TResult>();

        public IObservableCollectionQuery<int> ObserveConcat(IObservableCollectionQuery<int> second) =>
            inner.ObserveConcat(second);

        public IObservableScalarQuery<int> ObserveCount() =>
            inner.ObserveCount();

        public IObservableScalarQuery<int> ObserveCount(Expression<Func<int, bool>> predicate) =>
            inner.ObserveCount(predicate);

        public IObservableCollectionQuery<int> ObserveDistinct() =>
            inner.ObserveDistinct();

        public IObservableCollectionQuery<int> ObserveDistinct(IEqualityComparer<int> comparer) =>
            inner.ObserveDistinct(comparer);

        public IObservableScalarQuery<int> ObserveElementAt(int index) =>
            inner.ObserveElementAt(index);

        public IObservableScalarQuery<int> ObserveElementAt(Func<int, int> indexForCount) =>
            inner.ObserveElementAt(indexForCount);

        public IObservableScalarQuery<int> ObserveElementAtOrDefault(int index) =>
            inner.ObserveElementAtOrDefault(index);

        public IObservableScalarQuery<int> ObserveFirst() =>
            inner.ObserveFirst();

        public IObservableScalarQuery<int> ObserveFirst(Expression<Func<int, bool>> predicate) =>
            inner.ObserveFirst(predicate);

        public IObservableScalarQuery<int> ObserveFirstOrDefault() =>
            inner.ObserveFirstOrDefault();

        public IObservableScalarQuery<int> ObserveFirstOrDefault(Expression<Func<int, bool>> predicate) =>
            inner.ObserveFirstOrDefault(predicate);

        public IObservableCollectionQuery<int> ObserveIndividualChanges() =>
            inner.ObserveIndividualChanges();

        public IObservableCollectionQuery<IObservableGrouping<TKey, int>> ObserveGroupBy<TKey>(Expression<Func<int, TKey>> keySelector) =>
            inner.ObserveGroupBy<TKey>(keySelector);

        public IObservableCollectionQuery<IObservableGrouping<TKey, int>> ObserveGroupBy<TKey>(Expression<Func<int, TKey>> keySelector, IEqualityComparer<TKey> keyEqualityComparer) =>
            inner.ObserveGroupBy<TKey>(keySelector, keyEqualityComparer);

        public IObservableScalarQuery<int> ObserveLast() =>
            inner.ObserveLast();

        public IObservableScalarQuery<int> ObserveLast(Expression<Func<int, bool>> predicate) =>
            inner.ObserveLast(predicate);

        public IObservableScalarQuery<int> ObserveLastOrDefault() =>
            inner.ObserveLastOrDefault();

        public IObservableScalarQuery<int> ObserveLastOrDefault(Expression<Func<int, bool>> predicate) =>
            inner.ObserveLastOrDefault(predicate);

        public IObservableScalarQuery<int> ObserveMax() =>
            inner.ObserveMax();

        public IObservableScalarQuery<int> ObserveMax(IComparer<int> comparer) =>
            inner.ObserveMax(comparer);

        public IObservableScalarQuery<TResult> ObserveMax<TResult>(Expression<Func<int, TResult>> selector) =>
            inner.ObserveMax<TResult>(selector);

        public IObservableScalarQuery<TResult> ObserveMax<TResult>(Expression<Func<int, TResult>> selector, IComparer<TResult> comparer) =>
            inner.ObserveMax<TResult>(selector, comparer);

        public IObservableScalarQuery<int> ObserveMaxBy<TKey>(Expression<Func<int, TKey>> keySelector) =>
            inner.ObserveMaxBy<TKey>(keySelector);

        public IObservableScalarQuery<int> ObserveMaxBy<TKey>(Expression<Func<int, TKey>> keySelector, IComparer<TKey> comparer) =>
            inner.ObserveMaxBy<TKey>(keySelector, comparer);

        public IObservableScalarQuery<int> ObserveMin() =>
            inner.ObserveMin();

        public IObservableScalarQuery<int> ObserveMin(IComparer<int> comparer) =>
            inner.ObserveMin(comparer);

        public IObservableScalarQuery<TResult> ObserveMin<TResult>(Expression<Func<int, TResult>> selector) =>
            inner.ObserveMin<TResult>(selector);

        public IObservableScalarQuery<TResult> ObserveMin<TResult>(Expression<Func<int, TResult>> selector, IComparer<TResult> comparer) =>
            inner.ObserveMin<TResult>(selector, comparer);

        public IObservableScalarQuery<int> ObserveMinBy<TKey>(Expression<Func<int, TKey>> keySelector) =>
            inner.ObserveMinBy<TKey>(keySelector);

        public IObservableScalarQuery<int> ObserveMinBy<TKey>(Expression<Func<int, TKey>> keySelector, IComparer<TKey> comparer) =>
            inner.ObserveMinBy<TKey>(keySelector, comparer);

        public IObservableCollectionQuery<TResult> ObserveOfType<TResult>() =>
            inner.ObserveOfType<TResult>();

        public IObservableCollectionQuery<int> ObserveOrderBy(Expression<Func<int, IComparable>> selector) =>
            inner.ObserveOrderBy(selector);

        public IObservableCollectionQuery<int> ObserveOrderBy(Expression<Func<int, IComparable>> selector, bool isDescending) =>
            inner.ObserveOrderBy(selector, isDescending);

        public IObservableCollectionQuery<int> ObserveOrderBy(params (Expression<Func<int, IComparable>> selector, bool isDescending)[] selectorsAndDirections) =>
            inner.ObserveOrderBy(selectorsAndDirections);

        public IObservableCollectionQuery<int> ObservePrepend(int element) =>
            inner.ObservePrepend(element);

        public IObservableScalarQuery<(int Ahead, int Tied)> ObserveRank(int element, Expression<Func<int, IComparable>> selector, bool isDescending) =>
            inner.ObserveRank(element, selector, isDescending);

        public IObservableScalarQuery<(int Ahead, int Tied)> ObserveRank(int element, params (Expression<Func<int, IComparable>> selector, bool isDescending)[] selectorsAndDirections) =>
            inner.ObserveRank(element, selectorsAndDirections);

        public IObservableCollectionQuery<TResult> ObserveSelect<TResult>(Expression<Func<int, TResult>> selector) =>
            inner.ObserveSelect<TResult>(selector);

        public IObservableCollectionQuery<TResult> ObserveSelectMany<TResult>(Expression<Func<int, IEnumerable<TResult>>> selector) =>
            inner.ObserveSelectMany<TResult>(selector);

        public IObservableScalarQuery<int> ObserveSingle() =>
            inner.ObserveSingle();

        public IObservableScalarQuery<int> ObserveSingle(Expression<Func<int, bool>> predicate) =>
            inner.ObserveSingle(predicate);

        public IObservableScalarQuery<int> ObserveSingleOrDefault() =>
            inner.ObserveSingleOrDefault();

        public IObservableScalarQuery<int> ObserveSingleOrDefault(Expression<Func<int, bool>> predicate) =>
            inner.ObserveSingleOrDefault(predicate);

        public IObservableCollectionQuery<int> ObserveSkip(int count) =>
            inner.ObserveSkip(count);

        public IObservableCollectionQuery<int> ObserveSlice(Range range) =>
            inner.ObserveSlice(range);

        public IObservableScalarQuery<int> ObserveSum() =>
            inner.ObserveSum();

        public IObservableScalarQuery<TResult> ObserveSum<TResult>(Expression<Func<int, TResult>> selector) =>
            inner.ObserveSum<TResult>(selector);

        public IObservableCollectionQuery<int> ObserveTake(int count) =>
            inner.ObserveTake(count);

        public IObservableDictionaryQuery<TKey, int> ObserveToDictionary<TKey>(Expression<Func<int, TKey>> keySelector) where TKey : notnull =>
            inner.ObserveToDictionary<TKey>(keySelector);

        public IObservableDictionaryQuery<TKey, int> ObserveToDictionary<TKey>(Expression<Func<int, TKey>> keySelector, IEqualityComparer<TKey> equalityComparer) where TKey : notnull =>
            inner.ObserveToDictionary<TKey>(keySelector, equalityComparer);

        public IObservableDictionaryQuery<TKey, TValue> ObserveToDictionary<TKey, TValue>(Expression<Func<int, TKey>> keySelector, Expression<Func<int, TValue>> valueSelector) where TKey : notnull =>
            inner.ObserveToDictionary<TKey, TValue>(keySelector, valueSelector);

        public IObservableDictionaryQuery<TKey, TValue> ObserveToDictionary<TKey, TValue>(Expression<Func<int, TKey>> keySelector, Expression<Func<int, TValue>> valueSelector, IEqualityComparer<TKey> equalityComparer) where TKey : notnull =>
            inner.ObserveToDictionary<TKey, TValue>(keySelector, valueSelector, equalityComparer);

        public IObservableLookupQuery<TKey, int> ObserveToLookup<TKey>(Expression<Func<int, TKey>> keySelector) where TKey : notnull =>
            inner.ObserveToLookup<TKey>(keySelector);

        public IObservableLookupQuery<TKey, int> ObserveToLookup<TKey>(Expression<Func<int, TKey>> keySelector, IEqualityComparer<TKey> keyEqualityComparer) where TKey : notnull =>
            inner.ObserveToLookup<TKey>(keySelector, keyEqualityComparer);

        public IObservableCollectionQuery<int> ObserveUsingSynchronizationCallback(object context, CollectionSynchronizationCallback synchronizationCallback) =>
            inner.ObserveUsingSynchronizationCallback(context, synchronizationCallback);

        public IObservableCollectionQuery<int> ObserveUsingSynchronizationCallbackEventually(object context, CollectionSynchronizationCallback synchronizationCallback) =>
            inner.ObserveUsingSynchronizationCallbackEventually(context, synchronizationCallback);

        public IObservableCollectionQuery<int> ObserveUsingSynchronizationContext(SynchronizationContext synchronizationContext) =>
            inner.ObserveUsingSynchronizationContext(synchronizationContext);

        public IObservableCollectionQuery<int> ObserveUsingSynchronizationContextEventually(SynchronizationContext synchronizationContext) =>
            inner.ObserveUsingSynchronizationContextEventually(synchronizationContext);

        public IObservableCollectionQuery<int> ObserveUsingSyncRoot(object lockObject) =>
            inner.ObserveUsingSyncRoot(lockObject);

        public IObservableCollectionQuery<int> ObserveUsingSyncRootEventually(object lockObject) =>
            inner.ObserveUsingSyncRootEventually(lockObject);

        public IObservableCollectionQuery<int> ObserveWhere(Expression<Func<int, bool>> predicate) =>
            inner.ObserveWhere(predicate);

        public int this[int index] =>
            inner[index];

        public int Count =>
            inner.Count;

        public Exception? OperationFault =>
            inner.OperationFault;

        public IReadOnlyList<int> GetRange(int index, int count) =>
            inner.GetRange(index, count);

    }

    [TestMethod]
    [DataRow("an enumerable")]
    [DataRow("an enumerable of numbers")]
    [DataRow("a list")]
    [DataRow("a list of numbers")]
    [DataRow("a read-only list")]
    [DataRow("a dictionary")]
    [DataRow("a sequence an element yields")]
    [DataRow("a second sequence")]
    public void AnInterruptASourceMeetsAsItLetsGoOfAHandlerLeavesItNone(string kind)
    {
        var removal = 1;
        for (; ; ++removal)
        {
            var observer = Observer("direct");
            var numbers = new ObservableRangeCollection<int>([1, 2]);
            Watched watched;
            IDisposable query;
            using var other = observer.ObserveReadOnlyList(new ObservableRangeCollection<int>([3]));
            using var inner = other.ObserveSelect(number => number);
            switch (kind)
            {
                case "a dictionary":
                    var dictionary = new WatchedDictionary(new ObservableDictionary<int, int> { [1] = 1 }, removal);
                    watched = dictionary;
                    query = observer.ObserveReadOnlyDictionary<int, int>(dictionary);
                    break;
                case "a second sequence":
                    var second = new WatchedQuery(inner, removal);
                    watched = second;
                    query = other.ObserveConcat(second);
                    break;
                default:
                    var list = new WatchedList(numbers, removal);
                    watched = list;
                    query = kind switch
                    {
                        "an enumerable" => observer.ObserveEnumerable((IEnumerable)list),
                        "an enumerable of numbers" => observer.ObserveEnumerable<int>(list),
                        "a list" => observer.ObserveList((IList)list),
                        "a list of numbers" => observer.ObserveList<int>(list),
                        "a read-only list" => observer.ObserveReadOnlyList<int>(list),
                        _ => observer.ObserveReadOnlyList<IEnumerable<int>>([list]).ObserveSelectMany(sequence => sequence)
                    };
                    break;
            }
            Assert.AreNotEqual(0, watched.Listeners, "nothing was listened to");
            Begun(() => Meeting(query.Dispose))();
            Assert.AreEqual(1, other.Count);
            Assert.AreEqual(0, watched.Listeners, $"the removal interrupted was the {removal}th");
            if (!watched.WasInterrupted)
                break;
        }
        Assert.AreNotEqual(1, removal, "no removal was interrupted");
    }
}
