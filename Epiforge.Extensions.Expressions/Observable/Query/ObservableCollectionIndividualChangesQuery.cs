namespace Epiforge.Extensions.Expressions.Observable.Query;

sealed class ObservableCollectionIndividualChangesQuery<TElement> :
    ObservableCollectionQuery<TElement>,
    IObservableQueryDependent
{
    public ObservableCollectionIndividualChangesQuery(CollectionObserver collectionObserver, ObservableCollectionQuery<TElement> source) :
        base(collectionObserver)
    {
        access = new();
        elements = Logger is null ? new() : new(Logger);
        this.source = source;
    }

    readonly object access;
    IReadOnlyList<TElement>? enumerationSnapshot;
    readonly ObservableRangeCollection<TElement> elements;
    /// <summary>
    /// Whether this query is following a change of its source, during which it delivers a notification for each step it takes, so that a change its subscribers make to the source in the meantime waits until this one has been followed
    /// </summary>
    bool followingSourceChange;
    /// <summary>
    /// The number of the last change of the source taken or read, by which a change delivered out of the order the source made it is found
    /// </summary>
    long heardNumber;
    /// <summary>
    /// The changes the source announced while this query was following another, in the order they were announced, made with the first of them, each with the number it was delivered with
    /// </summary>
    Queue<(NotifyCollectionChangedEventArgs Change, long Number)>? pendingSourceChanges;
    readonly ObservableCollectionQuery<TElement> source;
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

    protected override bool Dispose(bool disposing)
    {
        if (disposing)
        {
            var removedFromCache = source.QueryDisposed(this);
            if (removedFromCache)
            {
                elements.CollectionChanged -= ElementsCollectionChanged;
                ((INotifyPropertyChanged)elements).PropertyChanged -= ElementsPropertyChanged;
                source.UnsubscribeDependent(sourceSubscription);
                RemovedFromCache();
            }
            return removedFromCache;
        }
        return true;
    }

    public override IEnumerator<TElement> GetEnumerator()
    {
        using (ObservedLock.Enter(access, this, LockKind.Access))
            return (enumerationSnapshot ??= elements.ToList().AsReadOnly()).GetEnumerator();
    }

    protected override void OnInitialization()
    {
        using var changeHold = HoldChangesOf(source);
        sourceSubscription = source.SubscribeDependent(this, true);
        do
            elements.Reset(source.ReadHeld());
        while (source.IsToBeReadAgain(sourceSubscription));
        elements.CollectionChanged += ElementsCollectionChanged;
        ((INotifyPropertyChanged)elements).PropertyChanged += ElementsPropertyChanged;
        InheritOperationFault(source.OperationFault);
        heardNumber = source.ContentsNumber;
    }

    void ElementsCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        enumerationSnapshot = null;
        OnCollectionChanged(e);
    }

    void ElementsPropertyChanged(object? sender, PropertyChangedEventArgs e) =>
        OnPropertyChanged(e);

    void IObservableQueryDependent.OnDependencyPropertyChanged(ObservableQuerySubscription subscription, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(OperationFault))
        {
            using var changeHold = HoldOwnChanges();
            InheritOperationFault(source.OperationFault);
        }
    }

    /// <summary>
    /// Follows a change of the source one element at a time, delivering the notification of each step before taking the next, so that a subscriber finds this query as each notification leaves it
    /// </summary>
    [SuppressMessage("Maintainability", "CA1502: Avoid excessive complexity")]
    void FollowSourceChange(NotifyCollectionChangedEventArgs e)
    {
        if (e.Action is NotifyCollectionChangedAction.Reset)
        {
            using (ObservedLock.Enter(access, this, LockKind.Access))
            {
                pendingSourceChanges?.Clear();
                elements.Reset(source.ReadHeld());
            }
            RaiseNotificationsDeferredSoFar();
        }
        else if (e.Action is NotifyCollectionChangedAction.Move)
        {
            var count = e.OldItems?.Count ?? 0;
            if (e.OldStartingIndex != e.NewStartingIndex && count > 0)
            {
                var movesForward = e.OldStartingIndex < e.NewStartingIndex;
                for (var i = 0; i < count; ++i)
                {
                    using (ObservedLock.Enter(access, this, LockKind.Access))
                        if (movesForward)
                            elements.Move(e.OldStartingIndex, e.NewStartingIndex + count - 1);
                        else
                            elements.Move(e.OldStartingIndex + i, e.NewStartingIndex + i);
                    RaiseNotificationsDeferredSoFar();
                }
            }
        }
        else if (e.Action is NotifyCollectionChangedAction.Replace && e.OldItems is { } replaceOldItems && replaceOldItems.Count > 0 && e.NewItems is { } replaceNewItems && replaceNewItems.Count > 0 && e.OldStartingIndex >= 0 && e.NewStartingIndex >= 0 && e.OldStartingIndex == e.NewStartingIndex)
        {
            var index = e.OldStartingIndex;
            for (int i = 0, ii = Math.Max(replaceOldItems.Count, replaceNewItems.Count); i < ii; ++i)
            {
                using (ObservedLock.Enter(access, this, LockKind.Access))
                {
                    if (i >= replaceOldItems.Count)
                        elements.Insert(index + i, (TElement)replaceNewItems[i]!);
                    else if (i >= replaceNewItems.Count)
                        elements.RemoveAt(replaceNewItems.Count + index);
                    else
                        elements[index + i] = (TElement)replaceNewItems[i]!;
                }
                RaiseNotificationsDeferredSoFar();
            }
        }
        else
        {
            if (e.OldItems is { } oldItems && e.OldStartingIndex >= 0)
            {
                var count = oldItems.Count;
                if (count > 0)
                    for (var i = 0; i < count; ++i)
                    {
                        using (ObservedLock.Enter(access, this, LockKind.Access))
                            elements.RemoveAt(e.OldStartingIndex);
                        RaiseNotificationsDeferredSoFar();
                    }
            }
            if (e.NewItems is { } newItems && e.NewStartingIndex >= 0)
            {
                var count = newItems.Count;
                if (count > 0)
                    for (var i = 0; i < count; ++i)
                    {
                        using (ObservedLock.Enter(access, this, LockKind.Access))
                            elements.Insert(e.NewStartingIndex + i, (TElement)newItems[i]!);
                        RaiseNotificationsDeferredSoFar();
                    }
            }
        }
    }

    /// <summary>
    /// Follows a change of the source in the order the source made it, as it is taken rather than as it is heard, so that a reset reads the source's contents as they stand when it is taken (see <see cref="ObservableQuery.PlaceSourceChange"/>)
    /// </summary>
    void TakeSourceChange(NotifyCollectionChangedEventArgs e, long number)
    {
        if (PlaceSourceChange(source, number, ref heardNumber, ref e))
            FollowSourceChange(e);
    }

    void IObservableQueryDependent.OnDependencyCollectionChanged(ObservableQuerySubscription subscription, NotifyCollectionChangedEventArgs e)
    {
        var number = DeliveringNumber;
        using var notificationDeferral = DeferNotificationsUntilMutationCompletes();
        if (e.Action != NotifyCollectionChangedAction.Reset && !NamesItsIndices(e))
            e = new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Reset);
        if (followingSourceChange)
        {
            (pendingSourceChanges ??= new()).Enqueue((e, number));
            return;
        }
        followingSourceChange = true;
        try
        {
            TakeSourceChange(e, number);
            while (pendingSourceChanges is { Count: > 0 } pending)
            {
                var (change, changeNumber) = pending.Dequeue();
                TakeSourceChange(change, changeNumber);
            }
        }
        finally
        {
            followingSourceChange = false;
        }
    }

    public override string ToString() =>
        $"individual changes to {source}";
}
