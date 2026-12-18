namespace Epiforge.Extensions.Expressions.Observable;

/// <summary>
/// Enters the library's locks by trying each once, and only where another thread holds it waiting where the wait can be seen, so that a wait closing a cycle among the library's locks is found and reported while an uncontended entry does nothing more than a lock statement
/// </summary>
static class ObservedLock
{
    /// <summary>
    /// Holds a monitor entered through <see cref="Enter(object, ILockOwner?, LockKind)"/> until disposed of
    /// </summary>
    internal readonly ref struct MonitorScope
    {
        internal MonitorScope(object monitor) =>
            this.monitor = monitor;

        readonly object monitor;

        public void Dispose()
        {
            Monitor.Exit(monitor);
            ObserverReports.Unlocked();
        }
    }

#if IS_NET_9_0_OR_GREATER
    /// <summary>
    /// Holds a lock entered through <see cref="Enter(Lock, ILockOwner?, LockKind)"/> until disposed of
    /// </summary>
    internal readonly ref struct LockScope
    {
        internal LockScope(Lock held) =>
            this.held = held;

        readonly Lock held;

        public void Dispose()
        {
            held.Exit();
            ObserverReports.Unlocked();
        }
    }

    /// <summary>
    /// Enters the specified lock, holding it until the returned scope is disposed of
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static LockScope Enter(Lock held, ILockOwner? owner, LockKind kind)
    {
        EnterHeld(held, owner, kind);
        ObserverReports.Locked();
        return new(held);
    }

    /// <summary>
    /// Enters the specified lock, which the caller exits
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void EnterHeld(Lock held, ILockOwner? owner, LockKind kind)
    {
        if (!held.TryEnter())
            LockWaits.Wait(held, owner, kind);
    }

    /// <summary>
    /// Enters the specified lock as <see cref="Enter(Lock, ILockOwner?, LockKind)"/> does, except that an interrupt is owed and the wait goes on, for what would be left undone for good were the wait given up
    /// </summary>
    internal static LockScope EnterPastInterrupts(Lock held, ILockOwner? owner, LockKind kind)
    {
        EnterHeldPastInterrupts(held, owner, kind);
        ObserverReports.Locked();
        return new(held);
    }

    static void EnterHeldPastInterrupts(Lock held, ILockOwner? owner, LockKind kind)
    {
        if (!held.TryEnter())
            LockWaits.Wait(held, owner, kind, true);
    }

    /// <summary>
    /// Enters the specified lock as <see cref="Enter(Lock, ILockOwner?, LockKind)"/> does, yielding whether it was entered, which it is not where an interrupt ended the wait; the interrupt is then owed, and the caller has what it came to do done when the engine is next used, so that the thread leaves at once and what a disposal is to let go of is let go of
    /// </summary>
    internal static bool TryEnterUninterrupted(Lock held, ILockOwner? owner, LockKind kind, out LockScope entered)
    {
        try
        {
            entered = Enter(held, owner, kind);
            return true;
        }
        catch (ThreadInterruptedException ex) when (OwedInterrupts.Owe(ex))
        {
            entered = default;
            return false;
        }
    }
#endif

    /// <summary>
    /// Enters the specified monitor, holding it until the returned scope is disposed of
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static MonitorScope Enter(object monitor, ILockOwner? owner, LockKind kind)
    {
        EnterHeld(monitor, owner, kind);
        ObserverReports.Locked();
        return new(monitor);
    }

    /// <summary>
    /// Enters the specified monitor, which the caller exits
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void EnterHeld(object monitor, ILockOwner? owner, LockKind kind)
    {
        if (!Monitor.TryEnter(monitor))
            LockWaits.Wait(monitor, owner, kind);
    }

    /// <summary>
    /// Enters the specified monitor as <see cref="Enter(object, ILockOwner?, LockKind)"/> does, except that an interrupt is owed and the wait goes on, for what would be left undone for good were the wait given up
    /// </summary>
    internal static MonitorScope EnterPastInterrupts(object monitor, ILockOwner? owner, LockKind kind)
    {
        EnterHeldPastInterrupts(monitor, owner, kind);
        ObserverReports.Locked();
        return new(monitor);
    }

    static void EnterHeldPastInterrupts(object monitor, ILockOwner? owner, LockKind kind)
    {
        if (!Monitor.TryEnter(monitor))
            LockWaits.Wait(monitor, owner, kind, true);
    }

    /// <summary>
    /// Enters the specified monitor as <see cref="Enter(object, ILockOwner?, LockKind)"/> does, yielding whether it was entered, which it is not where an interrupt ended the wait; the interrupt is then owed, and the caller has what it came to do done when the engine is next used, so that the thread leaves at once and what a disposal is to let go of is let go of
    /// </summary>
    internal static bool TryEnterUninterrupted(object monitor, ILockOwner? owner, LockKind kind, out MonitorScope entered)
    {
        try
        {
            entered = Enter(monitor, owner, kind);
            return true;
        }
        catch (ThreadInterruptedException ex) when (OwedInterrupts.Owe(ex))
        {
            entered = default;
            return false;
        }
    }
}
