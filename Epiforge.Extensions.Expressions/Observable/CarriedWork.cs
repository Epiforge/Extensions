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
    /// Reports the work as given up, an interrupt having ended it every time it was done, however many the limit specified is, so that what it leaves undone is known of
    /// </summary>
    internal void GiveUp(int limit) =>
        reporter.ReportHousekeeping(new InvalidOperationException($"An interrupt of a thread ended something the library was doing again after another had, {limit} times in a row, so it was given up and is left undone: where it was letting go of something, as a disposal does, a source may keep a handler and a value made may never be disposed of, for good, and otherwise a query or an observation may not show what its sources hold until they next change"), ObserverFaultKind.LibraryDefect, null);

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
        catch (ThreadInterruptedException ex) when (OwedInterrupts.Owe(ex))
        {
            values.Owed!.Owe(reporter, work);
        }
        catch (Exception ex) when (ex is not ThreadAbortException)
        {
            var (kind, subject) = HousekeepingFaults.RoleOf(ex, ObserverFaultKind.LibraryDefect);
            reporter.ReportHousekeeping(ex, kind, subject);
        }
    }
}
