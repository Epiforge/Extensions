namespace Epiforge.Extensions.Expressions.Observable.Query;

/// <summary>
/// A thread of a cycle of threads waiting for locks of the library: the lock it holds which the thread before it in the cycle waits for, and the lock it waits for
/// </summary>
public sealed class DeadlockedThread
{
    internal DeadlockedThread(int managedThreadId, string? name, string holds, string waitsFor)
    {
        ManagedThreadId = managedThreadId;
        Name = name;
        Holds = holds;
        WaitsFor = waitsFor;
    }

    /// <summary>
    /// Gets a description of the lock this thread holds which the thread before it in the cycle waits for, naming what the lock guards and whose it is
    /// </summary>
    public string Holds { get; }

    /// <summary>
    /// Gets the managed identifier of the thread
    /// </summary>
    public int ManagedThreadId { get; }

    /// <summary>
    /// Gets the name of the thread, if it has one
    /// </summary>
    public string? Name { get; }

    /// <summary>
    /// Gets a description of the lock this thread waits for, naming what the lock guards and whose it is
    /// </summary>
    public string WaitsFor { get; }

    /// <summary>
    /// Describes the thread, the lock it holds and the lock it waits for
    /// </summary>
    public override string ToString() =>
        $"thread {ManagedThreadId}{(Name is null ? string.Empty : $" ({Name})")} holds {Holds} and waits for {WaitsFor}";
}
