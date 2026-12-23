namespace Epiforge.Extensions.Expressions.Observable;

/// <summary>
/// Seams of <see cref="OwedInterrupts"/> for tests
/// </summary>
static class OwedInterruptSeams
{
    /// <summary>
    /// Done with the stack where an interrupt is owed on a thread of the pool outside every call of the consumer's the library marks and every piece of work it was handed, so that a test can find a way into the library no such call marks
    /// </summary>
    internal static Action<string>? Unscoped = null;
    /// <summary>
    /// Done with what reports for a piece of work as a thread of the pool which was handed it looks, once it has ended, for an interrupt still set on the thread
    /// </summary>
    internal static Action<object?>? Looking = null;
}

/// <summary>
/// Interrupts a thread met while entering a lock the library holds only for a few statements with no wait inside, which it enters again rather than abandon what it was doing, keeping the interrupt until the thread leaves the library's outermost call holding none of its locks, where it is set again so that the thread sees it at its next wait
/// </summary>
static class OwedInterrupts
{
    /// <summary>
    /// The interrupts already owed to the threads they were thrown on, so that one kept as a fault, or thrown again, is owed once and never to another thread
    /// </summary>
    static readonly ConditionalWeakTable<ThreadInterruptedException, StrongBox<int>> accounted = new();
    /// <summary>
    /// What an interrupt is accounted as: owed to the thread it was thrown on, then met by it, and from its being thrown again afterward, which is the consumer's code throwing one it kept, an exception like any other
    /// </summary>
    const int isOwed = 1, isMet = 2, isOrdinary = 3;

    [ThreadStatic]
    static bool owed;
    [ThreadStatic]
    static List<StrongBox<int>>? owedHere;
    /// <summary>
    /// Whether the calling thread is doing work of the library's own on a thread it was handed (see <see cref="HandedOff{TState}(TState, Action{TState}, bool, IHousekeepingReporter?)"/>), until whose end an interrupt it is owed is neither met nor set again
    /// </summary>
    [ThreadStatic]
    static bool isHandedOff;
    /// <summary>
    /// Whether the calling thread, one of the pool's, is to look for an interrupt still set on it as a piece of work it was handed ends, which the consumer's code called meanwhile does not set aside, so that work handed to the same thread inside that code leaves the looking, which gives up the thread's turn, to the end of the outermost
    /// </summary>
    [ThreadStatic]
    static bool isToLook;
    /// <summary>
    /// The interrupt the thread was first owed since it was last given back, which is what is thrown where it is given back by a throw
    /// </summary>
    [ThreadStatic]
    static ThreadInterruptedException? owedInterrupt;
    /// <summary>
    /// The outermost call of a consumer's into the library under way on the thread, where it is a thread of the pool (see <see cref="Call"/>), or <see langword="null"/>
    /// </summary>
    [ThreadStatic]
    static string? calling;
    /// <summary>
    /// What reports for <see cref="calling"/>
    /// </summary>
    [ThreadStatic]
    static IHousekeepingReporter? callingReporter;
    /// <summary>
    /// Whether <see cref="calling"/> has reached its end, rather than ending by throwing
    /// </summary>
    [ThreadStatic]
    static bool callIsDone;
    /// <summary>
    /// The call under way as the thread was first owed what it is owed, and what reports for it, so that what is left owed by a call which gave nothing back is reported as that call's
    /// </summary>
    [ThreadStatic]
    static string? owedIn;
    [ThreadStatic]
    static IHousekeepingReporter? owedReporter;

    /// <summary>
    /// Gets whether the calling thread is owed an interrupt, so that it leaves what an interrupt kept from being evaluated to another thread, or to itself once it has seen the interrupt
    /// </summary>
    internal static bool IsOwed =>
        owed;

    /// <summary>
    /// Owes the calling thread the interrupt which an exception the consumer's code threw on it is, yielding whether it is one; one met outside every call into the library is set again at once, and one thrown again once its thread has met it is an exception like any other
    /// </summary>
    /// <remarks>
    /// An interrupt the consumer's code caught on another thread, or outside the library, and first throws here cannot be told from one sent to the calling thread, which is therefore owed it once
    /// </remarks>
    internal static bool Owe(Exception exception)
    {
        if (exception is not ThreadInterruptedException interrupt)
            return false;
        var account = AccountOf(interrupt);
        if (!owed)
            Interlocked.CompareExchange(ref account.Value, isOrdinary, isMet);
        return Owe(account, interrupt);
    }

    /// <summary>
    /// Owes the calling thread the interrupt which an exception a handler of the consumer's threw on it is, as <see cref="Owe(Exception)"/> does, save that one thrown again once its thread has met it is an exception like any other even where the calling thread is owed another, since nothing but the handler threw it
    /// </summary>
    internal static bool OweHandlers(Exception exception)
    {
        if (exception is not ThreadInterruptedException interrupt)
            return false;
        var account = AccountOf(interrupt);
        Interlocked.CompareExchange(ref account.Value, isOrdinary, isMet);
        return Owe(account, interrupt);
    }

    /// <summary>
    /// Determines whether an exception is an interrupt, rather than one kept and thrown again as an exception like any other, owing it to the calling thread where no thread has been owed it
    /// </summary>
    internal static bool IsInterrupt(Exception? exception) =>
        exception is ThreadInterruptedException interrupt && Owe(AccountOf(interrupt), interrupt);

    /// <summary>
    /// Determines whether an exception is one which an evaluation faults with, as any is but an interrupt no thread has met, which owes the calling thread nothing, so that where this denies it the exception is to be let through to what does
    /// </summary>
    internal static bool IsFault(Exception exception)
    {
        if (exception is not ThreadInterruptedException interrupt)
            return true;
        var account = AccountOf(interrupt);
        if (!owed)
            Interlocked.CompareExchange(ref account.Value, isOrdinary, isMet);
        return Volatile.Read(ref account.Value) == isOrdinary;
    }

    /// <summary>
    /// Yields what is kept of an interrupt, going on past another which comes as the table is waited for, since what this is asked for is what keeps the first from being lost
    /// </summary>
    static StrongBox<int> AccountOf(ThreadInterruptedException interrupt)
    {
        while (true)
            try
            {
                return accounted.GetOrCreateValue(interrupt);
            }
            catch (ThreadInterruptedException another)
            {
                MarkOwed(another);
            }
    }

    /// <summary>
    /// Does something to one of the runtime's own tables, whose lock is held only for a few statements with no wait inside, doing it again past an interrupt, which is owed, as <see cref="EnterLeaf(object)"/> enters a lock
    /// </summary>
    internal static void Leaf<TState>(TState state, Action<TState> change)
    {
        while (true)
            try
            {
                change(state);
                return;
            }
            catch (ThreadInterruptedException interrupt)
            {
                MarkOwed(interrupt);
            }
    }

    /// <summary>
    /// Yields something of the runtime's whose lock is held only for a few statements with no wait inside, as <see cref="Leaf{TState}(TState, Action{TState})"/> does something to one
    /// </summary>
    internal static TResult LeafOf<TState, TResult>(TState state, Func<TState, TResult> yield)
    {
        while (true)
            try
            {
                return yield(state);
            }
            catch (ThreadInterruptedException interrupt)
            {
                MarkOwed(interrupt);
            }
    }

    /// <summary>
    /// Makes a value which is kept for good, as by a static initializer, whose failure the runtime would keep for good as well, making it again past an interrupt, which is owed, or set again at once where the thread is inside no call into the library; what makes it is to do nothing but make it
    /// </summary>
    internal static T Once<T>(Func<T> make)
    {
        var isInterrupted = false;
        while (true)
            try
            {
                var made = make();
                if (isInterrupted)
                    ObserverReports.SettleInterruptOutside();
                return made;
            }
            catch (ThreadInterruptedException interrupt)
            {
                MarkOwed(interrupt);
                isInterrupted = true;
            }
    }

    static bool Owe(StrongBox<int> account, ThreadInterruptedException interrupt)
    {
        var before = Interlocked.CompareExchange(ref account.Value, isOwed, 0);
        if (before != 0)
            return before != isOrdinary;
        MarkOwed(interrupt);
        (owedHere ??= []).Add(account);
        ObserverReports.SettleInterruptOutside();
        return true;
    }

#if IS_NET_9_0_OR_GREATER
    /// <summary>
    /// Enters a lock held only for a few statements with no wait inside, entering it again past an interrupt, which is owed, since waiting for such a lock again cannot deadlock
    /// </summary>
    internal static Lock.Scope EnterLeaf(Lock leaf)
    {
        while (true)
            try
            {
                return leaf.EnterScope();
            }
            catch (ThreadInterruptedException interrupt)
            {
                MarkOwed(interrupt);
            }
    }
#endif

    /// <summary>
    /// Enters a monitor held only for a few statements with no wait inside, entering it again past an interrupt, which is owed, since waiting for such a monitor again cannot deadlock
    /// </summary>
    internal static MonitorScope EnterLeaf(object leaf)
    {
        while (true)
        {
            var entered = false;
            try
            {
                Monitor.Enter(leaf, ref entered);
                return new MonitorScope(leaf);
            }
            catch (ThreadInterruptedException interrupt)
            {
                MarkOwed(interrupt);
                if (entered)
                    return new MonitorScope(leaf);
            }
        }
    }

    /// <summary>
    /// Sets again on the calling thread the interrupt it is owed, which <see cref="ObserverReports"/> does as the thread leaves its outermost call into the library holding none of its locks, so that no interrupt is set while the library is still at work on the thread
    /// </summary>
    /// <remarks>
    /// On a thread of the pool, inside a call of the consumer's (see <see cref="Call"/>), nothing is set again, since the pool's own waits would meet it: the outermost call gives back what the thread is owed, thrown out of one which may throw it and reported from one which may not; outside every such call, where the interrupt came by a way into the library no such call marks, it is set again, as on any other thread, rather than kept from the thread for good
    /// </remarks>
    internal static void Settle()
    {
        if (!owed || isHandedOff || isReporting || calling is not null && Thread.CurrentThread.IsThreadPoolThread)
            return;
        Take();
        Thread.CurrentThread.Interrupt();
    }

    /// <summary>
    /// Owes the calling thread an interrupt, noting it, and the call under way, where it is the first since the thread was last given back what it was owed
    /// </summary>
    static void MarkOwed(ThreadInterruptedException interrupt)
    {
        if (calling is null && !isHandedOff && !isReporting && OwedInterruptSeams.Unscoped is { } unscoped && Thread.CurrentThread.IsThreadPoolThread)
            unscoped(Environment.StackTrace);
        if (!owed)
        {
            owedInterrupt = interrupt;
            owedIn = calling;
            owedReporter = callingReporter;
        }
        owed = true;
    }

    /// <summary>
    /// Takes what the calling thread is owed, marking every interrupt it was owed as met, yielding the first, or <see langword="null"/> where it is owed none
    /// </summary>
    static ThreadInterruptedException? Take()
    {
        if (!owed)
            return null;
        owed = false;
        if (owedHere is { Count: > 0 } met)
        {
            foreach (var account in met)
                Volatile.Write(ref account.Value, isMet);
            met.Clear();
        }
        var interrupt = owedInterrupt ?? new ThreadInterruptedException();
        owedInterrupt = null;
        owedIn = null;
        owedReporter = null;
        return interrupt;
    }

    /// <summary>
    /// Marks the thread as raising a report, so that an interrupt a handler of it meets is not set again while it is raised, yielding whether it already was
    /// </summary>
    internal static bool BeginReport()
    {
        var was = isReporting;
        isReporting = true;
        return was;
    }

    /// <summary>
    /// Ends what <see cref="BeginReport"/> began: on a thread of the pool outside every call of the consumer's and every piece of handed-off work, an interrupt a handler of the report met is met there, by the handler, with nothing of the consumer's above it on the thread to give it to, and neither set again nor kept for a later call; anywhere else it is given back as any owed interrupt is
    /// </summary>
    internal static void EndReport(bool was)
    {
        isReporting = was;
        if (was)
            return;
        if (calling is null && !isHandedOff && Thread.CurrentThread.IsThreadPoolThread)
            Take();
        else
            ObserverReports.SettleInterruptOutside();
    }

    /// <summary>
    /// Whether the thread is raising a report, which keeps what a handler of it meets from being set again while it is raised
    /// </summary>
    [ThreadStatic]
    static bool isReporting;

    /// <summary>
    /// Reports an interrupt of a thread of the pool which was met rather than thrown out of a call or set again on the thread
    /// </summary>
    static void ReportMet(IHousekeepingReporter? reporter, string message, ThreadInterruptedException interrupt) =>
        reporter?.ReportHousekeeping(new InvalidOperationException(message, interrupt), ObserverFaultKind.Interrupt, null);

    /// <summary>
    /// Takes and reports what a thread of the pool was left owed by an earlier call on it which gave nothing back
    /// </summary>
    static void MeetLeftOver(IHousekeepingReporter? reporter)
    {
        if (!owed || (owedReporter ?? reporter) is not { } leftReporter)
            return;
        var leftIn = owedIn;
        ReportMet(leftReporter, $"An interrupt of a thread of the pool was left owed by an earlier call into the library on the thread{(leftIn is null ? "" : $", {leftIn},")} which gave it back neither by throwing it nor by reporting it, so it was met as the thread called into the library again, rather than set again on the thread, whose next wait could be the pool's own", Take()!);
    }

    /// <summary>
    /// Begins a call of a consumer's into the library, which may throw what the thread is owed as it ends, for the lifetime of the returned scope; see <see cref="Call"/>
    /// </summary>
    internal static ConsumerCall MayThrow(IHousekeepingReporter? reporter, string name) =>
        Call(reporter, name, true);

    /// <summary>
    /// Begins a call into the library which throws no interrupt, for the lifetime of the returned scope: one of a consumer's which throws nothing, or a source's, telling the library of a change, since a throw would keep the source from telling whatever else hears it; see <see cref="Call"/>
    /// </summary>
    internal static ConsumerCall ThrowFree(IHousekeepingReporter? reporter, string name) =>
        Call(reporter, name, false);

    /// <summary>
    /// Begins a call of a consumer's into the library, which on a thread of the pool, where it is the outermost, first meets and reports what an earlier call on the thread left owed, and as it ends gives back what this call owes the thread, which is never set again on a thread of the pool: where the call reached its end (see <see cref="ConsumerCall.Done"/>) it is thrown out of a call which may throw, as the wait which met it would have thrown without the library, and met and reported from one which throws none; where the call ends by throwing, that exception goes on and the interrupt is met and reported, through what reported for the call as it began, since the call may have let go of it; elsewhere, inside another call, in work the library was handed, or on a thread which is not the pool's, the scope does nothing, the outer call or the thread's owner having it; where nothing reports for the call, as for the make of an observation which does not exist yet, what it does not throw stays owed, for the next call on the thread to report
    /// </summary>
    /// <remarks>
    /// Whichever thread it is on, only a make refuses an expression nested too deeply for the thread's stack (see <see cref="StackRoom"/>), since only there has the consumer yet to be told it is accepted
    /// </remarks>
    static ConsumerCall Call(IHousekeepingReporter? reporter, string name, bool mayThrow)
    {
        var isOutermostOnThePool = calling is null && !isHandedOff && !ObserverReports.IsInside && Thread.CurrentThread.IsThreadPoolThread;
        if (isOutermostOnThePool)
        {
            reporter = reporter?.Lasting;
            MeetLeftOver(reporter);
            calling = name;
            callingReporter = reporter;
            callIsDone = false;
        }
        var walk = name is "a make" ? StackRoom.BeginMake() : StackRoom.RefuseNothing();
        return isOutermostOnThePool ? new(reporter, name, mayThrow, walk) : new(null, null, false, walk);
    }

    /// <summary>
    /// The outermost call of a consumer's into the library on a thread of the pool, as <see cref="Call"/> describes, or nothing where the call is not one
    /// </summary>
    internal readonly ref struct ConsumerCall(IHousekeepingReporter? reporter, string? name, bool mayThrow, StackRoom.Walk walk)
    {
        readonly StackRoom.Walk walk = walk;

        /// <summary>
        /// Marks the call as having reached its end
        /// </summary>
        public void Done()
        {
            if (name is not null)
                callIsDone = true;
        }

        /// <summary>
        /// Marks the call as having reached its end, yielding what it yields
        /// </summary>
        public T Done<T>(T result)
        {
            if (name is not null)
                callIsDone = true;
            return result;
        }

        public void Dispose()
        {
            walk.Dispose();
            if (name is null)
                return;
            var throws = mayThrow && callIsDone;
            calling = null;
            callingReporter = null;
            callIsDone = false;
            if (!throws && reporter is null || Take() is not { } interrupt)
                return;
            if (throws)
                ExceptionDispatchInfo.Throw(interrupt);
            ReportMet(reporter, mayThrow ? $"An interrupt of a thread of the pool was met in {name}, which ended by throwing another exception, which went on in its place, so the interrupt was met there rather than set again on the thread, whose next wait could be the pool's own" : $"An interrupt of a thread of the pool was met in {name}, which does not throw one, so it was met there rather than set again on the thread, whose next wait could be the pool's own", interrupt);
        }
    }

    /// <summary>
    /// Does work of the library's own on a thread it was handed, which is every thread a delegate of the library runs on that is handed to something else to run, the thread pool or a synchronization context, so that no interrupt is left set on that thread and none escapes the delegate; yields whether the work ran to its end
    /// </summary>
    /// <remarks>
    /// <para>Where the calling thread is already inside a call into the library, or already doing such work, the delegate was run where it was handed, as a context may run what is sent or posted to it, and the work is done as any other part of that call is.</para>
    /// <para>Otherwise, an interrupt which ends the work is owed to the thread like any other, the work being done again past it until it ends where it is to be done until it ends, and given up after so many interrupts in a row, since an interrupt every attempt meets is no interrupt of a thread anyone owns. Which thread it is decides what becomes of the interrupts owed as the work ends, since a context does not say which kind it runs on: on a thread of the pool, which nobody owns who could be told of an interrupt and whose own waits would end the process on meeting one, every interrupt owed is met, and any still set on the thread is met as the outermost such work on it ends; on any other thread, which its owner runs, such as a context's own thread, what is owed is set again, as on a thread which calls into the library, so that its owner sees it at its next wait.</para>
    /// </remarks>
    internal static bool HandedOff<TState>(TState state, Action<TState> work, bool untilDone, IHousekeepingReporter? reporter)
    {
        using var unrefused = StackRoom.RefuseNothing();
        if (isHandedOff || ObserverReports.IsInside)
            for (var inlineCuts = 0; ; )
                try
                {
                    work(state);
                    return true;
                }
                catch (ThreadInterruptedException interrupt) when (Owe(interrupt))
                {
                    if (!untilDone || ++inlineCuts >= 64)
                        return false;
                }
        var isPool = Thread.CurrentThread.IsThreadPoolThread;
        if (isPool)
            MeetLeftOver(reporter);
        isHandedOff = true;
        var looks = isPool && !isToLook;
        if (looks)
            isToLook = true;
        var cuts = 0;
        try
        {
            while (true)
                try
                {
                    work(state);
                    return true;
                }
                catch (ThreadInterruptedException interrupt) when (Owe(interrupt))
                {
                    if (!untilDone || ++cuts >= 64)
                        return false;
                }
        }
        finally
        {
            isHandedOff = false;
            if (isPool)
            {
                if (Take() is { } met)
                    ReportMet(reporter, "An interrupt of a thread of the pool was met in work of the library's own the thread was handed, which nobody is there to throw it to, so it was met there rather than set again on the thread, whose next wait could be the pool's own", met);
                if (looks)
                {
                    isToLook = false;
                    OwedInterruptSeams.Looking?.Invoke(reporter);
                    try
                    {
                        Thread.Sleep(0);
                    }
                    catch (ThreadInterruptedException)
                    {
                    }
                }
            }
            else
                Settle();
        }
    }

    /// <summary>
    /// Sets aside, for the lifetime of the returned scope, what the calling thread is owed and what the library is doing on it, as consumer code it calls outside every lock begins, since that code can complete something another of the consumer's methods awaits, which then goes on inside this one for as long as it likes and is to be given back its own interrupts as any caller of the library is
    /// </summary>
    internal static ConsumersCode BeginConsumersCode()
    {
        var aside = new ConsumersCode((owed, owedHere, owedInterrupt, owedIn, owedReporter), (calling, callingReporter, callIsDone), isHandedOff, isReporting);
        owed = callIsDone = isHandedOff = isReporting = false;
        owedHere = null;
        owedInterrupt = null;
        owedIn = calling = null;
        owedReporter = callingReporter = null;
        return aside;
    }

    /// <summary>
    /// What <see cref="BeginConsumersCode"/> set aside, put back as it is disposed of, with whatever the consumer's code left the thread owed
    /// </summary>
    internal readonly ref struct ConsumersCode((bool Owed, List<StrongBox<int>>? Here, ThreadInterruptedException? Interrupt, string? In, IHousekeepingReporter? Reporter) owing, (string? Name, IHousekeepingReporter? Reporter, bool IsDone) call, bool wasHandedOff, bool wasReporting)
    {
        public void Dispose()
        {
            (calling, callingReporter, callIsDone) = call;
            isHandedOff = wasHandedOff;
            isReporting = wasReporting;
            if (!owing.Owed)
            {
                owedHere ??= owing.Here;
                return;
            }
            if (owing.Here is { } here)
            {
                if (owedHere is { } left)
                    here.AddRange(left);
                owedHere = here;
            }
            (owed, owedInterrupt, owedIn, owedReporter) = (true, owing.Interrupt, owing.In, owing.Reporter);
        }
    }

    /// <summary>
    /// Exits a monitor entered by <see cref="EnterLeaf(object)"/> as it is disposed of
    /// </summary>
    internal readonly ref struct MonitorScope(object entered)
    {
        public void Dispose() =>
            Monitor.Exit(entered);
    }
}
