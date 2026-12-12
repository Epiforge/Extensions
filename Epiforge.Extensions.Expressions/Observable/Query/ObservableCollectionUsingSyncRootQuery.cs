namespace Epiforge.Extensions.Expressions.Observable.Query;

sealed class ObservableCollectionUsingSyncRootQuery<TElement>(CollectionObserver collectionObserver, ObservableCollectionQuery<TElement> source, object syncRoot) :
    ObservableCollectionQuery<TElement>(collectionObserver),
    IObservableQueryDependent
{
    Action? applyPendingChangesAction;
    ObservableRangeCollection<TElement>? elements;
    readonly ConcurrentQueue<(NotifyCollectionChangedEventArgs change, List<TElement>? reset)> pending = new();
    ObservableQuerySubscription? sourceSubscription;

    public override TElement this[int index] =>
        elements![index];

    private protected override int CurrentCount =>
        elements!.Count;

    public override object SyncRoot { get; } = syncRoot;

    protected override bool Dispose(bool disposing)
    {
        if (disposing)
        {
            var removedFromCache = source.QueryDisposed(this);
            if (removedFromCache)
            {
                source.UnsubscribeDependent(sourceSubscription!);
                elements!.CollectionChanged -= ElementsCollectionChanged;
                ((INotifyPropertyChanged)elements!).PropertyChanged -= ElementsPropertyChanged;
                RemovedFromCache();
            }
            return removedFromCache;
        }
        return true;
    }

    public override IEnumerator<TElement> GetEnumerator() =>
        elements!.GetEnumerator();

    protected override void OnInitialization()
    {
        using var changeHold = HoldChangesOf(source);
        elements = new(source);
        sourceSubscription = source.SubscribeDependent(this);
        OperationFault = source.OperationFault;
        elements.CollectionChanged += ElementsCollectionChanged;
        ((INotifyPropertyChanged)elements).PropertyChanged += ElementsPropertyChanged;
    }

    void ElementsCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e) =>
        OnCollectionChanged(e);

    void ElementsPropertyChanged(object? sender, PropertyChangedEventArgs e) =>
        OnPropertyChanged(e);

    /// <summary>
    /// Applies one change of the source to what this query keeps
    /// </summary>
    void Apply(NotifyCollectionChangedEventArgs e, List<TElement>? reset)
    {
        switch (e.Action)
        {
            case NotifyCollectionChangedAction.Add:
                ListEdits.InsertAnnounced(elements!, e.NewStartingIndex, e.NewItems!);
                break;
            case NotifyCollectionChangedAction.Move:
                elements!.MoveRange(e.OldStartingIndex, e.NewStartingIndex, e.OldItems!.Count);
                break;
            case NotifyCollectionChangedAction.Remove:
                elements!.RemoveRange(e.OldStartingIndex, e.OldItems!.Count);
                break;
            case NotifyCollectionChangedAction.Replace:
                ListEdits.ReplaceAnnounced(elements!, e.OldStartingIndex, e.OldItems!, e.NewItems!);
                break;
            case NotifyCollectionChangedAction.Reset:
                elements!.Reset(reset!);
                break;
        }
    }

    /// <summary>
    /// Applies, while holding the lock, every change of the source not yet applied, in the order the source announced them
    /// </summary>
    void ApplyPendingChanges()
    {
        using (ObservedLock.Enter(SyncRoot!, this, LockKind.SyncRoot))
        {
            using var changeHold = HoldOwnChanges();
            while (pending.TryDequeue(out var next))
                Apply(next.change, next.reset);
        }
    }

    /// <summary>
    /// Yields the one delegate this query hands on for applying its pending changes, since a method group converts to a new delegate at each conversion and this one is handed on for every change of the source
    /// </summary>
    Action ApplyPendingChangesAction =>
        applyPendingChangesAction ??= ApplyPendingChanges;

    /// <remarks>
    /// Where the only change lock this thread holds is the source's, and the lock can be taken without waiting, the change is applied at once, after any still pending, since nothing waited and nothing the thread is handling is left to finish first; otherwise it waits in the queue until this thread holds no change lock
    /// </remarks>
    void IObservableQueryDependent.OnDependencyCollectionChanged(ObservableQuerySubscription subscription, NotifyCollectionChangedEventArgs e)
    {
        var reset = e.Action is NotifyCollectionChangedAction.Reset ? [.. source] : (List<TElement>?)null;
        if (HoldsOneChangeLock && Monitor.TryEnter(SyncRoot!))
        {
            try
            {
                using var changeHold = HoldOwnChanges();
                while (pending.TryDequeue(out var next))
                    Apply(next.change, next.reset);
                Apply(e, reset);
            }
            finally
            {
                Monitor.Exit(SyncRoot!);
            }
            return;
        }
        pending.Enqueue((e, reset));
        DeferUntilChangeLocksReleased(ApplyPendingChangesAction);
    }

    void IObservableQueryDependent.OnDependencyPropertyChanged(ObservableQuerySubscription subscription, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(OperationFault))
            DeferUntilChangeLocksReleased(() =>
            {
                using (ObservedLock.Enter(SyncRoot!, this, LockKind.SyncRoot))
                {
                    using var changeHold = HoldOwnChanges();
                    OperationFault = source.OperationFault;
                }
            });
    }

    public override string ToString() =>
        $"synchronizing {source} using {SyncRoot}";
}
