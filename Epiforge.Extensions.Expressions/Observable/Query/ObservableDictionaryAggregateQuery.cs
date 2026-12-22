namespace Epiforge.Extensions.Expressions.Observable.Query;

sealed class ObservableDictionaryAggregateQuery<TKey, TValue, TAccumulate, TResult>(CollectionObserver collectionObserver, ObservableDictionaryQuery<TKey, TValue> observableDictionaryQuery, Func<TAccumulate> seedFactory, Func<TAccumulate, TKey, TValue, TAccumulate> func, Func<TAccumulate, TResult> resultSelector) :
    ObservableDictionaryScalarQuery<TKey, TValue, TResult>(collectionObserver, observableDictionaryQuery),
    IObservableQueryDependent
    where TKey : notnull
{
    ObservableQuerySubscription? observableDictionaryQuerySubscription;

    internal readonly Func<TAccumulate, TKey, TValue, TAccumulate> Func = func;
    internal readonly Func<TAccumulate, TResult> ResultSelector = resultSelector;
    internal readonly Func<TAccumulate> SeedFactory = seedFactory;

    protected override bool Dispose(bool disposing)
    {
        if (disposing)
        {
            var removedFromCache = observableDictionaryQuery.QueryDisposed(this);
            if (removedFromCache)
            {
                observableDictionaryQuery.UnsubscribeDictionaryDependent(observableDictionaryQuerySubscription);
                RemovedFromCache();
            }
            return removedFromCache;
        }
        return true;
    }

    TAccumulate AggregateFunc(TAccumulate a, KeyValuePair<TKey, TValue> kv) =>
        Func(a, kv.Key, kv.Value);

    void Evaluate()
    {
        if (observableDictionaryQuery.OperationFault is { } fault)
            Evaluation = (fault, default!);
        else
        {
            try
            {
                Evaluation = (null, Enumerable.Aggregate(observableDictionaryQuery, SeedFactory(), AggregateFunc, ResultSelector));
            }
            catch (Exception ex) when (OwedInterrupts.IsFault(ex))
            {
                Evaluation = (ex, default!);
            }
        }
    }

    void ObservableDictionaryQueryDictionaryChanged(NotifyDictionaryChangedEventArgs<TKey, TValue> e)
    {
        using var changeHold = HoldOwnChanges();
        Evaluate();
    }

    void IObservableQueryDependent.OnDependencyDictionaryChanged(ObservableQuerySubscription subscription, object e) =>
        ObservableDictionaryQueryDictionaryChanged((NotifyDictionaryChangedEventArgs<TKey, TValue>)e);

    void IObservableQueryDependent.OnDependencyPropertyChanged(ObservableQuerySubscription subscription, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ObservableDictionaryQuery<,>.OperationFault))
        {
            using var changeHold = HoldOwnChanges();
            Evaluate();
        }
    }

    protected override void OnInitialization()
    {
        using var changeHold = HoldChangesOf(observableDictionaryQuery);
        observableDictionaryQuerySubscription = observableDictionaryQuery.SubscribeDictionaryDependent(this, true);
        Evaluate();
        observableDictionaryQuery.EndTakingUpWhole(observableDictionaryQuerySubscription);
    }

    public override string ToString() =>
        $"aggregate of {observableDictionaryQuery}";
}
