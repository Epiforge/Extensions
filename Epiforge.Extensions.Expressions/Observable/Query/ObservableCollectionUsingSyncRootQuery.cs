namespace Epiforge.Extensions.Expressions.Observable.Query;

sealed class ObservableCollectionUsingSyncRootQuery<TElement>(CollectionObserver collectionObserver, ObservableCollectionQuery<TElement> source, object syncRoot) :
    ObservableCollectionQuery<TElement>(collectionObserver),
    IObservableQueryDependent
{
    Action? applyPendingChangesAction;
    /// <summary>
    /// How many times applying a change has failed, each failure leaving what this query keeps out of step with its source; a pending change carries the count its change was heard under, and is passed over where a failure came since
    /// </summary>
    int defects;
    /// <summary>
    /// The count of failures the latest change was heard under, so that the first change heard after a failure is applied as a copy of the source
    /// </summary>
    int defectsHeard;
    ObservableRangeCollection<TElement>? elements;
    readonly ConcurrentQueue<(NotifyCollectionChangedEventArgs change, List<TElement>? reset, int defects, bool recovering)> pending = new();
    /// <summary>
    /// The count of failures the latest copy of the source applied to put this query right was heard under, so that the query is in step with its source, and shows its source's fault, only while this equals the count of failures
    /// </summary>
    int recovered;
    /// <summary>
    /// The number of the last change of the source taken or read, by which a change delivered out of the order the source made it is found
    /// </summary>
    long heardNumber;
    ObservableQuerySubscription? sourceSubscription;

    public override TElement this[int index] =>
        elements![index];

    private protected override int CurrentCount =>
        elements!.Count;

    public override object SyncRoot { get; } = syncRoot;

    private protected override bool IsSynchronizing =>
        true;

    protected override bool Dispose(bool disposing)
    {
        if (disposing)
        {
            var removedFromCache = source.QueryDisposed(this);
            if (removedFromCache)
            {
                source.UnsubscribeDependent(sourceSubscription);
                if (elements is not null)
                {
                    elements.CollectionChanged -= ElementsCollectionChanged;
                    ((INotifyPropertyChanged)elements).PropertyChanged -= ElementsPropertyChanged;
                }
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
        sourceSubscription = source.SubscribeDependent(this, true);
        do
            elements = new(source.ReadHeld());
        while (source.IsToBeReadAgain(sourceSubscription));
        heardNumber = source.ContentsNumber;
        OperationFault = source.OperationFault;
        elements.CollectionChanged += ElementsCollectionChanged;
        ((INotifyPropertyChanged)elements).PropertyChanged += ElementsPropertyChanged;
    }

    void ElementsCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e) =>
        OnOwnCollectionChanged(e);

    void ElementsPropertyChanged(object? sender, PropertyChangedEventArgs e) =>
        OnOwnCollectionPropertyChanged(e);

    /// <summary>
    /// Applies one change of the source to what this query keeps
    /// </summary>
    void Apply(NotifyCollectionChangedEventArgs e, List<TElement>? reset)
    {
        ObservableQuerySeams.Applying?.Invoke(this, e);
        using var steps = BeginStepsOfOwnCollection();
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
    /// Applies every change of the source not yet applied, in the order the source announced them, and then the change given, if any, where no failure came since it was heard, showing the source's fault again where one is a copy that puts the query right; where applying one throws, which only a defect of the library can cause, that is reported, the changes heard before it are passed over, and the query shows itself out of step until its next change is applied as a copy of the source
    /// </summary>
    void ApplyPending(NotifyCollectionChangedEventArgs? change, List<TElement>? reset, int heard, bool recovers)
    {
        using var changeHold = HoldOwnChanges();
        try
        {
            while (pending.TryDequeue(out var next))
                if (next.defects == Volatile.Read(ref defects))
                {
                    Apply(next.change, next.reset);
                    if (next.recovering)
                    {
                        recovered = next.defects;
                        OperationFault = source.OperationFault;
                        AnnounceWholeOwed();
                    }
                }
            if (change is not null && heard == Volatile.Read(ref defects))
            {
                Apply(change, reset);
                if (recovers)
                {
                    recovered = heard;
                    OperationFault = source.OperationFault;
                    AnnounceWholeOwed();
                }
            }
        }
        catch (Exception ex) when (CutHearing(sourceSubscription, ex))
        {
            Interlocked.Increment(ref defects);
            OweCopy(source, sourceSubscription!, ex);
            return;
        }
        catch (Exception ex) when (ex is not ThreadAbortException)
        {
            Interlocked.Increment(ref defects);
            Report(ex, ObserverFaultKind.LibraryDefect);
            OperationFault = ReportOutOfStep();
        }
    }

    /// <summary>
    /// Applies, while holding the lock, every change of the source not yet applied
    /// </summary>
    void ApplyPendingChanges()
    {
        using (ObservedLock.Enter(SyncRoot!, this, LockKind.SyncRoot))
            ApplyPending(null, null, 0, false);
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
        if (!PlaceSourceChange(source, DeliveringNumber, ref heardNumber, ref e))
            return;
        var heard = Volatile.Read(ref defects);
        var recovers = Interlocked.Exchange(ref defectsHeard, heard) != heard;
        if (recovers)
            e = new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Reset);
        if (e.Action != NotifyCollectionChangedAction.Reset && !NamesItsIndices(e))
            e = new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Reset);
        var reset = e.Action is NotifyCollectionChangedAction.Reset ? source.ReadHeld() : (List<TElement>?)null;
        if (HoldsOneChangeLock && Monitor.TryEnter(SyncRoot!))
        {
            try
            {
                ApplyPending(e, reset, heard, recovers);
            }
            finally
            {
                Monitor.Exit(SyncRoot!);
            }
            return;
        }
        pending.Enqueue((e, reset, heard, recovers));
        DeferUntilChangeLocksReleased(collectionObserver.Engine.Values, this, ApplyPendingChangesAction);
    }

    void IObservableQueryDependent.OnDependencyPropertyChanged(ObservableQuerySubscription subscription, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(OperationFault))
            DeferUntilChangeLocksReleased(collectionObserver.Engine.Values, this, () =>
            {
                using (ObservedLock.Enter(SyncRoot!, this, LockKind.SyncRoot))
                {
                    using var changeHold = HoldOwnChanges();
                    if (recovered == Volatile.Read(ref defects))
                        OperationFault = source.OperationFault;
                }
            });
    }

    public override string ToString() =>
        $"synchronizing {source} using {SyncRoot}";
}
