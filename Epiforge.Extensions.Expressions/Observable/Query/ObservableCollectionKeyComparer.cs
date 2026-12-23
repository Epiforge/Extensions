namespace Epiforge.Extensions.Expressions.Observable.Query;

/// <summary>
/// Compares elements paired with their keys by their keys alone, so that the comparison query can seek the element with the greatest or least key, placing null keys before every other, or after every other where the least is sought, without giving them to the comparer of keys
/// </summary>
/// <remarks>
/// Two of these are equal when they wrap the same key comparer, which is what lets two observations of the same key selector and comparer share one comparison query
/// </remarks>
class ObservableCollectionKeyComparer<TElement, TKey>(IComparer<TKey> keyComparer) :
    IKeyedComparer<(TElement, TKey)>
{
    internal static readonly Expression<Func<(TElement, TKey), TElement>> ElementOf = OwedInterrupts.Once<Expression<Func<(TElement, TKey), TElement>>>(static () => keyed => keyed.Item1);

    readonly IComparer<TKey> keyComparer = keyComparer;

    /// <summary>
    /// Gets 1 where the greatest key is sought, or -1 where the least is
    /// </summary>
    protected virtual int SoughtComparison =>
        1;

    public int Compare((TElement, TKey) x, (TElement, TKey) y)
    {
        if (default(TKey) is null)
        {
            if (x.Item2 is null)
                return y.Item2 is null ? 0 : -SoughtComparison;
            if (y.Item2 is null)
                return SoughtComparison;
        }
        return keyComparer.Compare(x.Item2, y.Item2);
    }

    public override bool Equals(object? obj) =>
        obj is ObservableCollectionKeyComparer<TElement, TKey> other && ReferenceEquals(keyComparer, other.keyComparer);

    public override int GetHashCode() =>
        RuntimeHelpers.GetHashCode(keyComparer);

    public bool IsWithoutKey((TElement, TKey) value) =>
        default(TKey) is null && value.Item2 is null;
}
