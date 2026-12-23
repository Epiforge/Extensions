namespace Epiforge.Extensions.Expressions.Observable;

/// <summary>
/// What a test can put in the way of a report no handler marked as handled
/// </summary>
static class ObserverReportSeams
{
    /// <summary>
    /// Done on the thread pool with the exception of a report no handler marked as handled, in place of throwing it there, so that a test can see the throw without ending its process
    /// </summary>
    internal static Action<Exception>? Unhandled = null;

    /// <summary>
    /// Done on the thread which raised a report with the report, as it is found to be one no handler marked as handled and before its exception is thrown on the thread pool, so that a test can tell which of its rows made it and what it was
    /// </summary>
    internal static Action<ObserverUnhandledExceptionEventArgs>? Unhandling = null;
}

/// <summary>
/// Marks the thread as inside a call into the library for the lifetime of the scope, keeping each report made on it until the outermost scope ends, when every one is raised, each for itself, in the order they were made
/// </summary>
/// <remarks>
/// A report made with no scope on the thread, and with no lock of the library held by it, is raised at once; one made while it holds such a lock is raised once it holds none. A report no handler marks as handled, or whose handler throws, has its exception thrown on the thread pool
/// </remarks>
readonly ref struct ObserverReports
{
    /// <summary>
    /// What a thread keeps until its outermost call into the library ends, in one object, so that a scope which keeps nothing finds that out in one read of the thread
    /// </summary>
    sealed class UntilTheEnd
    {
        /// <summary>
        /// The reports made on the thread and not raised yet
        /// </summary>
        internal List<ObserverUnhandledExceptionEventArgs>? Kept;
        /// <summary>
        /// What is to be done once the thread is inside no call into the library and holds none of its locks
        /// </summary>
        internal Queue<CarriedWork>? Outside;
        /// <summary>
        /// The engines whose made values the thread is counted as holding, until it leaves its outermost call into the library holding none of its locks
        /// </summary>
        internal readonly List<MadeValues> Touched = [];
    }

    [ThreadStatic]
    static int depth;
    /// <summary>
    /// How many of the library's locks the thread holds, a report being kept until it holds none, so that no handler of a report runs under one
    /// </summary>
    [ThreadStatic]
    static int locksHeld;
    [ThreadStatic]
    static UntilTheEnd? untilTheEnd;

    /// <summary>
    /// Gets how many calls into the library the thread is inside, one within another
    /// </summary>
    internal static int Depth =>
        depth;

    /// <summary>
    /// Gets whether the thread holds a lock of the library, under which nothing made again runs consumer code
    /// </summary>
    internal static bool HoldsLock =>
        locksHeld != 0;

    /// <summary>
    /// Gets whether the thread is inside a call into the library or holds one of its locks
    /// </summary>
    internal static bool IsInside =>
        depth != 0 || locksHeld != 0;

    /// <summary>
    /// Determines whether the call into the library the thread is inside has touched an engine, which therefore counts the thread
    /// </summary>
    internal static bool Counts(MadeValues values) =>
        untilTheEnd is { } ending && ending.Touched.Contains(values);

    /// <summary>
    /// Notes that the call into the library the thread is inside touches an engine, yielding whether it is the first time
    /// </summary>
    internal static bool IsFirstTouchOf(MadeValues values)
    {
        var touched = (untilTheEnd ??= new()).Touched;
        if (touched.Count > 0 && (ReferenceEquals(touched[0], values) || touched.Contains(values)))
            return false;
        touched.Add(values);
        return true;
    }

    /// <summary>
    /// Makes every engine which counts the thread a reader of the one of which the thread is about to read something, since what they evaluate can come to hold it
    /// </summary>
    internal static void Reads(MadeValues values)
    {
        var counting = untilTheEnd?.Touched;
        MadeValuesSeams.Read?.Invoke(counting is { Count: > 0 });
        if (counting is not null)
            for (var i = 0; i < counting.Count; ++i)
                values.AddReader(counting[i]);
    }

    /// <summary>
    /// Has something done once the thread, which holds a lock of the library, is inside no call into the library and holds none of its locks
    /// </summary>
    internal static void DoOutside(CarriedWork work) =>
        ((untilTheEnd ??= new()).Outside ??= new()).Enqueue(work);

    /// <summary>
    /// Does what was left to be done outside every call and lock, none of which throws here, and disposes of the made values nothing holds once the thread does not, then raises every report kept on the thread and sets again the interrupt it is owed
    /// </summary>
    static void Leave()
    {
        if (untilTheEnd is { } ending)
        {
            var touched = ending.Touched;
            if (touched.Count > 0 || ending.Outside is { Count: > 0 })
            {
                ++depth;
                try
                {
                    while (true)
                        if (ending.Outside is { Count: > 0 } left)
                            left.Dequeue().Do();
                        else if (touched.Count > 0)
                        {
                            var values = touched[^1];
                            touched.RemoveAt(touched.Count - 1);
                            values.Leave();
                        }
                        else
                            break;
                }
                finally
                {
                    --depth;
                }
            }
            RaiseKept(ending);
        }
        OwedInterrupts.Settle();
    }

    [Obsolete("a scope names the engine which counts the thread", true)]
    public ObserverReports() =>
        throw new NotSupportedException();

    /// <summary>
    /// Begins a scope in which the thread reads, makes and lets go of values for the engine whose values are specified, which counts it
    /// </summary>
    internal ObserverReports(MadeValues values) =>
        Begin(values);

    [SuppressMessage("Code Analysis", "CA1822: Mark members as static", Justification = "the using statement binds to an instance method, so a scope whose whole state is thread-static still cannot be static")]
    public void Dispose() =>
        End();

    /// <summary>
    /// Begins a scope where a scope of another kind marks the call, which <see cref="End"/> ends
    /// </summary>
    internal static void Begin(MadeValues? values)
    {
        ++depth;
        values?.TouchInside();
    }

    /// <summary>
    /// Ends a scope begun with <see cref="Begin(MadeValues?)"/>, raising every report kept on the thread where it is the outermost
    /// </summary>
    internal static void End()
    {
        if (--depth == 0 && locksHeld == 0)
            Leave();
    }

    /// <summary>
    /// Sets again the interrupt the thread is owed where it is inside no call into the library and holds none of its locks
    /// </summary>
    internal static void SettleInterruptOutside()
    {
        if (depth == 0 && locksHeld == 0)
            OwedInterrupts.Settle();
    }

    /// <summary>
    /// Counts a wait for a lock of the library as inside a call, so that an interrupt the wait goes on past is not set again on the thread while it waits, which would have the wait meet it at once, again and again, for as long as the lock is held
    /// </summary>
    internal static void BeginWait() =>
        ++depth;

    /// <summary>
    /// Ends a wait begun with <see cref="BeginWait"/>, setting again what the wait was owed where the thread is inside no call into the library and holds none of its locks
    /// </summary>
    internal static void EndWait()
    {
        --depth;
        SettleInterruptOutside();
    }

    /// <summary>
    /// Counts a lock of the library the thread has entered
    /// </summary>
    internal static void Locked() =>
        ++locksHeld;

    /// <summary>
    /// Counts a lock of the library the thread has exited, raising every report kept on the thread where it holds no other and is inside no call into the library
    /// </summary>
    internal static void Unlocked()
    {
        if (--locksHeld == 0 && depth == 0)
            Leave();
    }

    /// <summary>
    /// Raises a report on its observer; a handler which throws leaves it unhandled, thrown on the thread pool, save one an interrupt of the thread cut short, which the thread is owed, the report having reached it, so that an interrupt never ends the process through a report
    /// </summary>
    static void Raise(ObserverUnhandledExceptionEventArgs e)
    {
        var wasReporting = OwedInterrupts.BeginReport();
        try
        {
            using (OwedInterrupts.BeginConsumersCode())
                e.RaiseOnObserver();
        }
        catch (Exception ex)
        {
            e.Handled = OwedInterrupts.Owe(ex);
        }
        finally
        {
            OwedInterrupts.EndReport(wasReporting);
        }
        if (!e.Handled)
        {
            ObserverReportSeams.Unhandling?.Invoke(e);
            ThrowOnThreadPool(e.Exception);
        }
    }

    static void ThrowOnThreadPool(Exception unhandledException) =>
        ThreadPool.UnsafeQueueUserWorkItem(static exception =>
        {
            if (ObserverReportSeams.Unhandled is { } unhandled)
                unhandled(exception);
            else
                ExceptionDispatchInfo.Throw(exception);
        }, unhandledException, false);

    /// <summary>
    /// Throws on the thread pool, as an exception no handler of a report marked as handled, one caught where nothing is left for a report to name, unless it is the abort of the thread or an interrupt, which the thread is owed instead
    /// </summary>
    internal static void Unclaimed(Exception exception)
    {
        if (exception is not ThreadAbortException && !OwedInterrupts.IsInterrupt(exception))
            ThrowOnThreadPool(exception);
    }

    /// <summary>
    /// Raises every report kept on the thread, and every one made while doing so, in the order they were made
    /// </summary>
    internal static void RaiseKept()
    {
        if (untilTheEnd is { } ending)
            RaiseKept(ending);
    }

    [SuppressMessage("Code Analysis", "CA1508: Avoid dead conditional code", Justification = "raising a report can make another, which assigns the field, and the analyzer cannot see that")]
    static void RaiseKept(UntilTheEnd ending)
    {
        while (ending.Kept is { Count: > 0 } raising)
        {
            ending.Kept = null;
            for (var i = 0; i < raising.Count; ++i)
                Raise(raising[i]);
            raising.Clear();
            ending.Kept ??= raising;
        }
    }

    /// <summary>
    /// Raises every report kept on the thread where it holds no lock of the library, as a chain of handlers' changes is reported at the loop rather than once the outermost call ends; where it holds one, they are raised once it holds none, since a report runs consumer code (R2-1)
    /// </summary>
    internal static void RaiseKeptAtTheLoop()
    {
        if (locksHeld == 0)
            RaiseKept();
    }

    /// <summary>
    /// Reports an exception the library caught rather than let it leave a change, at once where the thread is inside no call into the library, and otherwise once its outermost call ends; the abort of the thread is no exception the library catches, and is not reported; nor is an interrupt of the thread, which is a signal to whoever runs it rather than a fault of what was waiting, and which the thread is owed instead, save where a handler throws one again once its thread has met it, which is a fault of the handler like any other
    /// </summary>
    internal static void Report(ObserverUnhandledExceptionEventArgs e)
    {
        if (e.Exception is ThreadAbortException || e.Exception.InnerException is ThreadAbortException)
            return;
        if (e.Kind is ObserverFaultKind.ConsumerHandler ? OwedInterrupts.OweHandlers(e.Exception) : OwedInterrupts.IsInterrupt(e.Exception))
            return;
        if (depth == 0 && locksHeld == 0)
        {
            Raise(e);
            return;
        }
        ((untilTheEnd ??= new()).Kept ??= []).Add(e);
    }
}
