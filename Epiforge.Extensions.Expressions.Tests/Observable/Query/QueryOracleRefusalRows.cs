namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// What the oracle owes of an element which refused a handler, and how a soak reports what no handler marked as handled
/// </summary>
[TestClass]
public class QueryOracleRefusalRows
{
    static OracleModel<OracleItem> Model(bool hearsElementsItself) =>
        new((Expression<Func<OracleItem, bool>>)(x => x.Rank > 4), OracleOperator.Where, OracleObservers.Ignored) { HearsElementsItself = hearsElementsItself };

    static void Ask(OracleRefusing element)
    {
        try
        {
            element.PropertyChanged += (_, _) => { };
        }
        catch (InvalidOperationException ex) when (element.Refusals.Contains(ex))
        {
        }
    }

    static int Owed(OracleModel<OracleItem> model, params OracleItem[] source) =>
        model.State<OracleItem>(source, [.. Enumerable.Range(0, source.Length)]).Contents.Count;

    /// <summary>
    /// Plays in which an element which refused its handler changes before another occurrence of it arrives, if one does (S2-Q3)
    /// </summary>
    [TestMethod]
    [Timeout(120000)]
    [DataRow(11, false)]
    [DataRow(11, true)]
    [DataRow(568, false)]
    [DataRow(568, true)]
    [DataRow(2530, true)]
    public void WhatARefusingElementAnnouncesIsNotOwedUntilItArrivesAgain(int seed, bool ended)
    {
        using var reported = QueryOracleRows.ExpectRefusals();
        var plan = ended ? OracleGenerator.MakeEndedPlan(seed) : OracleGenerator.MakePlan(seed);
        var verdict = OracleDriver.Play(plan, true);
        Assert.AreNotEqual(0, reported.Reports.Count, "no element refused a handler");
        Assert.AreEqual("", string.Join(" | ", verdict.Failures.Where(failure => !failure.StartsWith("rest: ", StringComparison.Ordinal) || verdict.WrongAtRest.Any(wrong => wrong.Failure == failure && wrong.Query == plan.Operator.ToString()))), plan.Describe(plan.Actions));
    }

    /// <summary>
    /// The model asks for an element's change until the element refuses, lets it go while nothing hears the element, asks for it once another occurrence arrived and the element took a handler, and asks for it too where another occurrence arrived and the query never asked the element again
    /// </summary>
    [TestMethod]
    [DataRow(false, false)]
    [DataRow(false, true)]
    [DataRow(true, false)]
    [DataRow(true, true)]
    public void ARefusingElementIsOwedItsChangesOnceAnotherOccurrenceArrived(bool hearsElementsItself, bool asksAgain)
    {
        var element = new OracleRefusing("e", 1) { Rank = 1 };
        var model = Model(hearsElementsItself);
        model.Build([element]);
        Ask(element);
        element.Rank = 7;
        model.MemberChanged(element, nameof(OracleItem.Rank));
        Assert.AreEqual(0, Owed(model, element), "what nothing heard was owed");
        model.SourceChanged(new(NotifyCollectionChangedAction.Add, element, 1), [element, element]);
        Assert.AreEqual(0, Owed(model, element, element), "the arrival was not owed before the element was heard again");
        if (asksAgain)
            Ask(element);
        Assert.IsTrue(model.HearAgain());
        Assert.AreEqual(2, Owed(model, element, element), "what the element holds as it is heard again was not owed");
        element.Rank = 2;
        model.MemberChanged(element, nameof(OracleItem.Rank));
        Assert.AreEqual(0, Owed(model, element, element), "a change after another occurrence arrived was not owed");
    }

    /// <summary>
    /// A handler another query adds to an element does not stand for the one the query hearing its elements itself was refused
    /// </summary>
    [TestMethod]
    public void AnotherQuerysHandlerIsNotTheOneRefused()
    {
        var element = new OracleRefusing("e", 1) { Rank = 1 };
        var model = Model(true);
        model.Build([element]);
        Ask(element);
        Ask(element);
        element.Rank = 7;
        model.MemberChanged(element, nameof(OracleItem.Rank));
        Assert.AreEqual(0, Owed(model, element));
    }

    /// <summary>
    /// A report is put down to the seed and subject whose play made it, and counts in the headline though the play failed nothing else, while an element's refusal does not, and what is reported between plays is put down to none
    /// </summary>
    [TestMethod]
    public void AReportNoHandlerMarkedAsHandledIsPutDownToItsPlay()
    {
        static void Throwing()
        {
            var source = new ObservableRangeCollection<OracleItem>();
            using var sourceQuery = OracleObservers.Create(true).ObserveReadOnlyList(source);
            using var query = sourceQuery.ObserveWhere(x => x.Rank >= 0);
            query.CollectionChanged += (_, _) => throw new InvalidOperationException("thrown on purpose");
            source.Add(new OracleItem("e"));
        }
        static OracleVerdict Passing(bool observesElementsDirectly) =>
            new(OracleDriver.SubjectName(observesElementsDirectly), [], [], "", []);
        using var expected = UnhandledReports.Expect(report => report.Exception.Message == "thrown on purpose" || report.Subject is OracleRefusing);
        using var reports = new OracleUnhandledReports();
        reports.Play("1", false, () =>
        {
            Throwing();
            return Passing(false);
        }, _ => false);
        reports.Play("2", true, () =>
        {
            Throwing();
            return Passing(true);
        }, _ => true);
        Throwing();
        reports.Play("3", true, () => Passing(true), _ => true);
        reports.Play("11", true, () => OracleDriver.Play(OracleGenerator.MakePlan(11), true), _ => false);
        Assert.AreEqual("2 plays made a report no handler marked as handled, an element's refusal of a handler left out, and 1 of them failed nothing else; 0 on the direct subject reported a defect of the library.", reports.Headline[..reports.Headline.LastIndexOf(". ", StringComparison.Ordinal)] + ".");
        CollectionAssert.AreEqual(new[]
        {
            "- direct, ConsumerHandler, InvalidOperationException: thrown on purpose: 1; seeds 2",
            "- ordinary, ConsumerHandler, InvalidOperationException: thrown on purpose, and nothing else failed: 1; seeds 1",
            "- direct, an element refused a handler, as its plays are made for: 1 plays"
        }, reports.Lines().Where(line => line.StartsWith('-') && !line.StartsWith("- no report", StringComparison.Ordinal)).ToList(), string.Join(Environment.NewLine, reports.Lines()));
        Assert.IsTrue(expected.Reports.Count >= 4, "what kept the reports already was not told of them");
        Assert.IsFalse(reports.Unreported.Any(exception => exception.Message == "thrown on purpose"), "an exception which a report told of was counted as having none");
    }

    /// <summary>
    /// What the library throws on the thread pool with nothing for a report to name is counted, in a line of its own and in the headline
    /// </summary>
    [TestMethod]
    [Timeout(60000)]
    public void WhatReachesTheThreadPoolWithNoReportIsCounted()
    {
        var unclaimed = typeof(ExpressionObserverOptions).Assembly.GetType("Epiforge.Extensions.Expressions.Observable.ObserverReports")!.GetMethod("Unclaimed", BindingFlags.Static | BindingFlags.NonPublic)!.CreateDelegate<Action<Exception>>();
        var exception = new InvalidOperationException("thrown on purpose");
        using var reports = new OracleUnhandledReports();
        reports.Play("1", true, () =>
        {
            unclaimed(exception);
            return new(OracleDriver.SubjectName(true), [], [], "", []);
        }, _ => false);
        Assert.IsTrue(SpinWait.SpinUntil(() => reports.Unreported.Contains(exception), TimeSpan.FromSeconds(30)), "what reached the thread pool was not counted");
        var count = reports.Unreported.Count;
        StringAssert.Contains(reports.Headline, $" {count:N0} exceptions reached the thread pool with no report");
        CollectionAssert.Contains(reports.Lines().ToList(), $"- no report, thrown on the thread pool, replays included: {count:N0}");
    }
}
