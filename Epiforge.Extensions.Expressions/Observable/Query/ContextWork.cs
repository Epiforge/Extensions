namespace Epiforge.Extensions.Expressions.Observable.Query;

/// <summary>
/// Keeps, for each thread, the synchronization contexts whose work it is in the midst of doing for the library, so that what is done within that work is done there rather than sent to a context which would wait for that very work to end, as one over a serial queue does; the context current on the thread does not tell, since such a context is not current where its work runs
/// </summary>
static class ContextWork
{
    [ThreadStatic]
    static List<SynchronizationContext>? contexts;

    /// <summary>
    /// Notes that the calling thread does work the specified context was given to run, until the scope yielded is disposed of
    /// </summary>
    internal static Scope Begin(SynchronizationContext synchronizationContext)
    {
        (contexts ??= []).Add(synchronizationContext);
        return default;
    }

    /// <summary>
    /// Determines whether the calling thread is on the specified context, which is current there or gave it the work it is doing
    /// </summary>
    internal static bool IsOn(SynchronizationContext synchronizationContext) =>
        synchronizationContext == SynchronizationContext.Current || IsWithin(synchronizationContext);

    /// <summary>
    /// Determines whether the calling thread is in the midst of work of the library's which the specified context was given to run
    /// </summary>
    internal static bool IsWithin(SynchronizationContext synchronizationContext)
    {
        if (contexts is { } within)
            for (var i = within.Count - 1; i >= 0; --i)
                if (ReferenceEquals(within[i], synchronizationContext))
                    return true;
        return false;
    }

    /// <summary>
    /// Sends work to the specified context and waits for it, or does it at once where the calling thread is in the midst of work that context was given to run
    /// </summary>
    internal static void Send(SynchronizationContext synchronizationContext, Action work)
    {
        if (IsWithin(synchronizationContext))
            work();
        else
            synchronizationContext.Send(work);
    }

    /// <summary>
    /// Ends the latest work the calling thread began as it is disposed of
    /// </summary>
    internal readonly ref struct Scope
    {
        public void Dispose() =>
            contexts!.RemoveAt(contexts.Count - 1);
    }
}
