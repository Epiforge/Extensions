namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// An interrupt which ends what the library itself is doing for a change, at whichever query the change has reached, leaves every query right once the thread it was sent to has left the library, and is met by that thread
/// </summary>
[TestClass]
public class InterruptsWhichCutAQueryShort
{
    const BindingFlags anywhere = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Static;
    static readonly TimeSpan patience = TimeSpan.FromSeconds(30);

    /// <summary>
    /// One pair of a value of a kind which no other test uses, so that nothing the library keeps for its type has been made before
    /// </summary>
    public readonly struct Pair<TKind>(object held, int number)
    {
        public readonly object Held = held;
        public readonly int Number = number;
    }

    struct Built;
    struct Changed;

    static FieldInfo Seam(string name) =>
        typeof(ExpressionObserverOptions).Assembly.GetType("Epiforge.Extensions.Expressions.Observable.Query.ObservableQuerySeams")!.GetField(name, BindingFlags.NonPublic | BindingFlags.Static)!;

    /// <summary>
    /// Interrupts the delivery of a change to a query at the nth there is, for every n, and looks at every query once the change has been made and once another has, a query kept by a synchronization callback showing until then either all it did before the change or all its source holds
    /// </summary>
    [TestMethod]
    [DataRow("Delivering", "a change of an element", false)]
    [DataRow("Delivering", "a change of an element", true)]
    [DataRow("Delivering", "an addition", false)]
    [DataRow("Delivering", "an addition", true)]
    [DataRow("Delivering", "a removal", false)]
    [DataRow("Delivering", "a removal", true)]
    [DataRow("Delivering", "a reset", false)]
    [DataRow("Delivering", "a reset", true)]
    [DataRow("Applying", "an addition", false)]
    [DataRow("Applying", "an addition", true)]
    public void AnInterruptAtAnyDeliveryOfAChangeLeavesEveryQueryRight(string seamName, string change, bool observesElementsDirectly)
    {
        var seam = Seam(seamName);
        var ended = false;
        for (var n = 1; !ended; ++n)
        {
            Assert.IsTrue(n < 2000, "the deliveries never ended");
            var reports = new List<Exception>();
            var observer = InterruptedPlays.Observer(observesElementsDirectly, reports);
            var items = Enumerable.Range(1, 5).Select(rank => new InterruptedPlays.Item(rank)).ToArray();
            var source = new ObservableRangeCollection<InterruptedPlays.Item>(items);
            var queries = InterruptedPlays.Queries(observer, source, new InterruptedPlays.Item(2), []);
            InterruptedPlays.AssertShowRight(queries, "at first");
            var before = InterruptedPlays.ShownByTheCallback(queries);
            var reached = 0;
            var interrupted = false;
            var changing = 0;
            void act()
            {
                if (Environment.CurrentManagedThreadId != Volatile.Read(ref changing) || ++reached != n)
                    return;
                interrupted = true;
                Thread.CurrentThread.Interrupt();
                Thread.Sleep(Timeout.Infinite);
            }
            seam.SetValue(null, seamName == "Applying" ? new Action<object, object>((_, _) => act()) : new Action<object>(_ => act()));
            (Exception? Threw, bool Met) outcome;
            try
            {
                outcome = InterruptedPlays.OnAThread(() =>
                {
                    Volatile.Write(ref changing, Environment.CurrentManagedThreadId);
                    switch (change)
                    {
                        case "a change of an element":
                            items[0].Rank = 8;
                            break;
                        case "an addition":
                            source.Insert(1, new InterruptedPlays.Item(7));
                            break;
                        case "a removal":
                            source.RemoveAt(3);
                            break;
                        default:
                            source.Reset([new InterruptedPlays.Item(6), items[2], items[0]]);
                            break;
                    }
                });
            }
            finally
            {
                seam.SetValue(null, null);
            }
            ended = !interrupted;
            var at = $"{change}, interrupted at delivery {n}";
            Assert.AreEqual(interrupted, outcome.Met || outcome.Threw is ThreadInterruptedException, $"{at}: the interrupt was lost, or met twice");
            InterruptedPlays.AssertShowRight(queries, at, before);
            source.Insert(0, new InterruptedPlays.Item(9));
            items[2].Rank = 4;
            source.RemoveAt(source.Count - 1);
            InterruptedPlays.AssertShowRight(queries, $"{at}, and after it");
            Assert.AreEqual(0, reports.Count, $"{at}: {string.Join("; ", reports)}");
        }
    }

    /// <summary>
    /// Yields the locks of the runtime's pool of arrays of numbers, which renting one waits for, by whatever names this runtime gives them
    /// </summary>
    static List<object> PoolLocks()
    {
        var found = new List<object>();
        var pool = System.Buffers.ArrayPool<long>.Shared;
        if (pool.GetType().GetField("_buckets", anywhere)?.GetValue(pool) is Array buckets)
            foreach (var bucket in buckets)
                if (bucket is not null && (bucket.GetType().GetField("_partitions", anywhere) ?? bucket.GetType().GetField("_perCoreStacks", anywhere))?.GetValue(bucket) is Array parts)
                    found.AddRange(parts.Cast<object>());
        return found;
    }

    static void WhileHolding(List<object> locks, int index, Action act)
    {
        if (index == locks.Count)
            act();
        else
            lock (locks[index])
                WhileHolding(locks, index + 1, act);
    }

    static void InterruptOnceItWaits(Thread thread)
    {
        var deadline = DateTime.UtcNow + patience;
        while ((thread.ThreadState & ThreadState.WaitSleepJoin) == 0)
        {
            Assert.IsTrue(thread.IsAlive && DateTime.UtcNow < deadline, "the thread did not wait for what is held");
            Thread.Sleep(1);
        }
        thread.Interrupt();
        Thread.Sleep(50);
    }

    /// <summary>
    /// A change of something every element's lambda reads, interrupted as an array is rented for taking it, is taken all the same
    /// </summary>
    [TestMethod]
    public void AnInterruptAsAnArrayIsRentedLosesNoSharedChange()
    {
        InterruptedPlays.OnAThread(() =>
        {
            var rented = Enumerable.Range(0, 4).Select(_ => System.Buffers.ArrayPool<long>.Shared.Rent(16)).ToArray();
            foreach (var array in rented)
                System.Buffers.ArrayPool<long>.Shared.Return(array);
        });
        var locks = PoolLocks();
        if (locks.Count == 0)
            Assert.Inconclusive("this runtime's pool has no locks by the names known here");
        var reports = new List<Exception>();
        var observer = InterruptedPlays.Observer(true, reports);
        var limit = new InterruptedPlays.Item(2);
        var source = new ObservableRangeCollection<InterruptedPlays.Item>([new InterruptedPlays.Item(1), new InterruptedPlays.Item(3), new InterruptedPlays.Item(5)]);
        var root = observer.ObserveReadOnlyList(source);
        var selected = root.ObserveSelect(x => x.Rank * limit.Rank);
        var filtered = root.ObserveWhere(x => x.Rank > limit.Rank);
        Exception? threw = null;
        var met = false;
        Thread? changing = null;
        WhileHolding(locks, 0, () =>
        {
            var thread = new Thread(() =>
            {
                try
                {
                    limit.Rank = 4;
                    Thread.Sleep(1);
                }
                catch (ThreadInterruptedException)
                {
                    met = true;
                }
                catch (Exception ex)
                {
                    threw = ex;
                }
            }) { IsBackground = true };
            thread.Start();
            InterruptOnceItWaits(thread);
            changing = thread;
        });
        Assert.IsTrue(changing!.Join(patience));
        Assert.IsNull(threw);
        Assert.IsTrue(met, "the interrupt was lost");
        Assert.AreEqual("4,12,20", InterruptedPlays.Shown(selected));
        Assert.AreEqual("5", InterruptedPlays.Shown(filtered.Select(x => x.Rank)));
        Assert.AreEqual(0, reports.Count, string.Join("; ", reports));
    }

    static object FieldsOf(Type type)
    {
        type.GetField("Held");
        var cache = typeof(Type).Assembly.GetType("System.RuntimeType")!.GetProperty("Cache", anywhere)!.GetValue(type)!;
        return cache.GetType().GetField("m_fieldInfoCache", anywhere)!.GetValue(cache)!;
    }

    static void AssertUsableOnceInterrupted<TKind>(bool observesElementsDirectly)
    {
        var reports = new List<Exception>();
        var observer = InterruptedPlays.Observer(observesElementsDirectly, reports);
        var source = new ObservableRangeCollection<InterruptedPlays.Item>([new InterruptedPlays.Item(1), new InterruptedPlays.Item(2)]);
        IObservableCollectionQuery<Pair<TKind>> observe() =>
            observer.ObserveReadOnlyList(source).ObserveSelect(x => new Pair<TKind>(x, x.Rank));
        Thread thread;
        lock (FieldsOf(typeof(Pair<TKind>)))
        {
            thread = new Thread(() =>
            {
                try
                {
                    observe();
                }
                catch (ThreadInterruptedException)
                {
                }
                catch (TypeInitializationException)
                {
                }
            }) { IsBackground = true };
            thread.Start();
            InterruptOnceItWaits(thread);
        }
        Assert.IsTrue(thread.Join(patience));
        using var query = observe();
        source[0].Rank = 7;
        Assert.AreEqual("7,2", InterruptedPlays.Shown(query.Select(pair => pair.Number)));
        Assert.AreEqual(0, reports.Count, string.Join("; ", reports));
    }

    /// <summary>
    /// What the library keeps for a type, made the first time the type is met, is made again where an interrupt ended its making, rather than the type being of no use from then on
    /// </summary>
    [TestMethod]
    public void AnInterruptAsWhatIsKeptForATypeIsMadeLeavesTheTypeUsable()
    {
        AssertUsableOnceInterrupted<Built>(true);
        AssertUsableOnceInterrupted<Changed>(false);
    }
}
