namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// The operators the oracle models
/// </summary>
public enum OracleOperator
{
    Where,
    Select,
    OrderBy
}

/// <summary>
/// A unit's contribution which the contract allows to be any of several, because the unit read a member nothing is heard to change, which has held more than one value since the unit's last required evaluation
/// </summary>
sealed record OracleChoices(IReadOnlyList<object?> Options)
{
    public override string ToString() =>
        $"one of {string.Join("|", Options)}";
}

/// <summary>
/// An ordering's contribution from a unit present in it: its key
/// </summary>
sealed record OracleKey(object? Key)
{
    public override string ToString() =>
        $"key {Key}";
}

/// <summary>
/// Counts of what the model's evaluations came to: a result made again equal, a result or fault changed, an element faulted afresh, an arrival faulted, an arrival pinning a value apart from a unit already present, an ignored member seen at a new value, and a pinned value first reached by an evaluation after a faulted one, having moved since its unit arrived
/// </summary>
sealed class OracleSignals
{
    public int ArrivedFaulted;
    public int Changed;
    public int Drifted;
    public int FaultEntered;
    public int PinnedApart;
    public int PinnedPastAFault;
    /// <summary>
    /// How many pins units let go of because an evaluation decided against every place they are read, and how many of those a later evaluation read again
    /// </summary>
    public int BranchReleased;
    public int BranchReentered;
    /// <summary>
    /// How many times a unit's evaluation decided against every place of a read of an announcing constant it had reached, which a query observing its elements itself lets go of as a part with no pins
    /// </summary>
    public int PartReleased;
    public int RemadeEqual;
    /// <summary>
    /// How many times a unit was owed, besides what it pinned, its result with a value nothing announces read as it now is
    /// </summary>
    public int OwedAsNow;

    public OracleSignals Copy() =>
        (OracleSignals)MemberwiseClone();
}

/// <summary>
/// One element's pins, what its last required evaluation read that announces, and what it is owed
/// </summary>
sealed class OracleUnit(object element)
{
    public readonly List<(object? Result, Exception? Fault)> Alternatives = [];
    /// <summary>
    /// How many values nothing announces had been moved when the unit arrived
    /// </summary>
    public int ArrivedAt;
    /// <summary>
    /// How many times a refusing element had been asked to take a handler as the unit last arrived while unheard, and how many occurrences arrived with that, each of which the query owes to ask it again for
    /// </summary>
    public (int Before, int Arrivals) Asked;
    public Exception? Fault;
    public (object? Target, MemberInfo Member)? IgnoredRead;
    public readonly List<object?> IgnoredSeen = [];
    public int Occurrences;
    public readonly Dictionary<(MemberInfo Member, object? Target), (object? Value, System.Runtime.ExceptionServices.ExceptionDispatchInfo? Fault)> Pins = new(OracleReads.PinKeys.Instance);
    /// <summary>
    /// The pin each place of a pinned read last read for this unit, where the model lets pins go as branches are decided against
    /// </summary>
    public readonly Dictionary<int, (MemberInfo Member, object? Target)> PlaceKeys = [];
    public readonly HashSet<(object Target, string Member)> Reads = new(OracleReads.ReadKeys.Instance);
    /// <summary>
    /// The pins this unit let go of, which a later read takes again
    /// </summary>
    public readonly HashSet<(MemberInfo Member, object? Target)> Released = new(OracleReads.PinKeys.Instance);
    /// <summary>
    /// The reads of announcing constants this unit has reached and not since decided against every place of, by their index among the rewriter's
    /// </summary>
    public readonly HashSet<int> HeldParts = [];
    public object? Result;

    public object Element { get; } = element;
}

/// <summary>
/// What the model's copy of a lambda reads through: each pinned read answered from the unit's pin, taken at its first execution, each announced read recorded, and an ignored member read or overridden
/// </summary>
public sealed class OracleReads
{
    /// <summary>
    /// Compares pin keys: the member by equality, the target by reference
    /// </summary>
    internal sealed class PinKeys :
        IEqualityComparer<(MemberInfo Member, object? Target)>
    {
        public static readonly PinKeys Instance = new();

        public bool Equals((MemberInfo Member, object? Target) x, (MemberInfo Member, object? Target) y) =>
            x.Member.Equals(y.Member) && ReferenceEquals(x.Target, y.Target);

        public int GetHashCode((MemberInfo Member, object? Target) obj) =>
            HashCode.Combine(obj.Member, obj.Target is null ? 0 : RuntimeHelpers.GetHashCode(obj.Target));
    }

    /// <summary>
    /// Compares announced reads: the target by reference, the member by name
    /// </summary>
    internal sealed class ReadKeys :
        IEqualityComparer<(object Target, string Member)>
    {
        public static readonly ReadKeys Instance = new();

        public bool Equals((object Target, string Member) x, (object Target, string Member) y) =>
            ReferenceEquals(x.Target, y.Target) && x.Member == y.Member;

        public int GetHashCode((object Target, string Member) obj) =>
            HashCode.Combine(RuntimeHelpers.GetHashCode(obj.Target), obj.Member);
    }

    /// <summary>
    /// The member name under which a collection's contents are recorded as read and announced as changed
    /// </summary>
    public const string Contents = "<contents>";

    /// <summary>
    /// The member name under which an indexer is announced
    /// </summary>
    public const string Indexer = "Item[]";

    object? ignoredOverride;
    bool overriding;
    HashSet<(object Target, string Member)>? reads;
    bool storing;
    OracleUnit? unit;
    /// <summary>
    /// The pins the evaluation under way reads as they now are rather than as its unit pinned them, which are values nothing announces that were moved since the unit arrived
    /// </summary>
    HashSet<(MemberInfo Member, object? Target)>? current;

    /// <summary>
    /// The branch sites the evaluation under way decided, and the arms of them it entered
    /// </summary>
    internal HashSet<int> Decided { get; } = [];

    internal HashSet<(int Site, int Arm)> Entered { get; } = [];

    /// <summary>
    /// The places of reads of announcing constants the evaluation under way reached
    /// </summary>
    internal HashSet<int> Reached { get; } = [];

    /// <summary>
    /// How many pins the evaluation under way read again after its unit let them go
    /// </summary>
    internal int Reentered { get; private set; }

    internal void Begin(OracleUnit unit, HashSet<(object Target, string Member)> reads, bool storing, bool overriding, object? ignoredOverride, HashSet<(MemberInfo Member, object? Target)>? current = null)
    {
        this.unit = unit;
        this.current = current;
        this.reads = reads;
        this.storing = storing;
        this.overriding = overriding;
        this.ignoredOverride = ignoredOverride;
        Decided.Clear();
        Entered.Clear();
        Reached.Clear();
        Reentered = 0;
    }

    /// <summary>
    /// Notes that a branch site decided which arm it takes, with the value it decided by
    /// </summary>
    public TValue Decide<TValue>(int site, TValue value)
    {
        Decided.Add(site);
        return value;
    }

    /// <summary>
    /// Notes that a branch site decided, where it decides by completing rather than by a value
    /// </summary>
    public void DecideSite(int site) =>
        Decided.Add(site);

    /// <summary>
    /// Notes that an arm of a branch site was entered
    /// </summary>
    public void Enter(int site, int arm) =>
        Entered.Add((site, arm));

    /// <summary>
    /// Notes that a place of a read of an announcing constant was reached
    /// </summary>
    public void Reach(int place) =>
        Reached.Add(place);

    /// <summary>
    /// The object announcing for a target: a notifying value type announces through what its copies share
    /// </summary>
    internal static object Identity(object target) =>
        target is OracleGauge gauge ? gauge.Core : target;

    public TValue Announced<TTarget, TValue>(string member, TTarget target, Func<TTarget, TValue> read)
    {
        if (target is not null)
            reads!.Add((Identity(target), member));
        return read(target);
    }

    public TCollection CollectionContents<TCollection>(TCollection collection)
    {
        if (collection is not null)
            reads!.Add((collection, Contents));
        return collection;
    }

    public TValue Ignored<TTarget, TValue>(MemberInfo member, TTarget target, Func<TTarget, TValue> read)
    {
        unit!.IgnoredRead = (target, member);
        return overriding ? (TValue)ignoredOverride! : read(target);
    }

    public TValue Pinned<TTarget, TValue>(MemberInfo member, TTarget target, Func<TTarget, TValue> read, int place)
    {
        var key = (member, (object?)target);
        if (storing && place >= 0)
            unit!.PlaceKeys[place] = key;
        if (current is { } now && now.Contains(key))
            return read(target);
        if (unit!.Pins.TryGetValue(key, out var slot))
        {
            slot.Fault?.Throw();
            return (TValue)slot.Value!;
        }
        if (!storing)
            return read(target);
        if (unit.Released.Remove(key))
            ++Reentered;
        TValue value;
        try
        {
            value = read(target);
        }
        catch (Exception ex)
        {
            unit.Pins[key] = (null, System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(ex));
            throw;
        }
        unit.Pins[key] = (value, null);
        return value;
    }

    public TValue PinnedStatic<TValue>(MemberInfo member, Func<TValue> read, int place) =>
        Pinned<object?, TValue>(member, null, _ => read(), place);
}

/// <summary>
/// Rewrites a lambda into the model's copy: each pinned read through <see cref="OracleReads.Pinned"/>, each announced read through <see cref="OracleReads.Announced"/>, each ignored member through <see cref="OracleReads.Ignored"/>, and each collection whose contents are read through <see cref="OracleReads.CollectionContents"/>
/// </summary>
sealed class OracleModelRewriter(ParameterExpression reads, IReadOnlySet<PropertyInfo> ignored, bool releasesBranchPins = false) :
    ExpressionVisitor
{
    static readonly MethodInfo decide = typeof(OracleReads).GetMethod(nameof(OracleReads.Decide))!;
    static readonly MethodInfo decideSite = typeof(OracleReads).GetMethod(nameof(OracleReads.DecideSite))!;
    static readonly MethodInfo enter = typeof(OracleReads).GetMethod(nameof(OracleReads.Enter))!;
    readonly Dictionary<string, List<int>> placesByRead = [];
    readonly Dictionary<string, List<int>> placesByPartRead = [];
    static readonly MethodInfo reach = typeof(OracleReads).GetMethod(nameof(OracleReads.Reach))!;
    readonly List<(int Site, int Arm)> path = [];
    int sites;

    /// <summary>
    /// The branch arms each place of a pinned read lies under, outermost first, where the model lets pins go as branches are decided against
    /// </summary>
    public List<(int Site, int Arm)[]> Paths { get; } = [];

    /// <summary>
    /// The places of each pinned read, a read being the same chain wherever it is written, as equal reads share one pin
    /// </summary>
    public IEnumerable<List<int>> Reads =>
        placesByRead.Values;

    /// <summary>
    /// The places of each read of an announcing constant, which a query observing its elements itself shares as a part with no pins
    /// </summary>
    public IEnumerable<List<int>> PartReads =>
        placesByPartRead.Values;

    Expression Place(Expression original)
    {
        if (!releasesBranchPins)
            return Expression.Constant(-1);
        var place = Paths.Count;
        Paths.Add([.. path]);
        var read = original.ToString();
        if (!placesByRead.TryGetValue(read, out var places))
            placesByRead.Add(read, places = []);
        places.Add(place);
        return Expression.Constant(place);
    }

    Expression Arm(int site, int arm, Expression node)
    {
        path.Add((site, arm));
        var visited = Visit(node)!;
        path.RemoveAt(path.Count - 1);
        return Expression.Block(visited.Type, Expression.Call(reads, enter, Expression.Constant(site), Expression.Constant(arm)), visited);
    }

    Expression Decided(int site, Expression node)
    {
        var visited = Visit(node)!;
        return visited.Type == typeof(void) ? Expression.Block(visited, Expression.Call(reads, decideSite, Expression.Constant(site))) : Expression.Call(reads, decide.MakeGenericMethod(visited.Type), Expression.Constant(site), visited);
    }

    protected override Expression VisitConditional(ConditionalExpression node)
    {
        if (!releasesBranchPins)
            return base.VisitConditional(node);
        var site = sites++;
        return Expression.Condition(Decided(site, node.Test), Arm(site, 0, node.IfTrue), Arm(site, 1, node.IfFalse), node.Type);
    }

    protected override Expression VisitBinary(BinaryExpression node)
    {
        if (!releasesBranchPins || node.NodeType is not (ExpressionType.AndAlso or ExpressionType.OrElse or ExpressionType.Coalesce))
            return base.VisitBinary(node);
        var site = sites++;
        var left = Decided(site, node.Left);
        var right = Arm(site, 0, node.Right);
        var conversion = node.Conversion is null ? null : (LambdaExpression)Visit(node.Conversion)!;
        return Expression.MakeBinary(node.NodeType, left, right, node.IsLiftedToNull, node.Method, conversion);
    }

    protected override Expression VisitTry(TryExpression node)
    {
        if (!releasesBranchPins)
            return base.VisitTry(node);
        var site = sites++;
        var body = Decided(site, node.Body);
        var handlers = new List<CatchBlock>();
        for (var i = 0; i < node.Handlers.Count; ++i)
        {
            var handler = node.Handlers[i];
            var handlerBody = Arm(site, i, handler.Body);
            handlers.Add(Expression.MakeCatchBlock(handler.Test, handler.Variable, Expression.Block(handlerBody.Type, Expression.Call(reads, decideSite, Expression.Constant(site)), handlerBody), handler.Filter is null ? null : Visit(handler.Filter)));
        }
        return Expression.MakeTry(node.Type, body, node.Finally is null ? null : Visit(node.Finally), node.Fault is null ? null : Visit(node.Fault), handlers);
    }
    static readonly MethodInfo announced = typeof(OracleReads).GetMethod(nameof(OracleReads.Announced))!;
    static readonly MethodInfo collectionContents = typeof(OracleReads).GetMethod(nameof(OracleReads.CollectionContents))!;
    static readonly MethodInfo ignoredRead = typeof(OracleReads).GetMethod(nameof(OracleReads.Ignored))!;
    static readonly MethodInfo pinned = typeof(OracleReads).GetMethod(nameof(OracleReads.Pinned))!;
    static readonly MethodInfo pinnedStatic = typeof(OracleReads).GetMethod(nameof(OracleReads.PinnedStatic))!;

    static bool Announces(Type type) =>
        typeof(INotifyPropertyChanged).IsAssignableFrom(type);

    static bool IsWatchedCollection(Type type) =>
        type != typeof(string) && typeof(INotifyCollectionChanged).IsAssignableFrom(type);

    Expression Through(MethodInfo method, Expression first, Expression target, Expression original, Func<Expression, Expression> rebuild)
    {
        var parameter = Expression.Parameter(target.Type, "t");
        var read = Expression.Lambda(typeof(Func<,>).MakeGenericType(target.Type, original.Type), rebuild(parameter), parameter);
        return method == pinned ? Expression.Call(reads, method.MakeGenericMethod(target.Type, original.Type), first, target, read, Place(original)) : Expression.Call(reads, method.MakeGenericMethod(target.Type, original.Type), first, target, read);
    }

    public override Expression? Visit(Expression? node)
    {
        var visited = base.Visit(node);
        if (visited is not null && node is not LambdaExpression && node is not ParameterExpression && IsWatchedCollection(visited.Type))
            return Expression.Call(reads, collectionContents.MakeGenericMethod(visited.Type), visited);
        return visited;
    }

    /// <summary>
    /// Rewrites the body of the top lambda, with element parameters which are watched collections recorded as read
    /// </summary>
    public Expression Body(LambdaExpression lambda) =>
        Visit(lambda.Body)!;

    protected override Expression VisitLambda<T>(Expression<T> node) =>
        Expression.Lambda<T>(Visit(node.Body)!, node.Parameters);

    protected override Expression VisitParameter(ParameterExpression node) =>
        IsWatchedCollection(node.Type) ? Expression.Call(reads, collectionContents.MakeGenericMethod(node.Type), node) : node;

    protected override Expression VisitIndex(IndexExpression node)
    {
        var target = Visit(node.Object)!;
        var arguments = node.Arguments.Select(argument => Visit(argument)!).ToList();
        if (node.Object is not null && Announces(node.Object.Type) && !IsWatchedCollection(node.Object.Type))
            return Through(announced, Expression.Constant(OracleReads.Indexer), target, node, parameter => Expression.MakeIndex(parameter, node.Indexer, arguments));
        return node.Update(target, arguments);
    }

    protected override Expression VisitMember(MemberExpression node)
    {
        if (node.Expression is null)
        {
            var read = Expression.Lambda(typeof(Func<>).MakeGenericType(node.Type), node);
            return Expression.Call(reads, pinnedStatic.MakeGenericMethod(node.Type), Expression.Constant(node.Member, typeof(MemberInfo)), read, Place(node));
        }
        var target = Visit(node.Expression)!;
        var throughValueType = node.Expression.Type.IsValueType;
        if (node.Member is FieldInfo && !throughValueType)
            return Through(pinned, Expression.Constant(node.Member, typeof(MemberInfo)), target, node, parameter => Expression.MakeMemberAccess(parameter, node.Member));
        if (node.Member is PropertyInfo property)
        {
            if (throughValueType && !Announces(node.Expression.Type))
                return node.Update(target);
            if (ignored.Contains(property))
                return Through(ignoredRead, Expression.Constant(node.Member, typeof(MemberInfo)), target, node, parameter => Expression.MakeMemberAccess(parameter, node.Member));
            if (Announces(node.Expression.Type))
            {
                var through = Through(announced, Expression.Constant(property.Name), target, node, parameter => Expression.MakeMemberAccess(parameter, node.Member));
                if (!releasesBranchPins || node.Expression is not ConstantExpression)
                    return through;
                var place = Paths.Count;
                Paths.Add([.. path]);
                var read = node.ToString();
                if (!placesByPartRead.TryGetValue(read, out var places))
                    placesByPartRead.Add(read, places = []);
                places.Add(place);
                return Expression.Block(through.Type, Expression.Call(reads, reach, Expression.Constant(place)), through);
            }
        }
        return node.Update(target);
    }

    protected override Expression VisitMethodCall(MethodCallExpression node)
    {
        if (node.Object is not null && node.Method.Name == "get_Item" && Announces(node.Object.Type) && !IsWatchedCollection(node.Object.Type))
        {
            var target = Visit(node.Object)!;
            var arguments = node.Arguments.Select(argument => Visit(argument)!).ToList();
            return Through(announced, Expression.Constant(OracleReads.Indexer), target, node, parameter => Expression.Call(parameter, node.Method, arguments));
        }
        return base.VisitMethodCall(node);
    }
}

/// <summary>
/// What a query over a source is owed under the rulings: each element a unit with its own pins, taken at the first execution of each pinned read and kept until its last occurrence leaves or the source resets, evaluated at its arrival, at a reset, as another occurrence of an element which refused its handler arrives, and when something announced which its last evaluation read changes, and owed for an ignored member any value it has held since then
/// </summary>
sealed class OracleModel<TElement>
    where TElement : class
{
    public OracleModel(LambdaExpression lambda, OracleOperator @operator, IReadOnlySet<PropertyInfo> ignored, bool identifying = false, bool descending = false, bool releasesBranchPins = false)
    {
        Operator = @operator;
        Identifying = identifying;
        this.descending = descending;
        var readsParameter = Expression.Parameter(typeof(OracleReads), "reads");
        var element = lambda.Parameters[0];
        var rewriter = new OracleModelRewriter(readsParameter, ignored, releasesBranchPins);
        var body = rewriter.Body(lambda);
        if (releasesBranchPins)
        {
            branchPins = (rewriter.Paths, [.. rewriter.Reads]);
            partReads = [.. rewriter.PartReads];
        }
        evaluate = Expression.Lambda<Func<OracleReads, TElement, object?>>(Expression.Convert(body, typeof(object)), readsParameter, element).Compile();
        resultDefault = lambda.ReturnType.IsValueType && @operator == OracleOperator.Select ? Activator.CreateInstance(lambda.ReturnType) : null;
        KeyOrder = Comparer<object?>.Create(CompareKeys);
    }

    /// <summary>
    /// Where the model lets pins go as branches are decided against (S5 Q5, 17.3): the arms each place of a pinned read lies under, and the places of each read
    /// </summary>
    readonly (List<(int Site, int Arm)[]> Paths, List<int>[] Reads)? branchPins;
    readonly List<int>[] partReads = [];
    readonly bool descending;
    readonly Func<OracleReads, TElement, object?> evaluate;
    /// <summary>
    /// When each value nothing announces was last moved, counted in moves
    /// </summary>
    readonly Dictionary<(MemberInfo Member, object? Target), int> movedAt = new(OracleReads.PinKeys.Instance);
    int moves;
    readonly OracleReads reads = new();
    /// <summary>
    /// The units of which another occurrence arrived while nothing heard their elements, which are owed an evaluation once the arrival is done
    /// </summary>
    readonly List<OracleUnit> toHearAgain = [];
    readonly object? resultDefault;
    readonly Dictionary<TElement, OracleUnit> units = new(ReferenceEqualityComparer.Instance);

    /// <summary>
    /// How many evaluations the model has made, required or under another value of an ignored member
    /// </summary>
    public int Evaluations { get; private set; }

    public bool Identifying { get; }

    /// <summary>
    /// What the model's evaluations have come to so far, by which the driver tells whether a step played its trigger
    /// </summary>
    public OracleSignals Signals { get; } = new();

    /// <summary>
    /// How an ordering's keys compare: absent keys first, as the library's comparer puts them
    /// </summary>
    public IComparer<object?> KeyOrder { get; }

    public OracleOperator Operator { get; }

    /// <summary>
    /// How the query's items are compared with what it is owed: a filter's or an ordering's items are the source's elements, compared by reference, since the query must publish the very instance the source holds and an equal stand-in is an element the source does not contain; a projection's items are computed, compared by trusted equality (6e(i)), even where a result carries its element
    /// </summary>
    public IEqualityComparer<TItem> ResultEquality<TItem>() =>
        Operator == OracleOperator.Select ? EqualityComparer<TItem>.Default : (IEqualityComparer<TItem>)(object)ReferenceEqualityComparer.Instance;

    int CompareKeys(object? x, object? y)
    {
        var xKey = (x as OracleKey)?.Key;
        var yKey = (y as OracleKey)?.Key;
        int comparison;
        if (xKey is null)
            comparison = yKey is null ? 0 : -1;
        else if (yKey is null)
            comparison = 1;
        else
            comparison = ((IComparable)xKey).CompareTo(yKey);
        return descending ? -comparison : comparison;
    }

    void Evaluate(OracleUnit unit, bool arriving = false)
    {
        ++Evaluations;
        var (result, fault) = (unit.Result, unit.Fault);
        var pinned = unit.Pins.Count;
        unit.IgnoredRead = null;
        unit.Reads.Clear();
        (unit.Result, unit.Fault) = Run(unit, unit.Reads, true, false, null);
        if (branchPins is { } released)
        {
            ReleaseDecidedAgainst(unit, released.Paths, released.Reads);
            ReleasePartsDecidedAgainst(unit, released.Paths);
        }
        if (arriving)
            unit.ArrivedAt = moves;
        else if (fault is not null && unit.Pins.Keys.Skip(pinned).Any(key => movedAt.TryGetValue(key, out var at) && at > unit.ArrivedAt))
            ++Signals.PinnedPastAFault;
        if (arriving)
        {
            if (unit.Fault is not null)
                ++Signals.ArrivedFaulted;
            if (units.Values.Any(other => other != unit && other.Pins.Any(pin => unit.Pins.TryGetValue(pin.Key, out var mine) && !Equals(mine.Value, pin.Value.Value))))
                ++Signals.PinnedApart;
        }
        else if (unit.Fault is not null && fault is not null && OracleFault.KindOf(unit.Fault) == OracleFault.KindOf(fault))
        {
        }
        else if (unit.Fault is null && fault is null && Equals(unit.Result, result))
            ++Signals.RemadeEqual;
        else
        {
            ++Signals.Changed;
            if (unit.Fault is not null && fault is null)
                ++Signals.FaultEntered;
        }
        unit.Alternatives.Clear();
        unit.Alternatives.Add((unit.Result, unit.Fault));
        OweAsNow(unit);
        unit.IgnoredSeen.Clear();
        if (unit.IgnoredRead is { } ignoredRead)
            unit.IgnoredSeen.Add(ReadIgnored(ignoredRead));
    }

    /// <summary>
    /// Lets go of each pin of a unit whose every place the evaluation just made decided against: a place lies under arms, and is decided against where a site it lies under decided and the arm it lies in was not entered; a read with a place under no arm is never let go of, and a place the evaluation did not reach because something threw before its site decided is kept
    /// </summary>
    /// <summary>
    /// Notes each read of an announcing constant a unit had reached whose every place the evaluation just made decided against, as <see cref="ReleaseDecidedAgainst"/> decides for a pin, and each it reached
    /// </summary>
    void ReleasePartsDecidedAgainst(OracleUnit unit, List<(int Site, int Arm)[]> paths)
    {
        for (var k = 0; k < partReads.Length; ++k)
        {
            var places = partReads[k];
            if (places.Any(reads.Reached.Contains))
            {
                unit.HeldParts.Add(k);
                continue;
            }
            if (unit.HeldParts.Contains(k) && places.All(place => paths[place] is { Length: > 0 } steps && steps.Any(step => reads.Decided.Contains(step.Site) && !reads.Entered.Contains(step))))
            {
                unit.HeldParts.Remove(k);
                ++Signals.PartReleased;
            }
        }
    }

    void ReleaseDecidedAgainst(OracleUnit unit, List<(int Site, int Arm)[]> paths, List<int>[] readsOfPins)
    {
        foreach (var places in readsOfPins)
        {
            var all = true;
            foreach (var place in places)
            {
                var steps = paths[place];
                if (steps.Length == 0 || !steps.Any(step => reads.Decided.Contains(step.Site) && !reads.Entered.Contains(step)))
                {
                    all = false;
                    break;
                }
            }
            if (!all)
                continue;
            foreach (var place in places)
                if (unit.PlaceKeys.Remove(place, out var key) && !unit.PlaceKeys.Values.Any(other => OracleReads.PinKeys.Instance.Equals(other, key)) && unit.Pins.Remove(key))
                {
                    unit.Released.Add(key);
                    ++Signals.BranchReleased;
                }
        }
        Signals.BranchReentered += reads.Reentered;
    }

    static object? ReadIgnored((object? Target, MemberInfo Member) read)
    {
        var wasReading = OracleWorld.IsModelReading;
        OracleWorld.IsModelReading = true;
        try
        {
            return ((PropertyInfo)read.Member).GetValue(read.Target);
        }
        finally
        {
            OracleWorld.IsModelReading = wasReading;
        }
    }

    (object? Result, Exception? Fault) Run(OracleUnit unit, HashSet<(object Target, string Member)> into, bool storing, bool overriding, object? ignoredOverride, HashSet<(MemberInfo Member, object? Target)>? current = null)
    {
        var wasReading = OracleWorld.IsModelReading;
        OracleWorld.IsModelReading = true;
        reads.Begin(unit, into, storing, overriding, ignoredOverride, current);
        try
        {
            return (evaluate(reads, (TElement)unit.Element), null);
        }
        catch (Exception ex)
        {
            return (null, ex);
        }
        finally
        {
            OracleWorld.IsModelReading = wasReading;
        }
    }

    /// <summary>
    /// Takes the occurrences present when the query is built as arrivals
    /// </summary>
    public void Build(IEnumerable<TElement> source)
    {
        foreach (var element in source)
            Arrive(element);
    }

    void Arrive(TElement element)
    {
        if (!units.TryGetValue(element, out var unit))
        {
            unit = new OracleUnit(element);
            units.Add(element, unit);
            unit.Asked = (element is OracleRefusing { Asked: var asked } ? asked : 0, 1);
            Evaluate(unit, true);
        }
        else if (IsUnheard(unit))
        {
            unit.Asked = (((OracleRefusing)unit.Element).Asked, 1);
            toHearAgain.Add(unit);
        }
        else if (element is OracleRefusing refusing && refusing.Asked == unit.Asked.Before)
            unit.Asked.Arrivals++;
        ++unit.Occurrences;
    }

    /// <summary>
    /// Whether the query hears its elements by a handler of its own on each, rather than by one the observer shares among whatever reads the element
    /// </summary>
    public bool HearsElementsItself { get; init; }

    /// <summary>
    /// Whether nothing the unit's element announces is followed, because the element refused the handler the query asked it to take for each occurrence which arrived and no occurrence of it has arrived since (S2-Q3, and S2's 13.3(c) and (d)); where the element was asked for fewer occurrences than arrived, the query owes what it announces all the same
    /// </summary>
    bool IsUnheard(OracleUnit unit) =>
        unit.Element is OracleRefusing refusing
        && refusing.Asked > unit.Asked.Before
        && (HearsElementsItself ? refusing.Asked - unit.Asked.Before >= unit.Asked.Arrivals && Enumerable.Range(unit.Asked.Before + 1, unit.Asked.Arrivals).All(refusing.RefusedOn) : refusing.Handlers == 0 && refusing.RefusedOn(refusing.Asked));

    /// <summary>
    /// Evaluates each unit whose element is asked again to take a handler because another occurrence of it arrived, as a change of every member would, which comes after the arrival (S2's 13.3(d)), yielding whether there was any
    /// </summary>
    public bool HearAgain()
    {
        if (toHearAgain.Count == 0)
            return false;
        foreach (var unit in toHearAgain)
            if (units.TryGetValue((TElement)unit.Element, out var present) && present == unit)
                Evaluate(unit);
        toHearAgain.Clear();
        return true;
    }

    void Leave(TElement element)
    {
        if (units.TryGetValue(element, out var unit) && --unit.Occurrences <= 0)
            units.Remove(element);
    }

    /// <summary>
    /// Takes a change of the source, with what the source holds after it
    /// </summary>
    public void SourceChanged(NotifyCollectionChangedEventArgs e, IReadOnlyList<TElement> now)
    {
        var oldItems = e.OldItems?.Cast<TElement>().ToList() ?? [];
        var newItems = e.NewItems?.Cast<TElement>().ToList() ?? [];
        switch (e.Action)
        {
            case NotifyCollectionChangedAction.Add:
                foreach (var element in newItems)
                    Arrive(element);
                break;
            case NotifyCollectionChangedAction.Remove:
                foreach (var element in oldItems)
                    Leave(element);
                break;
            case NotifyCollectionChangedAction.Replace:
                for (var i = 0; i < Math.Max(oldItems.Count, newItems.Count); ++i)
                {
                    var old = i < oldItems.Count ? oldItems[i] : null;
                    var @new = i < newItems.Count ? newItems[i] : null;
                    if (old is not null && ReferenceEquals(old, @new) && units.TryGetValue(old, out var kept))
                    {
                        Evaluate(kept);
                        continue;
                    }
                    if (@new is not null)
                        Arrive(@new);
                    if (old is not null)
                        Leave(old);
                }
                break;
            case NotifyCollectionChangedAction.Reset:
                units.Clear();
                foreach (var element in now)
                    Arrive(element);
                break;
        }
    }

    /// <summary>
    /// Takes a change of a member of an object, or of a collection's contents, which the object announces: every unit whose last evaluation read it is evaluated again, unless the object is the unit's element and refused the handler which would have heard it
    /// </summary>
    public void MemberChanged(object target, string member)
    {
        var key = (OracleReads.Identity(target), member);
        foreach (var unit in units.Values)
            if (unit.Reads.Contains(key) && !(ReferenceEquals(unit.Element, target) && IsUnheard(unit)))
                Evaluate(unit);
    }

    /// <summary>
    /// Notes that a value nothing announces was moved, which a unit reaching it for the first time afterwards pins as it now is
    /// </summary>
    /// <summary>
    /// Whether a unit reading a value nothing announces which moved since it arrived is owed its result with that value as it now is besides what it pinned, as the subject observing each element is, which builds an observation afresh where the subject observing its elements itself evaluates again with the pins it has
    /// </summary>
    public bool OwesUnannouncedAsNow { get; init; }

    public void NoteMoved(MemberInfo member, object? target)
    {
        movedAt[(member, target)] = ++moves;
        foreach (var unit in units.Values)
            OweAsNow(unit);
    }

    /// <summary>
    /// Owes a unit, besides what it pinned, its result with every value it pinned which nothing announces and which was moved since it arrived read as it now is, since a change nothing announces is followed by neither subject, which may hold what the lambda gave before it or what it gives now
    /// </summary>
    void OweAsNow(OracleUnit unit)
    {
        if (!OwesUnannouncedAsNow)
            return;
        HashSet<(MemberInfo Member, object? Target)>? moved = null;
        foreach (var key in unit.Pins.Keys)
            if (movedAt.TryGetValue(key, out var at) && at > unit.ArrivedAt)
                (moved ??= new(OracleReads.PinKeys.Instance)).Add(key);
        if (moved is null)
            return;
        var asNow = Run(unit, new HashSet<(object Target, string Member)>(OracleReads.ReadKeys.Instance), false, false, null, moved);
        if (!unit.Alternatives.Any(alternative => (alternative.Fault, asNow.Fault) switch { (null, null) => Equals(alternative.Result, asNow.Result), ({ } was, { } now) => OracleFault.KindOf(was) == OracleFault.KindOf(now), _ => false }))
        {
            unit.Alternatives.Add(asNow);
            ++Signals.OwedAsNow;
        }
    }

    /// <summary>
    /// Notes the values ignored members now hold, so that each unit reading one is owed its result under each value held since its last required evaluation
    /// </summary>
    public void NoteIgnored()
    {
        foreach (var unit in units.Values)
            if (unit.IgnoredRead is { } ignoredRead)
            {
                var value = ReadIgnored(ignoredRead);
                if (unit.IgnoredSeen.Contains(value))
                    continue;
                unit.IgnoredSeen.Add(value);
                ++Evaluations;
                ++Signals.Drifted;
                unit.Alternatives.Add(Run(unit, new HashSet<(object Target, string Member)>(OracleReads.ReadKeys.Instance), false, true, value));
            }
    }

    object? ContributionOf(OracleUnit unit, Func<object?, Exception?, object?> of)
    {
        var options = new List<object?>();
        foreach (var (result, fault) in unit.Alternatives)
        {
            var option = of(result, fault);
            if (!options.Contains(option))
                options.Add(option);
        }
        return options.Count == 1 ? options[0] : new OracleChoices(options);
    }

    object? Owed(object? result, Exception? fault) =>
        Operator switch
        {
            OracleOperator.Where => fault is null && result is true ? (object?)true : null,
            OracleOperator.OrderBy => fault is null ? new OracleKey(result) : null,
            _ => fault is null ? result : resultDefault
        };

    /// <summary>
    /// What the query is owed over the source as it now is, its occurrences numbered as specified
    /// </summary>
    public OracleState<TItem> State<TItem>(IReadOnlyList<TElement> source, IReadOnlyList<int> occurrences)
    {
        var contributions = new Dictionary<object, object?>(Operator == OracleOperator.Select && !Identifying ? EqualityComparer<object>.Default : ReferenceEqualityComparer.Instance);
        var faulted = new List<object>();
        var owed = new Dictionary<TElement, object?>(ReferenceEqualityComparer.Instance);
        var choices = false;
        foreach (var (element, unit) in units)
        {
            var contribution = ContributionOf(unit, Owed);
            owed[element] = contribution;
            choices |= contribution is OracleChoices;
        }
        var contents = new List<TItem>();
        var multiplicity = new Dictionary<object, int>(ReferenceEqualityComparer.Instance);
        foreach (var element in source)
            multiplicity[element] = multiplicity.GetValueOrDefault(element) + 1;
        for (var i = 0; i < source.Count; ++i)
        {
            var element = source[i];
            var unit = units[element];
            var alternativeFault = unit.Alternatives.Select(alternative => alternative.Fault).FirstOrDefault(fault => fault is not null);
            var mayNotFault = unit.Alternatives.Any(alternative => alternative.Fault is null);
            if (unit.Fault is not null)
                faulted.Add(new OracleFault(element, OracleFault.KindOf(unit.Fault), mayNotFault));
            else if (alternativeFault is not null)
                faulted.Add(new OracleFault(element, OracleFault.KindOf(alternativeFault), true));
            var contribution = owed[element];
            switch (Operator)
            {
                case OracleOperator.Where:
                    contributions[element] = contribution is OracleChoices ? new OracleChoices([element, null]) : contribution is true ? element : null;
                    if (unit.Fault is null && unit.Result is true)
                        contents.Add((TItem)(object)element);
                    break;
                case OracleOperator.OrderBy:
                    contributions[element] = contribution;
                    if (unit.Fault is null)
                        contents.Add((TItem)(object)element);
                    break;
                default:
                    contributions[Identifying ? element : occurrences[i]] = contribution;
                    contents.Add((TItem)(unit.Fault is null ? unit.Result : resultDefault)!);
                    break;
            }
        }
        if (Operator == OracleOperator.OrderBy)
        {
            var keyed = contents.Select((item, index) => (Item: item, Index: index, Key: owed[(TElement)(object)item!] is OracleKey key ? key : (OracleKey?)((OracleChoices)owed[(TElement)(object)item!]!).Options[0])).ToList();
            keyed.Sort((x, y) => KeyOrder.Compare(x.Key, y.Key) is var comparison && comparison != 0 ? comparison : x.Index.CompareTo(y.Index));
            contents = [.. keyed.Select(entry => entry.Item)];
            var firstOccurrences = new Dictionary<object, int>(ReferenceEqualityComparer.Instance);
            for (var i = 0; i < source.Count; ++i)
                firstOccurrences.TryAdd(source[i], i);
            return new OracleState<TItem>(contents, contributions, faulted, actual => Ordered(actual, source, owed), occurrences, multiplicity, firstOccurrences);
        }
        Func<IReadOnlyList<TItem>, bool>? accepts = null;
        if (choices)
            accepts = Operator == OracleOperator.Where ? actual => Filtered(actual, source, owed) : actual => Projected(actual, source, owed);
        return new OracleState<TItem>(contents, contributions, faulted, accepts, occurrences, Operator == OracleOperator.Select && !Identifying ? null : multiplicity);
    }

    static bool Filtered<TItem>(IReadOnlyList<TItem> actual, IReadOnlyList<TElement> source, Dictionary<TElement, object?> owed)
    {
        var chosen = new Dictionary<TElement, bool>(ReferenceEqualityComparer.Instance);
        var next = 0;
        foreach (var element in source)
        {
            var at = next < actual.Count && ReferenceEquals(actual[next], element);
            bool present;
            if (chosen.TryGetValue(element, out var decided))
                present = decided;
            else if (owed[element] is OracleChoices)
                chosen[element] = present = at;
            else
                present = owed[element] is true;
            if (present)
            {
                if (!at)
                    return false;
                ++next;
            }
        }
        return next == actual.Count;
    }

    bool Projected<TItem>(IReadOnlyList<TItem> actual, IReadOnlyList<TElement> source, Dictionary<TElement, object?> owed)
    {
        if (actual.Count != source.Count)
            return false;
        var chosen = new Dictionary<TElement, object?>(ReferenceEqualityComparer.Instance);
        for (var i = 0; i < source.Count; ++i)
        {
            var element = source[i];
            var held = (object?)actual[i];
            if (chosen.TryGetValue(element, out var decided))
            {
                if (!Equals(decided, held))
                    return false;
                continue;
            }
            var options = owed[element] is OracleChoices choices ? choices.Options : [owed[element]];
            if (!options.Any(option => Equals(option, held)))
                return false;
            chosen[element] = held;
        }
        return true;
    }

    bool Ordered<TItem>(IReadOnlyList<TItem> actual, IReadOnlyList<TElement> source, Dictionary<TElement, object?> owed)
    {
        var occurring = new Dictionary<TElement, int>(ReferenceEqualityComparer.Instance);
        foreach (var element in source)
            occurring[element] = occurring.GetValueOrDefault(element) + 1;
        var held = new Dictionary<TElement, int>(ReferenceEqualityComparer.Instance);
        foreach (var item in actual)
            if (item is TElement element)
                held[element] = held.GetValueOrDefault(element) + 1;
            else
                return false;
        foreach (var (element, count) in occurring)
        {
            var holding = held.GetValueOrDefault(element);
            var mayBeWithheld = owed[element] is null || owed[element] is OracleChoices choices && choices.Options.Contains(null);
            var mayBeHeld = owed[element] is not null;
            if (!(holding == 0 && mayBeWithheld || holding == count && mayBeHeld))
                return false;
        }
        if (held.Keys.Any(element => !occurring.ContainsKey(element)))
            return false;
        return OracleSorting.Feasible(actual.Select(item => KeysOf(owed[(TElement)(object)item!])).ToList(), KeyOrder);
    }

    static IReadOnlyList<object?> KeysOf(object? contribution) =>
        contribution is OracleChoices choices ? choices.Options.Where(option => option is not null).ToList() : [contribution];
}

/// <summary>
/// Whether a sequence can be in order when each place may take any of its candidate keys, and, where asked, when a place's key must follow the key before it rather than equal it
/// </summary>
static class OracleSorting
{
    public static bool Feasible(IReadOnlyList<IReadOnlyList<object?>> candidates, IComparer<object?> order, Func<int, bool>? mustFollow = null)
    {
        List<object?>? reachable = null;
        for (var i = 0; i < candidates.Count; ++i)
        {
            var keys = candidates[i];
            var most = mustFollow?.Invoke(i) is true ? -1 : 0;
            var next = new List<object?>();
            foreach (var key in keys)
                if (reachable is null || reachable.Any(previous => Math.Sign(order.Compare(previous, key)) <= most))
                    next.Add(key);
            if (next.Count == 0)
                return false;
            reachable = next;
        }
        return true;
    }
}
