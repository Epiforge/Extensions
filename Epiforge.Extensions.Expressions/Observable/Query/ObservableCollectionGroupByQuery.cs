namespace Epiforge.Extensions.Expressions.Observable.Query;

sealed class ObservableCollectionGroupByQuery<TKey, TElement> :
    ObservableCollectionQuery<IObservableGrouping<TKey, TElement>>,
    IObservableQueryDependent,
    ObservedElementKeys<TElement, TKey>.IOwner
{
    public ObservableCollectionGroupByQuery(CollectionObserver collectionObserver, ObservableCollectionQuery<TElement> source, Expression<Func<TElement, TKey>> keySelector, IEqualityComparer<TKey> keyEqualityComparer) :
        base(collectionObserver)
    {
        this.source = source;
        KeySelector = keySelector;
        KeyEqualityComparer = keyEqualityComparer;
        access = new();
        collectionAndGroupingByKey = new(KeyEqualityComparer);
        groupings = [];
        keys = new(this, collectionObserver, keySelector, keyEqualityComparer, false);
    }

    readonly object access;
    IReadOnlyList<IObservableGrouping<TKey, TElement>>? enumerationSnapshot;
    readonly NullableKeyDictionary<TKey, (GroupCollection<TElement> collection, IObservableGrouping<TKey, TElement> grouping)> collectionAndGroupingByKey;
    NullableKeyDictionary<TKey, List<TElement>>? elementsByKeyBeingRebuilt;
    List<TKey>? keysInOrderBeingRebuilt;
    readonly ObservableRangeCollection<IObservableGrouping<TKey, TElement>> groupings;
    PropertyChangedEventHandler? keyEvaluationChangedHandler;
    readonly ObservedElementKeys<TElement, TKey> keys;
    bool released;
    readonly ObservableCollectionQuery<TElement> source;
    ObservableQuerySubscription? sourceSubscription;

    internal readonly Expression<Func<TElement, TKey>> KeySelector;
    internal readonly IEqualityComparer<TKey> KeyEqualityComparer;

    public override IObservableGrouping<TKey, TElement> this[int index]
    {
        get
        {
            using (ObservedLock.Enter(access, this, LockKind.Access))
                return groupings[index];
        }
    }

    private protected override int CountAtInitialization =>
        groupings.Count;

    private protected override int CurrentCount
    {
        get
        {
            using (ObservedLock.Enter(access, this, LockKind.Access))
                return groupings.Count;
        }
    }

    /// <summary>
    /// Yields the one handler this query attaches to every key it observes, since a method group converts to a new delegate at each conversion
    /// </summary>
    PropertyChangedEventHandler ObservedElementKeys<TElement, TKey>.IOwner.KeyEvaluationChangedHandler =>
        keyEvaluationChangedHandler ??= KeyEvaluationChanged;

    /// <summary>
    /// Adds the elements of one key at once, filling a new group's collection before its grouping observes it, so that building the group announces nothing per element
    /// </summary>
    void AddElements(TKey key, List<TElement> elements)
    {
        if (collectionAndGroupingByKey.TryGetValue(key, out var existing))
        {
            existing.collection.AddRange(elements);
            return;
        }
        GroupCollection<TElement> collection = collectionObserver.ExpressionObserver.Logger is { } logger ? new(logger) : new();
        collection.AddRange(elements);
        var grouping = new ObservableGrouping<TKey, TElement>(collectionObserver, key, collectionObserver.GetObservableCollectionQuery(collection, this), this);
        grouping.InheritOwnerFault(OperationFault);
        grouping.Initialize();
        collectionAndGroupingByKey.Add(key, (collection, grouping));
        groupings.Add(grouping);
    }

    void AddElement(TElement element, TKey key)
    {
        GroupCollection<TElement> collection;
        if (!collectionAndGroupingByKey.TryGetValue(key, out var collectionAndGrouping))
        {
            collection = collectionObserver.ExpressionObserver.Logger is { } logger ? new(logger) : new();
            var grouping = new ObservableGrouping<TKey, TElement>(collectionObserver, key, collectionObserver.GetObservableCollectionQuery(collection, this), this);
            grouping.InheritOwnerFault(OperationFault);
            grouping.Initialize();
            collectionAndGrouping = (collection, grouping);
            collectionAndGroupingByKey.Add(key, collectionAndGrouping);
            groupings.Add(grouping);
        }
        else
            collection = collectionAndGrouping.collection;
        collection.Add(element);
    }

    protected override bool Dispose(bool disposing)
    {
        if (disposing)
        {
            var removedFromCache = source.QueryDisposed(this);
            if (removedFromCache)
            {
                ExceptionDispatchInfo? thrown = null;
                using (ObservedLock.Enter(access, this, LockKind.Access))
                {
                    released = true;
                    foreach (var (_, grouping) in collectionAndGroupingByKey.Values)
                        ((ObservableGrouping<TKey, TElement>)grouping).InternalDispose();
                    groupings.CollectionChanged -= GroupingsCollectionChanged;
                    keys.Clear(ref thrown);
                    if (sourceSubscription is not null)
                        source.UnsubscribeDependent(sourceSubscription);
                    RemovedFromCache();
                }
                thrown?.Throw();
            }
            return removedFromCache;
        }
        return true;
    }

    void ObservedElementKeys<TElement, TKey>.IOwner.ElementGainedKey(TElement element, TKey key)
    {
        if (elementsByKeyBeingRebuilt is { } elementsByKey)
        {
            if (elementsByKey.TryGetValue(key, out var keyElements))
                keyElements.Add(element);
            else
            {
                elementsByKey.Add(key, [element]);
                keysInOrderBeingRebuilt?.Add(key);
            }
        }
        else
            AddElement(element, key);
    }

    void ObservedElementKeys<TElement, TKey>.IOwner.ElementLostKey(TElement element, TKey key, bool isOnlyOccurrence) =>
        RemoveElement(element, key, isOnlyOccurrence);

    public override IEnumerator<IObservableGrouping<TKey, TElement>> GetEnumerator()
    {
        using (ObservedLock.Enter(access, this, LockKind.Access))
            return (enumerationSnapshot ??= groupings.ToList().AsReadOnly()).GetEnumerator();
    }

    void GroupingsCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        enumerationSnapshot = null;
        OnCollectionChanged(e);
    }

    void KeyEvaluationChanged(object? sender, PropertyChangedEventArgs e)
    {
        using var notificationDeferral = DeferNotificationsUntilMutationCompletes();
        if (sender is not IObservableExpression<TElement, TKey> observation || e.PropertyName != nameof(IObservableExpression<,>.Evaluation))
            return;
        using (ObservedLock.Enter(access, this, LockKind.Access))
        {
            if (released)
                return;
            keys.EvaluationChanged(observation);
            TakeKeyFaultWithAccess();
        }
    }

    void ObserveSourceWithAccess()
    {
        if (!source.HasIndexerPenalty)
            for (int i = 0, ii = source.Count; i < ii; ++i)
                keys.Add(source[i]);
        else
            foreach (var element in source)
                keys.Add(element);
    }

    protected override void OnInitialization()
    {
        groupings.CollectionChanged += GroupingsCollectionChanged;
        using var changeHold = HoldChangesOf(source);
        using (ObservedLock.Enter(access, this, LockKind.Access))
        {
            var elementsByKey = new NullableKeyDictionary<TKey, List<TElement>>(KeyEqualityComparer);
            var keysInOrder = new List<TKey>();
            elementsByKeyBeingRebuilt = elementsByKey;
            keysInOrderBeingRebuilt = keysInOrder;
            try
            {
                ObserveSourceWithAccess();
            }
            finally
            {
                elementsByKeyBeingRebuilt = null;
                keysInOrderBeingRebuilt = null;
            }
            foreach (var key in keysInOrder)
                AddElements(key, elementsByKey[key]);
            TakeKeyFaultWithAccess();
            InheritOperationFault(source.OperationFault);
            sourceSubscription = source.SubscribeDependent(this);
        }
    }

    void IObservableQueryDependent.OnDependencyCollectionChanged(ObservableQuerySubscription subscription, NotifyCollectionChangedEventArgs e)
    {
        using var notificationDeferral = DeferNotificationsUntilMutationCompletes();
        using (ObservedLock.Enter(access, this, LockKind.Access))
        {
            if (released)
                return;
            if (e.Action is NotifyCollectionChangedAction.Reset)
                RebuildWithAccess();
            else if (e.NewItems is null && e.OldItems is { Count: > 0 } oldItemsOfAll && oldItemsOfAll.Count == keys.Occurrences)
                EmptyWithAccess();
            else if (e.Action is not NotifyCollectionChangedAction.Move)
            {
                if (e.OldItems is { } oldItems)
                    for (int i = 0, ii = oldItems.Count; i < ii; ++i)
                    {
                        ExceptionDispatchInfo? thrown = null;
                        keys.Remove((TElement)oldItems[i]!, ref thrown);
                        KeepWhileMutating(thrown);
                    }
                if (e.NewItems is { Count: > 1 } manyNewItems)
                {
                    var elementsByKey = new NullableKeyDictionary<TKey, List<TElement>>(KeyEqualityComparer);
                    var keysInOrder = new List<TKey>();
                    elementsByKeyBeingRebuilt = elementsByKey;
                    keysInOrderBeingRebuilt = keysInOrder;
                    try
                    {
                        for (int i = 0, ii = manyNewItems.Count; i < ii; ++i)
                            keys.Add((TElement)manyNewItems[i]!);
                    }
                    finally
                    {
                        elementsByKeyBeingRebuilt = null;
                        keysInOrderBeingRebuilt = null;
                    }
                    foreach (var key in keysInOrder)
                        AddElements(key, elementsByKey[key]);
                }
                else if (e.NewItems is { Count: 1 } newItems)
                    keys.Add((TElement)newItems[0]!);
            }
            TakeKeyFaultWithAccess();
        }
    }

    void IObservableQueryDependent.OnDependencyPropertyChanged(ObservableQuerySubscription subscription, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(OperationFault))
        {
            using var changeHold = HoldOwnChanges();
            using (ObservedLock.Enter(access, this, LockKind.Access))
                if (!released)
                    InheritOperationFault(source.OperationFault);
        }
    }

    private protected override void OnOperationFaultPublished(Exception? fault)
    {
        foreach (var grouping in groupings.ToArray())
            ((ObservableGrouping<TKey, TElement>)grouping).InheritOwnerFault(fault);
    }

    /// <summary>
    /// Takes every element out at once where the source lost all of them, stopping the observation of every key, emptying each group in one change and then removing every group in one change, rather than taking the elements out one at a time
    /// </summary>
    void EmptyWithAccess()
    {
        ExceptionDispatchInfo? thrown = null;
        keys.Clear(ref thrown);
        KeepWhileMutating(thrown);
        foreach (var (_, (collection, _)) in collectionAndGroupingByKey)
            collection.RemoveRange(0, collection.Count);
        var removed = groupings.ToArray();
        collectionAndGroupingByKey.Clear();
        groupings.RemoveRange(0, groupings.Count);
        foreach (var grouping in removed)
            ((ObservableGrouping<TKey, TElement>)grouping).InternalDispose();
    }

    void RebuildWithAccess()
    {
        ExceptionDispatchInfo? thrown = null;
        keys.Clear(ref thrown);
        KeepWhileMutating(thrown);
        var elementsByKey = new NullableKeyDictionary<TKey, List<TElement>>(KeyEqualityComparer);
        elementsByKeyBeingRebuilt = elementsByKey;
        try
        {
            ObserveSourceWithAccess();
        }
        finally
        {
            elementsByKeyBeingRebuilt = null;
        }
        foreach (var (key, collectionAndGrouping) in collectionAndGroupingByKey.ToList())
            if (elementsByKey.TryGetValue(key, out var retained))
                collectionAndGrouping.collection.Reset(retained);
            else
            {
                collectionAndGroupingByKey.Remove(key);
                groupings.Remove(collectionAndGrouping.grouping);
                ((ObservableGrouping<TKey, TElement>)collectionAndGrouping.grouping).InternalDispose();
            }
        foreach (var (key, keyElements) in elementsByKey)
            if (!collectionAndGroupingByKey.ContainsKey(key))
                AddElements(key, keyElements);
    }

    void RemoveElement(TElement element, TKey key, bool isOnlyOccurrence)
    {
        if (collectionAndGroupingByKey.TryGetValue(key, out var collectionAndGrouping))
        {
            var collection = collectionAndGrouping.collection;
            collection.RemoveInstance(element, isOnlyOccurrence);
            if (collection.Count == 0)
            {
                collectionAndGroupingByKey.Remove(key);
                var grouping = collectionAndGrouping.grouping;
                groupings.Remove(grouping);
                ((ObservableGrouping<TKey, TElement>)grouping).InternalDispose();
            }
        }
    }

    void TakeKeyFaultWithAccess()
    {
        if (keys.TryTakeFault(out var fault))
            OperationFault = fault;
    }

    public override string ToString() =>
        $"grouping of {source} by {KeySelector}";
}
