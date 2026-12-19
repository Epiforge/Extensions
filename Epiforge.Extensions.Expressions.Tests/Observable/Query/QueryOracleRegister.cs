namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// The expected-red register: each row is a shape where a ruling says a subject is wrong today, and asserts that the oracle fails the named check on that subject and nothing on the other; when the stage which removes the break lands, the row turns
/// </summary>
[TestClass]
public class QueryOracleRegister
{
    static OraclePlan Plan(OracleOperator @operator, OracleShape shape, Func<OracleScene, LambdaExpression> lambda, params OracleAction[] actions) =>
        new(0, @operator, shape, @operator == OracleOperator.Select ? OracleResult.Plain : OracleResult.Element, false, 4, 4, [], actions) { Lambda = lambda };

    static Expression<Func<OracleItem, TResult>> Over<TResult>(Expression<Func<OracleItem, TResult>> lambda) =>
        lambda;

    /// <summary>
    /// O1's lambda as first probed, over a captured local which announces nothing
    /// </summary>
    static Expression<Func<OracleItem, bool>> Guarded(OraclePlainHolder holder) =>
        x => x.Use && x.Rank > holder.Threshold;

    /// <summary>
    /// O2's lambda as first probed, over a captured local which announces nothing
    /// </summary>
    static Expression<Func<OracleItem, bool>> Unguarded(OraclePlainHolder holder) =>
        x => x.Rank > holder.Threshold;

    static void AssertRed(OraclePlan plan, bool observesElementsDirectly, string check)
    {
        var verdict = OracleDriver.Play(plan, observesElementsDirectly);
        Assert.IsTrue(verdict.Failed(check), $"expected {check} on {verdict.Subject}; {verdict}; announced {verdict.Log}");
    }

    static void AssertGreen(OraclePlan plan, bool observesElementsDirectly)
    {
        var verdict = OracleDriver.Play(plan, observesElementsDirectly);
        Assert.IsTrue(verdict.Failures.Count == 0 && verdict.Thrown.All(QueryOracleRows.IsRefusal), $"{verdict}; announced {verdict.Log}");
    }

    /// <summary>
    /// O1: a pinned read behind a guard pins when the guard first lets it run (three readings (a)); both subjects do so whether or not what holds the value announces
    /// </summary>
    static OraclePlan GuardedPinnedRead(bool announcingHolder) =>
        Plan(OracleOperator.Where, OracleShape.Guarded, scene => announcingHolder ? Over(x => x.Use && x.Rank > scene.Holder.Threshold) : Guarded(scene.PlainHolder),
            new(OracleActionKind.Rank, 0, 7),
            new(OracleActionKind.Use, 0, 0),
            new(OracleActionKind.Insert, 1, 0),
            new(OracleActionKind.Threshold, 10),
            new(OracleActionKind.Use, 0, 1)) with
        {
            Source = [3],
            Setup = Anchored
        };

    /// <summary>
    /// An element present when the query is built, read through every guard, with what the lambdas capture nothing announces at 5
    /// </summary>
    static void Anchored(OracleScene scene)
    {
        var anchor = (OracleItem)scene.Elements[3];
        anchor.Rank = 100;
        anchor.Use = true;
        scene.Holder.Threshold = 5;
        scene.PlainHolder.Threshold = 5;
    }

    [TestMethod]
    public void O1AGuardedPinnedReadIsPinnedAtItsFirstReachByTheOrdinarySubject() =>
        AssertGreen(GuardedPinnedRead(false), false);

    [TestMethod]
    public void O1AGuardedPinnedReadIsPinnedWhenFirstReadByTheDirectSubject() =>
        AssertGreen(GuardedPinnedRead(false), true);

    [TestMethod]
    public void O1AGuardedPinnedReadOfAnAnnouncingHolderIsPinnedAtItsFirstReachByTheOrdinarySubject() =>
        AssertGreen(GuardedPinnedRead(true), false);

    [TestMethod]
    public void O1AGuardedPinnedReadOfAnAnnouncingHolderIsPinnedWhenFirstReadByTheDirectSubject() =>
        AssertGreen(GuardedPinnedRead(true), true);

    /// <summary>
    /// O2: occurrences of one element share one evaluation and one set of pins (the unit ruling); a second occurrence arriving after the captured value moved is evaluated apart; removed by S2
    /// </summary>
    static OraclePlan SecondOccurrenceAfterAMove() =>
        Plan(OracleOperator.Where, OracleShape.A4, scene => Unguarded(scene.PlainHolder),
            new(OracleActionKind.Rank, 0, 7),
            new(OracleActionKind.Insert, 1, 0),
            new(OracleActionKind.Threshold, 10),
            new(OracleActionKind.Insert, 2, 0),
            new(OracleActionKind.Rank, 0, 8)) with
        {
            Source = [3],
            Setup = Anchored
        };

    /// <summary>
    /// The ordinary subject holds what it is owed: its divergence was removed when every occurrence of an element came to share one observation of it, and so its pins
    /// </summary>
    [TestMethod]
    public void O2ASecondOccurrenceAfterAMoveIsEvaluatedApartByTheOrdinarySubject() =>
        AssertGreen(SecondOccurrenceAfterAMove(), false);

    /// <summary>
    /// The direct subject holds what it is owed: its divergence was removed when the lambda was admitted to direct element observation
    /// </summary>
    [TestMethod]
    public void O2ASecondOccurrenceAfterAMoveIsEvaluatedApartByTheDirectSubject() =>
        AssertGreen(SecondOccurrenceAfterAMove(), true);

    /// <summary>
    /// P3: a unit reading a shared part of an element in the source is announced in and out when that element's member changes (three readings (b)); the direct subject reads the shared part before it has heard; removed by S2
    /// </summary>
    static OraclePlan HeldPivot() =>
        Plan(OracleOperator.Where, OracleShape.PivotHeld, scene => Over(x => x.Rank > ((OracleItem)scene.Elements[0]).Rank),
            new(OracleActionKind.Rank, 0, 5),
            new(OracleActionKind.Insert, 0, 0),
            new(OracleActionKind.Rank, 0, 7));

    [TestMethod]
    public void P3AHeldPivotIsAnnouncedInAndOutByTheDirectSubject() =>
        AssertRed(HeldPivot(), true, "glitch: no source state");

    [TestMethod]
    public void P3AHeldPivotIsNotAnnouncedByTheOrdinarySubject() =>
        AssertGreen(HeldPivot(), false);

    /// <summary>
    /// B2: the chained form of P3, through a captured holder; removed by S2
    /// </summary>
    static OraclePlan ChainedPivot() =>
        Plan(OracleOperator.Where, OracleShape.Pivot, scene => Over(x => x.Rank > scene.Holder.Pivot!.Rank),
            new(OracleActionKind.Pivot, 0),
            new(OracleActionKind.Rank, 0, 5),
            new(OracleActionKind.Insert, 0, 0),
            new(OracleActionKind.Rank, 0, 7));

    [TestMethod]
    public void B2AChainedPivotIsAnnouncedInAndOutByTheDirectSubject() =>
        AssertRed(ChainedPivot(), true, "glitch: no source state");

    [TestMethod]
    public void B2AChainedPivotIsNotAnnouncedByTheOrdinarySubject() =>
        AssertGreen(ChainedPivot(), false);

    /// <summary>
    /// D03: a getter which changes another element as the query first reads an arriving element leaves the query holding that change at the arrival's announcement, ahead of what it has announced (study 3.2, point 2); removed by S2
    /// </summary>
    static OraclePlan StateAheadOfAnnouncement() =>
        Plan(OracleOperator.Select, OracleShape.Plain, scene => Over(x => x.Rank),
            new(OracleActionKind.Rank, 0, 1),
            new(OracleActionKind.Rank, 1, 2),
            new(OracleActionKind.Insert, 0, 0),
            new(OracleActionKind.Insert, 1, 1),
            new(OracleActionKind.ArmGetter, 2, (int)OracleActionKind.Rank, 0 * 16 + 9),
            new(OracleActionKind.AddRange, 0, 2, 1));

    [TestMethod]
    public void D03AStateAheadOfAnnouncementByTheOrdinarySubject() =>
        AssertGreen(StateAheadOfAnnouncement(), false);

    [TestMethod]
    public void D03AGetterChangingAnotherElementIsHeldBackByTheDirectSubject() =>
        AssertGreen(StateAheadOfAnnouncement(), true);

    /// <summary>
    /// D03, as the direct subject shows it: both occurrences of an element which began to follow a link after refusing the handler added at its first arrival, leave the query before the first leaving is announced; removed by S2
    /// </summary>
    static OraclePlan OccurrencesLeavingTogether(OracleShape shape) =>
        Plan(OracleOperator.Where, shape, scene => Over(x => (x.Use ? x.Team!.Rank : x.Rank) > 4),
            new(OracleActionKind.Team, 1, 1),
            new(OracleActionKind.TargetRank, 1, 9),
            new(OracleActionKind.Rank, 1, 7),
            new(OracleActionKind.Use, 1, 0),
            new(OracleActionKind.Insert, 0, 1),
            new(OracleActionKind.Use, 1, 1),
            new(OracleActionKind.Insert, 0, 1),
            new(OracleActionKind.TargetRank, 1, 1));

    [TestMethod]
    public void D03OccurrencesLeaveOneAnnouncementAtATimeByTheDirectSubject()
    {
        using var reported = QueryOracleRows.ExpectRefusals();
        AssertGreen(OccurrencesLeavingTogether(OracleShape.A5), true);
    }

    [TestMethod]
    public void D03OccurrencesLeavingTogetherByTheOrdinarySubject()
    {
        using var reported = QueryOracleRows.ExpectRefusals();
        AssertGreen(OccurrencesLeavingTogether(OracleShape.A5), false);
    }

    /// <summary>
    /// Value-equal instances are two units, each owed the result of its own state (a unit is an instance)
    /// </summary>
    static OraclePlan ValueEqualInstances() =>
        Plan(OracleOperator.Where, OracleShape.Valued, scene => Over(x => x.Rank > 4),
            new(OracleActionKind.Rank, 0, 7),
            new(OracleActionKind.Rank, 1, 1),
            new(OracleActionKind.Insert, 0, 0),
            new(OracleActionKind.Insert, 1, 1),
            new(OracleActionKind.Rank, 1, 8),
            new(OracleActionKind.Rank, 0, 2),
            new(OracleActionKind.Remove, 0),
            new(OracleActionKind.Rank, 1, 3));

    [TestMethod]
    public void ValueEqualInstancesAreEachOwedTheirOwnResultByTheOrdinarySubject() =>
        AssertGreen(ValueEqualInstances(), false);

    [TestMethod]
    public void ValueEqualInstancesAreEachOwedTheirOwnResultByTheDirectSubject() =>
        AssertGreen(ValueEqualInstances(), true);

    /// <summary>
    /// An ordering answers a source's replacement of an element by itself with a Remove and an Add, announcing a state with the element absent, which no source state had (three readings (b)); S2's row r3-93, seen red on both subjects at 5b1da1a; removed by S2
    /// </summary>
    static OraclePlan OrderingReplacedByItself() =>
        Plan(OracleOperator.OrderBy, OracleShape.Plain, scene => Over(x => (IComparable)x.Rank),
            new(OracleActionKind.Rank, 0, 3),
            new(OracleActionKind.Rank, 1, 5),
            new(OracleActionKind.Insert, 0, 0),
            new(OracleActionKind.Insert, 1, 1),
            new(OracleActionKind.ReplaceSame, 1));

    [TestMethod]
    public void AnOrderingReplacedByItselfIsNotAnnouncedOutAndInByTheOrdinarySubject() =>
        AssertGreen(OrderingReplacedByItself(), false);

    [TestMethod]
    public void AnOrderingReplacedByItselfIsNotAnnouncedOutAndInByTheDirectSubject() =>
        AssertGreen(OrderingReplacedByItself(), true);

    /// <summary>
    /// A replacement of an element by itself with no other occurrence keeps its pins, since it never left; it is evaluated again, not pinned again; the ordinary subject builds the replacement's observation afresh and so reads the moved value as it now is, which is as right, since nothing announced the move and the query sees only what it is given
    /// </summary>
    static OraclePlan ReplacedByItselfAfterAMove() =>
        Plan(OracleOperator.Select, OracleShape.A4, scene => Over(x => x.Rank - scene.Holder.Threshold),
            new(OracleActionKind.Rank, 0, 7),
            new(OracleActionKind.Threshold, 5),
            new(OracleActionKind.Insert, 0, 0),
            new(OracleActionKind.Threshold, 10),
            new(OracleActionKind.ReplaceSame, 0));

    [TestMethod]
    public void AnElementReplacedByItselfIsPinnedAgainByTheOrdinarySubject() =>
        AssertGreen(ReplacedByItselfAfterAMove(), false);

    [TestMethod]
    public void AnElementReplacedByItselfKeepsItsPinsOnTheDirectSubject() =>
        AssertGreen(ReplacedByItselfAfterAMove(), true);

    /// <summary>
    /// An ignored member is read at each evaluation (9 December), so an evaluation the contract requires reads the value it has come to hold; the ordinary subject keeps what it read first; removed by S6
    /// </summary>
    static OraclePlan IgnoredMemberAtARequiredEvaluation() =>
        Plan(OracleOperator.Select, OracleShape.Ignored, scene => Over(x => x.Quiet + x.Rank),
            new(OracleActionKind.Quiet, 0, 1),
            new(OracleActionKind.Rank, 0, 2),
            new(OracleActionKind.Insert, 0, 0),
            new(OracleActionKind.Quiet, 0, 4),
            new(OracleActionKind.Rank, 0, 3));

    [TestMethod]
    public void AnIgnoredMemberIsKeptAcrossARequiredEvaluationByTheOrdinarySubject() =>
        AssertRed(IgnoredMemberAtARequiredEvaluation(), false, "rest: state");

    [TestMethod]
    public void AnIgnoredMemberIsReadAgainAtARequiredEvaluationByTheDirectSubject() =>
        AssertGreen(IgnoredMemberAtARequiredEvaluation(), true);

    /// <summary>
    /// A static property nothing announces is pinned by each unit when it first reads it, a fault included (2(b), and 6f), so an element arriving once the property throws is faulted; the direct subject does not fault it and the ordinary one throws out of the source's change (ruling (c)), both removed by S2
    /// </summary>
    static OraclePlan ArrivalAfterAStaticBeganToThrow() =>
        Plan(OracleOperator.Where, OracleShape.Faulting, scene => Over(x => x.Rank > OracleStatics.Limit),
            new(OracleActionKind.Limit, 5, 0),
            new(OracleActionKind.Rank, 0, 7),
            new(OracleActionKind.Rank, 1, 7),
            new(OracleActionKind.Insert, 0, 0),
            new(OracleActionKind.Limit, 5, 1),
            new(OracleActionKind.Insert, 1, 1));

    [TestMethod]
    public void AnArrivalAfterAStaticBeganToThrowIsFaultedByTheOrdinarySubject() =>
        AssertGreen(ArrivalAfterAStaticBeganToThrow(), false);

    [TestMethod]
    public void AnArrivalAfterAStaticBeganToThrowIsFaultedByTheDirectSubject() =>
        AssertGreen(ArrivalAfterAStaticBeganToThrow(), true);

    /// <summary>
    /// A fault is counted for each occurrence in every operator (6c); an ordering counts a faulting element once however many times it occurs; removed by S4
    /// </summary>
    static OraclePlan OrderingFaultingTwice() =>
        Plan(OracleOperator.OrderBy, OracleShape.Faulting, scene => Over(x => (IComparable)(12 / (x.Rank - 3))),
            new(OracleActionKind.Rank, 0, 3),
            new(OracleActionKind.Insert, 0, 0),
            new(OracleActionKind.Insert, 0, 0));

    [TestMethod]
    public void AnOrderingCountsAFaultForEachOfTwoOccurrencesOnTheOrdinarySubject() =>
        AssertGreen(OrderingFaultingTwice(), false);

    [TestMethod]
    public void AnOrderingCountsAFaultForEachOfTwoOccurrencesOnTheDirectSubject() =>
        AssertGreen(OrderingFaultingTwice(), true);

    /// <summary>
    /// O2 through an ignored member: a second occurrence arriving after the member moved unheard is evaluated apart, where the occurrences of one element share one evaluation (the unit ruling); removed by S2
    /// </summary>
    static OraclePlan SecondOccurrenceAfterADrift() =>
        Plan(OracleOperator.Select, OracleShape.Ignored, scene => Over(x => x.Quiet),
            new(OracleActionKind.Quiet, 0, 1),
            new(OracleActionKind.Insert, 0, 0),
            new(OracleActionKind.Quiet, 0, 4),
            new(OracleActionKind.Insert, 1, 0));

    /// <summary>
    /// The ordinary subject holds what it is owed: its divergence was removed when every occurrence of an element came to share one observation of it, and so one evaluation
    /// </summary>
    [TestMethod]
    public void O2ASecondOccurrenceAfterADriftIsEvaluatedApartByTheOrdinarySubject() =>
        AssertGreen(SecondOccurrenceAfterADrift(), false);

    /// <summary>
    /// The direct subject, which observes an element apart for a lambda reading a member nothing is heard to change, holds what it is owed: its divergence was removed when every occurrence of an element came to share one observation of it, and so one evaluation
    /// </summary>
    [TestMethod]
    public void O2ASecondOccurrenceAfterADriftIsEvaluatedApartByTheDirectSubject() =>
        AssertGreen(SecondOccurrenceAfterADrift(), true);

    /// <summary>
    /// A projection answers a source's replacement of an element by itself with its result made again, equal, and published as a new instance, where an equal result is not announced and the old instance stays (3.4, 6e(i) as reversed); removed by S2
    /// </summary>
    static OraclePlan ProjectionReplacedByItself() =>
        Plan(OracleOperator.Select, OracleShape.Plain, scene => Over(x => OracleIdentified<int>.Of(x, x.Rank)),
            new(OracleActionKind.Rank, 0, 3),
            new(OracleActionKind.Insert, 0, 0),
            new(OracleActionKind.ReplaceSame, 0)) with
        {
            Result = OracleResult.Identified
        };

    [TestMethod]
    public void AProjectionReplacedByItselfPublishesANewEqualResultOnTheOrdinarySubject() =>
        AssertRed(ProjectionReplacedByItself(), false, "announcement: nothing changed");

    [TestMethod]
    public void AProjectionReplacedByItselfAnnouncesNothingOnTheDirectSubject() =>
        AssertGreen(ProjectionReplacedByItself(), true);

    /// <summary>
    /// An element refusing the handler its arrival adds has the refusal thrown out of the source's change, where housekeeping consumer code during a propagation is caught, the propagation finished, and the exception raised with Handled (ruling (c), item 5); removed by S2, whose dispatch catches and reports it
    /// </summary>
    static OraclePlan RefusedAtArrival() =>
        Plan(OracleOperator.Where, OracleShape.A5, scene => Over(x => x.Rank > 4),
            new(OracleActionKind.Rank, 1, 7),
            new(OracleActionKind.Insert, 0, 1));

    [TestMethod]
    public void ARefusalIsThrownOutOfTheSourcesChangeOnTheOrdinarySubject() =>
        AssertRefusalReported(false);

    [TestMethod]
    public void ARefusalIsThrownOutOfTheSourcesChangeOnTheDirectSubject() =>
        AssertRefusalReported(true);

    /// <summary>
    /// Plays an element refusing its handler as it arrives, and asserts that the refusal was reported, as what an event accessor threw, with the refusing element as its subject, and not thrown out of the source's change
    /// </summary>
    static void AssertRefusalReported(bool observesElementsDirectly)
    {
        using var reported = QueryOracleRows.ExpectRefusals();
        var played = OracleDriver.Play(RefusedAtArrival(), observesElementsDirectly);
        var refusals = reported.Reports.Select(report => report.Subject).OfType<OracleRefusing>().Distinct().SelectMany(refusing => refusing.Refusals).ToList();
        Assert.AreNotEqual(0, refusals.Count, "no element refused a handler, so this row does not try what it is for");
        Assert.AreEqual(0, played.Thrown.Count, $"the source's change threw {string.Join("; ", played.Thrown)}");
        CollectionAssert.AreEquivalent(refusals, reported.Reports.Select(report => report.Exception).ToList(), "the refusals were not each reported once, as what an event accessor threw, with the refusing element as the subject");
    }

    /// <summary>
    /// An ordering observing its elements itself, built over two occurrences of an element which refuses its first handler, does not ask the element again for the second, so that it follows neither, where an occurrence arriving has the handler tried again (S2-Q3, and S2's 13.3(d)), as a filter and a projection do; removed by S3, which reworks the ordering
    /// </summary>
    static OraclePlan RefusedAsAnOrderingIsBuilt() =>
        Plan(OracleOperator.OrderBy, OracleShape.A5, scene => Over<IComparable>(x => x.Rank),
            new(OracleActionKind.Rank, 1, 9),
            new(OracleActionKind.Rank, 1, 0)) with
        {
            Setup = Ranked,
            Source = [1, 2, 1]
        };

    [TestMethod]
    public void AnOrderingBuiltOverTwoOccurrencesOfARefusingElementAsksItOnceOnTheDirectSubject()
    {
        using var reported = QueryOracleRows.ExpectRefusals();
        AssertRed(RefusedAsAnOrderingIsBuilt(), true, "rest: state");
    }

    [TestMethod]
    public void AnOrderingBuiltOverTwoOccurrencesOfARefusingElementFollowsBothOnTheOrdinarySubject()
    {
        using var reported = QueryOracleRows.ExpectRefusals();
        AssertGreen(RefusedAsAnOrderingIsBuilt(), false);
    }

    /// <summary>
    /// A projection replacing one element by another value-equal one announces a result equal to the one it held, where a computed result is compared by trusted equality and an equal result is not announced (6e(i), 3.4); S2's row r3-94, seen red on both subjects at 5b1da1a; removed by S2
    /// </summary>
    static OraclePlan ValueEqualElementReplaced() =>
        Plan(OracleOperator.Select, OracleShape.Valued, scene => Over(x => OracleIdentified<int>.Of(x, x.Rank)),
            new(OracleActionKind.Rank, 0, 5),
            new(OracleActionKind.Rank, 1, 5),
            new(OracleActionKind.Insert, 0, 0),
            new(OracleActionKind.Replace, 0, 1)) with
        {
            Result = OracleResult.Identified
        };

    [TestMethod]
    public void AnEqualResultForAValueEqualElementIsAnnouncedByTheOrdinarySubject() =>
        AssertRed(ValueEqualElementReplaced(), false, "announcement: nothing changed");

    [TestMethod]
    public void AnEqualResultForAValueEqualElementIsNotAnnouncedByTheDirectSubject() =>
        AssertGreen(ValueEqualElementReplaced(), true);

    /// <summary>
    /// Two filters over one source, where a handler of the first inserts as the first announces an insertion: the second hears the nested insertion before the one that provoked it and places both against what it holds, so it rests in an order the source never had, and every announcement it made replays to that order, so only its state at rest against the source shows it; S2's row r3-102; removed by S2
    /// </summary>
    static OraclePlan InsertionNestedInASibling(bool unguarded) =>
        Plan(OracleOperator.Where, OracleShape.Plain, scene => Over(x => x.Rank >= 0),
            new(OracleActionKind.ArmHandler, (int)OracleActionKind.Insert, 1, 3),
            new(OracleActionKind.Insert, 0, 2)) with
        {
            Source = [0, 1],
            Setup = Ranked,
            Sibling = scene => Over(x => x.Rank > 0),
            Unguarded = unguarded,
            ConsumerOnSource = unguarded
        };

    /// <summary>
    /// Every element of the pool admitted by both of a sibling's and a query's filters
    /// </summary>
    internal static void Ranked(OracleScene scene)
    {
        for (var i = 0; i < scene.Elements.Length; ++i)
            ((OracleItem)scene.Elements[i]).Rank = i + 1;
    }

    [TestMethod]
    public void AnInsertionNestedInASiblingIsPlacedOutOfOrderOverAGuardedSourceByTheOrdinarySubject() =>
        AssertRed(InsertionNestedInASibling(false), false, "rest: state");

    [TestMethod]
    public void AnInsertionNestedInASiblingIsPlacedOutOfOrderOverAGuardedSourceByTheDirectSubject() =>
        AssertGreen(InsertionNestedInASibling(false), true);

    [TestMethod]
    public void AnInsertionNestedInASiblingIsPlacedOutOfOrderOverAnUnguardedSourceByTheOrdinarySubject() =>
        AssertRed(InsertionNestedInASibling(true), false, "rest: state");

    [TestMethod]
    public void AnInsertionNestedInASiblingIsPlacedOutOfOrderOverAnUnguardedSourceByTheDirectSubject() =>
        AssertGreen(InsertionNestedInASibling(true), true);

    /// <summary>
    /// A source which keeps its contract may announce an addition or a removal with no index, through the event's constructors taking none; a query holding positions passes over such a change and rests out of step with its source, announcing nothing, where the change does not fit and is taken as a Reset of a copy of the source; S2's row from the round 3c adversary (13.1); removed by S2
    /// </summary>
    static OraclePlan IndexlessChanges(OracleOperator @operator) =>
        Plan(@operator, OracleShape.Plain, scene => @operator == OracleOperator.Where ? Over(x => x.Rank >= 0) : Over(x => x.Rank),
            new(OracleActionKind.Remove, 1),
            new(OracleActionKind.Insert, 2, 3)) with
        {
            Source = [0, 1, 2],
            Setup = Ranked,
            Indexless = true
        };

    /// <summary>
    /// A source which keeps its contract may announce a replacement with no index, through the event's constructor taking none; a query answers it as it does an addition or a removal with no index, taking a copy of the source and announcing a Reset (S2-QR)
    /// </summary>
    static OraclePlan IndexlessReplacement(OracleOperator @operator) =>
        Plan(@operator, OracleShape.Plain, scene => @operator == OracleOperator.Where ? Over(x => x.Rank >= 0) : Over(x => x.Rank),
            new OracleAction(OracleActionKind.Replace, 1, 3)) with
        {
            Source = [0, 1, 2],
            Setup = Ranked,
            Indexless = true
        };

    [TestMethod]
    [DataRow(OracleOperator.Where)]
    [DataRow(OracleOperator.Select)]
    public void AReplacementWithNoIndexIsTakenAsAResetByTheDirectSubject(OracleOperator @operator) =>
        AssertGreen(IndexlessReplacement(@operator), true);

    [TestMethod]
    [DataRow(OracleOperator.Where)]
    [DataRow(OracleOperator.Select)]
    public void AReplacementWithNoIndexIsPassedOverByTheOrdinarySubject(OracleOperator @operator) =>
        AssertGreen(IndexlessReplacement(@operator), false);

    /// <summary>
    /// A source which keeps its contract may announce a move with no old index, through the event's constructor taking one of -1; a query answers it as it does a replacement with no index, taking a copy of the source and announcing a Reset
    /// </summary>
    static OraclePlan IndexlessMove(OracleOperator @operator) =>
        Plan(@operator, OracleShape.Plain, scene => @operator == OracleOperator.Where ? Over(x => x.Rank >= 0) : Over(x => x.Rank),
            new OracleAction(OracleActionKind.Move, 0, 2)) with
        {
            Source = [0, 1, 2],
            Setup = Ranked,
            IndexlessMoves = true
        };

    [TestMethod]
    [DataRow(OracleOperator.Where)]
    [DataRow(OracleOperator.Select)]
    public void AMoveWithNoOldIndexIsTakenAsAResetByTheDirectSubject(OracleOperator @operator) =>
        AssertGreen(IndexlessMove(@operator), true);

    [TestMethod]
    public void AFilterPassesOverChangesWithNoIndexOnTheOrdinarySubject() =>
        AssertGreen(IndexlessChanges(OracleOperator.Where), false);

    [TestMethod]
    public void AFilterPassesOverChangesWithNoIndexOnTheDirectSubject() =>
        AssertGreen(IndexlessChanges(OracleOperator.Where), true);

    [TestMethod]
    public void AProjectionPassesOverChangesWithNoIndexOnTheOrdinarySubject() =>
        AssertGreen(IndexlessChanges(OracleOperator.Select), false);

    [TestMethod]
    public void AProjectionPassesOverChangesWithNoIndexOnTheDirectSubject() =>
        AssertGreen(IndexlessChanges(OracleOperator.Select), true);

    [TestMethod]
    [DataRow(OracleOperator.Where, false)]
    [DataRow(OracleOperator.Where, true)]
    [DataRow(OracleOperator.Select, false)]
    [DataRow(OracleOperator.Select, true)]
    public void TheSameChangesWithIndicesAreFollowed(OracleOperator @operator, bool observesElementsDirectly) =>
        AssertGreen(IndexlessChanges(@operator) with { Indexless = false }, observesElementsDirectly);

    /// <summary>
    /// A change announced with an empty or null name means every member changed; a part reading a sender's indexer passes over it, since the registry's indexer attachment takes only its own name and the indexer's (DirectSubscriptionRegistry.cs:139), so the result stays as it was at rest; the registry's, outside S2's design (round 3c adversary, 13.3, fix 2); removed by S1
    /// </summary>
    static OraclePlan UnnamedIndexerChange(string? name) =>
        Plan(OracleOperator.Select, OracleShape.Plain, scene => Over(x => x[1].Value),
            new OracleAction(OracleActionKind.ScoreUnnamed, 0, 7, name is null ? 1 : 0)) with
        {
            Source = [0],
            Setup = scene => ((OracleItem)scene.Elements[0]).Score = 2
        };

    [TestMethod]
    [DataRow("")]
    [DataRow(null)]
    public void AnIndexerReadHeedsAChangeWithNoNameOnTheOrdinarySubject(string? name) =>
        AssertGreen(UnnamedIndexerChange(name), false);

    [TestMethod]
    [DataRow("")]
    [DataRow(null)]
    public void AnIndexerReadHeedsAChangeWithNoNameOnTheDirectSubject(string? name) =>
        AssertGreen(UnnamedIndexerChange(name), true);

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void TheSameChangeAnnouncedByNameIsHeard(bool observesElementsDirectly) =>
        AssertGreen(UnnamedIndexerChange(null) with { Actions = [new(OracleActionKind.Score, 0, 7)] }, observesElementsDirectly);

    /// <summary>
    /// What is wrong with one copy of a query over a source of distinct elements, made into an array with room for every element, if anything: anything thrown, since the array always has room, or what was copied not being one state the query could hold (an element after a place left empty, an element twice, for a filter elements out of the source's order, and for an ordering of the whole source anything but every element)
    /// </summary>
    static string? CopyWrong(ICollection query, List<OracleItem> items, bool typed, bool ordering)
    {
        Array array = typed ? new OracleItem?[items.Count + 1] : new object?[items.Count + 1];
        try
        {
            query.CopyTo(array, 0);
        }
        catch (Exception ex)
        {
            return $"threw {ex.GetType().Name}: {ex.Message}";
        }
        var copied = array.Cast<object?>().TakeWhile(item => item is not null).Cast<OracleItem>().ToList();
        if (array.Cast<object?>().Skip(copied.Count).Any(item => item is not null))
            return $"left a place empty before an element: [{string.Join(",", array.Cast<object?>())}]";
        if (copied.Distinct().Count() != copied.Count)
            return $"copied an element twice: [{string.Join(",", copied)}]";
        if (ordering)
            return copied.Count == items.Count ? null : $"copied {copied.Count} of the {items.Count} elements: [{string.Join(",", copied)}]";
        var places = copied.Select(item => items.IndexOf(item)).ToList();
        return places.SequenceEqual(places.OrderBy(place => place)) ? null : $"copied elements out of the source's order: [{string.Join(",", copied)}]";
    }

    /// <summary>
    /// Copies a filter of a source of distinct elements, or an ordering of it, again and again, while two writers change the elements' ranks where any are made to, yielding the first copy that was wrong
    /// </summary>
    static string? CopyWhileWriting(bool observesElementsDirectly, bool typed, bool writing, bool ordering)
    {
        var items = Enumerable.Range(0, 32).Select(i => new OracleItem($"e{i}") { Rank = i % 4 }).ToList();
        var source = new OracleCollection<OracleItem>(items);
        var observer = OracleObservers.Create(observesElementsDirectly);
        using var sourceQuery = observer.ObserveReadOnlyList((IReadOnlyList<OracleItem>)source);
        using var query = ordering ? sourceQuery.ObserveOrderBy(x => (IComparable)x.Rank) : sourceQuery.ObserveWhere(x => x.Rank > 1);
        var stop = 0;
        var writers = Enumerable.Range(0, writing ? 2 : 0).Select(w => new Thread(() =>
        {
            var random = new Random(w);
            while (Volatile.Read(ref stop) == 0)
                items[random.Next(items.Count)].Rank = random.Next(4);
        })
        {
            IsBackground = true
        }).ToList();
        foreach (var writer in writers)
            writer.Start();
        try
        {
            for (var copy = 0; copy < 200000; ++copy)
                if (CopyWrong((ICollection)query, items, typed, ordering) is { } wrong)
                    return $"copy {copy} {wrong}";
            return null;
        }
        finally
        {
            Volatile.Write(ref stop, 1);
            foreach (var writer in writers)
                writer.Join();
        }
    }

    /// <summary>
    /// One call of CopyTo while other threads change what a query holds copies one state the query held, or fails as Array.SetValue would where the array is too small; an ordering reads its count and then each place by its indexer under separate holds, so a copy made while a writer moves its elements tears; removed by S1
    /// </summary>
    [TestMethod]
    [Timeout(300000)]
    [DataRow(false, true)]
    [DataRow(false, false)]
    [DataRow(true, true)]
    [DataRow(true, false)]
    public void ACopyOfAnOrderingMadeWhileWritersMoveItsElementsTears(bool observesElementsDirectly, bool typed) =>
        Assert.IsNotNull(CopyWhileWriting(observesElementsDirectly, typed, true, true));

    /// <summary>
    /// A filter copies the elements it keeps for reading them in order under one hold, so one call of CopyTo copies one state it held however writers change it
    /// </summary>
    [TestMethod]
    [Timeout(300000)]
    [DataRow(false, true)]
    [DataRow(false, false)]
    [DataRow(true, true)]
    [DataRow(true, false)]
    public void ACopyOfAFilterMadeWhileWritersChangeItIsWhole(bool observesElementsDirectly, bool typed) =>
        Assert.IsNull(CopyWhileWriting(observesElementsDirectly, typed, true, false));

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ACopyMadeWhileNothingWritesIsWhole(bool observesElementsDirectly)
    {
        foreach (var typed in new[] { true, false })
            foreach (var ordering in new[] { true, false })
                Assert.IsNull(CopyWhileWriting(observesElementsDirectly, typed, false, ordering));
    }

    /// <summary>
    /// An observation of a lambda of two parameters, begun on one thread as another changes the element it reads, holds what the element holds once nothing changes, under the direct option as under the graph's; it once could rest at the value it began with, which path (2)'s fence removed
    /// </summary>
    /// <remarks>
    /// The race this row once caught was seen about three times in 3.4 million rounds, so a minute of rounds cannot tell a fix from luck; the proof that it is closed is <see cref="FirstListeningOnTheConsumersEvent.AnObservationFirstListeningToAnObjectAsAnotherThreadChangesItIsNotStaleAtRest"/>, red before the fence and green since, and this row is kept as a check that nothing rests stale
    /// </remarks>
    [TestMethod]
    [Timeout(300000)]
    public void ATwoParameterObservationBegunAsAnotherThreadChangesItsElementHoldsWhatTheElementHoldsUnderTheDirectOption()
    {
        var (stale, rounds, thrown) = ChangesFromSeveralThreads.BeginObservationsAsAnotherThreadChanges(true, true, TimeSpan.FromSeconds(60));
        Assert.IsNull(thrown, "the thread changing the element threw");
        Assert.AreEqual(0, stale, $"an observation rested stale at round {rounds}");
    }

    [TestMethod]
    [Timeout(300000)]
    public void ATwoParameterObservationBegunAsAnotherThreadChangesItsElementHoldsWhatTheElementHoldsUnderTheGraphsOption()
    {
        var (stale, rounds, thrown) = ChangesFromSeveralThreads.BeginObservationsAsAnotherThreadChanges(false, true, TimeSpan.FromSeconds(10));
        Assert.IsNull(thrown, "the thread changing the element threw");
        Assert.AreEqual(0, stale, $"an observation rested stale at round {rounds}");
    }

    [TestMethod]
    public void AShrunkPlayKeepsFailingTheSameCheckOnTheSameSubject()
    {
        var plan = HeldPivot();
        OracleAction[] noise = [new(OracleActionKind.Tag, 2, 1), new(OracleActionKind.Score, 3, 4), new(OracleActionKind.Rank, 3, 1)];
        var noisy = plan with { Actions = [noise[0], .. plan.Actions.Take(2), noise[1], .. plan.Actions.Skip(2), noise[2]] };
        var shrunk = OracleSoak.Shrink(noisy, noisy.Actions, true, "glitch: no source state");
        Assert.IsFalse(shrunk.Any(noise.Contains), string.Join("; ", shrunk));
        Assert.IsTrue(OracleDriver.Play(noisy, shrunk, true).Failed("glitch: no source state"));
        Assert.IsFalse(OracleDriver.Play(noisy, shrunk, false).Failed("glitch: no source state"));
    }

    /// <summary>
    /// Base pins seeds past the arbiter's on which the subject observing each element glitches, while the one observing its elements itself agrees with the model at every step; ordinary path only, removed by S6, so that the corpus records none of their steps
    /// </summary>
    [TestMethod]
    [DataRow(111)]
    [DataRow(131)]
    [DataRow(206)]
    [DataRow(296)]
    [DataRow(409)]
    [DataRow(429)]
    [DataRow(569)]
    [DataRow(670)]
    [DataRow(898)]
    public void ABasePinsSeedPastTheArbitersGlitchesOnTheOrdinarySubject(int seed)
    {
        var plan = OracleGenerator.MakePlan(seed, OracleShape.BasePins, OracleOperator.Select);
        AssertRed(plan, false, "glitch: no source state");
        AssertGreen(plan, true);
    }

    /// <summary>
    /// Base pins seeds past the arbiter's on which the subject observing each element keeps a handler on a target none of its units reads any longer, while the one observing its elements itself holds handlers on exactly the targets its units read; ordinary path only, removed by S6, so that the corpus records none of their steps
    /// </summary>
    [TestMethod]
    [DataRow(OracleOperator.Where, 568, 17, "holder 0; t0 0, t1 1, t2 0, t3 0", "holder 0; t0 0, t1 1, t2 0, t3 1")]
    [DataRow(OracleOperator.Where, 603, 8, "holder 0; t0 0, t1 1, t2 0, t3 0", "holder 0; t0 0, t1 1, t2 0, t3 1")]
    [DataRow(OracleOperator.Where, 629, 33, "holder 0; t0 0, t1 1, t2 0, t3 0", "holder 0; t0 0, t1 1, t2 0, t3 1")]
    [DataRow(OracleOperator.Select, 567, 21, "holder 0; t0 1, t1 0, t2 0, t3 1", "holder 0; t0 1, t1 0, t2 0, t3 1")]
    [DataRow(OracleOperator.Select, 906, 17, "holder 0; t0 0, t1 0, t2 0, t3 0", "holder 0; t0 1, t1 0, t2 1, t3 0")]
    public void ABasePinsSeedPastTheArbitersKeepsAHandlerNoReadNeedsOnTheOrdinarySubject(OracleOperator @operator, int seed, int step, string direct, string ordinary)
    {
        var plan = OracleGenerator.MakePlan(seed, OracleShape.BasePins, @operator);
        Assert.AreEqual(direct, OracleDriver.Play(plan, true).Handlers[step], "the query observing its elements itself does not hold handlers on exactly the targets its units read");
        Assert.AreEqual(ordinary, OracleDriver.Play(plan, false).Handlers[step], "the query observing each element no longer keeps the handler no read needs");
    }
}
