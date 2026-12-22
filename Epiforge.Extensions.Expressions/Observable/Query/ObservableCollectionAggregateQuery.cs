namespace Epiforge.Extensions.Expressions.Observable.Query;

sealed class ObservableCollectionAggregateQuery<TElement, TAccumulate, TResult>(CollectionObserver collectionObserver, ObservableCollectionQuery<TElement> observableCollectionQuery, Func<TAccumulate> seedFactory, Func<TAccumulate, TElement, TAccumulate> func, Func<TAccumulate, TResult> resultSelector) :
    ObservableCollectionScalarQuery<TElement, TResult>(collectionObserver, observableCollectionQuery),
    IObservableQueryDependent
{
    ObservableQuerySubscription? observableCollectionQuerySubscription;

    internal readonly Func<TAccumulate, TElement, TAccumulate> Func = func;
    internal readonly Func<TAccumulate, TResult> ResultSelector = resultSelector;
    internal readonly Func<TAccumulate> SeedFactory = seedFactory;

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

    void Evaluate()
    {
        if (observableCollectionQuery.OperationFault is { } fault)
            Evaluation = (fault, default!);
        else
        {
            try
            {
                Evaluation = (null, Enumerable.Aggregate(observableCollectionQuery, SeedFactory(), Func, ResultSelector));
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
        if (e.PropertyName == nameof(ObservableCollectionQuery<>.OperationFault))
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
        $"aggregate of {observableCollectionQuery}";
}
