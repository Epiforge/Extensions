namespace Epiforge.Extensions.Expressions.Observable;

/// <summary>
/// Something whose locks a report of deadlocked threads names, describing itself by its <see cref="object.ToString"/> and saying where such a report is delivered
/// </summary>
interface ILockOwner
{
    /// <summary>
    /// Gets the logger to which a report of a deadlock involving a lock of this owner is written, if any
    /// </summary>
    ILogger? DeadlockLogger { get; }

    /// <summary>
    /// Gets the collection observer which raises <see cref="Query.CollectionObserver.QueriesDeadlocked"/> for a deadlock involving a lock of this owner, if any
    /// </summary>
    Query.CollectionObserver? DeadlockObserver { get; }

    /// <summary>
    /// Gets whether the calling thread, interrupted as it waits for a lock of this owner, waits for it again and is owed the interrupt, since what it would abandon is a change no other thread will take
    /// </summary>
    bool WaitsPastInterrupts { get; }
}
