namespace Epiforge.Extensions.Expressions.Observable;

/// <summary>
/// Work one call into the library leaves for another to do, with the made values of the engine it is done for, which counts the thread as it does it, and what its faults are reported through, so that whatever it throws is reported as the fault of whoever left it and never reaches the call which happens to do it
/// </summary>
readonly struct CarriedWork(MadeValues values, IHousekeepingReporter reporter, Action work)
{
    readonly IHousekeepingReporter reporter = reporter;
    readonly MadeValues values = values;
    readonly Action work = work;

    /// <summary>
    /// Does the work, which throws nothing here but the abort of the thread
    /// </summary>
    internal void Do()
    {
        using var reports = new ObserverReports(values);
        using var unrefused = StackRoom.RefuseNothing();
        try
        {
            work();
        }
        catch (Exception ex) when (ex is not ThreadAbortException)
        {
            var (kind, subject) = HousekeepingFaults.RoleOf(ex, ObserverFaultKind.LibraryDefect);
            reporter.ReportHousekeeping(ex, kind, subject);
        }
    }
}
