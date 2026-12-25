namespace Epiforge.Extensions.Expressions.Observable.Query;

/// <summary>
/// What takes the changes a <see cref="QueryTurn{TChange}"/> is entered with, on the thread which has the turn, one at a time
/// </summary>
interface IQueryTurnTaker<TChange>
{
    /// <summary>
    /// Reports what taking a change threw where the change is not one whose caller it is thrown to
    /// </summary>
    void ReportUncaught(Exception exception);

    /// <summary>
    /// Reports that one hold of the turn has come to a change of the specified generation, past the bound, which a chain of handlers' changes alone reaches
    /// </summary>
    void ReportLoop(int generations);

    void Take(TChange change);

    /// <summary>
    /// Evaluates what the specified change of an element asks for, where that is all taking it could come to, yielding whether it left everything as it was, in which case the change is taken; otherwise the change is to be taken as ever, as what it is made here, which carries on from the evaluation where one was made
    /// </summary>
    bool TakesAtOnce(ref TChange change) =>
        false;

    /// <summary>
    /// Determines whether what taking the specified change throws is thrown into the call which entered it, as it is for the consumer's own call, rather than reported
    /// </summary>
    bool ThrowsToCaller(TChange change);
}

/// <summary>
/// Where a test may act within a turn, which nothing but a test sets
/// </summary>
static class QueryTurnSeams
{
    /// <summary>
    /// How long a thread which handed a change it waits for waits for it to be taken, or for the turn to be given to it, before it leaves the change to whoever has the turn and returns
    /// </summary>
    internal static TimeSpan Bound = TimeSpan.FromMilliseconds(100);

    /// <summary>
    /// Done by the thread which has a turn once it has found its inbox empty, before it lets the turn go
    /// </summary>
    internal static Action? FoundInboxEmpty = null;

    /// <summary>
    /// Done by a thread which handed a change to a turn another thread has, just after it lets go of the inbox's lock, before it looks at what became of its change
    /// </summary>
    internal static Action? Handed = null;

    /// <summary>
    /// Done by a thread which handed a change it waits for, just before it begins to wait
    /// </summary>
    internal static Action? BeganToWait = null;

    /// <summary>
    /// How many generations of changes, each handed by the thread with the turn from inside the take of the one before, one hold of the turn takes before it reports a loop through a handler, reporting it again each time the generation doubles
    /// </summary>
    internal const int GenerationBound = 1024;
}

/// <summary>
/// The turn of a query: the right to evaluate its units, change its state and raise its announcements, which one thread has at a time; it is taken by one exchange where it is free, and a change which finds it taken is left in the inbox for whoever has it
/// </summary>
/// <remarks>
/// <para>The word is zero while nobody has the turn, and otherwise one more than the number of changes handed since the thread which has it last looked at the inbox. A thread hands a change by adding it to the inbox and counting it, both under the inbox's lock, so that a thread which counts the first change after the holder let go has the turn itself and takes its own change from the inbox, and the holder frees the turn in the same look, under that lock, in which it finds the inbox empty.</para>
/// <para>The first change another thread hands since the turn was last free is handed as ever: its thread returns at once. A later one is waited for: its thread stays until the change has been taken, or the turn has been given to it, or <see cref="QueryTurnSeams.Bound"/> has run out, in which case it leaves the change where it is, to be taken in its order. Between two takes, a thread with the turn which has no change of its own queued gives the turn to the thread of the first change waited for, which takes what is ahead of its change and then its change on its own thread, so that a thread with the turn begins no take of another thread's work while that thread is waiting for it. A thread which left at the bound having seen nothing taken out of the inbox all the while says so, and a change handed before the thread with the turn next looks is not waited for, so that a take which holds the turn costs a thread which hands to it one bound, and not one for each change. A thread which the one with the turn may itself be waiting for, as it waits for a synchronization context, a lock or a callback of a consumer's, leaves its change at once, whether it has begun to wait or not (see <see cref="TurnWaits"/>).</para>
/// </remarks>
sealed class QueryTurn<TChange>(IQueryTurnTaker<TChange> taker, MadeValues values) :
    HeldTurn
{
    /// <summary>
    /// A change in the inbox, and what is to become of it: free, nobody waiting for it; waited for by the thread which handed it; left by that thread at the bound; given, the turn having been given to that thread with it; taken; or the own change of the thread which has the turn
    /// </summary>
    sealed class Entry(TChange change, EvaluationLink? line, int mark)
    {
        internal readonly TChange Change = change;
        /// <summary>
        /// One more than the generation of the change the thread with the turn was taking as it handed this one, or zero for a change handed by any other thread
        /// </summary>
        internal int Generation;
        internal bool InInbox = true;
        internal readonly EvaluationLink? Line = line;
        internal int Mark = mark;
    }

    const int free = 0;
    const int given = 3;
    const int left = 2;
    const int own = 5;
    const int taken = 4;
    const int waitedFor = 1;

    /// <summary>
    /// Whether the thread which last looked at the inbox found that a thread had left at the bound having seen nothing taken out of it all the while, so that a change handed before the next look is not waited for; only touched under the inbox's lock
    /// </summary>
    bool gaveUp;
    /// <summary>
    /// The generation of the change the thread with the turn is taking; only touched by that thread
    /// </summary>
    int generation;
    /// <summary>
    /// The generation past which the hold under way reports a loop next; only touched by the thread with the turn
    /// </summary>
    int loopReportedPast;
    /// <summary>
    /// Whether a change has been handed since the turn was last free, so that the next is waited for; only touched under the inbox's lock
    /// </summary>
    bool handed;
    Queue<Entry>? inbox;
#if IS_NET_9_0_OR_GREATER
    readonly Lock inboxAccess = new();
#else
    readonly object inboxAccess = new();
#endif
    /// <summary>
    /// How many changes of its own the thread which has the turn has queued and not yet taken, counting the one the turn was given to it with; only touched by that thread
    /// </summary>
    int owned;
    /// <summary>
    /// How many changes have been taken out of the inbox, by which a thread which left at the bound finds whether anything was; only touched under the inbox's lock
    /// </summary>
    long takenOut;
    /// <summary>
    /// How many changes in the inbox are waited for, so that a thread with the turn finds there are none with one test; only touched under the inbox's lock
    /// </summary>
    int waiting;
    int word;

    /// <summary>
    /// Gets whether the calling thread has the turn, which only that thread can find, since only the thread which has the turn writes its own number as the holder
    /// </summary>
    internal bool IsHeldByCurrentThread =>
        Volatile.Read(ref holder) == Environment.CurrentManagedThreadId;

    /// <summary>
    /// Has the specified change taken: at once where the turn is free, after which every change handed meanwhile is taken, or the turn given to a thread waiting for its own, before the turn is let go; otherwise by whoever has the turn, once what is ahead of it has been taken, the calling thread waiting for that where its change is not the first handed since the turn was last free; what taking the consumer's own call throws is thrown once the turn is let go, the first, by the thread which took it, and what taking any other change throws is reported; a change of an element which finds the turn free, and which nothing the calling thread is evaluating or taking led to, is tried at once first (see <see cref="IQueryTurnTaker{TChange}.TakesAtOnce"/>)
    /// </summary>
    /// <remarks>
    /// Where something no catch keeps, as the abort of the thread, leaves the turn while the thread has it, the turn is let go of with whatever is in the inbox left there, to be taken by the next thread to take the turn, and a thread waiting for its change there goes on at the bound
    /// </remarks>
    internal void Enter(TChange change, bool isOfElement = false)
    {
        using var reports = new ObserverReports(values);
        ExceptionDispatchInfo? thrown = null;
        var line = EvaluationLine.Heard();
        if (Interlocked.CompareExchange(ref word, 1, 0) == 0)
        {
            Volatile.Write(ref holder, Environment.CurrentManagedThreadId);
            owned = 0;
            Entry? givenTo = null;
            var letGo = false;
            try
            {
                generation = 0;
                loopReportedPast = QueryTurnSeams.GenerationBound;
                if (!isOfElement || line is not null || !TakesAtOnce(ref change))
                    Take(change, line, true, ref thrown);
                givenTo = ReleaseReporting(null, ref thrown);
                letGo = true;
            }
            finally
            {
                if (!letGo)
                    Abandon();
            }
            if (givenTo is not null)
                Wake(givenTo);
            thrown?.Throw();
            return;
        }
        if (IsHeldByCurrentThread)
        {
            lock (inboxAccess)
                (inbox ??= new()).Enqueue(new(change, line, own) { Generation = generation + 1 });
            ++owned;
            return;
        }
        Entry entry;
        int mark;
        long seen;
        lock (inboxAccess)
        {
            var first = Interlocked.Increment(ref word) == 1;
            entry = new(change, line, first ? own : handed && !gaveUp ? waitedFor : free);
            (inbox ??= new()).Enqueue(entry);
            if (!first)
                handed = true;
            mark = entry.Mark;
            if (mark == waitedFor)
                ++waiting;
            seen = takenOut;
        }
        QueryTurnSeams.Handed?.Invoke();
        if (mark == own)
        {
            TakeUp(entry, ref thrown);
            thrown?.Throw();
            return;
        }
        if (mark != waitedFor)
            return;
        ExceptionDispatchInfo? waitThrew = null;
        var isNeeded = false;
        try
        {
            isNeeded = Wait(entry);
        }
        catch (Exception ex)
        {
            waitThrew = ExceptionDispatchInfo.Capture(ex);
        }
        if (Volatile.Read(ref entry.Mark) == waitedFor)
            lock (inboxAccess)
                if (entry.Mark == waitedFor)
                {
                    entry.Mark = left;
                    if (entry.InInbox)
                        --waiting;
                    if (waitThrew is null && !isNeeded && takenOut == seen)
                        gaveUp = true;
                }
        if (Volatile.Read(ref entry.Mark) == given)
            TakeUp(entry, ref thrown);
        waitThrew?.Throw();
        thrown?.Throw();
    }

    /// <summary>
    /// Lets the turn go where something no catch keeps has left a take, with whatever is in the inbox left there to be taken by the next thread to take the turn: the changes of the calling thread's own there become ones nobody waits for, and what the turn keeps of the hold is cleared before the turn is free
    /// </summary>
    void Abandon()
    {
        Volatile.Write(ref holder, 0);
        owned = 0;
        lock (inboxAccess)
        {
            if (inbox is not null)
                foreach (var entry in inbox)
                    if (entry.Mark is own or given)
                        entry.Mark = free;
            handed = false;
            gaveUp = false;
            Volatile.Write(ref word, 0);
        }
    }

    /// <summary>
    /// Has the specified entry's thread know that its mark is no longer that of a change waited for
    /// </summary>
    static void Wake(Entry entry)
    {
        lock (entry)
            Monitor.PulseAll(entry);
    }

    /// <summary>
    /// Takes what is in the inbox until it is empty, freeing the turn in the look which finds it so, or until the turn is given to the thread of the first change waited for, which is yielded, to be woken once the turn is let go of here
    /// </summary>
    Entry? Release(Entry? callers, ref ExceptionDispatchInfo? thrown)
    {
        var thread = Environment.CurrentManagedThreadId;
        var seamPassed = false;
        while (true)
        {
            if (Volatile.Read(ref inbox) is null)
            {
                if (!seamPassed && QueryTurnSeams.FoundInboxEmpty is { } emptySeam)
                {
                    seamPassed = true;
                    emptySeam();
                    continue;
                }
                Volatile.Write(ref holder, 0);
                if (Interlocked.CompareExchange(ref word, 0, 1) == 1)
                    return null;
                Volatile.Write(ref holder, thread);
                continue;
            }
            Entry? next = null;
            Entry? givenTo = null;
            var passSeam = false;
            lock (inboxAccess)
            {
                gaveUp = false;
                if (inbox!.Count == 0)
                {
                    if (!seamPassed && QueryTurnSeams.FoundInboxEmpty is not null)
                        passSeam = true;
                    else
                    {
                        handed = false;
                        Volatile.Write(ref holder, 0);
                        Volatile.Write(ref word, 0);
                        return null;
                    }
                }
                else
                {
                    Volatile.Write(ref word, 1);
                    if (owned == 0 && waiting > 0)
                        foreach (var entry in inbox)
                            if (entry.Mark == waitedFor)
                            {
                                Volatile.Write(ref holder, 0);
                                Volatile.Write(ref entry.Mark, given);
                                --waiting;
                                givenTo = entry;
                                break;
                            }
                    if (givenTo is null)
                    {
                        next = inbox.Dequeue();
                        next.InInbox = false;
                        if (next.Mark == waitedFor)
                            --waiting;
                        ++takenOut;
                    }
                }
            }
            if (passSeam)
            {
                seamPassed = true;
                QueryTurnSeams.FoundInboxEmpty?.Invoke();
                continue;
            }
            if (givenTo is not null)
                return givenTo;
            generation = next!.Generation;
            if (generation > loopReportedPast)
            {
                while (generation > loopReportedPast && loopReportedPast < int.MaxValue / 2)
                    loopReportedPast *= 2;
                taker.ReportLoop(generation);
            }
            Take(next.Change, next.Line, ReferenceEquals(next, callers), ref thrown);
            if (next.Mark is own or given)
                --owned;
            else if (Interlocked.Exchange(ref next.Mark, taken) == waitedFor)
                Wake(next);
        }
    }

    /// <summary>
    /// Takes a change, what that throws being kept to be thrown into the call which entered it where the change is that call's own and the taker throws it to its caller, and otherwise reported
    /// </summary>
    /// <summary>
    /// Takes what is in the inbox and lets the turn go as <see cref="Release"/> does, where what that throws outside a take, which only a defect of the library can cause, is reported and the inbox taken again, so that no change handed meanwhile is left behind; a second throw at once leaves the turn to be abandoned, as one no catch keeps does
    /// </summary>
    Entry? ReleaseReporting(Entry? callers, ref ExceptionDispatchInfo? thrown)
    {
        try
        {
            return Release(callers, ref thrown);
        }
        catch (Exception ex) when (ex is not ThreadAbortException)
        {
            taker.ReportUncaught(ex);
        }
        return Release(callers, ref thrown);
    }

    void Take(TChange change, EvaluationLink? line, bool isCallers, ref ExceptionDispatchInfo? thrown)
    {
        var kept = EvaluationLine.BeginTake(line);
        using var walk = isCallers && taker.ThrowsToCaller(change) ? StackRoom.ContinueWalk() : StackRoom.RefuseNothing();
        try
        {
            taker.Take(change);
        }
        catch (Exception ex)
        {
            if (isCallers && thrown is null && taker.ThrowsToCaller(change))
                thrown = ExceptionDispatchInfo.Capture(ex);
            else
                taker.ReportUncaught(ex);
        }
        finally
        {
            EvaluationLine.EndTake(kept);
        }
    }

    /// <summary>
    /// Has the taker try the specified change at once, reporting what that throws, which only a defect of the library can cause, the change then being taken as ever
    /// </summary>
    bool TakesAtOnce(ref TChange change)
    {
        try
        {
            return taker.TakesAtOnce(ref change);
        }
        catch (Exception ex) when (ex is not ThreadAbortException)
        {
            taker.ReportUncaught(ex);
            return false;
        }
    }

    /// <summary>
    /// Takes up the turn on the calling thread, which found it its own as it handed its change or was given it with that change, and takes what is ahead of the change and then the change before letting the turn go
    /// </summary>
    void TakeUp(Entry callers, ref ExceptionDispatchInfo? thrown)
    {
        loopReportedPast = QueryTurnSeams.GenerationBound;
        Volatile.Write(ref holder, Environment.CurrentManagedThreadId);
        owned = 1;
        Entry? givenTo = null;
        var letGo = false;
        try
        {
            givenTo = ReleaseReporting(callers, ref thrown);
            letGo = true;
        }
        finally
        {
            if (!letGo)
                Abandon();
        }
        if (givenTo is not null)
            Wake(givenTo);
    }

    /// <summary>
    /// Waits, running nothing else on the calling thread, a thread whose apartment would run other work inside a blocking wait spinning instead, until the specified change is no longer waited for or the bound has run out, yielding <c>false</c>, or until the thread with the turn may be waiting for the calling thread, yielding <c>true</c>
    /// </summary>
    bool Wait(Entry entry)
    {
        using var noted = TurnWaits.BeginTurn(this, entry);
        var begun = TurnWaits.Begun;
        if (TurnWaits.MayNeedCallingThread(this))
            return true;
        QueryTurnSeams.BeganToWait?.Invoke();
        var deadline = Environment.TickCount64 + (long)QueryTurnSeams.Bound.TotalMilliseconds;
        if (OperatingSystem.IsWindows() && Thread.CurrentThread.GetApartmentState() == ApartmentState.STA)
        {
            var spinner = new SpinWait();
            while (Volatile.Read(ref entry.Mark) == waitedFor && Environment.TickCount64 < deadline)
            {
                if (MayNowNeedCallingThread(ref begun))
                    return true;
                spinner.SpinOnce(-1);
            }
            return false;
        }
        lock (entry)
            while (Volatile.Read(ref entry.Mark) == waitedFor)
            {
                if (MayNowNeedCallingThread(ref begun))
                    return true;
                var remaining = deadline - Environment.TickCount64;
                if (remaining <= 0)
                    return false;
                Monitor.Wait(entry, (int)remaining);
            }
        return false;
    }

    /// <summary>
    /// Determines whether the thread with the turn may be waiting for the calling thread, looking only where a wait has begun since the count specified
    /// </summary>
    bool MayNowNeedCallingThread(ref int begun)
    {
        var now = TurnWaits.Begun;
        if (now == begun)
            return false;
        begun = now;
        return TurnWaits.MayNeedCallingThread(this);
    }
}
