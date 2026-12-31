namespace Epiforge.Extensions.Expressions.Observable.Query;

/// <summary>
/// Provides extensions for observing collections
/// </summary>
public static class CollectionObserverExtensions
{
    /// <summary>
    /// Observes the specified list, which is read just once unless it announces its changes
    /// </summary>
    /// <param name="collectionObserver">The observer</param>
    /// <param name="list">The list to observe</param>
    [return: DisposeWhenDiscarded]
    public static IObservableCollectionQuery<object?> ObserveList(this ICollectionObserver collectionObserver, IList list)
    {
        ArgumentNullException.ThrowIfNull(collectionObserver);
        ArgumentNullException.ThrowIfNull(list);
        return collectionObserver.ObserveEnumerable(list);
    }
}
