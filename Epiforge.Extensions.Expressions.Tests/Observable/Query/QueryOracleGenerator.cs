namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// The shapes of lambda the generator makes: the common direct shapes, the refusals R1 to R7 and the attach cases A1 to A5 of the direct-only study, the guarded pinned read, ignored members, value-equal elements, faults, a pinned read past an operand which can throw, and sums of values nothing announces and parts read in and out of branches
/// </summary>
public enum OracleShape
{
    Plain,
    Pivot,
    PivotHeld,
    Guarded,
    A1,
    A2,
    A3,
    A4,
    A5,
    R1,
    R2,
    R3,
    R4,
    R5,
    R6,
    R7,
    Ignored,
    Valued,
    Faulting,
    PastAFault,
    BasePins
}

/// <summary>
/// The steps which make a shape count as played
/// </summary>
public enum OracleTrigger
{
    None,
    RankChanged,
    PivotRankChanged,
    ThresholdThenGuardFlip,
    LinkReplaced,
    LinkRankChanged,
    GuardIntoDeferred,
    BagChanged,
    ThresholdBetweenArrivals,
    SecondOccurrenceTakesLink,
    RefusedThenReheard,
    ItemsReplaced,
    ItemsEntryMoved,
    RemadeEqual,
    RemadeUnequal,
    GaugeRaised,
    SpotReplaced,
    InvokedOperandChanged,
    LetTargetChanged,
    SharedChanged,
    MaybeToggled,
    DeepOperandFlipped,
    Drift,
    QuietWithPivot,
    ValuedChanged,
    FaultEntered,
    FaultPinned,
    MovedDuringAFault,
    BasePinMovedBetweenArrivals,
    BranchLetGoAndReentered,
    FaultBeforeBasePin,
    MemberReadUnderTwoPinsChanged,
    IndexlessReplaced,
    DisposedMidRun
}

/// <summary>
/// What a plan's query yields: the elements, a plain projection, a projection naming its element, or a projection to made values
/// </summary>
public enum OracleResult
{
    Element,
    Plain,
    Identified,
    Lease
}

/// <summary>
/// The kinds of step the driver plays
/// </summary>
public enum OracleActionKind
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
    Tag,
    Use,
    Maybe,
    Team,
    Mentor,
    TargetRank,
    Spot,
    Gauge,
    ItemsAssign,
    ItemsReplace,
    ItemsMove,
    BagAdd,
    BagRemove,
    Quiet,
    QuietWithPivot,
    Threshold,
    StaticThreshold,
    Weight,
    TargetWeight,
    Pivot,
    Shared,
    Limit,
    ArmGetter,
    ArmHandler,
    ScoreUnnamed,
    PinFrom,
    DisposeMidRun,
    Clear
}

/// <summary>
/// One step of a plan, with the trigger it plays where it is one
/// </summary>
public readonly record struct OracleAction(OracleActionKind Kind, int A = 0, int B = 0, int C = 0, OracleTrigger Trigger = OracleTrigger.None)
{
    public bool IsStructural =>
        Kind is OracleActionKind.Insert or OracleActionKind.Remove or OracleActionKind.Replace or OracleActionKind.ReplaceSame or OracleActionKind.Move or OracleActionKind.Reset or OracleActionKind.AddRange;

    public override string ToString() =>
        Kind switch
        {
            OracleActionKind.Insert => $"insert e{B} at {A}",
            OracleActionKind.Remove => $"remove at {A}",
            OracleActionKind.Replace => $"replace at {A} with e{B}",
            OracleActionKind.ReplaceSame => $"replace at {A} with itself",
            OracleActionKind.Move => $"move {A} to {B}",
            OracleActionKind.Reset => $"reset to seed {A}",
            OracleActionKind.AddRange => $"add {C} from e{B}",
            OracleActionKind.ArmGetter => $"next read of e{A}.Rank does {(OracleActionKind)B} {C}",
            OracleActionKind.ArmHandler => $"next announcement does {(OracleActionKind)A} {B} {C}",
            OracleActionKind.PinFrom => $"pin {A} from pool value {B}",
            OracleActionKind.DisposeMidRun => $"next read of e{A}.Rank disposes of the query",
            _ => $"{Kind} {A} {B} {C}"
        } + (Trigger == OracleTrigger.None ? "" : $" [{Trigger}]");
}

/// <summary>
/// A plan: a seed, what is queried and how, the shape of its lambda, and the steps to play
/// </summary>
public sealed record OraclePlan(int Seed, OracleOperator Operator, OracleShape Shape, OracleResult Result, bool Descending, int PoolSize, int TargetCount, int[] Source, IReadOnlyList<OracleAction> Actions)
{
    /// <summary>
    /// The plan's lambda over its scene where it is given rather than generated from the seed
    /// </summary>
    public Func<OracleScene, LambdaExpression>? Lambda { get; init; }

    /// <summary>
    /// What is done to the scene before the query is built, where anything is
    /// </summary>
    public Action<OracleScene>? Setup { get; init; }

    /// <summary>
    /// The predicate of a filter built over the source query before the query checked, so that it hears each change of the source first and carries the armed handler, where there is one
    /// </summary>
    public Func<OracleScene, LambdaExpression>? Sibling { get; init; }

    /// <summary>
    /// Whether the source raises its handlers itself and refuses no change made while it announces
    /// </summary>
    public bool Unguarded { get; init; }

    /// <summary>
    /// Whether a consumer's handler which does nothing is on the source beside the source query's
    /// </summary>
    public bool ConsumerOnSource { get; init; }

    /// <summary>
    /// Whether the source announces its additions and removals with no index
    /// </summary>
    public bool Indexless { get; init; }

    /// <summary>
    /// Whether the source announces its replacements, and only those, with no index, which the query answers with a Reset and the model takes as one
    /// </summary>
    public bool IndexlessReplacements { get; init; }

    /// <summary>
    /// Whether the source announces its moves, and only those, with no old index, which the query answers with a Reset and the model takes as one
    /// </summary>
    public bool IndexlessMoves { get; init; }

    /// <summary>
    /// Whether the plan is checked against the model which lets a unit's pin go once an evaluation decided against every place it is read on either subject, where otherwise only a plan of base pins on a query observing its elements itself is; a plan of the guarded shape on a query observing its elements itself is checked against it as well, while one on a query observing each element keeps the model which pins for the unit's life
    /// </summary>
    public bool RuledOnEitherSubject { get; init; }

    /// <summary>
    /// Whether single-value queries are built at the end of the play, over the query checked, and judged at rest
    /// </summary>
    public bool Ends { get; init; }

    /// <summary>
    /// Whether the armed handler is on the first of the single-value queries at the end of the play rather than on the query checked, where its change is announced by the query checked before the change it answers is, so that the query is judged only by what it holds at rest and not by its announcements
    /// </summary>
    public bool HandlerOnAnEnd { get; init; }

    public bool IsBag =>
        Shape == OracleShape.A3;

    public bool IsPlainProjection =>
        Operator == OracleOperator.Select && Result is OracleResult.Plain or OracleResult.Lease;

    public string Describe(IReadOnlyList<OracleAction> actions) =>
        $"seed {Seed}: {Operator} {Shape} {Result}{(Descending ? " descending" : "")}; pool {PoolSize}; source {string.Join(",", Source.Select(i => $"e{i}"))}; steps: {string.Join("; ", actions)}";
}

/// <summary>
/// Makes plans from seeds: a shape, an operator and a result, a pool of elements and a source, and steps weighted toward the shape's triggers
/// </summary>
static class OracleGenerator
{
    /// <summary>
    /// The shapes a seed chooses among where no shape is specified, which leave out the ones added since the seeds were first played, so that each seed makes the plan it always made
    /// </summary>
    static readonly OracleShape[] shapes = [.. Enum.GetValues<OracleShape>().Where(shape => shape is not OracleShape.PastAFault and not OracleShape.BasePins)];

    /// <summary>
    /// The values a plan of base pins moves its threshold among, so that values repeat and alternate
    /// </summary>
    public static readonly int[] ThresholdPool = [2, 5, 7];

    /// <summary>
    /// The triggers each shape is played by
    /// </summary>
    public static IReadOnlyList<OracleTrigger> TriggersOf(OracleShape shape) =>
        shape switch
        {
            OracleShape.Plain => [OracleTrigger.RankChanged],
            OracleShape.Pivot or OracleShape.PivotHeld => [OracleTrigger.PivotRankChanged],
            OracleShape.Guarded => [OracleTrigger.ThresholdThenGuardFlip],
            OracleShape.A1 => [OracleTrigger.LinkReplaced, OracleTrigger.LinkRankChanged],
            OracleShape.A2 => [OracleTrigger.GuardIntoDeferred],
            OracleShape.A3 => [OracleTrigger.BagChanged],
            OracleShape.A4 => [OracleTrigger.ThresholdBetweenArrivals],
            OracleShape.A5 => [OracleTrigger.SecondOccurrenceTakesLink, OracleTrigger.RefusedThenReheard],
            OracleShape.R1 => [OracleTrigger.ItemsReplaced, OracleTrigger.ItemsEntryMoved],
            OracleShape.R2 => [OracleTrigger.RemadeEqual, OracleTrigger.RemadeUnequal],
            OracleShape.R3 => [OracleTrigger.GaugeRaised, OracleTrigger.SpotReplaced],
            OracleShape.R4 => [OracleTrigger.InvokedOperandChanged],
            OracleShape.R5 => [OracleTrigger.LetTargetChanged, OracleTrigger.SharedChanged],
            OracleShape.R6 => [OracleTrigger.MaybeToggled],
            OracleShape.R7 => [OracleTrigger.DeepOperandFlipped],
            OracleShape.Ignored => [OracleTrigger.Drift, OracleTrigger.QuietWithPivot],
            OracleShape.Valued => [OracleTrigger.ValuedChanged],
            OracleShape.PastAFault => [OracleTrigger.MovedDuringAFault],
            OracleShape.BasePins => [OracleTrigger.BasePinMovedBetweenArrivals, OracleTrigger.BranchLetGoAndReentered, OracleTrigger.FaultBeforeBasePin, OracleTrigger.MemberReadUnderTwoPinsChanged, OracleTrigger.IndexlessReplaced, OracleTrigger.DisposedMidRun],
            _ => [OracleTrigger.FaultEntered, OracleTrigger.FaultPinned]
        };

    /// <summary>
    /// The plan of a seed, with its shape, operator and result chosen by the seed unless specified
    /// </summary>
    public static OraclePlan MakePlan(int seed, OracleShape? shape = null, OracleOperator? @operator = null, OracleResult? result = null, int steps = 30)
    {
        var random = new Random(seed);
        var chosenShape = shape ?? shapes[random.Next(shapes.Length)];
        var chosenOperator = @operator ?? (OracleOperator)random.Next(3);
        var chosenResult = chosenOperator != OracleOperator.Select ? OracleResult.Element : result ?? (chosenShape == OracleShape.R2 && random.Next(2) == 0 ? OracleResult.Lease : random.Next(2) == 0 ? OracleResult.Plain : OracleResult.Identified);
        if (chosenOperator == OracleOperator.Select && chosenResult == OracleResult.Element)
            chosenResult = OracleResult.Plain;
        var descending = chosenOperator == OracleOperator.OrderBy && random.Next(3) == 0;
        var poolSize = random.Next(5, 10);
        var targets = 4;
        var source = Enumerable.Range(0, random.Next(3, 8)).Select(_ => random.Next(poolSize)).Select(i => chosenShape == OracleShape.A5 && i == 1 ? 2 : i).ToArray();
        var plain = chosenOperator == OracleOperator.Select && chosenResult is OracleResult.Plain or OracleResult.Lease;
        var actions = new List<OracleAction>();
        IReadOnlyList<OracleTrigger> triggers = chosenShape == OracleShape.BasePins ? [.. TriggersOf(chosenShape).Where(trigger => trigger != OracleTrigger.DisposedMidRun)] : TriggersOf(chosenShape);
        for (var i = 0; i < steps; ++i)
        {
            if (random.Next(3) == 0)
                actions.AddRange(TriggerSteps(random, chosenShape, triggers[random.Next(triggers.Count)], poolSize, targets));
            else
                actions.Add(CommonStep(random, chosenShape, poolSize, targets, plain));
        }
        if (chosenShape != OracleShape.BasePins)
            return new OraclePlan(seed, chosenOperator, chosenShape, chosenResult, descending, poolSize, targets, source, actions);
        if (random.Next(4) == 0)
            actions.AddRange(TriggerSteps(random, chosenShape, OracleTrigger.DisposedMidRun, poolSize, targets));
        var indexlessReplacements = chosenOperator != OracleOperator.OrderBy && random.Next(3) == 0;
        if (!indexlessReplacements)
            for (var i = 0; i < actions.Count; ++i)
                if (actions[i].Trigger == OracleTrigger.IndexlessReplaced)
                    actions[i] = actions[i] with { Trigger = OracleTrigger.None };
        return new OraclePlan(seed, chosenOperator, chosenShape, chosenResult, descending, poolSize, targets, source, actions) { IndexlessReplacements = indexlessReplacements };
    }

    /// <summary>
    /// The plan of a seed with single-value queries at its end and with more handlers armed, of which some clear, reset or replace, drawn apart from the seed's plan so that its own steps stay the ones it always had
    /// </summary>
    public static OraclePlan MakeEndedPlan(int seed, OracleShape? shape = null, OracleOperator? @operator = null, OracleResult? result = null, int steps = 30)
    {
        var plan = MakePlan(seed, shape, @operator, result, steps);
        var random = new Random(seed ^ 0x3a1d);
        var actions = new List<OracleAction>();
        foreach (var action in plan.Actions)
        {
            if (action.Kind != OracleActionKind.DisposeMidRun && random.Next(4) == 0)
                actions.Add(plan.IsPlainProjection ? ArmHandler(random, plan.PoolSize, true) : random.Next(6) switch
                {
                    0 => new(OracleActionKind.ArmHandler, (int)OracleActionKind.Clear),
                    1 => new(OracleActionKind.ArmHandler, (int)OracleActionKind.Reset, random.Next(1000)),
                    2 => new(OracleActionKind.ArmHandler, (int)OracleActionKind.Replace, random.Next(100), random.Next(plan.PoolSize)),
                    _ => ArmHandler(random, plan.PoolSize, false)
                });
            actions.Add(action);
        }
        return plan with { Actions = actions, Ends = true, HandlerOnAnEnd = random.Next(2) == 0 };
    }

    static OracleAction CommonStep(Random random, OracleShape shape, int poolSize, int targets, bool plain)
    {
        var bag = shape == OracleShape.A3;
        var e = random.Next(poolSize);
        switch (random.Next(bag ? 12 : 26))
        {
            case 0:
            case 1:
                return new(OracleActionKind.Insert, random.Next(100), e);
            case 2:
                return new(OracleActionKind.Remove, random.Next(100));
            case 3:
                return new(OracleActionKind.Replace, random.Next(100), e);
            case 4:
                return new(OracleActionKind.ReplaceSame, random.Next(100));
            case 5:
                return new(OracleActionKind.Move, random.Next(100), random.Next(100));
            case 6:
                return random.Next(3) == 0 ? new(OracleActionKind.Reset, random.Next(1000)) : new(OracleActionKind.AddRange, 0, e, random.Next(1, 3));
            case 7:
            case 8:
                return new(OracleActionKind.Rank, e, random.Next(10));
            case 9:
                return bag ? new(OracleActionKind.BagAdd, e, random.Next(5)) : new(OracleActionKind.Score, e, random.Next(10));
            case 10:
                return bag ? new(OracleActionKind.BagRemove, e) : new(OracleActionKind.Use, e, random.Next(2));
            case 11:
                return random.Next(2) == 0 ? new(OracleActionKind.ArmGetter, e, (int)OracleActionKind.Rank, random.Next(poolSize) * 16 + random.Next(10)) : ArmHandler(random, poolSize, plain);
            case 12:
                return new(OracleActionKind.Tag, e, random.Next(3));
            case 13:
                return new(OracleActionKind.Maybe, e, random.Next(4) - 1);
            case 14:
                return new(OracleActionKind.Team, e, random.Next(targets));
            case 15:
                return new(OracleActionKind.Mentor, e, random.Next(targets));
            case 16:
                return new(OracleActionKind.TargetRank, random.Next(targets), random.Next(10));
            case 17:
                return new(OracleActionKind.Threshold, random.Next(10));
            case 18:
                return new(OracleActionKind.Pivot, e);
            case 19:
                return new(OracleActionKind.Shared, random.Next(targets));
            case 20:
                return new(OracleActionKind.Weight, e, random.Next(10));
            case 21:
                return new(OracleActionKind.Spot, e, random.Next(3), random.Next(3));
            case 22:
                return new(OracleActionKind.Gauge, e, random.Next(5));
            case 23:
                return new(OracleActionKind.ItemsReplace, e, random.Next(3), random.Next(targets));
            case 24:
                return new(OracleActionKind.StaticThreshold, random.Next(10));
            default:
                return new(OracleActionKind.Quiet, e, random.Next(5));
        }
    }

    static OracleAction ArmHandler(Random random, int poolSize, bool plain) =>
        (plain ? 0 : random.Next(3)) switch
        {
            0 => new(OracleActionKind.ArmHandler, (int)OracleActionKind.Rank, random.Next(poolSize), random.Next(10)),
            1 => new(OracleActionKind.ArmHandler, (int)OracleActionKind.Insert, random.Next(100), random.Next(poolSize)),
            _ => new(OracleActionKind.ArmHandler, (int)OracleActionKind.Remove, random.Next(100))
        };

    static IEnumerable<OracleAction> TriggerSteps(Random random, OracleShape shape, OracleTrigger trigger, int poolSize, int targets)
    {
        var e = random.Next(poolSize);
        switch (trigger)
        {
            case OracleTrigger.RankChanged:
            case OracleTrigger.ValuedChanged:
            case OracleTrigger.InvokedOperandChanged:
                yield return new(OracleActionKind.Rank, e, random.Next(10), 0, trigger);
                break;
            case OracleTrigger.PivotRankChanged:
                yield return new(OracleActionKind.Rank, 0, random.Next(10), 0, trigger);
                break;
            case OracleTrigger.ThresholdThenGuardFlip:
                yield return new(OracleActionKind.Use, e, 0);
                yield return new(OracleActionKind.Threshold, random.Next(10));
                yield return new(OracleActionKind.Insert, random.Next(100), e);
                yield return new(OracleActionKind.Use, e, 1, 0, trigger);
                break;
            case OracleTrigger.LinkReplaced:
                yield return new(OracleActionKind.Team, e, random.Next(targets), 0, trigger);
                break;
            case OracleTrigger.LinkRankChanged:
                yield return new(OracleActionKind.TargetRank, random.Next(targets), random.Next(10), 0, trigger);
                break;
            case OracleTrigger.GuardIntoDeferred:
                yield return new(OracleActionKind.Rank, e, random.Next(3));
                yield return new(OracleActionKind.TargetRank, random.Next(targets), random.Next(10), 0, trigger);
                break;
            case OracleTrigger.BagChanged:
                yield return random.Next(2) == 0 ? new(OracleActionKind.BagAdd, e, random.Next(5), 0, trigger) : new(OracleActionKind.BagRemove, e, 0, 0, trigger);
                break;
            case OracleTrigger.ThresholdBetweenArrivals:
                yield return new(OracleActionKind.Insert, random.Next(100), e);
                yield return random.Next(4) switch
                {
                    0 => new(OracleActionKind.Threshold, random.Next(10)),
                    1 => new(OracleActionKind.StaticThreshold, random.Next(10)),
                    2 => new(OracleActionKind.TargetWeight, random.Next(targets), random.Next(10)),
                    _ => new(OracleActionKind.Weight, random.Next(poolSize), random.Next(10))
                };
                yield return new(OracleActionKind.Insert, random.Next(100), random.Next(2) == 0 ? e : random.Next(poolSize), 0, trigger);
                yield return new(OracleActionKind.Rank, e, random.Next(10));
                break;
            case OracleTrigger.SecondOccurrenceTakesLink:
                yield return new(OracleActionKind.Insert, random.Next(100), e);
                yield return new(OracleActionKind.Use, e, 1);
                yield return new(OracleActionKind.Insert, random.Next(100), e, 0, trigger);
                yield return new(OracleActionKind.TargetRank, random.Next(targets), random.Next(10));
                break;
            case OracleTrigger.RefusedThenReheard:
                yield return new(OracleActionKind.Insert, random.Next(100), 1);
                yield return new(OracleActionKind.Insert, random.Next(100), 1, 0, trigger);
                yield return new(OracleActionKind.Rank, 1, random.Next(10));
                break;
            case OracleTrigger.ItemsReplaced:
                yield return new(OracleActionKind.ItemsAssign, e, random.Next(targets), 0, trigger);
                break;
            case OracleTrigger.ItemsEntryMoved:
                yield return new(OracleActionKind.ItemsMove, e, random.Next(3), random.Next(3), trigger);
                break;
            case OracleTrigger.RemadeEqual:
                yield return new(OracleActionKind.Score, e, random.Next(10), 1, trigger);
                break;
            case OracleTrigger.RemadeUnequal:
                yield return new(OracleActionKind.Score, e, random.Next(10), 0, trigger);
                break;
            case OracleTrigger.GaugeRaised:
                yield return new(OracleActionKind.Gauge, e, random.Next(5), 0, trigger);
                break;
            case OracleTrigger.SpotReplaced:
                yield return new(OracleActionKind.Spot, e, random.Next(3), random.Next(3), trigger);
                break;
            case OracleTrigger.LetTargetChanged:
                yield return random.Next(2) == 0 ? new(OracleActionKind.Mentor, e, random.Next(targets), 0, trigger) : new(OracleActionKind.TargetRank, random.Next(targets), random.Next(10), 0, trigger);
                break;
            case OracleTrigger.SharedChanged:
                yield return random.Next(2) == 0 ? new(OracleActionKind.Shared, random.Next(targets), 0, 0, trigger) : new(OracleActionKind.TargetRank, random.Next(targets), random.Next(10), 0, trigger);
                break;
            case OracleTrigger.MaybeToggled:
                yield return new(OracleActionKind.Maybe, e, random.Next(2) == 0 ? -1 : random.Next(3), 0, trigger);
                break;
            case OracleTrigger.DeepOperandFlipped:
                yield return new(OracleActionKind.Score, e, random.Next(10), 0, trigger);
                break;
            case OracleTrigger.Drift:
                yield return new(OracleActionKind.Quiet, e, random.Next(5), 0, trigger);
                yield return new(OracleActionKind.Rank, e, random.Next(10));
                break;
            case OracleTrigger.QuietWithPivot:
                yield return new(OracleActionKind.QuietWithPivot, e, random.Next(5), random.Next(10), trigger);
                break;
            case OracleTrigger.FaultEntered:
                yield return new(OracleActionKind.Rank, e, 3, 0, trigger);
                break;
            case OracleTrigger.BasePinMovedBetweenArrivals:
                yield return new(OracleActionKind.Insert, random.Next(100), e);
                yield return new(OracleActionKind.PinFrom, random.Next(4), random.Next(3));
                yield return new(OracleActionKind.Insert, random.Next(100), random.Next(2) == 0 ? e : random.Next(poolSize), 0, trigger);
                yield return new(OracleActionKind.Rank, e, random.Next(10));
                break;
            case OracleTrigger.BranchLetGoAndReentered:
                var through = random.Next(3);
                yield return through switch
                {
                    0 => new(OracleActionKind.Use, e, 0),
                    1 => new(OracleActionKind.Maybe, e, random.Next(3)),
                    _ => new(OracleActionKind.Rank, e, 4 + random.Next(6))
                };
                yield return new(OracleActionKind.PinFrom, random.Next(4), random.Next(3));
                yield return through switch
                {
                    0 => new(OracleActionKind.Use, e, 1, 0, trigger),
                    1 => new(OracleActionKind.Maybe, e, -1, 0, trigger),
                    _ => new(OracleActionKind.Rank, e, 3, 0, trigger)
                };
                break;
            case OracleTrigger.FaultBeforeBasePin:
                yield return new(OracleActionKind.Rank, e, 3);
                yield return new(OracleActionKind.PinFrom, random.Next(4), random.Next(3));
                yield return new(OracleActionKind.Rank, e, 4 + random.Next(6), 0, trigger);
                break;
            case OracleTrigger.MemberReadUnderTwoPinsChanged:
                yield return new(OracleActionKind.TargetRank, 0, random.Next(10), 0, trigger);
                break;
            case OracleTrigger.IndexlessReplaced:
                yield return new(OracleActionKind.Replace, random.Next(100), e, 0, trigger);
                break;
            case OracleTrigger.DisposedMidRun:
                yield return new(OracleActionKind.DisposeMidRun, e, 0, 0, trigger);
                break;
            case OracleTrigger.MovedDuringAFault:
                yield return new(OracleActionKind.Rank, e, 3);
                yield return new(OracleActionKind.Insert, random.Next(100), e);
                yield return random.Next(4) switch
                {
                    0 => new(OracleActionKind.Threshold, random.Next(10)),
                    1 => new(OracleActionKind.StaticThreshold, random.Next(10)),
                    2 => new(OracleActionKind.TargetWeight, random.Next(targets), random.Next(10)),
                    _ => new(OracleActionKind.Weight, e, random.Next(10))
                };
                yield return new(OracleActionKind.Rank, e, 4 + random.Next(6), 0, trigger);
                break;
            default:
                yield return new(OracleActionKind.Limit, random.Next(10), 1);
                yield return new(OracleActionKind.Insert, random.Next(100), e, 0, trigger);
                yield return new(OracleActionKind.Limit, random.Next(10), 0);
                yield return new(OracleActionKind.Rank, e, random.Next(10));
                break;
        }
    }
}

/// <summary>
/// Builds a plan's lambda over its scene: the shape's core, decorated with the graph's node kinds over announced members of the element, as a predicate, a projection or a key
/// </summary>
static class OracleLambdas
{
    static readonly MethodInfo max = typeof(Math).GetMethod(nameof(Math.Max), [typeof(int), typeof(int)])!;
    static readonly MethodInfo sum = typeof(Enumerable).GetMethod(nameof(Enumerable.Sum), [typeof(IEnumerable<int>)])!;
    static readonly Func<int, int> doubledAndOne = value => value * 2 + 1;

    static Expression Member(Expression target, string name) =>
        Expression.PropertyOrField(target, name);

    public static LambdaExpression Build(OraclePlan plan, OracleScene scene)
    {
        var random = new Random(plan.Seed ^ 0x51ab);
        var x = Expression.Parameter(plan.IsBag ? typeof(OracleBag) : typeof(OracleItem), "x");
        var (core, isBoolean) = Core(plan, random, x, scene);
        if (!isBoolean && plan.Shape is not OracleShape.R2 and not OracleShape.Ignored and not OracleShape.BasePins && !plan.IsBag)
            for (var depth = random.Next(3); depth > 0; --depth)
                core = Decorate(random, core, x);
        if (plan.Shape == OracleShape.Ignored && !isBoolean && core.Type == typeof(int) && random.Next(2) == 0)
            core = Expression.Add(Member(x, nameof(OracleItem.Quiet)), core);
        var n = Expression.Constant(random.Next(2, 7));
        Expression body;
        switch (plan.Operator)
        {
            case OracleOperator.Where:
                body = isBoolean ? core : core.Type == typeof(OracleLease) ? Expression.GreaterThan(Member(core, nameof(OracleLease.Value)), n) : Expression.GreaterThan(core, n);
                return Expression.Lambda(typeof(Func<,>).MakeGenericType(x.Type, typeof(bool)), body, x);
            case OracleOperator.OrderBy:
                body = Expression.Convert(isBoolean ? Expression.Condition(core, Expression.Constant(1), Expression.Constant(0)) : core.Type == typeof(OracleLease) ? Member(core, nameof(OracleLease.Value)) : core, typeof(IComparable));
                return Expression.Lambda(typeof(Func<,>).MakeGenericType(x.Type, typeof(IComparable)), body, x);
            default:
                var value = isBoolean ? Expression.Condition(core, Expression.Constant(1), Expression.Constant(0)) : core;
                if (plan.Result == OracleResult.Lease)
                    body = value.Type == typeof(OracleLease) ? value : Expression.New(typeof(OracleLease).GetConstructor([typeof(int)])!, value);
                else
                {
                    if (value.Type == typeof(OracleLease))
                        value = Member(value, nameof(OracleLease.Value));
                    body = plan.Result == OracleResult.Identified ? Expression.Call(typeof(OracleIdentified<int>).GetMethod(nameof(OracleIdentified<int>.Of))!, Expression.Convert(x, typeof(object)), value) : value;
                }
                return Expression.Lambda(typeof(Func<,>).MakeGenericType(x.Type, body.Type), body, x);
        }
    }

    static (Expression Core, bool IsBoolean) Core(OraclePlan plan, Random random, ParameterExpression x, OracleScene scene)
    {
        var holder = Expression.Constant(scene.Holder);
        var rank = Member(x, nameof(OracleItem.Rank));
        Expression Rank(Expression target) =>
            Member(target, nameof(OracleItem.Rank));
        switch (plan.Shape)
        {
            case OracleShape.Pivot:
                return (Expression.Subtract(rank, Rank(Member(holder, nameof(OracleHolder.Pivot)))), false);
            case OracleShape.PivotHeld:
                return (Expression.Subtract(rank, Rank(Expression.Constant(scene.Elements[0], typeof(OracleItem)))), false);
            case OracleShape.Guarded:
                return (Expression.AndAlso(Member(x, nameof(OracleItem.Use)), Expression.GreaterThan(rank, Member(random.Next(2) == 0 ? holder : Expression.Constant(scene.PlainHolder), nameof(OracleHolder.Threshold)))), true);
            case OracleShape.A1:
                return (Rank(Member(x, nameof(OracleItem.Team))), false);
            case OracleShape.A2:
                return (Expression.OrElse(Expression.GreaterThan(rank, Expression.Constant(4)), Expression.GreaterThan(Rank(Member(x, nameof(OracleItem.Team))), Expression.Constant(4))), true);
            case OracleShape.A3:
                return (random.Next(3) switch
                {
                    0 => Member(x, nameof(OracleBag.Count)),
                    1 => Expression.Call(sum, x),
                    _ => Expression.Add(rank, Member(x, nameof(OracleBag.Count)))
                }, false);
            case OracleShape.A4:
                return (Expression.Subtract(rank, random.Next(5) switch
                {
                    0 => Member(holder, nameof(OracleHolder.Threshold)),
                    4 => Member(Expression.Constant(scene.PlainHolder), nameof(OraclePlainHolder.Threshold)),
                    1 => Expression.Field(null, typeof(OracleStatics).GetField(nameof(OracleStatics.Threshold))!),
                    2 => Member(x, nameof(OracleItem.Weight)),
                    _ => Member(Member(x, nameof(OracleItem.Team)), nameof(OracleTarget.Weight))
                }), false);
            case OracleShape.A5:
                return (Expression.Condition(Member(x, nameof(OracleItem.Use)), Rank(Member(x, nameof(OracleItem.Team))), rank), false);
            case OracleShape.R1:
                var items = Member(x, nameof(OracleItem.Items));
                return (Rank(Expression.MakeIndex(items, typeof(OracleCollection<OracleTarget>).GetProperty("Item", [typeof(int)]), [Expression.Constant(random.Next(3))])), false);
            case OracleShape.R2:
                var score = Member(x, nameof(OracleItem.Score));
                var operand = random.Next(2) == 0 ? Expression.Modulo(score, Expression.Constant(3)) : score;
                return (random.Next(5) switch
                {
                    0 => Expression.New(typeof(OracleLease).GetConstructor([typeof(int)])!, operand),
                    1 => Expression.Call(typeof(OracleLease).GetMethod(nameof(OracleLease.Make))!, operand),
                    2 => Member(x, nameof(OracleItem.Leased)),
                    3 => Expression.MakeIndex(x, typeof(OracleItem).GetProperty("Item", [typeof(int)]), [Expression.Constant(random.Next(3))]),
                    _ => Expression.Add(Expression.New(typeof(OracleLease).GetConstructor([typeof(int)])!, operand), rank)
                }, false);
            case OracleShape.R3:
                return (random.Next(2) == 0 ? Member(Member(x, nameof(OracleItem.Gauge)), nameof(OracleGauge.P)) : Expression.Add(Member(Member(x, nameof(OracleItem.Spot)), nameof(OracleSpot.Y)), Member(Member(x, nameof(OracleItem.Spot)), nameof(OracleSpot.X))), false);
            case OracleShape.R4:
                return (Expression.Invoke(Expression.Constant(doubledAndOne), rank), false);
            case OracleShape.R5:
                var a = Expression.Parameter(typeof(OracleTarget), "a");
                var b = Expression.Parameter(typeof(OracleTarget), "b");
                return (random.Next(2) == 0
                    ? Expression.Invoke(Expression.Lambda(Expression.Add(Rank(a), Rank(b)), a, b), Member(x, nameof(OracleItem.Team)), Member(x, nameof(OracleItem.Mentor)))
                    : Expression.Invoke(Expression.Lambda(Expression.Add(Rank(a), Rank(Member(holder, nameof(OracleHolder.Shared)))), a), Member(x, nameof(OracleItem.Team))), false);
            case OracleShape.R6:
                var maybe = Expression.Parameter(typeof(int?), "m");
                return (Expression.Coalesce(Member(x, nameof(OracleItem.Maybe)), Expression.Constant(random.Next(5)), Expression.Lambda(Expression.Multiply(Expression.Convert(maybe, typeof(int)), Expression.Constant(2)), maybe)), false);
            case OracleShape.R7:
                Expression chain = Expression.Equal(rank, Expression.Constant(1000));
                for (var i = 1; i < 66; ++i)
                    chain = Expression.OrElse(chain, i == 65 ? Expression.GreaterThan(Member(x, nameof(OracleItem.Score)), Expression.Constant(4)) : Expression.Equal(rank, Expression.Constant(1000 + i)));
                return (chain, true);
            case OracleShape.Ignored:
                var quiet = Member(x, nameof(OracleItem.Quiet));
                var pivot = Member(holder, nameof(OracleHolder.Pivot));
                return random.Next(3) switch
                {
                    0 => (quiet, false),
                    1 => (Expression.AndAlso(Member(pivot, nameof(OracleItem.Use)), Expression.GreaterThan(quiet, Expression.Constant(1))), true),
                    _ => (Expression.Add(rank, Rank(pivot)), false)
                };
            case OracleShape.BasePins:
                return (BasePins(random, x, scene), false);
            case OracleShape.PastAFault:
                return (Expression.Add(Expression.Divide(Expression.Constant(12), Expression.Subtract(rank, Expression.Constant(3))), random.Next(5) switch
                {
                    0 => Member(holder, nameof(OracleHolder.Threshold)),
                    4 => Member(Expression.Constant(scene.PlainHolder), nameof(OraclePlainHolder.Threshold)),
                    1 => Expression.Field(null, typeof(OracleStatics).GetField(nameof(OracleStatics.Threshold))!),
                    2 => Member(x, nameof(OracleItem.Weight)),
                    _ => Member(Member(x, nameof(OracleItem.Team)), nameof(OracleTarget.Weight))
                }), false);
            case OracleShape.Faulting:
                return random.Next(3) switch
                {
                    0 => (Expression.Divide(Expression.Constant(12), Expression.Subtract(rank, Expression.Constant(3))), false),
                    1 => (Expression.GreaterThan(rank, Expression.Property(null, typeof(OracleStatics).GetProperty(nameof(OracleStatics.Limit))!)), true),
                    _ => (Rank(Member(x, nameof(OracleItem.Mentor))), false)
                };
            default:
                return (rank, false);
        }
    }

    /// <summary>
    /// A sum of the element's rank and one to four terms, each a value nothing announces or a part, read in or out of a branch: a pinned value, a static, a value of a holder announcing nothing, a key the runtime does not compare, a part reached through a pin, a part with no pin, a part reading one member under either of two pins, with, at times, a part with no pin first, which nothing before it can keep from being taken
    /// </summary>
    static Expression BasePins(Random random, ParameterExpression x, OracleScene scene)
    {
        var pins = Expression.Constant(scene.PinHolder);
        var rank = Member(x, nameof(OracleItem.Rank));
        Expression Rank(Expression target) =>
            Member(target, nameof(OracleTarget.Rank));
        Expression Term(int kind) =>
            kind switch
            {
                0 => Expression.Field(pins, nameof(OraclePinHolder.Threshold)),
                1 => Expression.Field(null, typeof(OracleStatics).GetField(nameof(OracleStatics.Threshold))!),
                2 => Expression.Field(Expression.Constant(scene.PlainHolder), nameof(OraclePlainHolder.Threshold)),
                3 => Expression.Property(Expression.Field(pins, nameof(OraclePinHolder.Key)), nameof(OraclePinKey.Value)),
                4 => Rank(Expression.Field(pins, nameof(OraclePinHolder.TargetA))),
                5 => Rank(Expression.Constant(scene.Targets[1])),
                _ => Expression.Add(Rank(Expression.Field(pins, random.Next(2) == 0 ? nameof(OraclePinHolder.TargetA) : nameof(OraclePinHolder.TargetB))), Rank(Expression.Constant(scene.Targets[0])))
            };
        Expression Faulting() =>
            Expression.Divide(Expression.Constant(12), Expression.Subtract(rank, Expression.Constant(3)));
        Expression Wrap(Expression term, int how) =>
            how switch
            {
                0 => term,
                1 => Expression.Condition(Member(x, nameof(OracleItem.Use)), term, Expression.Constant(0)),
                2 => Expression.Coalesce(Member(x, nameof(OracleItem.Maybe)), term),
                3 => Expression.TryCatch(Faulting(), Expression.Catch(typeof(ArithmeticException), term)),
                _ => Expression.Add(Faulting(), term)
            };
        Expression body = random.Next(3) == 0 ? Expression.Add(Term(5), rank) : rank;
        for (var terms = random.Next(1, 5); terms > 0; --terms)
            body = Expression.Add(body, Wrap(Term(random.Next(7)), random.Next(5)));
        return body;
    }

    static Expression Decorate(Random random, Expression core, ParameterExpression x)
    {
        var c = Expression.Constant(random.Next(1, 4));
        switch (random.Next(10))
        {
            case 0:
                return Expression.Add(core, Expression.Multiply(Member(x, nameof(OracleItem.Score)), c));
            case 1:
                return Expression.Condition(Member(x, nameof(OracleItem.Use)), core, Expression.Negate(core));
            case 2:
                return Expression.Call(max, core, c);
            case 3:
                var v = Expression.Parameter(typeof(int), "v");
                return Expression.Invoke(Expression.Lambda(Expression.Subtract(v, Expression.Constant(1)), v), core);
            case 4:
                return Expression.Add(core, Expression.Coalesce(Member(x, nameof(OracleItem.Maybe)), c));
            case 5:
                var tag = Member(x, nameof(OracleItem.Tag));
                return Expression.Add(core, Expression.Condition(Expression.TypeIs(tag, typeof(string)), Member(tag, nameof(string.Length)), Expression.Constant(0)));
            case 6:
                return Expression.Add(core, Expression.ArrayIndex(Expression.NewArrayInit(typeof(int), Member(x, nameof(OracleItem.Score)), c), Expression.Constant(0)));
            case 7:
                return Member(Expression.MemberInit(Expression.New(typeof(OracleBox)), Expression.Bind(typeof(OracleBox).GetProperty(nameof(OracleBox.V))!, core)), nameof(OracleBox.V));
            case 8:
                return Expression.TryCatch(core, Expression.Catch(typeof(ArithmeticException), Expression.Constant(-1)));
            default:
                return Expression.Subtract(core, Expression.Call(Member(x, nameof(OracleItem.Tag)), typeof(string).GetMethod(nameof(string.IndexOf), [typeof(char)])!, Expression.Constant('a')));
        }
    }
}
