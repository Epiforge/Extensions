namespace Epiforge.Extensions.Expressions.Observable;

/// <summary>
/// What is told that the barrier owed for its first listening has been put
/// </summary>
interface IFirstListening
{
    void Paid();
}

/// <summary>
/// What a thread owes for having added the first handler to an event of an object it then reads: a thread changing that object may have stored its change and then found no handler, its store still in its own buffer as the reading thread read, so the reading thread puts a barrier on every processor between adding the handler and the read that counts, after which either the changing thread found the handler or the read finds the change
/// </summary>
/// <remarks>
/// Within a build of an observation or a take of a query's turn the barrier is put once for every handler added before the next read which counts, by <see cref="Settle"/> before that read, and at the latest as the outermost build or take ends, when what is owed is told it has been paid. Outside both, it is put as the handler is added. What reads each object as it listens to it, as the graph does, puts the barrier itself as it listens
/// </remarks>
static class FirstListening
{
    [ThreadStatic]
    static int depth;
    [ThreadStatic]
    static bool owed;
    [ThreadStatic]
    static List<IFirstListening>? paying;

    /// <summary>
    /// Notes that the calling thread added the first handler to an event of an object, or joined one another thread added and has yet to put its barrier for, the specified listening to be told once the barrier has been put; yields whether the barrier was put at once, as it is outside every build and take, in which case the listening is not told
    /// </summary>
    internal static bool Added(IFirstListening? listening)
    {
        if (depth == 0)
        {
            Interlocked.MemoryBarrierProcessWide();
            return true;
        }
        owed = true;
        if (listening is not null)
            (paying ??= []).Add(listening);
        return false;
    }

    /// <summary>
    /// Begins a build or a take, at the end of the outermost of which what is owed is paid
    /// </summary>
    internal static Scope Begin()
    {
        ++depth;
        return new Scope();
    }

    /// <summary>
    /// Puts the barrier owed, if any, ahead of a read which counts
    /// </summary>
    internal static void Settle()
    {
        if (!owed)
            return;
        owed = false;
        Interlocked.MemoryBarrierProcessWide();
    }

    internal readonly ref struct Scope
    {
        /// <summary>
        /// Ends the build or take, paying what is owed where it is the outermost
        /// </summary>
        public void Dispose()
        {
            if (--depth != 0)
                return;
            Settle();
            if (paying is not { Count: > 0 } owing)
                return;
            for (var i = 0; i < owing.Count; ++i)
                owing[i].Paid();
            owing.Clear();
        }
    }
}
