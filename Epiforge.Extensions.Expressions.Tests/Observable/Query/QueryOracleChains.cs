namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// One query of a chain play: its operator, what it is built over (a source by its number as <c>-1 - source</c>, or an earlier link by its index), its lambda by its place in <see cref="OracleChainLambdas"/>, whether an ordering descends, and whether a projection's results name their elements
/// </summary>
public sealed record OracleLink(OracleOperator Operator, int Input, int Lambda, bool Descending, bool Identifying = false)
{
    public bool ReadsShared =>
        OracleChainLambdas.ReadsShared(Operator, Lambda);

    public override string ToString() =>
        $"{Operator}#{Lambda}{(Descending ? " descending" : "")}{(Identifying ? " identifying" : "")} over {(Input < 0 ? $"source {-1 - Input}" : $"link {Input}")}";
}

/// <summary>
/// Steps a replay of a chain play leaves undone, so that a failure can be told to need them
/// </summary>
[Flags]
public enum OracleChainSkips
{
    None = 0,

    /// <summary>
    /// Every replacement of a source's element by itself
    /// </summary>
    SelfReplacements = 1,

    /// <summary>
    /// Every arming of a handler
    /// </summary>
    Arms = 2
}

public enum OracleChainActionKind
{
    Insert,
    Remove,
    Replace,
    ReplaceSame,
    Move,
    Reset,
    AddRange,
    Rank,
    Score,
    Use,
    Tag,
    Team,
    TargetRank,
    Shared,
    Arm,
    Clear
}

/// <summary>
/// A step of a chain play: a change of a source, by its number, or of an element, a target or what the lambdas capture, or the arming of a handler on a link no link is built over, which changes its source the next time that link announces, in this step or the next
/// </summary>
public sealed record OracleChainAction(OracleChainActionKind Kind, int Source, int A, int B, int C = 0)
{
    public bool IsStructural =>
        Kind <= OracleChainActionKind.AddRange || Kind == OracleChainActionKind.Clear;

    public override string ToString() =>
        IsStructural || Kind == OracleChainActionKind.Arm ? $"{Kind}(source {Source}, {A}, {B}, {C})" : $"{Kind}({A}, {B})";
}

/// <summary>
/// A chain play: the pool of elements and of targets, the sources with whether each is unguarded, the links, and the steps of each writer, which run on threads of their own where there is more than one
/// </summary>
public sealed record OracleChainPlan(int Seed, int PoolSize, int TargetCount, IReadOnlyList<int[]> Sources, IReadOnlyList<bool> Unguarded, IReadOnlyList<OracleLink> Links, IReadOnlyList<IReadOnlyList<OracleChainAction>> Writers)
{
    public bool Threaded =>
        Writers.Count > 1;

    public string Describe(IReadOnlyList<OracleChainAction>? steps = null) =>
        $"seed {Seed}: pool {PoolSize}; sources {string.Join(" and ", Sources.Select((source, s) => $"[{string.Join(",", source.Select(i => $"e{i}"))}]{(Unguarded[s] ? " unguarded" : "")}"))}; links {string.Join("; ", Links.Select((link, i) => $"{i}: {link}"))}; {(Threaded ? $"{Writers.Count} writers of {Writers[0].Count} steps" : $"steps: {string.Join("; ", steps ?? Writers[0])}")}";
}

/// <summary>
/// The lambdas chain plays are built with, over members which announce and never throw, the last of each kind reading the rank of the target a captured holder shares, so that what a link owes is its operator over its input as it stands
/// </summary>
static class OracleChainLambdas
{
    public static readonly Func<OracleHolder, Expression<Func<OracleItem, bool>>>[] Predicates =
    [
        holder => x => x.Rank > 4,
        holder => x => x.Use,
        holder => x => x.Score % 2 == 0,
        holder => x => x.Team!.Rank > 4,
        holder => x => x.Rank > x.Score,
        holder => x => x.Tag.Length > 0 && x.Rank < 7,
        holder => x => x.Rank > holder.Shared!.Rank,
        holder => x => x.Use && x.Score >= holder.Shared!.Rank
    ];

    public static readonly Func<OracleHolder, Expression<Func<OracleItem, IComparable>>>[] Keys =
    [
        holder => x => (IComparable)x.Rank,
        holder => x => (IComparable)x.Score,
        holder => x => (IComparable)x.Team!.Rank,
        holder => x => (IComparable)(x.Rank * 10 + x.Score),
        holder => x => (IComparable)x.Tag,
        holder => x => (IComparable)Math.Abs(x.Rank - holder.Shared!.Rank)
    ];

    public static readonly Func<OracleHolder, Expression<Func<OracleItem, int>>>[] Projections =
    [
        holder => x => x.Rank,
        holder => x => x.Rank + x.Score,
        holder => x => x.Team!.Rank,
        holder => x => x.Use ? x.Rank : -x.Score,
        holder => x => x.Rank - holder.Shared!.Rank
    ];

    /// <summary>
    /// A projection made to name its element in each result, as <see cref="OracleIdentified{TValue}"/> does
    /// </summary>
    public static Expression<Func<OracleItem, OracleIdentified<int>>> Identified(Expression<Func<OracleItem, int>> projection) =>
        Expression.Lambda<Func<OracleItem, OracleIdentified<int>>>(Expression.Call(typeof(OracleIdentified<int>).GetMethod(nameof(OracleIdentified<int>.Of))!, Expression.Convert(projection.Parameters[0], typeof(object)), projection.Body), projection.Parameters);

    public static int Count(OracleOperator @operator) =>
        @operator switch
        {
            OracleOperator.Where => Predicates.Length,
            OracleOperator.OrderBy => Keys.Length,
            _ => Projections.Length
        };

    /// <summary>
    /// Whether a lambda reads what the captured holder shares
    /// </summary>
    public static bool ReadsShared(OracleOperator @operator, int lambda) =>
        @operator switch
        {
            OracleOperator.Where => lambda >= 6,
            OracleOperator.OrderBy => lambda >= 5,
            _ => lambda >= 4
        };
}

/// <summary>
/// What one query of a chain is checked through, the same way on every operator
/// </summary>
interface IOracleLinkJudge :
    IDisposable
{
    IReadOnlyList<string> Failures { get; }

    string Log { get; }

    /// <summary>
    /// Begins a step of a one-writer play, by its number, taking what the query owes its input as the step finds it
    /// </summary>
    void BeginStep(int step);

    /// <summary>
    /// Takes what the query owes its input as it stands, as a state the step has passed through
    /// </summary>
    void Record();

    /// <summary>
    /// Notes that the query's input announced a Reset in the step
    /// </summary>
    void NoteInputReset();

    /// <summary>
    /// Notes that a consumer's code changed a source while a query was taking a change, in the step
    /// </summary>
    void NoteReentrant();

    void Rest(int step);

    /// <summary>
    /// Marks what fails from now until the next rest as failing while the writers ran
    /// </summary>
    void Writing();
}

/// <summary>
/// What a query of a chain owes at one moment of a step: its input as it stood, and for a filter or an ordering how often it holds each element, with each element's key for an ordering, or for a projection its result at each place of the input
/// </summary>
sealed record OracleLinkState(IReadOnlyList<OracleItem> Input, IReadOnlyDictionary<object, int>? Counts, IReadOnlyDictionary<object, object?>? Keys, IReadOnlyList<object?>? Results);

/// <summary>
/// Checks a query of a chain against its own input with no model: its announcements replayed onto a mirror which must be valid and never take two announcements at once; where one writer plays, at each announcement the mirror must equal the query and must be what the operator makes of input states the step has passed through (for a filter, an ordering or a projection whose results name their elements, unit by unit and never going back, such a projection's results for an element each being one a state from its last match on gives it, apart from how often it is held, as the model checks a contribution, an element held a number of times between what the states from its last match on give being one whose occurrences are part announced, and for an ordering in an order the keys allow which each element has in the states it is held in, from the first in which it is held or not as it was before the announcement on, as the model reaches a unit by its presence; for any other projection, place by place, in a step leaving the input's elements where they were), and a Reset passes only in a step whose input announced one or in which a consumer's code changed a source while a query took a change; at rest, the mirror equal to the query, its count to its enumeration, no fault, and its contents the ones its operator owes the input as it stands
/// </summary>
/// <remarks>
/// The judge subscribes to the query as soon as it is built, before anything is built over it, so that its handler is the first of the query's; the states of a step are taken as it begins, at every change of an object of the play's, after it is made and before it is announced, and at each of the query's announcements; where several threads play, only what 3.1 and 3.5 of the design check is checked, since the query may have moved on by the time its handler reads it
/// </remarks>
sealed class OracleLinkJudge<T> :
    IOracleLinkJudge
{
    /// <summary>
    /// Orders an ordering's keys as it does
    /// </summary>
    sealed class KeyOrder(bool descending) :
        IComparer<object?>
    {
        public int Compare(object? x, object? y)
        {
            var order = Comparer<IComparable>.Default.Compare((IComparable?)x, (IComparable?)y);
            return descending ? -order : order;
        }
    }

    public OracleLinkJudge(string name, IObservableCollectionQuery<T> query, OracleLink link, OracleHolder holder, Func<IReadOnlyList<OracleItem>> input, bool eachAnnouncement)
    {
        this.name = name;
        this.query = query;
        this.input = input;
        this.eachAnnouncement = eachAnnouncement;
        switch (link.Operator)
        {
            case OracleOperator.Where:
                predicate = OracleChainLambdas.Predicates[link.Lambda](holder).Compile();
                break;
            case OracleOperator.OrderBy:
                key = OracleChainLambdas.Keys[link.Lambda](holder).Compile();
                keyOrder = new KeyOrder(link.Descending);
                break;
            default:
                projection = OracleChainLambdas.Projections[link.Lambda](holder).Compile();
                identifying = link.Identifying;
                break;
        }
        mirror = [.. query];
        query.CollectionChanged += QueryCollectionChanged;
    }

    readonly bool eachAnnouncement;
    readonly List<string> failures = [];
    readonly object gate = new();
    readonly bool identifying;
    readonly Func<IReadOnlyList<OracleItem>> input;
    bool inputReset;
    int inside;
    readonly Func<OracleItem, IComparable>? key;
    readonly KeyOrder? keyOrder;
    readonly System.Text.StringBuilder log = new();
    readonly List<T> mirror;
    readonly string name;
    readonly Func<OracleItem, bool>? predicate;
    readonly Func<OracleItem, int>? projection;
    readonly IObservableCollectionQuery<T> query;
    readonly Dictionary<object, int> present = new(ReferenceEqualityComparer.Instance);
    readonly Dictionary<object, int> reached = new(ReferenceEqualityComparer.Instance);
    readonly Dictionary<object, int> valued = new(ReferenceEqualityComparer.Instance);
    readonly Dictionary<int, int> reachedPlaces = [];
    bool reentrant;
    int resets;
    readonly List<OracleLinkState> states = [];
    int step;

    public IReadOnlyList<string> Failures
    {
        get
        {
            lock (gate)
                return [.. failures];
        }
    }

    public string Log
    {
        get
        {
            lock (gate)
                return log.ToString();
        }
    }

    /// <summary>
    /// Raised once the judge has taken a Reset the query announced, so that the judges of the links built over it note their input's
    /// </summary>
    public event Action? ResetAnnounced;

    public void BeginStep(int step)
    {
        lock (gate)
        {
            this.step = step;
            states.Clear();
            present.Clear();
            reached.Clear();
            valued.Clear();
            reachedPlaces.Clear();
            resets = 0;
            inputReset = false;
            reentrant = false;
            states.Add(Take());
        }
    }

    /// <summary>
    /// Checks the mirror against the states the step has passed through, the input as it stands included
    /// </summary>
    void CheckStep()
    {
        states.Add(Take());
        if (projection is not null && !identifying)
        {
            CheckPlaces();
            return;
        }
        var held = new Dictionary<object, int>(ReferenceEqualityComparer.Instance);
        var values = identifying ? new Dictionary<object, HashSet<object?>>(ReferenceEqualityComparer.Instance) : null;
        foreach (var item in mirror)
        {
            var unit = UnitOf(item);
            held[unit] = held.GetValueOrDefault(unit) + 1;
            if (values is not null)
            {
                if (!values.TryGetValue(unit, out var shown))
                    values[unit] = shown = [];
                shown.Add(((OracleIdentified<int>)(object)item!).Value);
            }
        }
        var units = new HashSet<object>(held.Keys.Concat(states.SelectMany(state => state.Counts!.Keys)), ReferenceEqualityComparer.Instance);
        var presentBefore = new Dictionary<object, int>(present, ReferenceEqualityComparer.Instance);
        foreach (var unit in units)
        {
            var holds = held.GetValueOrDefault(unit) > 0;
            for (var i = present.GetValueOrDefault(unit); i < states.Count; ++i)
                if (states[i].Counts!.GetValueOrDefault(unit) > 0 == holds)
                {
                    present[unit] = i;
                    break;
                }
        }
        foreach (var unit in units)
        {
            var count = held.GetValueOrDefault(unit);
            var shown = values?.GetValueOrDefault(unit);
            var from = reached.GetValueOrDefault(unit);
            var at = -1;
            var earlier = false;
            for (var i = 0; i < states.Count; ++i)
                if (states[i].Counts!.GetValueOrDefault(unit) == count)
                {
                    if (i >= from)
                    {
                        at = i;
                        break;
                    }
                    earlier = true;
                }
            var later = states.Skip(from).Select(state => state.Counts!.GetValueOrDefault(unit)).ToList();
            if (shown is not null)
                CheckValues(unit, shown);
            if (at >= 0)
                reached[unit] = at;
            else if (count > later.Min() && count < later.Max())
                continue;
            else if (earlier)
                Fail("glitch: went back", $"{unit} is held {count} times, as only an earlier input state of the step gives it");
            else
                Fail("glitch: no input state", $"{unit} is held {count} times, which no input state of the step gives it, giving [{string.Join(",", states.Select(state => state.Counts!.GetValueOrDefault(unit)))}]");
        }
        if (key is not null)
        {
            var candidates = new List<IReadOnlyList<object?>>();
            foreach (var item in mirror)
            {
                var keys = new List<object?>();
                for (var i = presentBefore.GetValueOrDefault(item!); i < states.Count; ++i)
                    if (states[i].Counts!.GetValueOrDefault(item!) > 0)
                        keys.Add(states[i].Keys![item!]);
                if (keys.Count > 0)
                    candidates.Add(keys);
            }
            if (!OracleSorting.Feasible(candidates, keyOrder!))
                Fail("glitch: order", $"the mirror [{Show(mirror)}] is in an order no key of the step's input states gives");
        }
    }

    /// <summary>
    /// The results an identifying projection's mirror shows for an element must each be one an input state of the step gives it where it is held, from the state its one result last matched on, and where it shows one result that state is the earliest from there to give it, as the model checks a unit's contribution apart from how often it is held
    /// </summary>
    void CheckValues(object unit, HashSet<object?> shown)
    {
        var from = valued.GetValueOrDefault(unit);
        foreach (var value in shown)
        {
            var at = -1;
            var earlier = false;
            for (var i = 0; i < states.Count; ++i)
                if (states[i].Counts!.GetValueOrDefault(unit) > 0 && Equals(states[i].Keys![unit], value))
                {
                    if (i >= from)
                    {
                        at = i;
                        break;
                    }
                    earlier = true;
                }
            if (at < 0)
                Fail(earlier ? "glitch: went back" : "glitch: no input state", $"{unit} shows the result {value}, which {(earlier ? "only an earlier input state of the step gives it" : "no input state of the step gives it")}, giving [{string.Join(",", states.Select(state => state.Counts!.GetValueOrDefault(unit) > 0 ? state.Keys![unit] : "nothing"))}]");
            else if (shown.Count == 1)
                valued[unit] = at;
        }
    }

    /// <summary>
    /// A projection's mirror, in a step leaving its input's elements where they were, must hold at each place a result an input state of the step gives that place, never going back
    /// </summary>
    void CheckPlaces()
    {
        var first = states[0].Input;
        if (mirror.Count != first.Count || states.Any(state => !state.Input.SequenceEqual(first, ReferenceEqualityComparer.Instance)))
            return;
        for (var place = 0; place < mirror.Count; ++place)
        {
            var from = reachedPlaces.GetValueOrDefault(place);
            var at = -1;
            var earlier = false;
            for (var i = 0; i < states.Count; ++i)
                if (Equals(states[i].Results![place], mirror[place]))
                {
                    if (i >= from)
                    {
                        at = i;
                        break;
                    }
                    earlier = true;
                }
            if (at >= 0)
                reachedPlaces[place] = at;
            else
                Fail(earlier ? "glitch: went back" : "glitch: no input state", $"at {place} the mirror holds {mirror[place]}, where the step's input states give [{string.Join(",", states.Select(state => state.Results![place]))}]");
        }
    }

    public void Dispose() =>
        query.CollectionChanged -= QueryCollectionChanged;

    void Fail(string check, string detail)
    {
        if (!failures.Exists(failure => failure.StartsWith(check + ":", StringComparison.Ordinal)))
            failures.Add($"{check}: {(step < 0 ? "while the writers ran" : $"step {step}")}: {name}: {detail}");
    }

    bool Held(int index, List<T> items, NotifyCollectionChangedAction action)
    {
        if (index >= 0 && index + items.Count <= mirror.Count && mirror.Skip(index).Take(items.Count).SequenceEqual(items))
            return true;
        Fail("announcement: valid", $"{action} says it takes [{Show(items)}] at {index}, the mirror holds [{Show(mirror)}]");
        return false;
    }

    public void NoteInputReset()
    {
        lock (gate)
            inputReset = true;
    }

    public void NoteReentrant()
    {
        lock (gate)
            reentrant = true;
    }

    /// <summary>
    /// What is wrong with what the query holds at rest, given its input as it stands, if anything
    /// </summary>
    string? Owed(IReadOnlyList<T> held)
    {
        var given = input();
        if (predicate is not null)
        {
            var owed = given.Where(predicate).ToList();
            return held.Cast<OracleItem>().SequenceEqual(owed) ? null : $"query [{Show(held)}], owed [{Show(owed)}]";
        }
        if (projection is not null && identifying)
        {
            var owed = given.Select(item => OracleIdentified<int>.Of(item, projection(item))).ToList();
            return held.Cast<OracleIdentified<int>>().SequenceEqual(owed) ? null : $"query [{Show(held)}], owed [{Show(owed)}]";
        }
        if (projection is not null)
        {
            var owed = given.Select(projection).ToList();
            return held.Cast<int>().SequenceEqual(owed) ? null : $"query [{Show(held)}], owed [{Show(owed)}]";
        }
        var items = held.Cast<OracleItem>().ToList();
        var counts = new Dictionary<OracleItem, int>(ReferenceEqualityComparer.Instance);
        foreach (var item in given)
            counts[item] = counts.GetValueOrDefault(item) + 1;
        foreach (var item in items)
            counts[item] = counts.GetValueOrDefault(item) - 1;
        if (counts.Values.Any(count => count != 0))
            return $"query [{Show(items)}] holds other elements than its input [{Show(given)}]";
        for (var i = 1; i < items.Count; ++i)
            if (keyOrder!.Compare(key!(items[i - 1]), key!(items[i])) > 0)
                return $"query [{Show(items)}] has keys [{Show(items.Select(key!))}] out of order";
        return null;
    }

    void QueryCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        var overlapped = Interlocked.Increment(ref inside) > 1;
        try
        {
            lock (gate)
            {
                if (overlapped)
                    Fail("announcement: overlapped", $"{e.Action} was raised while another announcement of the query was being handled");
                log.Append(e.Action switch
                {
                    NotifyCollectionChangedAction.Add => $"+{Show(e.NewItems!.Cast<object>())}@{e.NewStartingIndex} ",
                    NotifyCollectionChangedAction.Remove => $"-{Show(e.OldItems!.Cast<object>())}@{e.OldStartingIndex} ",
                    NotifyCollectionChangedAction.Replace => $"~{Show(e.OldItems!.Cast<object>())}>{Show(e.NewItems!.Cast<object>())}@{e.NewStartingIndex} ",
                    NotifyCollectionChangedAction.Move => $"^{Show(e.NewItems!.Cast<object>())}@{e.OldStartingIndex}>{e.NewStartingIndex} ",
                    _ => "reset "
                });
                Replay(e);
                if (eachAnnouncement)
                {
                    if (!mirror.SequenceEqual(query))
                        Fail("handler: state", $"after {e.Action} the mirror holds [{Show(mirror)}] and the query [{Show(query)}]");
                    if (states.Count > 0)
                        CheckStep();
                }
            }
        }
        finally
        {
            Interlocked.Decrement(ref inside);
        }
        if (e.Action == NotifyCollectionChangedAction.Reset)
            ResetAnnounced?.Invoke();
    }

    public void Record()
    {
        lock (gate)
            if (states.Count > 0)
                states.Add(Take());
    }

    void Replay(NotifyCollectionChangedEventArgs e)
    {
        var oldItems = e.OldItems?.Cast<T>().ToList() ?? [];
        var newItems = e.NewItems?.Cast<T>().ToList() ?? [];
        switch (e.Action)
        {
            case NotifyCollectionChangedAction.Add:
                if (e.NewStartingIndex >= 0 && e.NewStartingIndex <= mirror.Count)
                    mirror.InsertRange(e.NewStartingIndex, newItems);
                else
                    Fail("announcement: valid", $"Add says it puts {newItems.Count} items at {e.NewStartingIndex}, the mirror holds {mirror.Count}");
                break;
            case NotifyCollectionChangedAction.Remove:
                if (Held(e.OldStartingIndex, oldItems, e.Action))
                    mirror.RemoveRange(e.OldStartingIndex, oldItems.Count);
                break;
            case NotifyCollectionChangedAction.Replace:
                if (Held(e.OldStartingIndex, oldItems, e.Action))
                {
                    mirror.RemoveRange(e.OldStartingIndex, oldItems.Count);
                    mirror.InsertRange(e.OldStartingIndex, newItems);
                }
                break;
            case NotifyCollectionChangedAction.Move:
                if (Held(e.OldStartingIndex, oldItems, e.Action))
                {
                    mirror.RemoveRange(e.OldStartingIndex, oldItems.Count);
                    if (e.NewStartingIndex >= 0 && e.NewStartingIndex <= mirror.Count)
                        mirror.InsertRange(e.NewStartingIndex, newItems);
                    else
                        Fail("announcement: valid", $"Move says it puts {newItems.Count} items at {e.NewStartingIndex}, the mirror holds {mirror.Count}");
                }
                break;
            case NotifyCollectionChangedAction.Reset:
                ++resets;
                mirror.Clear();
                mirror.AddRange(query);
                break;
        }
    }

    public void Rest(int step)
    {
        lock (gate)
        {
            this.step = step;
            log.Append("| ");
            var held = query.ToList();
            if (!mirror.SequenceEqual(held))
                Fail("rest: mirror", $"mirror [{Show(mirror)}], query [{Show(held)}]");
            if (query.Count != held.Count)
                Fail("rest: count", $"Count {query.Count}, enumerated {held.Count}");
            if (query.OperationFault is { } fault)
                Fail("rest: fault", $"{fault.GetType().Name}: {fault.Message}");
            if (Owed(held) is { } wrong)
                Fail("rest: state", wrong);
            if (eachAnnouncement && resets > 0 && !inputReset && !reentrant)
                Fail("announcement: reset", $"{resets} Reset{(resets == 1 ? "" : "s")} in a step whose input announced none and in which no consumer's code changed a source while a query took a change");
        }
    }

    static string Show<TItem>(IEnumerable<TItem> items) =>
        string.Join(",", items);

    /// <summary>
    /// What the query owes its input as it stands
    /// </summary>
    OracleLinkState Take()
    {
        var given = input();
        if (projection is not null && !identifying)
            return new OracleLinkState(given, null, null, [.. given.Select(item => (object?)projection(item))]);
        var counts = new Dictionary<object, int>(ReferenceEqualityComparer.Instance);
        Dictionary<object, object?>? keys = key is null && !identifying ? null : new(ReferenceEqualityComparer.Instance);
        foreach (var item in given)
            if (predicate is null || predicate(item))
            {
                counts[item] = counts.GetValueOrDefault(item) + 1;
                if (keys is not null)
                    keys[item] = identifying ? projection!(item) : key!(item);
            }
        return new OracleLinkState(given, counts, keys, null);
    }

    /// <summary>
    /// The unit an item of the query is: an element for a filter or an ordering, and the element a result names for an identifying projection
    /// </summary>
    object UnitOf(T item) =>
        identifying ? ((OracleIdentified<int>)(object)item!).Source : item!;

    public void Writing()
    {
        lock (gate)
            step = -1;
    }
}

/// <summary>
/// Makes chain plays from seeds and plays them: sources the writers change, queries built over the sources and over one another, each judged against its input, after every step where one writer plays and once every writer has finished where several play at once on threads of their own, while a reader reads every query
/// </summary>
static class OracleChains
{
    /// <summary>
    /// How long the writers of a threaded play have to finish before the play is held to hang
    /// </summary>
    public static readonly TimeSpan JoinLimit = TimeSpan.FromSeconds(60);

    /// <summary>
    /// The plan of a seed: with one writer, a step at a time judged after each, some steps arming a handler; with more, writers on threads of their own judged once all have finished, each source holding an element at most once
    /// </summary>
    public static OracleChainPlan MakePlan(int seed, int writers = 1, int steps = 0)
    {
        var random = new Random(seed ^ 0x5c4a);
        const int poolSize = 8;
        const int targetCount = 3;
        var threaded = writers > 1;
        var sourceCount = threaded || random.Next(2) == 0 ? 2 : 1;
        var sources = Enumerable.Range(0, sourceCount).Select(_ =>
        {
            var indices = Enumerable.Range(0, random.Next(6)).Select(_ => random.Next(poolSize));
            return (threaded ? indices.Distinct() : indices).ToArray();
        }).ToList();
        var unguarded = Enumerable.Range(0, sourceCount).Select(_ => random.Next(2) == 0).ToList();
        var links = new List<OracleLink>();
        var linkCount = random.Next(2, 5);
        for (var i = 0; i < linkCount; ++i)
        {
            var inputs = Enumerable.Range(0, links.Count).Where(j => links[j].Operator != OracleOperator.Select).ToList();
            var input = i == 0 || inputs.Count == 0 || random.Next(5) < 2 ? -1 - random.Next(sourceCount) : inputs[random.Next(inputs.Count)];
            var @operator = i == 0 ? (random.Next(2) == 0 ? OracleOperator.Where : OracleOperator.OrderBy) : (OracleOperator)random.Next(3);
            links.Add(new OracleLink(@operator, input, random.Next(OracleChainLambdas.Count(@operator)), @operator == OracleOperator.OrderBy && random.Next(2) == 0, @operator == OracleOperator.Select && random.Next(2) == 0));
        }
        if (links.All(link => link.Input < 0))
            links[^1] = links[^1] with { Input = 0 };
        if (steps <= 0)
            steps = threaded ? 400 : 30;
        var plans = Enumerable.Range(0, writers).Select(_ => (IReadOnlyList<OracleChainAction>)Enumerable.Range(0, steps).Select(_ => MakeAction(random, sourceCount, poolSize, targetCount, !threaded)).ToList()).ToList();
        return new OracleChainPlan(seed, poolSize, targetCount, sources, unguarded, links, plans);
    }

    /// <summary>
    /// The one-writer plan of a seed with each of its handlers drawn again from every kind, those which clear, reset and replace included, apart from the seed's plan so that its other steps stay the ones it always had
    /// </summary>
    public static OracleChainPlan MakeHandledPlan(int seed)
    {
        var plan = MakePlan(seed);
        var random = new Random(seed ^ 0x3a1d);
        return plan with { Writers = [[.. plan.Writers[0].Select(action => action.Kind == OracleChainActionKind.Arm ? action with { B = random.Next(6) } : action)]] };
    }

    static OracleChainAction MakeAction(Random random, int sourceCount, int poolSize, int targetCount, bool arming)
    {
        var roll = random.Next(21);
        var source = random.Next(sourceCount);
        return roll switch
        {
            < 3 => new(OracleChainActionKind.Insert, source, random.Next(8), random.Next(poolSize)),
            < 5 => new(OracleChainActionKind.Remove, source, random.Next(8), 0),
            6 => new(OracleChainActionKind.Replace, source, random.Next(8), random.Next(poolSize)),
            7 => new(OracleChainActionKind.ReplaceSame, source, random.Next(8), 0),
            8 => new(OracleChainActionKind.Move, source, random.Next(8), random.Next(8)),
            9 when random.Next(3) == 0 => new(OracleChainActionKind.Reset, source, random.Next(), 0),
            9 or 5 => new(OracleChainActionKind.AddRange, source, 0, random.Next(poolSize), random.Next(1, 4)),
            < 13 => new(OracleChainActionKind.Rank, 0, random.Next(poolSize), random.Next(10)),
            < 15 => new(OracleChainActionKind.Score, 0, random.Next(poolSize), random.Next(10)),
            15 => new(OracleChainActionKind.Use, 0, random.Next(poolSize), random.Next(2)),
            16 => new(OracleChainActionKind.Tag, 0, random.Next(poolSize), random.Next(3)),
            17 => new(OracleChainActionKind.Team, 0, random.Next(poolSize), random.Next(targetCount)),
            18 => new(OracleChainActionKind.Shared, 0, random.Next(targetCount), 0),
            19 when arming => new(OracleChainActionKind.Arm, source, random.Next(8), random.Next(3), random.Next(10)),
            _ => new(OracleChainActionKind.TargetRank, 0, random.Next(targetCount), random.Next(10))
        };
    }

    /// <summary>
    /// Performs a change of a source while holding it, so that writers on several threads change each source one at a time and each change is announced before the next is made; where each element may be held at most once, a change which would hold one twice is not made
    /// </summary>
    static void Change(OracleChainAction action, OracleCollection<OracleItem> source, OracleItem[] pool, bool distinct, OracleChainSkips skips)
    {
        lock (source)
        {
            var count = source.Count;
            if ((skips & OracleChainSkips.SelfReplacements) != 0 && count > 0 && (action.Kind == OracleChainActionKind.ReplaceSame || action.Kind == OracleChainActionKind.Replace && ReferenceEquals(source[action.A % count], pool[action.B % pool.Length])))
                return;
            switch (action.Kind)
            {
                case OracleChainActionKind.Insert when !distinct || !source.Contains(pool[action.B % pool.Length]):
                    source.Insert(action.A % (count + 1), pool[action.B % pool.Length]);
                    break;
                case OracleChainActionKind.Remove when count > 0:
                    source.RemoveAt(action.A % count);
                    break;
                case OracleChainActionKind.Replace when count > 0 && (!distinct || !source.Contains(pool[action.B % pool.Length])):
                    source[action.A % count] = pool[action.B % pool.Length];
                    break;
                case OracleChainActionKind.ReplaceSame when count > 0:
                    var index = action.A % count;
                    source[index] = source[index];
                    break;
                case OracleChainActionKind.Move when count > 1:
                    source.Move(action.A % count, action.B % count);
                    break;
                case OracleChainActionKind.Clear:
                    source.Clear();
                    break;
                case OracleChainActionKind.Reset:
                    var random = new Random(action.A);
                    var reset = Enumerable.Range(0, random.Next(0, 6)).Select(_ => pool[random.Next(pool.Length)]);
                    source.Reset((distinct ? reset.Distinct() : reset).ToList());
                    break;
                case OracleChainActionKind.AddRange:
                    var added = Enumerable.Range(0, action.C).Select(j => pool[(action.B + j) % pool.Length]);
                    if (distinct)
                        added = added.Distinct().Where(item => !source.Contains(item));
                    var range = added.ToList();
                    if (range.Count > 0)
                        source.AddRange(range);
                    break;
            }
        }
    }

    /// <summary>
    /// Performs a step other than the arming of a handler
    /// </summary>
    static void Perform(OracleChainAction action, IReadOnlyList<OracleCollection<OracleItem>> sources, OracleItem[] pool, OracleTarget[] targets, OracleHolder holder, bool distinct, OracleChainSkips skips = OracleChainSkips.None)
    {
        if (action.IsStructural)
        {
            Change(action, sources[action.Source], pool, distinct, skips);
            return;
        }
        switch (action.Kind)
        {
            case OracleChainActionKind.Rank:
                pool[action.A % pool.Length].Rank = action.B;
                break;
            case OracleChainActionKind.Score:
                pool[action.A % pool.Length].Score = action.B;
                break;
            case OracleChainActionKind.Use:
                pool[action.A % pool.Length].Use = action.B == 1;
                break;
            case OracleChainActionKind.Tag:
                pool[action.A % pool.Length].Tag = action.B switch { 0 => "", 1 => "a", _ => "ba" };
                break;
            case OracleChainActionKind.Team:
                pool[action.A % pool.Length].Team = targets[action.B % targets.Length];
                break;
            case OracleChainActionKind.TargetRank:
                targets[action.A % targets.Length].Rank = action.B;
                break;
            case OracleChainActionKind.Shared:
                holder.Shared = targets[action.A % targets.Length];
                break;
        }
    }

    /// <summary>
    /// What an armed handler does: inserts an element into its source, removes one from it, sets an element's rank, or clears its source, resets it or replaces an element of it
    /// </summary>
    static OracleChainAction Armed(OracleChainAction arm) =>
        arm.B switch
        {
            0 => new(OracleChainActionKind.Insert, arm.Source, arm.C, arm.C + 3),
            1 => new(OracleChainActionKind.Remove, arm.Source, arm.C, 0),
            3 => new(OracleChainActionKind.Clear, arm.Source, 0, 0),
            4 => new(OracleChainActionKind.Reset, arm.Source, arm.A * 10 + arm.C, 0),
            5 => new(OracleChainActionKind.Replace, arm.Source, arm.C, arm.A),
            _ => new(OracleChainActionKind.Rank, 0, arm.C, arm.A)
        };

    /// <summary>
    /// What a reader finds wrong reading a query while the writers run, enumerating it, then reading its count and each place by its indexer, as a check and what it found: anything thrown but the indexer's refusal of an index past its count, which another thread may have shrunk meanwhile and which a query also throws where its count and its contents disagree, so that the reader leaves that disagreement to the other checks, and for a query of elements, an element yielded which is no element of the pool, or yielded twice where each source holds each element once
    /// </summary>
    static (string Check, string Detail)? Read<TItem>(IObservableCollectionQuery<TItem> query, IReadOnlySet<object>? pool)
    {
        var items = new List<TItem>();
        try
        {
            foreach (var item in query)
                items.Add(item);
        }
        catch (Exception ex)
        {
            return ("thrown", $"enumerating threw {ex.GetType().Name}: {ex.Message} at {Frames(ex)}");
        }
        if (pool is not null)
        {
            var seen = new HashSet<object>(ReferenceEqualityComparer.Instance);
            foreach (var item in items)
            {
                if (item is null || !pool.Contains(item))
                    return ("stranger", $"enumerating yielded {(item is null ? "null" : item)}, which is no element of the pool, in [{string.Join(",", items)}]");
                if (!seen.Add(item))
                    return ("repeat", $"enumerating yielded {item} twice in [{string.Join(",", items)}]");
            }
        }
        int count;
        try
        {
            count = query.Count;
        }
        catch (Exception ex)
        {
            return ("thrown", $"Count threw {ex.GetType().Name}: {ex.Message} at {Frames(ex)}");
        }
        for (var i = 0; i < count; ++i)
        {
            try
            {
                var item = query[i];
                if (pool is not null && (item is null || !pool.Contains(item)))
                    return ("stranger", $"the indexer yielded {(item is null ? "null" : item)} at {i}");
            }
            catch (ArgumentOutOfRangeException)
            {
                break;
            }
            catch (Exception ex)
            {
                return ("thrown", $"the indexer threw {ex.GetType().Name} at {i} of {count}: {ex.Message} at {Frames(ex)}");
            }
        }
        return null;
    }

    /// <summary>
    /// The innermost frames of what was thrown, where it was thrown
    /// </summary>
    static string Frames(Exception ex) =>
        string.Join(" < ", (ex.StackTrace ?? "").Split('\n', StringSplitOptions.RemoveEmptyEntries).Take(4).Select(frame => frame.Trim()));

    /// <summary>
    /// Plays a plan on a subject, with the steps given in place of its one writer's where they are, leaving undone the steps a one-writer replay is told to skip
    /// </summary>
    public static OracleVerdict Play(OracleChainPlan plan, bool observesElementsDirectly, IReadOnlyList<OracleChainAction>? steps = null, OracleChainSkips skips = OracleChainSkips.None)
    {
        var random = new Random(plan.Seed ^ 0x7e11);
        var targets = Enumerable.Range(0, plan.TargetCount).Select(i => new OracleTarget($"t{i}", random.Next(10))).ToArray();
        var pool = Enumerable.Range(0, plan.PoolSize).Select(i => new OracleItem($"e{i}")
        {
            Rank = random.Next(10),
            Score = random.Next(10),
            Tag = random.Next(3) switch { 0 => "", 1 => "a", _ => "ba" },
            Use = random.Next(2) == 0,
            Team = targets[random.Next(targets.Length)]
        }).ToArray();
        var holder = new OracleHolder { Shared = targets[0] };
        var sources = plan.Sources.Select((indices, s) => new OracleCollection<OracleItem>(indices.Select(i => pool[i]), plan.Unguarded[s])).ToList();
        var subject = OracleDriver.SubjectName(observesElementsDirectly);
        var thrown = new List<string>();
        var observer = OracleObservers.Create(observesElementsDirectly);
        var sourceQueries = new List<IObservableCollectionQuery<OracleItem>>();
        var queries = new List<IDisposable>();
        var elementQueries = new IObservableCollectionQuery<OracleItem>?[plan.Links.Count];
        var judges = new List<IOracleLinkJudge>();
        var overSource = sources.Select(_ => new List<IOracleLinkJudge>()).ToList();
        var overLink = new Dictionary<int, List<IOracleLinkJudge>>();
        var readers = new List<(string Name, Func<(string Check, string Detail)?> Read)>();
        var readFailures = new List<string>();
        var poolSet = new HashSet<object>(pool, ReferenceEqualityComparer.Instance);
        var hung = false;
        var together = 0;
        var passes = 0;
        var world = new OracleWorld();
        var previousWorld = OracleWorld.Current;
        (int Leaf, OracleChainAction Act)? armed = null;
        var armedActing = false;
        try
        {
            foreach (var source in sources)
                sourceQueries.Add(observer.ObserveReadOnlyList((IReadOnlyList<OracleItem>)source));
            for (var i = 0; i < plan.Links.Count; ++i)
            {
                var link = plan.Links[i];
                var over = link.Input < 0 ? sourceQueries[-1 - link.Input] : elementQueries[link.Input]!;
                Func<IReadOnlyList<OracleItem>> input = link.Input < 0 ? (() => [.. sources[-1 - link.Input]]) : (() => [.. over]);
                var name = $"link {i} ({link})";
                IOracleLinkJudge judge;
                IObservableCollectionQuery<OracleItem>? elements = link.Operator switch
                {
                    OracleOperator.Where => over.ObserveWhere(OracleChainLambdas.Predicates[link.Lambda](holder)),
                    OracleOperator.OrderBy => over.ObserveOrderBy(OracleChainLambdas.Keys[link.Lambda](holder), link.Descending),
                    _ => null
                };
                if (elements is not null)
                {
                    queries.Add(elements);
                    elementQueries[i] = elements;
                    var elementJudge = new OracleLinkJudge<OracleItem>(name, elements, link, holder, input, !plan.Threaded);
                    var dependents = overLink[i] = [];
                    elementJudge.ResetAnnounced += () =>
                    {
                        foreach (var dependent in dependents)
                            dependent.NoteInputReset();
                    };
                    judge = elementJudge;
                    readers.Add((name, () => Read(elements, poolSet)));
                }
                else if (link.Identifying)
                {
                    var identified = over.ObserveSelect(OracleChainLambdas.Identified(OracleChainLambdas.Projections[link.Lambda](holder)));
                    queries.Add(identified);
                    judge = new OracleLinkJudge<OracleIdentified<int>>(name, identified, link, holder, input, !plan.Threaded);
                    readers.Add((name, () => Read(identified, null)));
                }
                else
                {
                    var projection = over.ObserveSelect(OracleChainLambdas.Projections[link.Lambda](holder));
                    queries.Add(projection);
                    judge = new OracleLinkJudge<int>(name, projection, link, holder, input, !plan.Threaded);
                    readers.Add((name, () => Read(projection, null)));
                }
                judges.Add(judge);
                (link.Input < 0 ? overSource[-1 - link.Input] : overLink[link.Input]).Add(judge);
            }
            var leaves = Enumerable.Range(0, plan.Links.Count).Where(i => !plan.Links.Any(link => link.Input == i)).ToList();
            foreach (var leaf in leaves)
                ((INotifyCollectionChanged)queries[leaf]).CollectionChanged += (_, _) =>
                {
                    if (armed is not { } arming || arming.Leaf != leaf)
                        return;
                    armed = null;
                    armedActing = true;
                    try
                    {
                        Perform(Armed(arming.Act), sources, pool, targets, holder, false, skips);
                    }
                    finally
                    {
                        armedActing = false;
                    }
                };
            foreach (var judge in judges)
                judge.Rest(0);
            if (plan.Threaded)
            {
                foreach (var judge in judges)
                    judge.Writing();
                hung = !PlayThreaded(plan, sources, pool, targets, holder, thrown, readers, readFailures, out together, out passes);
            }
            else
            {
                world.Changing = (target, member, e) =>
                {
                    var changed = sources.FindIndex(source => ReferenceEquals(source, target));
                    if (changed >= 0 && e is not null)
                    {
                        if (armedActing)
                            foreach (var judge in judges)
                                judge.NoteReentrant();
                        if (e.Action == NotifyCollectionChangedAction.Reset)
                            foreach (var judge in overSource[changed])
                                judge.NoteInputReset();
                    }
                    foreach (var judge in judges)
                        judge.Record();
                };
                OracleWorld.Current = world;
                var played = steps ?? plan.Writers[0];
                for (var i = 0; i < played.Count; ++i)
                {
                    foreach (var judge in judges)
                        judge.BeginStep(i + 1);
                    var action = played[i];
                    try
                    {
                        if (action.Kind != OracleChainActionKind.Arm)
                            Perform(action, sources, pool, targets, holder, false, skips);
                        else if ((skips & OracleChainSkips.Arms) == 0)
                            armed = (leaves[action.A % leaves.Count], action);
                    }
                    catch (Exception ex)
                    {
                        thrown.Add($"step {i + 1} ({action}): {ex.GetType().Name}: {ex.Message}");
                    }
                    if (action.Kind != OracleChainActionKind.Arm)
                        armed = null;
                    foreach (var judge in judges)
                        judge.Rest(i + 1);
                }
            }
            if (hung)
                return new OracleVerdict(subject, [$"hang: the writers or the reader did not finish within {JoinLimit.TotalSeconds:N0} s", .. readFailures], thrown, "", []);
            if (plan.Threaded)
                foreach (var judge in judges)
                    judge.Rest(1);
            var failures = judges.SelectMany(judge => judge.Failures).Concat(readFailures).ToList();
            return new OracleVerdict(subject, failures, thrown, plan.Threaded ? $"at most {together} writers changing at once; {passes} reader passes while they wrote" : string.Join(" || ", judges.Select((judge, i) => $"link {i}: {judge.Log}")), []) { WrongAtRest = [.. judges.SelectMany((judge, i) => OracleWrongAtRest.Among(judge.Failures, plan.Links[i].Operator))] };
        }
        finally
        {
            world.Changing = null;
            OracleWorld.Current = previousWorld;
            if (!hung)
            {
                foreach (var judge in judges)
                    judge.Dispose();
                try
                {
                    for (var i = queries.Count - 1; i >= 0; --i)
                        queries[i].Dispose();
                    foreach (var sourceQuery in sourceQueries)
                        sourceQuery.Dispose();
                }
                catch (Exception ex)
                {
                    thrown.Add($"disposing: {ex.GetType().Name}: {ex.Message}");
                }
            }
        }
    }

    /// <summary>
    /// Runs each writer on a thread of its own, and a reader reading every query over and over on another, all released together, and waits for the writers and then the reader, yielding whether they all finished within the limit, and how many writers were ever making a change at once; the reader notes the first of each check it fails on each query
    /// </summary>
    static bool PlayThreaded(OracleChainPlan plan, IReadOnlyList<OracleCollection<OracleItem>> sources, OracleItem[] pool, OracleTarget[] targets, OracleHolder holder, List<string> thrown, IReadOnlyList<(string Name, Func<(string Check, string Detail)?> Read)> readers, List<string> readFailures, out int together, out int passes)
    {
        using var start = new Barrier(plan.Writers.Count + 1);
        var changing = 0;
        var read = 0;
        var most = 0;
        var done = 0;
        var threads = plan.Writers.Select((steps, w) => new Thread(() =>
        {
            start.SignalAndWait();
            for (var i = 0; i < steps.Count; ++i)
                try
                {
                    var now = Interlocked.Increment(ref changing);
                    for (var seen = Volatile.Read(ref most); now > seen; seen = Volatile.Read(ref most))
                        if (Interlocked.CompareExchange(ref most, now, seen) == seen)
                            break;
                    Perform(steps[i], sources, pool, targets, holder, true);
                }
                catch (Exception ex)
                {
                    lock (thrown)
                        thrown.Add($"writer {w} step {i + 1} ({steps[i]}): {ex.GetType().Name}: {ex.Message}");
                }
                finally
                {
                    Interlocked.Decrement(ref changing);
                }
        })
        {
            IsBackground = true,
            Name = $"oracle writer {w}"
        }).ToList();
        var reader = new Thread(() =>
        {
            start.SignalAndWait();
            var noted = new HashSet<string>(StringComparer.Ordinal);
            do
            {
                foreach (var (name, reading) in readers)
                    if (reading() is { } wrong && noted.Add($"{name} {wrong.Check}"))
                        lock (readFailures)
                            readFailures.Add($"reader: {wrong.Check}: while the writers ran: {name}: {wrong.Detail}");
                Interlocked.Increment(ref read);
            }
            while (Volatile.Read(ref done) == 0);
        })
        {
            IsBackground = true,
            Name = "oracle reader"
        };
        foreach (var thread in threads)
            thread.Start();
        reader.Start();
        var deadline = DateTime.UtcNow + JoinLimit;
        together = 0;
        passes = 0;
        foreach (var thread in threads)
        {
            var left = deadline - DateTime.UtcNow;
            if (left <= TimeSpan.Zero || !thread.Join(left))
                return false;
        }
        Volatile.Write(ref done, 1);
        var remaining = deadline - DateTime.UtcNow;
        if (remaining <= TimeSpan.Zero || !reader.Join(remaining))
            return false;
        together = Volatile.Read(ref most);
        passes = Volatile.Read(ref read);
        return true;
    }

    /// <summary>
    /// Takes steps away from a one-writer play the judges fail for as long as the same check still fails on the same subject
    /// </summary>
    public static List<OracleChainAction> Shrink(OracleChainPlan plan, bool observesElementsDirectly, string check, OracleChainSkips skips = OracleChainSkips.None)
    {
        var kept = new List<OracleChainAction>(plan.Writers[0]);
        for (var pass = 0; pass < 2; ++pass)
        {
            var removedAny = false;
            for (var i = kept.Count - 1; i >= 0; --i)
            {
                var fewer = new List<OracleChainAction>(kept);
                fewer.RemoveAt(i);
                var verdict = Play(plan, observesElementsDirectly, fewer, skips);
                if (check == "thrown" ? verdict.Thrown.Count > 0 : verdict.Failed(check))
                {
                    kept = fewer;
                    removedAny = true;
                }
            }
            if (!removedAny)
                break;
        }
        return kept;
    }

    /// <summary>
    /// What a seed's one-writer play on a subject comes to: the plan, the judges' verdict, and what each link announced
    /// </summary>
    public static string Replay(int seed, bool observesElementsDirectly, bool everyHandler = false)
    {
        using var reports = new OracleUnhandledReports();
        var plan = everyHandler ? MakeHandledPlan(seed) : MakePlan(seed);
        var verdict = Play(plan, observesElementsDirectly);
        return string.Join(Environment.NewLine, plan.Describe(), verdict.ToString(), verdict.Log);
    }

    /// <summary>
    /// How many writers of a threaded play were ever making a change at once, as its verdict records it
    /// </summary>
    public static int WritersAtOnce(OracleVerdict verdict) =>
        verdict.Log.StartsWith("at most ", StringComparison.Ordinal) ? int.Parse(verdict.Log.Split(' ')[2], System.Globalization.CultureInfo.InvariantCulture) : 0;

    /// <summary>
    /// How many times the reader of a threaded play read every query while the writers ran, as its verdict records it
    /// </summary>
    public static int ReaderPasses(OracleVerdict verdict) =>
        verdict.Log.IndexOf("; ", StringComparison.Ordinal) is var at and >= 0 && verdict.Log.StartsWith("at most ", StringComparison.Ordinal) ? int.Parse(verdict.Log[(at + 2)..].Split(' ')[0], System.Globalization.CultureInfo.InvariantCulture) : 0;

    /// <summary>
    /// The name of the check a failure records, which is what comes before its second colon, or before its first where it has one only
    /// </summary>
    public static string CheckOf(string failure)
    {
        var first = failure.IndexOf(':', StringComparison.Ordinal);
        if (first < 0)
            return failure;
        var second = failure.IndexOf(':', first + 1);
        return second < 0 ? failure[..first] : failure[..second];
    }

    /// <summary>
    /// The check a verdict fails first, or <c>thrown</c> where it fails none and something was thrown, or nothing where it passes
    /// </summary>
    static (string Check, string Detail)? FirstFailure(OracleVerdict verdict) =>
        verdict.Failures.Count > 0 ? (CheckOf(verdict.Failures[0]), verdict.Failures[0]) : verdict.Thrown.Count > 0 ? ("thrown", verdict.Thrown[0]) : null;

    /// <summary>
    /// Tells what a failed one-writer play needs by replaying it with steps left undone: where it passes once no element of a source is replaced by itself, it needs that (r3-93's class); where it passes once no handler is armed either, it needs a handler's nested change; otherwise it is residual, named by what the replay with both left undone fails first
    /// </summary>
    static (string Class, OracleChainSkips Skips, string Check, string Detail) Classify(OracleChainPlan plan, bool observesElementsDirectly, string check, string detail)
    {
        if (FirstFailure(Play(plan, observesElementsDirectly, null, OracleChainSkips.SelfReplacements)) is not { } withoutSelf)
            return ("needs a replacement of an element by itself (r3-93)", OracleChainSkips.None, check, detail);
        if (FirstFailure(Play(plan, observesElementsDirectly, null, OracleChainSkips.SelfReplacements | OracleChainSkips.Arms)) is not { } withoutArms)
            return ("needs a handler's nested change", OracleChainSkips.SelfReplacements, withoutSelf.Check, withoutSelf.Detail);
        return ("residual", OracleChainSkips.SelfReplacements | OracleChainSkips.Arms, withoutArms.Check, withoutArms.Detail);
    }

    /// <summary>
    /// Plays seeds from one on, on each subject, until the rounds are done or the time to stop has come, with the number of writers given, and writes a report of what the judges failed: by subject and check, and for one writer by what a failure needs as well, with up to five examples of each, a one-writer example shrunk, of what was left wrong at rest, and of the reports no handler marked as handled; a one-writer seed which arms a handler is played again with its handlers drawn from every kind
    /// </summary>
    public static string Run(int rounds, int writers, DateTime? stop, Action<string>? progress = null)
    {
        const int examplesEach = 5;
        var counts = new SortedDictionary<string, int>(StringComparer.Ordinal);
        var examples = new SortedDictionary<string, List<string>>(StringComparer.Ordinal);
        var failedPlays = 0;
        var played = 0;
        var steps = 0;
        var overlapping = 0;
        long readerPasses = 0;
        var stopped = "";
        var handled = 0;
        var atRest = new OracleRestReport();
        using var reports = new OracleUnhandledReports();
        for (var seed = 1; seed <= rounds && (stop is null || DateTime.Now < stop) && stopped.Length == 0; ++seed)
        {
            var own = MakePlan(seed, writers);
            List<(OracleChainPlan Plan, bool ObservesElementsDirectly, string Name)> plays = [(own, false, $"{seed}"), (own, true, $"{seed}")];
            if (!own.Threaded && own.Writers[0].Any(action => action.Kind == OracleChainActionKind.Arm))
            {
                ++handled;
                var every = MakeHandledPlan(seed);
                plays.AddRange([(every, false, $"{seed} with every handler"), (every, true, $"{seed} with every handler")]);
            }
            foreach (var (plan, observesElementsDirectly, name) in plays)
            {
                OracleVerdict verdict;
                try
                {
                    verdict = reports.Play(name, observesElementsDirectly, () => Play(plan, observesElementsDirectly), verdict => FirstFailure(verdict) is not null);
                }
                catch (Exception ex)
                {
                    verdict = new OracleVerdict(OracleDriver.SubjectName(observesElementsDirectly), [$"harness: {ex.GetType().Name}: {ex.Message}"], [], "", []);
                }
                steps += plan.Writers.Sum(writer => writer.Count);
                if (WritersAtOnce(verdict) > 1)
                    ++overlapping;
                readerPasses += ReaderPasses(verdict);
                atRest.Take(name, verdict, plan.Threaded ? null : () => Play(plan, observesElementsDirectly, null, OracleChainSkips.Arms), plan.Threaded ? null : () => Play(plan, true), plan.Threaded ? null : check => plan.Describe(Shrink(plan, observesElementsDirectly, check)));
                if (FirstFailure(verdict) is not { } first)
                    continue;
                ++failedPlays;
                var subjectKey = $"{verdict.Subject}{(ReferenceEquals(plan, own) ? "" : " with every handler")}";
                string key;
                string example;
                if (plan.Threaded || first.Check.StartsWith("hang", StringComparison.Ordinal) || first.Check.StartsWith("harness", StringComparison.Ordinal))
                {
                    key = $"{subjectKey}: {first.Check}";
                    example = $"seed {name} on {verdict.Subject}: {string.Join(" | ", verdict.Failures.Take(4))}{(verdict.Thrown.Count > 0 ? $"; thrown: {verdict.Thrown[0]}" : "")}; {plan.Describe()}";
                }
                else
                {
                    var (@class, skips, check, detail) = Classify(plan, observesElementsDirectly, first.Check, first.Detail);
                    key = $"{subjectKey}: {@class}: {check}";
                    example = counts.GetValueOrDefault(key) < examplesEach ? $"seed {name} on {verdict.Subject}: {detail}; shrunk{(skips == OracleChainSkips.None ? "" : $", leaving undone {skips}")}: {plan.Describe(Shrink(plan, observesElementsDirectly, check, skips))}" : "";
                }
                counts[key] = counts.GetValueOrDefault(key) + 1;
                if (!examples.TryGetValue(key, out var kept))
                    examples[key] = kept = [];
                if (kept.Count < examplesEach && example.Length > 0)
                    kept.Add(example);
                if (first.Check.StartsWith("hang", StringComparison.Ordinal))
                {
                    stopped = $"Stopped at seed {seed}: a play hung, and its writers may still hold what later plays would need.";
                    break;
                }
            }
            ++played;
            if (played % 100 == 0)
                progress?.Invoke($"{played:N0} seeds, {failedPlays:N0} failed plays");
        }
        var report = new List<string>
        {
            $"# Oracle {(writers > 1 ? "thread" : "chain")} soak report",
            "",
            $"{played:N0} seeds played on both subjects, seeds 1 to {played:N0}, {writers} writer{(writers == 1 ? "" : "s")} a play, {steps:N0} steps in all; {failedPlays:N0} plays failed.",
            reports.Headline
        };
        if (writers > 1)
            report.Add($"In {overlapping:N0} plays two writers or more were making a change at once; the reader read every query {readerPasses:N0} times in all while the writers ran.");
        if (handled > 0)
            report.Add($"{handled:N0} of the seeds arm a handler, and were played again with their handlers drawn from every kind.");
        if (stopped.Length > 0)
            report.Add(stopped);
        report.Add("");
        report.AddRange(atRest.Lines());
        report.AddRange(reports.Lines());
        report.Add(writers > 1 ? "## By subject and check" : "## By subject, what a failure needs, and check");
        report.Add("");
        report.AddRange(counts.Select(pair => $"- {pair.Key}: {pair.Value:N0}"));
        report.Add("");
        report.Add($"## Examples, up to {examplesEach} of each");
        foreach (var (key, kept) in examples)
        {
            report.Add("");
            report.Add($"### {key}");
            report.Add("");
            report.AddRange(kept.Select(line => $"- {line}"));
        }
        return string.Join(Environment.NewLine, report);
    }
}
