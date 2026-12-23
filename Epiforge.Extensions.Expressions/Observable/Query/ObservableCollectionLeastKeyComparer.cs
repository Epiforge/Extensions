namespace Epiforge.Extensions.Expressions.Observable.Query;

/// <summary>
/// Compares elements paired with their keys by their keys alone where the least key is sought, placing null keys after every other
/// </summary>
sealed class ObservableCollectionLeastKeyComparer<TElement, TKey>(IComparer<TKey> keyComparer) :
    ObservableCollectionKeyComparer<TElement, TKey>(keyComparer)
{
    protected override int SoughtComparison =>
        -1;
}
