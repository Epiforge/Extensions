namespace Epiforge.Extensions.Expressions.Observable.Query;

sealed class ObservableCollectionUsingSynchronizationContextEventuallyQuery<TElement>(CollectionObserver collectionObserver, ObservableCollectionQuery<TElement> source, SynchronizationContext synchronizationContext) :
    ObservableCollectionQuery<TElement>(collectionObserver),
    IObservableQueryDependent
{
    SendOrPostCallback? applyOperationFaultCallback;
    SendOrPostCallback? drainCallback;
    Action? drainAction;
    Action? applyOperationFaultAction;
    /// <summary>
    /// Whether a drain is applying the pending changes, so that a drain posted meanwhile leaves them to it and none is applied out of order on a context which runs what is posted on several threads
    /// </summary>
    int draining;
    ObservableRangeCollection<TElement>? elements;
    /// <summary>
    /// Whether the source's fault could not be posted, so that the next drain applies the source's fault as it is then
    /// </summary>
    int faultPending;
    readonly ConcurrentQueue<(NotifyCollectionChangedEventArgs Change, List<TElement>? Reset, int Defects, bool Recovering, ShownValues<TElement> Shown)> pending = new();
    /// <summary>
    /// Whether this query has been let go of, so that it holds nothing any longer
    /// </summary>
    bool ended;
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
    /// <summary>
    /// What the library made of what this query shows and of what it is yet to show, held so that it is not disposed of before the change which takes it away is applied; replaced, as applying a change fails, before that failure is counted
    /// </summary>
    ShownValues<TElement>? shown;
    ObservableQuerySubscription? sourceSubscription;
    internal readonly SynchronizationContext SynchronizationContext = synchronizationContext;

    public override TElement this[int index] =>
        ReadOnContext(SynchronizationContext, () => elements![index]);

    private protected override int CountAsAnnounced =>
        ReadOnContext(SynchronizationContext, () => base.CountAsAnnounced);

    private protected override int CountAtInitialization =>
        elements!.Count;

    private protected override int CurrentCount =>
        ReadOnContext(SynchronizationContext, () => elements!.Count);

    internal override bool HasIndexerPenalty =>
        true;

    public override bool IsSynchronized =>
        true;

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
                Volatile.Write(ref ended, true);
                Volatile.Read(ref shown)?.End();
                RemovedFromCache();
            }
            return removedFromCache;
        }
        return true;
    }

    public override IEnumerator<TElement> GetEnumerator() =>
        ReadOnContext(SynchronizationContext, () => (IEnumerator<TElement>)elements!.ToList().GetEnumerator());

    protected override void OnInitialization()
    {
        using var changeHold = HoldChangesOf(source);
        sourceSubscription = source.SubscribeDependent(this, true);
        do
            elements = new(source.ReadHeld());
        while (source.IsToBeReadAgain(sourceSubscription));
        heardNumber = source.ContentsNumber;
        OperationFault = source.OperationFault;
        shown = new(collectionObserver.Engine.Values, this);
        shown.Show(elements);
        elements.CollectionChanged += ElementsCollectionChanged;
        ((INotifyPropertyChanged)elements).PropertyChanged += ElementsPropertyChanged;
    }

    void ElementsCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e) =>
        OnOwnCollectionChanged(e);

    void ElementsPropertyChanged(object? sender, PropertyChangedEventArgs e) =>
        OnOwnCollectionPropertyChanged(e);

    /// <summary>
    /// Goes on, as applying a change has failed, with holding what this query shows as it was left and nothing else, since the changes heard so far are passed over
    /// </summary>
    void ShowOnlyWhatIsShown()
    {
        var showing = new ShownValues<TElement>(collectionObserver.Engine.Values, this);
        showing.Show(elements);
        Interlocked.Exchange(ref shown, showing)!.End();
        if (Volatile.Read(ref ended))
            showing.End();
    }

    /// <summary>
    /// Yields what this query shows which a change takes away
    /// </summary>
    List<TElement>? Leaving(NotifyCollectionChangedEventArgs e) =>
        e.Action switch
        {
            NotifyCollectionChangedAction.Remove or NotifyCollectionChangedAction.Replace => [.. elements!.GetRange(e.OldStartingIndex, e.OldItems!.Count)],
            NotifyCollectionChangedAction.Reset => [.. elements!],
            _ => null
        };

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
    /// Applies, on the context, every change of the source not yet applied, in the order the source announced them, and the source's fault where posting it was refused; where applying one throws, which only a defect of the library can cause, that is reported, the changes heard before it are passed over, and the query shows itself out of step until its next change is posted as a copy of the source
    /// </summary>
    void ApplyPendingChanges()
    {
        using var changeHold = HoldOwnChanges();
        try
        {
            while (pending.TryDequeue(out var next))
                if (next.Defects != Volatile.Read(ref defects))
                {
                    if (next.Change.Action is not NotifyCollectionChangedAction.Move)
                        next.Shown.ShowNoLonger((IEnumerable?)next.Reset ?? next.Change.NewItems);
                }
                else
                {
                    var leaving = next.Shown.HoldsAny ? Leaving(next.Change) : null;
                    Apply(next.Change, next.Reset);
                    next.Shown.ShowNoLonger(leaving);
                    if (next.Recovering)
                    {
                        recovered = next.Defects;
                        OperationFault = source.OperationFault;
                        AnnounceWholeOwed();
                    }
                }
        }
        catch (Exception ex) when (CutHearing(sourceSubscription, ex))
        {
            ShowOnlyWhatIsShown();
            Interlocked.Increment(ref defects);
            OweCopy(source, sourceSubscription!, ex);
            return;
        }
        catch (Exception ex) when (ex is not ThreadAbortException)
        {
            ShowOnlyWhatIsShown();
            Interlocked.Increment(ref defects);
            Report(ex, ObserverFaultKind.LibraryDefect);
            OperationFault = ReportOutOfStep();
            return;
        }
        if (Interlocked.Exchange(ref faultPending, 0) != 0 && recovered == Volatile.Read(ref defects))
            OperationFault = source.OperationFault;
    }

    /// <summary>
    /// Applies the pending changes unless another drain is applying them, going around again where a change arrived as that one finished
    /// </summary>
    void Drain()
    {
        while (Interlocked.Exchange(ref draining, 1) == 0)
        {
            try
            {
                ApplyPendingChanges();
            }
            finally
            {
                Volatile.Write(ref draining, 0);
            }
            if (pending.IsEmpty)
                return;
        }
    }

    /// <summary>
    /// Posts a drain of the pending changes to the context; where the context refuses, what it threw is reported and the changes wait for the next post
    /// </summary>
    void PostDrain()
    {
        try
        {
            SynchronizationContext.Post(drainCallback ??= _ => HandedOff(SynchronizationContext, drainAction ??= Drain), null);
        }
        catch (Exception ex) when (ex is not ThreadAbortException)
        {
            if (!OweAgain(ex, PostDrain))
                ReportSynchronizationRefused(ex, SynchronizationContext);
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
        var reset = e.Action is NotifyCollectionChangedAction.Reset ? source.ReadHeld() : null;
        var showing = Volatile.Read(ref shown)!;
        if (e.Action is not NotifyCollectionChangedAction.Move)
            showing.Show((IEnumerable?)reset ?? e.NewItems);
        pending.Enqueue((e, reset, heard, recovering, showing));
        PostDrain();
    }

    void IObservableQueryDependent.OnDependencyPropertyChanged(ObservableQuerySubscription subscription, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(OperationFault))
            return;
        try
        {
            SynchronizationContext.Post(applyOperationFaultCallback ??= _ => HandedOff(SynchronizationContext, applyOperationFaultAction ??= () =>
            {
                using var changeHold = HoldOwnChanges();
                if (recovered == Volatile.Read(ref defects))
                    OperationFault = source.OperationFault;
            }), null);
        }
        catch (Exception ex) when (ex is not ThreadAbortException)
        {
            Volatile.Write(ref faultPending, 1);
            if (!OweAgain(ex, PostDrain))
                ReportSynchronizationRefused(ex, SynchronizationContext);
        }
    }

    public override string ToString() =>
        $"synchronizing {source} using {SynchronizationContext} eventually";
}
