namespace Epiforge.Extensions.Expressions.Observable.Query;

sealed class ObservableDictionaryAllQuery<TKey, TValue>(CollectionObserver collectionObserver, ObservableDictionaryQuery<TKey, TValue> observableDictionaryQuery, Expression<Func<TKey, TValue, bool>> predicate) :
    ObservableDictionaryScalarQuery<TKey, TValue, bool>(collectionObserver, observableDictionaryQuery),
    IObservableQueryDependent
    where TKey : notnull
{
    [SuppressMessage("Usage", "CA2213: Disposable fields should be disposed")]
    IObservableDictionaryQuery<TKey, TValue>? where;
    int observableDictionaryQueryCount;
    ObservableQuerySubscription? observableDictionaryQuerySubscription;
    ObservableQuerySubscription? whereSubscription;

    internal readonly Expression<Func<TKey, TValue, bool>> Predicate = predicate;

    protected override bool Dispose(bool disposing)
    {
        if (disposing)
        {
            var removeFromCache = observableDictionaryQuery.QueryDisposed(this);
            if (removeFromCache)
            {
                observableDictionaryQuery.UnsubscribeDictionaryDependent(observableDictionaryQuerySubscription);
                if (where is not null)
                {
                    ((ObservableDictionaryQuery<TKey, TValue>)Unscoped(where)).UnsubscribeDictionaryDependent(whereSubscription);
                    where.Dispose();
                }
                RemovedFromCache();
            }
            return removeFromCache;
        }
        return true;
    }

    void Evaluate() =>
        Evaluation = where!.OperationFault is { } whereFault ? (whereFault, default) : (null, observableDictionaryQueryCount == ((ObservableDictionaryQuery<TKey, TValue>)Unscoped(where)).HeldCount);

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
        if (ReferenceEquals(subscription, observableDictionaryQuerySubscription) || ReferenceEquals(subscription, whereSubscription))
            ObservableDictionaryQueryPropertyChanged(e);
    }

    protected override void OnInitialization()
    {
        where = observableDictionaryQuery.ObserveWhere(Predicate);
        using var changeHold = HoldChangesOf(observableDictionaryQuery, Unscoped(where));
        observableDictionaryQueryCount = observableDictionaryQuery.HeldCount;
        whereSubscription = ((ObservableDictionaryQuery<TKey, TValue>)Unscoped(where)).SubscribeDictionaryDependent(this);
        observableDictionaryQuerySubscription = observableDictionaryQuery.SubscribeDictionaryDependent(this);
        Evaluate();
    }

    public override string ToString() =>
        $"all {observableDictionaryQuery} matching {Predicate}";

    void WhereDictionaryChanged(NotifyDictionaryChangedEventArgs<TKey, TValue> e)
    {
        using var changeHold = HoldOwnChanges();
        Evaluate();
    }
}
