namespace Epiforge.Extensions.Expressions.Tests;

/// <summary>
/// What a row's own code throws on purpose, of one kind of report, kept as it is thrown along with the subjects it may be reported with, so that the row can declare its reports exactly and assert that each throw was reported once and none reached the caller
/// </summary>
sealed class ThrownOnPurpose(ObserverFaultKind kind)
{
    readonly List<Exception> thrown = [];
    readonly List<object?> subjects = [];
    readonly Dictionary<Exception, object?> thrownBy = new(ReferenceEqualityComparer.Instance);

    /// <summary>
    /// Gets what was thrown so far, in the order it was thrown
    /// </summary>
    public IReadOnlyList<Exception> Thrown
    {
        get
        {
            lock (thrown)
                return [.. thrown];
        }
    }

    /// <summary>
    /// Keeps <paramref name="exception"/> as thrown on purpose and gives it back to be thrown
    /// </summary>
    public T Keep<T>(T exception)
        where T : Exception
    {
        lock (thrown)
            thrown.Add(exception);
        return exception;
    }

    /// <summary>
    /// Keeps <paramref name="exception"/> as thrown on purpose by <paramref name="subject"/>, which a report of it must have as its subject, and gives it back to be thrown
    /// </summary>
    public T Keep<T>(T exception, object? subject)
        where T : Exception
    {
        lock (thrown)
        {
            thrown.Add(exception);
            thrownBy[exception] = subject;
        }
        return exception;
    }

    /// <summary>
    /// Takes <paramref name="subject"/> as one a report of what was thrown may have
    /// </summary>
    public void About(object? subject)
    {
        lock (thrown)
            subjects.Add(subject);
    }

    /// <summary>
    /// Takes the target of <paramref name="handler"/>, which a report of what a consumer's handler threw has as its subject, as one a report may have, and gives the handler back
    /// </summary>
    public T Handler<T>(T handler)
        where T : Delegate
    {
        About(handler.Target);
        return handler;
    }

    /// <summary>
    /// Declares that the row expects every report no handler marks as handled to be of this kind, of an exception kept here, with the subject it was kept with or, where it was kept with none, a subject taken here
    /// </summary>
    public UnhandledReports.Expectation Expect() =>
        UnhandledReports.Expect(report =>
        {
            lock (thrown)
            {
                if (report.Kind != kind || !thrown.Contains(report.Exception))
                    return false;
                if (thrownBy.TryGetValue(report.Exception, out var thrower))
                    return IsSubject(thrower, report.Subject);
                return subjects.Any(subject => IsSubject(subject, report.Subject));
            }
        });

    static bool IsSubject(object? subject, object? reported) =>
        ReferenceEquals(subject, reported) || subject is not null && subject.GetType().IsValueType && subject.Equals(reported);

    /// <summary>
    /// Asserts that something was thrown on purpose so far (as often as <paramref name="count"/> says, where given), that <paramref name="reached"/>, what the call <paramref name="call"/> threw, is nothing, and that what was thrown was each reported once under <paramref name="expected"/>
    /// </summary>
    public void AssertReported(UnhandledReports.Expectation expected, Exception? reached, string call, int? count = null)
    {
        var all = Thrown;
        if (count is { } times)
            Assert.AreEqual(times, all.Count, $"what the row throws on purpose was not thrown as often as {call} asks, so this row does not try what it is for");
        else
            Assert.AreNotEqual(0, all.Count, $"nothing the row throws on purpose was thrown in {call}, so this row does not try what it is for");
        Assert.IsNull(reached, $"{call} threw {reached?.GetType().Name}: {reached?.Message}");
        CollectionAssert.AreEquivalent(all.ToList(), expected.Reports.Select(report => report.Exception).ToList(), $"what was thrown on purpose in {call} was not each reported once, as {kind} with the subject the row declares");
    }
}
