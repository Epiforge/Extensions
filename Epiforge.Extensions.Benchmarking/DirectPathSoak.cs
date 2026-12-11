namespace Epiforge.Extensions.Benchmarking;

/// <summary>
/// An element of the direct path's soak: a rank, a team whose rank a lambda may reach beyond the element to read, and a read of the rank which can do something once, having read the rank it will yield
/// </summary>
public sealed class SoakElement :
    PropertyChangeNotifier
{
    public SoakElement(string label, int rank, SoakValue team)
    {
        Label = label;
        this.rank = rank;
        this.team = team;
    }

    Action? onRankRead;
    int rank;
    SoakValue team;

    public string Label { get; }

    public int Rank
    {
        get
        {
            var value = rank;
            if (Interlocked.Exchange(ref onRankRead, null) is { } reading)
                reading();
            return value;
        }
        set => SetBackedProperty(ref rank, in value);
    }

    public SoakValue Team
    {
        get => team;
        set => SetBackedProperty(ref team, in value);
    }

    /// <summary>
    /// Gets the rank without doing what the next read is to do
    /// </summary>
    public int RankQuietly =>
        rank;

    /// <summary>
    /// Has the next read of <see cref="Rank"/> do the specified thing before yielding the rank it read
    /// </summary>
    public void OnNextRankRead(Action reading) =>
        Volatile.Write(ref onRankRead, reading);

    /// <summary>
    /// Has the next read of <see cref="Rank"/> do nothing more than read it
    /// </summary>
    public void ReadQuietlyNext() =>
        Volatile.Write(ref onRankRead, null);

    public override string ToString() =>
        Label;
}

/// <summary>
/// A value the soak's lambdas share among their elements, or a team an element belongs to
/// </summary>
public sealed class SoakValue :
    PropertyChangeNotifier
{
    public SoakValue(int rank) =>
        this.rank = rank;

    int rank;

    public int Rank
    {
        get => rank;
        set => SetBackedProperty(ref rank, in value);
    }
}

/// <summary>
/// The scenarios of the soak aimed at the direct path: filters and projections by a captured shared value, changed and flipped, one which reaches beyond its element, one which does so for some elements and not others, and elements occurring more than once, each played on both paths from the same seed
/// </summary>
/// <remarks>
/// On one thread, every operation is played alike on both paths, handlers and getters which change elements or the shared value as a change is taken included, and what each path announces is compared, as is what each holds after every operation with what LINQ makes of the source. On several threads the interleaving differs from one play to the next, so only what each path holds once every thread has finished is compared with LINQ. A difference counts only where the ordinary path held what LINQ does throughout; a difference on one thread is replayed with operations taken away for as long as it stays, and recorded with its seed and what is left
/// </remarks>
static class DirectPathSoak
{
    internal enum Lambda
    {
        Shared,
        Faulting,
        Projected,
        Beyond,
        Mixed
    }

    internal readonly record struct Operation(int Kind, int A, int B, int C)
    {
        public override string ToString() =>
            Kind switch
            {
                0 => $"shared.Rank = {A}",
                1 => $"e{A}.Rank = {B}",
                2 => $"e{A}.Team = t{B}",
                3 => $"t{A}.Rank = {B}",
                4 => $"insert e{B} at {A}",
                5 => $"remove at {A}",
                6 => $"move {A} to {B}",
                7 => $"replace at {A} with e{B}",
                8 => $"next read of e{A}.Rank sets {(B < 0 ? "shared" : $"e{B}")}.Rank = {C}",
                _ => $"next announcement sets {(A < 0 ? "shared" : $"e{A}")}.Rank = {B}"
            };
    }

    internal sealed record Plan(int Seed, Lambda Lambda, int SharedRank, int[] TeamRanks, (int Rank, int Team)[] Pool, int[] Source, Operation[] Operations)
    {
        public string Describe(IReadOnlyList<Operation> operations) =>
            $"{Lambda}; shared {SharedRank}; teams {string.Join(",", TeamRanks)}; elements {string.Join(",", Pool.Select((element, i) => $"e{i}:{element.Rank}/t{element.Team}"))}; source {string.Join(",", Source.Select(i => $"e{i}"))}; operations: {string.Join("; ", operations)}";
    }

    internal sealed record Played(string Log, string? Inconsistency, bool Taken, bool Leaked);

    internal sealed record Outcome(string Scenario, string? Mismatch, bool OrdinaryInconsistent, bool DirectNotTaken, IReadOnlyList<string> Faults, bool Leaked, bool Stalled);

    /// <summary>
    /// A query of the soak's, with what it announces, what it holds and whether it reports a fault, whatever its element type
    /// </summary>
    sealed record Built(IDisposable Query, INotifyCollectionChanged Changes, Func<IReadOnlyList<string>> Held, Func<bool> Faulted, object Observed);

    sealed class World
    {
        public World(Plan plan)
        {
            Shared = new SoakValue(plan.SharedRank);
            Teams = [.. plan.TeamRanks.Select(rank => new SoakValue(rank))];
            Pool = [.. plan.Pool.Select((element, i) => new SoakElement($"e{i}", element.Rank, Teams[element.Team]))];
            Source = new ObservableRangeCollection<SoakElement>(plan.Source.Select(i => Pool[i]));
        }

        public readonly SoakElement[] Pool;
        public readonly SoakValue Shared;
        public readonly ObservableRangeCollection<SoakElement> Source;
        public readonly SoakValue[] Teams;

        public void Set(int target, int rank)
        {
            if (target < 0)
                Shared.Rank = rank;
            else
                Pool[target].Rank = rank;
        }
    }

    const int operationsPerPlay = 60;
    const int bursts = 300;
    static readonly TimeSpan joinPatience = TimeSpan.FromMinutes(2);

    static Expression<Func<SoakElement, bool>> Filter(Lambda lambda, SoakValue shared) =>
        lambda switch
        {
            Lambda.Faulting => element => 12 / (element.Rank - shared.Rank) > 1,
            Lambda.Beyond => element => element.Team.Rank > shared.Rank,
            Lambda.Mixed => element => element.Rank > 4 ? element.Team.Rank > shared.Rank : element.Rank > shared.Rank,
            _ => element => element.Rank > shared.Rank
        };

    static Expression<Func<SoakElement, int>> Projection(SoakValue shared) =>
        element => element.Rank + shared.Rank;

    static Built Build(Lambda lambda, IObservableCollectionQuery<SoakElement> sourceQuery, SoakValue shared)
    {
        if (lambda == Lambda.Projected)
        {
            var projected = sourceQuery.ObserveSelect(Projection(shared));
            return new(projected, projected, () => [.. projected.Select(value => value.ToString(CultureInfo.InvariantCulture))], () => projected.OperationFault is not null, projected);
        }
        var filtered = sourceQuery.ObserveWhere(Filter(lambda, shared));
        return new(filtered, filtered, () => [.. filtered.Select(element => element.Label)], () => filtered.OperationFault is not null, filtered);
    }

    static bool ObservesDirectly(object query) =>
        (query.GetType().GetField("query", BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(query) ?? query).GetType().Name.StartsWith("ObservableCollectionElement", StringComparison.Ordinal);

    /// <summary>
    /// What LINQ makes of the source: what the query should hold, and whether it should report a fault
    /// </summary>
    static (IReadOnlyList<string> Held, bool Faulted) Expected(Lambda lambda, IEnumerable<SoakElement> source, SoakValue shared)
    {
        var held = new List<string>();
        var faulted = false;
        if (lambda == Lambda.Projected)
        {
            foreach (var element in source)
                held.Add((element.RankQuietly + shared.Rank).ToString(CultureInfo.InvariantCulture));
            return (held, false);
        }
        foreach (var element in source)
        {
            var rank = element.RankQuietly;
            if (lambda == Lambda.Faulting && rank == shared.Rank)
            {
                faulted = true;
                continue;
            }
            var kept = lambda switch
            {
                Lambda.Faulting => 12 / (rank - shared.Rank) > 1,
                Lambda.Beyond => element.Team.Rank > shared.Rank,
                Lambda.Mixed => rank > 4 ? element.Team.Rank > shared.Rank : rank > shared.Rank,
                _ => rank > shared.Rank
            };
            if (kept)
                held.Add(element.Label);
        }
        return (held, faulted);
    }

    static string? Inconsistency(Built built, Lambda lambda, World world)
    {
        var (expected, expectedFault) = Expected(lambda, world.Source, world.Shared);
        var held = built.Held();
        if (!held.SequenceEqual(expected))
            return $"held {string.Join(",", held)} where the source makes {string.Join(",", expected)}";
        if (built.Faulted() != expectedFault)
            return expectedFault ? "reported no fault" : "reported a fault";
        return null;
    }

    static string Announced(NotifyCollectionChangedEventArgs e) =>
        e.Action switch
        {
            NotifyCollectionChangedAction.Add => $"+{string.Join(",", e.NewItems!.Cast<object>())}@{e.NewStartingIndex}",
            NotifyCollectionChangedAction.Remove => $"-{string.Join(",", e.OldItems!.Cast<object>())}@{e.OldStartingIndex}",
            NotifyCollectionChangedAction.Replace => $"~{string.Join(",", e.OldItems!.Cast<object>())}>{string.Join(",", e.NewItems!.Cast<object>())}@{e.NewStartingIndex}",
            NotifyCollectionChangedAction.Move => $"^{string.Join(",", e.NewItems!.Cast<object>())}@{e.OldStartingIndex}>{e.NewStartingIndex}",
            _ => "reset"
        };

    internal static Plan MakePlan(int seed)
    {
        var random = new Random(seed);
        var lambda = (Lambda)random.Next(5);
        var teams = Enumerable.Range(0, 4).Select(_ => random.Next(10)).ToArray();
        var poolSize = random.Next(3) == 0 ? random.Next(4, 12) : random.Next(12, 80);
        var pool = Enumerable.Range(0, poolSize).Select(_ => (random.Next(10), random.Next(teams.Length))).ToArray();
        var sourceSize = random.Next(2) == 0 ? random.Next(4, 20) : random.Next(20, 70);
        var source = Enumerable.Range(0, sourceSize).Select(_ => random.Next(poolSize)).ToArray();
        var operations = new Operation[operationsPerPlay];
        for (var i = 0; i < operations.Length; ++i)
            operations[i] = random.Next(14) switch
            {
                0 or 1 => new(0, random.Next(-2, 12), 0, 0),
                2 => new(0, random.Next(2) == 0 ? -100 : 100, 0, 0),
                3 or 4 => new(1, random.Next(poolSize), random.Next(10), 0),
                5 => new(2, random.Next(poolSize), random.Next(teams.Length), 0),
                6 => new(3, random.Next(teams.Length), random.Next(10), 0),
                7 => new(4, random.Next(100), random.Next(poolSize), 0),
                8 => new(5, random.Next(100), 0, 0),
                9 => new(6, random.Next(100), random.Next(100), 0),
                10 => new(7, random.Next(100), random.Next(poolSize), 0),
                11 => new(8, random.Next(poolSize), random.Next(4) == 0 ? -1 : random.Next(poolSize), random.Next(4) == 0 ? random.Next(-2, 12) : random.Next(10)),
                _ => new(9, random.Next(4) == 0 ? -1 : random.Next(poolSize), random.Next(10), 0)
            };
        return new(seed, lambda, random.Next(-2, 12), teams, pool, source, operations);
    }

    /// <summary>
    /// Plays a plan's operations on one thread on one path, yielding what it announced, the first time it held other than what LINQ makes of the source, whether it took the direct path, and whether the observer held anything cached once it was disposed of
    /// </summary>
    internal static Played Play(Plan plan, IReadOnlyList<Operation> operations, bool direct)
    {
        var world = new World(plan);
        var observer = new CollectionObserver(new ExpressionObserver(new ExpressionObserverOptions { ObservesElementsDirectly = direct }));
        var log = new StringBuilder();
        string? inconsistency = null;
        var taken = false;
        var sourceQuery = observer.ObserveReadOnlyList(world.Source);
        try
        {
            var built = Build(plan.Lambda, sourceQuery, world.Shared);
            try
            {
                taken = ObservesDirectly(built.Observed);
                (int Target, int Rank)? armed = null;
                built.Changes.CollectionChanged += (_, e) =>
                {
                    log.Append(Announced(e)).Append(' ');
                    if (armed is { } act)
                    {
                        armed = null;
                        world.Set(act.Target, act.Rank);
                    }
                };
                inconsistency = Inconsistency(built, plan.Lambda, world) is { } atStart ? $"at the start, {atStart}" : null;
                for (var i = 0; i < operations.Count; ++i)
                {
                    var operation = operations[i];
                    var count = world.Source.Count;
                    try
                    {
                        switch (operation.Kind)
                        {
                            case 0:
                                world.Shared.Rank = operation.A;
                                break;
                            case 1:
                                world.Pool[operation.A].Rank = operation.B;
                                break;
                            case 2:
                                world.Pool[operation.A].Team = world.Teams[operation.B];
                                break;
                            case 3:
                                world.Teams[operation.A].Rank = operation.B;
                                break;
                            case 4:
                                world.Source.Insert(operation.A % (count + 1), world.Pool[operation.B]);
                                break;
                            case 5 when count > 0:
                                world.Source.RemoveAt(operation.A % count);
                                break;
                            case 6 when count > 1:
                                world.Source.Move(operation.A % count, operation.B % count);
                                break;
                            case 7 when count > 0:
                                world.Source[operation.A % count] = world.Pool[operation.B];
                                break;
                            case 8:
                                var target = operation.B;
                                var rank = operation.C;
                                world.Pool[operation.A].OnNextRankRead(() => world.Set(target, rank));
                                break;
                            case 9:
                                armed = (operation.A, operation.B);
                                break;
                        }
                    }
                    catch (Exception ex)
                    {
                        log.Append("threw ").Append(ex.GetType().Name).Append(' ');
                    }
                    if (operation.Kind < 8)
                    {
                        armed = null;
                        foreach (var element in world.Pool)
                            element.ReadQuietlyNext();
                    }
                    log.Append("| ");
                    if (inconsistency is null && Inconsistency(built, plan.Lambda, world) is { } found)
                        inconsistency = $"after operation {i} ({operation}), {found}";
                }
                log.Append(string.Join(",", built.Held())).Append(built.Faulted() ? " fault" : " no fault");
            }
            finally
            {
                built.Query.Dispose();
            }
        }
        finally
        {
            sourceQuery.Dispose();
        }
        return new(log.ToString(), inconsistency, taken, observer.CachedObservableQueries != 0 || observer.ExpressionObserver.CachedObservableExpressions != 0);
    }

    static string Divergence(string ordinary, string direct)
    {
        var o = ordinary.Split(' ');
        var d = direct.Split(' ');
        var at = 0;
        while (at < o.Length && at < d.Length && o[at] == d[at])
            ++at;
        var from = Math.Max(0, at - 4);
        return $"the ordinary path announced \"{string.Join(" ", o.Skip(from).Take(10))}\" where the direct path announced \"{string.Join(" ", d.Skip(from).Take(10))}\" (word {at})";
    }

    /// <summary>
    /// Why the direct path's play differs from the ordinary path's, or nothing where it does not or the ordinary path itself held other than what LINQ makes of the source
    /// </summary>
    static string? Difference(Played ordinary, Played direct)
    {
        if (ordinary.Inconsistency is not null)
            return null;
        if (direct.Inconsistency is { } inconsistency)
            return $"the direct path {inconsistency}";
        return ordinary.Log == direct.Log ? null : Divergence(ordinary.Log, direct.Log);
    }

    /// <summary>
    /// Takes operations away from a play which differs for as long as it still does, so that what is recorded is as short as it can be made by taking one away at a time
    /// </summary>
    static List<Operation> Shrink(Plan plan, List<Operation> operations)
    {
        for (var pass = 0; pass < 2; ++pass)
        {
            var removedAny = false;
            for (var i = operations.Count - 1; i >= 0; --i)
            {
                var fewer = new List<Operation>(operations);
                fewer.RemoveAt(i);
                if (Difference(Play(plan, fewer, false), Play(plan, fewer, true)) is not null)
                {
                    operations = fewer;
                    removedAny = true;
                }
            }
            if (!removedAny)
                break;
        }
        return operations;
    }

    internal static Outcome OneThread(int seed)
    {
        var plan = MakePlan(seed);
        var faults = new List<string>();
        Played ordinary, direct;
        try
        {
            ordinary = Play(plan, plan.Operations, false);
            direct = Play(plan, plan.Operations, true);
        }
        catch (Exception ex)
        {
            faults.Add($"{ex.GetType().Name} playing {plan.Lambda}");
            return new("one thread", null, false, false, faults, false, false);
        }
        var scenario = $"one thread, {plan.Lambda}";
        var difference = Difference(ordinary, direct);
        string? mismatch = null;
        if (difference is not null)
        {
            var shortest = Shrink(plan, [.. plan.Operations]);
            var replayed = Difference(Play(plan, shortest, false), Play(plan, shortest, true)) ?? difference;
            mismatch = $"seed {seed}, {scenario}: {replayed}. Replay (`--soak-replay {seed}` plays the whole seed): {plan.Describe(shortest)}";
        }
        return new(scenario, mismatch, ordinary.Inconsistency is not null, !direct.Taken, faults, ordinary.Leaked || direct.Leaked, false);
    }

    /// <summary>
    /// Changes the shared value, ranks, teams and the source on four threads at once on one path, in bursts of a few changes each which all start together, a handler changing ranks as elements leave, and yields the first burst after which the query held other than what LINQ makes of the source, whether it took the direct path, whether a thread failed to finish a burst, and whether the observer held anything cached once it was disposed of
    /// </summary>
    static (string? Inconsistency, bool Taken, bool Stalled, bool Leaked) PlayThreads(Plan plan, bool direct, ConcurrentBag<string> faults)
    {
        var world = new World(plan);
        var observer = new CollectionObserver(new ExpressionObserver(new ExpressionObserverOptions { ObservesElementsDirectly = direct }));
        var sourceQuery = observer.ObserveReadOnlyList(world.Source);
        var built = Build(plan.Lambda, sourceQuery, world.Shared);
        var taken = ObservesDirectly(built.Observed);
        var budget = 0;
        built.Changes.CollectionChanged += (_, e) =>
        {
            if (e.Action == NotifyCollectionChangedAction.Remove && e.OldItems![0] is SoakElement removed && removed.Label.Length % 2 == 0 && Interlocked.Decrement(ref budget) >= 0)
                world.Pool[(removed.Label.GetHashCode(StringComparison.Ordinal) & int.MaxValue) % world.Pool.Length].Rank = budget % 10;
        };
        var randoms = Enumerable.Range(0, 4).Select(i => new Random(HashCode.Combine(plan.Seed, i))).ToArray();
        var changes = new Action<Random>[]
        {
            random => world.Shared.Rank = random.Next(5) == 0 ? (random.Next(2) == 0 ? -100 : 100) : random.Next(-2, 12),
            random => world.Pool[random.Next(world.Pool.Length)].Rank = random.Next(10),
            random =>
            {
                var count = world.Source.Count;
                switch (random.Next(4))
                {
                    case 0:
                        world.Source.Insert(random.Next(count + 1), world.Pool[random.Next(world.Pool.Length)]);
                        break;
                    case 1 when count > 0:
                        world.Source.RemoveAt(random.Next(count));
                        break;
                    case 2 when count > 1:
                        world.Source.Move(random.Next(count), random.Next(count));
                        break;
                    case 3 when count > 0:
                        world.Source[random.Next(count)] = world.Pool[random.Next(world.Pool.Length)];
                        break;
                }
            },
            random =>
            {
                if (random.Next(2) == 0)
                    world.Teams[random.Next(world.Teams.Length)].Rank = random.Next(10);
                else
                    world.Pool[random.Next(world.Pool.Length)].Team = world.Teams[random.Next(world.Teams.Length)];
            }
        };
        using var gate = new Barrier(5);
        var stop = 0;
        var threads = new Thread[4];
        for (var t = 0; t < threads.Length; ++t)
        {
            var random = randoms[t];
            var change = changes[t];
            threads[t] = new Thread(() =>
            {
                while (gate.SignalAndWait(joinPatience) && Volatile.Read(ref stop) == 0)
                {
                    try
                    {
                        for (int i = 0, burst = random.Next(1, 4); i < burst; ++i)
                            change(random);
                    }
                    catch (Exception ex)
                    {
                        faults.Add(ex.GetType().Name);
                    }
                    if (!gate.SignalAndWait(joinPatience))
                        break;
                }
            }) { IsBackground = true };
            threads[t].Start();
        }
        string? inconsistency = null;
        var stalled = false;
        for (var burst = 0; burst < bursts && inconsistency is null; ++burst)
        {
            Volatile.Write(ref budget, 2);
            if (!gate.SignalAndWait(joinPatience) || !gate.SignalAndWait(joinPatience))
            {
                stalled = true;
                break;
            }
            if (Inconsistency(built, plan.Lambda, world) is { } found)
                inconsistency = $"after burst {burst}, {found}";
        }
        Volatile.Write(ref stop, 1);
        if (stalled)
            return ("a thread did not finish a burst", taken, true, false);
        gate.SignalAndWait(joinPatience);
        foreach (var thread in threads)
            thread.Join(joinPatience);
        built.Query.Dispose();
        sourceQuery.Dispose();
        return (inconsistency, taken, false, observer.CachedObservableQueries != 0 || observer.ExpressionObserver.CachedObservableExpressions != 0);
    }

    internal static Outcome Threads(int seed)
    {
        var plan = MakePlan(seed);
        var faults = new ConcurrentBag<string>();
        var scenario = $"threads, {plan.Lambda}";
        var ordinary = PlayThreads(plan, false, faults);
        var direct = PlayThreads(plan, true, faults);
        var mismatch = ordinary.Inconsistency is null && direct.Inconsistency is { } found ? $"seed {seed}, {scenario}: the direct path {found}, once every thread had finished the burst (threads interleave differently from one play to the next, so the seed sets the operations and not their order). World: {plan.Describe([])}" : null;
        return new(scenario, mismatch, ordinary.Inconsistency is not null, !direct.Taken, [.. faults], ordinary.Leaked || direct.Leaked, ordinary.Stalled || direct.Stalled);
    }

    /// <summary>
    /// Plays a seed's operations on one thread on both paths and writes what each announced and where they part
    /// </summary>
    internal static void Replay(int seed)
    {
        var plan = MakePlan(seed);
        var ordinary = Play(plan, plan.Operations, false);
        var direct = Play(plan, plan.Operations, true);
        Console.WriteLine(plan.Describe(plan.Operations));
        Console.WriteLine();
        Console.WriteLine($"ordinary: {ordinary.Log}");
        Console.WriteLine($"ordinary consistency: {ordinary.Inconsistency ?? "held what the source makes throughout"}");
        Console.WriteLine();
        Console.WriteLine($"direct ({(direct.Taken ? "taken" : "not taken")}): {direct.Log}");
        Console.WriteLine($"direct consistency: {direct.Inconsistency ?? "held what the source makes throughout"}");
        Console.WriteLine();
        Console.WriteLine(Difference(ordinary, direct) ?? (ordinary.Inconsistency is null ? "no difference" : "the ordinary path held other than what the source makes, so a difference would not count"));
    }
}
