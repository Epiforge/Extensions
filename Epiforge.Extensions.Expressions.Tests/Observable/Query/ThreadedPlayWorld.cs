namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// An element of a threaded play, which any thread may change at any time
/// </summary>
public sealed class PlayedPiece(int id, int value) :
    INotifyPropertyChanged
{
    PlayedPiece? partner;
    int value = value;

    /// <summary>
    /// Gets the value, having first had the thread reading it take up a query of a source which another thread is building over
    /// </summary>
    public int Crossing
    {
        get
        {
            Crosses?.Invoke();
            return Value;
        }
    }

    internal Action? Crosses { get; set; }

    public int Id =>
        id;

    public PlayedPiece[] Pair =>
        [this];

    public PlayedPiece Partner
    {
        get => Volatile.Read(ref partner) ?? this;
        set
        {
            Interlocked.Exchange(ref partner, value);
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Partner)));
        }
    }

    public int Value
    {
        get
        {
            PlayedThreads.Stagger();
            return Volatile.Read(ref value);
        }
        set
        {
            Interlocked.Exchange(ref this.value, value);
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Value)));
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public override string ToString() =>
        $"{id}";
}

/// <summary>
/// What a threaded play changes: two lists and a dictionary, each changed by one thread alone, whose elements never overlap, and a list of queries of the play for a flattening to flatten
/// </summary>
sealed class PlayedWorld
{
    internal PlayedWorld(int seed)
    {
        var random = new Random(seed);
        Pieces = [.. Enumerable.Range(0, 36).Select(id => new PlayedPiece(id, random.Next(100)))];
        First = [.. Pieces[..8]];
        Second = [.. Pieces[12..18]];
        Table = new(Pieces[24..30].ToDictionary(piece => piece.Id));
    }

    internal readonly ObservableRangeCollection<IEnumerable<PlayedPiece>> Chosen = [];
    internal readonly ObservableRangeCollection<PlayedPiece> First;
    internal readonly PlayedPiece[] Pieces;
    internal readonly ObservableRangeCollection<PlayedPiece> Second;
    internal readonly ObservableDictionary<int, PlayedPiece> Table;

    /// <summary>
    /// Changes a list in one of the ways a list can be, holding no element twice
    /// </summary>
    internal static void Change<T>(ObservableRangeCollection<T> list, IReadOnlyList<T> pool, Random random)
    {
        var others = pool.Where(element => !list.Contains(element)).ToList();
        var count = list.Count;
        switch (random.Next(8))
        {
            case 0 or 1 when others.Count > 0:
                list.Insert(random.Next(count + 1), others[random.Next(others.Count)]);
                break;
            case 2 or 3 when count > 0:
                list.RemoveAt(random.Next(count));
                break;
            case 4 when count > 0 && others.Count > 0:
                list[random.Next(count)] = others[random.Next(others.Count)];
                break;
            case 5 when count > 1:
                list.Move(random.Next(count), random.Next(count));
                break;
            case 6 when others.Count > 1:
                list.AddRange(others.Take(2));
                break;
            case 7:
                list.Reset([.. list.Where((_, index) => index % 2 == 0), .. others.Take(2)]);
                break;
        }
    }

    internal void ChangeTable(Random random)
    {
        var piece = Pieces[24 + random.Next(12)];
        if (random.Next(20) == 0)
            Table.Clear();
        else if (!Table.ContainsKey(piece.Id))
            Table.Add(piece.Id, piece);
        else if (random.Next(2) == 0)
            Table.Remove(piece.Id);
        else
            Table[piece.Id] = Pieces[24 + random.Next(12)];
    }
}

/// <summary>
/// What a query of a threaded play yields
/// </summary>
enum PlayedShape
{
    Pieces,
    Groups,
    Pairs,
    Scalar
}

/// <summary>
/// An operator of a threaded play
/// </summary>
sealed record PlayedStage(string Name, PlayedShape Takes, PlayedShape Gives, Func<object, object?, object> Make)
{
    internal bool LosesOrder { get; init; }
    internal bool LosesUniqueness { get; init; }
    internal bool NeedsOrder { get; init; }
    internal bool NeedsUniqueness { get; init; }
    internal bool Orders { get; init; }
    internal bool TakesTwo { get; init; }

    static IObservableDictionaryQuery<int, PlayedPiece> Pairs(object source) =>
        (IObservableDictionaryQuery<int, PlayedPiece>)source;

    static IObservableCollectionQuery<PlayedPiece> Pieces(object source) =>
        (IObservableCollectionQuery<PlayedPiece>)source;

    static IObservableCollectionQuery<IObservableGrouping<int, PlayedPiece>> Groups(object source) =>
        (IObservableCollectionQuery<IObservableGrouping<int, PlayedPiece>>)source;

    internal static readonly PlayedStage[] All =
    [
        new("filter", PlayedShape.Pieces, PlayedShape.Pieces, (source, _) => Pieces(source).ObserveWhere(piece => piece.Value % 3 != 1)),
        new("filter high", PlayedShape.Pieces, PlayedShape.Pieces, (source, _) => Pieces(source).ObserveWhere(piece => piece.Value > 40)),
        new("projection", PlayedShape.Pieces, PlayedShape.Pieces, (source, _) => Pieces(source).ObserveSelect(piece => piece.Partner)) { LosesUniqueness = true },
        new("ordering", PlayedShape.Pieces, PlayedShape.Pieces, (source, _) => Pieces(source).ObserveOrderBy((piece => piece.Value, false), (piece => piece.Id, false))) { Orders = true },
        new("ordering", PlayedShape.Pieces, PlayedShape.Pieces, (source, _) => Pieces(source).ObserveOrderBy((piece => piece.Value, true), (piece => piece.Id, true))) { Orders = true },
        new("distinct", PlayedShape.Pieces, PlayedShape.Pieces, (source, _) => Pieces(source).ObserveDistinct()) { LosesOrder = true },
        new("flattening", PlayedShape.Pieces, PlayedShape.Pieces, (source, _) => Pieces(source).ObserveSelectMany(piece => piece.Pair)),
        new("take", PlayedShape.Pieces, PlayedShape.Pieces, (source, _) => Pieces(source).ObserveTake(3)) { NeedsOrder = true, NeedsUniqueness = true },
        new("concatenation", PlayedShape.Pieces, PlayedShape.Pieces, (source, second) => Pieces(source).ObserveConcat(Pieces(second!))) { LosesUniqueness = true, TakesTwo = true },
        new("grouping", PlayedShape.Pieces, PlayedShape.Groups, (source, _) => Pieces(source).ObserveGroupBy(piece => piece.Value % 3)),
        new("dictionary", PlayedShape.Pieces, PlayedShape.Pairs, (source, _) => Pieces(source).ObserveToDictionary(piece => piece.Id, piece => piece)) { NeedsUniqueness = true },
        new("lookup", PlayedShape.Pieces, PlayedShape.Scalar, (source, _) => Pieces(source).ObserveToLookup(piece => piece.Value % 3)),
        new("sum", PlayedShape.Pieces, PlayedShape.Scalar, (source, _) => Pieces(source).ObserveSum(piece => piece.Value)),
        new("aggregate", PlayedShape.Pieces, PlayedShape.Scalar, (source, _) => Pieces(source).ObserveAggregate(() => 0, (total, piece) => total + piece.Id, total => total)),
        new("filter of groups", PlayedShape.Groups, PlayedShape.Groups, (source, _) => Groups(source).ObserveWhere(group => group.Key != 1)),
        new("flattening of groups", PlayedShape.Groups, PlayedShape.Pieces, (source, _) => Groups(source).ObserveSelectMany(group => group)) { LosesOrder = true },
        new("filter of pairs", PlayedShape.Pairs, PlayedShape.Pairs, (source, _) => Pairs(source).ObserveWhere((id, piece) => piece.Value % 3 != 1)),
        new("projection of pairs", PlayedShape.Pairs, PlayedShape.Pairs, (source, _) => Pairs(source).ObserveSelect((id, piece) => id, (id, piece) => piece.Partner)),
        new("values", PlayedShape.Pairs, PlayedShape.Pieces, (source, _) => Pairs(source).ObserveToCollection((id, piece) => piece)) { LosesOrder = true, LosesUniqueness = true },
        new("aggregate of pairs", PlayedShape.Pairs, PlayedShape.Scalar, (source, _) => Pairs(source).ObserveAggregate(() => 0, (total, id, piece) => total + id, total => total))
    ];
}

/// <summary>
/// A query of a threaded play as it's described, which can be built by any observer
/// </summary>
sealed class PlayedQuery
{
    PlayedQuery(string name, PlayedShape shape, Func<PlayedGraph, object> make)
    {
        Name = name;
        Shape = shape;
        Make = make;
    }

    internal readonly Func<PlayedGraph, object> Make;
    internal readonly string Name;
    internal readonly PlayedShape Shape;
    internal bool IsOfChosen { get; private init; }
    internal bool IsOrdered { get; private init; }
    internal bool IsUnique { get; private init; }

    internal static PlayedQuery Chosen() =>
        new("flattening of queries", PlayedShape.Pieces, graph => graph.Keep(graph.Observer.ObserveReadOnlyList(graph.World.Chosen)).ObserveSelectMany(query => query)) { IsOfChosen = true };

    internal static PlayedQuery[] Roots() =>
    [
        new("first", PlayedShape.Pieces, graph => graph.Observer.ObserveReadOnlyList(graph.World.First)) { IsOrdered = true, IsUnique = true },
        new("second", PlayedShape.Pieces, graph => graph.Observer.ObserveReadOnlyList(graph.World.Second)) { IsOrdered = true, IsUnique = true },
        new("table", PlayedShape.Pairs, graph => graph.Observer.ObserveReadOnlyDictionary(graph.World.Table)) { IsUnique = true }
    ];

    /// <summary>
    /// Describes a query which one of the operators makes of one of the queries specified, or yields a null reference where the one drawn takes no such query
    /// </summary>
    internal static PlayedQuery? Over(IReadOnlyList<PlayedQuery> queries, Random random)
    {
        var source = queries[random.Next(queries.Count)];
        var stage = PlayedStage.All[random.Next(PlayedStage.All.Length)];
        return Over(stage, source, stage.TakesTwo ? queries[random.Next(queries.Count)] : null);
    }

    /// <summary>
    /// Describes the query which the operator named makes of those specified
    /// </summary>
    internal static PlayedQuery Over(string name, PlayedQuery source, PlayedQuery? second = null) =>
        Over(PlayedStage.All.First(stage => stage.Name == name), source, second) ?? throw new NotSupportedException();

    static PlayedQuery? Over(PlayedStage stage, PlayedQuery source, PlayedQuery? second)
    {
        if (stage.Takes != source.Shape || stage.NeedsOrder && !source.IsOrdered || stage.NeedsUniqueness && !source.IsUnique || second is not null && second.Shape != stage.Takes)
            return null;
        return new($"{stage.Name}({source.Name}{(second is null ? "" : $", {second.Name}")})", stage.Gives, graph => stage.Make(graph.Of(source), second is null ? null : graph.Of(second)))
        {
            IsOfChosen = source.IsOfChosen || second is { IsOfChosen: true },
            IsOrdered = stage.Orders || source.IsOrdered && !stage.LosesOrder && second is not { IsOrdered: false },
            IsUnique = source.IsUnique && !stage.LosesUniqueness
        };
    }

    /// <summary>
    /// Writes what a query built from this description holds, in its order where its order says anything
    /// </summary>
    internal string Text(object query)
    {
        static string sorted(IEnumerable<string> elements) =>
            string.Join(",", elements.OrderBy(element => element, StringComparer.Ordinal));
        static string group(IObservableGrouping<int, PlayedPiece> group) =>
            $"{group.Key}:({sorted(group.Select(piece => $"{piece}"))})";
        return query switch
        {
            IObservableLookupQuery<int, PlayedPiece> lookup => $"{lookup.OperationFault?.GetType().Name}{sorted(lookup.Keys.Select(key => lookup.TryGetValue(key, out var found) && found.Count > 0 ? group(found) : null).OfType<string>())}",
            IObservableCollectionQuery<PlayedPiece> pieces => $"{pieces.OperationFault?.GetType().Name}{pieces.Count}:{(IsOrdered ? string.Join(",", pieces) : sorted(pieces.Select(piece => $"{piece}")))}",
            IObservableCollectionQuery<IObservableGrouping<int, PlayedPiece>> groups => $"{groups.OperationFault?.GetType().Name}{sorted(groups.Select(group))}",
            IObservableDictionaryQuery<int, PlayedPiece> pairs => $"{pairs.OperationFault?.GetType().Name}{pairs.Count}:{sorted(pairs.Select(pair => $"{pair.Key}={pair.Value}"))}",
            IObservableScalarQuery<int> scalar => $"{scalar.Evaluation.Fault?.GetType().Name}{scalar.Evaluation.Result}",
            _ => throw new NotSupportedException()
        };
    }

    public override string ToString() =>
        Name;
}

/// <summary>
/// The queries of a threaded play which one observer has built, over those of another graph where there is one
/// </summary>
sealed class PlayedGraph(CollectionObserver observer, PlayedWorld world, PlayedGraph? under = null) :
    IDisposable
{
    readonly Dictionary<PlayedQuery, object> built = [];
    readonly List<IDisposable> kept = [];

    internal IReadOnlyDictionary<PlayedQuery, object> Built =>
        built;

    internal CollectionObserver Observer =>
        observer;

    internal PlayedWorld World =>
        world;

    public void Dispose()
    {
        for (var i = kept.Count - 1; i >= 0; --i)
            kept[i].Dispose();
        kept.Clear();
    }

    /// <summary>
    /// Disposes of every query of the graph in an order drawn, so that some are let go of before those built over them
    /// </summary>
    internal void Dispose(Random random)
    {
        while (kept.Count > 0)
        {
            var index = random.Next(kept.Count);
            var query = kept[index];
            kept.RemoveAt(index);
            query.Dispose();
        }
    }

    internal T Keep<T>(T query)
        where T : IDisposable
    {
        kept.Add(query);
        return query;
    }

    internal object Of(PlayedQuery query)
    {
        if (under is not null && under.built.TryGetValue(query, out var made) || built.TryGetValue(query, out made))
            return made;
        made = query.Make(this);
        Keep((IDisposable)made);
        built.Add(query, made);
        return made;
    }
}

/// <summary>
/// A listener of a query of a threaded play, keeping a list from what it is told and nothing else
/// </summary>
sealed class PlayedListener
{
    internal PlayedListener(PlayedQuery description, object query, Action<string, string> fail)
    {
        this.description = description;
        this.query = query;
        switch (query)
        {
            case IObservableDictionaryQuery<int, PlayedPiece> pairs when description.Shape is PlayedShape.Pairs:
                var copy = pairs.ToDictionary(pair => pair.Key, pair => pair.Value);
                ((INotifyDictionaryChanged<int, PlayedPiece>)pairs).DictionaryChanged += (_, e) =>
                {
                    try
                    {
                        if (e.Action is NotifyDictionaryChangedAction.Reset)
                            copy = pairs.ToDictionary(pair => pair.Key, pair => pair.Value);
                        else
                        {
                            foreach (var pair in e.OldItems)
                                if (!copy.TryGetValue(pair.Key, out var value) || !ReferenceEquals(value, pair.Value) || !copy.Remove(pair.Key))
                                    fail("a listener was told of what it couldn't follow", $"{description}, told that {pair.Key} with {pair.Value} left, hasn't it");
                            foreach (var pair in e.NewItems)
                                copy.Add(pair.Key, pair.Value);
                        }
                    }
                    catch (ArgumentException ex)
                    {
                        fail("a listener was told of what it couldn't follow", $"{description}: {ex.Message}");
                    }
                };
                held = () => string.Join(",", copy.Select(pair => $"{pair.Key}={pair.Value}").OrderBy(text => text, StringComparer.Ordinal));
                holds = () => string.Join(",", pairs.Select(pair => $"{pair.Key}={pair.Value}").OrderBy(text => text, StringComparer.Ordinal));
                break;
            case IObservableScalarQuery<int> scalar:
                var told = scalar.Evaluation.Result;
                scalar.PropertyChanged += (_, e) =>
                {
                    if (e.PropertyName is nameof(scalar.Evaluation))
                        told = scalar.Evaluation.Result;
                };
                held = () => $"{told}";
                holds = () => $"{scalar.Evaluation.Result}";
                break;
            default:
                var mirror = new AnnouncementMirror<object>(Each(query), element => $"{element}");
                ((INotifyCollectionChanged)query).CollectionChanged += (_, e) => mirror.Apply(e, Each(query));
                held = () => mirror.Divergence ?? string.Join(",", mirror.Items.Select(Describe));
                holds = () => string.Join(",", Each(query).Select(Describe));
                break;
        }
    }

    readonly PlayedQuery description;
    readonly Func<string> held;
    readonly Func<string> holds;
    readonly object query;

    static string Describe(object element) =>
        element is IObservableGrouping<int, PlayedPiece> group ? $"group {group.Key}" : $"{element}";

    static IEnumerable<object> Each(object query)
    {
        foreach (var element in (IEnumerable)query)
            yield return element;
    }

    /// <summary>
    /// Yields what is wrong, once the threads are at rest, with the list kept, or a null reference where nothing is
    /// </summary>
    internal string? Wrong() =>
        query is IObservableLookupQuery<int, PlayedPiece> || (held(), holds()) is var (kept, now) && kept == now ? null : $"{description}: a list kept from what a listener was told holds [{held()}] where the query holds [{holds()}]";
}

/// <summary>
/// Has threads wait for a turn for longer than any handler of a play keeps one, so that none leaves its change behind and goes on to make another, however slow the machine, until disposed of
/// </summary>
sealed class PlayedPatience :
    IDisposable
{
    internal PlayedPatience(TimeSpan patience)
    {
        kept = bound.GetValue(null);
        bound.SetValue(null, patience);
    }

    static readonly FieldInfo bound = typeof(ExpressionObserverOptions).Assembly.GetType("Epiforge.Extensions.Expressions.Observable.Query.QueryTurnSeams")!.GetField("Bound", BindingFlags.Static | BindingFlags.NonPublic)!;
    readonly object? kept;

    public void Dispose() =>
        bound.SetValue(null, kept);
}

/// <summary>
/// The changes which queries of a threaded play have been handed and have yet to take, read where the library keeps them
/// </summary>
sealed class PlayedQueues
{
    internal PlayedQueues(int most, params object[] queries)
    {
        this.most = most;
        foreach (var query in queries)
        {
            var built = Field(query, "query")?.GetValue(query) ?? query;
            if (Field(built, "turn")?.GetValue(built) is { } turn && Field(turn, "inbox") is { } inbox)
                kept.Add((query, () => inbox.GetValue(turn) as ICollection));
            foreach (var name in new[] { "pending", "held" })
                if (Field(built, name) is { } pending && pending.FieldType.Name.StartsWith("ConcurrentQueue", StringComparison.Ordinal))
                    kept.Add((query, () => pending.GetValue(built) as ICollection));
        }
    }

    readonly List<(object Query, Func<ICollection?> Queue)> kept = [];
    int longest;
    readonly int most;

    /// <summary>
    /// The longest any queue has been seen to be in any play
    /// </summary>
    internal static int LongestOfAll;

    internal int Count =>
        kept.Count;

    static FieldInfo? Field(object of, string name)
    {
        for (var type = of.GetType(); type is not null; type = type.BaseType)
            if (type.GetField(name, BindingFlags.DeclaredOnly | BindingFlags.Instance | BindingFlags.NonPublic) is { } field)
                return field;
        return null;
    }

    /// <summary>
    /// Notes how long the queues are, on any thread
    /// </summary>
    internal void Look()
    {
        foreach (var (_, queue) in kept)
            if (queue()?.Count is { } count)
            {
                if (count > Volatile.Read(ref longest))
                    Volatile.Write(ref longest, count);
                if (count > Volatile.Read(ref LongestOfAll))
                    Volatile.Write(ref LongestOfAll, count);
            }
    }

    /// <summary>
    /// Yields what is wrong, once the threads are at rest, with how long the queues became or what is left in them, or a null reference where nothing is
    /// </summary>
    internal PlayedFault? Wrong()
    {
        if (longest > most)
            return new("more changes were queued at once than the threads can hand", $"{longest}, where {most} is the most expected");
        foreach (var (query, queue) in kept)
            if (queue() is { Count: > 0 } left)
                return new("a change was left queued once the threads had ended", $"{left.Count} of {query.GetType().Name.Split('`')[0]}");
        return null;
    }
}

/// <summary>
/// What a threaded play found wrong: the kind of fault, by which failures are counted, and what was seen
/// </summary>
sealed record PlayedFault(string Kind, string Seen);

/// <summary>
/// The threads of a play, run a round at a time, each taking steps until its round is over, and let go of where none has taken one for longer than a step can take
/// </summary>
static class PlayedThreads
{
    /// <summary>
    /// How long every thread may go without ending a step before they are taken to wait for each other for good
    /// </summary>
    static readonly TimeSpan bound = TimeSpan.FromSeconds(5);

    static bool isPastFreeing;

    [ThreadStatic]
    static string? doing;
    [ThreadStatic]
    static int staggering;

    /// <summary>
    /// Whether threads of a play were left waiting for each other, no interrupt having ended their wait, among which nothing played after could be trusted
    /// </summary>
    internal static bool IsPastFreeing =>
        Volatile.Read(ref isPastFreeing);

    /// <summary>
    /// Notes what the calling thread is about to do, for the report of a play it goes wrong in
    /// </summary>
    internal static void Doing(string step) =>
        doing = step;

    /// <summary>
    /// Gives the calling thread's place up now and then, as a thread reads an element, so that threads meet part way through what they do more often than they would
    /// </summary>
    internal static void Stagger()
    {
        if (staggering > 0 && ++staggering % 23 == 0)
            Thread.Yield();
    }

    /// <summary>
    /// Runs a round of the steps specified, one after another on a thread for each, yielding the exceptions which reached them, or that they came to wait for each other for good
    /// </summary>
    internal static List<PlayedFault> Run(int steps, int seed, params Action<Random>[] threads) =>
        Run(steps, seed, null, threads);

    /// <summary>
    /// Runs a round as the other does, looking all the while at how long the queues specified are
    /// </summary>
    internal static List<PlayedFault> Run(int steps, int seed, PlayedQueues? queues, params Action<Random>[] threads)
    {
        var faults = new List<PlayedFault>();
        var taken = 0;
        var start = new Barrier(threads.Length);
        var running = threads.Select((step, index) => new Thread(() =>
        {
            staggering = index + 1;
            var random = new Random(seed * 31 + index);
            start.SignalAndWait();
            try
            {
                for (var i = 0; i < steps; ++i)
                {
                    step(random);
                    Interlocked.Increment(ref taken);
                }
            }
            catch (Exception ex)
            {
                lock (faults)
                    faults.Add(new(ex is ThreadInterruptedException ? interrupted : $"a thread was thrown {ex.GetType().Name}", $"as it was to {doing}: {ex.Message} {string.Join(" < ", (ex.StackTrace ?? "").Split('\n').Where(line => line.Contains("Epiforge", StringComparison.Ordinal)).Take(5).Select(line => line.Trim().Split(" in ")[0]))}"));
            }
        })
        { IsBackground = true }).ToList();
        foreach (var thread in running)
            thread.Start();
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var seen = 0;
        while (running.Any(thread => !thread.Join(queues is null ? 5 : 1)))
        {
            queues?.Look();
            if (Volatile.Read(ref taken) is var now && now != seen)
            {
                seen = now;
                clock.Restart();
            }
            if (clock.Elapsed < bound)
                continue;
            foreach (var thread in running)
                if (thread.IsAlive)
                {
                    thread.Interrupt();
                    thread.Join(TimeSpan.FromMilliseconds(500));
                }
            var freeing = System.Diagnostics.Stopwatch.StartNew();
            while (freeing.Elapsed < bound && running.Any(thread => !thread.Join(10)))
                continue;
            if (running.Count(thread => thread.IsAlive) is > 0 and var left)
            {
                Volatile.Write(ref isPastFreeing, true);
                return [new(WaitedForGood, $"{left} of {running.Count} threads went on waiting once they were interrupted, so nothing more is played")];
            }
            lock (faults)
            {
                var frozen = string.Join("; ", faults.Where(fault => fault.Kind is interrupted).Select(fault => fault.Seen));
                return [new(WaitedForGood, frozen), .. faults.Where(fault => fault.Kind is not interrupted)];
            }
        }
        lock (faults)
        {
            if (faults.Count == 0 && queues?.Wrong() is { } wrong)
                faults.Add(wrong);
            return [.. faults];
        }
    }

    const string interrupted = "interrupted";

    internal const string WaitedForGood = "the threads waited for each other for good";
}
