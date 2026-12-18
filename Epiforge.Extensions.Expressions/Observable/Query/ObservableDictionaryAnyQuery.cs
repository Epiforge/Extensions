namespace Epiforge.Extensions.Expressions.Observable.Query;

sealed class ObservableDictionaryAnyQuery<TKey, TValue>(CollectionObserver collectionObserver, ObservableDictionaryQuery<TKey, TValue> observableDictionaryQuery, Expression<Func<TKey, TValue, bool>>? predicate = null) :
    ObservableDictionaryScalarQuery<TKey, TValue, bool>(collectionObserver, observableDictionaryQuery),
    IObservableQueryDependent
    where TKey : notnull
{
    [SuppressMessage("Usage", "CA2213: Disposable fields should be disposed")]
    IObservableDictionaryQuery<TKey, TValue>? where;
    int observableDictionaryQueryCount;
    ObservableQuerySubscription? observableDictionaryQuerySubscription;
    ObservableQuerySubscription? whereSubscription;

    internal readonly Expression<Func<TKey, TValue, bool>>? Predicate = predicate;

    protected override bool Dispose(bool disposing)
    {
        if (disposing)
        {
            var removedFromCache = observableDictionaryQuery.QueryDisposed(this);
            if (removedFromCache)
            {
                if (where is not null)
                {
                    ((ObservableDictionaryQuery<TKey, TValue>)Unscoped(where)).UnsubscribeDictionaryDependent(whereSubscription);
                    where.Dispose();
                }
                else
                {
                    observableDictionaryQuery.UnsubscribeDictionaryDependent(observableDictionaryQuerySubscription);
                }
                RemovedFromCache();
            }
            return removedFromCache;
        }
        return true;
    }

    void Evaluate() =>
        Evaluation = where is null ? observableDictionaryQuery.OperationFault is { } observableDictionaryQueryFault ? (observableDictionaryQueryFault, default) : (null, observableDictionaryQueryCount > 0) : where.OperationFault is { } whereFault ? (whereFault, default) : (null, ((ObservableDictionaryQuery<TKey, TValue>)Unscoped(where)).HeldCount > 0);

    void ObservableDictionaryQueryDictionaryChanged(NotifyDictionaryChangedEventArgs<TKey, TValue> e)
    {
        using var changeHold = HoldOwnChanges();
        observableDictionaryQueryCount = e.Action is NotifyDictionaryChangedAction.Reset ? observableDictionaryQuery.HeldCount : observableDictionaryQueryCount + (e.NewItems?.Count ?? 0) - (e.OldItems?.Count ?? 0);
        Evaluate();
    }

    void ObservableDictionaryQueryPropertyChanged(PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ObservableDictionaryQuery<,>.OperationFault))
        {
            using var changeHold = HoldOwnChanges();
            Evaluate();
        }
    }

    void IObservableQueryDependent.OnDependencyDictionaryChanged(ObservableQuerySubscription subscription, object e)
    {
        if (ReferenceEquals(subscription, observableDictionaryQuerySubscription))
            ObservableDictionaryQueryDictionaryChanged((NotifyDictionaryChangedEventArgs<TKey, TValue>)e);
        else if (ReferenceEquals(subscription, whereSubscription))
            WhereDictionaryChanged((NotifyDictionaryChangedEventArgs<TKey, TValue>)e);
    }

    void IObservableQueryDependent.OnDependencyPropertyChanged(ObservableQuerySubscription subscription, PropertyChangedEventArgs e)
    {
        if (ReferenceEquals(subscription, observableDictionaryQuerySubscription))
            ObservableDictionaryQueryPropertyChanged(e);
        else if (ReferenceEquals(subscription, whereSubscription))
            WherePropertyChanged(e);
    }

    protected override void OnInitialization()
    {
        if (Predicate is not null)
            where = observableDictionaryQuery.ObserveWhere(Predicate);
        using var changeHold = HoldChangesOf(where is null ? observableDictionaryQuery : Unscoped(where));
        if (Predicate is null)
        {
            observableDictionaryQueryCount = observableDictionaryQuery.HeldCount;
            observableDictionaryQuerySubscription = observableDictionaryQuery.SubscribeDictionaryDependent(this);
        }
        else
        {
            whereSubscription = ((ObservableDictionaryQuery<TKey, TValue>)Unscoped(where!)).SubscribeDictionaryDependent(this);
        }
        Evaluate();
    }

    public override string ToString() =>
        Predicate is null ? $"any of {observableDictionaryQuery}" : $"any of {observableDictionaryQuery} matching {Predicate}";

    void WhereDictionaryChanged(NotifyDictionaryChangedEventArgs<TKey, TValue> e)
    {
        using var changeHold = HoldOwnChanges();
        Evaluate();
    }

    void WherePropertyChanged(PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(IObservableDictionaryQuery<,>.OperationFault))
        {
            using var changeHold = HoldOwnChanges();
            Evaluate();
        }
    }
}
