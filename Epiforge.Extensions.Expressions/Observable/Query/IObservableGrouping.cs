namespace Epiforge.Extensions.Expressions.Observable.Query;

/// <summary>
/// Represents the elements of a query which have a key in common, in the order of that query
/// </summary>
/// <typeparam name="TKey">The type of the key</typeparam>
/// <typeparam name="TElement">The type of the elements</typeparam>
/// <remarks>It belongs to the query which groups, and ends once that query and everything built over its groupings is disposed of, or, for <c>ObserveGroupBy</c>, when its last element leaves; disposing of the grouping itself does nothing</remarks>
public interface IObservableGrouping<TKey, TElement> :
    IObservableCollectionQuery<TElement>
{
    /// <summary>
    /// Gets the key which the elements have in common
    /// </summary>
    TKey Key { get; }
}
