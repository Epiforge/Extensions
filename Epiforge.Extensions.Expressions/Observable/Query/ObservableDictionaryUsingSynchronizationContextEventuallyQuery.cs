namespace Epiforge.Extensions.Expressions.Observable.Query;

sealed class ObservableDictionaryUsingSynchronizationContextEventuallyQuery<TKey, TValue>(CollectionObserver collectionObserver, ObservableDictionaryQuery<TKey, TValue> source, SynchronizationContext synchronizationContext) :
    ObservableDictionaryQuery<TKey, TValue>(collectionObserver),
    IObservableQueryDependent
    where TKey : notnull
{
    ObservableDictionary<TKey, TValue>? dictionary;
    ObservableQuerySubscription? sourceSubscription;
    internal readonly SynchronizationContext SynchronizationContext = synchronizationContext;

    public override TValue this[TKey key] =>
        ReadOnContext(SynchronizationContext, () => dictionary![key]);

    internal override IEqualityComparer<TKey> KeyComparer =>
        source.KeyComparer;

    private protected override int CountAsAnnounced =>
        ReadOnContext(SynchronizationContext, () => base.CountAsAnnounced);

    private protected override int CountAtInitialization =>
        dictionary!.Count;

    private protected override int CurrentCount =>
        ReadOnContext(SynchronizationContext, () => dictionary!.Count);

    public override bool IsSynchronized =>
        true;

    public override IEnumerable<TKey> Keys =>
        ReadOnContext(SynchronizationContext, () => dictionary!.Keys.ToList().AsReadOnly());

    public override IEnumerable<TValue> Values =>
        ReadOnContext(SynchronizationContext, () => dictionary!.Values.ToList().AsReadOnly());

    public override bool Contains(KeyValuePair<TKey, TValue> item) =>
        ReadOnContext(SynchronizationContext, () => dictionary!.Contains(item));

    public override bool ContainsKey(TKey key) =>
        ReadOnContext(SynchronizationContext, () => dictionary!.ContainsKey(key));

    public override void CopyTo(KeyValuePair<TKey, TValue>[] array, int arrayIndex) =>
        ReadOnContext(SynchronizationContext, () => ((ICollection<KeyValuePair<TKey, TValue>>)dictionary!).CopyTo(array, arrayIndex));

    void DictionaryCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e) =>
        OnCollectionChanged(e);

    void DictionaryDictionaryChanged(object? sender, NotifyDictionaryChangedEventArgs<TKey, TValue> e) =>
        OnDictionaryChanged(e);

    void DictionaryDictionaryChangedBoxed(object? sender, NotifyDictionaryChangedEventArgs<object?, object?> e) =>
        OnDictionaryChangedBoxed(e);

    void DictionaryPropertyChanged(object? sender, PropertyChangedEventArgs e) =>
        OnPropertyChanged(e);

    protected override bool Dispose(bool disposing)
    {
        if (disposing)
        {
            var removedFromCache = source.QueryDisposed(this);
            if (removedFromCache)
            {
                source.UnsubscribeDictionaryDependent(sourceSubscription!);
                dictionary!.CollectionChanged -= DictionaryCollectionChanged;
                ((INotifyDictionaryChanged)dictionary).DictionaryChanged -= DictionaryDictionaryChangedBoxed;
                dictionary.DictionaryChanged -= DictionaryDictionaryChanged;
                dictionary.PropertyChanged -= DictionaryPropertyChanged;
                RemovedFromCache();
            }
            return removedFromCache;
        }
        return true;
    }

    public override IEnumerator<KeyValuePair<TKey, TValue>> GetEnumerator() =>
        ReadOnContext(SynchronizationContext, () => (IEnumerator<KeyValuePair<TKey, TValue>>)dictionary!.ToList().GetEnumerator());

    public override IReadOnlyList<KeyValuePair<TKey, TValue>> GetRange(IEnumerable<TKey> keys) =>
        ReadOnContext(SynchronizationContext, () => dictionary!.GetRange(keys));

    protected override void OnInitialization()
    {
        using var changeHold = HoldChangesOf(source);
#pragma warning disable IDE0028 // Simplify collection initialization
        dictionary = new(source.KeyComparer);
#pragma warning restore IDE0028 // Simplify collection initialization
        dictionary.AddRange(source);
        sourceSubscription = source.SubscribeDictionaryDependent(this);
        OperationFault = source.OperationFault;
        dictionary.CollectionChanged += DictionaryCollectionChanged;
        ((INotifyDictionaryChanged)dictionary).DictionaryChanged += DictionaryDictionaryChangedBoxed;
        dictionary.DictionaryChanged += DictionaryDictionaryChanged;
        dictionary.PropertyChanged += DictionaryPropertyChanged;
    }

    void SourceDictionaryChanged(NotifyDictionaryChangedEventArgs<TKey, TValue> e)
    {
        var resetKeyValuePairs = e.Action is NotifyDictionaryChangedAction.Reset ? source.ToDictionary(kv => kv.Key, kv => kv.Value) : null;
        SynchronizationContext.Post(_ =>
        {
            using var changeHold = HoldOwnChanges();
            switch (e.Action)
            {
                case NotifyDictionaryChangedAction.Add:
                    dictionary!.AddRange(e.NewItems);
                    break;
                case NotifyDictionaryChangedAction.Remove:
                    dictionary!.RemoveRange(e.OldItems.Select(oldKeyValuePair => oldKeyValuePair.Key));
                    break;
                case NotifyDictionaryChangedAction.Replace:
                    dictionary!.ReplaceRange(e.OldItems.Select(oldKeyValuePair => oldKeyValuePair.Key), e.NewItems);
                    break;
                case NotifyDictionaryChangedAction.Reset:
                    dictionary!.Reset(resetKeyValuePairs!);
                    break;
            }
        }, null);
    }

    void IObservableQueryDependent.OnDependencyDictionaryChanged(ObservableQuerySubscription subscription, object e) =>
        SourceDictionaryChanged((NotifyDictionaryChangedEventArgs<TKey, TValue>)e);

    void IObservableQueryDependent.OnDependencyPropertyChanged(ObservableQuerySubscription subscription, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(OperationFault))
            SynchronizationContext.Post(_ =>
            {
                using var changeHold = HoldOwnChanges();
                OperationFault = source.OperationFault;
            }, null);
    }

    public override string ToString() =>
        $"synchronizing {source} using {SynchronizationContext} eventually";

    public override bool TryGetValue(TKey key, out TValue value)
    {
        bool success;
        (success, value) = ReadOnContext(SynchronizationContext, () => (dictionary!.TryGetValue(key, out var value), value));
        return success;
    }
}
