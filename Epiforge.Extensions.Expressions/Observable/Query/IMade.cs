namespace Epiforge.Extensions.Expressions.Observable.Query;

/// <summary>
/// What the engine itself hands out, when a lambda made it
/// </summary>
interface IMade
{
    /// <summary>
    /// Has this hear nothing more of what it is made from, on the thread which changes that, and yields when it left if it is a copy, or null if it is disposed of already
    /// </summary>
    /// <remarks>
    /// A copy isn't, since others may still show it. Any other query is, since it belongs to this thread.
    /// </remarks>
    int? Discard();

    /// <summary>
    /// Whether that was asked for
    /// </summary>
    bool IsDiscarded { get; }
}
