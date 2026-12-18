namespace Epiforge.Extensions.Expressions.Observable.Query;

/// <summary>
/// Enumerates what two enumerators yield, one after the other, both of which were begun before anything is read of either, so that what it yields is what both sequences held as the enumeration began
/// </summary>
sealed class ReadThroughEnumerator<TElement>(IEnumerator<TElement> first, IEnumerator<TElement> second) :
    IEnumerator<TElement>
{
    bool isInSecond;

    public TElement Current =>
        (isInSecond ? second : first).Current;

    object? IEnumerator.Current =>
        Current;

    public void Dispose()
    {
        try
        {
            first.Dispose();
        }
        finally
        {
            second.Dispose();
        }
    }

    public bool MoveNext()
    {
        if (!isInSecond)
        {
            if (first.MoveNext())
                return true;
            isInSecond = true;
        }
        return second.MoveNext();
    }

    public void Reset()
    {
        first.Reset();
        second.Reset();
        isInSecond = false;
    }
}
