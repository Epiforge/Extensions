namespace Epiforge.Extensions.Expressions.Observable.Query;

/// <summary>
/// One element of another query, found by its place
/// </summary>
/// <param name="over">The other query</param>
/// <param name="placeFor">Finds the place for how many elements there are, and isn't asked while there are none</param>
/// <param name="ifNone">The fault while there are none, or <c>null</c> if the default will do</param>
/// <param name="ifOutside">The fault where the place is outside the query, or <c>null</c> if the default will do</param>
/// <param name="isToBeAlone">Whether more than one element is a fault</param>
sealed class ElementAt<T>(Query<T> over, Func<int, int> placeFor, Exception? ifNone, Exception? ifOutside = null, bool isToBeAlone = false) :
    Whole<T, T>(over)
{
    Subject<T>? from;
    bool isFromTheSame;

    protected override bool IsFromTheSame =>
        isFromTheSame;

    protected override Exception? Evaluate(out T value)
    {
        var before = from;
        (from, isFromTheSame, value) = (null, false, default!);
        var count = Over.Count;
        if (count == 0)
            return ifNone;
        if (isToBeAlone && count > 1)
            return Refusals.Several;
        var place = placeFor(count);
        if ((uint)place >= (uint)count)
            return ifOutside;
        from = Over.LinkAt(place).Root;
        (isFromTheSame, value) = (ReferenceEquals(before, from), from.Element);
        return null;
    }
}

/// <summary>
/// Why there is no element to yield; each is one object, so that a query which has the same reason as before has nothing to tell
/// </summary>
static class Refusals
{
    internal static readonly Exception None = new InvalidOperationException("Sequence contains no elements");
    internal static readonly Exception Outside = new ArgumentOutOfRangeException("index");
    internal static readonly Exception Several = new InvalidOperationException("Sequence contains more than one element");
}
