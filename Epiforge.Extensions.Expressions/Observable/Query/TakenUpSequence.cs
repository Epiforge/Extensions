namespace Epiforge.Extensions.Expressions.Observable.Query;

/// <summary>
/// How far into the changes of a sequence a query which keeps a copy of it has gone, by the numbers of those changes where the sequence is a query of this library, whichever observer it is of, and by nothing otherwise
/// </summary>
/// <remarks>
/// The sequence is heard before it is read, so that no change is missed, and its number is read both before and after it is, so that what was read is known to hold every change up to the first number and none after the second. A change numbered up to the first is ignored; while any up to the second is to come, the next has the sequence read again rather than be made to a copy which may hold it already, and so does one which comes ahead of another made before it, as one made by a handler of that one does
/// </remarks>
struct TakenUpSequence(IEnumerable sequence)
{
    readonly ICollection? counted = sequence is IObservableQuery ? null : sequence as ICollection;
    long heard;
    readonly ObservableQuery? query = (sequence as IObservableQueryHandle)?.Query;
    long read;

    /// <summary>
    /// Gets the number of the change being delivered to the calling query, or zero where it has none
    /// </summary>
    internal readonly long Delivering =>
        ObservableQuery.DeliveringNumberOf(query);

    /// <summary>
    /// Gets whether the sequence is a query of this library
    /// </summary>
    internal readonly bool IsOfQuery =>
        query is not null;

    /// <summary>
    /// Copies what the sequence holds, with room for more where it says how many elements it has, which a query of this library is not asked, since that may have it enumerate a sequence of the consumer's or wait for a synchronization context
    /// </summary>
    /// <exception cref="InvalidOperationException">The number of elements the sequence has changed as they were copied</exception>
    readonly List<TElement> CopyOf<TElement>(IEnumerable<TElement> sequence)
    {
        if (sequence is not IObservableQuery)
        {
            if (sequence is ICollection<TElement> collection)
                return CopyOf(collection);
            if (counted?.Count is { } count and > 0)
            {
                var copy = new List<TElement>(CopyCapacity.WithRoom(count));
                copy.AddRange(sequence);
                return copy;
            }
        }
        return ObservableCollectionQuery<TElement>.CopyOf(sequence);
    }

    /// <summary>
    /// Copies a collection, throwing where its count is found to have changed meanwhile, as enumerating it would, since it copies itself without saying so, and one with room for more would then be wrong
    /// </summary>
    static List<TElement> CopyOf<TElement>(ICollection<TElement> collection)
    {
        const string changed = "The collection was modified as it was copied to be observed.";
        var count = collection.Count;
        var copy = new List<TElement>(CopyCapacity.WithRoom(count));
        try
        {
            copy.AddRange(collection);
        }
        catch (ArgumentException ex) when (collection.Count != count)
        {
            throw new InvalidOperationException(changed, ex);
        }
        if (collection.Count != copy.Count)
            throw new InvalidOperationException(changed);
        return copy;
    }

    /// <summary>
    /// Determines whether what was last read holds a change already
    /// </summary>
    internal readonly bool Holds(long number) =>
        query is not null && number <= heard;

    /// <summary>
    /// Places the change being delivered, yielding <c>false</c> where the copy holds it already, and turning it into a reset where the sequence is to be read again for it
    /// </summary>
    internal bool Place(ref NotifyCollectionChangedEventArgs e)
    {
        var number = Delivering;
        if (number == 0)
            return true;
        if (number <= heard)
            return false;
        if (number != heard + 1 || read > heard)
            e = new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Reset);
        heard = number;
        return true;
    }

    /// <summary>
    /// Reads what the sequence holds
    /// </summary>
    internal List<TElement> Read<TElement>(IEnumerable<TElement> sequence)
    {
        var before = query?.ContentsNumber ?? 0;
        var elements = CopyOf(sequence);
        ObservableQuerySeams.Read?.Invoke(sequence);
        if (query is null)
            return elements;
        var (after, hasShownMore) = query.ReadPosition();
        heard = before;
        read = hasShownMore ? after + 1 : after;
        return elements;
    }
}
