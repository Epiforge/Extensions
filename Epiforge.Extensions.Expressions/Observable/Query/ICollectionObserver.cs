namespace Epiforge.Extensions.Expressions.Observable.Query;

/// <summary>
/// Represents an observer of collections
/// </summary>
public interface ICollectionObserver
{
    /// <summary>
    /// Gets the observer of expressions which goes with this one: the one it was made with, or else one of its own with the same options
    /// </summary>
    /// <remarks>
    /// What that observes isn't counted or reported by this observer.
    /// </remarks>
    IExpressionObserver ExpressionObserver { get; }

    /// <summary>
    /// Gets how many queries of this observer were handed out and not disposed of yet, those which lambdas made and which are still kept for them included
    /// </summary>
    /// <remarks>
    /// This is for finding leaks in tests. A query is no longer counted once its <see cref="IDisposable.Dispose"/> has returned. What lambdas made for it may be counted longer: until the end of a change under way, or until the last copy which a synchronization context or callback is told of no longer shows it.
    /// </remarks>
    int QueriesHeld { get; }

    /// <summary>
    /// Occurs when the library caught an exception of code which is not its own, which it keeps from whoever made the change
    /// </summary>
    /// <remarks>
    /// Handle this when you begin to use an observer. An exception which no handler marks as handled is thrown again on the thread pool, which ends the program.
    /// </remarks>
    event EventHandler<ObserverUnhandledExceptionEventArgs>? UnhandledException;

    /// <summary>
    /// Observes the specified sequence, which is read just once unless it announces its changes
    /// </summary>
    /// <param name="enumerable">The sequence to observe</param>
    [return: DisposeWhenDiscarded]
    IObservableCollectionQuery<object?> ObserveEnumerable(IEnumerable enumerable);

    /// <summary>
    /// Observes the specified sequence, which is read just once unless it announces its changes
    /// </summary>
    /// <param name="enumerable">The sequence to observe</param>
    [return: DisposeWhenDiscarded]
    IObservableCollectionQuery<TElement> ObserveEnumerable<TElement>(IEnumerable<TElement> enumerable);

    /// <summary>
    /// Observes the specified list, which is read just once unless it announces its changes
    /// </summary>
    /// <param name="list">The list to observe</param>
    [return: DisposeWhenDiscarded]
    IObservableCollectionQuery<TElement> ObserveList<TElement>(IList<TElement> list);

    /// <summary>
    /// Observes the specified dictionary, which has to announce its changes for them to be followed
    /// </summary>
    /// <remarks>
    /// One which announces nothing is read as it is now, and not followed. A lambda which observes one that it captured does so once for all elements, so that those which come later get what was in the dictionary when the lambda first observed it. If the dictionary is a query, what this yields belongs to the observer of that query, which counts it and reports for it.
    /// </remarks>
    /// <param name="dictionary">The dictionary to observe</param>
    [return: DisposeWhenDiscarded]
    IObservableDictionaryQuery<TKey, TValue> ObserveReadOnlyDictionary<TKey, TValue>(IReadOnlyDictionary<TKey, TValue> dictionary)
        where TKey : notnull;

    /// <summary>
    /// Observes the specified read-only list
    /// </summary>
    /// <remarks>
    /// A list which announces nothing is read as it is now, and not followed. A lambda which observes one that it captured does so once for all elements, so that those which come later get what was in the list when the lambda first observed it. If the list is a query, what this yields belongs to the observer of that query, which counts it and reports for it.
    /// </remarks>
    /// <param name="readOnlyList">The read-only list to observe</param>
    [return: DisposeWhenDiscarded]
    IObservableCollectionQuery<TElement> ObserveReadOnlyList<TElement>(IReadOnlyList<TElement> readOnlyList);
}
