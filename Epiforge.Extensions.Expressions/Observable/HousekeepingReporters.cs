namespace Epiforge.Extensions.Expressions.Observable;

/// <summary>
/// What builds observations for its own work, to which an observation it built reports the housekeeping it meets rather than to its expression observer, each observer class owning the reports of what it builds (R2-3)
/// </summary>
interface IHousekeepingReporter
{
    /// <summary>
    /// Gets what work under way for this reporter is to report through as it ends, by when this reporter may have nothing left to report through where it reports through something else
    /// </summary>
    IHousekeepingReporter Lasting =>
        this;

    /// <summary>
    /// Reports an exception of housekeeping, of the kind and about the subject specified, met by work done for this reporter
    /// </summary>
    void ReportHousekeeping(Exception exception, ObserverFaultKind kind, object? subject);
}

/// <summary>
/// Marks the thread as about to build an observation for a reporter, which the next observation begun on the thread takes as its owner, so that it reports its housekeeping to that reporter, and housekeeping met while building it which has nothing yet to report through goes there as well; an observation consumer code begins while that one is built is the consumer's own and takes no owner
/// </summary>
readonly ref struct BuildingFor
{
    [ThreadStatic]
    internal static IHousekeepingReporter? current;

    [ThreadStatic]
    internal static bool armed;

    readonly IHousekeepingReporter? previous;
    readonly bool previouslyArmed;

    public BuildingFor(IHousekeepingReporter reporter) :
        this(reporter, true)
    {
    }

    BuildingFor(IHousekeepingReporter reporter, bool arms)
    {
        previous = current;
        previouslyArmed = armed;
        current = reporter;
        armed = arms;
    }

    /// <summary>
    /// Marks the thread as releasing an observation for a reporter for the lifetime of the scope, so that housekeeping met tearing down what has nothing left to report through goes to that reporter; no observation begun meanwhile takes it as its owner
    /// </summary>
    internal static BuildingFor Releasing(IHousekeepingReporter reporter) =>
        new(reporter, false);

    /// <summary>
    /// Gets what housekeeping met while building an observation which has nothing yet to report through goes to, or <see langword="null"/> where the thread is building none
    /// </summary>
    internal static IHousekeepingReporter? Current =>
        current;

    /// <summary>
    /// Gets the reporter the observation being built reports its housekeeping to, or <see langword="null"/> where it is the consumer's own and reports on its expression observer
    /// </summary>
    internal static IHousekeepingReporter? Owner =>
        current is ConsumerBuildReports ? null : current;

    public void Dispose()
    {
        current = previous;
        armed = previouslyArmed;
    }
}

/// <summary>
/// Marks the thread as building an observation for the lifetime of the scope: one a reporter asked for takes that reporter as its owner, and one the consumer asked for keeps what housekeeping its build meets before it exists, to be reported on its expression observer naming it once it does
/// </summary>
readonly ref struct BuildingObservation
{
    public BuildingObservation()
    {
        previous = BuildingFor.current;
        previouslyArmed = BuildingFor.armed;
        var owner = previouslyArmed ? previous : null;
        BuildingFor.armed = false;
        BuildingFor.current = owner ?? ConsumerBuildReports.Instance;
        mark = owner is null ? ConsumerBuildReports.Count : -1;
    }

    readonly int mark;
    readonly IHousekeepingReporter? previous;
    readonly bool previouslyArmed;

    /// <summary>
    /// Reports what housekeeping the build of the consumer's observation specified met before the observation existed, on the expression observer specified naming the observation, and yields the observation
    /// </summary>
    public TObservation Reported<TObservation>(ExpressionObserver observer, TObservation observation)
        where TObservation : IObservableExpression
    {
        if (mark >= 0 && ConsumerBuildReports.Take(mark) is { } kept)
            foreach (var (exception, kind, subject) in kept)
                observer.Report(exception, kind, subject, observation);
        return observation;
    }

    public void Dispose()
    {
        if (mark >= 0)
            ConsumerBuildReports.Take(mark);
        BuildingFor.current = previous;
        BuildingFor.armed = previouslyArmed;
    }
}

/// <summary>
/// Keeps, for each thread, what housekeeping the builds of consumers' observations meet before the observations exist
/// </summary>
sealed class ConsumerBuildReports :
    IHousekeepingReporter
{
    ConsumerBuildReports()
    {
    }

    [ThreadStatic]
    static List<(Exception Exception, ObserverFaultKind Kind, object? Subject)>? kept;

    internal static readonly ConsumerBuildReports Instance = new();

    internal static int Count =>
        kept?.Count ?? 0;

    public void ReportHousekeeping(Exception exception, ObserverFaultKind kind, object? subject) =>
        (kept ??= []).Add((exception, kind, subject));

    /// <summary>
    /// Takes what was kept from the mark specified on, or yields <see langword="null"/> where nothing was
    /// </summary>
    internal static (Exception Exception, ObserverFaultKind Kind, object? Subject)[]? Take(int mark)
    {
        if (kept is not { } list || list.Count <= mark)
            return null;
        var taken = list.GetRange(mark, list.Count - mark).ToArray();
        list.RemoveRange(mark, list.Count - mark);
        return taken;
    }
}
