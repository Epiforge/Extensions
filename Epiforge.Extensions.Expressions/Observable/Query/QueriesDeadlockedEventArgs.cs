namespace Epiforge.Extensions.Expressions.Observable.Query;

/// <summary>
/// Provides data for <see cref="CollectionObserver.QueriesDeadlocked"/>: the threads found waiting in a cycle for locks of the library
/// </summary>
public sealed class QueriesDeadlockedEventArgs :
    EventArgs
{
    internal QueriesDeadlockedEventArgs(DeadlockedThread[] threads) =>
        Threads = Array.AsReadOnly(threads);

    /// <summary>
    /// Gets the threads of the cycle, each waiting for the lock the next holds, the last waiting for the lock the first holds
    /// </summary>
    public IReadOnlyList<DeadlockedThread> Threads { get; }

    /// <summary>
    /// Describes the cycle, one thread after another
    /// </summary>
    public override string ToString() =>
        string.Join("; ", Threads);
}
