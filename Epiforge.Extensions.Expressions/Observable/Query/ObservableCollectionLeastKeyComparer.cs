namespace Epiforge.Extensions.Expressions.Observable.Query;

/// <summary>
/// Compares elements paired with their keys by their keys alone where the least key is sought, placing null keys after every other without giving them to the comparer of keys
/// </summary>
sealed class ObservableCollectionLeastKeyComparer<TElement, TKey>(IComparer<TKey> keyComparer) :
    ObservableCollectionKeyComparer<TElement, TKey>(keyComparer),
    IKeyedComparer<(TElement, TKey)>
{
    public override int Compare((TElement, TKey) x, (TElement, TKey) y)
    {
        if (default(TKey) is null)
        {
            if (x.Item2 is null)
                return y.Item2 is null ? 0 : 1;
            if (y.Item2 is null)
                return -1;
        }
        return base.Compare(x, y);
    }

    public bool IsWithoutKey((TElement, TKey) value) =>
        default(TKey) is null && value.Item2 is null;
}
