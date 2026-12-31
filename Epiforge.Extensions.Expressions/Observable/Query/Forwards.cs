namespace Epiforge.Extensions.Expressions.Observable.Query;

/// <summary>
/// What a dictionary's operators need to go by way of those of a collection
/// </summary>
static class Forwards
{
    internal static IComparer<TKey> DefaultOrder<TKey>() =>
        Handle<TKey>.ComparerFor<TKey>();

    /// <summary>
    /// Orders pairs by key with a comparer, which is a constant of the lambda so that two which are ordered alike are one
    /// </summary>
    internal static IObservableCollectionQuery<KeyValuePair<TKey, TValue>> ObserveOrderByKey<TKey, TValue>(this IObservableCollectionQuery<KeyValuePair<TKey, TValue>> pairs, IComparer<TKey> comparer)
    {
        ArgumentNullException.ThrowIfNull(comparer);
        var pair = Expression.Parameter(typeof(KeyValuePair<TKey, TValue>));
        var place = Expression.New(typeof(Place<TKey>).GetConstructor([typeof(TKey), typeof(IComparer<TKey>)])!, Expression.Property(pair, typeof(KeyValuePair<TKey, TValue>).GetProperty(nameof(KeyValuePair<TKey, TValue>.Key))!), Expression.Constant(comparer, typeof(IComparer<TKey>)));
        return pairs.ObserveOrderBy(Expression.Lambda<Func<KeyValuePair<TKey, TValue>, IComparable>>(Expression.Convert(place, typeof(IComparable)), pair));
    }

    /// <summary>
    /// Has what is given for a key and a value be given for a pair
    /// </summary>
    internal static Expression<Func<KeyValuePair<TKey, TValue>, TResult>> OverPair<TKey, TValue, TResult>(Expression<Func<TKey, TValue, TResult>> lambda, [CallerArgumentExpression(nameof(lambda))] string? name = null)
    {
        ArgumentNullException.ThrowIfNull(lambda, name);
        var pair = Expression.Parameter(typeof(KeyValuePair<TKey, TValue>));
        return Expression.Lambda<Func<KeyValuePair<TKey, TValue>, TResult>>(Pairs.Over<TKey, TValue>(pair, lambda), pair);
    }

    /// <inheritdoc cref="OverPair{TKey, TValue, TResult}(Expression{Func{TKey, TValue, TResult}}, string)"/>
    internal static Func<TAccumulate, KeyValuePair<TKey, TValue>, TAccumulate> OverPair<TAccumulate, TKey, TValue>(Func<TAccumulate, TKey, TValue, TAccumulate> func)
    {
        ArgumentNullException.ThrowIfNull(func);
        return (accumulate, pair) => func(accumulate, pair.Key, pair.Value);
    }

    /// <summary>
    /// Has a dictionary go by the order which the one it was made from sorts its keys by, if that does
    /// </summary>
    internal static IObservableDictionaryQuery<TKey, TValue> SortedBy<TKey, TValue>(this IObservableDictionaryQuery<TKey, TValue> dictionary, IComparer<TKey>? order)
        where TKey : notnull =>
        order is not null && dictionary is DictionaryHandle<TKey, TValue> handle ? handle.SortedBy(order) : dictionary;

    /// <summary>
    /// Makes a query over another which nobody else holds, and has that one disposed of with it, or at once if none can be made
    /// </summary>
    internal static TQuery Then<TOver, TQuery>(this TOver over, Func<TOver, TQuery> query)
        where TOver : IObservableQuery
        where TQuery : IObservableQuery
    {
        try
        {
            return over.DisposeWhenDependentDisposed(query);
        }
        catch
        {
            over.Dispose();
            throw;
        }
    }

    readonly struct Place<TKey>(TKey key, IComparer<TKey> comparer) :
        IComparable
    {
        readonly TKey key = key;

        public int CompareTo(object? other) =>
            comparer.Compare(key, ((Place<TKey>)other!).key);
    }
}
