namespace Epiforge.Extensions.Expressions.Observable.Query;

/// <summary>
/// Marks, for the lifetime of the scope, what the calling thread does in the call into the library it is in as looking up a consumer's key, or making a query, whose exception goes to the consumer and leaves no query wrong
/// </summary>
/// <remarks>
/// What the library does in a call begun within that one, such as following a change of an element, is not marked, since nothing but a report tells of what it throws
/// </remarks>
readonly ref struct KeyLookUp
{
    /// <summary>
    /// One more than how deep in calls into the library the thread was as the innermost scope began, or zero where there is none
    /// </summary>
    [ThreadStatic]
    static int marked;

    KeyLookUp(int outer) =>
        this.outer = outer;

    readonly int outer;

    /// <summary>
    /// Gets whether what the thread does is marked, which whatever it does outside every call into the library is, being done by the consumer's code
    /// </summary>
    internal static bool IsUnderway =>
        !ObserverReports.IsInside || marked == ObserverReports.Depth + 1;

    internal static KeyLookUp Begin()
    {
        var scope = new KeyLookUp(marked);
        marked = ObserverReports.Depth + 1;
        return scope;
    }

    /// <summary>
    /// Yields a look-up which is marked on whichever thread it is done
    /// </summary>
    internal static Func<T> Carry<T>(Func<T> lookUp) =>
        () =>
        {
            using var scope = Begin();
            return lookUp();
        };

    public void Dispose() =>
        marked = outer;
}