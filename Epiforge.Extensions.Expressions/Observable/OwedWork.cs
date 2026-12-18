namespace Epiforge.Extensions.Expressions.Observable;

/// <summary>
/// Where a test may act as work is owed, which nothing but a test sets
/// </summary>
static class OwedWorkSeams
{
    /// <summary>
    /// Done by the thread which has just recorded something as owed, holding no lock of what is owed
    /// </summary>
    internal static Action? Recorded = null;
}

/// <summary>
/// What interrupts of threads kept an engine's observations from doing, each handler a source was to add or remove and each evaluation, done again by the next thread to use the engine which is owed no interrupt itself, so that none is waited for again by the thread which was interrupted as it waited
/// </summary>
sealed class OwedWork :
    IHousekeepingReporter
{
    internal OwedWork(MadeValues values)
    {
        this.values = values;
        values.Owed = this;
    }

    readonly MadeValues values;
#if IS_NET_9_0_OR_GREATER
    readonly Lock access = new();
#else
    readonly object access = new();
#endif
    int count;
    /// <summary>
    /// The work of each engine which owes any, weakly, so that one which is used no longer is not kept; only touched under its lock
    /// </summary>
    static readonly List<WeakReference<OwedWork>> owing = [];
    /// <summary>
    /// How many are in <see cref="owing"/>, so that a read where nothing is owed anywhere costs a look at it
    /// </summary>
    static int owingCount;
    /// <summary>
    /// The engine's work the thread has left to be done once it holds no lock of the library
    /// </summary>
    [ThreadStatic]
    static OwedWork? left;
    /// <summary>
    /// How many times in a row what the thread is doing has been owed, so that what it owes again meanwhile is known to have been owed that often and once more
    /// </summary>
    [ThreadStatic]
    static int times;
    /// <summary>
    /// How many times in a row work is owed before it is given up, as work which throws a new interrupt of its own each time it is done would otherwise be done at every use of the engine for good; giving it up is reported
    /// </summary>
    const int limit = 64;
    List<(CarriedWork Work, long Order, int Times)>? owed;

    /// <summary>
    /// Gets whether the thread is doing what is owed, whatever use of the library has it do so, during which no consumer's synchronization callback is called, as one which waits for a thread needing a lock the user of the library holds would never return
    /// </summary>
    internal static bool IsDoing =>
        times != 0;

    /// <summary>
    /// Has an action left for later by what the thread is doing count as what is owed when it is done, where that is what the thread is doing
    /// </summary>
    internal static Action Continuing(Action action) =>
        times == 0 ? action : Continuing(action, times);

    static Action Continuing(Action action, int continuing) =>
        () =>
        {
            var outer = times;
            times = continuing;
            try
            {
                action();
            }
            finally
            {
                times = outer;
            }
        };

    /// <summary>
    /// Records something to be done again, which records itself again where another interrupt ends it, and whose faults are reported through the reporter specified
    /// </summary>
    internal void Owe(IHousekeepingReporter reporter, Action work) =>
        Owe(reporter, work, 0);

    /// <summary>
    /// Records something as <see cref="Owe(IHousekeepingReporter, Action)"/> does, to be done after everything of a lower order owed with it, as what a query is told is after what the queries it is built over are
    /// </summary>
    internal void Owe(IHousekeepingReporter reporter, Action work, long order) =>
        Owe((new CarriedWork(values, reporter, work), order, times + 1));

    void Owe((CarriedWork Work, long Order, int Times) work)
    {
        if (work.Times > limit)
        {
            work.Work.GiveUp(limit);
            return;
        }
        using (OwedInterrupts.EnterLeaf(access))
        {
            (owed ??= []).Add(work);
            if (owed.Count == 1)
                using (OwedInterrupts.EnterLeaf(owing))
                {
                    owing.Add(new(this));
                    Volatile.Write(ref owingCount, owing.Count);
                }
            Volatile.Write(ref count, owed.Count);
        }
        OwedWorkSeams.Recorded?.Invoke();
    }

    /// <summary>
    /// Does again, as the engine is about to be read, whatever is owed by it and by every other whose queries and observations its own read, themselves or through yet others, as <see cref="TryAgain"/> does, so that what is read is what the changes made so far leave
    /// </summary>
    internal void TryAgainToRead()
    {
        if (Volatile.Read(ref owingCount) != 0)
            TryAgainThroughOthers();
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    void TryAgainThroughOthers()
    {
        using var reports = new ObserverReports(values);
        List<OwedWork>? others = null;
        using (OwedInterrupts.EnterLeaf(owing))
        {
            for (var i = owing.Count - 1; i >= 0; --i)
                if (!owing[i].TryGetTarget(out var work))
                    owing.RemoveAt(i);
                else if (!ReferenceEquals(work, this))
                    (others ??= []).Add(work);
            Volatile.Write(ref owingCount, owing.Count);
        }
        for (var i = (others?.Count ?? 0) - 1; i >= 0; --i)
            if (others![i].values.IsReadBy(values))
                others[i].TryAgain();
        TryAgain();
    }

    /// <summary>
    /// Does again whatever is owed, unless the calling thread is owed an interrupt itself, and once the thread holds no lock of the library where it holds one, since doing it runs consumer code
    /// </summary>
    internal void TryAgain()
    {
        if (Volatile.Read(ref count) != 0)
            DoOwedOutsideLocks();
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    void DoOwedOutsideLocks()
    {
        if (!ObserverReports.HoldsLock)
        {
            DoOwed();
            return;
        }
        if (OwedInterrupts.IsOwed || ReferenceEquals(left, this))
            return;
        left = this;
        ObserverReports.DoOutside(new(values, this, () =>
        {
            left = null;
            DoOwed();
        }));
    }

    /// <summary>
    /// Takes what doing what is owed threw past everything done, which only a defect of the library here can cause, and which names nothing
    /// </summary>
    void IHousekeepingReporter.ReportHousekeeping(Exception exception, ObserverFaultKind kind, object? subject) =>
        ObserverReports.Unclaimed(exception);

    void DoOwed()
    {
        using var reports = new ObserverReports(values);
        List<(CarriedWork Work, long Order, int Times)>? taken;
        using (OwedInterrupts.EnterLeaf(access))
        {
            taken = owed;
            owed = null;
            if (taken is not null)
                using (OwedInterrupts.EnterLeaf(owing))
                {
                    owing.RemoveAll(each => !each.TryGetTarget(out var work) || ReferenceEquals(work, this));
                    Volatile.Write(ref owingCount, owing.Count);
                }
            Volatile.Write(ref count, 0);
        }
        if (taken is null)
            return;
        var inOrder = taken.Count == 1 ? taken : taken.OrderBy(work => work.Order).ToList();
        var outer = times;
        var done = 0;
        try
        {
            for (; done < inOrder.Count && !OwedInterrupts.IsOwed; ++done)
            {
                times = inOrder[done].Times;
                inOrder[done].Work.Do();
            }
        }
        finally
        {
            times = outer;
            for (; done < inOrder.Count; ++done)
                Owe(inOrder[done]);
        }
    }
}
