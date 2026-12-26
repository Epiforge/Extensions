namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// Plays drawn from a seed, in which threads build, change and dispose of queries at once, each checked whenever its threads come to rest: every query holds what one built afresh by another observer does, every listener's list, kept from what it was told, is what the query holds, a handler reads its own change, nothing is thrown or reported, and the threads never come to wait for each other for good
/// </summary>
/// <remarks>
/// <para>The seed decides what is built and the steps each thread draws, not how the threads interleave, so a seed which failed is replayed more than once. Set <c>EPIFORGE_THREADED_PLAYS</c> to the kind of play, the first seed, how many seeds, and how many times to play each, as in <c>changes 112 1 50</c>, or to <c>all 1 1000 1</c>, and run <see cref="AsManyPlaysAsAreAskedFor"/>, which counts what it finds by its kind and ends early at threads no interrupt frees.</para>
/// <para><see cref="ThreadsLeaveEveryQueryRight"/> plays only what the library promises and keeps: <c>answers</c>, <c>brief</c>, <c>builds</c> and <c>waits</c>. The others say which promise they play and how the library falls short of it.</para>
/// <para>The plays of <c>reads</c> are those of <c>answers</c> whose handlers also read what they changed, and are played only as they are asked for, since what a handler reads of a change another is still bringing is not promised. The plays of <c>waits</c> have threads wait far longer for a turn than they do elsewhere, so that a queue which outgrows the threads is a fault however slow the machine.</para>
/// <para>What the library is known not to do is left out of what is drawn, rather than drawn and passed over:</para>
/// <list type="bullet">
/// <item>A thread whose change was handed to another reads a query before it shows that change. No thread reads a query at work but a handler reading the query telling it.</item>
/// <item>A query told of a change after a handler which made another. Where handlers change the list or its elements, no other query which stands is built over the source, though one may be built over it and let go of meanwhile, nor over what is between it and the query telling them, and a filter or projection building an observation of each element has no handler after the one which changes elements, which would be told of the later change first.</item>
/// <item>Handlers of two queries which change what each other's reads. One query's handlers change elements in a play, and nothing it is built over reads what they change.</item>
/// <item>A handler of a filter or projection building an observation of each element which changes the list, or anything as a dictionary's query tells it. Handlers change lists as orderings tell them, or any query observing its elements directly.</item>
/// <item>A handler which waits for another thread where the thread telling it began by changing the list, whose change is announced with what the other would wait for held. Handlers wait only where an element was changed first.</item>
/// <item>A getter which waits for another thread as a change is taken. Getters take up other queries only in plays which change nothing.</item>
/// <item>A flattening which flattens another and holds one sequence in several places. A query is chosen once at a time, and none over a flattening of queries is chosen.</item>
/// <item>A part taken of a concatenation whose sides share elements. A part is taken only of what holds nothing twice.</item>
/// <item>Faults, values the library makes and disposes of, sources changed by several threads at once, and sequences other than queries which change as a flattening first reads them. None is drawn.</item>
/// </list>
/// </remarks>
[DoNotParallelize]
public class ThreadedPlays
{
    const string answers = "answers";
    const string brief = "brief";
    const string builds = "builds";
    const string changes = "changes";
    const string flattenings = "flattenings";
    const string handlers = "handlers";
    const string reads = "reads";
    const string variable = "EPIFORGE_THREADED_PLAYS";
    const string waits = "waits";

    /// <summary>
    /// The most changes a queue may hold at once, several for each thread of a play
    /// </summary>
    const int most = 64;

    [ThreadStatic]
    static int nested;
    [ThreadStatic]
    static bool isCrossing;
    /// <summary>
    /// The elements which the calling thread is part way through changing, the outermost first, none of which a query need show until the setter returns
    /// </summary>
    [ThreadStatic]
    static List<PlayedPiece>? underWay;

    public TestContext TestContext { get; set; } = null!;

    static CollectionObserver Observer(int seed, Action<string, string> fail)
    {
        var observer = new CollectionObserver(new ExpressionObserver(new ExpressionObserverOptions { ObservesElementsDirectly = seed % 2 == 1 }));
        observer.UnhandledException += (_, e) =>
        {
            e.Handled = true;
            if (e.Exception is not ThreadInterruptedException)
                fail($"{e.Kind} was reported", $"{e.Exception.GetType().Name}: {e.Exception.Message}");
        };
        return observer;
    }

    /// <summary>
    /// Compares every query with the same query built afresh, yielding the first which differs, those before it being what it may be built over
    /// </summary>
    static PlayedFault? Differing(PlayedWorld world, int seed, IEnumerable<KeyValuePair<PlayedQuery, object>> queries)
    {
        using var afresh = new PlayedGraph(Observer(seed, static (_, _) => { }), world);
        foreach (var (description, query) in queries)
            if (description.Text(query) is var held && description.Text(afresh.Of(description)) is var made && held != made)
                return new($"{description.Name.Split('(')[0]} held something else than one built afresh", $"{description} holds [{held}] where one built afresh holds [{made}]");
        return null;
    }

    /// <summary>
    /// Plays the kind of play and the seed specified, yielding what went wrong in the first round where anything did, or only that its threads waited for each other for good where they did, letting go of them having spoiled what they were building
    /// </summary>
    static List<PlayedFault> Play(string kind, int seed, int repeat)
    {
        var faults = new List<PlayedFault>();
        void fail(string fault, string seen)
        {
            lock (faults)
                if (faults.Count < 8)
                    faults.Add(new(fault, seen));
        }
        var rounds = kind switch
        {
            answers => PlayAnswers(seed, repeat, false, fail),
            brief => PlayBrief(seed, repeat, fail),
            builds => PlayBuilds(seed, repeat, fail),
            handlers => PlayHandlers(seed, repeat, fail),
            reads => PlayAnswers(seed, repeat, true, fail),
            waits => PlayWaits(seed, repeat, fail),
            _ => PlayChanges(seed, repeat, kind is flattenings, fail)
        };
        using var patience = kind is waits ? new PlayedPatience(TimeSpan.FromSeconds(2)) : null;
        foreach (var round in rounds)
        {
            if (round.FirstOrDefault(fault => fault.Kind.StartsWith(PlayedThreads.WaitedForGood, StringComparison.Ordinal)) is { } frozen)
                return [frozen];
            foreach (var fault in round)
                fail(fault.Kind, fault.Seen);
            lock (faults)
                if (faults.Count > 0)
                    return [.. faults];
        }
        return [];
    }

    /// <summary>
    /// Threads build queries over each other's sources, whose elements take up a query of another source as they are read, while nothing changes
    /// </summary>
    static IEnumerable<IReadOnlyList<PlayedFault>> PlayBuilds(int seed, int repeat, Action<string, string> fail)
    {
        var world = new PlayedWorld(seed);
        var observer = Observer(seed, fail);
        var first = observer.ObserveReadOnlyList(world.First);
        var second = observer.ObserveReadOnlyList(world.Second);
        var table = observer.ObserveReadOnlyDictionary(world.Table);
        var crossing = 0;
        void cross(int own)
        {
            if (isCrossing || Random.Shared.Next(4) != 0)
                return;
            isCrossing = true;
            try
            {
                Interlocked.Increment(ref crossing);
                var wait = new SpinWait();
                for (var i = 0; i < 200 && Volatile.Read(ref crossing) < 2; ++i)
                    wait.SpinOnce(-1);
                switch ((own + 1 + Random.Shared.Next(2)) % 3)
                {
                    case 0:
                        first.ObserveCount().Dispose();
                        break;
                    case 1:
                        second.ObserveSelect(piece => piece.Id).Dispose();
                        break;
                    default:
                        table.ObserveCount().Dispose();
                        break;
                }
                Interlocked.Decrement(ref crossing);
            }
            finally
            {
                isCrossing = false;
            }
        }
        foreach (var (pieces, own) in new[] { (world.First.AsEnumerable(), 0), (world.Second, 1), (world.Table.Values, 2) })
            foreach (var piece in pieces)
                piece.Crosses = () => cross(own);
        static string of(IEnumerable<PlayedPiece> pieces) =>
            string.Join(",", pieces.Select(piece => piece.Id).OrderBy(id => id));
        void build(int own, Random random)
        {
            var kind = random.Next(own == 2 ? 4 : 6);
            PlayedThreads.Doing($"build {kind} over {own}");
            if (own == 2)
            {
                var (held, made) = ("", "");
                switch (kind)
                {
                    case 0:
                        using (var where = table.ObserveWhere((id, piece) => piece.Crossing % 3 != 1))
                            (held, made) = (of(where.Values), of(world.Table.Values.Where(piece => piece.Value % 3 != 1)));
                        break;
                    case 1:
                        using (var select = table.ObserveSelect((id, piece) => id, (id, piece) => piece.Crossing))
                            (held, made) = ($"{select.Values.Sum()}", $"{world.Table.Values.Sum(piece => piece.Value)}");
                        break;
                    case 2:
                        using (var aggregate = table.ObserveAggregate(() => 0, (total, id, piece) => total + piece.Crossing, total => total))
                            (held, made) = ($"{aggregate.Evaluation.Result}", $"{world.Table.Values.Sum(piece => piece.Value)}");
                        break;
                    default:
                        using (var values = table.ObserveToCollection((id, piece) => piece.Crossing))
                        using (var lookup = values.ObserveToLookup(value => value % 3))
                            (held, made) = ($"{values.Sum()}", $"{world.Table.Values.Sum(piece => piece.Value)}");
                        break;
                }
                if (held != made)
                    fail("a query built as others were held something else than its source makes", $"{kind} over the table holds {held} rather than {made}");
                return;
            }
            var (source, list) = own == 0 ? (first, world.First) : (second, world.Second);
            (string Held, string Made) found;
            switch (kind)
            {
                case 0:
                    using (var groups = source.ObserveGroupBy(piece => piece.Crossing % 3))
                        found = (string.Join(";", groups.OrderBy(group => group.Key).Select(group => $"{group.Key}:{of(group)}")), string.Join(";", list.GroupBy(piece => piece.Value % 3).OrderBy(group => group.Key).Select(group => $"{group.Key}:{of(group)}")));
                    break;
                case 1:
                    using (var aggregate = source.ObserveAggregate(() => 0, (total, piece) => total + piece.Crossing, total => total))
                        found = ($"{aggregate.Evaluation.Result}", $"{list.Sum(piece => piece.Value)}");
                    break;
                case 2:
                    using (var where = source.ObserveWhere(piece => piece.Crossing % 3 != 1))
                        found = (of(where), of(list.Where(piece => piece.Value % 3 != 1)));
                    break;
                case 3:
                    using (var select = source.ObserveSelect(piece => piece.Crossing))
                        found = ($"{select.Sum()}", $"{list.Sum(piece => piece.Value)}");
                    break;
                case 4:
                    using (var lookup = source.ObserveToLookup(piece => piece.Crossing % 3))
                        found = ($"{lookup.Keys.Sum(key => lookup.TryGetValue(key, out var group) ? group.Count : 0)}", $"{list.Count}");
                    break;
                default:
                    using (var dictionary = source.ObserveToDictionary(piece => piece.Id, piece => piece.Crossing))
                        found = ($"{dictionary.Values.Sum()}", $"{list.Sum(piece => piece.Value)}");
                    break;
            }
            if (found.Held != found.Made)
                fail("a query built as others were held something else than its source makes", $"{kind} over {own} holds {found.Held} rather than {found.Made}");
        }
        yield return PlayedThreads.Run(30, seed + repeat * 7919, random => build(0, random), random => build(1, random), random => build(2, random));
    }

    /// <summary>
    /// Threads change the sources, their elements and the queries flattened, while others build queries over those which stand and dispose of them, all drawn or, where the play is of flattenings, each a flattening of what changes or a concatenation of one with a query it flattens, older or younger than it
    /// </summary>
    /// <remarks>
    /// Plays, as <c>changes</c> and as <c>flattenings</c>, the promise that a query built over another while it changes misses none of its changes, of every query, those a flattening flattens among them. The library doesn't keep it of those today: one which another thread changes as a flattening first reads it can throw, be read wrong, or leave the threads waiting for each other. Both kinds are therefore played only as they are asked for
    /// </remarks>
    static IEnumerable<IReadOnlyList<PlayedFault>> PlayChanges(int seed, int repeat, bool flattens, Action<string, string> fail)
    {
        var world = new PlayedWorld(seed);
        var random = new Random(seed);
        var standing = new PlayedGraph(Observer(seed, fail), world);
        var described = PlayedQuery.Roots().ToList();
        void describe(int count)
        {
            for (var (end, i) = (described.Count + count, 0); described.Count < end && i < 1000; ++i)
                if (PlayedQuery.Over(described, random) is { } query)
                    described.Add(query);
        }
        var chosen = PlayedQuery.Chosen();
        List<PlayedQuery> flattened = [];
        if (flattens)
        {
            standing.Of(chosen);
            var (first, second) = (described[0], described[1]);
            var (filter, ordering, groups) = (PlayedQuery.Over("filter", first), PlayedQuery.Over("ordering", second), PlayedQuery.Over("grouping", first));
            described = [first, second, filter, ordering];
            var ofGroups = PlayedQuery.Over("flattening of groups", groups);
            flattened = [ofGroups, ofGroups, PlayedQuery.Chosen(), PlayedQuery.Over("concatenation", chosen, filter), PlayedQuery.Over("concatenation", filter, chosen), PlayedQuery.Over("concatenation", ofGroups, first), PlayedQuery.Over("concatenation", first, ofGroups)];
            foreach (var query in described)
                standing.Of(query);
            standing.Of(groups);
        }
        else
        {
            describe(3);
            foreach (var query in described)
                standing.Of(query);
        }
        var candidates = described.Where(query => query.Shape is PlayedShape.Pieces).Select(query => (IEnumerable<PlayedPiece>)standing.Of(query)).ToList();
        world.Chosen.AddRange(candidates.Take(2));
        described.Add(chosen);
        if (!flattens)
            describe(4);
        var listeners = described.Select(query => new PlayedListener(query, standing.Of(query), fail)).ToList();
        void touch(Random random)
        {
            var piece = world.Pieces[random.Next(world.Pieces.Length)];
            if (random.Next(4) == 0)
            {
                PlayedThreads.Doing($"change the partner of {piece}");
                piece.Partner = world.Pieces[random.Next(world.Pieces.Length)];
            }
            else
            {
                PlayedThreads.Doing($"change the value of {piece}");
                piece.Value = random.Next(100);
            }
        }
        var builders = new[] { new List<(PlayedGraph Graph, PlayedQuery Query)>(), [] };
        void build(List<(PlayedGraph Graph, PlayedQuery Query)> built, Random random)
        {
            if (built.Count > 2 || built.Count > 0 && random.Next(3) == 0)
            {
                var index = random.Next(built.Count);
                var (graph, query) = built[index];
                built.RemoveAt(index);
                PlayedThreads.Doing($"dispose of {query}");
                graph.Dispose(random);
                return;
            }
            var over = new List<PlayedQuery>(described);
            var last = flattens ? flattened[random.Next(flattened.Count)] : null;
            for (var i = 0; !flattens && i < 40 && over.Count < described.Count + 3; ++i)
                if (PlayedQuery.Over(last is null || random.Next(3) == 0 ? over : [last], random) is { } next)
                {
                    last = next;
                    over.Add(next);
                }
            if (last is null)
                return;
            PlayedThreads.Doing($"build {last}");
            var made = new PlayedGraph(standing.Observer, world, standing);
            built.Add((made, last));
            made.Of(last);
        }
        for (var round = 0; round < 4; ++round)
        {
            var faults = PlayedThreads.Run(40, (seed + repeat * 7919) * 5 + round, random =>
            {
                if (random.Next(3) == 0)
                    touch(random);
                else if (random.Next(3) == 0)
                {
                    PlayedThreads.Doing("change the queries flattened");
                    PlayedWorld.Change(world.Chosen, candidates, random);
                }
                else
                {
                    PlayedThreads.Doing("change the first list");
                    PlayedWorld.Change(world.First, world.Pieces[..12], random);
                }
            }, random =>
            {
                if (random.Next(3) == 0)
                    touch(random);
                else
                {
                    PlayedThreads.Doing("change the second list");
                    PlayedWorld.Change(world.Second, world.Pieces[12..24], random);
                }
            }, random =>
            {
                if (random.Next(3) == 0)
                    touch(random);
                else
                {
                    PlayedThreads.Doing("change the table");
                    world.ChangeTable(random);
                }
            }, random => build(builders[0], random), random => build(builders[1], random));
            if (faults.Count == 0)
            {
                if (Differing(world, seed, described.Select(query => new KeyValuePair<PlayedQuery, object>(query, standing.Of(query))).Concat(builders.SelectMany(built => built).SelectMany(pair => pair.Graph.Built))) is { } differing)
                    faults.Add(differing);
                else if (listeners.Select(listener => listener.Wrong()).FirstOrDefault(wrong => wrong is not null) is { } wrong)
                    faults.Add(new("a listener's list isn't what its query holds", wrong));
            }
            yield return faults;
        }
        foreach (var (graph, _) in builders.SelectMany(built => built))
            graph.Dispose(random);
        standing.Dispose(random);
        if (standing.Observer.CachedObservableQueries is var left && left != 0)
            yield return [new("queries were left once every one was disposed of", $"{left}")];
    }

    /// <summary>
    /// Threads change a list and its elements while a handler of one query, on whichever thread it's told, changes elements which that thread alone changes and reads the query after each, and another thread builds queries over that one and disposes of them
    /// </summary>
    /// <remarks>
    /// Plays the promise that a change shows in every query it reaches by the time the write returns, on the thread which wrote, of writes made in a handler. The library doesn't keep it today in an ordering, nor in a filter or a projection observing its elements directly, where a handler of the query can read it without its own change. The kind is therefore played only as it is asked for
    /// </remarks>
    static IEnumerable<IReadOnlyList<PlayedFault>> PlayHandlers(int seed, int repeat, Action<string, string> fail)
    {
        var world = new PlayedWorld(seed);
        var random = new Random(seed);
        var observer = Observer(seed, fail);
        var standing = new PlayedGraph(observer, world);
        var source = standing.Keep(observer.ObserveReadOnlyList(world.First));
        if (random.Next(2) == 0)
            source = standing.Keep(source.ObserveWhere(piece => piece.Id >= 0));
        var kept = world.Pieces[..6];
        var unique = 100;
        var kind = random.Next(3);
        INotifyCollectionChanged query = kind switch
        {
            0 => standing.Keep(source.ObserveWhere(piece => piece.Value % 2 == 1)),
            1 => standing.Keep(source.ObserveSelect(piece => piece.Value)),
            _ => standing.Keep(source.ObserveOrderBy((piece => piece.Value, false), (piece => piece.Id, false)))
        };
        object[] makes() =>
            kind switch
            {
                0 => [.. world.First.Where(piece => piece.Value % 2 == 1)],
                1 => [.. world.First.Select(piece => (object)piece.Value)],
                _ => [.. world.First.OrderBy(piece => piece.Value).ThenBy(piece => piece.Id)]
            };
        object[] holds()
        {
            var held = new List<object>();
            foreach (var element in (IEnumerable)query)
                held.Add(element);
            return [.. held];
        }
        static string text(IEnumerable<object> elements) =>
            string.Join(",", elements);
        var threads = new ConcurrentDictionary<int, int>();
        AnnouncementMirror<object> listen()
        {
            var mirror = new AnnouncementMirror<object>(holds(), element => $"{element}");
            query.CollectionChanged += (_, e) => mirror.Apply(e, holds());
            return mirror;
        }
        void check(PlayedPiece piece)
        {
            var value = piece.Value;
            var held = holds();
            if (kind switch
            {
                0 => held.Count(element => ReferenceEquals(element, piece)) != value % 2,
                1 => held.Count(element => element is int one && one == value) != 1,
                _ => held.OfType<PlayedPiece>().Where(element => element.Id < 6 && element.Id % 2 == piece.Id % 2 && (ReferenceEquals(element, piece) || underWay?.Contains(element) is not true)).Select(element => element.Value).ToList() is var own && !own.SequenceEqual(own.OrderBy(one => one))
            })
                fail("a handler didn't read its own change", $"{(kind == 0 ? "a filter" : kind == 1 ? "a projection" : "an ordering")} read as [{text(held)}] once a handler had changed {piece}, whose value is {value}, of [{string.Join(",", kept.Select(element => $"{element}={element.Value}"))}] with [{string.Join(",", underWay ?? [])}] being changed");
        }
        void set(PlayedPiece piece)
        {
            (underWay ??= []).Add(piece);
            try
            {
                piece.Value = Interlocked.Increment(ref unique);
            }
            finally
            {
                underWay.RemoveAt(underWay.Count - 1);
            }
        }
        var mirrors = new List<AnnouncementMirror<object>> { listen() };
        query.CollectionChanged += (_, _) =>
        {
            if (nested > 1 || !threads.TryGetValue(Environment.CurrentManagedThreadId, out var own) || Random.Shared.Next(3) != 0)
                return;
            ++nested;
            try
            {
                var piece = kept[own + 2 * Random.Shared.Next(3)];
                set(piece);
                check(piece);
            }
            finally
            {
                --nested;
            }
        };
        if (seed % 2 == 1 || kind == 2)
            mirrors.Add(listen());
        void change(int own, Random random)
        {
            threads.TryAdd(Environment.CurrentManagedThreadId, own);
            var piece = kept[own + 2 * random.Next(3)];
            PlayedThreads.Doing($"change {piece}");
            set(piece);
        }
        for (var round = 0; round < 4; ++round)
        {
            threads.Clear();
            var faults = PlayedThreads.Run(60, (seed + repeat * 7919) * 5 + round, random =>
            {
                if (random.Next(2) == 0)
                {
                    change(0, random);
                    return;
                }
                threads.TryAdd(Environment.CurrentManagedThreadId, 0);
                PlayedThreads.Doing("change the list");
                if (random.Next(6) == 0)
                    world.First.Reset([.. world.First.Reverse()]);
                else if (random.Next(3) == 0)
                    world.First.Move(random.Next(world.First.Count), random.Next(world.First.Count));
                else if (world.Pieces[6..12].FirstOrDefault(other => !world.First.Contains(other)) is { } absent && random.Next(2) == 0)
                    world.First.Insert(random.Next(world.First.Count + 1), absent);
                else if (world.First.FirstOrDefault(other => other.Id >= 6) is { } present)
                    world.First.Remove(present);
            }, random => change(1, random), random =>
            {
                PlayedThreads.Doing("build over the query and dispose of it");
                if (query is IObservableCollectionQuery<PlayedPiece> pieces)
                {
                    using var where = pieces.ObserveWhere(piece => piece.Id % 2 == 0);
                    using var count = where.ObserveCount();
                }
                else
                {
                    using var where = ((IObservableCollectionQuery<int>)query).ObserveWhere(value => value % 2 == 0);
                    using var count = where.ObserveCount();
                }
            });
            if (faults.Count == 0)
            {
                var (held, made) = (holds(), makes());
                if (!held.SequenceEqual(made))
                    faults.Add(new("a query whose handler changes elements held something else than its source makes", $"[{text(held)}] rather than [{text(made)}]"));
                else if (mirrors.FirstOrDefault(mirror => mirror.Divergence is not null || !mirror.Items.SequenceEqual(held)) is { } mirror)
                    faults.Add(new("a listener's list isn't what its query holds", $"{(ReferenceEquals(mirror, mirrors[0]) ? "before" : "after")} the handler which changes elements: {mirror.Divergence ?? mirror.Held} where the query holds {text(held)}"));
            }
            yield return faults;
        }
    }

    /// <summary>
    /// A thread changes a list and its elements while handlers of one query of it, drawn with what they hear and on which of their calls they act, change the list and its elements in turn, change an element of an unrelated filter whose own handler changes one of the list's, give the query to a flattening or take it away, and wait for a thread which builds over the source or changes what the filter reads; each query is checked after every change against what its description makes, against lists kept from what listeners before and after the handlers were told, and for resets where nothing was reset
    /// </summary>
    static IEnumerable<IReadOnlyList<PlayedFault>> PlayAnswers(int seed, int repeat, bool readsOwnChanges, Action<string, string> fail)
    {
        var world = new PlayedWorld(seed);
        var random = new Random(seed);
        var isDirect = seed % 2 == 1;
        var story = new List<string>();
        var brought = new List<PlayedPiece>();
        var isWrong = false;
        string? awaited = null;
        string? reset = null;
        void wrong(string fault, string seen)
        {
            if (isWrong)
                return;
            isWrong = true;
            fail(fault, $"{seen}; {string.Join(", ", story)}");
        }
        var graph = new PlayedGraph(Observer(seed, wrong), world);
        while (world.First.Count > 2 + seed % 5)
            world.First.RemoveAt(0);
        var source = graph.Keep(graph.Observer.ObserveReadOnlyList(world.First));
        var kind = isDirect ? random.Next(4) : random.Next(2);
        var name = $"{(isDirect ? "directly, " : "")}{(kind switch { 0 => "an ordering", 1 => "a descending ordering", 2 => "a filter", _ => "a projection" })}";
        var query = graph.Keep(kind switch
        {
            0 => source.ObserveOrderBy((piece => piece.Value, false), (piece => piece.Id, false)),
            1 => source.ObserveOrderBy((piece => piece.Value, true), (piece => piece.Id, true)),
            2 => source.ObserveWhere(piece => piece.Value % 3 != 1),
            _ => source.ObserveSelect(piece => piece.Partner)
        });
        IEnumerable<PlayedPiece> makes() =>
            kind switch
            {
                0 => world.First.OrderBy(piece => piece.Value).ThenBy(piece => piece.Id),
                1 => world.First.OrderByDescending(piece => piece.Value).ThenByDescending(piece => piece.Id),
                2 => world.First.Where(piece => piece.Value % 3 != 1),
                _ => world.First.Select(piece => piece.Partner)
            };
        var beside = graph.Keep(graph.Keep(graph.Observer.ObserveReadOnlyList(world.Second)).ObserveOrderBy((piece => piece.Value, false), (piece => piece.Id, false)));
        if (random.Next(2) == 0)
            world.Chosen.Add(beside);
        if (random.Next(3) == 0)
            world.Chosen.Insert(random.Next(world.Chosen.Count + 1), query);
        var flattened = graph.Keep(graph.Keep(graph.Observer.ObserveReadOnlyList(world.Chosen)).ObserveSelectMany(pieces => pieces));
        var others = world.Pieces[24..30];
        var unrelated = new PlayedGraph(Observer(0, wrong), world);
        var filter = unrelated.Keep(unrelated.Keep(unrelated.Observer.ObserveReadOnlyList(new ObservableRangeCollection<PlayedPiece>(others))).ObserveWhere(piece => piece.Value > 40));
        static string text(IEnumerable<PlayedPiece> pieces) =>
            string.Join(",", pieces);
        var mirrors = new List<(string Of, IObservableCollectionQuery<PlayedPiece> Query, AnnouncementMirror<object> Mirror)>();
        void listen(string of, IObservableCollectionQuery<PlayedPiece> told)
        {
            var mirror = new AnnouncementMirror<object>(told, element => $"{element}");
            told.CollectionChanged += (_, e) =>
            {
                mirror.Apply(e, told);
                if (e.Action is NotifyCollectionChangedAction.Reset)
                    reset ??= of;
            };
            mirrors.Add((of, told, mirror));
        }
        void changeList(Random random, bool isHandler)
        {
            var list = world.First;
            var absent = world.Pieces[..12].Where(piece => !list.Contains(piece)).ToList();
            var index = random.Next(list.Count + 1);
            void bring(int count)
            {
                if (isHandler)
                    brought.AddRange(absent.Take(count));
            }
            switch (random.Next(8))
            {
                case 0 when list.Count > 1:
                    story.Add($"remove {list[index % list.Count]}");
                    list.RemoveAt(index % list.Count);
                    break;
                case 1 when list.Count > 0 && absent.Count > 0:
                    story.Add($"replace {list[index % list.Count]} with {absent[0]}");
                    bring(1);
                    list[index % list.Count] = absent[0];
                    break;
                case 2 when list.Count > 1:
                    var to = random.Next(list.Count);
                    story.Add($"move {list[index % list.Count]} to {to}");
                    list.Move(index % list.Count, to);
                    break;
                case 3 when absent.Count > 1:
                    story.Add($"add {absent[0]} and {absent[1]}");
                    bring(2);
                    list.AddRange(absent.Take(2));
                    break;
                default:
                    if (absent.Count == 0)
                        break;
                    story.Add($"insert {absent[0]} at {index}");
                    bring(1);
                    list.Insert(index, absent[0]);
                    break;
            }
        }
        PlayedPiece changeElement(Random random, IReadOnlyList<PlayedPiece> pieces)
        {
            var piece = pieces.Count > 0 ? pieces[random.Next(pieces.Count)] : world.Pieces[0];
            if (random.Next(4) == 0 && pieces == world.First)
            {
                var partner = world.Pieces[random.Next(12)];
                story.Add($"pair {piece} with {partner}");
                piece.Partner = partner;
                return piece;
            }
            var value = random.Next(100);
            story.Add($"set {piece} to {value}");
            piece.Value = value;
            return piece;
        }
        void build(IObservableCollectionQuery<PlayedPiece> over, int which)
        {
            if (which == 0)
                over.ObserveDistinct().Dispose();
            else if (which == 1)
                over.ObserveGroupBy(piece => piece.Id % 2).Dispose();
            else
                over.ObserveWhere(piece => piece.Value > 40).Dispose();
        }
        void waitFor(string what, Action work)
        {
            awaited = what;
            var working = new Thread(() =>
            {
                try
                {
                    work();
                }
                catch (Exception ex)
                {
                    wrong("a thread a handler waited for was thrown", ex.GetType().Name);
                }
            })
            { IsBackground = true };
            working.Start();
            try
            {
                working.Join();
            }
            catch (ThreadInterruptedException)
            {
                isWrong = true;
                throw;
            }
            awaited = null;
        }
        var beganWithElement = false;
        void answer(int handler, int own, bool hearsCount)
        {
            var calls = 0;
            var on = random.Next(3);
            var action = random.Next(11) switch { 9 => 7, 10 => 8, var other => other };
            var drawn = new Random(seed * 31 + handler);
            void act()
            {
                if (Environment.CurrentManagedThreadId != own || calls++ is var call && call != on && call != on + 3 || isWrong)
                    return;
                story.Add($"(handler {handler} of {(hearsCount ? "the count" : "the changes")}:");
                PlayedPiece? changed = null;
                if (action is 0 or 1 or 2)
                    changeList(drawn, true);
                if (action is 2 or 3)
                    changed = changeElement(drawn, world.First);
                if (readsOwnChanges && action is 0 or 1 or 2 or 3 && (text(query), text(makes())) is var (held, made) && held != made)
                    wrong(changed is not null && action is 3 && brought.Contains(changed) ? "a handler didn't read its change of an element another handler was bringing" : "a handler didn't read its own change", $"{name} read as [{held}] rather than [{made}]");
                switch (action)
                {
                    case 4 or 5:
                        if (world.Chosen.IndexOf(query) is var index && index < 0)
                        {
                            story.Add("flatten the query");
                            world.Chosen.Add(query);
                        }
                        else if (action is 5)
                        {
                            story.Add("flatten the query no more");
                            world.Chosen.RemoveAt(index);
                        }
                        break;
                    case 6 when beganWithElement:
                        var which = drawn.Next(3);
                        story.Add($"wait for a thread which builds {which}");
                        waitFor("builds over the source", () => build(source, which));
                        break;
                    case 7:
                        if (drawn.Next(2) == 0)
                            changeElement(drawn, world.First);
                        changeElement(drawn, others);
                        break;
                    case 8 when beganWithElement:
                        var other = others[drawn.Next(others.Length)];
                        story.Add($"wait for a thread which changes {other}");
                        waitFor("changes what an unrelated filter reads", () => other.Value = 100 - other.Value);
                        break;
                }
                story.Add($"handler {handler} done)");
            }
            if (hearsCount)
                query.PropertyChanged += (_, e) =>
                {
                    if (e.PropertyName is nameof(query.Count))
                        act();
                };
            else
                query.CollectionChanged += (_, _) => act();
        }
        var isPrepared = false;
        void step(Random random)
        {
            if (isWrong)
                return;
            if (!isPrepared)
            {
                isPrepared = true;
                var (own, drawn) = (Environment.CurrentManagedThreadId, new Random(seed * 17));
                listen("the query, before its handlers", query);
                listen("the flattening", flattened);
                for (var (handler, count) = (0, 1 + random.Next(4)); handler < count; ++handler)
                    answer(handler, own, random.Next(3) == 0);
                listen("the query, after its handlers", query);
                filter.CollectionChanged += (_, _) =>
                {
                    if (Environment.CurrentManagedThreadId != own || drawn.Next(3) == 0)
                        return;
                    story.Add("(the handler of the unrelated filter:");
                    changeElement(drawn, world.First);
                    story.Add("done)");
                };
            }
            PlayedThreads.Doing("change the list or an element");
            brought.Clear();
            beganWithElement = random.Next(3) != 0;
            story.Add("|");
            if (beganWithElement)
                changeElement(random, world.First);
            else
                changeList(random, false);
            if ((text(query), text(makes())) is var (held, made) && held != made)
                wrong("a query whose handlers change what it reads held something else than its source makes", $"{name} holds [{held}] rather than [{made}]");
            if ((text(flattened), text(world.Chosen.SelectMany(pieces => pieces))) is var (flat, whole) && flat != whole)
                wrong("a flattening of a query whose handlers change what it reads held something else than it", $"[{flat}] rather than [{whole}]");
            if ((text(filter), text(others.Where(piece => piece.Value > 40))) is var (kept, passing) && kept != passing)
                wrong("an unrelated filter held something else than its source makes", $"[{kept}] rather than [{passing}]");
            foreach (var (of, told, mirror) in mirrors)
                if (mirror.Divergence is not null || !mirror.Items.SequenceEqual(told))
                    wrong("a listener's list isn't what its query holds", $"{of}: {mirror.Divergence ?? mirror.Held} where the query holds {text(told)}");
            if (reset is not null)
                wrong("a reset was announced where nothing was reset", reset);
        }
        var queues = new PlayedQueues(most, query, beside, flattened);
        Action<Random>[] threads = seed % 3 == 0 ? [step, random =>
        {
            PlayedThreads.Doing("build over the source or the query as it changes");
            build(random.Next(2) == 0 ? source : query, random.Next(3));
        }] : [step];
        var played = PlayedThreads.Run(8, seed + repeat * 7919, queues, threads);
        yield return [.. played.Select(fault => fault.Kind is PlayedThreads.WaitedForGood ? new PlayedFault($"{fault.Kind}{(awaited is null ? "" : $", a handler waiting for one which {awaited}")}", $"{name}; {string.Join(", ", story)}; {fault.Seen}") : fault)];
        graph.Dispose(random);
        unrelated.Dispose(random);
    }

    /// <summary>
    /// Threads change the elements of two or three groups at once, each a filter and an ordering of it by an observer of its own, the threads of most plays beginning together, while a handler of an ordering now and then keeps its thread, and with it the ordering's turn, and a thread keeps a synchronization root an ordering is shown by most of the time; the threads must end, no queue may outgrow what the threads can hand, waiting for a turn as long as they may here, and everything is right once they are at rest
    /// </summary>
    static IEnumerable<IReadOnlyList<PlayedFault>> PlayWaits(int seed, int repeat, Action<string, string> fail)
    {
        var world = new PlayedWorld(seed);
        var random = new Random(seed);
        var groups = new List<(PlayedGraph Graph, PlayedPiece[] Pieces, IObservableCollectionQuery<PlayedPiece> Filter, IObservableCollectionQuery<PlayedPiece> Ordering, bool ByValue, IObservableCollectionQuery<PlayedPiece> Shown)>();
        var roots = new List<object>();
        var mirrors = new List<(IObservableCollectionQuery<PlayedPiece> Query, AnnouncementMirror<object> Mirror)>();
        static string text(IEnumerable<PlayedPiece> pieces) =>
            string.Join(",", pieces);
        void listen(IObservableCollectionQuery<PlayedPiece> query)
        {
            var mirror = new AnnouncementMirror<object>(query, element => $"{element}");
            query.CollectionChanged += (_, e) => mirror.Apply(e, query);
            mirrors.Add((query, mirror));
        }
        var isCrowded = random.Next(2) == 0;
        var changing = isCrowded ? 10 + random.Next(6) : 6 + random.Next(6);
        var rarity = isCrowded ? 2 + random.Next(4) : 2 + random.Next(20);
        var meets = isCrowded || random.Next(3) != 0;
        static void meet()
        {
            var slice = System.Diagnostics.Stopwatch.Frequency / 200;
            var next = System.Diagnostics.Stopwatch.GetTimestamp() / slice + 1;
            var wait = new SpinWait();
            while (System.Diagnostics.Stopwatch.GetTimestamp() / slice < next)
                wait.SpinOnce(-1);
        }
        for (var (index, count) = (0, isCrowded ? 2 : 2 + random.Next(2)); index < count; ++index)
        {
            var graph = new PlayedGraph(Observer(!isCrowded && random.Next(3) == 0 ? 1 : 0, fail), world);
            var pieces = world.Pieces[(index * 12)..(index * 12 + 8)];
            var filter = graph.Keep(graph.Keep(graph.Observer.ObserveReadOnlyList(new ObservableRangeCollection<PlayedPiece>(pieces))).ObserveWhere(piece => piece.Value > 40));
            var byValue = random.Next(2) == 0;
            var ordering = graph.Keep(byValue ? filter.ObserveOrderBy((piece => piece.Value, false), (piece => piece.Id, false)) : filter.ObserveOrderBy((piece => piece.Id, false)));
            var shown = ordering;
            listen(ordering);
            if (!isCrowded && random.Next(5) < 2)
            {
                var root = new object();
                roots.Add(root);
                shown = graph.Keep(ordering.ObserveUsingSyncRoot(root));
                listen(shown);
            }
            else if (isCrowded || random.Next(4) != 0)
            {
                var longest = 5 + random.Next(60);
                ordering.CollectionChanged += (_, _) =>
                {
                    if (Random.Shared.Next(rarity) == 0)
                        Thread.Sleep(Random.Shared.Next(longest));
                };
            }
            groups.Add((graph, pieces, filter, ordering, byValue, shown));
        }
        for (var round = 0; round < 2; ++round)
        {
            var queues = new PlayedQueues(changing * 3, [.. groups.SelectMany(group => new[] { group.Filter, group.Ordering, group.Shown }).Distinct()]);
            if (queues.Count < groups.Count)
                fail("the queues of the orderings weren't found", $"{queues.Count}");
            var threads = Enumerable.Repeat<Action<Random>>(random =>
            {
                var group = groups[random.Next(groups.Count)];
                PlayedThreads.Doing("change elements of a group");
                if (meets)
                    meet();
                for (var i = isCrowded ? 11 : random.Next(12); i < 12; ++i)
                    group.Pieces[random.Next(group.Pieces.Length)].Value = random.Next(100);
                queues.Look();
            }, changing).ToList();
            threads.AddRange(roots.Select(root => (Action<Random>)(random =>
            {
                PlayedThreads.Doing("keep a root");
                lock (root)
                    Thread.Sleep(4);
                Thread.Sleep(1);
            })));
            var faults = PlayedThreads.Run(isCrowded ? 8 : 20, (seed + repeat * 7919) * 5 + round, queues, [.. threads]);
            if (faults.Count == 0)
                foreach (var (_, pieces, filter, ordering, byValue, shown) in groups)
                {
                    var filtered = pieces.Where(piece => piece.Value > 40);
                    var ordered = byValue ? filtered.OrderBy(piece => piece.Value).ThenBy(piece => piece.Id) : filtered;
                    foreach (var (name, query, made) in new[] { ("a filter", filter, filtered), ("an ordering", ordering, ordered), ("what is shown of an ordering", shown, ordered) })
                        if (text(query) != text(made))
                            faults.Add(new($"{name} several threads change held something else than its source makes", $"[{text(query)}] rather than [{text(made)}]"));
                }
            foreach (var (query, mirror) in mirrors)
                if (faults.Count == 0 && (mirror.Divergence is not null || !mirror.Items.SequenceEqual(query)))
                    faults.Add(new("a listener's list isn't what its query holds", $"{mirror.Divergence ?? mirror.Held} where the query holds {text(query)}"));
            yield return faults;
        }
        foreach (var group in groups)
            group.Graph.Dispose(random);
    }

    /// <summary>
    /// Threads change the elements of a list a few times each while a handler of an ordering of it, on whichever thread it's told, changes one too now and then, and another thread builds a filter of the list and keeps it; the rounds are short and many, so that a change lost as a filter was being built, or a thread left waiting for a turn, isn't made good by the changes which follow
    /// </summary>
    static IEnumerable<IReadOnlyList<PlayedFault>> PlayBrief(int seed, int repeat, Action<string, string> fail)
    {
        var world = new PlayedWorld(seed);
        var random = new Random(seed);
        var graph = new PlayedGraph(Observer(seed, fail), world);
        var source = graph.Keep(graph.Observer.ObserveReadOnlyList(world.First));
        var ordering = graph.Keep(source.ObserveOrderBy((piece => piece.Value, false), (piece => piece.Id, false)));
        var mirror = new AnnouncementMirror<object>(ordering, element => $"{element}");
        static string text(IEnumerable<PlayedPiece> pieces) =>
            string.Join(",", pieces);
        void change(Random random) =>
            world.First[random.Next(world.First.Count)].Value = random.Next(100);
        ordering.CollectionChanged += (_, _) =>
        {
            if (nested > 1 || Random.Shared.Next(3) != 0)
                return;
            ++nested;
            try
            {
                change(Random.Shared);
            }
            finally
            {
                --nested;
            }
        };
        ordering.CollectionChanged += (_, e) => mirror.Apply(e, ordering);
        var queues = new PlayedQueues(most, ordering);
        for (var round = 0; round < 20; ++round)
        {
            var filters = new List<IObservableCollectionQuery<PlayedPiece>>();
            void step(Random random)
            {
                PlayedThreads.Doing("change an element");
                change(random);
            }
            var faults = PlayedThreads.Run(3, (seed + repeat * 7919) * 20 + round, queues, step, step, step, _ =>
            {
                PlayedThreads.Doing("build a filter");
                filters.Add(source.ObserveWhere(piece => piece.Value > 50));
            });
            if (faults.Count == 0)
            {
                if ((text(ordering), text(world.First.OrderBy(piece => piece.Value).ThenBy(piece => piece.Id))) is var (held, made) && held != made)
                    faults.Add(new("an ordering whose handler and other threads change elements held something else than its source makes", $"[{held}] rather than [{made}]"));
                foreach (var filter in filters)
                    if ((text(filter), text(world.First.Where(piece => piece.Value > 50))) is var (kept, passing) && kept != passing)
                        faults.Add(new("a filter built as elements changed held something else than its source makes", $"[{kept}] rather than [{passing}]"));
                if (mirror.Divergence is not null || !mirror.Items.SequenceEqual(ordering))
                    faults.Add(new("a listener's list isn't what its query holds", $"{mirror.Divergence ?? mirror.Held} where the query holds {text(ordering)}"));
                foreach (var filter in filters)
                    filter.Dispose();
            }
            yield return faults;
        }
        graph.Dispose(random);
    }

    /// <summary>
    /// Plays a few seconds' worth of each kind whose promises the library keeps, ending at the first few which fail, and failing where threads left waiting by a play before kept it from playing any
    /// </summary>
    [Soak]
    [Timeout(300000)]
    [DataRow(answers, 160)]
    [DataRow(brief, 10)]
    [DataRow(builds, 40)]
    [DataRow(waits, 5)]
    public void ThreadsLeaveEveryQueryRight(string kind, int seeds)
    {
        var failed = new List<string>();
        for (var seed = 1; seed <= seeds && failed.Count < 2; ++seed)
            if (PlayedThreads.IsPastFreeing)
            {
                failed.Add($"seeds {seed} to {seeds} of {kind} weren't played, threads of a play before them having gone on waiting for each other once they were interrupted");
                break;
            }
            else if (Play(kind, seed, 0) is { Count: > 0 } faults)
                failed.Add($"seed {seed} of {kind}: {string.Join(" # ", faults.Select(fault => $"{fault.Kind}: {fault.Seen}"))}");
        Assert.AreEqual("", string.Join(" ##### ", failed));
    }

    [Soak]
    [Timeout(86400000)]
    public void AsManyPlaysAsAreAskedFor()
    {
        if (Environment.GetEnvironmentVariable(variable) is not { Length: > 0 } asked)
        {
            Assert.Inconclusive($"{variable} doesn't say what to play");
            return;
        }
        var words = asked.Split(' ');
        var found = new SortedDictionary<string, (int Count, string First)>(StringComparer.Ordinal);
        var (played, failed) = (0, 0);
        var plays =
            from kind in words[0] is "all" ? [answers, brief, builds, changes, flattenings, handlers, reads, waits] : new[] { words[0] }
            from seed in Enumerable.Range(int.Parse(words[1], CultureInfo.InvariantCulture), int.Parse(words[2], CultureInfo.InvariantCulture))
            from repeat in Enumerable.Range(0, int.Parse(words[3], CultureInfo.InvariantCulture))
            select (kind, seed, repeat);
        foreach (var (kind, seed, repeat) in plays)
        {
            if (PlayedThreads.IsPastFreeing)
            {
                found.Add("the rest, which weren't played", (0, $"seed {seed} of {kind}, threads of a play before it having gone on waiting for each other once they were interrupted"));
                break;
            }
            ++played;
            if (Play(kind, seed, repeat) is not { Count: > 0 } faults)
                continue;
            ++failed;
            var cause = $"{kind}: {faults[0].Kind}";
            found[cause] = found.TryGetValue(cause, out var before) ? (before.Count + 1, before.First) : (1, $"seed {seed}, {string.Join(" # ", faults.Select(fault => $"{fault.Kind}: {fault.Seen}"))}");
        }
        TestContext.WriteLine($"{failed} of {played} plays failed, the longest queue {PlayedQueues.LongestOfAll}");
        Assert.AreEqual("", string.Join($"{Environment.NewLine}", found.Select(pair => $"{pair.Value.Count} of {played}, {pair.Key}; first, {pair.Value.First}")));
    }
}
