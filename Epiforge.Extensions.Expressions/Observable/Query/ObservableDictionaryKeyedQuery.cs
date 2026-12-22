namespace Epiforge.Extensions.Expressions.Observable.Query;

sealed class ObservableDictionaryKeyedQuery<TKey, TValue>(CollectionObserver collectionObserver, ObservableDictionaryQuery<TKey, TValue> observableDictionaryQuery, IComparer<TKey>? keyComparer, bool notFoundIsDefault) :
    ObservableDictionaryScalarQuery<TKey, TValue, KeyValuePair<TKey, TValue>>(collectionObserver, observableDictionaryQuery),
    IObservableQueryDependent
    where TKey : notnull
{
    ObservableQuerySubscription? observableDictionaryQuerySubscription;
    SortedDictionary<TKey, TValue>? sortedDictionary;

    internal readonly IComparer<TKey>? KeyComparer = keyComparer;
    internal readonly bool NotFoundIsDefault = notFoundIsDefault;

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

    void Evaluate()
    {
        var faultList = new FaultList();
        faultList.Check(observableDictionaryQuery);
        KeyValuePair<TKey, TValue> result = default;
        var count = sortedDictionary?.Count ?? observableDictionaryQuery.HeldCount;
        if (count == 0)
        {
            if (!NotFoundIsDefault)
                faultList.Add(OwnFault(ExceptionHelper.SequenceContainsNoElements));
        }
        else if (count == 1 || KeyComparer is not null)
            result = (sortedDictionary ?? (IEnumerable<KeyValuePair<TKey, TValue>>)observableDictionaryQuery).First();
        else
            faultList.Add(OwnFault(ExceptionHelper.SequenceContainsMoreThanOneElement));
        Evaluation = (faultList.Fault, result);
    }

    void ObservableDictionaryQueryDictionaryChanged(NotifyDictionaryChangedEventArgs<TKey, TValue> e)
    {
        using var changeHold = HoldOwnChanges();
        if (e.Action is NotifyDictionaryChangedAction.Reset)
        {
            if (KeyComparer is { } keyComparer)
            {
                sortedDictionary = new SortedDictionary<TKey, TValue>(keyComparer);
                foreach (var keyValuePair in observableDictionaryQuery.ReadHeldPairs(observableDictionaryQuerySubscription))
                    sortedDictionary.Add(keyValuePair.Key, keyValuePair.Value);
            }
            Evaluate();
        }
        else if (sortedDictionary is not null)
        {
            var reevaluate = sortedDictionary.Count == 0 && e.NewItems?.Count > 0 || e.NewItems?.Count == 0 && e.OldItems?.Count == sortedDictionary.Count;
            TKey previousLeadingKey = default!;
            var previousLeadingKeySet = false;
            if (!reevaluate)
            {
                previousLeadingKey = sortedDictionary.First().Key;
                previousLeadingKeySet = true;
            }
            if (e.OldItems is { } oldItems)
                foreach (var oldKeyValuePair in oldItems)
                    sortedDictionary!.Remove(oldKeyValuePair.Key);
            if (e.NewItems is { } newItems)
                foreach (var newKeyValuePair in newItems)
                    sortedDictionary!.Add(newKeyValuePair.Key, newKeyValuePair.Value);
            if (previousLeadingKeySet)
                reevaluate = KeyComparer!.Compare(previousLeadingKey, sortedDictionary.First().Key) != 0 || e.NewItems is { } named && named.Any(keyValuePair => KeyComparer.Compare(previousLeadingKey, keyValuePair.Key) == 0);
            if (reevaluate)
                Evaluate();
        }
        else
            Evaluate();
    }

    void IObservableQueryDependent.OnDependencyDictionaryChanged(ObservableQuerySubscription subscription, object e) =>
        ObservableDictionaryQueryDictionaryChanged((NotifyDictionaryChangedEventArgs<TKey, TValue>)e);

    void IObservableQueryDependent.OnDependencyPropertyChanged(ObservableQuerySubscription subscription, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(IObservableDictionaryQuery<,>.OperationFault))
        {
            using var changeHold = HoldOwnChanges();
            Evaluate();
        }
    }

    protected override void OnInitialization()
    {
        using var changeHold = HoldChangesOf(observableDictionaryQuery);
        observableDictionaryQuerySubscription = observableDictionaryQuery.SubscribeDictionaryDependent(this, true);
        if (KeyComparer is { } keyComparer)
        {
            sortedDictionary = new SortedDictionary<TKey, TValue>(keyComparer);
            foreach (var keyValuePair in observableDictionaryQuery.ReadHeldPairs(observableDictionaryQuerySubscription))
                sortedDictionary.Add(keyValuePair.Key, keyValuePair.Value);
        }
        Evaluate();
        observableDictionaryQuery.EndTakingUp(observableDictionaryQuerySubscription);
    }

    public override string ToString() =>
        $"first key/value pair in {observableDictionaryQuery}{(KeyComparer is null ? string.Empty : $" sorted by {KeyComparer}")} or {(NotFoundIsDefault ? "default" : "fault")} if not found";
}
