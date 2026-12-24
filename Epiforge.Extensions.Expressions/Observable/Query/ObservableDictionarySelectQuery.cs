namespace Epiforge.Extensions.Expressions.Observable.Query;

sealed class ObservableDictionarySelectQuery<TKey, TValue, TSourceKey, TSourceValue>(CollectionObserver collectionObserver, ObservableDictionaryQuery<TSourceKey, TSourceValue> source, Expression<Func<KeyValuePair<TSourceKey, TSourceValue>, KeyValuePair<TKey, TValue>>> keyValuePairSelector, IEqualityComparer<TKey> equalityComparer) :
    ObservableDictionaryQuery<TKey, TValue>(collectionObserver),
    IObservableQueryDependent
    where TKey : notnull
    where TSourceKey : notnull
{
    readonly object access = new();
    IReadOnlyList<KeyValuePair<TKey, TValue>>? enumerationSnapshot;
    IReadOnlyList<TKey>? keysSnapshot;
    readonly Dictionary<TKey, List<TSourceKey>> claimantsByProjectedKey = new(equalityComparer);
    int duplicateClaims;
    bool faultsChanged = true;
    /// <summary>
    /// Whether this query is following a change of its source, during which it delivers a notification for each key it changes, so that a change its subscribers make to the source in the meantime waits until this one has been followed
    /// </summary>
    bool followingSourceChange;
    int nullKeys;
    bool passedOnResultChange;
    PropertyChangedEventHandler? observableExpressionPropertyChangedHandler;
    readonly Dictionary<TSourceKey, (IObservableExpression<KeyValuePair<TSourceKey, TSourceValue>, KeyValuePair<TKey, TValue>> ObservableExpression, Exception? CommittedFault, KeyValuePair<TKey, TValue> CommittedProjection)> observableExpressions = new(source.KeyComparer);
    /// <summary>
    /// The changes the source announced while this query was following another, in the order they were announced, made with the first of them
    /// </summary>
    Queue<NotifyDictionaryChangedEventArgs<TSourceKey, TSourceValue>>? pendingSourceChanges;
    /// <summary>
    /// Whether the query was let go of from within a change of the source on the thread following it, so that the observations it holds, and those the change goes on to make, are let go of once the change has been followed to its end rather than from under it
    /// </summary>
    bool releasePending;
    bool released;
    int reportedDuplicateClaims;
    int reportedNullKeys;
    readonly ObservableDictionary<TKey, TValue> result = new(equalityComparer);
    ObservableQuerySubscription? sourceSubscription;
    /// <summary>
    /// How deep the thread following a change of the source is within following it, with the lock held to change it
    /// </summary>
    int takingSource;
    IReadOnlyList<TValue>? valuesSnapshot;
    readonly EqualityComparer<TValue> valueEqualityComparer = EqualityComparer<TValue>.Default;

    internal readonly IEqualityComparer<TKey> EqualityComparer = equalityComparer;
    internal readonly Expression<Func<KeyValuePair<TSourceKey, TSourceValue>, KeyValuePair<TKey, TValue>>> KeyValuePairSelector = collectionObserver.Engine.Observable(keyValuePairSelector);

    public override TValue this[TKey key]
    {
        get
        {
            using (ObservedLock.Enter(access, this, LockKind.Access))
                return result[key];
        }
    }

    private protected override int CountAtInitialization =>
        result.Count;

    private protected override int CurrentCount
    {
        get
        {
            using (ObservedLock.Enter(access, this, LockKind.Access))
                return result.Count;
        }
    }

    internal override IEqualityComparer<TKey> KeyComparer =>
        EqualityComparer;

    public override IEnumerable<TKey> Keys
    {
        get
        {
            using (ObservedLock.Enter(access, this, LockKind.Access))
                return keysSnapshot ??= result.Keys.ToList().AsReadOnly();
        }
    }

    public override IEnumerable<TValue> Values
    {
        get
        {
            using (ObservedLock.Enter(access, this, LockKind.Access))
                return valuesSnapshot ??= result.Values.ToList().AsReadOnly();
        }
    }

    void ApplyProjectionWithAccess(TSourceKey sourceKey, KeyValuePair<TKey, TValue> projection, ObservableDictionary<TKey, TValue> into)
    {
        var key = projection.Key;
        if (key is null)
        {
            ++nullKeys;
            return;
        }
        scoped ref var claimants = ref Unsafe.NullRef<List<TSourceKey>?>();
        bool claimed;
        var noted = HousekeepingFaults.Noted;
        try
        {
            claimants = ref CollectionsMarshal.GetValueRefOrAddDefault(claimantsByProjectedKey, key, out claimed);
        }
        catch (Exception ex) when (HousekeepingFaults.Note(ex, ObserverFaultKind.ConsumerComparison, null, noted))
        {
            throw;
        }
        if (claimed)
        {
            claimants!.Add(sourceKey);
            ++duplicateClaims;
        }
        else
        {
            claimants = [sourceKey];
            DiscardSnapshots();
            passedOnResultChange = false;
            into.AddKeyed(key, projection.Value);
            if (ReferenceEquals(into, result) && !passedOnResultChange)
                AnnounceCountOfUnobservedChange();
        }
    }

    public override bool Contains(KeyValuePair<TKey, TValue> item)
    {
        using (ObservedLock.Enter(access, this, LockKind.Access))
            return result.Contains(item);
    }

    public override bool ContainsKey(TKey key)
    {
        using (ObservedLock.Enter(access, this, LockKind.Access))
            return result.ContainsKey(key);
    }

    public override void CopyTo(KeyValuePair<TKey, TValue>[] array, int arrayIndex)
    {
        using (ObservedLock.Enter(access, this, LockKind.Access))
            ((ICollection<KeyValuePair<TKey, TValue>>)result).CopyTo(array, arrayIndex);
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

    public override IEnumerator<KeyValuePair<TKey, TValue>> GetEnumerator()
    {
        using (ObservedLock.Enter(access, this, LockKind.Access))
            return (enumerationSnapshot ??= result.ToList().AsReadOnly()).GetEnumerator();
    }

    public override IReadOnlyList<KeyValuePair<TKey, TValue>> GetRange(IEnumerable<TKey> keys)
    {
        using (ObservedLock.Enter(access, this, LockKind.Access))
            return result.GetRange(keys);
    }

    /// <summary>
    /// Yields the one handler this query attaches to every observation it makes, since a method group converts to a new delegate at each conversion and this one is converted twice for every element
    /// </summary>
    PropertyChangedEventHandler ObservableExpressionPropertyChangedHandler =>
        observableExpressionPropertyChangedHandler ??= ObservableExpressionPropertyChanged;

    void ObservableExpressionPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        try
        {
            TakeObservationChange(sender, e);
        }
        catch (Exception ex) when (CutHearing(sourceSubscription, ex))
        {
            source.OweWhole(sourceSubscription!, ex);
        }
    }

    void TakeObservationChange(object? sender, PropertyChangedEventArgs e)
    {
        using var notificationDeferral = DeferNotificationsUntilMutationCompletes();
        if (sender is not IObservableExpression<KeyValuePair<TSourceKey, TSourceValue>, KeyValuePair<TKey, TValue>> observableExpression || e.PropertyName != nameof(IObservableExpression<,>.Evaluation))
            return;
        if (!TryEnterToTake(access, observableExpression, out var entered))
            return;
        using (entered)
        {
            if (released)
                return;
            var sourceKey = observableExpression.Argument.Key;
            ref var entry = ref observableExpressions.KeyedOrNull(sourceKey);
            if (Unsafe.IsNullRef(ref entry) || !ReferenceEquals(entry.ObservableExpression, observableExpression))
                return;
            var committed = entry;
            var (newFault, newProjection) = observableExpression.Evaluation;
            entry = (observableExpression, newFault, newProjection);
            var committedProjection = committed.CommittedProjection;
            var committedKey = committedProjection.Key;
            var newKey = newProjection.Key;
            var wasApplied = committed.CommittedFault is null;
            var isApplied = newFault is null;
            var keyIsUnchanged = committedKey is null ? newKey is null : newKey is not null && ConsumerKeyedTables.AreEqual(EqualityComparer, committedKey, newKey);
            var placementIsUnchanged = wasApplied == isApplied && keyIsUnchanged;
            if (placementIsUnchanged)
            {
                if (isApplied && newKey is not null && !ConsumerKeyedTables.AreEqual(valueEqualityComparer, committedProjection.Value, newProjection.Value) && IsFirstClaimantWithAccess(newKey, sourceKey))
                    SetInResultWithAccess(newKey, newProjection.Value);
            }
            else
            {
                if (wasApplied)
                    RetractProjectionWithAccess(sourceKey, committedProjection);
                if (isApplied)
                    ApplyProjectionWithAccess(sourceKey, newProjection, result);
            }
            if (!ReferenceEquals(committed.CommittedFault, newFault))
                faultsChanged = true;
            SetOperationFault();
        }
    }

    bool IsFirstClaimantWithAccess(TKey key, TSourceKey sourceKey) =>
        claimantsByProjectedKey.TryGetKeyed(key, out var claimants) && claimants.Count > 0 && ConsumerKeyedTables.AreEqual(source.KeyComparer, claimants[0], sourceKey);

    void ObserveSourceKeyValuePairWithAccess(KeyValuePair<TSourceKey, TSourceValue> sourceKeyValuePair, ObservableDictionary<TKey, TValue> into)
    {
        var observableExpression = ObserveForThis(KeyValuePairSelector, sourceKeyValuePair);
        observableExpression.PropertyChanged += ObservableExpressionPropertyChangedHandler;
        var (fault, projection) = observableExpression.Evaluation;
        if (fault is null)
            ApplyProjectionWithAccess(sourceKeyValuePair.Key, projection, into);
        else
            faultsChanged = true;
        observableExpressions.AddKeyed(sourceKeyValuePair.Key, (observableExpression, fault, projection));
    }

    private protected override void OnChangeObservationBegan(ObservableDictionaryChangeObservation observation)
    {
        switch (observation)
        {
            case ObservableDictionaryChangeObservation.BoxedDictionary:
                ((INotifyDictionaryChanged)result).DictionaryChanged += ResultDictionaryChangedBoxed;
                break;
            case ObservableDictionaryChangeObservation.Collection:
                result.CollectionChanged += ResultCollectionChanged;
                break;
            case ObservableDictionaryChangeObservation.Dictionary:
                result.DictionaryChanged += ResultDictionaryChanged;
                break;
        }
    }

    private protected override void OnChangeObservationEnded(ObservableDictionaryChangeObservation observation)
    {
        switch (observation)
        {
            case ObservableDictionaryChangeObservation.BoxedDictionary:
                ((INotifyDictionaryChanged)result).DictionaryChanged -= ResultDictionaryChangedBoxed;
                break;
            case ObservableDictionaryChangeObservation.Collection:
                result.CollectionChanged -= ResultCollectionChanged;
                break;
            case ObservableDictionaryChangeObservation.Dictionary:
                result.DictionaryChanged -= ResultDictionaryChanged;
                break;
        }
    }

    private protected override ObservableQuerySubscription? EvaluatedSource =>
        sourceSubscription;

    protected override void OnInitialization()
    {
        using var building = BuildWithoutHolding();
        Queue<object>? observationsHeard;
        using (ObservedLock.Enter(access, this, LockKind.Access))
        {
            foreach (var sourceKeyValuePair in source.TakeUpPairs(this, ref sourceSubscription, out _))
                ObserveSourceKeyValuePairWithAccess(sourceKeyValuePair, result);
            SetOperationFault();
            observationsHeard = sourceSubscription.Heard?.StopHearingObservations();
        }
        TakeObservationsHeard(observationsHeard, observation => ObservableExpressionPropertyChanged(observation, ObservableExpression.EvaluationPropertyChangedEventArgs));
        source.HoldToEndTakingUp(sourceSubscription);
    }

    void DiscardSnapshots()
    {
        enumerationSnapshot = null;
        keysSnapshot = null;
        valuesSnapshot = null;
    }

    void ResultCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        passedOnResultChange = true;
        OnCollectionChanged(e);
    }

    void ResultDictionaryChanged(object? sender, NotifyDictionaryChangedEventArgs<TKey, TValue> e)
    {
        passedOnResultChange = true;
        OnDictionaryChanged(e);
    }

    void ResultDictionaryChangedBoxed(object? sender, NotifyDictionaryChangedEventArgs<object?, object?> e)
    {
        passedOnResultChange = true;
        OnDictionaryChangedBoxed(e);
    }

    void RetractProjectionWithAccess(TSourceKey sourceKey, KeyValuePair<TKey, TValue> projection)
    {
        var key = projection.Key;
        if (key is null)
        {
            --nullKeys;
            return;
        }
        if (!claimantsByProjectedKey.TryGetKeyed(key, out var claimants))
            return;
        var sourceKeyComparer = source.KeyComparer;
        var claimantSpan = CollectionsMarshal.AsSpan(claimants);
        var claimantIndex = 0;
        while (claimantIndex < claimantSpan.Length && !ConsumerKeyedTables.AreEqual(sourceKeyComparer, claimantSpan[claimantIndex], sourceKey))
            ++claimantIndex;
        if (claimantIndex == claimantSpan.Length)
            return;
        claimants.RemoveAt(claimantIndex);
        if (claimants.Count == 0)
        {
            claimantsByProjectedKey.RemoveKeyed(key);
            DiscardSnapshots();
            passedOnResultChange = false;
            result.RemoveKeyed(key);
            if (!passedOnResultChange)
                AnnounceCountOfUnobservedChange();
            return;
        }
        --duplicateClaims;
        if (claimantIndex == 0 && observableExpressions.TryGetKeyed(claimants[0], out var promoted))
            SetInResultWithAccess(key, promoted.CommittedProjection.Value);
    }

    void SetInResultWithAccess(TKey key, TValue value)
    {
        DiscardSnapshots();
        result.SetKeyed(key, value);
    }

    /// <summary>
    /// Rebuilds the operation fault when what it describes has changed, which is only when a key's fault changed or the counts of null and duplicate keys moved, since rebuilding it otherwise would report a fault standing for the same reasons as a new one
    /// </summary>
    void SetOperationFault()
    {
        if (TryTakeOperationFaultWithAccess(out var fault))
            OperationFault = fault;
    }

    /// <summary>
    /// Takes the fault the query is to report, unless nothing it is made of has changed since it was last taken
    /// </summary>
    bool TryTakeOperationFaultWithAccess(out Exception? fault)
    {
        if (!faultsChanged && nullKeys == reportedNullKeys && duplicateClaims == reportedDuplicateClaims)
        {
            fault = null;
            return false;
        }
        faultsChanged = false;
        reportedNullKeys = nullKeys;
        reportedDuplicateClaims = duplicateClaims;
        var faultList = new FaultList();
        if (nullKeys > 0)
            faultList.AddRange(Enumerable.Range(0, nullKeys).Select(_ => ExceptionHelper.KeyNull));
        if (duplicateClaims > 0)
            faultList.AddRange(Enumerable.Range(0, duplicateClaims).Select(_ => ExceptionHelper.SameKeyAlreadyAdded));
        faultList.Check(source!);
        foreach (var (observableExpression, committedFault, _) in observableExpressions.Values)
            faultList.Check(observableExpression, committedFault);
        fault = faultList.Fault;
        return true;
    }

    void IObservableQueryDependent.OnDependencyDictionaryChanged(ObservableQuerySubscription subscription, object e) =>
        SourceDictionaryChanged((NotifyDictionaryChangedEventArgs<TSourceKey, TSourceValue>)e);

    void IObservableQueryDependent.OnDependencyPropertyChanged(ObservableQuerySubscription subscription, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(OperationFault))
        {
            using var changeHold = HoldOwnChanges();
            Exception? fault;
            using (ObservedLock.Enter(access, this, LockKind.Access))
            {
                if (released)
                    return;
                faultsChanged = true;
                TryTakeOperationFaultWithAccess(out fault);
            }
            OperationFault = fault;
        }
    }

    /// <summary>
    /// Ends following a change of the source on this thread, with the lock held; where the query was let go of from within it, as by a getter, it lets go of every observation it holds, the change's own among them, once the outermost following has ended
    /// </summary>
    void EndTakingSourceWithAccess()
    {
        if (--takingSource != 0 || !releasePending)
            return;
        releasePending = false;
        ExceptionDispatchInfo? thrown = null;
        ReleaseObservationsWithAccess(ref thrown);
        KeepWhileMutating(thrown);
    }

    /// <summary>
    /// Lets go of every observation the query holds, one whose letting go throws not keeping the others from being let go of, the first exception being kept in the place specified
    /// </summary>
    void ReleaseObservationsWithAccess(ref ExceptionDispatchInfo? thrown)
    {
        foreach (var (observableExpression, _, _) in observableExpressions.Values)
        {
            observableExpression.PropertyChanged -= ObservableExpressionPropertyChangedHandler;
            DisposePastAThrow(observableExpression, ref thrown);
        }
    }

    void SourceDictionaryChanged(NotifyDictionaryChangedEventArgs<TSourceKey, TSourceValue> e)
    {
        using var notificationDeferral = DeferNotificationsUntilMutationCompletes();
        if (followingSourceChange)
        {
            (pendingSourceChanges ??= new()).Enqueue(e);
            return;
        }
        using (ObservedLock.Enter(access, this, LockKind.Access))
            ++takingSource;
        followingSourceChange = true;
        try
        {
            FollowSourceChange(e);
            while (pendingSourceChanges is { Count: > 0 } pending)
                FollowSourceChange(pending.Dequeue());
        }
        finally
        {
            followingSourceChange = false;
            using (ObservedLock.EnterPastInterrupts(access, this, LockKind.Access))
                EndTakingSourceWithAccess();
        }
    }

    /// <summary>
    /// Follows a change of the source one key at a time, delivering the notification of each key before taking the next, so that a subscriber finds this query as each notification leaves it
    /// </summary>
    void FollowSourceChange(NotifyDictionaryChangedEventArgs<TSourceKey, TSourceValue> e)
    {
        if (e.Action is NotifyDictionaryChangedAction.Reset)
        {
            using (ObservedLock.Enter(access, this, LockKind.Access))
            {
                if (released)
                    return;
                faultsChanged = true;
                claimantsByProjectedKey.Clear();
                duplicateClaims = 0;
                nullKeys = 0;
                foreach (var (observableExpression, _, _) in observableExpressions.Values)
                {
                    observableExpression.PropertyChanged -= ObservableExpressionPropertyChangedHandler;
                    DisposeWhileMutating(observableExpression);
                }
                observableExpressions.Clear();

                pendingSourceChanges?.Clear();
                var newResult = new ObservableDictionary<TKey, TValue>(EqualityComparer);
                foreach (var sourceKeyValuePair in source.ReadHeldPairs(sourceSubscription))
                    ObserveSourceKeyValuePairWithAccess(sourceKeyValuePair, newResult);
                DiscardSnapshots();
                passedOnResultChange = false;
                result.ResetKeyed(newResult);
                if (!passedOnResultChange)
                    AnnounceCountOfUnobservedChange();

                claimantsByProjectedKey.TrimExcess();
                observableExpressions.TrimExcess();
                SetOperationFault();
            }
            return;
        }
        if (e.OldItems is { } oldItems)
            foreach (var keyValuePair in oldItems)
            {
                using (ObservedLock.Enter(access, this, LockKind.Access))
                {
                    if (released)
                        return;
                    if (!observableExpressions.RemoveKeyed(keyValuePair.Key!, out var committed))
                        continue;
                    if (committed.CommittedFault is null)
                        RetractProjectionWithAccess(keyValuePair.Key!, committed.CommittedProjection);
                    else
                        faultsChanged = true;
                    committed.ObservableExpression.PropertyChanged -= ObservableExpressionPropertyChangedHandler;
                    DisposeWhileMutating(committed.ObservableExpression);
                }
                RaiseNotificationsDeferredSoFar();
            }
        if (e.NewItems is { } newItems)
            foreach (var keyValuePair in newItems)
            {
                using (ObservedLock.Enter(access, this, LockKind.Access))
                {
                    if (released)
                        return;
                    ObserveSourceKeyValuePairWithAccess(keyValuePair, result);
                }
                RaiseNotificationsDeferredSoFar();
            }
        using (ObservedLock.Enter(access, this, LockKind.Access))
            if (!released)
                SetOperationFault();
    }

    private protected override void TearDown()
    {
        if (!TryEnterToTearDown(access, out var entered))
            return;
        ExceptionDispatchInfo? thrown = null;
        using (entered)
        {
            released = true;
            if (takingSource > 0)
                releasePending = true;
            else
                ReleaseObservationsWithAccess(ref thrown);
            source.UnsubscribeDictionaryDependent(sourceSubscription);
            result.CollectionChanged -= ResultCollectionChanged;
            ((INotifyDictionaryChanged)result).DictionaryChanged -= ResultDictionaryChangedBoxed;
            result.DictionaryChanged -= ResultDictionaryChanged;
        }
        thrown?.Throw();
    }

    public override string ToString() =>
        $"mapping {source} with {KeyValuePairSelector} and using {EqualityComparer}";

    public override bool TryGetValue(TKey key, out TValue value)
    {
        using (ObservedLock.Enter(access, this, LockKind.Access))
            return result.TryGetValue(key, out value);
    }
}
