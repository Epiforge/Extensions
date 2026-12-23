namespace Epiforge.Extensions.Expressions.Observable;

/// <summary>
/// Keeps the threads which have waited longer than a moment for one of the library's locks, each with those it holds of the locks the others wait for, so that a wait closing a cycle is found and reported while the threads in it go on waiting; nothing here is touched by an entry which does not wait
/// </summary>
static class LockWaits
{
    /// <summary>
    /// A cycle found, as the references and numbers read while the table was held, described and written to the log on the thread pool so that no code the library does not own runs on a thread of the cycle or under the table's lock
    /// </summary>
    sealed class Cycle(int[] threadIds, string?[] threadNames, ILockOwner?[] owners, LockKind[] kinds)
    {
        static string Describe(LockKind kind, ILockOwner? owner)
        {
            var lockName = kind switch
            {
                LockKind.Access => "access lock",
                LockKind.Cache => "cache lock",
                LockKind.Change => "change lock",
                LockKind.Children => "children lock",
                LockKind.Lifetime => "lifetime lock",
                LockKind.Registry => "registry lock",
                LockKind.Subscription => "subscription lock",
                _ => "synchronization root"
            };
            if (owner is null)
                return $"a {lockName}";
            string described;
            try
            {
                described = owner.ToString() ?? string.Empty;
            }
            catch (Exception ex)
            {
                described = $"an object whose description threw {ex.GetType().Name}";
            }
            return $"the {lockName} of {described}";
        }

        internal void Publish()
        {
            var threads = new string[threadIds.Length];
            for (var i = 0; i < threads.Length; ++i)
            {
                var held = i == 0 ? threads.Length - 1 : i - 1;
                threads[i] = $"thread {threadIds[i]}{(threadNames[i] is { } name ? $" ({name})" : string.Empty)} holds {Describe(kinds[held], owners[held])} and waits for {Describe(kinds[i], owners[i])}";
            }
            var cycle = string.Join("; ", threads);
            var loggers = new List<ILogger>();
            foreach (var owner in owners)
                if (owner?.DeadlockLogger is { } logger && !loggers.Exists(known => ReferenceEquals(known, logger)))
                    loggers.Add(logger);
            foreach (var logger in loggers)
                logger.LogCritical(EventIds.Epiforge_Extensions_Expressions_QueriesDeadlocked, "Threads are deadlocked on locks of the library, each waiting for a lock the next holds: {Cycle}", cycle);
        }

        /// <summary>
        /// Gets what reports for the cycle, which is the first of its owners which reports, where any does
        /// </summary>
        internal IHousekeepingReporter? Reporter
        {
            get
            {
                foreach (var owner in owners)
                    if (owner is IHousekeepingReporter reporter)
                        return reporter;
                return null;
            }
        }
    }

    /// <summary>
    /// A thread waiting for a lock, with the other waiting threads whose locks it holds, and the cycle it was last reported in while it has waited for this lock
    /// </summary>
    sealed class Waiter(Thread thread)
    {
        /// <summary>
        /// Whether this waiter is in the table, so that a thread which waits again while it waits, as one pumping messages in a wait can, waits with a waiter of its own and leaves the first as it stands
        /// </summary>
        internal bool IsEnlisted;
        /// <summary>
        /// The other waiting threads for whose locks this one is the holder, which only this one can tell and which stays true while it waits, since a waiting thread lets go of nothing, and while they wait, since each is taken out of every claim as it leaves the table
        /// </summary>
        internal readonly List<Waiter> Claims = [];
        internal LockKind Kind;
        internal ILockOwner? Owner;
        internal Cycle? ReportedIn;
#if IS_NET_9_0_OR_GREATER
        internal Lock? WaitedLock;
#endif
        internal object? WaitedMonitor;

        internal int ThreadId =>
            thread.ManagedThreadId;

        internal string? ThreadName =>
            thread.Name;

        internal bool IsWaitedHeldByCurrentThread =>
#if IS_NET_9_0_OR_GREATER
            WaitedLock is { } waitedLock ? waitedLock.IsHeldByCurrentThread :
#endif
            Monitor.IsEntered(WaitedMonitor!);

        internal void Clear()
        {
            Claims.Clear();
            IsEnlisted = false;
            Owner = null;
            ReportedIn = null;
#if IS_NET_9_0_OR_GREATER
            WaitedLock = null;
#endif
            WaitedMonitor = null;
        }
    }

    /// <summary>
    /// How long, in milliseconds, a thread waits for a lock before it is entered in the table, so that ordinary contention resolves within the runtime's own wait and never touches the table
    /// </summary>
    const int publishAfter = 20;

    /// <summary>
    /// How long, in milliseconds, a thread entered in the table waits for its lock before it looks for a cycle again
    /// </summary>
    const int slice = 50;

    /// <summary>
    /// Whether a thread holds the table, which is held only for reading and writing it and waited for only by yielding, since a wait which sleeps can be interrupted, and an interruption of a thread leaving the table would leave its entry behind
    /// </summary>
    static int tableHeld;
    static readonly List<Waiter> waiting = [];

    [ThreadStatic]
    static Waiter? currentWaiter;

    /// <summary>
    /// Looks for a cycle through the specified waiter: the thread holding the lock each waits for, found by the claims each made for itself, until the walk returns to the start, which is a cycle, or meets a lock no waiting thread claims, or a thread already passed, which is a cycle the start is not in and which its own threads find
    /// </summary>
    static List<Waiter>? FindCycleWithAccess(Waiter start)
    {
        List<Waiter>? members = null;
        var current = start;
        while (true)
        {
            Waiter? holder = null;
            foreach (var other in waiting)
                if (other.Claims.Contains(current))
                {
                    holder = other;
                    break;
                }
            if (holder is null)
                return null;
            if (ReferenceEquals(holder, start))
                return members ?? [start];
            if (members is null)
                members = [start];
            else if (members.Contains(holder))
                return null;
            members.Add(holder);
            current = holder;
        }
    }

    /// <summary>
    /// Records, for the specified waiter, the other waiting threads whose locks its thread holds
    /// </summary>
    static void RefreshClaimsWithAccess(Waiter waiter)
    {
        waiter.Claims.Clear();
        foreach (var other in waiting)
            if (!ReferenceEquals(other, waiter) && other.IsWaitedHeldByCurrentThread)
                waiter.Claims.Add(other);
    }

    /// <summary>
    /// Finds a cycle through the specified waiter not yet reported as it stands, marking its threads as reported in it, and captures what describing it needs
    /// </summary>
    static Cycle? TakeUnreportedCycleWithAccess(Waiter waiter)
    {
        RefreshClaimsWithAccess(waiter);
        if (FindCycleWithAccess(waiter) is not { } members)
            return null;
        var reportedIn = members[0].ReportedIn;
        if (reportedIn is not null && members.TrueForAll(member => ReferenceEquals(member.ReportedIn, reportedIn)))
            return null;
        var threadIds = new int[members.Count];
        var threadNames = new string?[members.Count];
        var owners = new ILockOwner?[members.Count];
        var kinds = new LockKind[members.Count];
        for (var i = 0; i < members.Count; ++i)
        {
            var member = members[i];
            threadIds[i] = member.ThreadId;
            threadNames[i] = member.ThreadName;
            owners[i] = member.Owner;
            kinds[i] = member.Kind;
        }
        var cycle = new Cycle(threadIds, threadNames, owners, kinds);
        foreach (var member in members)
            member.ReportedIn = cycle;
        return cycle;
    }

#if IS_NET_9_0_OR_GREATER
    /// <summary>
    /// Waits for the specified lock, which another thread holds, reporting each cycle of waits it closes until the lock is entered; the thread leaves the table however the wait ends, and an interrupt ends it unless the caller or the lock's owner has the thread wait past it, as a lock of no owner does, being one of what observations listen through or share
    /// </summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    internal static void Wait(Lock waited, ILockOwner? owner, LockKind kind, bool waitsPastInterrupts = false)
    {
        waitsPastInterrupts |= owner is not { WaitsPastInterrupts: false };
        ObserverReports.BeginWait();
        try
        {
            WaitInside(waited, owner, kind, waitsPastInterrupts);
        }
        finally
        {
            ObserverReports.EndWait();
        }
    }

    static void WaitInside(Lock waited, ILockOwner? owner, LockKind kind, bool waitsPastInterrupts)
    {
        if (TryEnter(waited, publishAfter, waitsPastInterrupts))
            return;
        var waiter = TakeWaiter();
        waiter.WaitedLock = waited;
        try
        {
            Enlist(waiter, owner, kind);
            while (!TryEnter(waited, slice, waitsPastInterrupts))
                LookForCycle(waiter);
        }
        finally
        {
            Withdraw(waiter);
        }
    }
#endif

    /// <summary>
    /// Waits for the specified monitor, which another thread holds, reporting each cycle of waits it closes until the monitor is entered; the thread leaves the table however the wait ends, and an interrupt ends it unless the caller or the lock's owner has the thread wait past it, as a lock of no owner does, being one of what observations listen through or share
    /// </summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    internal static void Wait(object waited, ILockOwner? owner, LockKind kind, bool waitsPastInterrupts = false)
    {
        waitsPastInterrupts |= owner is not { WaitsPastInterrupts: false };
        ObserverReports.BeginWait();
        try
        {
            WaitInside(waited, owner, kind, waitsPastInterrupts);
        }
        finally
        {
            ObserverReports.EndWait();
        }
    }

    static void WaitInside(object waited, ILockOwner? owner, LockKind kind, bool waitsPastInterrupts)
    {
        if (kind is LockKind.SyncRoot)
        {
            using var waiting = Query.TurnWaits.BeginOutside(waited, true);
            WaitListed(waited, owner, kind, waitsPastInterrupts);
        }
        else
            WaitListed(waited, owner, kind, waitsPastInterrupts);
    }

    static void WaitListed(object waited, ILockOwner? owner, LockKind kind, bool waitsPastInterrupts)
    {
        if (TryEnter(waited, publishAfter, waitsPastInterrupts))
            return;
        var waiter = TakeWaiter();
        waiter.WaitedMonitor = waited;
        try
        {
            Enlist(waiter, owner, kind);
            while (!TryEnter(waited, slice, waitsPastInterrupts))
                LookForCycle(waiter);
        }
        finally
        {
            Withdraw(waiter);
        }
    }

#if IS_NET_9_0_OR_GREATER
    /// <summary>
    /// Waits for the specified lock for as long as specified, an interrupt ending the wait as if that time had passed, and being owed, where the thread waits past it
    /// </summary>
    static bool TryEnter(Lock waited, int milliseconds, bool waitsPastInterrupts)
    {
        try
        {
            return waited.TryEnter(milliseconds);
        }
        catch (ThreadInterruptedException ex) when (waitsPastInterrupts)
        {
            OwedInterrupts.Owe(ex);
            return false;
        }
    }
#endif

    /// <summary>
    /// Waits for the specified monitor for as long as specified, an interrupt ending the wait as if that time had passed, and being owed, where the thread waits past it
    /// </summary>
    static bool TryEnter(object waited, int milliseconds, bool waitsPastInterrupts)
    {
        try
        {
            return Monitor.TryEnter(waited, milliseconds);
        }
        catch (ThreadInterruptedException ex) when (waitsPastInterrupts)
        {
            OwedInterrupts.Owe(ex);
            return false;
        }
    }

    static void EnterTable()
    {
        while (Interlocked.CompareExchange(ref tableHeld, 1, 0) != 0)
            Thread.Yield();
    }

    static void Enlist(Waiter waiter, ILockOwner? owner, LockKind kind)
    {
        EnterTable();
        try
        {
            waiter.Owner = owner;
            waiter.Kind = kind;
            waiter.IsEnlisted = true;
            waiting.Add(waiter);
        }
        finally
        {
            ExitTable();
        }
    }

    static void ExitTable() =>
        Volatile.Write(ref tableHeld, 0);

    static void LookForCycle(Waiter waiter)
    {
        Cycle? cycle;
        EnterTable();
        try
        {
            cycle = TakeUnreportedCycleWithAccess(waiter);
        }
        finally
        {
            ExitTable();
        }
        if (cycle is not null)
            ThreadPool.UnsafeQueueUserWorkItem(static found => OwedInterrupts.HandedOff(found, static found => found.Publish(), false, found.Reporter), cycle, false);
    }

    /// <summary>
    /// Takes the specified waiter out of the table with its claims and the mark of the cycle it was reported in, so that nothing it recorded outlives its wait and a later wait of its thread is reported afresh
    /// </summary>
    static void Withdraw(Waiter waiter)
    {
        EnterTable();
        try
        {
            waiting.Remove(waiter);
            foreach (var other in waiting)
                other.Claims.Remove(waiter);
            waiter.Clear();
        }
        finally
        {
            ExitTable();
        }
    }

    /// <summary>
    /// Takes the calling thread's waiter, or a waiter of its own where the thread waits again while its waiter is in the table
    /// </summary>
    static Waiter TakeWaiter()
    {
        var waiter = currentWaiter ??= new(Thread.CurrentThread);
        return waiter.IsEnlisted ? new(Thread.CurrentThread) : waiter;
    }
}
