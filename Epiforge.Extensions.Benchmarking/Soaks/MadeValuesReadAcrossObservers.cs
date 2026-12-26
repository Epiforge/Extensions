namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

using Made = MadeValuesHeldByBusyQueries.Made;
using Part = MadeValuesHeldByBusyQueries.Part;
using World = MadeValuesHeldByBusyQueries.World;
using static MadeValuesHeldOutOfSight;

public partial class MadeValuesReadAcrossObservers
{
    /// <summary>
    /// Several observers come to read another at once, each then busy as that one lets go of what they read
    /// </summary>
    [Soak]
    [DataRow(1)]
    [DataRow(4)]
    public void ObserversWhichBeginToReadAtOnce(int observers)
    {
        for (var round = 0; round < 100; ++round)
        {
            var world = new World();
            var parts = new ObservableRangeCollection<Part>([new(world, "a", 5)]);
            var made = Observer(world, "direct").ObserveReadOnlyList(parts).ObserveSelect(part => new Made(part));
            var leaving = made[0];
            var readers = Enumerable.Range(0, observers).Select(_ => Observer(world, "direct")).ToArray();
            using var beginning = new Barrier(5);
            using var reading = new CountdownEvent(4);
            using var goOn = new ManualResetEventSlim();
            var joins = Enumerable.Range(0, 4).Select(i =>
            {
                var part = new Part(world, $"{i}", 1);
                return Begun(() =>
                {
                    var isRead = false;
                    Func<int> read = () =>
                    {
                        if (isRead)
                            return 0;
                        isRead = true;
                        var held = made[0];
                        reading.Signal();
                        goOn.Wait(bound);
                        return held.Size;
                    };
                    beginning.SignalAndWait(bound);
                    using var observation = readers[i % observers].ExpressionObserver.Observe(each => each.Size + Invoked(read), part);
                });
            }).ToArray();
            beginning.SignalAndWait(bound);
            Assert.IsTrue(reading.Wait(bound));
            var letting = Begun(() => parts.RemoveAt(0));
            letting();
            Assert.AreEqual(0, leaving.Disposals, "the value was disposed of as evaluations held it");
            goOn.Set();
            foreach (var join in joins)
                join();
            world.AssertHeldTo();
            made.Dispose();
        }
    }

    public sealed class Box(IEnumerable<Made> value) :
        INotifyPropertyChanged
    {
        IEnumerable<Made> value = value;

        public IEnumerable<Made> Value
        {
            get => Volatile.Read(ref value);
            set
            {
                Volatile.Write(ref this.value, value);
                PropertyChanged?.Invoke(this, new(nameof(Value)));
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged;
    }

    static IEnumerable<object[]> Plays =>
        from mode in modes from count in new[] { 2, 3 } from reentrancy in mode == "direct" ? [0, 30] : new[] { 0 } select new object[] { mode, count, reentrancy };

    /// <summary>
    /// Several threads change what queries of observers in a ring read of each other's made values, each observer reading every other's, through lists, concatenations, selected collections, lists of lists and what a projection reads of a query besides, and build and let go of them, at random, and from within handlers where <paramref name="reentrancy"/>, of a hundred announcements, is not zero
    /// </summary>
    /// <remarks>
    /// Chains are built while no thread changes what they read, since a list an observer does not know is copied before it is listened to
    /// </remarks>
    [Soak]
    [DynamicData(nameof(Plays))]
    public void RingsChangedByManyThreads(string mode, int count, int reentrancy)
    {
        for (var seed = 0; seed < 40; ++seed)
            Play(mode, count, reentrancy, seed);
    }

    static void Play(string mode, int count, int reentrancy, int seed)
    {
        var world = new World();
        var observers = Enumerable.Range(0, count).Select(_ => Observer(world, mode)).ToArray();
        var limit = new Part(world, "limit", 2);
        var parts = observers.Select((_, i) => Enumerable.Range(0, 5).Select(j => new Part(world, $"{i}{j}", j)).ToArray()).ToArray();
        var sources = parts.Select(each => new ObservableRangeCollection<Part>(each.Take(3))).ToArray();
        var accesses = sources.Select(_ => new object()).ToArray();
        var roots = observers.Select((observer, i) => observer.ObserveReadOnlyList(sources[i])).ToArray();
        var made = roots.Select(root => root.ObserveSelect(part => new Made(part))).ToArray();
        var firsts = made.Select(values => values.ObserveFirstOrDefault()).ToArray();
        var boxes = made.Select(values => new Box(values)).ToArray();
        using var building = new ReaderWriterLockSlim(LockRecursionPolicy.SupportsRecursion);
        var chains = new (IEnumerable Query, IDisposable[] All)?[8];
        var chainsAccess = new object();
        using var depth = new ThreadLocal<int>();

        (IEnumerable Query, IDisposable[] All) build(int kind, int at, int far)
        {
            var observer = observers[at];
            var other = (at + 1 + far % (count - 1)) % count;
            switch (kind)
            {
                case 0:
                    var list = observer.ObserveReadOnlyList(made[other]);
                    var larger = list.ObserveWhere(value => value.Size > limit.Size);
                    return (larger, [larger, list]);
                case 1:
                    var both = made[at].ObserveConcat(made[other]);
                    var ordered = both.ObserveOrderBy(value => value.Size * (limit.Size > 2 ? -1 : 1));
                    return (ordered, [ordered, both]);
                case 2:
                    var first = firsts[other];
                    var reading = roots[at].ObserveSelect(part => new KeyValuePair<Made?, bool>(first.Evaluation.Result, part.Size > limit.Size));
                    return (reading, [reading]);
                case 3:
                    var boxed = observer.ObserveReadOnlyList(new ObservableRangeCollection<Box>([boxes[other], boxes[at]]));
                    var many = boxed.ObserveSelectMany(box => box.Value);
                    return (many, [many, boxed]);
                default:
                    var near = observers[other].ObserveReadOnlyList(made[at]);
                    var nearer = near.ObserveWhere(value => value.Size >= limit.Size);
                    var distant = observers[(other + 1) % count].ObserveReadOnlyList(nearer);
                    var paired = distant.ObserveSelect(value => new KeyValuePair<Made, bool>(value, value.Size > limit.Size));
                    return (paired, [paired, distant, nearer, near]);
            }
        }

        bool changing(int wait, Action change)
        {
            if (!building.TryEnterReadLock(wait))
                return false;
            try
            {
                change();
            }
            finally
            {
                building.ExitReadLock();
            }
            return true;
        }

        void used(IEnumerable? many, string how)
        {
            foreach (var held in many ?? Array.Empty<object>())
                (held is KeyValuePair<Made?, bool> pair ? pair.Key : held as Made)?.Use(how);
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
            int at, far;
            lock (random)
                (at, far) = (random.Next(count), random.Next(count));
            (IEnumerable Query, IDisposable[] All) chain;
            building.EnterWriteLock();
            try
            {
                chain = build(slot % 5, at, far);
            }
            finally
            {
                building.ExitWriteLock();
            }
            ((INotifyCollectionChanged)chain.Query).CollectionChanged += (_, e) =>
            {
                int roll, what, of, part, value;
                lock (random)
                    (roll, what, of, part, value) = (random.Next(100), random.Next(3), random.Next(count), random.Next(5), random.Next(10));
                used(e.OldItems, $"announced by chain {slot} as let go of");
                used(e.NewItems, $"announced by chain {slot} as taken");
                if (depth.Value >= 2 || roll >= reentrancy)
                    return;
                ++depth.Value;
                if (what == 0)
                    drop(value % chains.Length);
                else if (what == 1)
                    changing(0, () => parts[of][part].Size = value);
                else
                    changing(0, () => limit.Size = value % 5);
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
            for (var i = 0; i < 120; ++i)
            {
                int what, slot, of, part, value;
                lock (random)
                    (what, slot, of, part, value) = (random.Next(16), random.Next(chains.Length), random.Next(count), random.Next(5), random.Next(10));
                if (what < 4)
                    fill(slot, random);
                else if (what == 4)
                    drop(slot);
                else if (what < 10)
                    changing(Timeout.Infinite, () => parts[of][part].Size = value);
                else if (what < 12)
                    changing(Timeout.Infinite, () => limit.Size = value % 5);
                else
                    changing(Timeout.Infinite, () =>
                    {
                        lock (accesses[of])
                            if (what == 12 && sources[of].Count > 1)
                                sources[of].RemoveAt(value % sources[of].Count);
                            else if (what == 13)
                                sources[of].Reset(sources[of].ToArray());
                            else if (sources[of].Count < 8)
                                sources[of].Insert(value % (sources[of].Count + 1), parts[of][part]);
                    });
            }
        }

        foreach (var join in Enumerable.Range(0, 3).Select(number => Begun(() => work(number))).ToArray())
            join();
        foreach (var chain in chains)
            used(chain?.Query, "held at rest");
        for (var slot = 0; slot < chains.Length; ++slot)
            drop(slot);
        world.AssertHeldTo([.. made.SelectMany(values => values)]);
        foreach (var one in firsts.Cast<IDisposable>().Concat(made).Concat(roots))
            one.Dispose();
        world.AssertHeldTo();
    }
}
