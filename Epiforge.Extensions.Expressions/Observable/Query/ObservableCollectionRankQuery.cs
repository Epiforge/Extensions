namespace Epiforge.Extensions.Expressions.Observable.Query;

/// <summary>
/// Counts the elements of an ordering which sort ahead of an element and those which sort level with it
/// </summary>
/// <remarks>
/// The counts are re-read whenever the ordering gains, loses or resets elements, and whenever a key changes. A move is ignored because the ordering moves an element only when its key changed, which the key change already reports; and a key change must be heard even when nothing moves, because a key which comes to equal a neighbor's changes how many are level with it without changing where anything sits
/// </remarks>
sealed class ObservableCollectionRankQuery<TElement>(CollectionObserver collectionObserver, ObservableCollectionOrderByQuery<TElement> orderByQuery, TElement element) :
    ObservableScalarQuery<(int Ahead, int Tied)>(collectionObserver),
    IObservableQueryDependent
{
    ObservableQuerySubscription? orderByQuerySubscription;

    internal readonly TElement Element = element;

    protected override bool Dispose(bool disposing)
    {
        if (disposing)
        {
            var removedFromCache = orderByQuery.QueryDisposed(this);
            if (removedFromCache)
            {
                orderByQuery.UnsubscribeDependent(orderByQuerySubscription);
                RemovedFromCache();
            }
            return removedFromCache;
        }
        return true;
    }

    void Evaluate()
    {
        var (fault, rank, unmatched) = orderByQuery.RankOf(Element);
        Evaluation = (unmatched ? OwnFault(fault!) : fault, rank);
    }

    protected override void OnInitialization()
    {
        using var changeHold = HoldChangesOf(orderByQuery);
        orderByQuerySubscription = orderByQuery.SubscribeDependent(this, true);
        Evaluate();
        orderByQuery.EndTakingUpWhole(orderByQuerySubscription);
    }

    void IObservableQueryDependent.OnDependencyCollectionChanged(ObservableQuerySubscription subscription, NotifyCollectionChangedEventArgs e)
    {
        using var changeHold = HoldOwnChanges();
        if (e.Action is not NotifyCollectionChangedAction.Move)
            Evaluate();
    }

    void IObservableQueryDependent.OnDependencyKeysChanged(ObservableQuerySubscription subscription)
    {
        using var changeHold = HoldOwnChanges();
        Evaluate();
    }

    void IObservableQueryDependent.OnDependencyPropertyChanged(ObservableQuerySubscription subscription, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(IObservableCollectionQuery<>.OperationFault))
        {
            using var changeHold = HoldOwnChanges();
            Evaluate();
        }
    }

    public override string ToString() =>
        $"rank of {Element} in {orderByQuery}";
}
