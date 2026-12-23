namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// The objects of one play: the elements, the targets they link to, what the lambdas capture, and the source
/// </summary>
public sealed class OracleScene
{
    public OracleScene(OraclePlan plan)
    {
        var random = new Random(plan.Seed ^ 0x7e11);
        Targets = [.. Enumerable.Range(0, plan.TargetCount).Select(i => new OracleTarget($"t{i}", random.Next(10)) { Weight = random.Next(10) })];
        Elements = new object[plan.PoolSize];
        for (var i = 0; i < Elements.Length; ++i)
        {
            if (plan.IsBag)
            {
                var bag = new OracleBag($"e{i}") { Rank = random.Next(10) };
                bag.AddRange(Enumerable.Range(0, random.Next(3)).Select(_ => random.Next(5)).ToList());
                Elements[i] = bag;
                continue;
            }
            var item = plan.Shape switch
            {
                OracleShape.Valued => new OracleValued($"e{i}", i / 2),
                OracleShape.A5 when i == 1 => (OracleItem)new OracleRefusing($"e{i}", 1),
                _ => new OracleItem($"e{i}")
            };
            item.Rank = random.Next(10);
            item.Score = random.Next(10);
            item.Tag = random.Next(3) switch { 0 => "", 1 => "a", _ => "ba" };
            item.Use = random.Next(2) == 0;
            item.Maybe = random.Next(3) == 0 ? null : random.Next(5);
            item.Team = Targets[random.Next(Targets.Length)];
            item.Mentor = plan.Shape == OracleShape.Faulting && random.Next(3) == 0 ? null : Targets[random.Next(Targets.Length)];
            item.Weight = random.Next(10);
            item.Quiet = random.Next(5);
            item.Spot = new OracleSpot(random.Next(3), random.Next(3));
            item.Gauge.Core.P = random.Next(5);
            item.Items = new OracleCollection<OracleTarget>(Enumerable.Range(0, 3).Select(_ => Targets[random.Next(Targets.Length)]));
            Elements[i] = item;
        }
        Holder = new OracleHolder { Pivot = Elements[0] as OracleItem, Shared = Targets[0], Threshold = random.Next(10) };
        PlainHolder.Threshold = Holder.Threshold;
        StaticThreshold = random.Next(10);
        Limit = random.Next(10);
        if (plan.Shape != OracleShape.BasePins)
            return;
        PinHolder.Threshold = OracleGenerator.ThresholdPool[random.Next(3)];
        PinHolder.TargetA = Targets[1 + random.Next(3)];
        PinHolder.TargetB = Targets[1 + random.Next(3)];
        PinHolder.Key = new(random.Next(3));
    }

    public object[] Elements { get; }

    public OracleHolder Holder { get; }

    public OraclePlainHolder PlainHolder { get; } = new();

    public OraclePinHolder PinHolder { get; } = new();

    public int Limit { get; }

    public int StaticThreshold { get; }

    public OracleTarget[] Targets { get; }
}

/// <summary>
/// What a query is checked through, over a query of the library's
/// </summary>
sealed class OracleQuerySubject<T>(IObservableCollectionQuery<T> query) :
    IOracleSubject<T>
{
    public int Count =>
        query.Count;

    public Exception? OperationFault =>
        query.OperationFault;

    public event NotifyCollectionChangedEventHandler? CollectionChanged
    {
        add => query.CollectionChanged += value;
        remove => query.CollectionChanged -= value;
    }

    public event PropertyChangedEventHandler? PropertyChanged
    {
        add => query.PropertyChanged += value;
        remove => query.PropertyChanged -= value;
    }

    public IEnumerator<T> GetEnumerator() =>
        query.GetEnumerator();

    IEnumerator IEnumerable.GetEnumerator() =>
        GetEnumerator();
}

/// <summary>
/// The only place the option for how queries observe their elements is set: the observer a play's queries are built on, with the ignored members and the registered disposals of the vocabulary
/// </summary>
static class OracleObservers
{
    public static readonly IReadOnlySet<PropertyInfo> Ignored = new HashSet<PropertyInfo>
    {
        typeof(OracleItem).GetProperty(nameof(OracleItem.Quiet))!,
        typeof(OracleSpot).GetProperty(nameof(OracleSpot.Y))!
    };

    public static CollectionObserver Create(bool observesElementsDirectly)
    {
        var options = new ExpressionObserverOptions { ObservesElementsDirectly = observesElementsDirectly };
        foreach (var property in Ignored)
            options.AddIgnoredPropertyChangeNotification(property);
        options.AddExpressionValueDisposal(() => default(OracleItem)!.Leased);
        options.AddExpressionValueDisposal(() => default(OracleItem)![0]);
        options.AddExpressionValueDisposal(() => default(OracleLease)! + 0);
        return new CollectionObserver(new ExpressionObserver(options));
    }
}

/// <summary>
/// A query a play left wrong at rest, by its operator, the check which found it, and the failure as the verdict gives it
/// </summary>
public readonly record struct OracleWrongAtRest(string Query, string Check, string Failure)
{
    /// <summary>
    /// The failures among those given which were found at rest, as ones of a query of the operator given
    /// </summary>
    public static IEnumerable<OracleWrongAtRest> Among(IEnumerable<string> failures, OracleOperator @operator) =>
        failures.Where(failure => failure.StartsWith("rest: ", StringComparison.Ordinal)).Select(failure => new OracleWrongAtRest(@operator.ToString(), failure[..failure.IndexOf(':', "rest: ".Length)], failure));
}

/// <summary>
/// What one play on one subject came to: the oracle's failures, what was thrown, what was announced, and the shapes played with their triggers
/// </summary>
public sealed record OracleVerdict(string Subject, IReadOnlyList<string> Failures, IReadOnlyList<string> Thrown, string Log, IReadOnlyList<(OracleShape Shape, OracleTrigger Trigger)> Played)
{
    /// <summary>
    /// For a plan of base pins, the handlers on the holder and on each target at rest after each step, as text
    /// </summary>
    public IReadOnlyList<string> Handlers { get; init; } = [];

    /// <summary>
    /// For a plan of base pins, the first of <see cref="Handlers"/> taken after the model had let go of a pin because a branch was decided against, or -1 where it never did
    /// </summary>
    public int FirstRelease { get; init; } = -1;

    /// <summary>
    /// For a plan of base pins, the first of <see cref="Handlers"/> taken after the model had owed a unit its result with a value nothing announces read as it now is, or -1 where it never did
    /// </summary>
    public int FirstOwedAsNow { get; init; } = -1;

    /// <summary>
    /// How many elements an ordering announced as joining others already tied with them
    /// </summary>
    public int JoinedTies { get; init; }

    /// <summary>
    /// How many pairs of elements tied with one another an ordering held through resets
    /// </summary>
    public int KeptTies { get; init; }

    /// <summary>
    /// Every query a play left wrong once a step was done, whatever else it failed first, each by its operator and the check which found it
    /// </summary>
    public IReadOnlyList<OracleWrongAtRest> WrongAtRest { get; init; } = [];

    public bool Failed(string check) =>
        Failures.Any(failure => failure.StartsWith(check + ":", StringComparison.Ordinal));

    public override string ToString() =>
        $"{Subject}: {(Failures.Count == 0 ? "no failure" : string.Join(" | ", Failures))}{(Thrown.Count == 0 ? "" : $"; thrown: {string.Join(" | ", Thrown)}")}";
}

/// <summary>
/// Plays a plan on a subject: performs and records every change, armed ones included, keeps the book of occurrences, and has the oracle check the query after every step
/// </summary>
static class OracleDriver
{
    static readonly MethodInfo play = typeof(OracleDriver).GetMethod(nameof(PlayAs), BindingFlags.NonPublic | BindingFlags.Static)!;

    /// <summary>
    /// The checks of what a query holds at rest, which no order of its announcements bears on
    /// </summary>
    static readonly string[] heldAtRest = ["rest: state:", "rest: count:", "rest: faults:", "rest: fault kind:"];

    /// <summary>
    /// The listener's seam told when it begins and ends a decision, where the library has one
    /// </summary>
    static readonly FieldInfo? decidingSeam = typeof(ExpressionObserverOptions).Assembly.GetType("Epiforge.Extensions.Expressions.Observable.Query.ElementListenerSeams")?.GetField("Deciding", BindingFlags.Static | BindingFlags.NonPublic);

    /// <summary>
    /// The name of the subject a play is on
    /// </summary>
    public static string SubjectName(bool observesElementsDirectly) =>
        observesElementsDirectly ? "direct" : "ordinary";

    public static OracleVerdict Play(OraclePlan plan, bool observesElementsDirectly) =>
        Play(plan, plan.Actions, observesElementsDirectly);

    public static OracleVerdict Play(OraclePlan plan, IReadOnlyList<OracleAction> actions, bool observesElementsDirectly)
    {
        var scene = new OracleScene(plan);
        plan.Setup?.Invoke(scene);
        var lambda = plan.Lambda?.Invoke(scene) ?? OracleLambdas.Build(plan, scene);
        var elementType = plan.IsBag ? typeof(OracleBag) : typeof(OracleItem);
        var itemType = plan.Operator == OracleOperator.Select ? lambda.ReturnType : elementType;
        try
        {
            return (OracleVerdict)play.MakeGenericMethod(elementType, itemType).Invoke(null, [plan, actions, observesElementsDirectly, scene, lambda])!;
        }
        catch (TargetInvocationException ex) when (ex.InnerException is not null)
        {
            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(ex.InnerException).Throw();
            throw;
        }
    }

    static OracleVerdict PlayAs<TElement, TItem>(OraclePlan plan, IReadOnlyList<OracleAction> actions, bool observesElementsDirectly, OracleScene scene, LambdaExpression lambda)
        where TElement : class
        where TItem : notnull
    {
        var subjectName = SubjectName(observesElementsDirectly);
        var world = new OracleWorld();
        var previousWorld = OracleWorld.Current;
        OracleWorld.Current = world;
        OracleStatics.Threshold = scene.StaticThreshold;
        OracleStatics.SetLimit(scene.Limit, false);
        var thrown = new List<string>();
        var played = new List<(OracleShape, OracleTrigger)>();
        var pool = scene.Elements.Cast<TElement>().ToArray();
        var source = new OracleCollection<TElement>(plan.Source.Select(i => pool[i]), plan.Unguarded, plan.Indexless, plan.IndexlessReplacements, plan.IndexlessMoves);
        if (plan.ConsumerOnSource)
            source.CollectionChanged += (_, _) => { };
        var ids = Enumerable.Range(0, source.Count).ToList();
        var nextId = ids.Count;
        var basePins = plan.Shape == OracleShape.BasePins;
        var model = new OracleModel<TElement>(lambda, plan.Operator, OracleObservers.Ignored, plan.Result == OracleResult.Identified, plan.Descending, (basePins || plan.Shape == OracleShape.Guarded) && observesElementsDirectly || plan.RuledOnEitherSubject) { HearsElementsItself = observesElementsDirectly, OwesUnannouncedAsNow = !observesElementsDirectly };
        var extra = new List<string>();
        var handlers = new List<string>();
        var firstRelease = -1;
        var firstOwedAsNow = -1;
        string Handlers() =>
            $"holder {scene.Holder.Handlers}; {string.Join(", ", scene.Targets.Select(target => $"{target} {target.Handlers}"))}";
        OraclePinKey.CalledWhileDeciding = 0;
        if (basePins && observesElementsDirectly)
            decidingSeam?.SetValue(null, (Action<bool>)(deciding => OraclePinKey.Deciding = deciding));
        var observer = OracleObservers.Create(observesElementsDirectly);
        IObservableCollectionQuery<TElement>? sourceQuery = null;
        IObservableCollectionQuery<TElement>? sibling = null;
        IObservableCollectionQuery<TItem>? query = null;
        OracleEnds<TItem>? ends = null;
        try
        {
            sourceQuery = observer.ObserveReadOnlyList((IReadOnlyList<TElement>)source);
            model.Build(source);
            try
            {
                if (plan.Sibling is { } siblingLambda)
                    sibling = sourceQuery.ObserveWhere((Expression<Func<TElement, bool>>)siblingLambda(scene));
                query = plan.Operator switch
                {
                    OracleOperator.Where => (IObservableCollectionQuery<TItem>)sourceQuery.ObserveWhere((Expression<Func<TElement, bool>>)lambda),
                    OracleOperator.OrderBy => (IObservableCollectionQuery<TItem>)sourceQuery.ObserveOrderBy((Expression<Func<TElement, IComparable>>)lambda, plan.Descending),
                    _ => sourceQuery.ObserveSelect((Expression<Func<TElement, TItem>>)lambda)
                };
            }
            catch (Exception ex)
            {
                thrown.Add($"building: {ex.GetType().Name}: {ex.Message}");
                return new OracleVerdict(subjectName, [], thrown, "", played);
            }
            Func<TItem, object?>? unitOf = plan.Operator switch
            {
                OracleOperator.Select when plan.Result == OracleResult.Identified => item => (item as OracleIdentified<int>)?.Source,
                OracleOperator.Select => null,
                _ => item => item
            };
            var equality = model.ResultEquality<TItem>();
            Func<TItem, bool>? isDisposed = typeof(TItem) == typeof(OracleLease) ? item => item is OracleLease { IsDisposed: true } : null;
            var oracle = new QueryOracle<TItem>(new OracleQuerySubject<TItem>(query), unitOf, equality, isDisposed, () => world.ReadAfterDisposal, plan.Operator == OracleOperator.OrderBy ? model.KeyOrder : null, ids, plan.Operator == OracleOperator.Select || plan.Operator == OracleOperator.Where && (observesElementsDirectly || plan.Sibling is not null)) { TakesSilentEqualReplacements = plan.Operator == OracleOperator.Select, CountsRecoveryResets = plan.Operator == OracleOperator.Where && !observesElementsDirectly };
            OracleState<TItem> Now() =>
                model.State<TItem>(source.ToList(), [.. ids]);
            var takingSourceChange = false;
            var armedActing = false;
            world.Changing = (target, member, e) =>
            {
                if (ReferenceEquals(target, source) && e is null)
                    return;
                if (ReferenceEquals(target, source))
                {
                    Number(e!, source, ids, ref nextId);
                    model.SourceChanged(plan.IndexlessReplacements && e!.Action == NotifyCollectionChangedAction.Replace || plan.IndexlessMoves && e!.Action == NotifyCollectionChangedAction.Move ? new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Reset) : e!, source.ToList());
                    if (armedActing && takingSourceChange)
                        oracle.NoteReentrantSourceChange();
                    if (armedActing && e!.Action == NotifyCollectionChangedAction.Reset)
                        oracle.NoteNestedReset();
                    if (armedActing && e!.Action == NotifyCollectionChangedAction.Replace)
                        oracle.NoteNestedReplacement(e.OldItems![0]!, e.NewItems![0]!);
                    if (plan.Indexless && e!.Action is NotifyCollectionChangedAction.Add or NotifyCollectionChangedAction.Remove or NotifyCollectionChangedAction.Replace || plan.IndexlessReplacements && e!.Action is NotifyCollectionChangedAction.Replace || plan.IndexlessMoves && e!.Action is NotifyCollectionChangedAction.Move)
                        oracle.NoteIndexlessSourceChange();
                }
                else
                    model.MemberChanged(target, member);
                model.NoteIgnored();
                oracle.Record(Now());
                if (model.HearAgain())
                    oracle.Record(Now());
            };
            if (plan.Operator == OracleOperator.OrderBy)
                oracle.CheckBuilt(Now());
            oracle.BeginStep(new(), Now());
            oracle.EndStep();
            Action? armedHandler = null;
            void ActArmed()
            {
                if (Interlocked.Exchange(ref armedHandler, null) is { } act)
                {
                    armedActing = true;
                    try
                    {
                        act();
                    }
                    finally
                    {
                        armedActing = false;
                    }
                }
            }
            if (!plan.HandlerOnAnEnd)
                ((INotifyCollectionChanged?)sibling ?? query).CollectionChanged += (_, _) => ActArmed();
            if (plan.Ends)
            {
                ends = new(query);
                if (plan.HandlerOnAnEnd)
                    ends.FirstAnnounced += ActArmed;
                ends.Rest(1);
            }
            for (var i = 0; i < actions.Count; ++i)
            {
                var action = actions[i];
                if (action.Kind == OracleActionKind.DisposeMidRun)
                {
                    ends?.Dispose();
                    if (DisposeMidRun(action, pool, source, query, world, thrown, extra, scene))
                    {
                        played.Add((plan.Shape, action.Trigger));
                        break;
                    }
                    continue;
                }
                var evaluations = model.Evaluations;
                var signals = model.Signals.Copy();
                var count = source.Count;
                OracleStep step = action.Kind switch
                {
                    OracleActionKind.Insert => new(Arriving: [nextId]),
                    OracleActionKind.Replace when count > 0 && !ReferenceEquals(source[action.A % count], pool[action.B % pool.Length]) => new(Arriving: [nextId], ReplacedAt: action.A % count, PassedOn: plan.IsPlainProjection ? [ids[action.A % count], nextId] : [source[action.A % count], pool[action.B % pool.Length]]),
                    OracleActionKind.AddRange => new(Arriving: [.. Enumerable.Range(nextId, action.C)]),
                    OracleActionKind.Reset => new(SourceResets: 1, Arriving: [.. Enumerable.Range(nextId, new Random(action.A).Next(2, 7))]),
                    OracleActionKind.ReplaceSame or OracleActionKind.Replace when count > 0 => new(PassedOn: [plan.IsPlainProjection ? ids[action.A % count] : source[action.A % count]]),
                    OracleActionKind.Move when count > 1 && action.A % count != action.B % count && plan.Operator != OracleOperator.OrderBy => new(PassedOn: [plan.IsPlainProjection ? ids[action.A % count] : source[action.A % count]]),
                    _ => new()
                };
                oracle.BeginStep(step, Now());
                takingSourceChange = action.IsStructural;
                try
                {
                    if (Perform(action, scene, pool, source, plan, ref armedHandler, value => armedActing = value))
                    {
                        foreach (var (member, target) in MovedBy(action, scene, pool))
                            model.NoteMoved(member, target);
                        model.NoteIgnored();
                        oracle.Record(Now());
                    }
                }
                catch (Exception ex)
                {
                    thrown.Add($"step {i} ({action}): {ex.GetType().Name}: {ex.Message}");
                }
                finally
                {
                    takingSourceChange = false;
                }
                if (action.Kind is not OracleActionKind.ArmGetter and not OracleActionKind.ArmHandler)
                {
                    armedHandler = null;
                    foreach (var element in pool)
                        (element as OracleItem)?.OnNextRankRead(null);
                }
                oracle.EndStep();
                ends?.Rest(i + 2);
                oracle.Log.Append("| ");
                if (basePins)
                {
                    handlers.Add(Handlers());
                    if (firstRelease < 0 && (model.Signals.BranchReleased > 0 || model.Signals.PartReleased > 0))
                        firstRelease = handlers.Count - 1;
                    if (firstOwedAsNow < 0 && model.Signals.OwedAsNow > 0)
                        firstOwedAsNow = handlers.Count - 1;
                }
                if (action.Trigger != OracleTrigger.None && Played(action.Trigger, signals, model.Signals, model.Evaluations != evaluations || action.IsStructural && source.Count != count))
                    played.Add((plan.Shape, action.Trigger));
            }
            if (OraclePinKey.CalledWhileDeciding != 0)
                extra.Add($"equality: a pinned key's equality ran {OraclePinKey.CalledWhileDeciding} times while the listener decided");
            IReadOnlyList<string> failures = plan.HandlerOnAnEnd ? [.. oracle.Failures.Where(failure => heldAtRest.Any(check => failure.StartsWith(check, StringComparison.Ordinal)))] : oracle.Failures;
            return new OracleVerdict(subjectName, [.. failures, .. ends?.Failures.Select(failure => failure.Failure) ?? [], .. extra], thrown, oracle.Log.ToString(), played) { WrongAtRest = [.. OracleWrongAtRest.Among(failures, plan.Operator), .. ends?.Failures ?? []], Handlers = handlers, FirstRelease = firstRelease, FirstOwedAsNow = firstOwedAsNow, JoinedTies = oracle.JoinedTies, KeptTies = oracle.KeptTies };
        }
        finally
        {
            if (basePins && observesElementsDirectly)
            {
                decidingSeam?.SetValue(null, null);
                OraclePinKey.Deciding = false;
            }
            world.Changing = null;
            try
            {
                ends?.Dispose();
                query?.Dispose();
                sibling?.Dispose();
                sourceQuery?.Dispose();
            }
            catch (Exception ex)
            {
                thrown.Add($"disposing: {ex.GetType().Name}: {ex.Message}");
            }
            OracleWorld.Current = previousWorld;
        }
    }

    /// <summary>
    /// Whether a trigger step did what makes its shape count as played: an equal or a changed result where the trigger is about one, a fault entered or pinned, a value pinned apart by an arrival, an ignored member seen at a new value, and otherwise any evaluation or arrival
    /// </summary>
    /// <summary>
    /// The values nothing announces which a step announcing nothing moved, each as the member read and the object it is read through, with none for a static
    /// </summary>
    static IEnumerable<(MemberInfo Member, object? Target)> MovedBy<TElement>(OracleAction action, OracleScene scene, TElement[] pool)
    {
        switch (action.Kind)
        {
            case OracleActionKind.Threshold:
                yield return (typeof(OracleHolder).GetField(nameof(OracleHolder.Threshold))!, scene.Holder);
                yield return (typeof(OraclePlainHolder).GetField(nameof(OraclePlainHolder.Threshold))!, scene.PlainHolder);
                break;
            case OracleActionKind.StaticThreshold:
                yield return (typeof(OracleStatics).GetField(nameof(OracleStatics.Threshold))!, null);
                break;
            case OracleActionKind.Weight:
                yield return (typeof(OracleItem).GetField(nameof(OracleItem.Weight))!, pool[action.A % pool.Length]);
                break;
            case OracleActionKind.TargetWeight:
                yield return (typeof(OracleTarget).GetField(nameof(OracleTarget.Weight))!, scene.Targets[action.A % scene.Targets.Length]);
                break;
            case OracleActionKind.Limit:
                yield return (typeof(OracleStatics).GetProperty(nameof(OracleStatics.Limit))!, null);
                break;
            case OracleActionKind.PinFrom:
                yield return (typeof(OraclePinHolder).GetField((action.A % 4) switch { 0 => nameof(OraclePinHolder.Threshold), 1 => nameof(OraclePinHolder.TargetA), 2 => nameof(OraclePinHolder.TargetB), _ => nameof(OraclePinHolder.Key) })!, scene.PinHolder);
                break;
        }
    }

    /// <summary>
    /// Has the next read of an element's rank in a unit's evaluation dispose of the query on the thread evaluating, and changes the rank so that the element is evaluated, yielding whether the query was disposed of; once it was, every notifier of the play has no handler of the query's, and the query announced nothing after it was disposed of
    /// </summary>
    static bool DisposeMidRun<TElement, TItem>(OracleAction action, TElement[] pool, OracleCollection<TElement> source, IObservableCollectionQuery<TItem> query, OracleWorld world, List<string> thrown, List<string> extra, OracleScene scene)
        where TElement : class
    {
        if (pool[action.A % pool.Length] is not OracleItem reader || !source.Contains((TElement)(object)reader))
            return false;
        var disposed = false;
        var announcedAfter = 0;
        query.CollectionChanged += (_, _) =>
        {
            if (disposed)
                ++announcedAfter;
        };
        world.Changing = null;
        reader.OnNextRankRead(null);
        var rank = reader.Rank + 1;
        reader.OnNextRankRead(() =>
        {
            query.Dispose();
            disposed = true;
        });
        try
        {
            reader.Rank = rank;
        }
        catch (Exception ex)
        {
            thrown.Add($"disposing mid-run ({action}): {ex.GetType().Name}: {ex.Message}");
        }
        reader.OnNextRankRead(null);
        if (!disposed)
        {
            extra.Add($"dispose mid-run: the step ({action}) did not evaluate the element, so the play cannot go on against its model");
            return true;
        }
        foreach (var notifier in pool.OfType<OracleNotifier>().Concat(scene.Targets).Append(scene.Holder))
            if (notifier.Handlers != 0)
                extra.Add($"dispose mid-run: {notifier} keeps {notifier.Handlers} handlers once the query was disposed of within an evaluation");
        if (announcedAfter != 0)
            extra.Add($"dispose mid-run: the query announced {announcedAfter} changes after it was disposed of");
        return true;
    }

    static bool Played(OracleTrigger trigger, OracleSignals before, OracleSignals after, bool evaluatedOrArrived) =>
        trigger switch
        {
            OracleTrigger.BasePinMovedBetweenArrivals => after.PinnedApart > before.PinnedApart,
            OracleTrigger.BranchLetGoAndReentered => after.BranchReentered > before.BranchReentered,
            OracleTrigger.FaultBeforeBasePin => after.PinnedPastAFault > before.PinnedPastAFault,
            OracleTrigger.RemadeEqual => after.RemadeEqual > before.RemadeEqual,
            OracleTrigger.RemadeUnequal or OracleTrigger.DeepOperandFlipped or OracleTrigger.PivotRankChanged => after.Changed > before.Changed,
            OracleTrigger.FaultEntered => after.FaultEntered > before.FaultEntered,
            OracleTrigger.FaultPinned => after.ArrivedFaulted > before.ArrivedFaulted,
            OracleTrigger.ThresholdBetweenArrivals => after.PinnedApart > before.PinnedApart,
            OracleTrigger.Drift => after.Drifted > before.Drifted,
            OracleTrigger.MovedDuringAFault => after.PinnedPastAFault > before.PinnedPastAFault,
            _ => evaluatedOrArrived
        };

    /// <summary>
    /// Keeps the numbers of the source's occurrences in step with a change of the source: a replacement of an element by itself keeps its number, every other arrival takes the next
    /// </summary>
    static void Number<TElement>(NotifyCollectionChangedEventArgs e, IReadOnlyList<TElement> source, List<int> ids, ref int nextId)
    {
        switch (e.Action)
        {
            case NotifyCollectionChangedAction.Add:
                for (var i = 0; i < e.NewItems!.Count; ++i)
                    ids.Insert(e.NewStartingIndex + i, nextId++);
                break;
            case NotifyCollectionChangedAction.Remove:
                ids.RemoveRange(e.OldStartingIndex, e.OldItems!.Count);
                break;
            case NotifyCollectionChangedAction.Replace:
                for (var i = 0; i < e.NewItems!.Count; ++i)
                    if (!ReferenceEquals(e.OldItems![i], e.NewItems[i]))
                        ids[e.NewStartingIndex + i] = nextId++;
                break;
            case NotifyCollectionChangedAction.Move:
                var moved = ids.GetRange(e.OldStartingIndex, e.OldItems!.Count);
                ids.RemoveRange(e.OldStartingIndex, moved.Count);
                ids.InsertRange(e.NewStartingIndex, moved);
                break;
            case NotifyCollectionChangedAction.Reset:
                ids.Clear();
                for (var i = 0; i < source.Count; ++i)
                    ids.Add(nextId++);
                break;
        }
    }

    /// <summary>
    /// Performs a step, yielding whether it changed only what nothing announces, so that the driver records the state it left
    /// </summary>
    static bool Perform<TElement>(OracleAction action, OracleScene scene, TElement[] pool, OracleCollection<TElement> source, OraclePlan plan, ref Action? armedHandler, Action<bool> setArmedActing)
        where TElement : class
    {
        var count = source.Count;
        var item = action.Kind is >= OracleActionKind.Rank and < OracleActionKind.Threshold ? pool[action.A % pool.Length] as OracleItem : null;
        switch (action.Kind)
        {
            case OracleActionKind.Insert:
                source.Insert(action.A % (count + 1), pool[action.B % pool.Length]);
                break;
            case OracleActionKind.Remove when count > 0:
                source.RemoveAt(action.A % count);
                break;
            case OracleActionKind.Replace when count > 0:
                source[action.A % count] = pool[action.B % pool.Length];
                break;
            case OracleActionKind.ReplaceSame when count > 0:
                var index = action.A % count;
                source[index] = source[index];
                break;
            case OracleActionKind.Move when count > 1:
                source.Move(action.A % count, action.B % count);
                break;
            case OracleActionKind.Reset:
                var random = new Random(action.A);
                source.Reset(Enumerable.Range(0, random.Next(2, 7)).Select(_ => pool[random.Next(pool.Length)]).ToList());
                break;
            case OracleActionKind.AddRange:
                source.AddRange(Enumerable.Range(0, action.C).Select(j => pool[(action.B + j) % pool.Length]).ToList());
                break;
            case OracleActionKind.Rank:
                if (pool[action.A % pool.Length] is OracleBag rankedBag)
                    rankedBag.Rank = action.B;
                else if (item is not null)
                    item.Rank = action.B;
                break;
            case OracleActionKind.Score when item is not null:
                item.Score = action.C == 1 ? item.Score + 3 : action.B;
                break;
            case OracleActionKind.Tag when item is not null:
                item.Tag = action.B switch { 0 => "", 1 => "a", _ => "ba" };
                break;
            case OracleActionKind.Use when item is not null:
                item.Use = action.B == 1;
                break;
            case OracleActionKind.Maybe when item is not null:
                item.Maybe = action.B < 0 ? null : action.B;
                break;
            case OracleActionKind.Team when item is not null:
                item.Team = scene.Targets[action.B % scene.Targets.Length];
                break;
            case OracleActionKind.Mentor when item is not null:
                item.Mentor = scene.Targets[action.B % scene.Targets.Length];
                break;
            case OracleActionKind.TargetRank:
                scene.Targets[action.A % scene.Targets.Length].Rank = action.B;
                break;
            case OracleActionKind.Spot when item is not null:
                item.Spot = new OracleSpot(action.B, action.C);
                break;
            case OracleActionKind.Gauge when item is not null:
                item.Gauge.Core.P = action.B;
                break;
            case OracleActionKind.ItemsAssign when item is not null:
                item.Items = new OracleCollection<OracleTarget>(Enumerable.Range(0, 3).Select(j => scene.Targets[(action.B + j) % scene.Targets.Length]));
                break;
            case OracleActionKind.ItemsReplace when item is not null:
                item.Items[action.B % 3] = scene.Targets[action.C % scene.Targets.Length];
                break;
            case OracleActionKind.ItemsMove when item is not null:
                item.Items.Move(action.B % 3, action.C % 3);
                break;
            case OracleActionKind.BagAdd when pool[action.A % pool.Length] is OracleBag bag:
                bag.Add(action.B);
                break;
            case OracleActionKind.BagRemove when pool[action.A % pool.Length] is OracleBag bag && bag.Count > 0:
                bag.RemoveAt(0);
                break;
            case OracleActionKind.Quiet when item is not null:
                item.Quiet = action.B;
                break;
            case OracleActionKind.QuietWithPivot when item is not null:
                item.Quiet = action.B;
                if (scene.Holder.Pivot is { } pivot)
                {
                    pivot.Rank = action.C;
                    pivot.Use = !pivot.Use;
                }
                break;
            case OracleActionKind.Threshold:
                scene.Holder.Threshold = action.A;
                scene.PlainHolder.Threshold = action.A;
                return true;
            case OracleActionKind.StaticThreshold:
                OracleStatics.Threshold = action.A;
                return true;
            case OracleActionKind.Weight when pool[action.A % pool.Length] is OracleItem weighted:
                weighted.Weight = action.B;
                return true;
            case OracleActionKind.TargetWeight:
                scene.Targets[action.A % scene.Targets.Length].Weight = action.B;
                return true;
            case OracleActionKind.Limit:
                OracleStatics.SetLimit(action.A, action.B == 1);
                return true;
            case OracleActionKind.PinFrom:
                switch (action.A % 4)
                {
                    case 0:
                        scene.PinHolder.Threshold = OracleGenerator.ThresholdPool[action.B % 3];
                        break;
                    case 1:
                        scene.PinHolder.TargetA = scene.Targets[1 + action.B % 3];
                        break;
                    case 2:
                        scene.PinHolder.TargetB = scene.Targets[1 + action.B % 3];
                        break;
                    default:
                        scene.PinHolder.Key = new(action.B % 3);
                        break;
                }
                return true;
            case OracleActionKind.Pivot:
                scene.Holder.Pivot = pool[action.A % pool.Length] as OracleItem;
                break;
            case OracleActionKind.Shared:
                scene.Holder.Shared = scene.Targets[action.A % scene.Targets.Length];
                break;
            case OracleActionKind.ScoreUnnamed when pool[action.A % pool.Length] is OracleItem unnamed:
                unnamed.SetScoreUnnamed(action.B, action.C == 1 ? null : "");
                break;
            case OracleActionKind.ArmGetter when pool[action.A % pool.Length] is OracleItem reader:
                var target = pool[action.C / 16 % pool.Length];
                var rank = action.C % 16;
                reader.OnNextRankRead(() =>
                {
                    setArmedActing(true);
                    try
                    {
                        if (target is OracleItem changed)
                            changed.Rank = rank;
                        else if (target is OracleBag changedBag)
                            changedBag.Rank = rank;
                    }
                    finally
                    {
                        setArmedActing(false);
                    }
                });
                break;
            case OracleActionKind.ArmHandler:
                var kind = (OracleActionKind)action.A;
                armedHandler = kind switch
                {
                    OracleActionKind.Insert when !plan.IsPlainProjection => () => source.Insert(action.B % (source.Count + 1), pool[action.C % pool.Length]),
                    OracleActionKind.Remove when !plan.IsPlainProjection => () =>
                    {
                        if (source.Count > 0)
                            source.RemoveAt(action.B % source.Count);
                    },
                    OracleActionKind.Clear when !plan.IsPlainProjection => source.Clear,
                    OracleActionKind.Reset when !plan.IsPlainProjection => () =>
                    {
                        var random = new Random(action.B);
                        source.Reset(Enumerable.Range(0, random.Next(6)).Select(_ => pool[random.Next(pool.Length)]).ToList());
                    },
                    OracleActionKind.Replace when !plan.IsPlainProjection => () =>
                    {
                        if (source.Count > 0)
                            source[action.B % source.Count] = pool[action.C % pool.Length];
                    },
                    _ => () =>
                    {
                        if (pool[action.B % pool.Length] is OracleItem changed)
                            changed.Rank = action.C;
                        else if (pool[action.B % pool.Length] is OracleBag changedBag)
                            changedBag.Rank = action.C;
                    }
                };
                break;
        }
        return false;
    }
}
