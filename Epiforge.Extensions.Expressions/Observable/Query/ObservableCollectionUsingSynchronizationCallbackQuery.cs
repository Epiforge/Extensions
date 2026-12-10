namespace Epiforge.Extensions.Expressions.Observable.Query;

sealed class ObservableCollectionUsingSynchronizationCallbackQuery<TElement>(CollectionObserver collectionObserver, ObservableCollectionQuery<TElement> source, object context, CollectionSynchronizationCallback synchronizationCallback) :
    ObservableCollectionQuery<TElement>(collectionObserver),
    IObservableQueryDependent
{
    Action? applyPendingChangesAction;
    Action? applyPendingChangesInCallbackAction;
    ObservableRangeCollection<TElement>? elements;
    readonly ConcurrentQueue<(NotifyCollectionChangedEventArgs change, List<TElement>? reset)> pending = new();
    ObservableQuerySubscription? sourceSubscription;
    internal readonly object Context = context;
    internal readonly CollectionSynchronizationCallback SynchronizationCallback = synchronizationCallback;

    public override TElement this[int index] =>
        elements![index];

    private protected override int CurrentCount =>
        elements!.Count;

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
    /// Applies, within the callback, every change of the source not yet applied, in the order the source announced them
    /// </summary>
    void ApplyPendingChanges()
    {
        using var changeHold = HoldOwnChanges();
        while (pending.TryDequeue(out var next))
            Apply(next.change, next.reset);
    }

    /// <summary>
    /// Yields the one delegate this query hands on for applying its pending changes, since a method group converts to a new delegate at each conversion and this one is handed on for every change of the source
    /// </summary>
    Action ApplyPendingChangesAction =>
        applyPendingChangesAction ??= ApplyPendingChanges;

    /// <summary>
    /// Yields the one delegate this query defers for applying its pending changes within the callback, since a lambda capturing the query converts to a new delegate each time it is reached, which is once for every change of the source
    /// </summary>
    Action ApplyPendingChangesInCallbackAction =>
        applyPendingChangesInCallbackAction ??= () => SynchronizationCallback(this, Context, ApplyPendingChangesAction, true);

    void IObservableQueryDependent.OnDependencyCollectionChanged(ObservableQuerySubscription subscription, NotifyCollectionChangedEventArgs e)
    {
        pending.Enqueue((e, e.Action is NotifyCollectionChangedAction.Reset ? [.. source] : null));
        DeferUntilChangeLocksReleased(ApplyPendingChangesInCallbackAction);
    }

    void IObservableQueryDependent.OnDependencyPropertyChanged(ObservableQuerySubscription subscription, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(OperationFault))
            DeferUntilChangeLocksReleased(() => SynchronizationCallback(this, Context, () =>
            {
                using var changeHold = HoldOwnChanges();
                OperationFault = source.OperationFault;
            }, false));
    }

    public override string ToString() =>
        $"synchronizing {source} using callback";
}
