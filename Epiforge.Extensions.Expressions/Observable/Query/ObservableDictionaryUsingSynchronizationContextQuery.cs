namespace Epiforge.Extensions.Expressions.Observable.Query;

sealed class ObservableDictionaryUsingSynchronizationContextQuery<TKey, TValue>(CollectionObserver collectionObserver, ObservableDictionaryQuery<TKey, TValue> source, SynchronizationContext synchronizationContext) :
    ObservableDictionaryQuery<TKey, TValue>(collectionObserver),
    IObservableQueryDependent
    where TKey : notnull
{
    Action? applyPendingChangesAction;
    ObservableDictionary<TKey, TValue>? dictionary;
    Action? sendPendingChangesAction;
    ObservableQuerySubscription? sourceSubscription;
    readonly ConcurrentQueue<(NotifyDictionaryChangedEventArgs<TKey, TValue> change, Dictionary<TKey, TValue>? reset)> pending = new();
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

    /// <summary>
    /// Applies one change of the source to what this query keeps
    /// </summary>
    void Apply(NotifyDictionaryChangedEventArgs<TKey, TValue> e, Dictionary<TKey, TValue>? reset)
    {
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
                dictionary!.Reset(reset!);
                break;
        }
    }

    /// <summary>
    /// Applies, on the context's thread, every change of the source not yet applied, in the order the source announced them
    /// </summary>
    void ApplyPendingChanges()
    {
        using var changeHold = HoldOwnChanges();
        while (pending.TryDequeue(out var next))
            Apply(next.change, next.reset);
    }

    /// <summary>
    /// Yields the one delegate this query hands on for applying its pending changes, since a method group converts to a new delegate at each conversion and this one is handed on for every change of the source
    /// </summary>
    Action ApplyPendingChangesAction =>
        applyPendingChangesAction ??= ApplyPendingChanges;

    /// <summary>
    /// Yields the one delegate this query defers for sending its pending changes to the context to be applied, since a lambda capturing the query converts to a new delegate each time it is reached, which is once for every change of the source
    /// </summary>
    Action SendPendingChangesAction =>
        sendPendingChangesAction ??= () => SynchronizationContext.Send(ApplyPendingChangesAction);

    void SourceDictionaryChanged(NotifyDictionaryChangedEventArgs<TKey, TValue> e)
    {
        var reset = e.Action is NotifyDictionaryChangedAction.Reset ? source.ToDictionary(kv => kv.Key, kv => kv.Value) : null;
        if (SynchronizationContext == SynchronizationContext.Current && pending.IsEmpty)
        {
            using var changeHold = HoldOwnChanges();
            Apply(e, reset);
            return;
        }
        pending.Enqueue((e, reset));
        if (SynchronizationContext == SynchronizationContext.Current)
            ApplyPendingChanges();
        else
            DeferUntilChangeLocksReleased(SendPendingChangesAction);
    }

    void IObservableQueryDependent.OnDependencyDictionaryChanged(ObservableQuerySubscription subscription, object e) =>
        SourceDictionaryChanged((NotifyDictionaryChangedEventArgs<TKey, TValue>)e);

    void IObservableQueryDependent.OnDependencyPropertyChanged(ObservableQuerySubscription subscription, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(OperationFault))
            return;
        void applyOperationFault()
        {
            using var changeHold = HoldOwnChanges();
            OperationFault = source.OperationFault;
        }
        if (SynchronizationContext == SynchronizationContext.Current)
            applyOperationFault();
        else
            DeferUntilChangeLocksReleased(() => SynchronizationContext.Send(applyOperationFault));
    }

    public override string ToString() =>
        $"synchronizing {source} using {SynchronizationContext}";

    public override bool TryGetValue(TKey key, out TValue value)
    {
        bool success;
        (success, value) = ReadOnContext(SynchronizationContext, () => (dictionary!.TryGetValue(key, out var value), value));
        return success;
    }
}
