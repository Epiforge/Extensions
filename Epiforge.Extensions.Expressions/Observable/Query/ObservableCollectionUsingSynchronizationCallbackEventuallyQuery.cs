namespace Epiforge.Extensions.Expressions.Observable.Query;

sealed class ObservableCollectionUsingSynchronizationCallbackEventuallyQuery<TElement>(CollectionObserver collectionObserver, ObservableCollectionQuery<TElement> source, object context, CollectionSynchronizationCallback synchronizationCallback) :
    ObservableCollectionQuery<TElement>(collectionObserver),
    IObservableQueryDependent,
    IThreadPoolWorkItem
{
    Action? applyHeldAction;
    /// <summary>
    /// Whether this query has been let go of, so that it holds nothing any longer
    /// </summary>
    bool ended;
    /// <summary>
    /// How many times applying a change has failed, each failure leaving what this query keeps out of step with its source; a held change carries the count its change was heard under, and is passed over where a failure came since
    /// </summary>
    int defects;
    /// <summary>
    /// The count of failures the latest change was heard under, so that the first change heard after a failure is taken as a reset to a copy of the source
    /// </summary>
    int defectsHeard;
    /// <summary>
    /// The count of failures the latest copy of the source applied to put this query right was heard under, so that the query is in step with its source, and shows its source's fault, only while this equals the count of failures
    /// </summary>
    int recovered;
    /// <summary>
    /// The changes, and the copies of the source for resets, the drain took and has yet to have applied, in order, each with the count of failures it was heard under and, for a copy, whether it puts right a query out of step; applying takes them from here as it runs, so that what is held is not shared with the drain while it is applied
    /// </summary>
    readonly ConcurrentQueue<(NotifyCollectionChangedEventArgs Change, List<TElement>? Reset, int Defects, bool Recovering, ShownValues<TElement> Shown)> held = new();
    /// <summary>
    /// Whether a thread of the pool is delivering what is pending, so that another asked to meanwhile leaves it to that one and no change is delivered out of order
    /// </summary>
    int draining;
    /// <summary>
    /// Whether what <see cref="held"/> holds is owed a delivery, since an interrupt of the thread of the pool cut the last one short
    /// </summary>
    int owesDelivery;
    /// <summary>
    /// How many deliveries in a row an interrupt has cut short, so that one which every delivery throws, though no thread is interrupted, is reported after so many rather than tried again for good
    /// </summary>
    int cutsInARow;
    /// <summary>
    /// The first interrupt of the deliveries <see cref="cutsInARow"/> counts, reported once one goes through, so that interrupts met on the pool are told of once, rather than lost
    /// </summary>
    ThreadInterruptedException? interruptCut;
    ObservableRangeCollection<TElement>? elements;
    /// <summary>
    /// What flowed with the thread which made this query, which each delivery is made in
    /// </summary>
    ExecutionContext? flowing;
    /// <summary>
    /// The changes of the source heard and not yet delivered, in order, each as <see cref="held"/> holds it; a plain queue, so that no interrupt of a thread which hears a change leaves the next one waiting
    /// </summary>
    readonly ConcurrentQueue<(NotifyCollectionChangedEventArgs Change, List<TElement>? Reset, int Defects, bool Recovering, ShownValues<TElement> Shown)> pending = new();
    bool released;
    /// <summary>
    /// The number of the last change of the source taken or read, by which a change delivered out of the order the source made it is found
    /// </summary>
    long heardNumber;
    /// <summary>
    /// What the library made of what this query shows and of what it is yet to show, held so that it is not disposed of before the change which takes it away is applied; replaced, as applying a change fails, before that failure is counted
    /// </summary>
    ShownValues<TElement>? shown;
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
                Volatile.Write(ref released, true);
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
        elements!.GetEnumerator();

    protected override void OnInitialization()
    {
        using var changeHold = HoldChangesOf(source);
        flowing = ExecutionContext.Capture();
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
        QueueDrain();
    }

    void IObservableQueryDependent.OnDependencyPropertyChanged(ObservableQuerySubscription subscription, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(OperationFault))
        {
            using var changeHold = HoldOwnChanges();
            if (recovered == Volatile.Read(ref defects))
                OperationFault = source.OperationFault;
        }
    }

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
    /// Applies the changes and copies the drain holds, in order, passing over those heard before a failure since; where applying one throws, which only a defect of the library can cause, that is reported and the query shows itself out of step until its next change is taken as a reset to a copy of the source
    /// </summary>
    void ApplyHeld()
    {
        using var changeHold = HoldOwnChanges();
        try
        {
            while (held.TryDequeue(out var next))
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
        }
    }

    /// <summary>
    /// Has the callback apply what the drain holds, at once or later and on any thread, yielding whether the drain may go on: not where an interrupt ended the callback, which leaves what is held owed a delivery, unless one has ended so many deliveries in a row, which is reported and leaves what is held for the next change of the source, since an interrupt every delivery meets is no interrupt of a thread anyone owns; anything else it throws is reported and the drain goes on, whatever was not applied being held for the next delivery
    /// </summary>
    bool Deliver()
    {
        try
        {
            using (OwedInterrupts.BeginConsumersCode())
                SynchronizationCallback(this, Context, applyHeldAction ??= HandingOff(ApplyHeld), true);
        }
        catch (ThreadInterruptedException ex) when (++cutsInARow >= 64)
        {
            cutsInARow = 0;
            interruptCut = null;
            ReportSynchronizationRefused(new InvalidOperationException("The synchronization callback threw an interrupt 64 deliveries in a row, so delivering was given up until the source next changes", ex), SynchronizationCallback.Target);
            return true;
        }
        catch (ThreadInterruptedException ex)
        {
            interruptCut ??= ex;
            Interlocked.Exchange(ref owesDelivery, 1);
            return false;
        }
        catch (Exception ex) when (ex is not ThreadAbortException)
        {
            ReportSynchronizationRefused(ex, SynchronizationCallback.Target);
        }
        if (cutsInARow != 0)
        {
            Report(new InvalidOperationException($"An interrupt of a thread of the pool cut {cutsInARow} {(cutsInARow == 1 ? "delivery" : "deliveries")} short in a row before one went through, so it was met there rather than set again on the thread, whose next wait could be the pool's own", interruptCut), ObserverFaultKind.Interrupt);
            interruptCut = null;
        }
        cutsInARow = 0;
        return true;
    }

    /// <summary>
    /// Delivers each pending change by itself, in order, unless another thread is doing so, going around again where a change arrived as that one finished; where an interrupt cuts a delivery short, the thread of the pool, which has nobody to tell of it, takes it and leaves the rest to a fresh drain
    /// </summary>
    void Drain()
    {
        while (Interlocked.Exchange(ref draining, 1) == 0)
        {
            var isCut = false;
            try
            {
                while (!Volatile.Read(ref released))
                {
                    if (pending.TryDequeue(out var next))
                        OwedInterrupts.Leaf((held, next), static holding => holding.held.Enqueue(holding.next));
                    else if (Interlocked.Exchange(ref owesDelivery, 0) == 0)
                        break;
                    if (!Deliver())
                    {
                        isCut = true;
                        break;
                    }
                }
            }
            finally
            {
                Interlocked.Exchange(ref draining, 0);
            }
            if (isCut)
            {
                QueueDrain();
                return;
            }
            if (Volatile.Read(ref released) || pending.IsEmpty)
                return;
        }
    }

    void IThreadPoolWorkItem.Execute() =>
        OwedInterrupts.HandedOff(this, static query => query.DrainOnThePool(), false, this);

    /// <summary>
    /// Drains on the thread of the pool this query was queued to, taking an interrupt which cuts the drain short and queuing a fresh drain
    /// </summary>
    void DrainOnThePool()
    {
        try
        {
            if (flowing is { } context)
                ExecutionContext.Run(context, static query => ((ObservableCollectionUsingSynchronizationCallbackEventuallyQuery<TElement>)query!).Drain(), this);
            else
                Drain();
        }
        catch (ThreadInterruptedException interrupt)
        {
            OwedInterrupts.Owe(interrupt);
            QueueDrain();
        }
        catch (Exception ex) when (ex is not ThreadAbortException)
        {
            Report(ex, ObserverFaultKind.LibraryDefect);
        }
    }

    /// <summary>
    /// Has a thread of the pool deliver what is pending, which is owed where an interrupt kept it from being asked to
    /// </summary>
    void QueueDrain()
    {
        try
        {
            ThreadPool.UnsafeQueueUserWorkItem(this, false);
        }
        catch (ThreadInterruptedException ex) when (OweAgain(ex, QueueDrain))
        {
        }
    }

    public override string ToString() =>
        $"synchronizing {source} using callback eventually";
}
