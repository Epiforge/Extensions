namespace Epiforge.Extensions.Expressions.Instruments;

/// <summary>
/// Has two threads change a list each, of which each is heard through the gate of one observer and then of the other, while others dispose of what is made over both, and looks at what is left
/// </summary>
sealed class RandomCrossings(int seed)
{
    static long disposed;
    static long made;

    readonly ConcurrentQueue<Runner> everybody = [];
    readonly ConcurrentQueue<Exception> faults = [];
    readonly Runner friend = new("friend", 5);
    readonly CollectionObserver observer = new();
    readonly CollectionObserver other = new();

    internal static int Run(int seed, int seeds)
    {
        var wrongs = 0;
        for (var i = seed; i < seed + seeds; ++i)
            if (new RandomCrossings(i).Race() is { } wrong)
            {
                ++wrongs;
                Console.WriteLine($"seed {i}: {wrong}");
            }
        Console.WriteLine($"{(wrongs == 0 ? "held" : $"{wrongs} wrong")}: seeds {seed} to {seed + seeds - 1}, {disposed:N0} disposed of, {made:N0} objects made");
        return wrongs == 0 ? 0 : 1;
    }

    IEnumerable<IDisposable> Over(IObservableCollectionQuery<Runner> query) =>
    [
        query.ObserveSelect(runner => new RandomLeavings.Made(runner)),
        query.ObserveSelect(runner => runner.Minutes),
        query.ObserveOrderBy(runner => runner.Friend!.Minutes),
        query.ObserveWhere(runner => runner.Minutes < 6)
    ];

    string? Race()
    {
        lock (RandomLeavings.Made.Shared)
            RandomLeavings.Made.Shared.Clear();
        var mine = new ObservableCollection<Runner>();
        var theirs = new ObservableCollection<Runner>();
        var first = observer.ObserveReadOnlyList(mine);
        var second = other.ObserveReadOnlyList(theirs);
        var firstStill = observer.ObserveReadOnlyList(new List<Runner> { new("still", 1) { Friend = friend } });
        var secondStill = other.ObserveReadOnlyList(new List<Runner> { new("still", 1) { Friend = friend } });
        var firstCrossing = firstStill.ObserveConcat(second);
        var secondCrossing = secondStill.ObserveConcat(first);
        var staying = new[] { firstCrossing.ObserveWhere(runner => runner.Minutes > 3), secondCrossing.ObserveWhere(runner => runner.Minutes > 3) };
        for (var round = 0; round < 40; ++round)
        {
            var those = new[] { firstCrossing, secondCrossing, first, second }.SelectMany(Over).ToArray();
            var next = -1;
            using var start = new Barrier(4);
            var threads = new Thread[4];
            for (var i = 0; i < threads.Length; ++i)
            {
                var number = i;
                var random = new Random(HashCode.Combine(seed, round, number));
                threads[i] = new(() =>
                {
                    try
                    {
                        start.SignalAndWait();
                        if (number < 2)
                        {
                            var list = number == 0 ? mine : theirs;
                            var runner = new Runner("new", random.Next(10)) { Friend = friend };
                            everybody.Enqueue(runner);
                            list.Insert(0, runner);
                            runner.Minutes = random.Next(10);
                            if (list.Count > 4)
                                list.RemoveAt(random.Next(list.Count));
                            return;
                        }
                        for (int at; (at = Interlocked.Increment(ref next)) < those.Length;)
                        {
                            Thread.SpinWait(random.Next(200));
                            those[at].Dispose();
                            Interlocked.Increment(ref disposed);
                        }
                    }
                    catch (Exception ex)
                    {
                        faults.Enqueue(ex);
                    }
                }) { IsBackground = true };
            }
            foreach (var thread in threads)
                thread.Start();
            foreach (var thread in threads)
                if (!thread.Join(30_000))
                    return "stuck";
            if (faults.TryPeek(out var fault))
                return fault.ToString();
        }
        if (!staying[0].SequenceEqual(firstCrossing.Where(runner => runner.Minutes > 3)) || !staying[1].SequenceEqual(secondCrossing.Where(runner => runner.Minutes > 3)))
            return "what stays isn't right";
        foreach (var query in new IDisposable[] { staying[0], staying[1], firstCrossing, secondCrossing, firstStill, secondStill, first, second })
            query.Dispose();
        lock (RandomLeavings.Made.Shared)
        {
            made += RandomLeavings.Made.Shared.Count;
            if (RandomLeavings.Made.Shared.Any(one => one.TimesDisposedOf != 1))
                return "an object isn't disposed of once";
        }
        return friend.IsHeard || everybody.Any(runner => runner.IsHeard) ? "somebody still listens" : null;
    }
}
