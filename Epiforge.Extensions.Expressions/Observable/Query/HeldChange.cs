namespace Epiforge.Extensions.Expressions.Observable.Query;

/// <summary>
/// Whether a copy of a sequence of the consumer's holds a change the sequence is announcing already, having been read once the sequence had made the change and before the query keeping the copy was told of it, as one is which is read when something else which hears the sequence, such as its count, builds the query or changes what it reads
/// </summary>
static class HeldChange
{
    /// <summary>
    /// Tells whether two elements are the very same one, or equal values where they are not references, boxed or not
    /// </summary>
    internal sealed class SameElement<TElement> :
        IEqualityComparer<TElement>
    {
        internal static readonly SameElement<TElement> Instance = new();

        public bool Equals(TElement? x, TElement? y) =>
            typeof(TElement).IsValueType ? EqualityComparer<TElement>.Default.Equals(x, y) : ReferenceEquals(x, y) || x is ValueType && x.Equals(y);

        public int GetHashCode(TElement obj) =>
            obj?.GetHashCode() ?? 0;
    }

    /// <summary>
    /// Determines whether a copy no change has been made to since its sequence was read holds the change the sequence is announcing
    /// </summary>
    /// <remarks>
    /// A copy which does not hold the change differs from the sequence unless the change leaves the sequence as it was, which is not one the copy holds, so that it is made and announced as any other; where the sequence or the change cannot be read as it is announced, the change is taken as one the copy does not hold
    /// </remarks>
    /// <param name="copy">The copy</param>
    /// <param name="sequence">The sequence</param>
    /// <param name="counted">The sequence, where it says how many elements it has other than as a collection of the type of its elements</param>
    /// <param name="e">The change</param>
    internal static bool IsIn<TElement>(List<TElement> copy, IEnumerable<TElement> sequence, ICollection? counted, NotifyCollectionChangedEventArgs e)
    {
        try
        {
            return (counted is null || counted.Count == copy.Count) && sequence.SequenceEqual(copy, SameElement<TElement>.Instance) && !LeavesAsItWas(copy, e);
        }
        catch (ThreadInterruptedException ex) when (OwedInterrupts.Owe(ex))
        {
            return false;
        }
        catch (Exception)
        {
            return false;
        }
    }

    /// <summary>
    /// Determines whether a change would leave a copy as it is, as a move which does not say precisely what it did may
    /// </summary>
    static bool LeavesAsItWas<TElement>(List<TElement> copy, NotifyCollectionChangedEventArgs e)
    {
        switch (e.Action)
        {
            case NotifyCollectionChangedAction.Add:
                return e.NewItems!.Count == 0;
            case NotifyCollectionChangedAction.Remove:
                return e.OldItems!.Count == 0;
            case NotifyCollectionChangedAction.Replace:
                return e.OldItems!.Cast<TElement>().SequenceEqual(e.NewItems!.Cast<TElement>(), SameElement<TElement>.Instance);
            default:
                if (!ChangeDescription.IsPrecise(e, copy.Count))
                    return true;
                var moved = e.OldItems!.Count;
                var first = Math.Min(e.OldStartingIndex, e.NewStartingIndex);
                var affected = Math.Abs(e.OldStartingIndex - e.NewStartingIndex) + moved;
                for (var i = 0; i < affected; ++i)
                    if (!SameElement<TElement>.Instance.Equals(copy[first + i], copy[first + (i + moved) % affected]))
                        return false;
                return true;
        }
    }
}
