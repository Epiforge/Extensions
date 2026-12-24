namespace Epiforge.Extensions.Expressions.Observable.Query;

sealed class ObservableDictionaryWhereQuery<TKey, TValue>(CollectionObserver collectionObserver, ObservableDictionaryQuery<TKey, TValue> source, Expression<Func<KeyValuePair<TKey, TValue>, bool>> predicate) :
    ObservableDictionaryQuery<TKey, TValue>(collectionObserver),
    IObservableQueryDependent
    where TKey : notnull
{
    readonly object access = new();
    IReadOnlyList<KeyValuePair<TKey, TValue>>? enumerationSnapshot;
    /// <summary>
    /// Whether this query is following a change of its source, during which it delivers a notification for each key it changes, so that a change its subscribers make to the source in the meantime waits until this one has been followed
    /// </summary>
    bool followingSourceChange;
    IReadOnlyList<TKey>? keysSnapshot;
    PropertyChangedEventHandler? observableExpressionPropertyChangedHandler;
    readonly Dictionary<TKey, (IObservableExpression<KeyValuePair<TKey, TValue>, bool> ObservableExpression, Exception? CommittedFault, bool IsIncluded)> observableExpressions = new(source.KeyComparer);
    /// <summary>
    /// The changes the source announced while this query was following another, in the order they were announced, made with the first of them
    /// </summary>
    Queue<NotifyDictionaryChangedEventArgs<TKey, TValue>>? pendingSourceChanges;
    /// <summary>
    /// Whether the query was let go of from within a change of the source on the thread following it, so that the observations it holds, and those the change goes on to make, are let go of once the change has been followed to its end rather than from under it
    /// </summary>
    bool releasePending;
    bool released;
    ObservableQuerySubscription? sourceSubscription;
    /// <summary>
    /// How deep the thread following a change of the source is within following it, with the lock held to change it
    /// </summary>
    int takingSource;
    readonly ObservableDictionary<TKey, TValue> result = new(source.KeyComparer);
    IReadOnlyList<TValue>? valuesSnapshot;
    internal readonly Expression<Func<KeyValuePair<TKey, TValue>, bool>> Predicate = collectionObserver.Engine.Observable(predicate);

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
        source.KeyComparer;

    internal override IComparer<TKey>? KeyOrdering =>
        source.KeyOrdering;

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
            var pairs = source.TakeUpPairs(this, ref sourceSubscription, out var sourceFault);
            var faultList = new FaultList();
            foreach (var keyValuePair in pairs)
            {
                var observableExpression = ObserveForThis(Predicate, keyValuePair);
                observableExpression.PropertyChanged += ObservableExpressionPropertyChangedHandler;
                var (fault, predicateResult) = observableExpression.Evaluation;
                var isIncluded = fault is null && predicateResult;
                if (!faultList.Check(observableExpression, fault) && isIncluded)
                    AddToResultWithAccess(keyValuePair.Key, keyValuePair.Value);
                observableExpressions.AddKeyed(keyValuePair.Key, (observableExpression, fault, isIncluded));
            }
            OperationFault = faultList.Fault;
            InheritOperationFault(sourceFault);
            result.PropertyChanging += ResultPropertyChanging;
            result.PropertyChanged += ResultPropertyChanged;
            observationsHeard = sourceSubscription.Heard?.StopHearingObservations();
        }
        TakeObservationsHeard(observationsHeard, observation => ObservableExpressionPropertyChanged(observation, ObservableExpression.EvaluationPropertyChangedEventArgs));
        source.HoldToEndTakingUp(sourceSubscription);
    }

    void AddToResultWithAccess(TKey key, TValue value)
    {
        DiscardSnapshots();
        result.AddKeyed(key, value);
    }

    void DiscardSnapshots()
    {
        enumerationSnapshot = null;
        keysSnapshot = null;
        valuesSnapshot = null;
    }

    void RemoveFromResultWithAccess(TKey key)
    {
        DiscardSnapshots();
        result.RemoveKeyed(key);
    }

    void ResetResultWithAccess(ObservableDictionary<TKey, TValue> newResult)
    {
        DiscardSnapshots();
        result.ResetKeyed(newResult);
    }

    void ResultCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e) =>
        OnCollectionChanged(e);

    void ResultDictionaryChanged(object? sender, NotifyDictionaryChangedEventArgs<TKey, TValue> e) =>
        OnDictionaryChanged(e);

    void ResultDictionaryChangedBoxed(object? sender, NotifyDictionaryChangedEventArgs<object?, object?> e) =>
        OnDictionaryChangedBoxed(e);

    void ResultPropertyChanged(object? sender, PropertyChangedEventArgs e) =>
        OnPropertyChanged(e);

    void ResultPropertyChanging(object? sender, PropertyChangingEventArgs e) =>
        OnPropertyChanging(e);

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
        if (sender is not IObservableExpression<KeyValuePair<TKey, TValue>, bool> observableExpression || e.PropertyName != nameof(IObservableExpression<,>.Evaluation))
            return;
        if (!TryEnterToTake(access, observableExpression, out var entered))
            return;
        using (entered)
        {
            if (released)
                return;
            var keyValuePair = observableExpression.Argument;
            var key = keyValuePair.Key;
            if (!observableExpressions.TryGetKeyed(key, out var committed) || !ReferenceEquals(committed.ObservableExpression, observableExpression))
                return;
            var (newFault, newPredicateResult) = observableExpression.Evaluation;
            var isIncluded = newFault is null && newPredicateResult;
            if (!committed.IsIncluded && isIncluded)
                AddToResultWithAccess(key, keyValuePair.Value);
            else if (committed.IsIncluded && !isIncluded)
                RemoveFromResultWithAccess(key);
            observableExpressions.SetKeyed(key, (observableExpression, newFault, isIncluded));
            if (FaultList.ExchangeKeyFault(OwnOperationFault, key, source.KeyComparer, committed.CommittedFault, newFault, out var newOperationFault))
                OperationFault = newOperationFault;
        }
    }

    void IObservableQueryDependent.OnDependencyDictionaryChanged(ObservableQuerySubscription subscription, object e) =>
        SourceDictionaryChanged((NotifyDictionaryChangedEventArgs<TKey, TValue>)e);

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

    void SourceDictionaryChanged(NotifyDictionaryChangedEventArgs<TKey, TValue> e)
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
    void FollowSourceChange(NotifyDictionaryChangedEventArgs<TKey, TValue> e)
    {
        if (e.Action is NotifyDictionaryChangedAction.Reset)
        {
            using (ObservedLock.Enter(access, this, LockKind.Access))
            {
                if (released)
                    return;
                foreach (var (observableExpression, _, _) in observableExpressions.Values)
                {
                    observableExpression.PropertyChanged -= ObservableExpressionPropertyChangedHandler;
                    DisposeWhileMutating(observableExpression);
                }
                observableExpressions.Clear();
                pendingSourceChanges?.Clear();
                var newResult = new ObservableDictionary<TKey, TValue>(source.KeyComparer);
                var faultList = new FaultList();
                foreach (var keyValuePair in source.ReadHeldPairs(sourceSubscription))
                {
                    var observableExpression = ObserveForThis(Predicate, keyValuePair);
                    observableExpression.PropertyChanged += ObservableExpressionPropertyChangedHandler;
                    var (fault, predicateResult) = observableExpression.Evaluation;
                    var isIncluded = fault is null && predicateResult;
                    if (!faultList.Check(observableExpression, fault) && isIncluded)
                        newResult.AddKeyed(keyValuePair.Key, keyValuePair.Value);
                    observableExpressions.AddKeyed(keyValuePair.Key, (observableExpression, fault, isIncluded));
                }
                ResetResultWithAccess(newResult);
                OperationFault = faultList.Fault;
            }
            return;
        }
        HashSet<TKey>? changedFaults = null;
        foreach (var keyValuePair in e.OldItems)
        {
            using (ObservedLock.Enter(access, this, LockKind.Access))
            {
                if (released)
                    return;
                var key = keyValuePair.Key;
                if (!observableExpressions.TryGetKeyed(key, out var committed))
                    continue;
                if (committed.CommittedFault is not null)
                    (changedFaults ??= new(source.KeyComparer)).AddKeyed(key);
                else if (committed.IsIncluded)
                    RemoveFromResultWithAccess(key);
                committed.ObservableExpression.PropertyChanged -= ObservableExpressionPropertyChangedHandler;
                DisposeWhileMutating(committed.ObservableExpression);
                observableExpressions.RemoveKeyed(key);
            }
            RaiseNotificationsDeferredSoFar();
        }
        foreach (var keyValuePair in e.NewItems)
        {
            using (ObservedLock.Enter(access, this, LockKind.Access))
            {
                if (released)
                    return;
                var key = keyValuePair.Key;
                var observableExpression = ObserveForThis(Predicate, keyValuePair);
                observableExpression.PropertyChanged += ObservableExpressionPropertyChangedHandler;
                var (fault, predicateResult) = observableExpression.Evaluation;
                var isIncluded = fault is null && predicateResult;
                if (fault is not null)
                    (changedFaults ??= new(source.KeyComparer)).AddKeyed(key);
                else if (isIncluded)
                    AddToResultWithAccess(key, keyValuePair.Value);
                observableExpressions.AddKeyed(key, (observableExpression, fault, isIncluded));
            }
            RaiseNotificationsDeferredSoFar();
        }
        if (changedFaults is not null)
            using (ObservedLock.Enter(access, this, LockKind.Access))
                if (!released)
                    TakeChangedFaultsWithAccess(changedFaults, e.NewItems);
    }

    /// <summary>
    /// Applies what a change of the source did to the faults of the keys specified, once each key has been announced, to the faults as they are by then and with the fault each key has by then, since a handler told of one key can have changed the fault of any other
    /// </summary>
    void TakeChangedFaultsWithAccess(HashSet<TKey> changedFaults, IReadOnlyList<KeyValuePair<TKey, TValue>> newItems)
    {
        var faultList = new FaultList(OwnOperationFault);
        faultList.RemoveKeys(changedFaults);
        foreach (var keyValuePair in newItems)
            if (changedFaults.ContainsKeyed(keyValuePair.Key) && observableExpressions.TryGetKeyed(keyValuePair.Key, out var committed))
                faultList.Check(committed.ObservableExpression, committed.CommittedFault);
        OperationFault = faultList.Fault;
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
            result.PropertyChanging -= ResultPropertyChanging;
            result.PropertyChanged -= ResultPropertyChanged;
        }
        RemovedFromCache();
        thrown?.Throw();
    }

    public override string ToString() =>
        $"{source} matching {Predicate}";

    public override bool TryGetValue(TKey key, out TValue value)
    {
        using (ObservedLock.Enter(access, this, LockKind.Access))
            return result.TryGetValue(key, out value);
    }
}
