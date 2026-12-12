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
    internal readonly Expression<Func<KeyValuePair<TKey, TValue>, TElement>> Selector = selector;
    bool released;
    ObservableQuerySubscription? sourceSubscription;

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
        positionsByKey.Add(key, keysByPosition.Count);
        keysByPosition.Add(key);
        into.Add(element);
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
                    elements.CollectionChanged -= ElementsCollectionChanged;
                    ((INotifyPropertyChanged)elements).PropertyChanged -= ElementsPropertyChanged;
                }
                thrown?.Throw();
            }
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
        using var notificationDeferral = DeferNotificationsUntilMutationCompletes();
        if (sender is not IObservableExpression<KeyValuePair<TKey, TValue>, TElement> observableExpression || e.PropertyName != nameof(IObservableExpression<,>.Evaluation))
            return;
        using (ObservedLock.Enter(access, this, LockKind.Access))
        {
            if (released)
                return;
            var key = observableExpression.Argument.Key;
            if (!observableExpressions.TryGetValue(key, out var committed) || !ReferenceEquals(committed.ObservableExpression, observableExpression))
                return;
            var (newFault, newElement) = observableExpression.Evaluation;
            if (committed.CommittedFault is not null && newFault is null)
                AppendElementWithAccess(key, newElement, elements);
            else if (committed.CommittedFault is null && newFault is not null)
                RemoveElementWithAccess(key);
            else if (newFault is null && !elementComparer.Equals(committed.CommittedElement, newElement))
                ReplaceElementWithAccess(key, newElement);
            observableExpressions[key] = (observableExpression, newFault, newElement);
            if (FaultList.ExchangeKeyFault(OwnOperationFault, key, source.KeyComparer, committed.CommittedFault, newFault, out var newOperationFault))
                OperationFault = newOperationFault;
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
                var observableExpression = expressionObserver.ObserveWithoutOptimization(Selector, keyValuePair);
                observableExpression.PropertyChanged += ObservableExpressionPropertyChangedHandler;
                var (fault, element) = observableExpression.Evaluation;
                if (!faultList.Check(observableExpression))
                    AppendElementWithAccess(keyValuePair.Key, element, elements);
                observableExpressions.Add(keyValuePair.Key, (observableExpression, fault, element));
            }
            OperationFault = faultList.Fault;
            InheritOperationFault(source.OperationFault);
            sourceSubscription = source.SubscribeDictionaryDependent(this);
            elements.CollectionChanged += ElementsCollectionChanged;
            ((INotifyPropertyChanged)elements).PropertyChanged += ElementsPropertyChanged;
        }
    }

    void RemoveElementWithAccess(TKey key)
    {
        if (!positionsByKey.TryGetValue(key, out var position))
            return;
        positionsByKey.Remove(key);
        keysByPosition.RemoveAt(position);
        elements.RemoveAt(position);
        for (int i = position, ii = keysByPosition.Count; i < ii; ++i)
            positionsByKey[keysByPosition[i]] = i;
    }

    void ReplaceElementWithAccess(TKey key, TElement element)
    {
        if (positionsByKey.TryGetValue(key, out var position))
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
                InheritOperationFault(source.OperationFault);
        }
    }

    void SourceDictionaryChanged(NotifyDictionaryChangedEventArgs<TKey, TValue> e)
    {
        using var notificationDeferral = DeferNotificationsUntilMutationCompletes();
        using (ObservedLock.Enter(access, this, LockKind.Access))
        {
            if (released)
                return;
            var expressionObserver = collectionObserver.ExpressionObserver;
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
                foreach (var keyValuePair in source)
                {
                    var observableExpression = expressionObserver.ObserveWithoutOptimization(Selector, keyValuePair);
                    observableExpression.PropertyChanged += ObservableExpressionPropertyChangedHandler;
                    var (fault, element) = observableExpression.Evaluation;
                    if (!faultList.Check(observableExpression))
                        AppendElementWithAccess(keyValuePair.Key, element, newElements);
                    observableExpressions.Add(keyValuePair.Key, (observableExpression, fault, element));
                }
                elements.Reset(newElements);
                OperationFault = faultList.Fault;
            }
            else
            {
                FaultList? faultList = null;
                foreach (var keyValuePair in e.OldItems)
                {
                    if (!observableExpressions.TryGetValue(keyValuePair.Key, out var committed))
                        continue;
                    if (committed.CommittedFault is not null)
                    {
                        faultList ??= new FaultList(OwnOperationFault);
                        faultList.RemoveKey(keyValuePair.Key, source.KeyComparer);
                    }
                    else
                        RemoveElementWithAccess(keyValuePair.Key);
                    committed.ObservableExpression.PropertyChanged -= ObservableExpressionPropertyChangedHandler;
                    observableExpressions.Remove(keyValuePair.Key);
                    DisposeWhileMutating(committed.ObservableExpression);
                }
                foreach (var keyValuePair in e.NewItems)
                {
                    var observableExpression = expressionObserver.ObserveWithoutOptimization(Selector, keyValuePair);
                    observableExpression.PropertyChanged += ObservableExpressionPropertyChangedHandler;
                    var (fault, element) = observableExpression.Evaluation;
                    if (fault is not null)
                    {
                        faultList ??= new FaultList(OwnOperationFault);
                        faultList.Check(observableExpression);
                    }
                    else
                        AppendElementWithAccess(keyValuePair.Key, element, elements);
                    observableExpressions.Add(keyValuePair.Key, (observableExpression, fault, element));
                }
                if (faultList is not null)
                    OperationFault = faultList.Fault;
            }
        }
    }
}
