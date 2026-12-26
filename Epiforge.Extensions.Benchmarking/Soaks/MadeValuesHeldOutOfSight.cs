namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

using Made = MadeValuesHeldByBusyQueries.Made;
using Part = MadeValuesHeldByBusyQueries.Part;
using World = MadeValuesHeldByBusyQueries.World;

public partial class MadeValuesHeldOutOfSight
{
    /// <summary>
    /// Three threads change what chains of queries over made values read, build the chains and let go of them, at random, and from within handlers where <paramref name="reentrancy"/>, of a hundred announcements, is not zero
    /// </summary>
    [Soak]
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
