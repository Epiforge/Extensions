namespace Epiforge.Extensions.Expressions.Observable.Query;

/// <summary>
/// Represents the elements of a query grouped by key, where the grouping of any key can be asked for
/// </summary>
/// <typeparam name="TKey">The type of the keys</typeparam>
/// <typeparam name="TElement">The type of the elements</typeparam>
/// <remarks>The indexer yields the same grouping for a key each time, which is empty while no element has that key; the lookup itself shows only groupings which have elements. Since a lookup is a list and a dictionary at once, a method of <see cref="Enumerable"/> has to be told which of them it is meant for, as in <c>lookup.First&lt;IObservableGrouping&lt;int, Runner&gt;&gt;()</c>.</remarks>
public interface IObservableLookupQuery<TKey, TElement> :
    IObservableCollectionQuery<IObservableGrouping<TKey, TElement>>,
    IReadOnlyObservableRangeDictionary<TKey, IObservableGrouping<TKey, TElement>>
    where TKey : notnull
{
    /// <summary>
    /// Occurs when the lookup changes
    /// </summary>
    new event EventHandler<NotifyDictionaryChangedEventArgs<TKey, IObservableGrouping<TKey, TElement>>>? DictionaryChanged;

    /// <summary>
    /// Gets the number of groupings which have elements
    /// </summary>
    new int Count { get; }

    /// <summary>
    /// Gets the grouping of a key, which is what an argument is taken for wherever C# converts it to <typeparamref name="TKey"/> by itself, as an <see cref="int"/> to <see cref="long"/>; any other <see cref="int"/> is a place in the list
    /// </summary>
    /// <param name="key">The key</param>
    new IObservableGrouping<TKey, TElement> this[TKey key] { get; }

    /// <summary>
    /// Returns an enumerator of the groupings which have elements
    /// </summary>
    new IEnumerator<IObservableGrouping<TKey, TElement>> GetEnumerator();
}
