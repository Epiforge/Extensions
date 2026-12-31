namespace Epiforge.Extensions.Expressions.Instruments;

/// <summary>
/// Has many threads dispose of queries of two observers, of copies for a screen and of expressions while one thread changes what they observe, and looks at what is left
/// </summary>
sealed class RandomLeavings(int seed)
{
    static long amid;
    static long disposed;
    static long made;

    internal sealed class Made :
        IDisposable
    {
        public Made(Runner runner)
        {
            Runner = runner;
            Interlocked.Increment(ref made);
            lock (Shared)
                Shared.Add(this);
        }

        internal static List<Made> Shared { get; } = [];

        public Runner Runner { get; }

        public int TimesDisposedOf;

        public void Dispose() =>
            Interlocked.Increment(ref TimesDisposedOf);
    }

    sealed class Screen :
        SynchronizationContext
    {
        readonly ConcurrentQueue<Action> posted = [];

        public override void Post(SendOrPostCallback d, object? state) =>
            posted.Enqueue(() => d(state));

        internal void Go()
        {
            while (posted.TryDequeue(out var act))
                act();
        }
    }

    readonly CollectionObserver another = new();
    readonly ExpressionObserver expressions = new();
    readonly CollectionObserver observer = new();
    readonly ConcurrentQueue<Exception> faults = [];
    readonly Random random = new(seed);
    readonly ObservableCollection<Runner> runners = [];
    readonly Runner captain = new("captain", 5);
    readonly Screen screen = new();
    int isChanging;

    internal static int Run(int seed, int seeds)
    {
        var wrongs = 0;
        for (var i = seed; i < seed + seeds; ++i)
            if (new RandomLeavings(i).Race() is { } wrong)
            {
                ++wrongs;
                Console.WriteLine($"seed {i}: {wrong}");
            }
        Console.WriteLine($"{(wrongs == 0 ? "held" : $"{wrongs} wrong")}: seeds {seed} to {seed + seeds - 1}, {disposed:N0} disposed of, {amid:N0} amid a change, {made:N0} objects made");
        return wrongs == 0 ? 0 : 1;
    }

    /// <summary>
    /// Asks for a few operators over the list, some of which others have too, and yields all to be disposed of
    /// </summary>
    List<IDisposable> Ask(Random random)
    {
        var all = observer.ObserveReadOnlyList(runners);
        var others = another.ObserveReadOnlyList(runners);
        var shown = all.ObserveUsingSynchronizationContextEventually(screen);
        var those = new List<IDisposable> { all, others, shown };
        var query = random.Next(4) switch
        {
            0 => others,
            1 => shown,
            _ => all
        };
        for (var left = random.Next(1, 4); left > 0; --left)
        {
            query = random.Next(11) switch
            {
                0 => query.ObserveWhere(runner => runner.Minutes > 3),
                1 => query.ObserveOrderBy(runner => runner.Minutes),
                2 => query.ObserveWhere(runner => runner.Minutes < captain.Minutes),
                3 => query.ObserveConcat(all),
                4 => query.ObserveWhere(runner => runner.Friend!.Minutes > 3),
                5 => query.ObserveDistinct(),
                6 => query.ObserveConcat(others),
                7 => query.ObserveConcat(shown),
                8 => query.ObserveSelectMany(runner => runner.Minutes % 2 == 0 ? others : shown),
                9 => query.ObserveTake(3),
                _ => query.ObserveSelectMany(runner => all.ObserveWhere(other => other.Minutes == runner.Minutes))
            };
            those.Add(query);
        }
        var taken = query.ObserveTake(2);
        those.Add(taken);
        those.Add(expressions.Observe(() => (taken.Count > 0 ? taken[0].Minutes : 0) + captain.Minutes));
        those.Add(random.Next(4) switch
        {
            0 => query.ObserveSelect(runner => new Made(runner)),
            1 => query.ObserveGroupBy(runner => runner.Minutes % 3),
            2 => query.ObserveSelect(runner => runner.Minutes),
            _ => query.ObserveSum(runner => runner.Minutes)
        });
        return those;
    }

    void Change()
    {
        var at = random.Next(runners.Count);
        Volatile.Write(ref isChanging, 1);
        switch (random.Next(8))
        {
            case 0 when runners.Count < 12:
                runners.Insert(at, New());
                break;
            case 1 when runners.Count > 3:
                runners.RemoveAt(at);
                break;
            case 2:
                runners[at] = New();
                break;
            case 3:
                runners.Move(at, random.Next(runners.Count));
                break;
            case 4:
                captain.Minutes = random.Next(10);
                break;
            case 5:
                runners[at].Friend!.Minutes = random.Next(10);
                break;
            default:
                runners[at].Minutes = random.Next(10);
                break;
        }
        if (random.Next(2) == 0)
            screen.Go();
        Volatile.Write(ref isChanging, 0);
    }

    Runner New() =>
        new("runner", random.Next(10)) { Friend = new("friend", random.Next(10)) };

    string? Race()
    {
        lock (Made.Shared)
            Made.Shared.Clear();
        observer.UnhandledException += (_, e) => faults.Enqueue(e.Exception);
        another.UnhandledException += (_, e) => faults.Enqueue(e.Exception);
        expressions.UnhandledException += (_, e) => faults.Enqueue(e.Exception);
        for (var i = 0; i < 8; ++i)
            runners.Add(New());
        var everybody = new HashSet<Runner>(runners);
        runners.CollectionChanged += (_, e) => everybody.UnionWith(e.NewItems?.Cast<Runner>() ?? []);
        using (var stays = observer.ObserveReadOnlyList(runners))
        using (var staying = stays.ObserveWhere(runner => runner.Minutes > 3))
        {
            for (var round = 0; round < 4; ++round)
            {
                const int leavers = 4;
                var theirs = new List<IDisposable>[leavers];
                for (var i = 0; i < leavers; ++i)
                    theirs[i] = [.. Enumerable.Range(0, 3).SelectMany(_ => Ask(random))];
                var gone = 0;
                var threads = Array.ConvertAll(theirs, those =>
                {
                    var (own, both) = (new Random(random.Next()), theirs[random.Next(leavers)][^1]);
                    return new Thread(() =>
                    {
                        try
                        {
                            foreach (var one in those.OrderBy(_ => own.Next()).Append(both))
                            {
                                Interlocked.Add(ref amid, Volatile.Read(ref isChanging));
                                one.Dispose();
                                Interlocked.Increment(ref disposed);
                                Thread.SpinWait(own.Next(300));
                            }
                        }
                        catch (Exception ex)
                        {
                            faults.Enqueue(ex);
                        }
                        Interlocked.Increment(ref gone);
                    });
                });
                foreach (var thread in threads)
                    thread.Start();
                try
                {
                    while (Volatile.Read(ref gone) < leavers)
                        Change();
                }
                catch (Exception ex)
                {
                    faults.Enqueue(ex);
                }
                foreach (var thread in threads)
                    if (!thread.Join(TimeSpan.FromSeconds(30)))
                        return "a thread hangs";
                screen.Go();
                if (faults.TryDequeue(out var fault))
                    return fault.ToString();
                if (!staying.SequenceEqual(runners.Where(runner => runner.Minutes > 3)))
                    return $"round {round}: what stays differs from linq";
                if ((observer.QueriesHeld, another.QueriesHeld, expressions.ExpressionsHeld) is not (2, 0, 0) and var held)
                    return $"round {round}: {held} are held instead of 2";
            }
        }
        foreach (var one in Made.Shared)
            if (one.TimesDisposedOf != 1)
                return $"an object was disposed of {one.TimesDisposedOf} times";
        return everybody.Any(runner => runner.IsHeard || runner.Friend!.IsHeard) || captain.IsHeard ? "somebody still listens" : null;
    }
}
