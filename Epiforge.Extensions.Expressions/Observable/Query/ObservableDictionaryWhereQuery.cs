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
    bool released;
    ObservableQuerySubscription? sourceSubscription;
    readonly ObservableDictionary<TKey, TValue> result = new(source.KeyComparer);
    IReadOnlyList<TValue>? valuesSnapshot;
    internal readonly Expression<Func<KeyValuePair<TKey, TValue>, bool>> Predicate = predicate;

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
            {
                ExceptionDispatchInfo? thrown = null;
                using (ObservedLock.Enter(access, this, LockKind.Access))
                {
                    released = true;
                    foreach (var (observableExpression, _, _) in observableExpressions.Values)
                    {
                        observableExpression.PropertyChanged -= ObservableExpressionPropertyChangedHandler;
                        DisposePastAThrow(observableExpression, ref thrown);
                    }
                    source.UnsubscribeDictionaryDependent(sourceSubscription!);
                    result.CollectionChanged -= ResultCollectionChanged;
                    ((INotifyDictionaryChanged)result).DictionaryChanged -= ResultDictionaryChangedBoxed;
                    result.DictionaryChanged -= ResultDictionaryChanged;
                    result.PropertyChanging -= ResultPropertyChanging;
                    result.PropertyChanged -= ResultPropertyChanged;
                }
                RemovedFromCache();
                thrown?.Throw();
            }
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

    protected override void OnInitialization()
    {
        using var changeHold = HoldChangesOf(source);
        using (ObservedLock.Enter(access, this, LockKind.Access))
        {
            var faultList = new FaultList();
            var expressionObserver = collectionObserver.ExpressionObserver;
            foreach (var keyValuePair in source)
            {
                var observableExpression = expressionObserver.ObserveWithoutOptimization(Predicate, keyValuePair);
                observableExpression.PropertyChanged += ObservableExpressionPropertyChangedHandler;
                var (fault, predicateResult) = observableExpression.Evaluation;
                var isIncluded = fault is null && predicateResult;
                if (!faultList.Check(observableExpression) && isIncluded)
                    AddToResultWithAccess(keyValuePair.Key, keyValuePair.Value);
                observableExpressions.Add(keyValuePair.Key, (observableExpression, fault, isIncluded));
            }
            OperationFault = faultList.Fault;
            InheritOperationFault(source.OperationFault);
            sourceSubscription = source.SubscribeDictionaryDependent(this);
            result.PropertyChanging += ResultPropertyChanging;
            result.PropertyChanged += ResultPropertyChanged;
        }
    }

    void AddToResultWithAccess(TKey key, TValue value)
    {
        DiscardSnapshots();
        result.Add(key, value);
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
        result.Remove(key);
    }

    void ResetResultWithAccess(ObservableDictionary<TKey, TValue> newResult)
    {
        DiscardSnapshots();
        result.Reset(newResult);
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
        using var notificationDeferral = DeferNotificationsUntilMutationCompletes();
        if (sender is not IObservableExpression<KeyValuePair<TKey, TValue>, bool> observableExpression || e.PropertyName != nameof(IObservableExpression<,>.Evaluation))
            return;
        using (ObservedLock.Enter(access, this, LockKind.Access))
        {
            if (released)
                return;
            var keyValuePair = observableExpression.Argument;
            var key = keyValuePair.Key;
            if (!observableExpressions.TryGetValue(key, out var committed) || !ReferenceEquals(committed.ObservableExpression, observableExpression))
                return;
            var (newFault, newPredicateResult) = observableExpression.Evaluation;
            var isIncluded = newFault is null && newPredicateResult;
            if (!committed.IsIncluded && isIncluded)
                AddToResultWithAccess(key, keyValuePair.Value);
            else if (committed.IsIncluded && !isIncluded)
                RemoveFromResultWithAccess(key);
            observableExpressions[key] = (observableExpression, newFault, isIncluded);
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
                InheritOperationFault(source.OperationFault);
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
        }
    }

    /// <summary>
    /// Follows a change of the source one key at a time, delivering the notification of each key before taking the next, so that a subscriber finds this query as each notification leaves it
    /// </summary>
    void FollowSourceChange(NotifyDictionaryChangedEventArgs<TKey, TValue> e)
    {
        var expressionObserver = collectionObserver.ExpressionObserver;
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
                foreach (var keyValuePair in source)
                {
                    var observableExpression = expressionObserver.ObserveWithoutOptimization(Predicate, keyValuePair);
                    observableExpression.PropertyChanged += ObservableExpressionPropertyChangedHandler;
                    var (fault, predicateResult) = observableExpression.Evaluation;
                    var isIncluded = fault is null && predicateResult;
                    if (!faultList.Check(observableExpression) && isIncluded)
                        newResult.Add(keyValuePair.Key, keyValuePair.Value);
                    observableExpressions.Add(keyValuePair.Key, (observableExpression, fault, isIncluded));
                }
                ResetResultWithAccess(newResult);
                OperationFault = faultList.Fault;
            }
            return;
        }
        FaultList? keyFaultList = null;
        foreach (var keyValuePair in e.OldItems)
        {
            using (ObservedLock.Enter(access, this, LockKind.Access))
            {
                if (released)
                    return;
                var key = keyValuePair.Key;
                if (!observableExpressions.TryGetValue(key, out var committed))
                    continue;
                if (committed.CommittedFault is not null)
                {
                    keyFaultList ??= new FaultList(OwnOperationFault);
                    keyFaultList.RemoveKey(key, source.KeyComparer);
                }
                else if (committed.IsIncluded)
                    RemoveFromResultWithAccess(key);
                committed.ObservableExpression.PropertyChanged -= ObservableExpressionPropertyChangedHandler;
                DisposeWhileMutating(committed.ObservableExpression);
                observableExpressions.Remove(key);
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
                var observableExpression = expressionObserver.ObserveWithoutOptimization(Predicate, keyValuePair);
                observableExpression.PropertyChanged += ObservableExpressionPropertyChangedHandler;
                var (fault, predicateResult) = observableExpression.Evaluation;
                var isIncluded = fault is null && predicateResult;
                if (fault is not null)
                {
                    keyFaultList ??= new FaultList(OwnOperationFault);
                    keyFaultList.Check(observableExpression);
                }
                else if (isIncluded)
                    AddToResultWithAccess(key, keyValuePair.Value);
                observableExpressions.Add(key, (observableExpression, fault, isIncluded));
            }
            RaiseNotificationsDeferredSoFar();
        }
        if (keyFaultList is not null)
            using (ObservedLock.Enter(access, this, LockKind.Access))
                if (!released)
                    OperationFault = keyFaultList.Fault;
    }

    public override string ToString() =>
        $"{source} matching {Predicate}";

    public override bool TryGetValue(TKey key, out TValue value)
    {
        using (ObservedLock.Enter(access, this, LockKind.Access))
            return result.TryGetValue(key, out value);
    }
}
