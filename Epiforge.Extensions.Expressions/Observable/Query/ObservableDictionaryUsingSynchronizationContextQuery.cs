namespace Epiforge.Extensions.Expressions.Observable.Query;

sealed class ObservableDictionaryUsingSynchronizationContextQuery<TKey, TValue>(CollectionObserver collectionObserver, ObservableDictionaryQuery<TKey, TValue> source, SynchronizationContext synchronizationContext) :
    ObservableDictionaryQuery<TKey, TValue>(collectionObserver),
    IObservableQueryDependent
    where TKey : notnull
{
    Action? applyPendingChangesAction;
    Action? applyPendingChangesHandedOffAction;
    ObservableDictionary<TKey, TValue>? dictionary;
    /// <summary>
    /// Whether the source's fault could not be delivered, so that the next delivery applies the source's fault as it is then
    /// </summary>
    int faultPending;
    Action? sendPendingChangesAction;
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
    ObservableQuerySubscription? sourceSubscription;
    readonly ConcurrentQueue<(NotifyDictionaryChangedEventArgs<TKey, TValue> change, HeldPairs<TKey, TValue>? reset, int defects, bool recovering)> pending = new();
    internal readonly SynchronizationContext SynchronizationContext = synchronizationContext;

    public override TValue this[TKey key] =>
        LookUpOnContext(SynchronizationContext, () => dictionary![key]);

    internal override IEqualityComparer<TKey> KeyComparer =>
        source.KeyComparer;

    internal override IComparer<TKey>? KeyOrdering =>
        source.KeyOrdering;

    private protected override int CountAsAnnounced =>
        ReadOnContext(SynchronizationContext, () => base.CountAsAnnounced);

    private protected override int CountAtInitialization =>
        dictionary!.Count;

    private protected override int CurrentCount =>
        ReadOnContext(SynchronizationContext, () => dictionary!.Count);

    public override bool IsSynchronized =>
        true;

    public override IEnumerable<TKey> Keys =>
        ReadOnContext(SynchronizationContext, () => dictionary!.Keys.ToList().AsReadOnly());

    public override IEnumerable<TValue> Values =>
        ReadOnContext(SynchronizationContext, () => dictionary!.Values.ToList().AsReadOnly());

    public override bool Contains(KeyValuePair<TKey, TValue> item) =>
        LookUpOnContext(SynchronizationContext, () => dictionary!.Contains(item));

    public override bool ContainsKey(TKey key) =>
        LookUpOnContext(SynchronizationContext, () => dictionary!.ContainsKey(key));

    public override void CopyTo(KeyValuePair<TKey, TValue>[] array, int arrayIndex) =>
        ReadOnContext(SynchronizationContext, () => ((ICollection<KeyValuePair<TKey, TValue>>)dictionary!).CopyTo(array, arrayIndex));

    void DictionaryCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e) =>
        OnCollectionChanged(e);

    void DictionaryDictionaryChanged(object? sender, NotifyDictionaryChangedEventArgs<TKey, TValue> e) =>
        OnDictionaryChanged(e);

    void DictionaryDictionaryChangedBoxed(object? sender, NotifyDictionaryChangedEventArgs<object?, object?> e) =>
        OnDictionaryChangedBoxed(e);

    void DictionaryPropertyChanged(object? sender, PropertyChangedEventArgs e) =>
        OnPropertyChanged(e);

    private protected override bool IsSynchronizing =>
        true;

    protected override bool Dispose(bool disposing)
    {
        if (disposing)
        {
            var removedFromCache = source.QueryDisposed(this);
            if (removedFromCache)
            {
                source.UnsubscribeDictionaryDependent(sourceSubscription);
                if (dictionary is not null)
                {
                    dictionary.CollectionChanged -= DictionaryCollectionChanged;
                    ((INotifyDictionaryChanged)dictionary).DictionaryChanged -= DictionaryDictionaryChangedBoxed;
                    dictionary.DictionaryChanged -= DictionaryDictionaryChanged;
                    dictionary.PropertyChanged -= DictionaryPropertyChanged;
                }
                RemovedFromCache();
            }
            return removedFromCache;
        }
        return true;
    }

    public override IEnumerator<KeyValuePair<TKey, TValue>> GetEnumerator() =>
        ReadOnContext(SynchronizationContext, () => (IEnumerator<KeyValuePair<TKey, TValue>>)dictionary!.ToList().GetEnumerator());

    public override IReadOnlyList<KeyValuePair<TKey, TValue>> GetRange(IEnumerable<TKey> keys) =>
        LookUpOnContext(SynchronizationContext, () => dictionary!.GetRange(keys));

    protected override void OnInitialization()
    {
        using var changeHold = HoldChangesOf(source);
        sourceSubscription = source.SubscribeDictionaryDependent(this, true);
        Fill();
        source.EndTakingUp(sourceSubscription, eventArguments =>
        {
            if (eventArguments is NotifyDictionaryChangedEventArgs<TKey, TValue> { Action: NotifyDictionaryChangedAction.Reset })
                Fill();
            else if (eventArguments is NotifyDictionaryChangedEventArgs<TKey, TValue> change)
                Apply(change, null);
        });
        OperationFault = source.OperationFault;
        dictionary.CollectionChanged += DictionaryCollectionChanged;
        ((INotifyDictionaryChanged)dictionary).DictionaryChanged += DictionaryDictionaryChangedBoxed;
        dictionary.DictionaryChanged += DictionaryDictionaryChanged;
        dictionary.PropertyChanged += DictionaryPropertyChanged;
    }

    /// <summary>
    /// Makes the dictionary this query keeps, before anything listens to it, holding what the source holds
    /// </summary>
    [MemberNotNull(nameof(dictionary))]
    void Fill()
    {
#pragma warning disable IDE0028 // Simplify collection initialization
        dictionary = new(source.KeyComparer);
#pragma warning restore IDE0028 // Simplify collection initialization
        dictionary.AddRange(source.ReadHeldPairs(sourceSubscription));
    }

    /// <summary>
    /// Applies one change of the source to what this query keeps
    /// </summary>
    void Apply(NotifyDictionaryChangedEventArgs<TKey, TValue> e, HeldPairs<TKey, TValue>? reset)
    {
        ObservableQuerySeams.Applying?.Invoke(this, e);
        using var bounded = BoundDeliveryOfStep();
        switch (e.Action)
        {
            case NotifyDictionaryChangedAction.Add:
                dictionary!.AddRangeKeyed(e.NewItems);
                break;
            case NotifyDictionaryChangedAction.Remove:
                dictionary!.RemoveRangeKeyed(e.OldItems.Select(oldKeyValuePair => oldKeyValuePair.Key));
                break;
            case NotifyDictionaryChangedAction.Replace:
                dictionary!.ReplaceRangeKeyed(e.OldItems.Select(oldKeyValuePair => oldKeyValuePair.Key), e.NewItems);
                break;
            case NotifyDictionaryChangedAction.Reset:
                dictionary!.ResetKeyed(reset!);
                break;
        }
    }

    /// <summary>
    /// Applies, on the context's thread, every change of the source not yet applied, in the order the source announced them, and the source's fault where its delivery was refused; where applying one throws, which only a comparison of the consumer's or a defect of the library can cause, that is reported, the changes heard before it are passed over, and the query shows what the comparison threw, or itself out of step, until its next delivery copies the source
    /// </summary>
    void ApplyPendingChanges()
    {
        TurnWaits.Reached(SynchronizationContext);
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
            OperationFault = ReportApplyingFault(ex);
            return;
        }
        if (Interlocked.Exchange(ref faultPending, 0) != 0 && recovered == Volatile.Read(ref defects))
            OperationFault = source.OperationFault;
    }

    /// <summary>
    /// Yields the one delegate this query hands on for applying its pending changes, since a method group converts to a new delegate at each conversion and this one is handed on for every change of the source
    /// </summary>
    Action ApplyPendingChangesAction =>
        applyPendingChangesAction ??= ApplyPendingChanges;

    /// <summary>
    /// Yields the one delegate this query sends to the context for applying its pending changes there, as work of the library's own on a thread it was handed
    /// </summary>
    Action ApplyPendingChangesHandedOffAction =>
        applyPendingChangesHandedOffAction ??= () => HandedOff(SynchronizationContext, ApplyPendingChangesAction);

    /// <summary>
    /// Yields the one delegate this query defers for sending its pending changes to the context to be applied, since a lambda capturing the query converts to a new delegate each time it is reached, which is once for every change of the source
    /// </summary>
    Action SendPendingChangesAction =>
        sendPendingChangesAction ??= SendPendingChanges;

    /// <summary>
    /// Sends the query's pending changes to the context to be applied; where the context refuses, what it threw is reported and the changes wait for the next delivery
    /// </summary>
    void SendPendingChanges()
    {
        try
        {
            using var waiting = TurnWaits.BeginOutside(SynchronizationContext);
            ContextWork.Send(SynchronizationContext, ApplyPendingChangesHandedOffAction);
        }
        catch (Exception ex) when (ex is not ThreadAbortException)
        {
            if (!OweAgain(ex, SendPendingChanges))
                ReportSynchronizationRefused(ex, SynchronizationContext);
        }
    }

    void SourceDictionaryChanged(NotifyDictionaryChangedEventArgs<TKey, TValue> e)
    {
        var heard = Volatile.Read(ref defects);
        var recovering = Interlocked.Exchange(ref defectsHeard, heard) != heard;
        if (recovering)
            e = new NotifyDictionaryChangedEventArgs<TKey, TValue>(NotifyDictionaryChangedAction.Reset);
        var reset = e.Action is NotifyDictionaryChangedAction.Reset ? source.ReadHeld() : null;
        pending.Enqueue((e, reset, heard, recovering));
        if (SynchronizationContext == SynchronizationContext.Current)
            ApplyPendingChanges();
        else
            DeferUntilChangeLocksReleased(collectionObserver.Engine.Values, this, SendPendingChangesAction);
    }

    void IObservableQueryDependent.OnDependencyDictionaryChanged(ObservableQuerySubscription subscription, object e) =>
        SourceDictionaryChanged((NotifyDictionaryChangedEventArgs<TKey, TValue>)e);

    void IObservableQueryDependent.OnDependencyPropertyChanged(ObservableQuerySubscription subscription, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(OperationFault))
            return;
        void applyOperationFault()
        {
            TurnWaits.Reached(SynchronizationContext);
            using var changeHold = HoldOwnChanges();
            if (recovered == Volatile.Read(ref defects))
                OperationFault = source.OperationFault;
        }
        if (SynchronizationContext == SynchronizationContext.Current)
            applyOperationFault();
        else
            DeferUntilChangeLocksReleased(collectionObserver.Engine.Values, this, () =>
            {
                try
                {
                    using var waiting = TurnWaits.BeginOutside(SynchronizationContext);
                    ContextWork.Send(SynchronizationContext, () => HandedOff(SynchronizationContext, applyOperationFault));
                }
                catch (Exception ex) when (ex is not ThreadAbortException)
                {
                    Volatile.Write(ref faultPending, 1);
                    if (!OweAgain(ex, SendPendingChanges))
                        ReportSynchronizationRefused(ex, SynchronizationContext);
                }
            });
    }

    public override string ToString() =>
        $"synchronizing {source} using {SynchronizationContext}";

    public override bool TryGetValue(TKey key, out TValue value)
    {
        bool success;
        (success, value) = LookUpOnContext(SynchronizationContext, () => (dictionary!.TryGetValue(key, out var value), value));
        return success;
    }
}
