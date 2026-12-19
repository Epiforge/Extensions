namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// The single-value queries at the end of the oracle's plays, the handlers which clear, reset and replace, and the report of what is wrong at rest
/// </summary>
[TestClass]
public class QueryOracleEndRows
{
    static readonly HashSet<string> contents = new(StringComparer.Ordinal) { nameof(OracleOperator.Select), nameof(OracleOperator.Where), nameof(OracleOperator.OrderBy), "Select where some fault" };

    static OracleVerdict Verdict(bool observesElementsDirectly, string[] failures, params OracleWrongAtRest[] wrong) =>
        new(OracleDriver.SubjectName(observesElementsDirectly), failures, [], "", []) { WrongAtRest = wrong };

    static string Wrong(OracleVerdict verdict) =>
        string.Join(" | ", verdict.WrongAtRest.Where(wrong => !contents.Contains(wrong.Query)).Select(wrong => wrong.Failure));

    /// <summary>
    /// Seeds 7, 50 and 57 have a total read what is under it whole as a fault clears and then hear of the change which cleared it, and seed 25 has a handler clear the source as the count announces, before the query of whether anything is held is told of the change the count announced, which is played only on the subject observing elements directly, the ordinary projections of that play throwing as they are told of the two changes out of order
    /// </summary>
    [TestMethod]
    [Timeout(120000)]
    [DataRow(7, false)]
    [DataRow(7, true)]
    [DataRow(25, true)]
    [DataRow(50, false)]
    [DataRow(50, true)]
    [DataRow(57, false)]
    [DataRow(57, true)]
    public void EachEndHoldsWhatWhatIsUnderItMakes(int seed, bool observesElementsDirectly)
    {
        var plan = OracleGenerator.MakeEndedPlan(seed);
        var wrong = Wrong(OracleDriver.Play(plan, observesElementsDirectly));
        Assert.AreEqual("", wrong, $"{plan.Describe(plan.Actions)}: {wrong}");
    }

    [TestMethod]
    [DataRow(OracleOperator.Where, OracleActionKind.Clear, false)]
    [DataRow(OracleOperator.Where, OracleActionKind.Reset, false)]
    [DataRow(OracleOperator.Where, OracleActionKind.Replace, false)]
    [DataRow(OracleOperator.Where, OracleActionKind.Clear, true)]
    [DataRow(OracleOperator.Where, OracleActionKind.Reset, true)]
    [DataRow(OracleOperator.Where, OracleActionKind.Replace, true)]
    [DataRow(OracleOperator.OrderBy, OracleActionKind.Clear, false)]
    [DataRow(OracleOperator.OrderBy, OracleActionKind.Reset, false)]
    [DataRow(OracleOperator.OrderBy, OracleActionKind.Replace, false)]
    [DataRow(OracleOperator.Select, OracleActionKind.Clear, false)]
    [DataRow(OracleOperator.Select, OracleActionKind.Reset, false)]
    [DataRow(OracleOperator.Select, OracleActionKind.Replace, false)]
    public void AHandlerWhichClearsResetsOrReplacesIsFollowed(OracleOperator @operator, OracleActionKind kind, bool onAnEnd)
    {
        LambdaExpression Lambda(OracleScene scene) =>
            @operator switch
            {
                OracleOperator.Where => (Expression<Func<OracleItem, bool>>)(x => x.Rank >= 0),
                OracleOperator.OrderBy => (Expression<Func<OracleItem, IComparable>>)(x => x.Rank),
                _ => (Expression<Func<OracleItem, OracleIdentified<int>>>)(x => OracleIdentified<int>.Of(x, x.Rank))
            };
        var plan = new OraclePlan(0, @operator, OracleShape.Plain, @operator == OracleOperator.Select ? OracleResult.Identified : OracleResult.Element, false, 4, 4, [0, 1],
        [
            new(OracleActionKind.ArmHandler, (int)kind, 1, 0),
            new(OracleActionKind.Insert, 1, 3)
        ])
        {
            Lambda = Lambda,
            Setup = QueryOracleRegister.Ranked
        };
        var verdict = OracleDriver.Play(plan with { Ends = onAnEnd, HandlerOnAnEnd = onAnEnd }, true);
        Assert.IsTrue(verdict.Failures.Count == 0 && verdict.Thrown.Count == 0, $"{verdict}; announced {verdict.Log}");
        var unarmed = OracleDriver.Play(plan, [plan.Actions[1]], true);
        Assert.AreNotEqual(unarmed.Log.Trim('|', ' '), verdict.Log.Trim('|', ' '), "the handler did nothing");
    }

    [TestMethod]
    public void AnEndIsJudgedByItsValueAndItsFault()
    {
        var fault = new DivideByZeroException();
        Assert.IsNull(OracleEndWeights.Wrong((null, 3), null, () => 3, false));
        Assert.IsNull(OracleEndWeights.Wrong((fault, 0), fault, () => 3, false));
        Assert.IsNull(OracleEndWeights.Wrong((fault, 0), null, () => throw new InvalidOperationException(), true));
        Assert.IsNotNull(OracleEndWeights.Wrong((null, 4), null, () => 3, false));
        Assert.IsNotNull(OracleEndWeights.Wrong((fault, 0), null, () => 3, false));
        Assert.IsNotNull(OracleEndWeights.Wrong((null, 3), fault, () => 3, false));
        Assert.IsNotNull(OracleEndWeights.Wrong((null, 0), null, () => 0, true));
    }

    [TestMethod]
    public void ASeedsOwnStepsAreKeptWithEndsAndEveryHandler()
    {
        foreach (var seed in Enumerable.Range(1, 200))
        {
            var ended = new Queue<OracleAction>(OracleGenerator.MakeEndedPlan(seed).Actions);
            foreach (var action in OracleGenerator.MakePlan(seed).Actions)
            {
                while (ended.Count > 0 && ended.Peek() != action)
                    Assert.AreEqual(OracleActionKind.ArmHandler, ended.Dequeue().Kind, $"seed {seed}");
                Assert.IsTrue(ended.Count > 0, $"seed {seed} lost {action}");
                ended.Dequeue();
            }
            Assert.AreEqual(0, ended.Count, $"seed {seed}");
            var own = OracleChains.MakePlan(seed);
            var handled = OracleChains.MakeHandledPlan(seed);
            Assert.AreEqual(own.Describe([.. own.Writers[0].Where(action => action.Kind != OracleChainActionKind.Arm)]), handled.Describe([.. handled.Writers[0].Where(action => action.Kind != OracleChainActionKind.Arm)]));
            Assert.AreEqual(own.Writers[0].Count, handled.Writers[0].Count, $"seed {seed}");
        }
    }

    [TestMethod]
    [Timeout(120000)]
    public void AChainObservingElementsItselfIsRightUnderEveryHandler()
    {
        var kinds = new HashSet<int>();
        foreach (var seed in Enumerable.Range(1, 40))
        {
            var plan = OracleChains.MakeHandledPlan(seed);
            kinds.UnionWith(plan.Writers[0].Where(action => action.Kind == OracleChainActionKind.Arm).Select(action => action.B));
            var verdict = OracleChains.Play(plan, true);
            Assert.IsTrue(verdict.Failures.Count == 0 && verdict.Thrown.Count == 0, $"{plan.Describe()}: {verdict}");
        }
        Assert.AreEqual(6, kinds.Count, "not every kind of handler was armed");
    }

    /// <summary>
    /// A play which fails something else first is still reported as having left a query wrong at rest, and is put down to what is recorded for S6 only where the query is an ordinary filter, projection or ordering found right once its handlers are left out, and right on the direct subject in the same play
    /// </summary>
    [TestMethod]
    public void WhatIsWrongAtRestIsAClassOfItsOwn()
    {
        var state = new OracleWrongAtRest(nameof(OracleOperator.Where), "rest: state", "rest: state: step 2: wrong");
        var sum = new OracleWrongAtRest("Sum", "rest: Sum", "rest: Sum: step 2: wrong");
        var report = new OracleRestReport();
        report.Take("1", Verdict(false, ["announcement: valid: step 1: wrong", state.Failure], state), () => Verdict(false, []), () => Verdict(true, []), null);
        report.Take("2", Verdict(false, [state.Failure], state), () => Verdict(false, [state.Failure], state), () => Verdict(true, []), null);
        report.Take("3", Verdict(true, [state.Failure], state), () => Verdict(true, []), () => Verdict(true, []), null);
        report.Take("4", Verdict(false, [sum.Failure], sum), () => Verdict(false, []), () => Verdict(true, []), null);
        report.Take("5", Verdict(false, ["announcement: valid: step 1: wrong"]), null, null, null);
        report.Take("6", Verdict(false, [state.Failure], state), () => Verdict(false, []), () => Verdict(true, [state.Failure], state), null);
        var lines = report.Lines().Where(line => line.StartsWith('-') || line.StartsWith('#')).Select(line => line.StartsWith('#') ? line.Split(',')[0] : $"{line[..line.IndexOf(';')]}{line[line.LastIndexOf(';')..]}").ToList();
        CollectionAssert.AreEqual(new[]
        {
            "## Wrong at rest",
            "- direct, Where: rest: state, not once its handlers are left out: 1; seeds 3",
            "- ordinary, Sum: rest: Sum, not once its handlers are left out: 1; seeds 4",
            "- ordinary, Where: rest: state, not once its handlers are left out, and wrong on the direct subject as well: 1; seeds 6",
            "- ordinary, Where: rest: state, with no handler armed as well: 1; seeds 2",
            "## Wrong at rest",
            "- ordinary, Where: rest: state, not once its handlers are left out: 1; seeds 1"
        }, lines, string.Join(Environment.NewLine, lines));
    }
}
