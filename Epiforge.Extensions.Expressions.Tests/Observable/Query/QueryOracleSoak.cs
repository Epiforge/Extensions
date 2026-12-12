namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// What one seed's play on one subject came to where the oracle failed it: the check failed first, the steps left once shrunk, and what was announced
/// </summary>
public sealed record OracleOutcome(int Seed, string Subject, string Check, string Failure, IReadOnlyList<OracleAction> Shrunk, string Log, OraclePlan Plan)
{
    public override string ToString() =>
        $"seed {Seed} on {Subject}, {Check}: {Failure}. Replay (`--oracle-replay {Seed} {Subject}`): {Plan.Describe(Shrunk)}";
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
    /// Plays a seed's plan on a subject, shrinking it where the oracle fails it
    /// </summary>
    public static OracleOutcome? Play(int seed, bool observesElementsDirectly, IDictionary<string, int>? coverage = null)
    {
        var plan = OracleGenerator.MakePlan(seed);
        var verdict = OracleDriver.Play(plan, observesElementsDirectly);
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
    public static string Replay(int seed, bool observesElementsDirectly)
    {
        var plan = OracleGenerator.MakePlan(seed);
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
    /// Plays seeds from one on until the rounds are done or the time to stop has come, on each subject, and writes a report of what the oracle failed, by subject and check
    /// </summary>
    public static string Run(int rounds, DateTime? stop, Action<string>? progress = null)
    {
        var outcomes = new List<OracleOutcome>();
        var counts = new SortedDictionary<string, int>(StringComparer.Ordinal);
        var coverage = new SortedDictionary<string, int>(StringComparer.Ordinal);
        var played = 0;
        for (var seed = 1; seed <= rounds && (stop is null || DateTime.Now < stop); ++seed)
        {
            foreach (var observesElementsDirectly in new[] { false, true })
            {
                OracleOutcome? outcome;
                try
                {
                    outcome = Play(seed, observesElementsDirectly, coverage);
                }
                catch (Exception ex)
                {
                    outcome = new OracleOutcome(seed, OracleDriver.SubjectName(observesElementsDirectly), "harness", $"{ex.GetType().Name}: {ex.Message}", [], "", OracleGenerator.MakePlan(seed));
                }
                if (outcome is not null)
                {
                    outcomes.Add(outcome);
                    var key = $"{outcome.Subject}, {outcome.Plan.Operator}, {outcome.Plan.Shape}: {outcome.Check}";
                    counts[key] = counts.GetValueOrDefault(key) + 1;
                }
            }
            ++played;
            if (played % 100 == 0)
                progress?.Invoke($"{played:N0} seeds, {outcomes.Count:N0} failed plays");
        }
        var report = new List<string>
        {
            "# Oracle soak report",
            "",
            $"{played:N0} seeds played on both subjects; {outcomes.Count:N0} plays failed.",
            "",
            "## By subject, operator, shape and check",
            ""
        };
        report.AddRange(counts.Select(pair => $"- {pair.Key}: {pair.Value:N0}"));
        report.Add("");
        report.Add("## Plays by subject, operator, shape and trigger");
        report.Add("");
        report.AddRange(coverage.Select(pair => $"- {pair.Key}: {pair.Value:N0}"));
        report.Add("");
        report.Add("Plans whose armed handler would sit on an upstream query or on PropertyChanged are barred by construction: the generator makes none, so none are excluded.");
        report.Add("");
        report.Add("## Failed plays, shrunk");
        report.Add("");
        report.AddRange(outcomes.Take(200).Select(outcome => $"- {outcome}"));
        if (outcomes.Count > 200)
            report.Add($"- and {outcomes.Count - 200:N0} more");
        return string.Join(Environment.NewLine, report);
    }
}
