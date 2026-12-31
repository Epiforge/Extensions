namespace Epiforge.Extensions.Expressions.Observable.Query;

/// <summary>
/// Finds an element of a query by its key: every one which that query shows, and no other
/// </summary>
interface IIndex<TKey, T>
{
    /// <summary>
    /// Whether two keys are one here
    /// </summary>
    bool AreAlike(TKey x, TKey y);

    /// <summary>
    /// What tells two keys apart, if that has a hash code to go with it
    /// </summary>
    IEqualityComparer<TKey>? Comparer { get; }

    Link<T>? Find(TKey key);

    /// <summary>
    /// What the keys are sorted by, if they are
    /// </summary>
    IComparer<TKey>? Order { get; }
}

/// <summary>
/// Finds only those keys and values which a filter over another query lets through
/// </summary>
/// <remarks>
/// While that query is ahead of the filter it may no longer find what the filter still shows, so the filter's own are searched.
/// </remarks>
sealed class FilteredIndex<TKey, TValue>(IIndex<TKey, KeyValuePair<TKey, TValue>> below, Filter<KeyValuePair<TKey, TValue>> filter) :
    IIndex<TKey, KeyValuePair<TKey, TValue>>
{
    public bool AreAlike(TKey x, TKey y) =>
        below.AreAlike(x, y);

    public IEqualityComparer<TKey>? Comparer =>
        below.Comparer;

    public IComparer<TKey>? Order =>
        below.Order;

    public Link<KeyValuePair<TKey, TValue>>? Find(TKey key)
    {
        if (!filter.IsPassed)
            return below.Find(key) is { } link ? filter.Find(link) : null;
        for (var i = 0; i < filter.Count; ++i)
            if (filter.LinkAt(i) is var shown && AreAlike(shown.Root.Element.Key, key))
                return shown;
        return null;
    }
}

/// <summary>
/// Finds keys and values as another does, and besides those whose key only the order of a dictionary below takes for the same
/// </summary>
/// <remarks>
/// An order has no hash codes, so where it may take keys for the same which aren't equal, all are searched for one which isn't found.
/// </remarks>
sealed class SortedIndex<TKey, TValue>(IIndex<TKey, KeyValuePair<TKey, TValue>> equal, Query<KeyValuePair<TKey, TValue>> query, IComparer<TKey> order) :
    IIndex<TKey, KeyValuePair<TKey, TValue>>
{
    readonly bool isEqualEnough = ReferenceEquals(order, equal.Comparer) || typeof(TKey).IsPrimitive && ReferenceEquals(order, Comparer<TKey>.Default);

    public bool AreAlike(TKey x, TKey y) =>
        order.Compare(x, y) == 0;

    public IEqualityComparer<TKey>? Comparer =>
        equal.Comparer;

    public Link<KeyValuePair<TKey, TValue>>? Find(TKey key)
    {
        if (equal.Find(key) is { } found)
            return found;
        for (var i = 0; !isEqualEnough && i < query.Count; ++i)
            if (query.LinkAt(i) is var link && AreAlike(link.Root.Element.Key, key))
                return link;
        return null;
    }

    public IComparer<TKey>? Order =>
        order;
}
