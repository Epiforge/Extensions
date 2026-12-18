namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// Sees which locks of the library the calling thread holds, so that a row can tell that the consumer's code runs under none
/// </summary>
static class LibraryLocks
{
    static readonly FieldInfo held = typeof(ExpressionObserver).Assembly.GetType("Epiforge.Extensions.Expressions.Observable.ObserverReports")!.GetField("locksHeld", BindingFlags.NonPublic | BindingFlags.Static)!;

    /// <summary>
    /// Gets whether the calling thread holds a lock of the library
    /// </summary>
    internal static bool AreHeld =>
        (int)held.GetValue(null)! != 0;
}
