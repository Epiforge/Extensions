namespace Epiforge.Extensions.Expressions.Observable.Query;

sealed class ObservableCollectionLookupQuery<TKey, TElement> :
    ObservableCollectionQuery<IObservableGrouping<TKey, TElement>>,
    IObservableLookupQuery<TKey, TElement>,
    IObservableQueryDependent,
    ObservedElementKeys<TElement, TKey>.IOwner
    where TKey : notnull
{
    static readonly Expression<Func<IObservableGrouping<TKey, TElement>, TKey>> groupingKey = OwedInterrupts.Once<Expression<Func<IObservableGrouping<TKey, TElement>, TKey>>>(static () => grouping => grouping.Key);

    public ObservableCollectionLookupQuery(CollectionObserver collectionObserver, ObservableCollectionQuery<TElement> source, Expression<Func<TElement, TKey>> keySelector, IEqualityComparer<TKey> keyEqualityComparer) :
        base(collectionObserver)
    {
        this.source = source;
        KeySelector = keySelector;
        KeyEqualityComparer = keyEqualityComparer;
        access = new();
        collectionAndGroupingByKey = new(KeyEqualityComparer);
        groupings = [];
        groupingsQuery = this.collectionObserver.ObserveReadOnlyList(groupings);
        groupingByKey = groupingsQuery.ObserveToDictionary(groupingKey, KeyEqualityComparer);
        keys = new(this, collectionObserver, keySelector, keyEqualityComparer, true);
    }

    readonly object access;
    IReadOnlyList<IObservableGrouping<TKey, TElement>>? enumerationSnapshot;
    readonly Dictionary<TKey, (GroupCollection<TElement> collection, IObservableGrouping<TKey, TElement> grouping)> collectionAndGroupingByKey;
    Dictionary<TKey, List<TElement>>? elementsByKeyBeingRebuilt;
    List<TKey>? keysInOrderBeingRebuilt;
    [SuppressMessage("Usage", "CA2213: Disposable fields should be disposed")]
    readonly IObservableDictionaryQuery<TKey, IObservableGrouping<TKey, TElement>> groupingByKey;
    readonly ObservableRangeCollection<IObservableGrouping<TKey, TElement>> groupings;
    [SuppressMessage("Usage", "CA2213: Disposable fields should be disposed")]
    readonly IObservableCollectionQuery<IObservableGrouping<TKey, TElement>> groupingsQuery;
    /// <summary>
    /// The number of the last change of the source taken or read, by which a change delivered out of the order the source made it is found
    /// </summary>
    long heardNumber;
    PropertyChangedEventHandler? keyEvaluationChangedHandler;
    readonly ObservedElementKeys<TElement, TKey> keys;
    /// <summary>
    /// What disposes of the instance of its key each group stands on which no element's observation holds any longer, the group having taken it over as its last element left, so that an empty group keeps an undisposed key until an element arriving with it stands the group on its own instance or the query is disposed of
    /// </summary>
    Dictionary<IObservableGrouping<TKey, TElement>, RelinquishedValues>? keptKeys;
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

    public IObservableGrouping<TKey, TElement> this[TKey key]
    {
        get
        {
            using var changeHold = HoldOwnChanges();
            using (ObservedLock.Enter(access, this, LockKind.Access))
            {
                if (groupingByKey.TryGetValue(key, out var existingGrouping))
                    return existingGrouping;
                var collection = collectionObserver.ExpressionObserver.Logger is { } logger ? new GroupCollection<TElement>(logger) : new GroupCollection<TElement>();
                var grouping = new ObservableGrouping<TKey, TElement>(collectionObserver, key, collectionObserver.GetObservableCollectionQuery(collection, this), this);
                grouping.InheritOwnerFault(OperationFault);
                grouping.Initialize();
                var collectionAndGrouping = (collection, grouping);
                collectionAndGroupingByKey.Add(key, collectionAndGrouping);
                groupings.Add(grouping);
                return grouping;
            }
        }
    }

    IObservableGrouping<TKey, TElement> IDictionary<TKey, IObservableGrouping<TKey, TElement>>.this[TKey key]
    {
        get => this[key];
        set => throw new NotSupportedException();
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

    public bool IsReadOnly =>
        true;

    /// <summary>
    /// Yields the one handler this query attaches to every key it observes, since a method group converts to a new delegate at each conversion
    /// </summary>
    bool ObservedElementKeys<TElement, TKey>.IOwner.IsReleased =>
        released;

    PropertyChangedEventHandler ObservedElementKeys<TElement, TKey>.IOwner.KeyEvaluationChangedHandler =>
        keyEvaluationChangedHandler ??= KeyEvaluationChanged;

    public ICollection<TKey> Keys
    {
        get
        {
            using (ObservedLock.Enter(access, this, LockKind.Access))
                return groupingByKey.Keys.ToList().AsReadOnly();
        }
    }

    IEnumerable<TKey> IReadOnlyRangeDictionary<TKey, IObservableGrouping<TKey, TElement>>.Keys =>
        Keys;

    IEnumerable<TKey> IReadOnlyDictionary<TKey, IObservableGrouping<TKey, TElement>>.Keys =>
        Keys;

    public ICollection<IObservableGrouping<TKey, TElement>> Values
    {
        get
        {
            using (ObservedLock.Enter(access, this, LockKind.Access))
                return groupingByKey.Values.ToList().AsReadOnly();

        }
    }

    IEnumerable<IObservableGrouping<TKey, TElement>> IReadOnlyRangeDictionary<TKey, IObservableGrouping<TKey, TElement>>.Values =>
        Values;

    IEnumerable<IObservableGrouping<TKey, TElement>> IReadOnlyDictionary<TKey, IObservableGrouping<TKey, TElement>>.Values =>
        Values;

    /// <summary>
    /// Gets the query which holds the groupings by their keys, which a reference to this lookup through which a consumer listens to it is told of the changes of
    /// </summary>
    internal ObservableDictionaryQuery<TKey, IObservableGrouping<TKey, TElement>> GroupingByKeyQuery =>
        (ObservableDictionaryQuery<TKey, IObservableGrouping<TKey, TElement>>)Unscoped(groupingByKey);

    event EventHandler<NotifyDictionaryChangedEventArgs<object?, object?>>? INotifyDictionaryChanged.DictionaryChanged
    {
        add => ((INotifyDictionaryChanged)groupingByKey).DictionaryChanged += value;
        remove => ((INotifyDictionaryChanged)groupingByKey).DictionaryChanged -= value;
    }

    event EventHandler<NotifyDictionaryChangedEventArgs<TKey, IObservableGrouping<TKey, TElement>>>? INotifyDictionaryChanged<TKey, IObservableGrouping<TKey, TElement>>.DictionaryChanged
    {
        add => ((INotifyDictionaryChanged<TKey, IObservableGrouping<TKey, TElement>>)groupingByKey).DictionaryChanged += value;
        remove => ((INotifyDictionaryChanged<TKey, IObservableGrouping<TKey, TElement>>)groupingByKey).DictionaryChanged -= value;
    }

    void ICollection<KeyValuePair<TKey, IObservableGrouping<TKey, TElement>>>.Add(KeyValuePair<TKey, IObservableGrouping<TKey, TElement>> item) =>
        throw new NotSupportedException();

    void IDictionary<TKey, IObservableGrouping<TKey, TElement>>.Add(TKey key, IObservableGrouping<TKey, TElement> value) =>
        throw new NotSupportedException();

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
        {
            collection = collectionAndGrouping.collection;
            if (keptKeys is not null && keptKeys.ContainsKey(collectionAndGrouping.grouping) && !DirectRemake.IsSameInstance(collectionAndGrouping.grouping.Key, key))
                StandOnWithAccess(key, collectionAndGrouping);
        }
        collection.Add(element);
    }

    void ICollection<KeyValuePair<TKey, IObservableGrouping<TKey, TElement>>>.Clear() =>
        throw new NotSupportedException();

    bool ICollection<KeyValuePair<TKey, IObservableGrouping<TKey, TElement>>>.Contains(KeyValuePair<TKey, IObservableGrouping<TKey, TElement>> item) =>
        throw new NotSupportedException();

    internal new IObservableLookupQuery<TKey, TElement> AsScoped() =>
        new ScopedObservableLookupQuery<TKey, TElement>(this);

    public bool ContainsKey(TKey key)
    {
        using (ObservedLock.Enter(access, this, LockKind.Access))
            return groupingByKey.ContainsKey(key);
    }

    public void CopyTo(KeyValuePair<TKey, IObservableGrouping<TKey, TElement>>[] array, int arrayIndex)
    {
        using (ObservedLock.Enter(access, this, LockKind.Access))
            groupingByKey.CopyTo(array, arrayIndex);
    }

    private protected override ObservableQuerySubscription? EvaluatedSource =>
        sourceSubscription;

    protected override bool Dispose(bool disposing)
    {
        if (disposing)
        {
            var removedFromCache = source.QueryDisposed(this);
            if (removedFromCache)
                TearDown();
            return removedFromCache;
        }
        return true;
    }

    void ObservedElementKeys<TElement, TKey>.IOwner.TryAgainRefusedBy(IObservableExpression observation) =>
        TryAgainRefusedBy(observation);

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

    void ObservedElementKeys<TElement, TKey>.IOwner.ElementKeyReplaced(TElement element, TKey replaced, TKey key)
    {
        if (elementsByKeyBeingRebuilt is null && collectionAndGroupingByKey.TryGetValue(key, out var collectionAndGrouping) && StandsOn(collectionAndGrouping.grouping.Key, replaced, key))
            StandOnWithAccess(key, collectionAndGrouping);
    }

    /// <summary>
    /// Determines whether a group stands on the instance of its key an element let go of
    /// </summary>
    static bool StandsOn(TKey standing, TKey replaced, TKey key) =>
        DirectRemake.KeepsApart<TKey>() && DirectRemake.IsSameInstance(standing, replaced);

    /// <summary>
    /// Stands a group on another instance of its key
    /// </summary>
    void ObservedElementKeys<TElement, TKey>.IOwner.LetGoOf(IObservableExpression observation, TKey key, bool observedKey)
    {
        if (observedKey && key is not null && DirectRemake.HandsOver<TKey>() && collectionAndGroupingByKey.TryGetValue(key, out var collectionAndGrouping) && DirectRemake.IsSameInstance(collectionAndGrouping.grouping.Key, key) && observation is IRelinquishesMade relinquishing && relinquishing.Relinquish(key) is { } kept)
            (keptKeys ??= [])[collectionAndGrouping.grouping] = kept;
        DisposeWhileMutating(observation);
    }

    void StandOnWithAccess(TKey key, (GroupCollection<TElement> collection, IObservableGrouping<TKey, TElement> grouping) collectionAndGrouping)
    {
        RelinquishedValues? kept = null;
        if (keptKeys is not null && keptKeys.Remove(collectionAndGrouping.grouping, out kept))
            kept.Retire();
        collectionAndGroupingByKey.Remove(key);
        collectionAndGroupingByKey.Add(key, collectionAndGrouping);
        ((ObservableGrouping<TKey, TElement>)collectionAndGrouping.grouping).ReplaceKey(key);
        if (kept is not null)
            DisposeWhileMutating(kept);
    }

    public override IEnumerator<IObservableGrouping<TKey, TElement>> GetEnumerator()
    {
        using (ObservedLock.Enter(access, this, LockKind.Access))
            return (enumerationSnapshot ??= groupings.ToList().AsReadOnly()).GetEnumerator();
    }

    IEnumerator<KeyValuePair<TKey, IObservableGrouping<TKey, TElement>>> IEnumerable<KeyValuePair<TKey, IObservableGrouping<TKey, TElement>>>.GetEnumerator()
    {
        using (ObservedLock.Enter(access, this, LockKind.Access))
            return groupingByKey.ToList().GetEnumerator();
    }

    public IReadOnlyList<KeyValuePair<TKey, IObservableGrouping<TKey, TElement>>> GetRange(IEnumerable<TKey> keys)
    {
        using (ObservedLock.Enter(access, this, LockKind.Access))
            return groupingByKey.GetRange(keys);
    }

    void GroupingsCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        enumerationSnapshot = null;
        OnCollectionChanged(e);
    }

    void KeyEvaluationChanged(object? sender, PropertyChangedEventArgs e)
    {
        try
        {
            TakeKeyChange(sender, e);
        }
        catch (Exception ex) when (CutHearing(sourceSubscription, ex))
        {
            source.OweWhole(sourceSubscription!, ex);
        }
    }

    void TakeKeyChange(object? sender, PropertyChangedEventArgs e)
    {
        using var notificationDeferral = DeferNotificationsUntilMutationCompletes();
        if (sender is not IObservableExpression<TElement, TKey> observation || e.PropertyName != nameof(IObservableExpression<,>.Evaluation))
            return;
        if (!TryEnterToTake(access, observation, out var entered))
            return;
        using (entered)
        {
            if (released)
                return;
            keys.EvaluationChanged(observation);
            TakeKeyFaultWithAccess();
        }
    }

    void ObserveHeldWithAccess(HeldElements<TElement> held)
    {
        heardNumber = held.Number;
        foreach (var element in held)
            keys.Add(element);
    }

    /// <summary>
    /// Takes the source up, evaluates what it held without holding it, and then takes what was announced meanwhile (see <see cref="ObservableCollectionQuery{TElement}.TakeUp"/>)
    /// </summary>
    protected override void OnInitialization()
    {
        groupings.CollectionChanged += GroupingsCollectionChanged;
        using var building = BuildWithoutHolding();
        Queue<object>? observationsHeard;
        using (ObservedLock.Enter(access, this, LockKind.Access))
        {
            Exception? sourceFault;
            var elementsByKey = new Dictionary<TKey, List<TElement>>(KeyEqualityComparer);
            var keysInOrder = new List<TKey>();
            elementsByKeyBeingRebuilt = elementsByKey;
            keysInOrderBeingRebuilt = keysInOrder;
            try
            {
                ObserveHeldWithAccess(source.TakeUp(this, ref sourceSubscription, out sourceFault));
            }
            finally
            {
                elementsByKeyBeingRebuilt = null;
                keysInOrderBeingRebuilt = null;
            }
            foreach (var key in keysInOrder)
                AddElements(key, elementsByKey[key]);
            TakeKeyFaultWithAccess();
            InheritOperationFault(sourceFault);
            observationsHeard = sourceSubscription.Heard?.StopHearingObservations();
        }
        TakeObservationsHeard(observationsHeard, observation => KeyEvaluationChanged(observation, ObservableExpression.EvaluationPropertyChangedEventArgs));
        source.HoldToEndTakingUp(sourceSubscription);
    }

    void IObservableQueryDependent.OnDependencyCollectionChanged(ObservableQuerySubscription subscription, NotifyCollectionChangedEventArgs e)
    {
        if (!PlaceSourceChange(source, DeliveringNumber, ref heardNumber, ref e))
            return;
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
                    var elementsByKey = new Dictionary<TKey, List<TElement>>(KeyEqualityComparer);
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
                if (released)
                    return;
            InheritOperationFault(source.OperationFault);
        }
    }

    private protected override void OnOperationFaultPublished(Exception? fault)
    {
        foreach (var grouping in groupings.ToArray())
            ((ObservableGrouping<TKey, TElement>)grouping).InheritOwnerFault(fault);
    }

    /// <summary>
    /// Takes every element out at once where the source lost all of them, stopping the observation of every key and emptying each group in one change, rather than taking the elements out one at a time; the groups stay, as a group whose last element leaves does
    /// </summary>
    void EmptyWithAccess()
    {
        keys.LetGoOfAll();
        foreach (var (_, (collection, _)) in collectionAndGroupingByKey)
            collection.RemoveRange(0, collection.Count);
    }

    /// <summary>
    /// Brings the groups into line with the groups by their keys, which an interrupt may have left one more of than of the others
    /// </summary>
    void AlignGroupingsWithAccess()
    {
        var strays = new HashSet<IObservableGrouping<TKey, TElement>>(groupings, ReferenceEqualityComparer.Instance);
        foreach (var (_, (_, grouping)) in collectionAndGroupingByKey.ToList())
            if (!strays.Remove(grouping))
                groupings.Add(grouping);
        foreach (var stray in strays)
        {
            groupings.Remove(stray);
            ((ObservableGrouping<TKey, TElement>)stray).InternalDispose();
        }
    }

    void RebuildWithAccess()
    {
        if (DeliveringNumber == 0)
            AlignGroupingsWithAccess();
        keys.LetGoOfAll();
        var elementsByKey = new Dictionary<TKey, List<TElement>>(KeyEqualityComparer);
        elementsByKeyBeingRebuilt = elementsByKey;
        try
        {
            ObserveHeldWithAccess(source.BeginRead(sourceSubscription));
        }
        finally
        {
            elementsByKeyBeingRebuilt = null;
        }
        foreach (var (key, collectionAndGrouping) in collectionAndGroupingByKey.ToList())
        {
            if (!elementsByKey.TryGetValue(key, out var retained))
                retained = [];
            collectionAndGrouping.collection.Reset(retained);
        }
        foreach (var (key, keyElements) in elementsByKey)
            if (!collectionAndGroupingByKey.TryGetValue(key, out var kept))
                AddElements(key, keyElements);
            else if (DirectRemake.KeepsApart<TKey>() && !DirectRemake.IsSameInstance(kept.grouping.Key, key))
                StandOnWithAccess(key, kept);
    }

    bool ICollection<KeyValuePair<TKey, IObservableGrouping<TKey, TElement>>>.Remove(KeyValuePair<TKey, IObservableGrouping<TKey, TElement>> item) =>
        throw new NotSupportedException();

    bool IDictionary<TKey, IObservableGrouping<TKey, TElement>>.Remove(TKey key) =>
        throw new NotSupportedException();

    void RemoveElement(TElement element, TKey key, bool isOnlyOccurrence)
    {
        if (collectionAndGroupingByKey.TryGetValue(key, out var collectionAndGrouping))
        {
            var collection = collectionAndGrouping.collection;
            collection.RemoveInstance(element, isOnlyOccurrence);
            if (DirectRemake.IsSameInstance(collectionAndGrouping.grouping.Key, key) && keys.TryGetStandingKey(element, key, isOnlyOccurrence, collection, out var standing))
            {
                if (isOnlyOccurrence && DirectRemake.HandsOver<TKey>())
                    keys.MarkRetiring(element, collectionAndGrouping.grouping.Key);
                StandOnWithAccess(standing, collectionAndGrouping);
            }
            else if (collection.Count == 0 && DirectRemake.HandsOver<TKey>() && DirectRemake.IsSameInstance(collectionAndGrouping.grouping.Key, key) && (keptKeys is null || !keptKeys.ContainsKey(collectionAndGrouping.grouping)) && keys.Relinquish(element, key) is { } kept)
                (keptKeys ??= [])[collectionAndGrouping.grouping] = kept;
        }
    }

    void TakeKeyFaultWithAccess()
    {
        if (keys.TryTakeFault(out var fault))
            OperationFault = fault;
    }

    private protected override void TearDown()
    {
        if (!TryEnterToTearDown(access, out var entered))
            return;
        ExceptionDispatchInfo? thrown = null;
        using (entered)
        {
            released = true;
            DisposePastAThrow(groupingByKey, ref thrown);
            DisposePastAThrow(groupingsQuery, ref thrown);
            foreach (var (_, grouping) in collectionAndGroupingByKey.Values)
                ((ObservableGrouping<TKey, TElement>)grouping).InternalDispose();
            groupings.CollectionChanged -= GroupingsCollectionChanged;
            keys.Clear(ref thrown);
            if (keptKeys is not null)
            {
                foreach (var kept in keptKeys.Values)
                    DisposePastAThrow(kept, ref thrown);
                keptKeys = null;
            }
            if (sourceSubscription is not null)
                source.UnsubscribeDependent(sourceSubscription);
            RemovedFromCache();
        }
        thrown?.Throw();
    }

    public override string ToString() =>
        $"grouping of {source} by {KeySelector}";

    public bool TryGetValue(TKey key, out IObservableGrouping<TKey, TElement> value)
    {
        using (ObservedLock.Enter(access, this, LockKind.Access))
            return groupingByKey.TryGetValue(key, out value);
    }
}
