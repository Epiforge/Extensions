namespace Epiforge.Extensions.Expressions.Observable.Query;

/// <summary>
/// What the announcement of a change of a sequence says of it
/// </summary>
static class ChangeDescription
{
    /// <summary>
    /// The type of the list the runtime makes of one item by itself, which reads nothing of the consumer's
    /// </summary>
    static readonly Type singleItemList = new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Add, new object(), 0).NewItems!.GetType();

    /// <summary>
    /// Yields a change a sequence of the consumer's announced with lists of this library's own in place of any of the consumer's, each read here, once, so that whatever is told of the change after reads nothing of the consumer's, which could throw, or say something else by then; whatever reading throws is thrown
    /// </summary>
    /// <remarks>
    /// Every item the change names is found to be of the type of the sequence's elements, throwing where one is not, since what is told of the change after casts them, and those which went and those which moved are none of what is put in a copy of the sequence
    /// </remarks>
    internal static NotifyCollectionChangedEventArgs Read<TElement>(NotifyCollectionChangedEventArgs e)
    {
        var (newItems, oldItems) = (e.NewItems, e.OldItems);
        if (IsOwn(newItems) && IsOwn(oldItems))
        {
            if (newItems is { Count: > 0 })
                _ = (TElement)newItems[0]!;
            if (oldItems is { Count: > 0 })
                _ = (TElement)oldItems[0]!;
            return e;
        }
        return e.Action switch
        {
            NotifyCollectionChangedAction.Add => new(e.Action, Read<TElement>(newItems), e.NewStartingIndex),
            NotifyCollectionChangedAction.Move => new(e.Action, Read<TElement>(newItems ?? oldItems), e.NewStartingIndex, e.OldStartingIndex),
            NotifyCollectionChangedAction.Remove => new(e.Action, Read<TElement>(oldItems), e.OldStartingIndex),
            NotifyCollectionChangedAction.Replace => new(e.Action, Read<TElement>(newItems)!, Read<TElement>(oldItems)!, e.OldStartingIndex),
            _ => e
        };
    }

    static bool IsOwn(IList? items) =>
        items is null || items.GetType() == singleItemList;

    static IList? Read<TElement>(IList? items)
    {
        if (items is null)
            return items;
        var read = new object?[items.Count];
        for (var i = 0; i < read.Length; ++i)
            _ = (TElement)(read[i] = items[i])!;
        return read;
    }

    /// <summary>
    /// Determines whether a change says precisely what it did to a sequence which held the number of elements specified
    /// </summary>
    internal static bool IsPrecise(NotifyCollectionChangedEventArgs e, int count) =>
        e.Action switch
        {
            NotifyCollectionChangedAction.Add => e.NewItems is not null && e.NewStartingIndex >= 0 && e.NewStartingIndex <= count,
            NotifyCollectionChangedAction.Remove => e.OldItems is { } oldItems && e.OldStartingIndex >= 0 && e.OldStartingIndex + oldItems.Count <= count,
            NotifyCollectionChangedAction.Replace => e.OldItems is { } replacedItems && e.NewItems is not null && e.OldStartingIndex >= 0 && e.OldStartingIndex + replacedItems.Count <= count,
            NotifyCollectionChangedAction.Move => e.OldItems is { } movedItems && e.OldStartingIndex >= 0 && e.NewStartingIndex >= 0 && e.OldStartingIndex + movedItems.Count <= count && e.NewStartingIndex + movedItems.Count <= count,
            _ => false
        };
}
