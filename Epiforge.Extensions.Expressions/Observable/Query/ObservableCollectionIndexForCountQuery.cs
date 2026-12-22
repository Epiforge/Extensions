namespace Epiforge.Extensions.Expressions.Observable.Query;

sealed class ObservableCollectionIndexForCountQuery<TElement>(CollectionObserver collectionObserver, ObservableCollectionQuery<TElement> observableCollectionQuery, Func<int, int> indexForCount) :
    ObservableCollectionScalarQuery<TElement, TElement>(collectionObserver, observableCollectionQuery),
    IObservableQueryDependent
{
    ObservableQuerySubscription? observableCollectionQuerySubscription;

    internal readonly Func<int, int> IndexForCount = indexForCount;

    protected override bool Dispose(bool disposing)
    {
        if (disposing)
        {
            var removedFromCache = observableCollectionQuery.QueryDisposed(this);
            if (removedFromCache)
            {
                observableCollectionQuery.UnsubscribeDependent(observableCollectionQuerySubscription);
                RemovedFromCache();
            }
            return removedFromCache;
        }
        return true;
    }

    [SuppressMessage("Performance", "CA1826: Do not use Enumerable methods on indexable collections")]
    void Evaluate()
    {
        if (observableCollectionQuery.OperationFault is { } fault)
            Evaluation = (fault, default!);
        else
        {
            try
            {
                var count = observableCollectionQuery.ShownCount;
                if (count == 0)
                    Evaluation = (OwnFault(ExceptionHelper.SequenceContainsNoElements), default!);
                else
                {
                    var index = IndexForCount(count);
                    if (index < 0 || index >= count)
                        Evaluation = (OwnFault(new IndexOutOfRangeException()), default!);
                    else
                        Evaluation = (null, observableCollectionQuery.HasIndexerPenalty ? observableCollectionQuery.ElementAt(index) : observableCollectionQuery[index]);
                }
            }
            catch (Exception ex) when (OwedInterrupts.IsFault(ex))
            {
                Evaluation = (ex, default!);
            }
        }
    }

    void IObservableQueryDependent.OnDependencyCollectionChanged(ObservableQuerySubscription subscription, NotifyCollectionChangedEventArgs e)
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

    protected override void OnInitialization()
    {
        using var changeHold = HoldChangesOf(observableCollectionQuery);
        observableCollectionQuerySubscription = observableCollectionQuery.SubscribeDependent(this, true);
        Evaluate();
        observableCollectionQuery.EndTakingUpWhole(observableCollectionQuerySubscription);
    }

    public override string ToString() =>
        $"element at a position computed from the count of {observableCollectionQuery}";
}
