namespace Epiforge.Extensions.Expressions.Observable.Query;

/// <summary>
/// Casts each element of the query it is built over, keeping the results and nothing per element besides, since a cast's result is fixed by the element and nothing about an element can change it
/// </summary>
/// <remarks>
/// A cast was a projection by a lambda doing the cast, which observed every element as a projection must, though nothing that observation could hear would change what it yielded. This keeps the projection's results, faults and announcements: an element which cannot be cast is a fault of its own, reported as the projection reported it, with the result type's default in its place
/// </remarks>
sealed class ObservableCollectionCastQuery<TElement, TResult>(CollectionObserver collectionObserver, ObservableCollectionQuery<TElement> source) :
    ObservableCollectionQuery<TResult>(collectionObserver),
    IObservableQueryDependent
{
    sealed class ResultsEnumerator :
        IEnumerator<TResult>
    {
        internal ResultsEnumerator(ObservableCollectionCastQuery<TElement, TResult> query, List<TResult> results)
        {
            this.query = query;
            this.results = results;
            enumerator = results.GetEnumerator();
        }

        List<TResult>.Enumerator enumerator;
        bool isDisposed;
        readonly ObservableCollectionCastQuery<TElement, TResult> query;
        readonly List<TResult> results;

        public TResult Current =>
            enumerator.Current;

        object? IEnumerator.Current =>
            enumerator.Current;

        public void Dispose()
        {
            if (isDisposed)
                return;
            isDisposed = true;
            enumerator.Dispose();
            query.EnumerationEnded();
        }

        public bool MoveNext() =>
            enumerator.MoveNext();

        public void Reset() =>
            enumerator = results.GetEnumerator();
    }

    /// <summary>
    /// Casts an element as the language does, yielding the fault of a cast which cannot be made
    /// </summary>
    static TResult Cast(TElement element, out Exception? fault)
    {
        fault = null;
        if (element is TResult result)
            return result;
        try
        {
            return (TResult)(object)element!;
        }
        catch (Exception ex)
        {
            fault = ex;
            return default!;
        }
    }

    readonly object access = new();
    /// <summary>
    /// The number of the last change of the source taken or read, by which a change delivered out of the order the source made it is found
    /// </summary>
    long heardNumber;
    int liveEnumerations;
    bool released;
    /// <summary>
    /// The results in order, which an enumeration reads where they are rather than a copy of them, so that enumerating copies nothing unless they change while it is under way
    /// </summary>
    List<TResult> results = [];
    /// <summary>
    /// The fault of each result's cast, in the results' order, which the query keeps once a cast first faults so that it takes a leaving occurrence's fault out by reference, running no code of the element's
    /// </summary>
    List<EvaluationFaultException?>? castFaults;
    bool resultsLent;
    ObservableQuerySubscription? sourceSubscription;

    public override TResult this[int index]
    {
        get
        {
            using (ObservedLock.Enter(access, this, LockKind.Access))
            {
                if (index < 0 || index >= results.Count)
                    throw ExceptionHelper.IndexArgumentWasOutOfRange;
                return results[index];
            }
        }
    }

    private protected override int CountAtInitialization =>
        results.Count;

    private protected override int CurrentCount
    {
        get
        {
            using (ObservedLock.Enter(access, this, LockKind.Access))
                return results.Count;
        }
    }

    internal override bool HasIndexerPenalty =>
        false;

    /// <summary>
    /// Casts an element into the results, adding its fault where it has one to a list made on the first fault, which begins with the fault the query already reports where the cast follows a change rather than starting the results over
    /// </summary>
    void CastInto(TElement element, int index, ref FaultList? faultList, Exception? standingFault)
    {
        results.Insert(index, Cast(element, out var fault));
        EvaluationFaultException? castFault = null;
        if (fault is not null)
            (faultList ??= new(standingFault)).Add(castFault = new EvaluationFaultException(element, fault));
        if (castFaults is { } kept)
            kept.Insert(index, castFault);
        else if (castFault is not null)
        {
            castFaults = [.. new EvaluationFaultException?[results.Count]];
            castFaults[index] = castFault;
        }
    }

    protected override bool Dispose(bool disposing)
    {
        if (disposing)
        {
            var removedFromCache = source.QueryDisposed(this);
            if (removedFromCache)
                TearDown();
            return removedFromCache;
        }
        return true;
    }

    void EnumerationEnded() =>
        Interlocked.Decrement(ref liveEnumerations);

    public override IEnumerator<TResult> GetEnumerator()
    {
        using (ObservedLock.Enter(access, this, LockKind.Access))
        {
            resultsLent = true;
            Interlocked.Increment(ref liveEnumerations);
            return new ResultsEnumerator(this, results);
        }
    }

    void IObservableQueryDependent.OnDependencyCollectionChanged(ObservableQuerySubscription subscription, NotifyCollectionChangedEventArgs e)
    {
        if (PlaceSourceChange(source, DeliveringNumber, ref heardNumber, ref e))
            SourceCollectionChanged(e);
    }

    void IObservableQueryDependent.OnDependencyPropertyChanged(ObservableQuerySubscription subscription, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(OperationFault))
        {
            using var changeHold = HoldOwnChanges();
            using (ObservedLock.Enter(access, this, LockKind.Access))
                if (released)
                    return;
            InheritOperationFault(source.OperationFault);
        }
    }

    protected override void OnInitialization()
    {
        using var changeHold = HoldChangesOf(source);
        using (ObservedLock.Enter(access, this, LockKind.Access))
        {
            FaultList? faultList = null;
            CastAllWithAccess(ref faultList);
            OperationFault = faultList?.Fault;
            InheritOperationFault(source.OperationFault);
            heardNumber = source.ContentsNumber;
            sourceSubscription = source.SubscribeDependent(this);
        }
    }

    void CastAllWithAccess(ref FaultList? faultList)
    {
        if (!source.HasIndexerPenalty)
        {
            var count = source.HeldCount;
            results.Capacity = count;
            for (var i = 0; i < count; ++i)
                CastInto(source[i], i, ref faultList, null);
        }
        else
            foreach (var element in source)
                CastInto(element, results.Count, ref faultList, null);
    }

    /// <summary>
    /// Readies the results to be changed, replacing them with a copy where they have been lent to an enumeration which is still under way, so that it goes on reading them as they were
    /// </summary>
    void PrepareResultsForChangeWithAccess()
    {
        if (!resultsLent)
            return;
        if (Volatile.Read(ref liveEnumerations) > 0)
            results = [.. results];
        resultsLent = false;
    }

    NotifyCollectionChangedEventArgs ResetWithAccess()
    {
        PrepareResultsForChangeWithAccess();
        results.Clear();
        castFaults = null;
        FaultList? faultList = null;
        CastAllWithAccess(ref faultList);
        OperationFault = faultList?.Fault;
        return new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Reset);
    }

    void SourceCollectionChanged(NotifyCollectionChangedEventArgs e)
    {
        if (e.Action != NotifyCollectionChangedAction.Reset && !NamesItsIndices(e))
            e = new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Reset);
        using var notificationDeferral = DeferNotificationsUntilMutationCompletes();
        using (ObservedLock.Enter(access, this, LockKind.Access))
        {
            if (released)
                return;
            PrepareResultsForChangeWithAccess();
            FaultList? faultList = null;
            NotifyCollectionChangedEventArgs? eventArgs = null;
            switch (e.Action)
            {
                case NotifyCollectionChangedAction.Add:
                case NotifyCollectionChangedAction.Replace:
                case NotifyCollectionChangedAction.Remove:
                    var oldItems = new ChangedElements<TResult>();
                    if (e.OldItems is not null && e.OldStartingIndex >= 0)
                    {
                        if (e.OldStartingIndex + e.OldItems.Count > results.Count)
                        {
                            eventArgs = ResetWithAccess();
                            break;
                        }
                        for (var i = 0; i < e.OldItems.Count; ++i)
                        {
                            oldItems.Add(results[e.OldStartingIndex + i]);
                            if (castFaults?[e.OldStartingIndex + i] is { } castFault)
                                (faultList ??= new(OwnOperationFault)).Remove(castFault);
                        }
                        results.RemoveRange(e.OldStartingIndex, e.OldItems.Count);
                        castFaults?.RemoveRange(e.OldStartingIndex, e.OldItems.Count);
                    }
                    var newItems = new ChangedElements<TResult>();
                    if (e.NewItems is not null && e.NewStartingIndex >= 0)
                        for (var i = 0; i < e.NewItems.Count; ++i)
                        {
                            CastInto((TElement)e.NewItems[i]!, e.NewStartingIndex + i, ref faultList, OwnOperationFault);
                            newItems.Add(results[e.NewStartingIndex + i]);
                        }
                    if (faultList is not null)
                        OperationFault = faultList.Fault;
                    if (oldItems.Count > 0)
                        eventArgs = newItems.Count > 0 ? newItems.ToReplacementOf(oldItems, e.OldStartingIndex) : oldItems.ToRemoval(e.OldStartingIndex);
                    else if (newItems.Count > 0)
                        eventArgs = newItems.ToAddition(e.NewStartingIndex);
                    break;
                case NotifyCollectionChangedAction.Move:
                    if (e.OldItems is not null && e.OldItems.Count > 0 && e.OldStartingIndex != e.NewStartingIndex)
                    {
                        if (e.OldStartingIndex + e.OldItems.Count > results.Count)
                        {
                            eventArgs = ResetWithAccess();
                            break;
                        }
                        var movedItems = new ChangedElements<TResult>();
                        for (var i = 0; i < e.OldItems.Count; ++i)
                            movedItems.Add(results[e.OldStartingIndex + i]);
                        ListEdits.MoveRange(results, e.OldStartingIndex, e.NewStartingIndex, e.OldItems.Count);
                        if (castFaults is { } kept)
                            ListEdits.MoveRange(kept, e.OldStartingIndex, e.NewStartingIndex, e.OldItems.Count);
                        eventArgs = movedItems.ToMove(e.NewStartingIndex, e.OldStartingIndex);
                    }
                    break;
                case NotifyCollectionChangedAction.Reset:
                    eventArgs = ResetWithAccess();
                    break;
            }
            if (eventArgs is not null)
                OnCollectionChanged(eventArgs);
        }
    }

    private protected override void TearDown()
    {
        if (!TryEnterToTearDown(access, out var entered))
            return;
        using (entered)
        {
            released = true;
            source.UnsubscribeDependent(sourceSubscription);
        }
        RemovedFromCache();
    }

    public override string ToString() =>
        $"casting {source} to {typeof(TResult).FullName}";

    private protected override bool TryCopyTo(TResult[] array, int arrayIndex)
    {
        using (ObservedLock.Enter(access, this, LockKind.Access))
        {
            if (array.Length - arrayIndex < results.Count)
                return false;
            results.CopyTo(array, arrayIndex);
            return true;
        }
    }
}
