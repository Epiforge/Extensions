namespace Epiforge.Extensions.Expressions.Observable.Query;

sealed class ObservableDictionaryKeyedQuery<TKey, TValue>(CollectionObserver collectionObserver, ObservableDictionaryQuery<TKey, TValue> observableDictionaryQuery, IComparer<TKey>? keyComparer, bool notFoundIsDefault, bool isLastOfTied) :
    ObservableDictionaryScalarQuery<TKey, TValue, KeyValuePair<TKey, TValue>>(collectionObserver, observableDictionaryQuery),
    IObservableQueryDependent
    where TKey : notnull
{
    ObservableQuerySubscription? observableDictionaryQuerySubscription;
    KeyOrderedPairs<TKey, TValue>? orderedPairs;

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
        var count = orderedPairs is null ? observableDictionaryQuery.HeldCount : 0;
        if (orderedPairs is { IsEmpty: false })
            result = orderedPairs.Leading;
        else if (count == 0)
        {
            if (!NotFoundIsDefault)
                faultList.Add(OwnFault(ExceptionHelper.SequenceContainsNoElements));
        }
        else if (count == 1)
            result = observableDictionaryQuery.First();
        else
            faultList.Add(OwnFault(ExceptionHelper.SequenceContainsMoreThanOneElement));
        Evaluation = (faultList.Fault, result);
    }

    /// <summary>
    /// Follows a change, taking an item for a replaced value where the change names its key alike before and after, and otherwise for one pair leaving and another joining, as where one spelling of a key is exchanged for another
    /// </summary>
    void FollowChange(KeyOrderedPairs<TKey, TValue> pairs, NotifyDictionaryChangedEventArgs<TKey, TValue> e)
    {
        var equality = observableDictionaryQuery.KeyComparer;
        var oldItems = e.OldItems;
        var newItems = e.NewItems;
        bool isReplacement(int index) =>
            index < oldItems.Count && index < newItems.Count && oldItems[index].Key is var oldKey && newItems[index].Key is var newKey && equality.Equals(oldKey, newKey) && EqualityComparer<TKey>.Default.Equals(oldKey, newKey) && KeyComparer!.Compare(oldKey, newKey) == 0;
        for (var i = 0; i < oldItems.Count; ++i)
            if (!isReplacement(i))
                pairs.Remove(oldItems[i].Key);
        for (var i = 0; i < newItems.Count; ++i)
        {
            var (key, value) = newItems[i];
            if (isReplacement(i))
                pairs.Replace(key, value);
            else
                pairs.Add(key, value);
        }
    }

    bool IsLeadingChanged(TKey previousLeadingKey, TKey leadingKey, NotifyDictionaryChangedEventArgs<TKey, TValue> e)
    {
        var equality = observableDictionaryQuery.KeyComparer;
        return !equality.Equals(previousLeadingKey, leadingKey) || e.NewItems.Any(keyValuePair => equality.Equals(leadingKey, keyValuePair.Key));
    }

    void ObservableDictionaryQueryDictionaryChanged(NotifyDictionaryChangedEventArgs<TKey, TValue> e)
    {
        using var changeHold = HoldOwnChanges();
        if (e.Action is NotifyDictionaryChangedAction.Reset)
        {
            OrderHeldPairs();
            Evaluate();
        }
        else if (orderedPairs is not null)
        {
            var wasEmpty = orderedPairs.IsEmpty;
            var previousLeadingKey = orderedPairs.Leading.Key;
            FollowChange(orderedPairs, e);
            if (wasEmpty || orderedPairs.IsEmpty ? wasEmpty != orderedPairs.IsEmpty : IsLeadingChanged(previousLeadingKey, orderedPairs.Leading.Key, e))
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
        OrderHeldPairs();
        Evaluate();
        observableDictionaryQuery.EndTakingUp(observableDictionaryQuerySubscription);
    }

    void OrderHeldPairs()
    {
        if (KeyComparer is not { } keyComparer)
            return;
        var pairs = new KeyOrderedPairs<TKey, TValue>(keyComparer, observableDictionaryQuery.KeyComparer, isLastOfTied);
        foreach (var (key, value) in observableDictionaryQuery.ReadHeldPairs(observableDictionaryQuerySubscription))
            pairs.Add(key, value);
        orderedPairs = pairs;
    }

    public override string ToString() =>
        $"first key/value pair in {observableDictionaryQuery}{(KeyComparer is null ? string.Empty : $" sorted by {KeyComparer}")} or {(NotFoundIsDefault ? "default" : "fault")} if not found";
}
