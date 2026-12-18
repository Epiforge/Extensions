namespace Epiforge.Extensions.Expressions.Observable.Query;

sealed class ObservableCollectionAnyQuery<TElement>(CollectionObserver collectionObserver, ObservableCollectionQuery<TElement> observableCollectionQuery, Expression<Func<TElement, bool>>? predicate = null) :
    ObservableCollectionScalarQuery<TElement, bool>(collectionObserver, observableCollectionQuery),
    IObservableQueryDependent
{
    [SuppressMessage("Usage", "CA2213: Disposable fields should be disposed")]
    IObservableCollectionQuery<TElement>? where;
    int observableCollectionQueryCount;
    ObservableQuerySubscription? observableCollectionQuerySubscription;
    ObservableQuerySubscription? whereSubscription;

    internal readonly Expression<Func<TElement, bool>>? Predicate = predicate;

    protected override bool Dispose(bool disposing)
    {
        if (disposing)
        {
            var removedFromCache = observableCollectionQuery.QueryDisposed(this);
            if (removedFromCache)
            {
                if (where is not null)
                {
                    Unscoped(where).UnsubscribeDependent(whereSubscription);
                    where.Dispose();
                }
                else
                    observableCollectionQuery.UnsubscribeDependent(observableCollectionQuerySubscription);
                RemovedFromCache();
            }
            return removedFromCache;
        }
        return true;
    }

    void Evaluate() =>
        Evaluation = where is null ? observableCollectionQuery.OperationFault is { } observableCollectionQueryFault ? (observableCollectionQueryFault, default) : (null, observableCollectionQueryCount > 0) : where.OperationFault is { } whereFault ? (whereFault, default) : (null, ((ObservableCollectionQuery<TElement>)Unscoped(where)).HeldCount > 0);

    void ObservableCollectionQueryCollectionChanged(NotifyCollectionChangedEventArgs e)
    {
        using var changeHold = HoldOwnChanges();
        observableCollectionQueryCount = e.Action is NotifyCollectionChangedAction.Reset ? observableCollectionQuery.HeldCount : observableCollectionQueryCount + (e.NewItems?.Count ?? 0) - (e.OldItems?.Count ?? 0);
        Evaluate();
    }

    void ObservableCollectionQueryPropertyChanged(PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ObservableCollectionQuery<>.OperationFault))
        {
            using var changeHold = HoldOwnChanges();
            Evaluate();
        }
    }

    void IObservableQueryDependent.OnDependencyCollectionChanged(ObservableQuerySubscription subscription, NotifyCollectionChangedEventArgs e)
    {
        if (ReferenceEquals(subscription, observableCollectionQuerySubscription))
            ObservableCollectionQueryCollectionChanged(e);
        else if (ReferenceEquals(subscription, whereSubscription))
            WhereCollectionChanged(e);
    }

    void IObservableQueryDependent.OnDependencyPropertyChanged(ObservableQuerySubscription subscription, PropertyChangedEventArgs e)
    {
        if (ReferenceEquals(subscription, observableCollectionQuerySubscription))
            ObservableCollectionQueryPropertyChanged(e);
        else if (ReferenceEquals(subscription, whereSubscription))
            WherePropertyChanged(e);
    }

    protected override void OnInitialization()
    {
        if (Predicate is not null)
            where = observableCollectionQuery.ObserveWhere(Predicate);
        using var changeHold = HoldChangesOf(where is null ? observableCollectionQuery : Unscoped(where));
        if (Predicate is null)
        {
            observableCollectionQueryCount = observableCollectionQuery.HeldCount;
            observableCollectionQuerySubscription = observableCollectionQuery.SubscribeDependent(this);
        }
        else
        {
            whereSubscription = Unscoped(where!).SubscribeDependent(this);
        }
        Evaluate();
    }

    public override string ToString() =>
        Predicate is null ? $"any of {observableCollectionQuery}" : $"any of {observableCollectionQuery} matching {Predicate}";

    void WhereCollectionChanged(NotifyCollectionChangedEventArgs e)
    {
        using var changeHold = HoldOwnChanges();
        Evaluate();
    }

    void WherePropertyChanged(PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(IObservableCollectionQuery<>.OperationFault))
        {
            using var changeHold = HoldOwnChanges();
            Evaluate();
        }
    }
}
