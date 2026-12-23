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

    void Evaluate() =>
        Evaluate(observableDictionaryQuery, observableDictionaryQuery.OperationFault);

    void Evaluate(IEnumerable<KeyValuePair<TKey, TValue>> pairs, Exception? sourceFault)
    {
        if (sourceFault is { } fault)
            Evaluation = (fault, default!);
        else
        {
            try
            {
                Evaluation = (null, Enumerable.Aggregate(pairs, SeedFactory(), AggregateFunc, ResultSelector));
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
        using var building = BuildWithoutHolding();
        List<KeyValuePair<TKey, TValue>> pairs;
        Exception? fault;
        using (HoldChangesOf(observableDictionaryQuery))
        {
            observableDictionaryQuerySubscription = observableDictionaryQuery.SubscribeDictionaryDependent(this, true, true);
            pairs = Read(out fault);
        }
        for (var round = 1; ; ++round)
        {
            Evaluate(pairs, fault);
            using (HoldChangesOf(observableDictionaryQuery))
            {
                if (!observableDictionaryQuery.IsToBeReadAgain(observableDictionaryQuerySubscription))
                    return;
                if (round == EvaluationsBeforeHolding)
                {
                    Evaluate();
                    observableDictionaryQuery.EndTakingUpWhole(observableDictionaryQuerySubscription);
                    return;
                }
                pairs = Read(out fault);
            }
        }
    }

    /// <summary>
    /// Copies what the source holds, with the source held, for it to be evaluated without holding it, yielding what the evaluation is to fault with where the source is faulted or throws as it is read
    /// </summary>
    List<KeyValuePair<TKey, TValue>> Read(out Exception? fault)
    {
        var pairs = new List<KeyValuePair<TKey, TValue>>();
        fault = observableDictionaryQuery.OperationFault;
        if (fault is null)
        {
            try
            {
                foreach (var pair in observableDictionaryQuery)
                    pairs.Add(pair);
            }
            catch (Exception ex) when (OwedInterrupts.IsFault(ex))
            {
                fault = ex;
            }
        }
        return pairs;
    }

    public override string ToString() =>
        $"aggregate of {observableDictionaryQuery}";
}
