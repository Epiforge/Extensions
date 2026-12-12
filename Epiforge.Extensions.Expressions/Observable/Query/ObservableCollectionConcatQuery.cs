namespace Epiforge.Extensions.Expressions.Observable.Query;

sealed class ObservableCollectionConcatQuery<TElement>(CollectionObserver collectionObserver, ObservableCollectionQuery<TElement> first, IObservableCollectionQuery<TElement> second) :
    ObservableCollectionQuery<TElement>(collectionObserver),
    IObservableQueryDependent
{
#if IS_NET_9_0_OR_GREATER
    readonly Lock access = new();
#else
    readonly object access = new();
#endif
    int count;
    int firstCount;
    ObservableQuerySubscription? firstSubscription;
    ObservableCollectionQueryReadOnlyList<TElement>? observedSecond;
    int secondCount;
    ObservableQuerySubscription? secondSubscription;

    [SuppressMessage("Usage", "CA2213: Disposable fields should be disposed")]
    internal readonly IObservableCollectionQuery<TElement> Second = second;

    public override TElement this[int index]
    {
        get
        {
            int offset;
            using (ObservedLock.Enter(access, this, LockKind.Access))
                offset = firstCount;
            return index >= offset ? SecondContents[index - offset] : first[index];
        }
    }

    private protected override int CurrentCount =>
        count;

    internal override bool ChangesThroughOthers =>
        true;

    internal override bool HasIndexerPenalty =>
        true;

    /// <summary>
    /// Gets what this query reads of its second operand, which is its observation of that operand where the operand is not a query of this library
    /// </summary>
    IReadOnlyList<TElement> SecondContents =>
        (IReadOnlyList<TElement>?)observedSecond ?? Second;

    ObservableQuery? SecondQuery =>
        Second switch
        {
            ObservableQuery query => query,
            ScopedObservableCollectionQuery<TElement> scoped => scoped.query,
            _ => observedSecond
        };

    internal override void CollectChangeLocks(List<ObservableQuery> queries)
    {
        first.CollectChangeLocks(queries);
        SecondQuery?.CollectChangeLocks(queries);
        queries.Add(this);
    }

    protected override bool Dispose(bool disposing)
    {
        if (disposing)
        {
            var removedFromCache = first.QueryDisposed(this);
            if (removedFromCache)
            {
                first.UnsubscribeDependent(firstSubscription!);
                if (observedSecond is { } observed)
                {
                    observed.UnsubscribeDependent(secondSubscription!);
                    Second.PropertyChanged -= SecondPropertyChanged;
                    observed.Dispose();
                }
                else
                    ((ObservableQuery)Second).UnsubscribeDependent(secondSubscription!);
                RemovedFromCache();
            }
            return removedFromCache;
        }
        return true;
    }

    void FirstCollectionChanged(NotifyCollectionChangedEventArgs e)
    {
        using (ObservedLock.Enter(access, this, LockKind.Access))
        {
            if (e.Action is NotifyCollectionChangedAction.Reset)
                firstCount = first.Count;
            else
                firstCount += (e.NewItems?.Count ?? 0) - (e.OldItems?.Count ?? 0);
            if (e.Action is not NotifyCollectionChangedAction.Move)
                count = firstCount + secondCount;
            OnCollectionChanged(e);
        }
    }

    public override IEnumerator<TElement> GetEnumerator() =>
        first.Concat(SecondContents).GetEnumerator();

    void IObservableQueryDependent.OnDependencyCollectionChanged(ObservableQuerySubscription subscription, NotifyCollectionChangedEventArgs e)
    {
        using var changeHold = HoldOwnChanges();
        using (ObservedLock.Enter(access, this, LockKind.Access))
        {
            if (subscription == firstSubscription)
                FirstCollectionChanged(e);
            else
                SecondCollectionChanged(e);
        }
    }

    void IObservableQueryDependent.OnDependencyPropertyChanged(ObservableQuerySubscription subscription, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(OperationFault))
        {
            using var changeHold = HoldOwnChanges();
            SetOperationFault();
        }
    }

    protected override void OnInitialization()
    {
        if (Second is not ObservableQuery)
            observedSecond = collectionObserver.GetObservableCollectionQuery(Second);
        using var changeHold = HoldChangesOf(first, SecondQuery);
        using (ObservedLock.Enter(access, this, LockKind.Access))
        {
            firstCount = first.Count;
            secondCount = SecondContents.Count;
            count = firstCount + secondCount;
            firstSubscription = first.SubscribeDependent(this);
            secondSubscription = SecondQuery!.SubscribeDependent(this);
            if (observedSecond is not null)
                Second.PropertyChanged += SecondPropertyChanged;
        }
    }

    void SecondCollectionChanged(NotifyCollectionChangedEventArgs e)
    {
        using (ObservedLock.Enter(access, this, LockKind.Access))
        {
            if (e.Action is NotifyCollectionChangedAction.Reset)
                secondCount = SecondContents.Count;
            else
                secondCount += (e.NewItems?.Count ?? 0) - (e.OldItems?.Count ?? 0);
            if (e.Action is not NotifyCollectionChangedAction.Move)
                count = firstCount + secondCount;
            OnCollectionChanged(e.Action switch
            {
                NotifyCollectionChangedAction.Add => new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Add, e.NewItems, firstCount + e.NewStartingIndex),
                NotifyCollectionChangedAction.Move => new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Move, e.NewItems, firstCount + e.NewStartingIndex, firstCount + e.OldStartingIndex),
                NotifyCollectionChangedAction.Remove => new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Remove, e.OldItems, firstCount + e.OldStartingIndex),
                NotifyCollectionChangedAction.Replace => new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Replace, e.NewItems!, e.OldItems!, firstCount + e.NewStartingIndex),
                NotifyCollectionChangedAction.Reset => new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Reset),
                _ => throw new NotSupportedException($"collection changed action {e.Action} is not supported"),
            });
        }
    }

    void SecondPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(IObservableCollectionQuery<>.OperationFault))
        {
            using var changeHold = HoldOwnChanges();
            SetOperationFault();
        }
    }

    void SetOperationFault()
    {
        var faultList = new FaultList();
        faultList.Check(first);
        faultList.Check(Second);
        OperationFault = faultList.Fault;
    }

    public override string ToString() =>
        $"concatenation of {first} and {Second}";
}
