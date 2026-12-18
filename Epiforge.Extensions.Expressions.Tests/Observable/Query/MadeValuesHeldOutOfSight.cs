namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

using Made = MadeValuesHeldByBusyQueries.Made;
using Part = MadeValuesHeldByBusyQueries.Part;
using World = MadeValuesHeldByBusyQueries.World;

/// <summary>
/// A value a projection makes is disposed of only once no query can hold it, whichever way the query came by it, where what lets go of it reaches the query by a way the thread letting go of it cannot see
/// </summary>
[TestClass]
public class MadeValuesHeldOutOfSight
{
    internal static readonly TimeSpan bound = TimeSpan.FromSeconds(30);

    static CollectionObserver Observer(World world, bool isDirect = true)
    {
        var options = new ExpressionObserverOptions { ObservesElementsDirectly = isDirect };
        options.AddConstructedTypeDisposal(typeof(Made), typeof(Part));
        var expressionObserver = new ExpressionObserver(options);
        expressionObserver.UnhandledException += (_, e) => Reported(world, e);
        var observer = new CollectionObserver(expressionObserver);
        observer.UnhandledException += (_, e) => Reported(world, e);
        return observer;
    }

    internal static void Reported(World world, ObserverUnhandledExceptionEventArgs e)
    {
        e.Handled = true;
        world.Breach($"reported {e.Kind}: {e.Exception}");
    }

    static IObservableCollectionQuery<KeyValuePair<Made, bool>> Selected(IObservableCollectionQuery<Made> made, Part gate) =>
        made.ObserveSelect(value => new KeyValuePair<Made, bool>(value, value.Size > gate.Size));

    static IEnumerable Over(string kind, IObservableCollectionQuery<Made> made, Part gate) =>
        kind switch
        {
            "Where" => made.ObserveWhere(value => value.Size > gate.Size),
            "Select" => Selected(made, gate),
            "OrderBy" => made.ObserveOrderBy(value => value.Size * (gate.Size > 2 ? -1 : 1)),
            _ => throw new ArgumentOutOfRangeException(nameof(kind))
        };

    internal static Made? Within(object? held) =>
        held switch
        {
            Made made => made,
            KeyValuePair<Made, bool> pair => pair.Key,
            _ => null
        };

    internal static void Use(IEnumerable? many, string how)
    {
        foreach (var held in many ?? Array.Empty<object>())
            Within(held)?.Use(how);
    }

    internal static Action Begun(Action action)
    {
        Exception? thrown = null;
        var thread = new Thread(() =>
        {
            try
            {
                action();
            }
            catch (Exception ex)
            {
                thrown = ex;
            }
        })
        {
            IsBackground = true
        };
        thread.Start();
        return () =>
        {
            Assert.IsTrue(thread.Join(bound), "a thread did not end");
            Assert.IsNull(thrown);
        };
    }

    /// <summary>
    /// Uses everything a query announces, and what it holds as its first announcement ends, which the thread making that announcement does only once it is let go on
    /// </summary>
    internal static (ManualResetEventSlim Announcing, ManualResetEventSlim GoOn) HoldFirstAnnouncement(IEnumerable query)
    {
        var announcing = new ManualResetEventSlim();
        var goOn = new ManualResetEventSlim();
        var once = 0;
        ((INotifyCollectionChanged)query).CollectionChanged += (_, e) =>
        {
            var isFirst = Interlocked.Exchange(ref once, 1) == 0;
            if (isFirst)
            {
                announcing.Set();
                goOn.Wait(bound);
            }
            Use(e.OldItems, "announced as let go of");
            Use(e.NewItems, "announced as taken");
            if (isFirst)
                Use(query, "held");
        };
        return (announcing, goOn);
    }

    static IEnumerable<object[]> Filtered =>
        from kind in new[] { "Where", "Select", "OrderBy" }
        from through in new[] { "Where", "Take", "Where of Where", "a selector" }
        from isMadeAgain in new[] { true, false }
        select new object[] { kind, through, isMadeAgain };

    /// <remarks>
    /// The query between lets go of the value first, for a reason of its own, on a thread which hands that to the busy query; it has then nothing to say as the projection lets go of the value, so that the thread on which the projection does hands nothing to anyone; where it is of a query whose selector reads the projection as any list, no query between reads the projection as its source
    /// </remarks>
    [TestMethod]
    [DynamicData(nameof(Filtered))]
    public void AValueTheQueryBetweenLetGoOfFirst(string kind, string through, bool isMadeAgain)
    {
        var world = new World();
        var observer = Observer(world);
        var parts = new[] { new Part(world, "a", 1), new Part(world, "b", 5) };
        var gate = new Part(world, "gate", 0);
        var limit = new Part(world, "limit", 100);
        var source = new ObservableRangeCollection<Part>(parts);
        var made = observer.ObserveReadOnlyList(source).ObserveSelect(part => new Made(part));
        var between = through switch
        {
            "Where" => made.ObserveWhere(value => value.Size < limit.Size),
            "Take" => made.ObserveTake(2),
            "a selector" => observer.ObserveReadOnlyList(new ObservableRangeCollection<int>([0, 1])).ObserveSelect(index => index < made.Count ? made[index] : made[0]).ObserveWhere(value => value.Size < limit.Size),
            _ => made.ObserveWhere(value => value.Size < limit.Size).ObserveWhere(value => value.Size > -1)
        };
        var query = Over(kind, between, gate);
        var (announcing, goOn) = HoldFirstAnnouncement(query);
        var reading = Begun(() => gate.Size = 3);
        Assert.IsTrue(announcing.Wait(bound));
        Begun(() =>
        {
            if (through is "Take")
                source.Insert(0, new Part(world, "z", 2));
            else
                limit.Size = 4;
        })();
        Begun(() =>
        {
            if (isMadeAgain)
                parts[1].Size = 7;
            else
                source.Remove(parts[1]);
        })();
        goOn.Set();
        reading();
        Use(query, "held at rest");
        world.AssertHeldTo([.. made]);
        ((IDisposable)query).Dispose();
        between.Dispose();
        made.Dispose();
        world.AssertHeldTo();
    }

    /// <remarks>
    /// A third thread, about to dispose of a value of its own, has found no thread which could hold one, and only then does all of that happen
    /// </remarks>
    [TestMethod]
    [DoNotParallelize]
    [DataRow("Where")]
    [DataRow("Select")]
    [DataRow("OrderBy")]
    public void AValueLetGoOfAsAnotherIsAboutToBeDisposedOf(string kind)
    {
        var world = new World();
        var observer = Observer(world);
        var parts = new[] { new Part(world, "a", 1), new Part(world, "b", 5) };
        var gate = new Part(world, "gate", 0);
        var limit = new Part(world, "limit", 100);
        var made = observer.ObserveReadOnlyList(new ObservableRangeCollection<Part>(parts)).ObserveSelect(part => new Made(part));
        var between = made.ObserveWhere(value => value.Size < limit.Size);
        var query = Over(kind, between, gate);
        Action? reading = null;
        ManualResetEventSlim? goOn = null;
        var seam = typeof(ExpressionObserver).Assembly.GetType("Epiforge.Extensions.Expressions.Observable.MadeValuesSeams")!.GetField("FoundNoneCounted", BindingFlags.Static | BindingFlags.NonPublic)!;
        seam.SetValue(null, (Action)(() =>
        {
            seam.SetValue(null, null);
            (var announcing, goOn) = HoldFirstAnnouncement(query);
            reading = Begun(() => gate.Size = 3);
            Assert.IsTrue(announcing.Wait(bound));
            Begun(() => limit.Size = 4)();
            Begun(() => parts[1].Size = 7)();
        }));
        try
        {
            parts[0].Size = 2;
        }
        finally
        {
            seam.SetValue(null, null);
        }
        Assert.IsNotNull(reading);
        goOn!.Set();
        reading();
        Use(query, "held at rest");
        world.AssertHeldTo([.. made]);
        ((IDisposable)query).Dispose();
        between.Dispose();
        made.Dispose();
        world.AssertHeldTo();
    }

    /// <remarks>
    /// The thread announcing the query is in a handler of the query it reads as well, where it takes the change, so that the change is its own by the time it comes to the query, which takes it once its handler has returned
    /// </remarks>
    [TestMethod]
    [DataRow("Where")]
    [DataRow("Select")]
    [DataRow("OrderBy")]
    public void AValueLetGoOfWithinAHandlerOfTheQuery(string kind)
    {
        var world = new World();
        var observer = Observer(world);
        var parts = new[] { new Part(world, "a", 1), new Part(world, "b", 5), new Part(world, "c", 4) };
        var outer = new Part(world, "outer", 0);
        var inner = new Part(world, "inner", 0);
        var source = new ObservableRangeCollection<Part>(parts);
        var made = observer.ObserveReadOnlyList(source).ObserveSelect(part => new Made(part));
        var between = made.ObserveWhere(value => value.Size > inner.Size);
        var query = Over(kind, between, outer);
        using var inBetween = new ManualResetEventSlim();
        using var leaveBetween = new ManualResetEventSlim();
        using var backInQuery = new ManualResetEventSlim();
        using var leaveQuery = new ManualResetEventSlim();
        using var inMade = new ManualResetEventSlim();
        using var leaveMade = new ManualResetEventSlim();
        int madeOnce = 0, betweenOnce = 0, queryOnce = 0;
        made.CollectionChanged += (_, _) =>
        {
            if (Interlocked.Exchange(ref madeOnce, 1) != 0)
                return;
            inMade.Set();
            leaveMade.Wait(bound);
        };
        between.CollectionChanged += (_, _) =>
        {
            if (Interlocked.Exchange(ref betweenOnce, 1) != 0)
                return;
            inBetween.Set();
            leaveBetween.Wait(bound);
        };
        ((INotifyCollectionChanged)query).CollectionChanged += (_, e) =>
        {
            var isFirst = Interlocked.Exchange(ref queryOnce, 1) == 0;
            if (isFirst)
            {
                inner.Size = 1;
                backInQuery.Set();
                leaveQuery.Wait(bound);
            }
            Use(e.OldItems, "announced as let go of");
            Use(e.NewItems, "announced as taken");
            if (isFirst)
                Use(query, "held");
        };
        var reading = Begun(() => outer.Size = 3);
        Assert.IsTrue(inBetween.Wait(bound));
        var letting = Begun(() => source.RemoveAt(1));
        Assert.IsTrue(inMade.Wait(bound));
        leaveBetween.Set();
        Assert.IsTrue(backInQuery.Wait(bound));
        leaveMade.Set();
        letting();
        leaveQuery.Set();
        reading();
        Use(query, "held at rest");
        world.AssertHeldTo([.. made]);
        ((IDisposable)query).Dispose();
        between.Dispose();
        made.Dispose();
        world.AssertHeldTo();
    }

    [TestMethod]
    [DataRow("Where", true)]
    [DataRow("Where", false)]
    [DataRow("Select", true)]
    [DataRow("Select", false)]
    [DataRow("OrderBy", true)]
    [DataRow("OrderBy", false)]
    public void AValueAQueryOfAnotherObserverHolds(string kind, bool isMadeAgain)
    {
        var world = new World();
        var parts = new[] { new Part(world, "a", 1), new Part(world, "b", 5) };
        var gate = new Part(world, "gate", 0);
        var limit = new Part(world, "limit", 100);
        var source = new ObservableRangeCollection<Part>(parts);
        var made = Observer(world).ObserveReadOnlyList(source).ObserveSelect(part => new Made(part));
        var between = Observer(world).ObserveReadOnlyList(made).ObserveWhere(value => value.Size < limit.Size);
        var query = Over(kind, between, gate);
        var (announcing, goOn) = HoldFirstAnnouncement(query);
        var reading = Begun(() => gate.Size = 3);
        Assert.IsTrue(announcing.Wait(bound));
        Begun(() => limit.Size = 4)();
        Begun(() =>
        {
            if (isMadeAgain)
                parts[1].Size = 7;
            else
                source.RemoveAt(1);
        })();
        goOn.Set();
        reading();
        Use(query, "held at rest");
        world.AssertHeldTo([.. made]);
        ((IDisposable)query).Dispose();
        between.Dispose();
        made.Dispose();
        world.AssertHeldTo();
    }

    /// <remarks>
    /// One thread, no query of it busy: what announces that the value was made again still names the value let go of
    /// </remarks>
    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void AValueMadeAgainAsItIsAnnounced(bool isDirect)
    {
        var world = new World();
        var parts = new[] { new Part(world, "a", 1), new Part(world, "b", 5) };
        var made = Observer(world, isDirect).ObserveReadOnlyList(new ObservableRangeCollection<Part>(parts)).ObserveSelect(part => new Made(part));
        var kept = made.ObserveWhere(value => value.Size > 2);
        foreach (var query in new[] { made, kept })
            query.CollectionChanged += (_, e) =>
            {
                Use(e.OldItems, "announced as let go of");
                Use(e.NewItems, "announced as taken");
            };
        parts[1].Size = 7;
        world.AssertHeldTo([.. made]);
        parts[0].Size = 3;
        world.AssertHeldTo([.. made]);
        kept.Dispose();
        made.Dispose();
        world.AssertHeldTo();
    }

    /// <summary>
    /// Three threads change what chains of queries over made values read, build the chains and let go of them, at random, and from within handlers where <paramref name="reentrancy"/>, of a hundred announcements, is not zero
    /// </summary>
    [TestMethod]
    [DataRow(0, 1)]
    [DataRow(0, 2)]
    [DataRow(0, 3)]
    [DataRow(25, 1)]
    [DataRow(25, 2)]
    [DataRow(25, 3)]
    public void ChainsChangedByManyThreadsHoldNothingDisposedOf(int reentrancy, int round)
    {
        for (var seed = round * 1000; seed < round * 1000 + 40; ++seed)
            Play(seed, reentrancy);
    }

    static void Play(int seed, int reentrancy)
    {
        var world = new World();
        var observer = Observer(world);
        var parts = Enumerable.Range(0, 6).Select(i => new Part(world, $"s{i}", i)).ToArray();
        var limit = new Part(world, "limit", 2);
        var source = new ObservableRangeCollection<Part>(parts);
        var sourceAccess = new object();
        var root = observer.ObserveReadOnlyList(source);
        var chains = new (IEnumerable Query, IDisposable[] All)?[6];
        var chainsAccess = new object();
        using var depth = new ThreadLocal<int>();

        (IEnumerable Query, IDisposable[] All) build(int kind)
        {
            var made = root.ObserveSelect(part => new Made(part));
            switch (kind)
            {
                case 0:
                    return (made, [made]);
                case 1:
                    var ordered = made.ObserveOrderBy(value => value.Size);
                    return (ordered, [ordered, made]);
                case 2:
                    var filtered = made.ObserveWhere(value => value.Size > limit.Size);
                    var orderedFiltered = filtered.ObserveOrderBy(value => value.Size);
                    return (orderedFiltered, [orderedFiltered, filtered, made]);
                case 3:
                    var kept = made.ObserveWhere(value => value.Size > limit.Size);
                    var selected = Selected(kept, limit);
                    return (selected, [selected, kept, made]);
                case 4:
                    var taken = made.ObserveTake(3);
                    var even = taken.ObserveWhere(value => value.Size % 2 == 0);
                    return (even, [even, taken, made]);
                default:
                    var first = made.ObserveWhere(value => value.Size > limit.Size);
                    var second = first.ObserveWhere(value => value.Size % 3 != limit.Size % 3);
                    var third = second.ObserveOrderBy(value => value.Size);
                    return (third, [third, second, first, made]);
            }
        }

        void drop(int slot)
        {
            (IEnumerable Query, IDisposable[] All)? dropped;
            lock (chainsAccess)
                (dropped, chains[slot]) = (chains[slot], null);
            foreach (var one in dropped?.All ?? [])
                one.Dispose();
        }

        void fill(int slot, Random random)
        {
            lock (chainsAccess)
                if (chains[slot] is not null)
                    return;
            var chain = build(slot);
            ((INotifyCollectionChanged)chain.Query).CollectionChanged += (_, e) =>
            {
                Use(e.OldItems, $"announced by chain {slot} as let go of");
                Use(e.NewItems, $"announced by chain {slot} as taken");
                int roll, what, other, part, value;
                lock (random)
                    (roll, what, other, part, value) = (random.Next(100), random.Next(3), random.Next(chains.Length), random.Next(parts.Length), random.Next(10));
                if (depth.Value >= 2 || roll >= reentrancy)
                    return;
                ++depth.Value;
                if (what == 0)
                    drop(other);
                else if (what == 1)
                    parts[part].Size = value;
                else
                    limit.Size = value % 5;
                --depth.Value;
            };
            lock (chainsAccess)
                if (chains[slot] is null)
                {
                    chains[slot] = chain;
                    return;
                }
            foreach (var one in chain.All)
                one.Dispose();
        }

        void work(int number)
        {
            var random = new Random(seed * 101 + number);
            for (var i = 0; i < 250; ++i)
            {
                int what, slot, part, value;
                lock (random)
                    (what, slot, part, value) = (random.Next(14), random.Next(chains.Length), random.Next(parts.Length), random.Next(10));
                if (what < 2)
                    fill(slot, random);
                else if (what == 2)
                    drop(slot);
                else if (what < 9)
                    parts[part].Size = value;
                else if (what < 11)
                    limit.Size = value % 5;
                else
                    lock (sourceAccess)
                        if (what == 11 && source.Count > 2)
                            source.RemoveAt(value % source.Count);
                        else
                            source.Insert(value % (source.Count + 1), parts[part]);
            }
        }

        foreach (var join in Enumerable.Range(0, 3).Select(number => Begun(() => work(number))).ToArray())
            join();
        foreach (var chain in chains)
            Use(chain?.Query, "held at rest");
        for (var slot = 0; slot < chains.Length; ++slot)
            drop(slot);
        root.Dispose();
        world.AssertHeldTo();
    }
}
