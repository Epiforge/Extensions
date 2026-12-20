namespace Epiforge.Extensions.Expressions.Observable;

/// <summary>
/// Something whose locks a report of deadlocked threads names, describing itself by its <see cref="object.ToString"/> and saying where such a report is written
/// </summary>
interface ILockOwner
{
    /// <summary>
    /// Gets the logger to which a report of a deadlock involving a lock of this owner is written, if any
    /// </summary>
    ILogger? DeadlockLogger { get; }

    /// <summary>
    /// Gets whether the calling thread, interrupted as it waits for a lock of this owner, waits for it again and is owed the interrupt, since what it would abandon is a change no other thread will take
    /// </summary>
    bool WaitsPastInterrupts { get; }
}
