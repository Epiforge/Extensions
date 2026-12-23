namespace Epiforge.Extensions.Expressions.Observable.Query;

sealed class ObservableCollectionUsingSynchronizationCallbackQuery<TElement>(CollectionObserver collectionObserver, ObservableCollectionQuery<TElement> source, object context, CollectionSynchronizationCallback synchronizationCallback) :
    ObservableCollectionQuery<TElement>(collectionObserver),
    IObservableQueryDependent
{
    Action? applyPendingChangesAction;
    Action? applyPendingChangesInCallbackAction;
    ObservableRangeCollection<TElement>? elements;
    /// <summary>
    /// Whether the source's fault could not be delivered, so that the next delivery applies the source's fault as it is then
    /// </summary>
    int faultPending;
    readonly ConcurrentQueue<(NotifyCollectionChangedEventArgs change, List<TElement>? reset, int defects, bool recovering)> pending = new();
    /// <summary>
    /// How many times applying a change has failed, each failure leaving what this query keeps out of step with its source; a pending change carries the count its change was heard under, and is passed over where a failure came since
    /// </summary>
    int defects;
    /// <summary>
    /// The count of failures the latest change was heard under, so that the first change heard after a failure is delivered as a copy of the source
    /// </summary>
    int defectsHeard;
    /// <summary>
    /// The count of failures the latest copy of the source applied to put this query right was heard under, so that the query is in step with its source, and shows its source's fault, only while this equals the count of failures
    /// </summary>
    int recovered;
    /// <summary>
    /// The number of the last change of the source taken or read, by which a change delivered out of the order the source made it is found
    /// </summary>
    long heardNumber;
    ObservableQuerySubscription? sourceSubscription;
    internal readonly object Context = context;
    internal readonly CollectionSynchronizationCallback SynchronizationCallback = synchronizationCallback;

    public override TElement this[int index] =>
        elements![index];

    private protected override int CurrentCount =>
        elements!.Count;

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
    /// Applies, within the callback, every change of the source not yet applied, in the order the source announced them, and the source's fault where its delivery was refused; where applying one throws, which only a defect of the library can cause, that is reported, the changes heard before it are passed over, and the query shows itself out of step until its next delivery copies the source
    /// </summary>
    void ApplyPendingChanges()
    {
        TurnWaits.Reached(Context);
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
            return;
        }
        if (Interlocked.Exchange(ref faultPending, 0) != 0 && recovered == Volatile.Read(ref defects))
            OperationFault = source.OperationFault;
    }

    /// <summary>
    /// Yields the one delegate this query hands on for applying its pending changes, since a method group converts to a new delegate at each conversion and this one is handed on for every change of the source
    /// </summary>
    Action ApplyPendingChangesAction =>
        applyPendingChangesAction ??= HandingOff(ApplyPendingChanges);

    /// <summary>
    /// Yields the one delegate this query defers for applying its pending changes within the callback, since a lambda capturing the query converts to a new delegate each time it is reached, which is once for every change of the source
    /// </summary>
    Action ApplyPendingChangesInCallbackAction =>
        applyPendingChangesInCallbackAction ??= ApplyPendingChangesInCallback;

    /// <summary>
    /// Has the callback apply the query's pending changes; where it throws, what it threw is reported, and whatever it did not apply, an interrupt having cut it short or not, waits for the source's next change, as does everything where the thread is doing what is owed, whose user of the library could hold a lock the callback waits for another thread to take
    /// </summary>
    void ApplyPendingChangesInCallback()
    {
        if (OwedWork.IsDoing)
            return;
        try
        {
            using var waiting = TurnWaits.BeginOutside(Context);
            SynchronizationCallback(this, Context, ApplyPendingChangesAction, true);
        }
        catch (Exception ex) when (ex is not ThreadAbortException)
        {
            if (!OwedInterrupts.Owe(ex))
                ReportSynchronizationRefused(ex, SynchronizationCallback.Target);
        }
    }

    void IObservableQueryDependent.OnDependencyCollectionChanged(ObservableQuerySubscription subscription, NotifyCollectionChangedEventArgs e)
    {
        if (!PlaceSourceChange(source, DeliveringNumber, ref heardNumber, ref e))
            return;
        var heard = Volatile.Read(ref defects);
        var recovering = Interlocked.Exchange(ref defectsHeard, heard) != heard;
        if (recovering)
            e = new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Reset);
        if (e.Action != NotifyCollectionChangedAction.Reset && !NamesItsIndices(e))
            e = new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Reset);
        pending.Enqueue((e, e.Action is NotifyCollectionChangedAction.Reset ? source.ReadHeld() : null, heard, recovering));
        DeferUntilChangeLocksReleased(collectionObserver.Engine.Values, this, ApplyPendingChangesInCallbackAction);
    }

    void IObservableQueryDependent.OnDependencyPropertyChanged(ObservableQuerySubscription subscription, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(OperationFault))
            DeferUntilChangeLocksReleased(collectionObserver.Engine.Values, this, () =>
            {
                if (OwedWork.IsDoing)
                {
                    Volatile.Write(ref faultPending, 1);
                    return;
                }
                try
                {
                    using var waiting = TurnWaits.BeginOutside(Context);
                    SynchronizationCallback(this, Context, () => HandedOff(() =>
                    {
                        TurnWaits.Reached(Context);
                        using var changeHold = HoldOwnChanges();
                        if (recovered == Volatile.Read(ref defects))
                            OperationFault = source.OperationFault;
                    }), false);
                }
                catch (Exception ex) when (ex is not ThreadAbortException)
                {
                    Volatile.Write(ref faultPending, 1);
                    if (!OwedInterrupts.Owe(ex))
                        ReportSynchronizationRefused(ex, SynchronizationCallback.Target);
                }
            });
    }

    public override string ToString() =>
        $"synchronizing {source} using callback";
}
