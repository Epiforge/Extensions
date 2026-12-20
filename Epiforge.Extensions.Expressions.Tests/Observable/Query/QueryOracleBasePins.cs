namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// Plans of sums of values nothing announces and parts, read in and out of branches, played on a query observing its elements itself and on one observing each element: each is checked against the model after every step, the first against a model which lets a unit's pin go once an evaluation decided against every place it is read, and the two are compared on the handlers each leaves on what the lambda reads, until the model first lets a pin go; a plan whose source announces replacements with no index is played on the first alone, as the second passes over such a replacement (the register's AReplacementWithNoIndexIsPassedOverByTheOrdinarySubject), and an ordering is given no such source, as it passes over such a replacement on either
/// </summary>
[TestClass]
[DoNotParallelize]
public class QueryOracleBasePins
{
    const int seeds = 40;

    /// <summary>
    /// Seeds past the first which an operator's arbiter plays as well, each the first to play a trigger none of the first does: a filter's first seed to fault before a base's pin is 90
    /// </summary>
    static int[] AlsoPlayed(OracleOperator @operator) =>
        @operator == OracleOperator.Where ? [90] : [];

    /// <summary>
    /// A projection reading a value nothing announces only while the element's flag is set: the flag is cleared, the value moved, and the flag set again, so that an evaluation decided against the only place the value is read before it moved
    /// </summary>
    static OraclePlan BranchLetGoAndReentered() =>
        new(0, OracleOperator.Select, OracleShape.BasePins, OracleResult.Plain, false, 4, 4, [0],
        [
            new(OracleActionKind.Use, 0, 1),
            new(OracleActionKind.Use, 0, 0),
            new(OracleActionKind.PinFrom, 0, 2),
            new(OracleActionKind.Use, 0, 1)
        ])
        {
            Lambda = scene =>
            {
                var x = Expression.Parameter(typeof(OracleItem), "x");
                var rank = Expression.Property(x, nameof(OracleItem.Rank));
                return Expression.Lambda(Expression.Condition(Expression.Property(x, nameof(OracleItem.Use)), Expression.Add(rank, Expression.Field(Expression.Constant(scene.PinHolder), nameof(OraclePinHolder.Threshold))), rank), x);
            },
            Setup = scene =>
            {
                QueryOracleRegister.Ranked(scene);
                scene.PinHolder.Threshold = OracleGenerator.ThresholdPool[0];
            },
            RuledOnEitherSubject = true
        };

    /// <summary>
    /// A value read only in an arm an evaluation decided against is let go of, and read as it now is when the arm is entered again (S5 Q5, 17.3), by a query observing its elements itself and, once single observations let go of what a decision passes over (S5), by one observing each element
    /// </summary>
    [TestMethod]
    [DataRow(true)]
    [DataRow(false, IgnoreMessage = "waits for the release in which single observations let go of what a decision passes over")]
    public void AValueReadOnlyInAnArmDecidedAgainstIsReadAsItNowIsWhenTheArmIsEnteredAgain(bool observesElementsDirectly)
    {
        var verdict = OracleDriver.Play(BranchLetGoAndReentered(), observesElementsDirectly);
        Assert.IsTrue(verdict.Failures.Count == 0 && verdict.Thrown.Count == 0, $"{verdict}; announced {verdict.Log}");
    }

    /// <summary>
    /// Whether a filter observing each element listens after a step to a target which one observing its elements itself does not, as each occurrence of an element held more than once listens to what it read itself
    /// </summary>
    static bool ListensForAnOccurrenceApart(OracleOperator @operator, int seed, int step) =>
        @operator is OracleOperator.Where && (seed, step) is (12, >= 41) or (13, >= 18) or (17, 30) or (32, >= 44);

    /// <summary>
    /// What a query observing each element is played of a plan: all of it, but that the second step of a filter's seed 32 sets the holder to another value; with the plan's own, two occurrences of an element, each with the value it pinned as it arrived, come to be decided differently, where the model has both use what the first pinned
    /// </summary>
    static IReadOnlyList<OracleAction> ForEachElement(OracleOperator @operator, int seed, OraclePlan plan) =>
        @operator is OracleOperator.Where && seed == 32 ? [plan.Actions[0], plan.Actions[1] with { B = 0 }, .. plan.Actions.Skip(2)] : plan.Actions;

    [TestMethod]
    [DataRow(OracleOperator.Where)]
    [DataRow(OracleOperator.Select, IgnoreMessage = "waits for 10.0, which removes the queries observing each element")]
    [DataRow(OracleOperator.OrderBy)]
    public void TheArbiterFindsNothingWrongWithBasePins(OracleOperator @operator)
    {
        var failures = new List<string>();
        var played = new HashSet<OracleTrigger>();
        foreach (var seed in Enumerable.Range(1, seeds).Concat(AlsoPlayed(@operator)))
        {
            var plan = OracleGenerator.MakePlan(seed, OracleShape.BasePins, @operator);
            var direct = OracleDriver.Play(plan, true);
            if (direct.Failures.Count != 0 || direct.Thrown.Count != 0)
                failures.Add($"{plan.Describe(plan.Actions)}: {direct}");
            played.UnionWith(direct.Played.Select(entry => entry.Trigger));
            if (plan.IndexlessReplacements)
                continue;
            var actions = ForEachElement(@operator, seed, plan);
            if (!ReferenceEquals(actions, plan.Actions))
                direct = OracleDriver.Play(plan, actions, true);
            var ordinary = OracleDriver.Play(plan, actions, false);
            if (ordinary.Failures.Count != 0 || ordinary.Thrown.Count != 0)
                failures.Add($"{plan.Describe(actions)}: {ordinary}");
            var compared = Math.Min(direct.Handlers.Count, ordinary.Handlers.Count);
            if (direct.FirstRelease >= 0)
                compared = Math.Min(compared, direct.FirstRelease);
            if (ordinary.FirstOwedAsNow >= 0)
                compared = Math.Min(compared, ordinary.FirstOwedAsNow);
            for (var i = 0; i < compared; ++i)
                if (direct.Handlers[i] != ordinary.Handlers[i] != ListensForAnOccurrenceApart(@operator, seed, i))
                {
                    failures.Add($"seed {seed}: after step {i} the query observing its elements itself leaves {direct.Handlers[i]} where the one observing each element leaves {ordinary.Handlers[i]}");
                    break;
                }
        }
        Assert.AreEqual(0, failures.Count, $"{failures.Count} failures, the first: {string.Join(Environment.NewLine, failures.Take(5))}");
        var unplayed = OracleGenerator.TriggersOf(OracleShape.BasePins).Where(trigger => @operator != OracleOperator.OrderBy || trigger != OracleTrigger.IndexlessReplaced).Except(played).ToList();
        Assert.AreEqual(0, unplayed.Count, $"not played: {string.Join(", ", unplayed)}");
    }
}
