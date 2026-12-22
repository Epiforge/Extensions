namespace Epiforge.Extensions.Expressions.Observable.Query;

/// <summary>
/// Keeps one of each distinct element of the query it is built over, in the order each was first seen, counting the occurrences of each and observing nothing per element, since whether two elements are equal is fixed by the elements and the comparer
/// </summary>
/// <remarks>
/// This was a grouping by the element itself and a projection of each grouping's key, which observed every element through a key selector whose value could not change and built a grouping, a collection and a query over it for every distinct element. This keeps what that announced: a distinct element is added at the end when its first occurrence arrives and removed where it stands when its last occurrence leaves, the element kept being the occurrence which arrived first; a reset keeps those which remain where they are and adds the new ones after them in the order they occur.
/// Where an element could be disposed of, the occurrences of equal elements which are other instances are kept apart, and when the instance kept leaves while equal ones stay, one of those replaces it where it stands, so that the query never holds an instance the query it is built over has let go of, which may have been disposed of as it left; a reset keeps an instance only where it still occurs. A tuple a part of which could be disposed of is kept apart in the same way, by the instances of those parts
/// </remarks>
sealed class ObservableCollectionDistinctQuery<TElement>(CollectionObserver collectionObserver, ObservableCollectionQuery<TElement> source, IEqualityComparer<TElement> comparer) :
    ObservableCollectionQuery<TElement>(collectionObserver),
    IObservableQueryDependent
{
    sealed class ResultsEnumerator :
        IEnumerator<TElement>
    {
        internal ResultsEnumerator(ObservableCollectionDistinctQuery<TElement> query, List<TElement> results)
        {
            this.query = query;
            this.results = results;
            enumerator = results.GetEnumerator();
        }

        List<TElement>.Enumerator enumerator;
        bool isDisposed;
        readonly ObservableCollectionDistinctQuery<TElement> query;
        readonly List<TElement> results;

        public TElement Current =>
            enumerator.Current;

        object? IEnumerator.Current =>
            enumerator.Current;

        public void Dispose()
        {
            if (isDisposed)
                return;
            isDisposed = true;
            enumerator.Dispose();
            Interlocked.Decrement(ref query.liveEnumerations);
        }

        public bool MoveNext() =>
            enumerator.MoveNext();

        public void Reset() =>
            enumerator = results.GetEnumerator();
    }

    readonly object access = new();
    internal readonly IEqualityComparer<TElement> Comparer = comparer;
    /// <summary>
    /// The number of the last change of the source taken or read, by which a change delivered out of the order the source made it is found
    /// </summary>
    long heardNumber;
    readonly NullableKeyDictionary<TElement, int> occurrencesByElement = new(comparer);
    readonly NullableKeyDictionary<TElement, (TElement Kept, List<TElement>? Others)>? keptByElement = keepsInstancesApart ? new(comparer) : null;
    static readonly bool keepsInstancesApart = OwedInterrupts.Once(static () => DirectRemake.KeepsApart<TElement>());
    int liveEnumerations;
    int occurrences;
    bool released;
    List<TElement> results = [];
    bool resultsLent;
    ObservableQuerySubscription? sourceSubscription;

    public override TElement this[int index]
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
    /// Counts an occurrence of an element, adding it at the end of the results where it is the first
    /// </summary>
    /// <returns><c>true</c> if the element was added to the results; otherwise, <c>false</c></returns>
    bool AddOccurrenceWithAccess(TElement element)
    {
        var noted = HousekeepingFaults.Noted;
        try
        {
            ++occurrences;
            if (occurrencesByElement.TryGetValue(element, out var count))
            {
                occurrencesByElement[element] = count + 1;
                if (keptByElement is not null)
                {
                    var (kept, others) = keptByElement[element];
                    if (!DirectRemake.IsSameInstance(kept, element))
                    {
                        (others ??= []).Add(element);
                        keptByElement[element] = (kept, others);
                    }
                }
                return false;
            }
            occurrencesByElement.Add(element, 1);
            keptByElement?.Add(element, (element, null));
            results.Add(element);
            return true;
        }
        catch (Exception ex) when (HousekeepingFaults.Note(ex, ObserverFaultKind.ConsumerComparison, null, noted))
        {
            throw;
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

    public override IEnumerator<TElement> GetEnumerator()
    {
        using (ObservedLock.Enter(access, this, LockKind.Access))
        {
            resultsLent = true;
            Interlocked.Increment(ref liveEnumerations);
            return new ResultsEnumerator(this, results);
        }
    }

    /// <summary>
    /// Finds a distinct element in the results by searching from both ends at once, since an element is added at the end, so that one which arrived lately is found near the end and one which has been there longest near the front
    /// </summary>
    int IndexOfWithAccess(TElement element)
    {
        for (int front = 0, back = results.Count - 1; front <= back; ++front, --back)
        {
            if (Comparer.Equals(results[front], element))
                return front;
            if (Comparer.Equals(results[back], element))
                return back;
        }
        return -1;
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
            sourceSubscription = source.SubscribeDependent(this, true);
            ObserveSourceWithAccess();
            InheritOperationFault(source.OperationFault);
        }
        source.EndTakingUp(sourceSubscription);
    }

    void ObserveSourceWithAccess()
    {
        var held = source.BeginRead(sourceSubscription);
        heardNumber = held.Number;
        foreach (var element in held)
            AddOccurrenceWithAccess(element);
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

    /// <summary>
    /// Forgets an occurrence of an element, removing it from the results where it was the last, and announcing the removal where it stood; where the instance kept leaves while equal ones stay, one of those is kept, published and kept by in its place, so that the query keeps no instance its source has let go of
    /// </summary>
    void RemoveOccurrenceWithAccess(TElement element)
    {
        var noted = HousekeepingFaults.Noted;
        try
        {
            if (!occurrencesByElement.TryGetValue(element, out var count))
                return;
            --occurrences;
            if (count > 1)
            {
                occurrencesByElement[element] = count - 1;
                if (keptByElement is not null && keptByElement[element] is (var kept, { } others))
                {
                    if (!DirectRemake.IsSameInstance(kept, element))
                    {
                        for (var i = others.Count - 1; i >= 0; --i)
                            if (DirectRemake.IsSameInstance(others[i], element))
                            {
                                others.RemoveAt(i);
                                break;
                            }
                    }
                    else if (count - 1 == others.Count)
                    {
                        var replacement = others[^1];
                        for (var i = others.Count - 1; i >= 0; --i)
                            if (DirectRemake.IsSameInstance(others[i], replacement))
                                others.RemoveAt(i);
                        var keptAt = IndexOfWithAccess(element);
                        results[keptAt] = replacement;
                        occurrencesByElement.Remove(element);
                        occurrencesByElement.Add(replacement, count - 1);
                        keptByElement.Remove(element);
                        keptByElement.Add(replacement, (replacement, others.Count == 0 ? null : others));
                        OnCollectionChanged(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Replace, (object?)replacement, (object?)element, keptAt));
                        return;
                    }
                    keptByElement[element] = (kept, others.Count == 0 ? null : others);
                }
                return;
            }
            occurrencesByElement.Remove(element);
            keptByElement?.Remove(element);
            var index = IndexOfWithAccess(element);
            var removed = results[index];
            results.RemoveAt(index);
            OnCollectionChanged(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Remove, (object?)removed, index));
        }
        catch (Exception ex) when (HousekeepingFaults.Note(ex, ObserverFaultKind.ConsumerComparison, null, noted))
        {
        }
    }

    void SourceCollectionChanged(NotifyCollectionChangedEventArgs e)
    {
        using var notificationDeferral = DeferNotificationsUntilMutationCompletes();
        using (ObservedLock.Enter(access, this, LockKind.Access))
        {
            if (released)
                return;
            PrepareResultsForChangeWithAccess();
            if (e.Action is NotifyCollectionChangedAction.Reset)
            {
                var previous = results;
                results = [];
                occurrencesByElement.Clear();
                keptByElement?.Clear();
                occurrences = 0;
                var current = new List<TElement>();
                var held = source.BeginRead(sourceSubscription);
                heardNumber = held.Number;
                foreach (var element in held)
                    current.Add(element);
                var noted = HousekeepingFaults.Noted;
                try
                {
                    var counts = new NullableKeyDictionary<TElement, int>(Comparer);
                    foreach (var element in current)
                        counts[element] = counts.TryGetValue(element, out var count) ? count + 1 : 1;
                    NullableKeyDictionary<TElement, TElement>? firstOccurring = null;
                    HashSet<TElement>? stillOccurring = null;
                    if (keptByElement is not null)
                    {
                        firstOccurring = new(Comparer);
                        stillOccurring = new(DirectRemake.SameInstanceComparer<TElement>.Instance);
                        foreach (var element in current)
                        {
                            stillOccurring.Add(element);
                            firstOccurring.TryAdd(element, element);
                        }
                    }
                    foreach (var element in previous)
                        if (counts.ContainsKey(element))
                        {
                            var kept = stillOccurring is null || stillOccurring.Contains(element) ? element : firstOccurring![element];
                            results.Add(kept);
                            occurrencesByElement.Add(kept, 0);
                            keptByElement?.Add(kept, (kept, null));
                        }
                    foreach (var element in current)
                    {
                        ++occurrences;
                        if (occurrencesByElement.TryGetValue(element, out var count))
                        {
                            occurrencesByElement[element] = count + 1;
                            if (keptByElement is not null && keptByElement[element] is var (kept, others) && !DirectRemake.IsSameInstance(kept, element))
                            {
                                (others ??= []).Add(element);
                                keptByElement[element] = (kept, others);
                            }
                        }
                        else
                        {
                            occurrencesByElement.Add(element, 1);
                            keptByElement?.Add(element, (element, null));
                            results.Add(element);
                        }
                    }
                }
                catch (Exception ex) when (HousekeepingFaults.Note(ex, ObserverFaultKind.ConsumerComparison, null, noted))
                {
                }
                OnCollectionChanged(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Reset));
                return;
            }
            if (e.Action is NotifyCollectionChangedAction.Move)
                return;
            if (e.NewItems is null && e.OldItems is { Count: > 0 } removedAll && removedAll.Count == occurrences)
            {
                if (results.Count > 0)
                {
                    var removed = results;
                    results = [];
                    occurrencesByElement.Clear();
                    keptByElement?.Clear();
                    occurrences = 0;
                    OnCollectionChanged(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Remove, removed, 0));
                }
                return;
            }
        }
        if (e.OldItems is { } oldItems)
            for (int i = 0, ii = oldItems.Count; i < ii; ++i)
            {
                using (ObservedLock.Enter(access, this, LockKind.Access))
                {
                    if (released)
                        return;
                    PrepareResultsForChangeWithAccess();
                    RemoveOccurrenceWithAccess((TElement)oldItems[i]!);
                }
                RaiseNotificationsDeferredSoFar();
            }
        if (e.NewItems is { } newItems)
            for (int i = 0, ii = newItems.Count; i < ii; ++i)
            {
                using (ObservedLock.Enter(access, this, LockKind.Access))
                {
                    if (released)
                        return;
                    PrepareResultsForChangeWithAccess();
                    var element = (TElement)newItems[i]!;
                    if (AddOccurrenceWithAccess(element))
                        OnCollectionChanged(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Add, (object?)element, results.Count - 1));
                }
                RaiseNotificationsDeferredSoFar();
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
        $"distinct elements of {source}";

    private protected override bool TryCopyTo(TElement[] array, int arrayIndex)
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
