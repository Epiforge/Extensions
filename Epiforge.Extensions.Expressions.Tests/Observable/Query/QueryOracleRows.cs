namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// The oracle over the library's filters, projections and orderings: fixed seeds for each operator, result and shape, each played on the subject observing elements directly and on the one building an observation of each, with every trigger of the shape played
/// </summary>
/// <remarks>
/// The seeds are ones the oracle finds nothing wrong with on either subject; the shapes where a ruling says a subject is wrong today are the register's rows, in <see cref="QueryOracleRegister"/>
/// </remarks>
[TestClass]
public class QueryOracleRows
{
    static readonly (OracleOperator Operator, OracleResult Result, OracleShape Shape, int[] Seeds)[] seeded =
    [
        (OracleOperator.Where, OracleResult.Element, OracleShape.Plain, new[] { 1, 2, 3 }),
        (OracleOperator.Where, OracleResult.Element, OracleShape.Pivot, new[] { 1, 2, 3 }),
        (OracleOperator.Where, OracleResult.Element, OracleShape.PivotHeld, new[] { 1, 2, 3 }),
        (OracleOperator.Where, OracleResult.Element, OracleShape.Guarded, new[] { 2, 29, 39 }),
        (OracleOperator.Where, OracleResult.Element, OracleShape.A1, new[] { 1, 2, 3 }),
        (OracleOperator.Where, OracleResult.Element, OracleShape.A2, new[] { 1, 2, 3 }),
        (OracleOperator.Where, OracleResult.Element, OracleShape.A3, new[] { 1, 2, 3 }),
        (OracleOperator.Where, OracleResult.Element, OracleShape.A4, new[] { 5, 15, 16, 17 }),
        (OracleOperator.Where, OracleResult.Element, OracleShape.A5, new[] { 1, 2, 3 }),
        (OracleOperator.Where, OracleResult.Element, OracleShape.R1, new[] { 1, 2, 3 }),
        (OracleOperator.Where, OracleResult.Element, OracleShape.R2, new[] { 1, 2, 3 }),
        (OracleOperator.Where, OracleResult.Element, OracleShape.R3, new[] { 1, 2, 3 }),
        (OracleOperator.Where, OracleResult.Element, OracleShape.R4, new[] { 1, 2, 3 }),
        (OracleOperator.Where, OracleResult.Element, OracleShape.R5, new[] { 1, 2, 3 }),
        (OracleOperator.Where, OracleResult.Element, OracleShape.R6, new[] { 1, 2, 3 }),
        (OracleOperator.Where, OracleResult.Element, OracleShape.R7, new[] { 1, 2, 3 }),
        (OracleOperator.Where, OracleResult.Element, OracleShape.Ignored, new[] { 2, 3, 4 }),
        (OracleOperator.Where, OracleResult.Element, OracleShape.Valued, new[] { 1, 2, 3 }),
        (OracleOperator.Where, OracleResult.Element, OracleShape.Faulting, new[] { 2, 4, 6 }),
        (OracleOperator.Where, OracleResult.Element, OracleShape.PastAFault, new[] { 9, 12, 13 }),
        (OracleOperator.Select, OracleResult.Plain, OracleShape.Plain, new[] { 1, 2, 3 }),
        (OracleOperator.Select, OracleResult.Plain, OracleShape.Pivot, new[] { 1, 2, 3 }),
        (OracleOperator.Select, OracleResult.Plain, OracleShape.PivotHeld, new[] { 1, 2, 3 }),
        (OracleOperator.Select, OracleResult.Plain, OracleShape.Guarded, new[] { 2, 29, 39 }),
        (OracleOperator.Select, OracleResult.Plain, OracleShape.A1, new[] { 1, 2, 3 }),
        (OracleOperator.Select, OracleResult.Plain, OracleShape.A2, new[] { 1, 2, 3 }),
        (OracleOperator.Select, OracleResult.Plain, OracleShape.A3, new[] { 1, 2, 3 }),
        (OracleOperator.Select, OracleResult.Plain, OracleShape.A4, new[] { 16, 24, 25 }),
        (OracleOperator.Select, OracleResult.Plain, OracleShape.A5, new[] { 1, 2, 3 }),
        (OracleOperator.Select, OracleResult.Plain, OracleShape.R1, new[] { 1, 2, 3 }),
        (OracleOperator.Select, OracleResult.Plain, OracleShape.R2, new[] { 1, 2, 3, 6 }),
        (OracleOperator.Select, OracleResult.Plain, OracleShape.R3, new[] { 1, 2, 3 }),
        (OracleOperator.Select, OracleResult.Plain, OracleShape.R4, new[] { 1, 2, 3 }),
        (OracleOperator.Select, OracleResult.Plain, OracleShape.R5, new[] { 1, 2, 3 }),
        (OracleOperator.Select, OracleResult.Plain, OracleShape.R6, new[] { 1, 2, 3 }),
        (OracleOperator.Select, OracleResult.Plain, OracleShape.R7, new[] { 1, 2, 3 }),
        (OracleOperator.Select, OracleResult.Plain, OracleShape.Ignored, new[] { 2, 3, 4 }),
        (OracleOperator.Select, OracleResult.Plain, OracleShape.Valued, new[] { 1, 2, 3 }),
        (OracleOperator.Select, OracleResult.Plain, OracleShape.Faulting, new[] { 2, 4, 6 }),
        (OracleOperator.Select, OracleResult.Plain, OracleShape.PastAFault, new[] { 53, 56, 58 }),
        (OracleOperator.Select, OracleResult.Identified, OracleShape.Plain, new[] { 1, 2, 3 }),
        (OracleOperator.Select, OracleResult.Identified, OracleShape.Pivot, new[] { 1, 2, 3 }),
        (OracleOperator.Select, OracleResult.Identified, OracleShape.PivotHeld, new[] { 1, 2, 3 }),
        (OracleOperator.Select, OracleResult.Identified, OracleShape.Guarded, new[] { 2, 29, 50 }),
        (OracleOperator.Select, OracleResult.Identified, OracleShape.A1, new[] { 1, 3, 4 }),
        (OracleOperator.Select, OracleResult.Identified, OracleShape.A2, new[] { 1, 2, 4 }),
        (OracleOperator.Select, OracleResult.Identified, OracleShape.A3, new[] { 8, 19, 20 }),
        (OracleOperator.Select, OracleResult.Identified, OracleShape.A4, new[] { 24, 25, 95 }),
        (OracleOperator.Select, OracleResult.Identified, OracleShape.A5, new[] { 1, 2, 3 }),
        (OracleOperator.Select, OracleResult.Identified, OracleShape.R1, new[] { 1, 3, 4 }),
        (OracleOperator.Select, OracleResult.Identified, OracleShape.R2, new[] { 1, 2, 3, 6 }),
        (OracleOperator.Select, OracleResult.Identified, OracleShape.R3, new[] { 1, 3, 4 }),
        (OracleOperator.Select, OracleResult.Identified, OracleShape.R4, new[] { 1, 2, 3 }),
        (OracleOperator.Select, OracleResult.Identified, OracleShape.R5, new[] { 2, 3, 4 }),
        (OracleOperator.Select, OracleResult.Identified, OracleShape.R6, new[] { 1, 2, 3 }),
        (OracleOperator.Select, OracleResult.Identified, OracleShape.R7, new[] { 1, 2, 3 }),
        (OracleOperator.Select, OracleResult.Identified, OracleShape.Ignored, new[] { 2, 24, 26 }),
        (OracleOperator.Select, OracleResult.Identified, OracleShape.Valued, new[] { 1, 2, 3 }),
        (OracleOperator.Select, OracleResult.Identified, OracleShape.Faulting, new[] { 4, 6, 11, 26 }),
        (OracleOperator.Select, OracleResult.Identified, OracleShape.PastAFault, new[] { 58 }),
        (OracleOperator.Select, OracleResult.Lease, OracleShape.R2, new[] { 3, 4, 9, 11 }),
        (OracleOperator.OrderBy, OracleResult.Element, OracleShape.Plain, new[] { 2, 3, 4 }),
        (OracleOperator.OrderBy, OracleResult.Element, OracleShape.Pivot, new[] { 2, 3, 4 }),
        (OracleOperator.OrderBy, OracleResult.Element, OracleShape.PivotHeld, new[] { 2, 3, 4 }),
        (OracleOperator.OrderBy, OracleResult.Element, OracleShape.Guarded, new[] { 2, 3, 7 }),
        (OracleOperator.OrderBy, OracleResult.Element, OracleShape.A1, new[] { 3, 4, 6 }),
        (OracleOperator.OrderBy, OracleResult.Element, OracleShape.A2, new[] { 1, 2, 4 }),
        (OracleOperator.OrderBy, OracleResult.Element, OracleShape.A3, new[] { 8, 19, 20 }),
        (OracleOperator.OrderBy, OracleResult.Element, OracleShape.A4, new[] { 1, 3, 4, 8 }),
        (OracleOperator.OrderBy, OracleResult.Element, OracleShape.A5, new[] { 1, 2, 3 }),
        (OracleOperator.OrderBy, OracleResult.Element, OracleShape.R1, new[] { 3, 4, 6 }),
        (OracleOperator.OrderBy, OracleResult.Element, OracleShape.R2, new[] { 2, 3, 4, 6 }),
        (OracleOperator.OrderBy, OracleResult.Element, OracleShape.R3, new[] { 3, 4, 6 }),
        (OracleOperator.OrderBy, OracleResult.Element, OracleShape.R4, new[] { 2, 3, 4 }),
        (OracleOperator.OrderBy, OracleResult.Element, OracleShape.R5, new[] { 2, 9, 10 }),
        (OracleOperator.OrderBy, OracleResult.Element, OracleShape.R6, new[] { 2, 3, 5 }),
        (OracleOperator.OrderBy, OracleResult.Element, OracleShape.R7, new[] { 2, 3, 4 }),
        (OracleOperator.OrderBy, OracleResult.Element, OracleShape.Ignored, new[] { 2, 9, 11 }),
        (OracleOperator.OrderBy, OracleResult.Element, OracleShape.Valued, new[] { 2, 3, 4 }),
        (OracleOperator.OrderBy, OracleResult.Element, OracleShape.Faulting, new[] { 4, 6, 35, 39, 335 }),
        (OracleOperator.OrderBy, OracleResult.Element, OracleShape.PastAFault, new[] { 3, 7, 8 })
    ];

    public static IEnumerable<object[]> Rows =>
        seeded.SelectMany(row => new[] { false, true }.Select(observesElementsDirectly => new object[] { row.Operator, row.Result, row.Shape, observesElementsDirectly }));

    /// <summary>
    /// Whether something thrown out of a step is an element refusing a handler, which 8.1's rescue passes on to whatever changed the source; the register's refusal rows hold that as a break, so these rows accept it in order to check everything else about plays with a refusing element
    /// </summary>
    internal static bool IsRefusal(string thrown) =>
        thrown.Contains("refuses handler", StringComparison.Ordinal);

    /// <summary>
    /// Declares that the row expects every report no handler marks as handled to be of an element refusing a handler, as what an event accessor threw, with the refusing element as its subject and the refusal it threw, named for it, as the exception
    /// </summary>
    internal static UnhandledReports.Expectation ExpectRefusals() =>
        UnhandledReports.Expect(report => report.Kind == ObserverFaultKind.EventAccessor && report.Subject is OracleRefusing refusing && report.Exception is InvalidOperationException refusal && refusing.Refusals.Contains(refusal));

    [TestMethod]
    public void AnOrderingMayWithholdAnElementWhoseKeyFaultsUnderAnotherValueOfAnIgnoredMember()
    {
        var element = new OracleItem("e") { Quiet = 2 };
        var model = new OracleModel<OracleItem>((Expression<Func<OracleItem, IComparable>>)(x => 12 / (x.Quiet - 1)), OracleOperator.OrderBy, OracleObservers.Ignored);
        var world = new OracleWorld { Changing = (target, member, e) => model.NoteIgnored() };
        var previous = OracleWorld.Current;
        OracleWorld.Current = world;
        try
        {
            model.Build([element]);
            element.Quiet = 1;
        }
        finally
        {
            OracleWorld.Current = previous;
        }
        var state = model.State<OracleItem>([element], [0]);
        Assert.IsTrue(state.Accepts!([element]));
        Assert.IsTrue(state.Accepts!([]));
    }

    /// <summary>
    /// An identifying projection over a source whose sibling filter's handler removes as the filter announces a removal hears the nested removal first, and the removal that provoked it then names an index past what it holds, which it answers with its recovery Reset, reading the source as it stands (3.5); the oracle allows that Reset only in a step where a consumer's code changed the source while a query took a change, and checks the state it copies
    /// </summary>
    static OraclePlan RemovalNestedInASibling() =>
        new(0, OracleOperator.Select, OracleShape.Plain, OracleResult.Identified, false, 4, 4, [0, 1],
        [
            new(OracleActionKind.ArmHandler, (int)OracleActionKind.Remove, 0),
            new(OracleActionKind.Remove, 1)
        ])
        {
            Lambda = scene => (Expression<Func<OracleItem, OracleIdentified<int>>>)(x => OracleIdentified<int>.Of(x, x.Rank)),
            Setup = QueryOracleRegister.Ranked,
            Sibling = scene => (Expression<Func<OracleItem, bool>>)(x => x.Rank > 0)
        };

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AProjectionRecoversFromARemovalNestedInASiblingWithAReset(bool observesElementsDirectly)
    {
        var verdict = OracleDriver.Play(RemovalNestedInASibling(), observesElementsDirectly);
        Assert.IsTrue(verdict.Failures.Count == 0 && verdict.Thrown.Count == 0 && verdict.Log.Contains("reset", StringComparison.Ordinal), $"{verdict}; announced {verdict.Log}");
    }

    [TestMethod]
    [Timeout(120000)]
    [DynamicData(nameof(Rows))]
    public void TheOracleFindsNothingWrong(OracleOperator @operator, OracleResult result, OracleShape shape, bool observesElementsDirectly)
    {
        var seeds = seeded.Single(row => row.Operator == @operator && row.Result == result && row.Shape == shape).Seeds;
        var played = new HashSet<OracleTrigger>();
        using var reported = shape == OracleShape.A5 ? ExpectRefusals() : null;
        foreach (var seed in seeds)
        {
            var plan = OracleGenerator.MakePlan(seed, shape, @operator, result);
            var verdict = OracleDriver.Play(plan, observesElementsDirectly);
            Assert.IsTrue(verdict.Failures.Count == 0 && verdict.Thrown.All(IsRefusal), $"{plan.Describe(plan.Actions)}: {verdict}");
            played.UnionWith(verdict.Played.Select(play => play.Trigger));
        }
        var unplayed = OracleGenerator.TriggersOf(shape).Where(trigger => !played.Contains(trigger)).ToList();
        Assert.AreEqual(0, unplayed.Count, $"not played: {string.Join(", ", unplayed)}");
    }
}
