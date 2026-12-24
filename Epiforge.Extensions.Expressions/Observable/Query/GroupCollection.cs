namespace Epiforge.Extensions.Expressions.Observable.Query;

/// <summary>
/// Holds the elements of one group of a grouping or a lookup, and removes an element leaving the group by finding the very instance that left, since an equal element beside it is a different element which stayed
/// </summary>
/// <remarks>
/// For a reference type the instance is found by comparing references, which reads none of the elements it passes; a value type has no instance to find, so its first equal element is removed, and where it can hold what could be disposed of, the first which holds the same instances of it (see <see cref="ElementIdentity{TElement}"/>). An element occurring only once is sought from both ends at once, since an element joins a group at its end, so that one which moved lately sits near the end and one which has been there longest near the front, and either is found in as many steps as it is from the nearer end
/// </remarks>
sealed class GroupCollection<T> :
    ObservableRangeCollection<T>
{
    public GroupCollection()
    {
    }

    public GroupCollection(ILogger logger) :
        base(logger)
    {
    }

    static bool IsInstance(T element, T item) =>
        typeof(T).IsValueType ? ElementIdentity<T>.TellsEqualElementsApart ? ElementIdentity<T>.Comparer.Equals(element, item) : EqualityComparer<T>.Default.Equals(element, item) : ReferenceEquals(element, item);

    /// <summary>
    /// Finds the place of an element leaving, or a negative number where it has none, noting what comparing elements of a value type throws as the consumer's comparison
    /// </summary>
    int IndexOfInstance(T item, bool isOnlyOccurrence)
    {
        var noted = HousekeepingFaults.Noted;
        try
        {
            if (Items is List<T> list)
            {
                var elements = CollectionsMarshal.AsSpan(list);
                if (isOnlyOccurrence)
                {
                    for (int front = 0, back = elements.Length - 1; front <= back; ++front, --back)
                    {
                        if (IsInstance(elements[front], item))
                            return front;
                        if (IsInstance(elements[back], item))
                            return back;
                    }
                }
                else if (!typeof(T).IsValueType || ElementIdentity<T>.TellsEqualElementsApart)
                    for (var i = 0; i < elements.Length; ++i)
                        if (IsInstance(elements[i], item))
                            return i;
            }
            return IndexOf(item);
        }
        catch (Exception ex) when (HousekeepingFaults.Note(ex, ObserverFaultKind.ConsumerComparison, null, noted))
        {
            throw;
        }
    }

    internal void RemoveInstance(T item, bool isOnlyOccurrence)
    {
        var index = IndexOfInstance(item, isOnlyOccurrence);
        if (index >= 0)
            RemoveAt(index);
    }
}
