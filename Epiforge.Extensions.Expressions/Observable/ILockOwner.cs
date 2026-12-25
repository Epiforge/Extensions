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
}
