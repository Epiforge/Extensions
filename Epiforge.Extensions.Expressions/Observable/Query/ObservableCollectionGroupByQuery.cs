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
    /// <summary>
    /// The number of the last change of the source taken, waiting or read, by which a change delivered out of the order the source made it is found
    /// </summary>
    long heardNumber;
    PropertyChangedEventHandler? keyEvaluationChangedHandler;
    readonly ObservedElementKeys<TElement, TKey> keys;
    /// <summary>
    /// The number of the last change of the source in what was last read of it, by which a change left waiting as that was read is found to be in it
    /// </summary>
    long readNumber;
    bool released;
    readonly ObservableCollectionQuery<TElement> source;
    ObservableQuerySubscription? sourceSubscription;
    /// <summary>
    /// Whether a change is being taken, read and written only with the change lock held, which the thread taking it holds until nothing waits, so that a thread which finds it set is that very thread, further up its stack
    /// </summary>
    bool takingChange;
    /// <summary>
    /// The changes of the source, each with its number, and of keys which arrived as another was being taken, in the order they arrived, touched only with the change lock held; a reset comes with what the source held as it arrived, since another thread may be changing the source by the time the reset is taken
    /// </summary>
    Queue<(NotifyCollectionChangedEventArgs? Change, long Number, StrongBox<HeldElements<TElement>?>? Held, IObservableExpression<TElement, TKey>? Observation)>? waitingChanges;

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
    bool ObservedElementKeys<TElement, TKey>.IOwner.IsReleased =>
        released;

    PropertyChangedEventHandler ObservedElementKeys<TElement, TKey>.IOwner.KeyEvaluationChangedHandler =>
        keyEvaluationChangedHandler ??= KeyEvaluationChanged;

    /// <summary>
    /// Adds the elements of one key at once, filling a new group's collection before its grouping observes it, so that building the group announces nothing per element
    /// </summary>
    void AddElements(TKey key, List<TElement> elements)
    {
        if (released)
            return;
        if (collectionAndGroupingByKey.TryGetKeyed(key, out var existing))
        {
            existing.collection.AddRange(elements);
            return;
        }
        GroupCollection<TElement> collection = collectionObserver.ExpressionObserver.Logger is { } logger ? new(logger) : new();
        collection.AddRange(elements);
        var grouping = new ObservableGrouping<TKey, TElement>(collectionObserver, key, collectionObserver.GetObservableCollectionQuery(collection, this), this);
        grouping.InheritOwnerFault(OperationFault);
        grouping.Initialize();
        collectionAndGroupingByKey.AddKeyed(key, (collection, grouping));
        groupings.Add(grouping);
    }

    void AddElement(TElement element, TKey key)
    {
        if (released)
            return;
        GroupCollection<TElement> collection;
        if (!collectionAndGroupingByKey.TryGetKeyed(key, out var collectionAndGrouping))
        {
            collection = collectionObserver.ExpressionObserver.Logger is { } logger ? new(logger) : new();
            var grouping = new ObservableGrouping<TKey, TElement>(collectionObserver, key, collectionObserver.GetObservableCollectionQuery(collection, this), this);
            grouping.InheritOwnerFault(OperationFault);
            grouping.Initialize();
            collectionAndGrouping = (collection, grouping);
            collectionAndGroupingByKey.AddKeyed(key, collectionAndGrouping);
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
            if (elementsByKey.TryGetKeyed(key, out var keyElements))
                keyElements.Add(element);
            else
            {
                elementsByKey.AddKeyed(key, [element]);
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
        if (elementsByKeyBeingRebuilt is null && collectionAndGroupingByKey.TryGetKeyed(key, out var collectionAndGrouping) && StandsOn(collectionAndGrouping.grouping.Key, replaced, key))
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
    void ObservedElementKeys<TElement, TKey>.IOwner.LetGoOf(IObservableExpression observation, TKey key, bool observedKey) =>
        DisposeWhileMutating(observation);

    void StandOnWithAccess(TKey key, (GroupCollection<TElement> collection, IObservableGrouping<TKey, TElement> grouping) collectionAndGrouping)
    {
        collectionAndGroupingByKey.RemoveKeyed(key);
        collectionAndGroupingByKey.AddKeyed(key, collectionAndGrouping);
        ((ObservableGrouping<TKey, TElement>)collectionAndGrouping.grouping).ReplaceKey(key);
    }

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
        TakeOrHaveWait(null, 0, observation);
    }

    /// <summary>
    /// Takes the key an observation evaluates to now, unless this thread is part way through building this query, which then takes it once it has read the source
    /// </summary>
    void TakeKey(IObservableExpression<TElement, TKey> observation)
    {
        if (!TryEnterToTake(access, observation, out var entered))
            return;
        using (entered)
        {
            if (released || sourceSubscription?.Heard?.TryAddObservation(observation) is true)
                return;
            keys.EvaluationChanged(observation);
            TakeKeyFaultWithAccess();
        }
    }

    /// <summary>
    /// Takes a change of the source or of a key and then each which arrived on this thread meanwhile, one at a time in the order they arrived, telling what each did before taking the next; a change which arrives while another is being taken is left waiting for that. Called with notifications deferred, and so with the change lock held from before it is found whether a change is being taken until none is and none waits
    /// </summary>
    /// <remarks>
    /// What taking one throws is kept until none waits, except an interrupt which has this query told everything its source holds, which leaves nothing waiting to be taken
    /// </remarks>
    void TakeOrHaveWait(NotifyCollectionChangedEventArgs? change, long number, IObservableExpression<TElement, TKey>? observation)
    {
        if (takingChange)
        {
            var held = change is { Action: NotifyCollectionChangedAction.Reset } ? new StrongBox<HeldElements<TElement>?>() : null;
            (waitingChanges ??= new()).Enqueue((change, number, held, observation));
            if (held is not null)
            {
                var read = source.BeginRead(sourceSubscription);
                held.Value = source.HasIndexerPenalty ? read.ReadWhole(source.HeldCount) : read;
            }
            return;
        }
        ExceptionDispatchInfo? thrown = null;
        var isCut = true;
        takingChange = true;
        try
        {
            TakeKeepingThrown(change, number, null, observation, ref thrown);
            RaiseNotificationsDeferredSoFar();
            while (waitingChanges is { } waiting && waiting.TryDequeue(out var next))
            {
                TakeKeepingThrown(next.Change, next.Number, next.Held, next.Observation, ref thrown);
                RaiseNotificationsDeferredSoFar();
            }
            isCut = false;
        }
        finally
        {
            takingChange = false;
            if (isCut)
            {
                waitingChanges?.Clear();
                KeepWhileMutating(thrown);
            }
        }
        thrown?.Throw();
    }

    void TakeKeepingThrown(NotifyCollectionChangedEventArgs? change, long number, StrongBox<HeldElements<TElement>?>? held, IObservableExpression<TElement, TKey>? observation, ref ExceptionDispatchInfo? thrown)
    {
        try
        {
            if (observation is not null)
                TakeKey(observation);
            else
                TakeSourceChange(change!, number, held);
        }
        catch (Exception ex) when (!CutHearing(sourceSubscription, ex))
        {
            Keep(ref thrown, ex);
        }
    }

    private protected override ObservableQuerySubscription? EvaluatedSource =>
        sourceSubscription;

    void ObserveHeldWithAccess(HeldElements<TElement> held)
    {
        readNumber = held.Number;
        heardNumber = Math.Max(heardNumber, readNumber);
        foreach (var element in held)
            keys.Add(element);
    }

    protected override void OnInitialization()
    {
        groupings.CollectionChanged += GroupingsCollectionChanged;
        using var building = BuildWithoutHolding();
        Queue<object>? observationsHeard;
        using (ObservedLock.Enter(access, this, LockKind.Access))
        {
            Exception? sourceFault;
            var elementsByKey = new NullableKeyDictionary<TKey, List<TElement>>(KeyEqualityComparer);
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
                AddElements(key, elementsByKey.GetKeyed(key));
            TakeKeyFaultWithAccess();
            InheritOperationFault(sourceFault);
            observationsHeard = sourceSubscription.Heard?.StopHearingObservations();
        }
        TakeObservationsHeard(observationsHeard, observation => KeyEvaluationChanged(observation, ObservableExpression.EvaluationPropertyChangedEventArgs));
        source.HoldToEndTakingUp(sourceSubscription);
    }

    void IObservableQueryDependent.OnDependencyCollectionChanged(ObservableQuerySubscription subscription, NotifyCollectionChangedEventArgs e)
    {
        var number = DeliveringNumber;
        if (number != 0 && number <= Volatile.Read(ref heardNumber))
            return;
        using var notificationDeferral = DeferNotificationsUntilMutationCompletes();
        if (PlaceSourceChange(source, number, ref heardNumber, ref e))
            TakeOrHaveWait(e, number, null);
    }

    /// <summary>
    /// Takes a change of the source, unless what was read of the source while it waited has it already
    /// </summary>
    void TakeSourceChange(NotifyCollectionChangedEventArgs e, long number, StrongBox<HeldElements<TElement>?>? held)
    {
        if (number != 0 && number <= readNumber || held is { Value: null })
            return;
        using (ObservedLock.Enter(access, this, LockKind.Access))
        {
            if (released)
                return;
            if (e.Action is NotifyCollectionChangedAction.Reset)
                RebuildWithAccess(number, held);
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
                        AddElements(key, elementsByKey.GetKeyed(key));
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
    /// Takes every element out at once where the source lost all of them, stopping the observation of every key, emptying each group in one change and then removing every group in one change, rather than taking the elements out one at a time
    /// </summary>
    void EmptyWithAccess()
    {
        keys.LetGoOfAll();
        foreach (var (_, (collection, _)) in collectionAndGroupingByKey)
            collection.RemoveRange(0, collection.Count);
        var removed = groupings.ToArray();
        collectionAndGroupingByKey.Clear();
        groupings.RemoveRange(0, groupings.Count);
        foreach (var grouping in removed)
            ((ObservableGrouping<TKey, TElement>)grouping).InternalDispose();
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

    void RebuildWithAccess(long number, StrongBox<HeldElements<TElement>?>? held)
    {
        if (number == 0)
            AlignGroupingsWithAccess();
        keys.LetGoOfAll();
        var elementsByKey = new NullableKeyDictionary<TKey, List<TElement>>(KeyEqualityComparer);
        elementsByKeyBeingRebuilt = elementsByKey;
        try
        {
            ObserveHeldWithAccess(held?.Value ?? source.BeginRead(sourceSubscription));
        }
        finally
        {
            elementsByKeyBeingRebuilt = null;
        }
        foreach (var (key, collectionAndGrouping) in collectionAndGroupingByKey.ToList())
            if (elementsByKey.TryGetKeyed(key, out var retained))
                collectionAndGrouping.collection.Reset(retained);
            else
            {
                collectionAndGroupingByKey.RemoveKeyed(key);
                groupings.Remove(collectionAndGrouping.grouping);
                ((ObservableGrouping<TKey, TElement>)collectionAndGrouping.grouping).InternalDispose();
            }
        foreach (var (key, keyElements) in elementsByKey)
            if (!collectionAndGroupingByKey.TryGetKeyed(key, out var kept))
                AddElements(key, keyElements);
            else if (DirectRemake.KeepsApart<TKey>() && !DirectRemake.IsSameInstance(kept.grouping.Key, key))
                StandOnWithAccess(key, kept);
    }

    void RemoveElement(TElement element, TKey key, bool isOnlyOccurrence)
    {
        if (collectionAndGroupingByKey.TryGetKeyed(key, out var collectionAndGrouping))
        {
            var collection = collectionAndGrouping.collection;
            collection.RemoveInstance(element, isOnlyOccurrence);
            if (collection.Count == 0)
            {
                collectionAndGroupingByKey.RemoveKeyed(key);
                var grouping = collectionAndGrouping.grouping;
                groupings.Remove(grouping);
                ((ObservableGrouping<TKey, TElement>)grouping).InternalDispose();
            }
            else if (DirectRemake.IsSameInstance(collectionAndGrouping.grouping.Key, key) && keys.TryGetStandingKey(element, key, isOnlyOccurrence, collection, out var standing))
                StandOnWithAccess(standing, collectionAndGrouping);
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

    public override string ToString() =>
        $"grouping of {source} by {KeySelector}";
}
