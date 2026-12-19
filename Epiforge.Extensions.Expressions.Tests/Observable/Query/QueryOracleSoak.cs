namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// What one seed's play on one subject came to where the oracle failed it: the check failed first, the steps left once shrunk, and what was announced
/// </summary>
public sealed record OracleOutcome(int Seed, string Subject, string Check, string Failure, IReadOnlyList<OracleAction> Shrunk, string Log, OraclePlan Plan)
{
    public override string ToString() =>
        $"seed {Seed}{(Plan.Ends ? " with ends" : "")} on {Subject}, {Check}: {Failure}. Replay (`--oracle-replay {Seed} {Subject}{(Plan.Ends ? " ends" : "")}`): {Plan.Describe(Shrunk)}";
}

/// <summary>
/// What a soak found wrong at rest, as a class of its own: every query left wrong once a step was done, whatever its play failed first, by subject, operator and check, and by whether the same query is still found wrong by the same check once the play is replayed with no handler armed, which makes every later step of it another; every seed is listed, and none is put down to a defect by anything but what its own plays showed
/// </summary>
sealed class OracleRestReport
{
    const string needsHandlers = "not once its handlers are left out";
    const string recorded = "## Wrong at rest, recorded as defects for S6: an ordinary Select, Where or OrderBy whose own contents are wrong, right once its handlers are left out, and right on the direct subject in the same play";

    readonly SortedDictionary<(bool Recorded, string Key), SortedSet<string>> seeds = new(Comparer<(bool Recorded, string Key)>.Create((x, y) => x.Recorded != y.Recorded ? x.Recorded.CompareTo(y.Recorded) : string.CompareOrdinal(x.Key, y.Key)));
    readonly SortedDictionary<string, (string Seed, string Failure)> firsts = new(StringComparer.Ordinal);

    /// <summary>
    /// Takes what a play left wrong at rest, with the play replayed with no handler armed, the same play on the direct subject, and its steps shrunk for a check, where they can be
    /// </summary>
    public void Take(string seed, OracleVerdict verdict, Func<OracleVerdict>? unarmed, Func<OracleVerdict>? direct, Func<string, string>? shrunk)
    {
        if (verdict.WrongAtRest.Count == 0)
            return;
        static HashSet<(string Query, string Check)> Wrongs(OracleVerdict verdict) =>
            [.. verdict.WrongAtRest.Select(wrong => (wrong.Query, wrong.Check))];
        var still = unarmed is null ? null : Wrongs(unarmed());
        HashSet<(string Query, string Check)>? onDirect = null;
        foreach (var wrong in verdict.WrongAtRest.DistinctBy(wrong => (wrong.Query, wrong.Check)))
        {
            var needs = still is null ? "not replayed" : still.Contains((wrong.Query, wrong.Check)) ? "with no handler armed as well" : needsHandlers;
            var isRecorded = verdict.Subject == OracleDriver.SubjectName(false) && needs == needsHandlers && wrong.Check is "rest: state" or "rest: mirror" or "rest: count" or "rest: Select" or "rest: Select where some fault" or "rest: Where";
            if (isRecorded && (direct is null || (onDirect ??= Wrongs(direct())).Contains((wrong.Query, wrong.Check))))
            {
                isRecorded = false;
                needs += direct is null ? ", the direct subject not played" : ", and wrong on the direct subject as well";
            }
            var key = $"{verdict.Subject}, {wrong.Query}: {wrong.Check}, {needs}";
            if (!seeds.TryGetValue((isRecorded, key), out var found))
            {
                seeds[(isRecorded, key)] = found = new(Comparer<string>.Create((x, y) => x.Length != y.Length ? x.Length.CompareTo(y.Length) : string.CompareOrdinal(x, y)));
                firsts[key] = (seed, isRecorded || shrunk is null ? wrong.Failure : $"{wrong.Failure}; shrunk: {shrunk(wrong.Check)}");
            }
            found.Add(seed);
        }
    }

    public IEnumerable<string> Lines()
    {
        yield return "## Wrong at rest";
        yield return "";
        yield return "Every query a play left wrong once a step was done, whatever the play failed first, so a play counted elsewhere in this report is counted here as well. Leaving a handler out makes every later step of a play another, so a query right without it was not shown to need the change its handler made.";
        yield return "";
        if (seeds.Keys.All(key => key.Recorded))
            yield return "- none but what is recorded for S6";
        foreach (var line in Of(false))
            yield return line;
        yield return "";
        yield return recorded;
        yield return "";
        if (!seeds.Keys.Any(key => key.Recorded))
            yield return "- none";
        foreach (var line in Of(true))
            yield return line;
        yield return "";
    }

    IEnumerable<string> Of(bool isRecorded) =>
        seeds.Where(pair => pair.Key.Recorded == isRecorded).Select(pair => $"- {pair.Key.Key}: {pair.Value.Count:N0}; first, seed {firsts[pair.Key.Key].Seed}: {firsts[pair.Key.Key].Failure}; seeds {string.Join(", ", pair.Value)}");
}

/// <summary>
/// Keeps, for as long as it lives, the reports no handler marks as handled which the plays of a soak make, each put down to the play whose thread made it, and keeps the library from throwing them on the thread pool, where the first would end the soak's process; where something keeps them already, as a test run does, both are told
/// </summary>
sealed class OracleUnhandledReports :
    IDisposable
{
    static readonly Type seams = typeof(ExpressionObserverOptions).Assembly.GetType("Epiforge.Extensions.Expressions.Observable.ObserverReportSeams")!;
    static readonly FieldInfo unhandled = seams.GetField("Unhandled", BindingFlags.Static | BindingFlags.NonPublic)!;
    static readonly FieldInfo unhandling = seams.GetField("Unhandling", BindingFlags.Static | BindingFlags.NonPublic)!;

    public OracleUnhandledReports()
    {
        wasUnhandled = (Action<Exception>?)unhandled.GetValue(null);
        wasUnhandling = (Action<ObserverUnhandledExceptionEventArgs>?)unhandling.GetValue(null);
        unhandling.SetValue(null, wasUnhandling + Keep);
        unhandled.SetValue(null, wasUnhandled + Count);
    }

    readonly object gate = new();
    List<ObserverUnhandledExceptionEventArgs>? made;
    int playsWhichMadeOne;
    int playsWhichMadeOneAndFailedNothing;
    int directPlaysWhichMadeADefect;
    readonly SortedDictionary<string, int> refusals = new(StringComparer.Ordinal);
    readonly SortedDictionary<string, List<string>> seeds = new(StringComparer.Ordinal);
    readonly List<Exception> told = [];
    readonly List<Exception> unreported = [];
    readonly Action<Exception>? wasUnhandled;
    readonly Action<ObserverUnhandledExceptionEventArgs>? wasUnhandling;

    public void Dispose()
    {
        unhandled.SetValue(null, wasUnhandled);
        unhandling.SetValue(null, wasUnhandling);
    }

    /// <summary>
    /// Whether a report is of an element refusing a handler, as what an event accessor threw, with the refusing element as its subject and the refusal it threw as the exception
    /// </summary>
    static bool IsRefusal(ObserverUnhandledExceptionEventArgs report) =>
        report.Kind == ObserverFaultKind.EventAccessor && report.Subject is OracleRefusing refusing && report.Exception is InvalidOperationException refusal && refusing.Refusals.Contains(refusal);

    void Keep(ObserverUnhandledExceptionEventArgs report)
    {
        lock (gate)
        {
            told.Add(report.Exception);
            made?.Add(report);
        }
    }

    /// <summary>
    /// Takes an exception which reached the thread pool, keeping it where no report told of it first, as the library throws there what is left with nothing for a report to name
    /// </summary>
    void Count(Exception exception)
    {
        lock (gate)
        {
            var at = told.FindIndex(reported => ReferenceEquals(reported, exception));
            if (at >= 0)
                told.RemoveAt(at);
            else
                unreported.Add(exception);
        }
    }

    /// <summary>
    /// Gets what has reached the thread pool with no report, whichever play or replay it came of
    /// </summary>
    public IReadOnlyList<Exception> Unreported
    {
        get
        {
            lock (gate)
                return [.. unreported];
        }
    }

    /// <summary>
    /// Waits for what the thread pool was given before to have been taken from it
    /// </summary>
    static void Settle()
    {
        using var taken = new ManualResetEventSlim();
        ThreadPool.UnsafeQueueUserWorkItem(_ => taken.Set(), null);
        taken.Wait();
    }

    /// <summary>
    /// Plays a seed on a subject and puts down to it the reports made while it plays, with whether it fails anything else; what a replay made outside of this reports is put down to nothing
    /// </summary>
    public OracleVerdict Play(string seed, bool observesElementsDirectly, Func<OracleVerdict> play, Func<OracleVerdict, bool> fails)
    {
        var reports = new List<ObserverUnhandledExceptionEventArgs>();
        lock (gate)
            made = reports;
        var failed = true;
        try
        {
            var verdict = play();
            failed = fails(verdict);
            return verdict;
        }
        finally
        {
            lock (gate)
            {
                made = null;
                Take(seed, OracleDriver.SubjectName(observesElementsDirectly), observesElementsDirectly, reports, failed);
            }
        }
    }

    void Take(string seed, string subject, bool observesElementsDirectly, List<ObserverUnhandledExceptionEventArgs> reports, bool failed)
    {
        if (reports.Any(IsRefusal))
            refusals[subject] = refusals.GetValueOrDefault(subject) + 1;
        var others = reports.Where(report => !IsRefusal(report)).ToList();
        if (others.Count == 0)
            return;
        ++playsWhichMadeOne;
        if (!failed)
            ++playsWhichMadeOneAndFailedNothing;
        if (observesElementsDirectly && others.Any(report => report.Kind == ObserverFaultKind.LibraryDefect))
            ++directPlaysWhichMadeADefect;
        foreach (var key in others.Select(report => $"{subject}, {report.Kind}, {report.Exception.GetType().Name}: {report.Exception.Message.ReplaceLineEndings(" ")}{(failed ? "" : ", and nothing else failed")}").Distinct())
        {
            if (!seeds.TryGetValue(key, out var found))
                seeds[key] = found = [];
            found.Add(seed);
        }
    }

    /// <summary>
    /// How many plays made a report, and how many exceptions reached the thread pool with none, for a soak's headline
    /// </summary>
    public string Headline
    {
        get
        {
            Settle();
            lock (gate)
                return $"{playsWhichMadeOne:N0} plays made a report no handler marked as handled, an element's refusal of a handler left out, and {playsWhichMadeOneAndFailedNothing:N0} of them failed nothing else; {directPlaysWhichMadeADefect:N0} on the direct subject reported a defect of the library. {unreported.Count:N0} exceptions reached the thread pool with no report, replays included.";
        }
    }

    public IEnumerable<string> Lines()
    {
        yield return "## Reports no handler marked as handled, by subject, kind and whether the play failed anything else";
        yield return "";
        lock (gate)
        {
            if (seeds.Count == 0)
                yield return "- none";
            foreach (var (key, found) in seeds)
                yield return $"- {key}: {found.Count:N0}; seeds {string.Join(", ", found)}";
            foreach (var (subject, count) in refusals)
                yield return $"- {subject}, an element refused a handler, as its plays are made for: {count:N0} plays";
            yield return $"- no report, thrown on the thread pool, replays included: {unreported.Count:N0}";
        }
        yield return "";
    }
}

/// <summary>
/// The oracle's soak: plans made from seeds, each played on each subject and judged by the oracle alone, a failure shrunk for as long as the same check still fails on the same subject, and replayed by seed
/// </summary>
static class OracleSoak
{
    /// <summary>
    /// The check a verdict fails first, or what was thrown other than a refusal, or nothing where it fails nothing
    /// </summary>
    public static (string Check, string Failure)? FirstFailure(OracleVerdict verdict)
    {
        if (verdict.Failures.Count > 0)
        {
            var failure = verdict.Failures[0];
            var second = failure.IndexOf(':', failure.IndexOf(':', StringComparison.Ordinal) + 1);
            return (failure[..second], failure);
        }
        if (verdict.Thrown.FirstOrDefault(thrown => !thrown.Contains("refuses handler", StringComparison.Ordinal)) is { } unexpected)
            return ("thrown", unexpected);
        return null;
    }

    /// <summary>
    /// Whether a verdict fails the named check, or throws other than a refusal where the check is <c>thrown</c>
    /// </summary>
    static bool Fails(OracleVerdict verdict, string check) =>
        check == "thrown" ? verdict.Thrown.Any(thrown => !thrown.Contains("refuses handler", StringComparison.Ordinal)) : verdict.Failed(check);

    /// <summary>
    /// The plan of a seed, with single-value queries at its end and every handler where asked
    /// </summary>
    static OraclePlan Plan(int seed, bool ended) =>
        ended ? OracleGenerator.MakeEndedPlan(seed) : OracleGenerator.MakePlan(seed);

    /// <summary>
    /// Plays a seed's plan on a subject, shrinking it where the oracle fails it, and gives the report of what is wrong at rest what it left so
    /// </summary>
    public static OracleOutcome? Play(int seed, bool observesElementsDirectly, IDictionary<string, int>? coverage = null, bool ended = false, OracleRestReport? atRest = null, OracleUnhandledReports? reports = null)
    {
        var plan = Plan(seed, ended);
        var name = ended ? $"{seed} with ends" : $"{seed}";
        OracleVerdict Played() =>
            OracleDriver.Play(plan, observesElementsDirectly);
        var verdict = reports?.Play(name, observesElementsDirectly, Played, verdict => FirstFailure(verdict) is not null) ?? Played();
        atRest?.Take(name, verdict, () => OracleDriver.Play(plan, [.. plan.Actions.Where(action => action.Kind is not OracleActionKind.ArmGetter and not OracleActionKind.ArmHandler)], observesElementsDirectly), () => OracleDriver.Play(plan, true), check => plan.Describe(Shrink(plan, plan.Actions, observesElementsDirectly, check)));
        if (coverage is not null)
            foreach (var (shape, trigger) in verdict.Played.Distinct())
            {
                var key = $"{verdict.Subject}, {plan.Operator}, {shape}, {trigger}";
                coverage[key] = coverage.TryGetValue(key, out var plays) ? plays + 1 : 1;
            }
        if (FirstFailure(verdict) is not { } first)
            return null;
        var shrunk = Shrink(plan, plan.Actions, observesElementsDirectly, first.Check);
        var replayed = OracleDriver.Play(plan, shrunk, observesElementsDirectly);
        return new OracleOutcome(seed, verdict.Subject, first.Check, replayed.Failures.FirstOrDefault(failure => failure.StartsWith(first.Check + ":", StringComparison.Ordinal)) ?? first.Failure, shrunk, replayed.Log, plan);
    }

    /// <summary>
    /// What a seed's play on a subject comes to, step by step: the plan, the oracle's verdict, and what each step announced
    /// </summary>
    public static string Replay(int seed, bool observesElementsDirectly, bool ended = false)
    {
        using var reports = new OracleUnhandledReports();
        var plan = Plan(seed, ended);
        var verdict = OracleDriver.Play(plan, observesElementsDirectly);
        var lines = new List<string> { plan.Describe(plan.Actions), OracleLambdas.Build(plan, new OracleScene(plan)).ToString(), verdict.ToString() };
        var steps = verdict.Log.Split("| ");
        for (var i = 0; i < plan.Actions.Count && i < steps.Length; ++i)
            lines.Add($"  step {i + 2}: {plan.Actions[i]} => {steps[i]}");
        return string.Join(Environment.NewLine, lines);
    }

    /// <summary>
    /// Takes steps away from a play the oracle fails for as long as it still fails the same check on the same subject, so that what is kept is as short as taking one away at a time makes it
    /// </summary>
    public static List<OracleAction> Shrink(OraclePlan plan, IReadOnlyList<OracleAction> actions, bool observesElementsDirectly, string check)
    {
        var kept = new List<OracleAction>(actions);
        for (var pass = 0; pass < 2; ++pass)
        {
            var removedAny = false;
            for (var i = kept.Count - 1; i >= 0; --i)
            {
                var fewer = new List<OracleAction>(kept);
                fewer.RemoveAt(i);
                if (Fails(OracleDriver.Play(plan, fewer, observesElementsDirectly), check))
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
    /// Plays seeds from one on until the rounds are done or the time to stop has come, on each subject, as the seed's own plan and again with single-value queries at its end and every handler, and writes a report of what the oracle failed, by subject and check, of what was left wrong at rest, and of the reports no handler marked as handled
    /// </summary>
    public static string Run(int rounds, DateTime? stop, Action<string>? progress = null)
    {
        var outcomes = new List<OracleOutcome>();
        var counts = new SortedDictionary<string, int>(StringComparer.Ordinal);
        var coverage = new SortedDictionary<string, int>(StringComparer.Ordinal);
        var endedCounts = new SortedDictionary<string, int>(StringComparer.Ordinal);
        var atRest = new OracleRestReport();
        using var reports = new OracleUnhandledReports();
        var played = 0;
        for (var seed = 1; seed <= rounds && (stop is null || DateTime.Now < stop); ++seed)
        {
            foreach (var (ended, observesElementsDirectly) in new[] { (false, false), (false, true), (true, false), (true, true) })
            {
                OracleOutcome? outcome;
                try
                {
                    outcome = Play(seed, observesElementsDirectly, ended ? null : coverage, ended, atRest, reports);
                }
                catch (Exception ex)
                {
                    outcome = new OracleOutcome(seed, OracleDriver.SubjectName(observesElementsDirectly), "harness", $"{ex.GetType().Name}: {ex.Message}", [], "", Plan(seed, ended));
                }
                if (outcome is not null)
                {
                    outcomes.Add(outcome);
                    var key = $"{outcome.Subject}, {outcome.Plan.Operator}, {outcome.Plan.Shape}: {outcome.Check}";
                    var into = ended ? endedCounts : counts;
                    into[key] = into.GetValueOrDefault(key) + 1;
                }
            }
            ++played;
            if (played % 100 == 0)
                progress?.Invoke($"{played:N0} seeds, {outcomes.Count:N0} failed plays");
        }
        List<string> report =
        [
            "# Oracle soak report",
            "",
            $"{played:N0} seeds played on both subjects, each twice; {counts.Values.Sum():N0} plays of the seeds' own plans failed, and {endedCounts.Values.Sum():N0} of the plays with ends and every handler.",
            reports.Headline,
            "",
            .. atRest.Lines(),
            .. reports.Lines(),
            "## By subject, operator, shape and check",
            ""
        ];
        report.AddRange(counts.Select(pair => $"- {pair.Key}: {pair.Value:N0}"));
        report.Add("");
        report.Add("## By subject, operator, shape and check, with ends and every handler");
        report.Add("");
        report.AddRange(endedCounts.Select(pair => $"- {pair.Key}: {pair.Value:N0}"));
        report.Add("");
        report.Add("## Plays by subject, operator, shape and trigger");
        report.Add("");
        report.AddRange(coverage.Select(pair => $"- {pair.Key}: {pair.Value:N0}"));
        report.Add("");
        report.Add("Plans whose armed handler would sit on an upstream query or on PropertyChanged are barred by construction: the generator makes none but the plays with ends whose handler is on the first of them, which are judged only by what each query holds at rest.");
        report.Add("");
        report.Add("## Failed plays, shrunk");
        report.Add("");
        report.AddRange(outcomes.Take(200).Select(outcome => $"- {outcome}"));
        if (outcomes.Count > 200)
            report.Add($"- and {outcomes.Count - 200:N0} more");
        return string.Join(Environment.NewLine, report);
    }
}
