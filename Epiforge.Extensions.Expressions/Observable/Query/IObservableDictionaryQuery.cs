namespace Epiforge.Extensions.Expressions.Observable.Query;

/// <summary>
/// Represents a dictionary query
/// </summary>
/// <typeparam name="TKey">The type of the keys</typeparam>
/// <typeparam name="TValue">The type of the values</typeparam>
public partial interface IObservableDictionaryQuery<TKey, TValue> :
    IObservableQuery,
    IReadOnlyObservableRangeDictionary<TKey, TValue>
    where TKey : notnull
{
    /// <summary>
    /// Occurs when the dictionary changes
    /// </summary>
    new event EventHandler<NotifyDictionaryChangedEventArgs<TKey, TValue>>? DictionaryChanged;

    /// <summary>
    /// Gets what the expressions of this query and of those it was made over threw, as long as they still would, and what is wrong with keys; an <see cref="AggregateException"/> if there are several, or <c>null</c> if there is none
    /// </summary>
    Exception? OperationFault { get; }

    /// <summary>
    /// Observes a dictionary of what two functions yield for each key and its value
    /// </summary>
    /// <param name="keySelector">What yields the new key</param>
    /// <param name="valueSelector">What yields the new value</param>
    /// <remarks>Where several get the same key, the first has it and the others are a fault, until they get other keys or the first leaves</remarks>
    [return: DisposeWhenDiscarded]
    IObservableDictionaryQuery<TResultKey, TResultValue> ObserveSelect<TResultKey, TResultValue>(Expression<Func<TKey, TValue, TResultKey>> keySelector, Expression<Func<TKey, TValue, TResultValue>> valueSelector)
        where TResultKey : notnull;

    /// <summary>
    /// Observes a dictionary of what two functions yield for each key and its value
    /// </summary>
    /// <param name="keySelector">What yields the new key</param>
    /// <param name="valueSelector">What yields the new value</param>
    /// <param name="equalityComparer">What compares the new keys</param>
    /// <remarks>Where several get the same key, the first has it and the others are a fault, until they get other keys or the first leaves</remarks>
    [return: DisposeWhenDiscarded]
    IObservableDictionaryQuery<TResultKey, TResultValue> ObserveSelect<TResultKey, TResultValue>(Expression<Func<TKey, TValue, TResultKey>> keySelector, Expression<Func<TKey, TValue, TResultValue>> valueSelector, IEqualityComparer<TResultKey> equalityComparer)
        where TResultKey : notnull;

    /// <summary>
    /// Observes the values, in the order in which their keys came
    /// </summary>
    [return: DisposeWhenDiscarded]
    IObservableCollectionQuery<TValue> ObserveToCollection();

    /// <summary>
    /// Observes what a function yields for each key and its value, in the order in which the keys came
    /// </summary>
    /// <param name="selector">What yields the element</param>
    [return: DisposeWhenDiscarded]
    IObservableCollectionQuery<TElement> ObserveToCollection<TElement>(Expression<Func<TKey, TValue, TElement>> selector);

    /// <summary>
    /// Observes the value of a key, which is a fault while the key isn't there
    /// </summary>
    /// <param name="key">The key</param>
    [return: DisposeWhenDiscarded]
    IObservableScalarQuery<TValue> ObserveValueFor(TKey key);

    /// <summary>
    /// Observes the value of a key, which is the default while the key isn't there
    /// </summary>
    /// <param name="key">The key</param>
    [return: DisposeWhenDiscarded]
    IObservableScalarQuery<TValue?> ObserveValueForOrDefault(TKey key);

    /// <summary>
    /// Observes those keys and values which satisfy a condition
    /// </summary>
    /// <param name="predicate">The condition</param>
    [return: DisposeWhenDiscarded]
    IObservableDictionaryQuery<TKey, TValue> ObserveWhere(Expression<Func<TKey, TValue, bool>> predicate);
}
