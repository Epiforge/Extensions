namespace Epiforge.Extensions.Expressions.Observable.Query;

/// <summary>
/// The part of a query's turn by which the thread which has it is found
/// </summary>
abstract class HeldTurn
{
    private protected int holder;

    /// <summary>
    /// Gets the number of the thread which has the turn, or zero while no thread is known to
    /// </summary>
    internal int Holder =>
        Volatile.Read(ref holder);
}

/// <summary>
/// Keeps the threads which wait for something of a consumer's, such as a synchronization context, beside those which wait for a turn, so that a thread which the one with the turn may itself be waiting for leaves its change rather than wait for it, as each would then wait for the other until the bound; any other thread goes on waiting, which is what keeps it from handing changes faster than they are taken
/// </summary>
static class TurnWaits
{
    static readonly object access = new();
    /// <summary>
    /// How many waits of either kind have begun, by which a thread waiting for a turn finds that it is to look again; only written under the lock
    /// </summary>
    static int begun;
    /// <summary>
    /// The threads waiting for something of a consumer's, each with the object which synchronizes a query, whether only its lock does, and whether what was sent arrived on the very thread which sent it, which then waits for nobody
    /// </summary>
    static readonly List<(int Thread, object Synchronizer, bool IsLock, bool HasArrived)> outside = [];
    /// <summary>
    /// The number of the thread which last did the library's work for each object which synchronizes a query, by which the thread of a user interface is known where its context at the moment is not the one a query was given; zero where only threads which sent that work themselves have done it, since the object then has no thread of its own that is known
    /// </summary>
    static readonly ConditionalWeakTable<object, StrongBox<int>> reached = new();
    /// <summary>
    /// How many of the waits in <see cref="outside"/> are the calling thread's
    /// </summary>
    [ThreadStatic]
    static int sending;
    /// <summary>
    /// The threads waiting for a turn, each with the turn and the change it handed, which it waits on
    /// </summary>
    static readonly List<(int Thread, HeldTurn Turn, object Change)> waiting = [];

    /// <summary>
    /// Gets how many waits of either kind have begun
    /// </summary>
    internal static int Begun =>
        Volatile.Read(ref begun);

    /// <summary>
    /// Notes that the calling thread waits, until the scope yielded is disposed of, for the synchronization context, the object a callback was given or, where only its lock synchronizes the query, the object specified
    /// </summary>
    internal static Scope BeginOutside(object synchronizer, bool isLock = false)
    {
        (int, HeldTurn, object Change)[]? toLook;
        using (OwedInterrupts.EnterLeaf(access))
        {
            outside.Add((Environment.CurrentManagedThreadId, synchronizer, isLock, false));
            ++sending;
            toLook = BeganWithAccess();
        }
        HaveLook(toLook);
        return new(true);
    }

    /// <summary>
    /// Notes that the calling thread waits for the turn specified, on the change specified, until the scope yielded is disposed of
    /// </summary>
    internal static Scope BeginTurn(HeldTurn turn, object change)
    {
        (int, HeldTurn, object Change)[]? toLook;
        using (OwedInterrupts.EnterLeaf(access))
        {
            toLook = BeganWithAccess();
            waiting.Add((Environment.CurrentManagedThreadId, turn, change));
        }
        HaveLook(toLook);
        return new(false);
    }

    static (int, HeldTurn, object Change)[]? BeganWithAccess()
    {
        Volatile.Write(ref begun, begun + 1);
        return waiting.Count == 0 ? null : waiting.ToArray();
    }

    /// <summary>
    /// Finds where the latest wait for a turn of the thread specified is kept, yielding -1 where it has none, with nothing allocated, since it is asked for every change sent
    /// </summary>
    static int LastWaitingWithAccess(int thread)
    {
        var last = waiting.Count - 1;
        while (last >= 0 && waiting[last].Thread != thread)
            --last;
        return last;
    }

    static void HaveLook((int, HeldTurn, object Change)[]? toLook)
    {
        if (toLook is not null)
            foreach (var (_, _, change) in toLook)
                using (OwedInterrupts.EnterLeaf(change))
                    Monitor.PulseAll(change);
    }

    /// <summary>
    /// Determines whether the thread which has the specified turn may be waiting for the calling thread, itself or through the turns of others
    /// </summary>
    internal static bool MayNeedCallingThread(HeldTurn turn)
    {
        using (OwedInterrupts.EnterLeaf(access))
        {
            var thread = turn.Holder;
            for (var passed = 0; passed <= waiting.Count; ++passed)
            {
                var last = outside.Count - 1;
                while (last >= 0 && outside[last].Thread != thread)
                    --last;
                if (last >= 0 && !outside[last].HasArrived)
                    return MayBeCallingThread(outside[last].Synchronizer, outside[last].IsLock);
                var next = LastWaitingWithAccess(thread);
                if (next < 0)
                    return false;
                thread = waiting[next].Turn.Holder;
            }
            return false;
        }
    }

    /// <summary>
    /// Determines whether what waits for the object specified may be waiting for the calling thread: one with its lock, one doing work of the library the context specified was given to run, one the context specified is current on, or one with a context which last did the library's work for the object, or may be the first to, unless it is the thread pool's, whose threads serve every context
    /// </summary>
    static bool MayBeCallingThread(object synchronizer, bool isLock)
    {
        if (Monitor.IsEntered(synchronizer) || synchronizer is SynchronizationContext context && ContextWork.IsWithin(context))
            return true;
        if (isLock || SynchronizationContext.Current is not { } current)
            return false;
        if (ReferenceEquals(current, synchronizer))
            return true;
        return !Thread.CurrentThread.IsThreadPoolThread && (!reached.TryGetValue(synchronizer, out var thread) || Volatile.Read(ref thread.Value) == Environment.CurrentManagedThreadId);
    }

    /// <summary>
    /// Notes that work sent to the object specified arrived on the calling thread, yielding <c>false</c> where that thread is not the one which sent it
    /// </summary>
    internal static bool ArrivesWhereSent(object synchronizer)
    {
        if (sending == 0)
            return false;
        using (OwedInterrupts.EnterLeaf(access))
            for (var i = outside.Count - 1; i >= 0; --i)
                if (outside[i].Thread == Environment.CurrentManagedThreadId && ReferenceEquals(outside[i].Synchronizer, synchronizer))
                {
                    outside[i] = outside[i] with { HasArrived = true };
                    return true;
                }
        return false;
    }

    /// <summary>
    /// Notes that the calling thread does the library's work for the specified synchronization context, or object a callback was given, which says nothing of whose thread it is where that thread sent the work itself
    /// </summary>
    internal static void Reached(object synchronizer)
    {
        if (!reached.TryGetValue(synchronizer, out _))
            OwedInterrupts.Leaf(synchronizer, static synchronizer => reached.GetValue(synchronizer, static _ => new()));
        if (!ArrivesWhereSent(synchronizer) && reached.TryGetValue(synchronizer, out var thread))
            Volatile.Write(ref thread.Value, Environment.CurrentManagedThreadId);
    }

    /// <summary>
    /// Ends the latest wait of its kind the calling thread began as it is disposed of
    /// </summary>
    internal readonly ref struct Scope(bool isOutside)
    {
        public void Dispose()
        {
            var thread = Environment.CurrentManagedThreadId;
            using (OwedInterrupts.EnterLeaf(access))
                if (isOutside)
                {
                    var last = outside.Count - 1;
                    while (outside[last].Thread != thread)
                        --last;
                    outside.RemoveAt(last);
                    --sending;
                }
                else
                    waiting.RemoveAt(LastWaitingWithAccess(thread));
        }
    }
}
