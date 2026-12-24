namespace Epiforge.Extensions.Expressions.Observable.Query;

sealed class ObservableDictionaryToCollectionQuery<TElement, TKey, TValue>(CollectionObserver collectionObserver, ObservableDictionaryQuery<TKey, TValue> source, Expression<Func<KeyValuePair<TKey, TValue>, TElement>> selector) :
    ObservableCollectionQuery<TElement>(collectionObserver),
    IObservableQueryDependent
    where TKey : notnull
{
    readonly object access = new();
    readonly EqualityComparer<TElement> elementComparer = EqualityComparer<TElement>.Default;
    readonly ObservableRangeCollection<TElement> elements = [];
    readonly List<TKey> keysByPosition = [];
    PropertyChangedEventHandler? observableExpressionPropertyChangedHandler;
    readonly Dictionary<TKey, (IObservableExpression<KeyValuePair<TKey, TValue>, TElement> ObservableExpression, Exception? CommittedFault, TElement CommittedElement)> observableExpressions = new(source.KeyComparer);
    readonly Dictionary<TKey, int> positionsByKey = new(source.KeyComparer);
    internal readonly Expression<Func<KeyValuePair<TKey, TValue>, TElement>> Selector = collectionObserver.Engine.Observable(selector);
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

    public override TElement this[int index]
    {
        get
        {
            using (ObservedLock.Enter(access, this, LockKind.Access))
                return elements[index];
        }
    }

    private protected override int CountAtInitialization =>
        elements.Count;

    private protected override int CurrentCount
    {
        get
        {
            using (ObservedLock.Enter(access, this, LockKind.Access))
                return elements.Count;
        }
    }

    void AppendElementWithAccess(TKey key, TElement element, IList<TElement> into)
    {
        positionsByKey.AddKeyed(key, keysByPosition.Count);
        keysByPosition.Add(key);
        into.Add(element);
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

    void ElementsCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e) =>
        OnCollectionChanged(e);

    void ElementsPropertyChanged(object? sender, PropertyChangedEventArgs e) =>
        OnPropertyChanged(e);

    public override IEnumerator<TElement> GetEnumerator()
    {
        using (ObservedLock.Enter(access, this, LockKind.Access))
        {
            var snapshot = new List<TElement>(elements.Count);
            for (int i = 0, ii = elements.Count; i < ii; ++i)
                snapshot.Add(elements[i]);
            return snapshot.GetEnumerator();
        }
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
        if (sender is not IObservableExpression<KeyValuePair<TKey, TValue>, TElement> observableExpression || e.PropertyName != nameof(IObservableExpression<,>.Evaluation))
            return;
        if (!TryEnterToTake(access, observableExpression, out var entered))
            return;
        using (entered)
        {
            if (released)
                return;
            var key = observableExpression.Argument.Key;
            if (!observableExpressions.TryGetKeyed(key, out var committed) || !ReferenceEquals(committed.ObservableExpression, observableExpression))
                return;
            var (newFault, newElement) = observableExpression.Evaluation;
            if (committed.CommittedFault is not null && newFault is null)
                AppendElementWithAccess(key, newElement, elements);
            else if (committed.CommittedFault is null && newFault is not null)
                RemoveElementWithAccess(key);
            else if (newFault is null && !ConsumerKeyedTables.AreEqual(elementComparer, committed.CommittedElement, newElement))
                ReplaceElementWithAccess(key, newElement);
            observableExpressions.SetKeyed(key, (observableExpression, newFault, newElement));
            if (FaultList.ExchangeKeyFault(OwnOperationFault, key, source.KeyComparer, committed.CommittedFault, newFault, out var newOperationFault))
                OperationFault = newOperationFault;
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
                var observableExpression = ObserveForThis(Selector, keyValuePair);
                observableExpression.PropertyChanged += ObservableExpressionPropertyChangedHandler;
                var (fault, element) = observableExpression.Evaluation;
                if (!faultList.Check(observableExpression, fault))
                    AppendElementWithAccess(keyValuePair.Key, element, elements);
                observableExpressions.AddKeyed(keyValuePair.Key, (observableExpression, fault, element));
            }
            OperationFault = faultList.Fault;
            InheritOperationFault(sourceFault);
            elements.CollectionChanged += ElementsCollectionChanged;
            ((INotifyPropertyChanged)elements).PropertyChanged += ElementsPropertyChanged;
            observationsHeard = sourceSubscription.Heard?.StopHearingObservations();
        }
        TakeObservationsHeard(observationsHeard, observation => ObservableExpressionPropertyChanged(observation, ObservableExpression.EvaluationPropertyChangedEventArgs));
        source.HoldToEndTakingUp(sourceSubscription);
    }

    void RemoveElementWithAccess(TKey key)
    {
        if (!positionsByKey.TryGetKeyed(key, out var position))
            return;
        positionsByKey.RemoveKeyed(key);
        keysByPosition.RemoveAt(position);
        elements.RemoveAt(position);
        for (int i = position, ii = keysByPosition.Count; i < ii; ++i)
            positionsByKey.SetKeyed(keysByPosition[i], i);
    }

    void ReplaceElementWithAccess(TKey key, TElement element)
    {
        if (positionsByKey.TryGetKeyed(key, out var position))
            elements[position] = element;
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
        using (ObservedLock.Enter(access, this, LockKind.Access))
        {
            if (released)
                return;
            ++takingSource;
            try
            {
                FollowSourceChangeWithAccess(e);
            }
            finally
            {
                EndTakingSourceWithAccess();
            }
        }
    }

    void FollowSourceChangeWithAccess(NotifyDictionaryChangedEventArgs<TKey, TValue> e)
    {
        if (e.Action is NotifyDictionaryChangedAction.Reset)
        {
            foreach (var (observableExpression, _, _) in observableExpressions.Values)
            {
                observableExpression.PropertyChanged -= ObservableExpressionPropertyChangedHandler;
                DisposeWhileMutating(observableExpression);
            }
            observableExpressions.Clear();
            keysByPosition.Clear();
            positionsByKey.Clear();
            var newElements = new List<TElement>();
            var faultList = new FaultList();
            foreach (var keyValuePair in source.ReadHeldPairs(sourceSubscription))
            {
                var observableExpression = ObserveForThis(Selector, keyValuePair);
                observableExpression.PropertyChanged += ObservableExpressionPropertyChangedHandler;
                var (fault, element) = observableExpression.Evaluation;
                if (!faultList.Check(observableExpression, fault))
                    AppendElementWithAccess(keyValuePair.Key, element, newElements);
                observableExpressions.AddKeyed(keyValuePair.Key, (observableExpression, fault, element));
            }
            elements.Reset(newElements);
            OperationFault = faultList.Fault;
        }
        else
        {
            FaultList? faultList = null;
            foreach (var keyValuePair in e.OldItems)
            {
                if (!observableExpressions.TryGetKeyed(keyValuePair.Key, out var committed))
                    continue;
                if (committed.CommittedFault is not null)
                {
                    faultList ??= new FaultList(OwnOperationFault);
                    faultList.RemoveKey(keyValuePair.Key, source.KeyComparer);
                }
                else
                    RemoveElementWithAccess(keyValuePair.Key);
                committed.ObservableExpression.PropertyChanged -= ObservableExpressionPropertyChangedHandler;
                observableExpressions.RemoveKeyed(keyValuePair.Key);
                DisposeWhileMutating(committed.ObservableExpression);
            }
            foreach (var keyValuePair in e.NewItems)
            {
                var observableExpression = ObserveForThis(Selector, keyValuePair);
                observableExpression.PropertyChanged += ObservableExpressionPropertyChangedHandler;
                var (fault, element) = observableExpression.Evaluation;
                if (fault is not null)
                {
                    faultList ??= new FaultList(OwnOperationFault);
                    faultList.Check(observableExpression, fault);
                }
                else
                    AppendElementWithAccess(keyValuePair.Key, element, elements);
                observableExpressions.AddKeyed(keyValuePair.Key, (observableExpression, fault, element));
            }
            if (faultList is not null)
                OperationFault = faultList.Fault;
        }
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
            elements.CollectionChanged -= ElementsCollectionChanged;
            ((INotifyPropertyChanged)elements).PropertyChanged -= ElementsPropertyChanged;
        }
        thrown?.Throw();
    }
}
