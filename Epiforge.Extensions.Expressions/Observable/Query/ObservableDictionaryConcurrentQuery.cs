namespace Epiforge.Extensions.Expressions.Observable.Query;

sealed class ObservableDictionaryConcurrentQuery<TKey, TValue>(CollectionObserver collectionObserver, ObservableDictionaryQuery<TKey, TValue> source) :
    ObservableDictionaryQuery<TKey, TValue>(collectionObserver),
    IObservableQueryDependent
    where TKey : notnull
{
    ObservableConcurrentDictionary<TKey, TValue>? observableConcurrentDictionary;
    ObservableQuerySubscription? sourceSubscription;

    public override TValue this[TKey key] =>
        observableConcurrentDictionary![key];

    internal override IEqualityComparer<TKey> KeyComparer =>
        source.KeyComparer;

    private protected override int CurrentCount =>
        observableConcurrentDictionary!.Count;

    public override IEnumerable<TKey> Keys =>
        observableConcurrentDictionary!.Keys;

    public override IEnumerable<TValue> Values =>
        observableConcurrentDictionary!.Values;

    public override bool Contains(KeyValuePair<TKey, TValue> item) =>
        observableConcurrentDictionary!.Contains(item);

    public override bool ContainsKey(TKey key) =>
        observableConcurrentDictionary!.ContainsKey(key);

    public override void CopyTo(KeyValuePair<TKey, TValue>[] array, int arrayIndex) =>
        source.CopyTo(array, arrayIndex);

    protected override bool Dispose(bool disposing)
    {
        if (disposing)
        {
            var removedFromCache = source.QueryDisposed(this);
            if (removedFromCache)
            {
                source.UnsubscribeDictionaryDependent(sourceSubscription!);
                observableConcurrentDictionary!.CollectionChanged -= ObservableConcurrentDictionaryCollectionChanged;
                observableConcurrentDictionary.DictionaryChanged -= ObservableConcurrentDictionaryDictionaryChanged;
                ((INotifyDictionaryChanged)observableConcurrentDictionary).DictionaryChanged -= ObservableDictionaryConcurrentQueryDictionaryChangedBoxed;
                RemovedFromCache();
            }
            return removedFromCache;
        }
        return true;
    }

    public override IEnumerator<KeyValuePair<TKey, TValue>> GetEnumerator() =>
        observableConcurrentDictionary!.GetEnumerator();

    public override IReadOnlyList<KeyValuePair<TKey, TValue>> GetRange(IEnumerable<TKey> keys) =>
        [..keys.Select(key => new KeyValuePair<TKey, TValue>(key, observableConcurrentDictionary![key]))];

    void ObservableConcurrentDictionaryCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e) =>
        OnCollectionChanged(e);

    void ObservableConcurrentDictionaryDictionaryChanged(object? sender, NotifyDictionaryChangedEventArgs<TKey, TValue> e) =>
        OnDictionaryChanged(e);

    void ObservableDictionaryConcurrentQueryDictionaryChangedBoxed(object? sender, NotifyDictionaryChangedEventArgs<object?, object?> e) =>
        OnDictionaryChangedBoxed(e);

    void IObservableQueryDependent.OnDependencyDictionaryChanged(ObservableQuerySubscription subscription, object e) =>
        SourceDictionaryChanged((NotifyDictionaryChangedEventArgs<TKey, TValue>)e);

    void IObservableQueryDependent.OnDependencyPropertyChanged(ObservableQuerySubscription subscription, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(OperationFault))
        {
            using var changeHold = HoldOwnChanges();
            OperationFault = source.OperationFault;
        }
    }

    protected override void OnInitialization()
    {
        using var changeHold = HoldChangesOf(source);
        observableConcurrentDictionary = new ObservableConcurrentDictionary<TKey, TValue>(source, source.KeyComparer);
        OperationFault = source.OperationFault;
        sourceSubscription = source.SubscribeDictionaryDependent(this);
        observableConcurrentDictionary.CollectionChanged += ObservableConcurrentDictionaryCollectionChanged;
        ((INotifyDictionaryChanged)observableConcurrentDictionary).DictionaryChanged += ObservableDictionaryConcurrentQueryDictionaryChangedBoxed;
        observableConcurrentDictionary.DictionaryChanged += ObservableConcurrentDictionaryDictionaryChanged;
    }

    void SourceDictionaryChanged(NotifyDictionaryChangedEventArgs<TKey, TValue> e)
    {
        using var changeHold = HoldOwnChanges();
        if (e.Action is NotifyDictionaryChangedAction.Reset)
            observableConcurrentDictionary!.Reset(source);
        else
        {
            if (e.OldItems is { } oldItems && oldItems.Count > 0)
                foreach (var oldKeyValuePair in e.OldItems)
                    observableConcurrentDictionary!.TryRemove(oldKeyValuePair.Key, out _);
            if (e.NewItems is { } newItems && newItems.Count > 0)
                foreach (var newKeyValuePair in e.NewItems)
                    observableConcurrentDictionary!.TryAdd(newKeyValuePair.Key, newKeyValuePair.Value);
        }
    }

    public override string ToString() =>
        $"conversion of {source} to a concurrent dictionary";

    public override bool TryGetValue(TKey key, out TValue value) =>
        observableConcurrentDictionary!.TryGetValue(key, out value);
}
