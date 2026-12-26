namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// A flattening or a concatenation takes a query of the library as another thread changes it, or holds it unchanged, without waiting for that thread: it holds what the query does whenever things are at rest, takes each change once, and announces precisely what changed wherever it can tell
/// </summary>
[TestClass]
[DoNotParallelize]
public partial class LiveQueriesTakenWithoutWaiting
{
    sealed class Item(int value)
    {
        internal static Action? Hashing;

        public int Value { get; } = value;

        public override bool Equals(object? obj) =>
            ReferenceEquals(this, obj);

        public override int GetHashCode()
        {
            Hashing?.Invoke();
            return Value;
        }

        public override string ToString() =>
            Value.ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// A thread which holds a query unchanged by building another over it, whose first hash of an element stands still until let go of
    /// </summary>
    sealed class Holder :
        IDisposable
    {
        internal Holder(IObservableCollectionQuery<Item> query)
        {
            var hashed = 0;
            Item.Hashing = () =>
            {
                if (Interlocked.Exchange(ref hashed, 1) != 0)
                    return;
                holds.Set();
                release.Wait(TimeSpan.FromSeconds(20));
            };
            thread = new(() => query.ObserveDistinct()) { IsBackground = true };
            thread.Start();
            HasMet = holds.Wait(FrozenThreads.Bound);
            Item.Hashing = null;
        }

        readonly ManualResetEventSlim holds = new();
        readonly ManualResetEventSlim release = new();
        readonly Thread thread;

        internal bool HasMet { get; }

        public void Dispose()
        {
            Release();
            holds.Dispose();
            release.Dispose();
        }

        internal bool Release()
        {
            release.Set();
            return thread.Join(FrozenThreads.Bound);
        }
    }

    static readonly FieldInfo delivering = typeof(CollectionObserver).Assembly.GetType("Epiforge.Extensions.Expressions.Observable.Query.ObservableQuerySeams", true)!.GetField("Delivering", BindingFlags.Static | BindingFlags.NonPublic)!;

    static CollectionObserver Observer(bool observesElementsDirectly) =>
        new(new ExpressionObserver(new ExpressionObserverOptions { ObservesElementsDirectly = observesElementsDirectly }));

    static List<string> Record<TElement>(IObservableCollectionQuery<TElement> query)
    {
        var heard = new List<string>();
        query.CollectionChanged += (_, e) => heard.Add(e.Action is NotifyCollectionChangedAction.Reset ? "Reset" : $"{e.Action} {string.Join(",", (e.NewItems ?? e.OldItems)!.Cast<object>())} at {(e.Action is NotifyCollectionChangedAction.Remove ? e.OldStartingIndex : e.NewStartingIndex)}");
        return heard;
    }

    static string Text<TElement>(IEnumerable<TElement> elements) =>
        string.Join(",", elements);

    static string Sorted(IEnumerable<int> elements) =>
        string.Join(",", elements.OrderBy(element => element));

    /// <summary>
    /// A thread which holds a lock of its own gives a flattening a query as a handler of that query waits for the lock
    /// </summary>
    [TestMethod]
    [Timeout(60000)]
    [DataRow("return", false)]
    [DataRow("return", true)]
    [DataRow("build", false)]
    [DataRow("build", true)]
    public void AQueryIsFlattenedUnderALockAHandlerOfItWaitsFor(string reads, bool observesElementsDirectly)
    {
        var observer = Observer(observesElementsDirectly);
        var collection = new ObservableCollection<int>([0, 1]);
        var inner = observer.ObserveReadOnlyList(collection).ObserveDistinct();
        var chosen = new ObservableCollection<IEnumerable<int>>();
        var outer = observer.ObserveReadOnlyList(chosen);
        var flattened = reads is "return" ? outer.ObserveSelectMany(sequence => sequence) : null;
        if (reads is "build")
            chosen.Add(inner);
        var writers = new object();
        using var isLocked = new ManualResetEventSlim();
        using var isHandling = new ManualResetEventSlim();
        inner.CollectionChanged += (_, _) =>
        {
            isHandling.Set();
            lock (writers)
            {
            }
        };
        Assert.AreEqual("", FrozenThreads.Run(() =>
        {
            lock (writers)
            {
                isLocked.Set();
                isHandling.Wait();
                if (reads is "return")
                    chosen.Add(inner);
                else
                    flattened = outer.ObserveSelectMany(sequence => sequence);
            }
        }, () =>
        {
            isLocked.Wait();
            collection.Add(2);
        }));
        Assert.AreEqual("0,1,2", Text(flattened!));
        collection.Add(3);
        Assert.AreEqual("0,1,2,3", Text(flattened!));
    }

    /// <summary>
    /// A flattening is given a query another thread holds unchanged, which it must show at once, and the next change of which it must announce as precisely as any other
    /// </summary>
    [TestMethod]
    [Timeout(60000)]
    [DataRow(false)]
    [DataRow(true)]
    public void AQueryHeldByAnotherThreadIsShownAtOnceAndItsNextChangeIsAnnouncedPrecisely(bool observesElementsDirectly)
    {
        var observer = Observer(observesElementsDirectly);
        var collection = new ObservableCollection<Item>([new(0), new(1)]);
        var inner = observer.ObserveReadOnlyList(collection).ObserveWhere(item => item.Value >= 0);
        var chosen = new ObservableCollection<IEnumerable<Item>>();
        var flattened = observer.ObserveReadOnlyList(chosen).ObserveSelectMany(sequence => sequence);
        var heard = Record(flattened);
        using var holder = new Holder(inner);
        Assert.IsTrue(holder.HasMet);
        Assert.AreEqual("", FrozenThreads.Run(() => chosen.Add(inner)));
        Assert.AreEqual("0,1", Text(flattened));
        Assert.IsTrue(holder.Release());
        collection.Add(new(2));
        collection.RemoveAt(0);
        Assert.AreEqual("1,2", Text(flattened));
        Assert.AreEqual("Add 0,1 at 0; Add 2 at 2; Remove 0 at 0", string.Join("; ", heard));
    }

    /// <summary>
    /// A handler of a flattening builds over a query it flattens, which another thread held as the flattening was given it, and which nothing changes
    /// </summary>
    [TestMethod]
    [Timeout(60000)]
    [DataRow(false)]
    [DataRow(true)]
    public void AHandlerOfAFlatteningBuildsOverAQueryItWasGivenAsAnotherThreadHeldThat(bool observesElementsDirectly)
    {
        var observer = Observer(observesElementsDirectly);
        var changed = new ObservableCollection<Item>([new(0), new(1)]);
        var inner = observer.ObserveReadOnlyList(new ObservableCollection<Item>([new(10), new(11)])).ObserveWhere(item => item.Value >= 0);
        var chosen = new ObservableCollection<IEnumerable<Item>>([observer.ObserveReadOnlyList(changed).ObserveWhere(item => item.Value >= 0)]);
        var flattened = observer.ObserveReadOnlyList(chosen).ObserveSelectMany(sequence => sequence);
        flattened.CollectionChanged += (_, _) => inner.ObserveDistinct();
        using var holder = new Holder(inner);
        Assert.IsTrue(holder.HasMet);
        Assert.AreEqual("", FrozenThreads.Run(() => chosen.Add(inner), () => changed.Add(new(2)), () =>
        {
            Thread.Sleep(500);
            holder.Release();
        }));
        Assert.AreEqual("0,1,2,10,11", Text(flattened));
    }

    /// <summary>
    /// A flattening is given a query built over itself as another thread holds that query and a third changes another sequence the flattening flattens
    /// </summary>
    [TestMethod]
    [Timeout(60000)]
    [DataRow(false)]
    [DataRow(true)]
    public void AFlatteningIsGivenAQueryOverItselfAsAnotherThreadHoldsThat(bool observesElementsDirectly)
    {
        var observer = Observer(observesElementsDirectly);
        var collection = new ObservableCollection<Item>([new(0), new(1)]);
        var chosen = new ObservableCollection<IEnumerable<Item>>([observer.ObserveReadOnlyList(collection).ObserveWhere(item => item.Value >= 0)]);
        var flattened = observer.ObserveReadOnlyList(chosen).ObserveSelectMany(sequence => sequence);
        var over = flattened.ObserveDistinct();
        using var holder = new Holder(over);
        Assert.IsTrue(holder.HasMet);
        Assert.AreEqual("", FrozenThreads.Run(() => chosen.Add(over), () =>
        {
            Thread.Sleep(250);
            collection.Add(new(2));
        }, () =>
        {
            Thread.Sleep(500);
            holder.Release();
        }));
        Assert.AreEqual("0,0,1,1,2,2", Sorted(flattened.Select(item => item.Value)));
    }

    /// <summary>
    /// A flattening is given a group once another thread has changed the group and before that has announced it, and announces nothing for the change it read, and the next precisely
    /// </summary>
    [TestMethod]
    [Timeout(60000)]
    [DataRow(false)]
    [DataRow(true)]
    public void AGroupsChangeIsNotAnnouncedAgainByAFlatteningWhichReadIt(bool observesElementsDirectly)
    {
        var observer = Observer(observesElementsDirectly);
        var collection = new ObservableCollection<int>([0, 1, 2]);
        var groups = observer.ObserveReadOnlyList(collection).ObserveGroupBy(element => element % 2);
        var projected = groups.ObserveSelect<IEnumerable<int>>(group => group);
        var changed = groups[0];
        var chosen = new ObservableCollection<IEnumerable<int>>();
        var flattened = observer.ObserveReadOnlyList(chosen).ObserveSelectMany(sequence => sequence);
        var heard = Record(flattened);
        var overlapping = new FrozenThreads.Overlap(() => chosen.Add(changed));
        delivering.SetValue(null, (Action<object>)(dependent =>
        {
            if (ReferenceEquals(dependent, changed))
                overlapping.Meet();
        }));
        try
        {
            Assert.AreEqual("", overlapping.Run(() => collection.Add(4)));
        }
        finally
        {
            delivering.SetValue(null, null);
        }
        collection.Add(6);
        Assert.AreEqual("0,2,4,6", Text(flattened));
        Assert.AreEqual("Add 0,2,4 at 0; Add 6 at 3", string.Join("; ", heard));
        projected.Dispose();
    }

    /// <summary>
    /// A handler of a query over a group gives the group to a flattening as the group is part way through announcing a change, which the flattening then hears through the group's own event
    /// </summary>
    [TestMethod]
    [Timeout(60000)]
    [DataRow(false)]
    [DataRow(true)]
    public void AGroupFlattenedByAHandlerOfAQueryOverItIsNotToldOfThatChangeAgain(bool observesElementsDirectly)
    {
        var observer = Observer(observesElementsDirectly);
        var collection = new ObservableCollection<int>([0, 1, 2]);
        var changed = observer.ObserveReadOnlyList(collection).ObserveGroupBy(element => element % 2)[0];
        var chosen = new ObservableCollection<IEnumerable<int>>();
        var flattened = observer.ObserveReadOnlyList(chosen).ObserveSelectMany(sequence => sequence);
        var heard = Record(flattened);
        changed.ObserveDistinct().CollectionChanged += (_, _) =>
        {
            if (chosen.Count == 0)
                chosen.Add(changed);
        };
        collection.Add(4);
        collection.Add(6);
        Assert.AreEqual("0,2,4,6", Text(flattened));
        Assert.AreEqual("Add 0,2,4 at 0; Add 6 at 3", string.Join("; ", heard));
    }

    sealed class Interrupting(int[] elements) :
        IReadOnlyList<int>
    {
        internal bool Interrupts;

        public int this[int index] =>
            elements[index];

        public int Count =>
            elements.Length;

        public IEnumerator<int> GetEnumerator()
        {
            if (Interrupts)
            {
                Interrupts = false;
                Thread.CurrentThread.Interrupt();
                Thread.Sleep(Timeout.Infinite);
            }
            return ((IEnumerable<int>)elements).GetEnumerator();
        }

        IEnumerator IEnumerable.GetEnumerator() =>
            GetEnumerator();
    }

    /// <summary>
    /// A thread interrupted as it reads a query to be flattened is told of the interrupt once
    /// </summary>
    [TestMethod]
    [Timeout(60000)]
    [DataRow(false)]
    [DataRow(true)]
    public void AnInterruptMetAsAQueryIsReadIsThrownOnce(bool observesElementsDirectly)
    {
        var observer = Observer(observesElementsDirectly);
        var elements = new Interrupting([1, 2]);
        var chosen = new ObservableCollection<IEnumerable<int>>([observer.ObserveReadOnlyList(elements)]);
        var outer = observer.ObserveReadOnlyList(chosen);
        var thrown = new List<string>();
        Assert.AreEqual("", FrozenThreads.Run(() =>
        {
            elements.Interrupts = true;
            for (var attempt = 0; attempt < 3; ++attempt)
                try
                {
                    outer.ObserveSelectMany(sequence => sequence);
                    Thread.Sleep(1);
                    thrown.Add("nothing");
                }
                catch (ThreadInterruptedException)
                {
                    thrown.Add("interrupt");
                }
        }));
        Assert.AreEqual("interrupt, nothing, nothing", string.Join(", ", thrown));
    }
}
