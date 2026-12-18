namespace Epiforge.Extensions.Expressions.Tests;

/// <summary>
/// Records each report no handler marked as handled on the thread which raised it, as it becomes one, and fails the row which made it unless the row declared it expected, so that no report the library makes while a row runs goes unseen
/// </summary>
[TestClass]
public class UnhandledReports
{
    static readonly Type seams = typeof(ExpressionObserverOptions).Assembly.GetType("Epiforge.Extensions.Expressions.Observable.ObserverReportSeams")!;
    static readonly FieldInfo unhandling = seams.GetField("Unhandling", BindingFlags.Static | BindingFlags.NonPublic)!;
    static readonly FieldInfo unhandled = seams.GetField("Unhandled", BindingFlags.Static | BindingFlags.NonPublic)!;
    static readonly object gate = new();
    static readonly List<string> unexpected = [];
    static string? running;
    static string? lastRan;
    static Expectation? expecting;

    [AssemblyInitialize]
    public static void Initialize(TestContext context)
    {
        unhandling.SetValue(null, (Action<ObserverUnhandledExceptionEventArgs>)Record);
        Restore();
    }

    /// <summary>
    /// Puts back the seam on the thread pool's throw, which a row seeing that throw itself sets, a report being recorded already as it became one no handler marked as handled
    /// </summary>
    public static void Restore() =>
        unhandled.SetValue(null, (Action<Exception>)(_ => { }));

    [GlobalTestInitialize]
    public static void Begin(TestContext context)
    {
        lock (gate)
        {
            running = context.TestName;
            expecting = null;
        }
    }

    [GlobalTestCleanup]
    public static void End(TestContext context)
    {
        string[] found;
        lock (gate)
        {
            found = [.. unexpected];
            unexpected.Clear();
            lastRan = running;
            running = null;
            expecting = null;
        }
        if (found.Length > 0)
            throw new AssertFailedException($"{found.Length} report(s) no handler marked as handled, which the row did not declare: {string.Join(" ##### ", found)}");
    }

    /// <summary>
    /// Declares, for as long as the scope lives, that the row expects reports no handler marks as handled, each of which must satisfy <paramref name="each"/>, which sees the report whole (its exception, kind and subject), the scope keeping them for the row to assert on
    /// </summary>
    public static Expectation Expect(Func<ObserverUnhandledExceptionEventArgs, bool> each)
    {
        var expectation = new Expectation(each);
        lock (gate)
        {
            if (expecting is not null)
                throw new InvalidOperationException("a row declared a second expectation while its first was in effect");
            expecting = expectation;
        }
        return expectation;
    }

    static void Record(ObserverUnhandledExceptionEventArgs report)
    {
        lock (gate)
        {
            if (expecting is { } expectation && expectation.Each(report))
            {
                expectation.Kept.Add(report);
                return;
            }
            var described = $"{report.Kind} of {report.Subject ?? "no subject"}: {report.Exception}";
            unexpected.Add(running is null ? $"made while no row ran, after {lastRan ?? "none"}: {described}" : described);
        }
    }

    /// <summary>
    /// A row's declaration that it expects reports no handler marks as handled, in effect until disposed
    /// </summary>
    public sealed class Expectation(Func<ObserverUnhandledExceptionEventArgs, bool> each) :
        IDisposable
    {
        internal readonly Func<ObserverUnhandledExceptionEventArgs, bool> Each = each;
        internal readonly List<ObserverUnhandledExceptionEventArgs> Kept = [];

        /// <summary>
        /// Gets the reports recorded under the expectation, in the order they became ones no handler marked as handled
        /// </summary>
        public IReadOnlyList<ObserverUnhandledExceptionEventArgs> Reports
        {
            get
            {
                lock (gate)
                    return [.. Kept];
            }
        }

        public void Dispose()
        {
            lock (gate)
                if (expecting == this)
                    expecting = null;
        }
    }
}
