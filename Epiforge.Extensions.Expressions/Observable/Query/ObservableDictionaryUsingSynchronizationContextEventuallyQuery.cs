namespace Epiforge.Extensions.Expressions.Observable.Query;

sealed class ObservableDictionaryUsingSynchronizationContextEventuallyQuery<TKey, TValue>(CollectionObserver collectionObserver, ObservableDictionaryQuery<TKey, TValue> source, SynchronizationContext synchronizationContext) :
    ObservableDictionaryQuery<TKey, TValue>(collectionObserver),
    IObservableQueryDependent
    where TKey : notnull
{
    SendOrPostCallback? applyOperationFaultCallback;
    SendOrPostCallback? drainCallback;
    Action? drainAction;
    Action? applyOperationFaultAction;
    /// <summary>
    /// Whether a drain is applying the pending changes, so that a drain posted meanwhile leaves them to it and none is applied out of order on a context which runs what is posted on several threads
    /// </summary>
    int draining;
    /// <summary>
    /// Whether the source's fault could not be posted, so that the next drain applies the source's fault as it is then
    /// </summary>
    int faultPending;
    readonly ConcurrentQueue<(NotifyDictionaryChangedEventArgs<TKey, TValue> Change, HeldPairs<TKey, TValue>? Reset, int Defects, bool Recovering, ShownValues<KeyValuePair<TKey, TValue>> Shown)> pending = new();
    ObservableDictionary<TKey, TValue>? dictionary;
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
    /// What the library made of what this query shows and of what it is yet to show, held so that it is not disposed of before the change which takes it away is applied; replaced, as applying a change fails, before that failure is counted
    /// </summary>
    ShownValues<KeyValuePair<TKey, TValue>>? shown;
    ObservableQuerySubscription? sourceSubscription;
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
                Volatile.Write(ref ended, true);
                Volatile.Read(ref shown)?.End();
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
        shown = new(collectionObserver.Engine.Values, this);
        shown.Show(dictionary);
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
    /// Goes on, as applying a change has failed, with holding what this query shows as it was left and nothing else, since the changes heard so far are passed over
    /// </summary>
    void ShowOnlyWhatIsShown()
    {
        var showing = new ShownValues<KeyValuePair<TKey, TValue>>(collectionObserver.Engine.Values, this);
        showing.Show(dictionary);
        Interlocked.Exchange(ref shown, showing)!.End();
        if (Volatile.Read(ref ended))
            showing.End();
    }

    /// <summary>
    /// Yields what this query shows which a change takes away
    /// </summary>
    List<KeyValuePair<TKey, TValue>>? Leaving(NotifyDictionaryChangedEventArgs<TKey, TValue> e)
    {
        var noted = HousekeepingFaults.Noted;
        try
        {
            return e.Action switch
            {
                NotifyDictionaryChangedAction.Remove or NotifyDictionaryChangedAction.Replace => [.. dictionary!.GetRange(e.OldItems.Select(oldKeyValuePair => oldKeyValuePair.Key).Where(dictionary.ContainsKey))],
                NotifyDictionaryChangedAction.Reset => [.. dictionary!],
                _ => null
            };
        }
        catch (Exception ex) when (HousekeepingFaults.Note(ex, ObserverFaultKind.ConsumerComparison, null, noted))
        {
            throw;
        }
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
    /// Applies, on the context, every change of the source not yet applied, in the order the source announced them, and the source's fault where posting it was refused; where applying one throws, which only a comparison of the consumer's or a defect of the library can cause, that is reported, the changes heard before it are passed over, and the query shows what the comparison threw, or itself out of step, until its next change is posted as a copy of the source
    /// </summary>
    void ApplyPendingChanges()
    {
        using var changeHold = HoldOwnChanges();
        try
        {
            while (pending.TryDequeue(out var next))
                if (next.Defects != Volatile.Read(ref defects))
                    next.Shown.ShowNoLonger((IEnumerable?)next.Reset ?? next.Change.NewItems);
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
            OperationFault = ReportApplyingFault(ex);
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

    void SourceDictionaryChanged(NotifyDictionaryChangedEventArgs<TKey, TValue> e)
    {
        var heard = Volatile.Read(ref defects);
        var recovering = Interlocked.Exchange(ref defectsHeard, heard) != heard;
        if (recovering)
            e = new NotifyDictionaryChangedEventArgs<TKey, TValue>(NotifyDictionaryChangedAction.Reset);
        var reset = e.Action is NotifyDictionaryChangedAction.Reset ? source.ReadHeld() : null;
        var showing = Volatile.Read(ref shown)!;
        showing.Show((IEnumerable?)reset ?? e.NewItems);
        pending.Enqueue((e, reset, heard, recovering, showing));
        PostDrain();
    }

    void IObservableQueryDependent.OnDependencyDictionaryChanged(ObservableQuerySubscription subscription, object e) =>
        SourceDictionaryChanged((NotifyDictionaryChangedEventArgs<TKey, TValue>)e);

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

    public override bool TryGetValue(TKey key, out TValue value)
    {
        bool success;
        (success, value) = LookUpOnContext(SynchronizationContext, () => (dictionary!.TryGetValue(key, out var value), value));
        return success;
    }
}
