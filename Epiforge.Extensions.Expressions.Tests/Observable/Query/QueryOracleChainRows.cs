namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// Chains of queries, each judged against its own input: plays of one writer judged at every announcement and after every step, some arming handlers that change a source and some reading what a captured holder shares, and plays of several writers on threads of their own judged once all have finished while a reader reads every query, on each subject
/// </summary>
[TestClass]
public class QueryOracleChainRows
{
    /// <summary>
    /// The first forty seeds whose one-writer plays the judges find nothing wrong with on either subject at 5b1da1a; the others fail on shapes the register holds or on what the soak report classifies
    /// </summary>
    static readonly int[] oneWriterSeeds = [1, 4, 6, 7, 9, 10, 12, 13, 15, 16, 17, 19, 20, 23, 25, 28, 29, 30, 31, 32, 33, 34, 38, 40, 42, 43, 45, 49, 51, 53, 55, 57, 58, 66, 67, 69, 70, 71, 72, 73];

    static readonly int[] threadedSeeds = [.. Enumerable.Range(1, 200)];

    const int writers = 3;

    [TestMethod]
    [Timeout(300000)]
    [DataRow(false)]
    [DataRow(true)]
    public void ChainsOfQueriesFindNothingWrong(bool observesElementsDirectly)
    {
        var links = 0;
        var overLinks = 0;
        var arming = 0;
        var sharing = 0;
        var identifying = 0;
        foreach (var seed in oneWriterSeeds)
        {
            var plan = OracleChains.MakePlan(seed);
            var verdict = OracleChains.Play(plan, observesElementsDirectly);
            Assert.IsTrue(verdict.Failures.Count == 0 && verdict.Thrown.Count == 0, $"{plan.Describe()}: {verdict}");
            links += plan.Links.Count;
            overLinks += plan.Links.Count(link => link.Input >= 0);
            if (plan.Writers[0].Any(step => step.Kind == OracleChainActionKind.Arm))
                ++arming;
            if (plan.Links.Any(link => link.ReadsShared))
                ++sharing;
            if (plan.Links.Any(link => link.Identifying))
                ++identifying;
        }
        Assert.IsTrue(overLinks > 0 && overLinks < links, $"{overLinks} of {links} links are over another");
        Assert.IsTrue(arming > 0 && sharing > 0 && identifying > 0, $"{arming} plays arm a handler, {sharing} read what a captured holder shares and {identifying} have a projection naming its elements");
    }

    [TestMethod]
    [Timeout(600000)]
    [DataRow(false)]
    [DataRow(true)]
    public void WritersOnThreadsOfTheirOwnFindNothingWrong(bool observesElementsDirectly)
    {
        var overlapping = 0;
        var passes = 0;
        foreach (var seed in threadedSeeds)
        {
            var plan = OracleChains.MakePlan(seed, writers);
            var verdict = OracleChains.Play(plan, observesElementsDirectly);
            Assert.IsTrue(verdict.Failures.Count == 0 && verdict.Thrown.Count == 0, $"{plan.Describe()}: {verdict}");
            if (OracleChains.WritersAtOnce(verdict) > 1)
                ++overlapping;
            passes += OracleChains.ReaderPasses(verdict);
        }
        Assert.IsTrue(overlapping > 0, "no play had two writers making a change at once");
        Assert.IsTrue(passes > 0, "the reader never read while the writers ran");
    }

    /// <summary>
    /// The chain judge's view of r3-93: an ordering answers its source's replacement of an element by itself with a Remove and an Add, so that for a moment it holds the element no input state of the step leaves out; removed by S2
    /// </summary>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AnOrderingReplacedByItselfIsNotAnnouncedOutAndInInAChain(bool observesElementsDirectly)
    {
        var plan = new OracleChainPlan(0, 8, 3, [[0, 1, 2]], [false], [new(OracleOperator.OrderBy, -1, 0, false), new(OracleOperator.Where, 0, 0, false)], [[new(OracleChainActionKind.ReplaceSame, 0, 1, 0)]]);
        var verdict = OracleChains.Play(plan, observesElementsDirectly);
        Assert.IsTrue(verdict.Failures.Count == 0 && verdict.Thrown.Count == 0, $"{verdict}; announced {verdict.Log}");
    }

    /// <summary>
    /// One query straight over a source, with no other query over it, armed to insert into the source as it announces an insertion, so that the nested insertion arrives while the query raises: the query takes both, in the source's order (the round 4 adversary's shape for M7c)
    /// </summary>
    [TestMethod]
    [DataRow(OracleOperator.Where, false)]
    [DataRow(OracleOperator.Where, true)]
    [DataRow(OracleOperator.OrderBy, false)]
    [DataRow(OracleOperator.OrderBy, true)]
    public void AnInsertionNestedInAQuerysAnnouncementIsTaken(OracleOperator @operator, bool observesElementsDirectly)
    {
        var plan = new OracleChainPlan(0, 8, 3, [[0, 1, 2]], [false], [new(@operator, -1, 0, false)],
        [[
            new(OracleChainActionKind.Rank, 0, 3, 9),
            new(OracleChainActionKind.Rank, 0, 5, 9),
            new(OracleChainActionKind.Arm, 0, 0, 0, 2),
            new(OracleChainActionKind.Insert, 0, 0, 3)
        ]]);
        var verdict = OracleChains.Play(plan, observesElementsDirectly);
        Assert.IsTrue(verdict.Failures.Count == 0 && verdict.Thrown.Count == 0 && verdict.Log.Contains("+e5@", StringComparison.Ordinal), $"{verdict}; announced {verdict.Log}");
    }

    [TestMethod]
    public void AFailureIsNamedByTheTextBeforeItsSecondColon()
    {
        Assert.AreEqual("rest: state", OracleChains.CheckOf("rest: state: step 3: link 1: query [e1], owed []"));
        Assert.AreEqual("hang", OracleChains.CheckOf("hang: the writers did not finish within 60 s"));
    }
}
