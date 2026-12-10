namespace Epiforge.Extensions.Expressions.Observable.Query;

sealed class ObservableCollectionUsingSynchronizationCallbackEventuallyQuery<TElement>(CollectionObserver collectionObserver, ObservableCollectionQuery<TElement> source, object context, CollectionSynchronizationCallback synchronizationCallback) :
    ObservableCollectionQuery<TElement>(collectionObserver),
    IObservableQueryDependent
{
    AsyncProducerConsumerQueue<NotifyCollectionChangedEventArgs>? currentPendingCollectionChangedEvents;
    [SuppressMessage("Usage", "CA2213: Disposable fields should be disposed")]
    CancellationTokenSource? currentResetCancellationTokenSource;
    [SuppressMessage("Usage", "CA2213: Disposable fields should be disposed")]
    readonly CancellationTokenSource disposedCancellationTokenSource = new();
    ObservableRangeCollection<TElement>? elements;
    readonly ConcurrentQueue<AsyncProducerConsumerQueue<NotifyCollectionChangedEventArgs>> pendingCollectionChangedEventsQueue = new();
    readonly ConcurrentQueue<CancellationTokenSource> resetCancellationTokenSources = new();
    readonly ConcurrentQueue<List<TElement>> resetElementsQueue = new();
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
                disposedCancellationTokenSource.Cancel();
                disposedCancellationTokenSource.Dispose();
                while (resetCancellationTokenSources.TryDequeue(out var resetCancellationTokenSource))
                    resetCancellationTokenSource.Dispose();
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
        currentPendingCollectionChangedEvents = new();
        pendingCollectionChangedEventsQueue.Enqueue(currentPendingCollectionChangedEvents);
        currentResetCancellationTokenSource = new();
        resetCancellationTokenSources.Enqueue(currentResetCancellationTokenSource);
        elements = new(source);
        sourceSubscription = source.SubscribeDependent(this);
        OperationFault = source.OperationFault;
        elements.CollectionChanged += ElementsCollectionChanged;
        ((INotifyPropertyChanged)elements).PropertyChanged += ElementsPropertyChanged;
        Task.Run(SynchronizationAsync);
    }

    void ElementsCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e) =>
        OnCollectionChanged(e);

    void ElementsPropertyChanged(object? sender, PropertyChangedEventArgs e) =>
        OnPropertyChanged(e);

    void IObservableQueryDependent.OnDependencyCollectionChanged(ObservableQuerySubscription subscription, NotifyCollectionChangedEventArgs e)
    {
        if (e.Action is NotifyCollectionChangedAction.Reset)
        {
            resetElementsQueue.Enqueue(source.ToList());
            currentPendingCollectionChangedEvents = new();
            pendingCollectionChangedEventsQueue.Enqueue(currentPendingCollectionChangedEvents);
            var previousResetCancellationTokenSource = currentResetCancellationTokenSource;
            currentResetCancellationTokenSource = new();
            resetCancellationTokenSources.Enqueue(currentResetCancellationTokenSource);
            previousResetCancellationTokenSource!.Cancel();
        }
        else
            currentPendingCollectionChangedEvents!.Enqueue(e);
    }

    void IObservableQueryDependent.OnDependencyPropertyChanged(ObservableQuerySubscription subscription, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(OperationFault))
        {
            using var changeHold = HoldOwnChanges();
            OperationFault = source.OperationFault;
        }
    }

    async Task SynchronizationAsync()
    {
        var disposedCancellationToken = disposedCancellationTokenSource.Token;
        while (pendingCollectionChangedEventsQueue.TryDequeue(out var pendingCollectionChangeEvents) && resetCancellationTokenSources.TryDequeue(out var resetCancellationTokenSource))
            using (resetCancellationTokenSource)
            {
                try
                {
                    using var linkedCancellationTokenSource = CancellationTokenSource.CreateLinkedTokenSource(resetCancellationTokenSource.Token, disposedCancellationToken);
                    while (true)
                    {
                        var e = await pendingCollectionChangeEvents.DequeueAsync(linkedCancellationTokenSource.Token).ConfigureAwait(false);
                        SynchronizationCallback(this, Context, () =>
                        {
                            using var changeHold = HoldOwnChanges();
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
                            }
                        }, true);
                    }
                }
                catch (OperationCanceledException)
                {
                    if (disposedCancellationToken.IsCancellationRequested)
                        return;
                    resetElementsQueue.TryDequeue(out var resetElements);
                    SynchronizationCallback(this, Context, () =>
                    {
                        using var changeHold = HoldOwnChanges();
                        elements!.Reset(resetElements!);
                    }, true);
                }
            }
    }

    public override string ToString() =>
        $"synchronizing {source} using callback eventually";
}
