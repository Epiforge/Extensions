namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

using Made = MadeValuesHeldByBusyQueries.Made;
using Part = MadeValuesHeldByBusyQueries.Part;
using World = MadeValuesHeldByBusyQueries.World;
using static MadeValuesHeldOutOfSight;

public partial class MadeValuesComeByInOtherWays
{
    static IEnumerable<object[]> Plays =>
        from mode in modes from isPooled in new[] { false, true } from reentrancy in new[] { 0, 25 } where reentrancy == 0 || isPooled || mode is "direct" select new object[] { mode, isPooled, reentrancy };

    /// <summary>
    /// Three threads change what queries of two observers, and of one made anew each time a query comes to be read, read of each other's made values, through queries which apply their changes later, through an observation and through queries which come to be read, and build and let go of them, at random, and from within handlers where <paramref name="reentrancy"/>, of a hundred announcements, is not zero
    /// </summary>
    /// <remarks>
    /// Where the values come of a pool, which cannot tell that the instance it hands out is being disposed of on another thread just then, the threads take turns at making their changes. A list, which a query of one observer is to another reading it as any list, is first read while no thread changes what it holds, since such a list is copied before it is listened to, though other threads are busy with the queries which read it. Only queries observing their elements themselves announce with no lock held, so only as they do can handlers on several threads change what other queries read
    /// </remarks>
    [Soak]
    [DynamicData(nameof(Plays))]
    public void ChainsOfTwoObserversChangedByManyThreads(string mode, bool isPooled, int reentrancy)
    {
        for (var seed = 0; seed < 60; ++seed)
            Play(mode, isPooled, reentrancy, seed);
    }

    static void Play(string mode, bool isPooled, int reentrancy, int seed)
    {
        var world = new World();
        var first = Observer(world, mode);
        var second = Observer(world, mode);
        var pool = new Pool();
        var parts = Enumerable.Range(0, 6).Select(i => new Part(world, $"s{i}", i)).ToArray();
        var limit = new Part(world, "limit", 2);
        var source = new ObservableRangeCollection<Part>(parts.Take(4));
        var sourceAccess = new object();
        using var firstReading = new ReaderWriterLockSlim(LockRecursionPolicy.SupportsRecursion);
        var root = first.ObserveReadOnlyList(source);
        var boxes = new[] { new Box([]), new Box([]) };
        var boxed = new (IObservableCollectionQuery<Made> Made, IObservableCollectionQuery<Part> Root)?[boxes.Length];
        var chains = new (IEnumerable Query, IDisposable[] All)?[6];
        var chainsAccess = new object();
        var turns = new object();
        var swaps = 0;
        var steps = 0;
        using var depth = new ThreadLocal<int>();

        IObservableCollectionQuery<Made> making(IObservableCollectionQuery<Part> from) =>
            isPooled ? from.ObserveSelect(part => pool.Get(part)) : from.ObserveSelect(part => new Made(part));

        (IEnumerable Query, IDisposable[] All) build(int kind)
        {
            var made = making(root);
            switch (kind)
            {
                case 0:
                    var rooted = made.ObserveUsingSyncRoot(new object());
                    return (rooted, [rooted, made]);
                case 1:
                    var larger = made.ObserveWhere(value => value.Size > limit.Size);
                    var called = larger.ObserveUsingSynchronizationCallback(new object(), (_, context, access, _) =>
                    {
                        lock (context)
                            access();
                    });
                    return (called, [called, larger, made]);
                case 2:
                    var others = second.ObserveReadOnlyList(made);
                    var largerOthers = others.ObserveWhere(value => value.Size > limit.Size);
                    var ordered = largerOthers.ObserveOrderBy(value => value.Size);
                    return (ordered, [ordered, largerOthers, others, made]);
                case 3:
                    var observation = first.ExpressionObserver.Observe(part => new Made(part), parts[0]);
                    var sourceRead = second.ObserveReadOnlyList(source);
                    var reading = sourceRead.ObserveSelect(part => new KeyValuePair<Made, bool>(observation.Evaluation.Result!, part.Size > limit.Size));
                    return (reading, [reading, sourceRead, observation, made]);
                case 4:
                    var boxesRead = second.ObserveReadOnlyList(new ObservableRangeCollection<Box>(boxes));
                    var many = boxesRead.ObserveSelectMany(box => box.Value);
                    var kept = many.ObserveSelect(value => new KeyValuePair<Made, bool>(value, value.Size > limit.Size));
                    return (kept, [kept, many, boxesRead, made]);
                default:
                    var again = made.ObserveWhere(value => value.Size % 2 == limit.Size % 2);
                    var applied = again.ObserveUsingSynchronizationContext(new AtOnce());
                    return (applied, [applied, again, made]);
            }
        }

        bool changing(int wait, Action change)
        {
            if (!firstReading.TryEnterReadLock(wait))
                return false;
            try
            {
                change();
            }
            finally
            {
                firstReading.ExitReadLock();
            }
            return true;
        }

        bool passed(ref int count)
        {
            var seen = Volatile.Read(ref count);
            var waited = System.Diagnostics.Stopwatch.StartNew();
            var spinner = new SpinWait();
            while (Volatile.Read(ref count) == seen)
            {
                if (waited.ElapsedMilliseconds >= 2)
                    return false;
                spinner.SpinOnce(-1);
            }
            return true;
        }

        T reading<T>(Func<T> read)
        {
            firstReading.EnterWriteLock();
            try
            {
                return read();
            }
            finally
            {
                firstReading.ExitWriteLock();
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
            var chain = slot is 2 or 3 or 4 ? reading(() => build(slot)) : build(slot);
            ((INotifyCollectionChanged)chain.Query).CollectionChanged += (_, e) =>
            {
                int roll, what, part, value;
                lock (random)
                    (roll, what, part, value) = (random.Next(100), random.Next(3), random.Next(parts.Length), random.Next(10));
                if (slot == 4 && !isPooled && depth.Value == 0 && !firstReading.IsReadLockHeld && !firstReading.IsWriteLockHeld && passed(ref swaps))
                {
                    var held = chain.Query.Cast<object>().ToArray();
                    passed(ref steps);
                    Use(held, $"held within a handler of chain {slot}");
                }
                Use(e.OldItems, $"announced by chain {slot} as let go of");
                Use(e.NewItems, $"announced by chain {slot} as taken");
                if (depth.Value >= 2 || roll >= reentrancy)
                    return;
                ++depth.Value;
                if (what == 0)
                    drop(value % chains.Length);
                else if (what == 1)
                    changing(0, () => parts[part].Size = value);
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

        void swap(int slot, bool isFull)
        {
            var taken = reading(() =>
            {
                var replaced = boxed[slot];
                if (isFull)
                {
                    var ownRoot = Observer(world, mode).ObserveReadOnlyList(source);
                    boxed[slot] = (making(ownRoot), ownRoot);
                }
                else
                    boxed[slot] = null;
                boxes[slot].Value = boxed[slot]?.Made ?? Enumerable.Empty<Made>();
                return replaced;
            });
            Interlocked.Increment(ref swaps);
            taken?.Made.Dispose();
            taken?.Root.Dispose();
        }

        void step(Random random)
        {
            int what, slot, part, value;
            lock (random)
                (what, slot, part, value) = (random.Next(16), random.Next(chains.Length), random.Next(parts.Length), random.Next(10));
            if (what < 3)
                fill(slot, random);
            else if (what == 3)
                drop(slot);
            else if (what is 4 or 14)
                swap(value % boxes.Length, value < 7);
            else if (what < 10)
                changing(Timeout.Infinite, () => parts[part].Size = value);
            else if (what < 12)
                limit.Size = value % 5;
            else
                changing(Timeout.Infinite, () =>
                {
                    lock (sourceAccess)
                        if (what == 12 && source.Count > 2)
                            source.RemoveAt(value % source.Count);
                        else if (what == 13)
                            source.Reset(source.ToArray());
                        else if (source.Count < 12)
                            source.Insert(value % (source.Count + 1), parts[part]);
                });
        }

        void work(int number)
        {
            var random = new Random(seed * 101 + number);
            for (var i = 0; i < 150; ++i)
            {
                if (isPooled)
                    lock (turns)
                        step(random);
                else
                    step(random);
                Interlocked.Increment(ref steps);
            }
        }

        foreach (var join in Enumerable.Range(0, 3).Select(number => Begun(() => work(number))).ToArray())
            join();
        foreach (var chain in chains)
            Use(chain?.Query, "held at rest");
        for (var slot = 0; slot < chains.Length; ++slot)
            drop(slot);
        for (var slot = 0; slot < boxes.Length; ++slot)
            swap(slot, false);
        root.Dispose();
        world.AssertHeldTo();
    }
}
