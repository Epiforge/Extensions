namespace Epiforge.Extensions.Expressions.Observable.Query;

/// <summary>
/// Keeps one of each distinct element of the query it is built over, in the order each was first seen, counting the occurrences of each and observing nothing per element, since whether two elements are equal is fixed by the elements and the comparer
/// </summary>
/// <remarks>
/// This was a grouping by the element itself and a projection of each grouping's key, which observed every element through a key selector whose value could not change and built a grouping, a collection and a query over it for every distinct element. This keeps what that announced: a distinct element is added at the end when its first occurrence arrives and removed where it stands when its last occurrence leaves, the element kept being the occurrence which arrived first; a reset keeps those which remain where they are and adds the new ones after them in the order they occur.
/// Where an element could be disposed of, the occurrences of equal elements which are other instances are kept apart, and when the instance kept leaves while equal ones stay, one of those replaces it where it stands, so that the query never holds an instance the query it is built over has let go of, which may have been disposed of as it left; a reset keeps an instance only where it still occurs. A tuple a part of which could be disposed of is kept apart in the same way, by the instances of those parts.
/// An occurrence whose equality or hashing throws as it is taken is shown in the operation fault and in no result until it leaves or the source is read whole again, since nothing tells of an element which has come to compare without throwing; as another leaves or is moved while the query faults, the source is read whole again, since that may be what an element faulted could not be compared with; where one throws as it leaves, what it threw is reported and the source is read whole again, which needs nothing of the element
/// </remarks>
sealed class ObservableCollectionDistinctQuery<TElement>(CollectionObserver collectionObserver, ObservableCollectionQuery<TElement> source, IEqualityComparer<TElement> comparer) :
    ObservableCollectionQuery<TElement>(collectionObserver),
    IObservableQueryDependent
{
    /// <summary>
    /// The occurrences of an element where equal instances are kept apart: how many there are, the instance the results hold, and those which are other instances
    /// </summary>
    sealed class Instances(TElement kept, int count)
    {
        internal int Count = count;
        internal TElement Kept = kept;
        internal List<TElement>? Others;
    }

    /// <summary>
    /// The occurrences of an element as the source is read whole again
    /// </summary>
    struct Reading(TElement kept, List<TElement>? occurring)
    {
        internal int Count = 1;
        internal bool IsPlaced;
        internal TElement Kept = kept;
        /// <summary>
        /// Every occurrence, where equal instances are kept apart
        /// </summary>
        internal readonly List<TElement>? Occurring = occurring;
    }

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
    /// <summary>
    /// The number of occurrences of each element, where equal instances are not kept apart
    /// </summary>
    readonly NullableKeyDictionary<TElement, int>? countsByElement = keepsInstancesApart ? null : new(comparer);
    /// <summary>
    /// The faults of the occurrences whose equality or hashing threw as they were taken, made with the first
    /// </summary>
    List<EvaluationFaultException>? faults;
    readonly NullableKeyDictionary<TElement, Instances>? instancesByElement = keepsInstancesApart ? new(comparer) : null;
    static readonly bool keepsInstancesApart = OwedInterrupts.Once(static () => DirectRemake.KeepsApart<TElement>());
    int liveEnumerations;
    int occurrences;
    /// <summary>
    /// How many times the source has been read whole again, by which a change being taken one element at a time finds that what is left of it has been read
    /// </summary>
    int readings;
    bool released;
    List<TElement> results = [];
    bool resultsLent;
    ObservableQuerySubscription? sourceSubscription;
    /// <summary>
    /// How far <see cref="heardNumber"/> is kept behind while handlers hear of an element of a change others of which are left to take, so that every change they make to the source is found out of order
    /// </summary>
    int withheld;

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
    /// Counts an occurrence of an element, adding it at the end of the results where it is the first, or keeps its fault where its equality or hashing throws, which leaves everything else as it was
    /// </summary>
    /// <returns><c>true</c> if the element was added to the results; otherwise, <c>false</c></returns>
    bool AddOccurrenceWithAccess(TElement element, int index)
    {
        ++occurrences;
        try
        {
            if (instancesByElement is not null)
            {
                if (instancesByElement.TryGetValue(element, out var instances))
                {
                    ++instances.Count;
                    if (!DirectRemake.IsSameInstance(instances.Kept, element))
                        (instances.Others ??= []).Add(element);
                    return false;
                }
                instancesByElement.Add(element, new(element, 1));
            }
            else if (countsByElement!.TryGetValue(element, out var count))
            {
                countsByElement[element] = count + 1;
                return false;
            }
            else
                countsByElement.Add(element, 1);
        }
        catch (Exception ex) when (OwedInterrupts.IsFault(ex))
        {
            FaultWithAccess(element, ex, index);
            return false;
        }
        results.Add(element);
        return true;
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

    /// <summary>
    /// Keeps the fault of an occurrence, naming the element of the source it was made of, sought about the index it was read or announced at
    /// </summary>
    void FaultWithAccess(TElement element, Exception thrown, int index) =>
        (faults ??= []).Add(new EvaluationFaultException(source.ElementBehind(element, index), thrown, element!));

    /// <summary>
    /// Finds the fault of an occurrence, by the instance or by what a structure holds, so that no code of the element's runs
    /// </summary>
    int FaultOfWithAccess(TElement element)
    {
        if (faults is { Count: > 0 } standing)
        {
            var occurrence = (object?)element;
            for (var i = 0; i < standing.Count; ++i)
                if (RuntimeHelpers.Equals(standing[i].Occurrence, occurrence))
                    return i;
        }
        return -1;
    }

    void ForgetOccurrencesWithAccess()
    {
        countsByElement?.Clear();
        instancesByElement?.Clear();
        faults?.Clear();
        occurrences = 0;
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
        var index = 0;
        foreach (var element in held)
            AddOccurrenceWithAccess(element, index++);
        ShowFaultsWithAccess();
    }

    /// <summary>
    /// Raises what taking one element of a change announced; while others of the change are left to take, every change a handler makes to the source is taken as a reset, which reads the source as it stands, those others and all
    /// </summary>
    /// <returns><c>true</c> if what is left of the change is still to be taken; otherwise, <c>false</c></returns>
    bool RaiseElementTaken(bool isLast)
    {
        withheld = isLast ? 0 : 1;
        var number = heardNumber -= withheld;
        RaiseNotificationsDeferredSoFar();
        var isLeft = heardNumber == number;
        heardNumber += withheld;
        withheld = 0;
        return isLeft;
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
    /// Puts an element read again in the results, keeping its occurrences by the instance the results hold
    /// </summary>
    /// <returns>What the element's equality or hashing threw, where it did and the element was not put there; otherwise, <c>null</c></returns>
    Exception? PlaceWithAccess(in Reading reading)
    {
        var kept = reading.Kept;
        try
        {
            if (instancesByElement is not null)
            {
                var instances = new Instances(kept, reading.Count);
                foreach (var element in reading.Occurring!)
                    if (!DirectRemake.IsSameInstance(kept, element))
                        (instances.Others ??= []).Add(element);
                instancesByElement.Add(kept, instances);
            }
            else
                countsByElement!.Add(kept, reading.Count);
        }
        catch (Exception ex) when (OwedInterrupts.IsFault(ex))
        {
            return ex;
        }
        results.Add(kept);
        return null;
    }

    /// <summary>
    /// Reads the source whole again, keeping the elements which remain where they are and adding the new ones after them in the order they occur; what an element which left throws as it is sought again is not reported where what it threw as it left has been
    /// </summary>
    void ReadSourceAgainWithAccess(bool isReported = false, TElement reported = default!)
    {
        ++readings;
        var previous = results;
        results = [];
        ForgetOccurrencesWithAccess();
        var current = new List<TElement>();
        var held = source.BeginRead(sourceSubscription);
        heardNumber = held.Number - withheld;
        foreach (var element in held)
            current.Add(element);
        var elements = new List<Reading>();
        var indexByElement = new NullableKeyDictionary<TElement, int>(Comparer);
        var stillOccurring = keepsInstancesApart ? new HashSet<TElement>(DirectRemake.SameInstanceComparer<TElement>.Instance) : null;
        var elementIndices = ArrayPool<int>.Shared.Rent(current.Count);
        Dictionary<int, Exception>? thrownInPlacing = null;
        for (var i = 0; i < current.Count; ++i)
        {
            var element = current[i];
            elementIndices[i] = -1;
            ++occurrences;
            try
            {
                if (indexByElement.TryGetValue(element, out var index))
                {
                    ref var reading = ref CollectionsMarshal.AsSpan(elements)[index];
                    ++reading.Count;
                    reading.Occurring?.Add(element);
                    elementIndices[i] = index;
                }
                else
                {
                    indexByElement.Add(element, elements.Count);
                    elements.Add(new(element, keepsInstancesApart ? [element] : null));
                    elementIndices[i] = elements.Count - 1;
                }
            }
            catch (Exception ex) when (OwedInterrupts.IsFault(ex))
            {
                FaultWithAccess(element, ex, i);
                continue;
            }
            stillOccurring?.Add(element);
        }
        foreach (var element in previous)
        {
            var noted = HousekeepingFaults.Noted;
            int index;
            try
            {
                if (!indexByElement.TryGetValue(element, out index))
                    continue;
            }
            catch (Exception ex) when (OwedInterrupts.IsFault(ex))
            {
                if (FaultOfWithAccess(element) < 0 && !(isReported && RuntimeHelpers.Equals(element, reported)))
                    ReportComparison(ex, noted);
                continue;
            }
            ref var reading = ref CollectionsMarshal.AsSpan(elements)[index];
            if (reading.IsPlaced)
                continue;
            reading.IsPlaced = true;
            if (stillOccurring is null || stillOccurring.Contains(element))
                reading.Kept = element;
            if (PlaceWithAccess(in reading) is { } thrown)
                (thrownInPlacing ??= []).Add(index, thrown);
        }
        for (var i = 0; i < elements.Count; ++i)
        {
            ref readonly var reading = ref CollectionsMarshal.AsSpan(elements)[i];
            if (!reading.IsPlaced && PlaceWithAccess(in reading) is { } thrown)
                (thrownInPlacing ??= []).Add(i, thrown);
        }
        if (thrownInPlacing is not null)
            for (var i = 0; i < current.Count; ++i)
                if (thrownInPlacing.TryGetValue(elementIndices[i], out var thrown))
                    FaultWithAccess(current[i], thrown, i);
        ArrayPool<int>.Shared.Return(elementIndices);
        ShowFaultsWithAccess();
        OnCollectionChanged(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Reset));
    }

    /// <summary>
    /// Forgets an occurrence of an element, removing it from the results where it was the last, and announcing the removal where it stood; where the instance kept leaves while equal ones stay, one of those is kept, published and kept by in its place, so that the query keeps no instance its source has let go of
    /// </summary>
    /// <returns><c>true</c> if the occurrence was forgotten; otherwise, <c>false</c>, where the element's equality or hashing threw, which is reported, or others are faulted, which it may be that they could not be compared with, or the results do not hold it, so that the source is to be read whole again</returns>
    bool RemoveOccurrenceWithAccess(TElement element, out bool isReported)
    {
        isReported = false;
        var faultIndex = FaultOfWithAccess(element);
        if (faultIndex >= 0)
        {
            faults!.RemoveAt(faultIndex);
            --occurrences;
            ShowFaultsWithAccess();
            return true;
        }
        if (faults is { Count: > 0 })
            return false;
        var noted = HousekeepingFaults.Noted;
        try
        {
            if (instancesByElement is not null)
            {
                if (!instancesByElement.TryGetValue(element, out var instances))
                    return true;
                --occurrences;
                if (--instances.Count > 0)
                    return ForgetInstanceWithAccess(instances, element);
                instancesByElement.Remove(element);
            }
            else
            {
                if (!countsByElement!.TryGetValue(element, out var count))
                    return true;
                --occurrences;
                if (count > 1)
                {
                    countsByElement[element] = count - 1;
                    return true;
                }
                countsByElement.Remove(element);
            }
            var index = IndexOfWithAccess(element);
            if (index < 0)
                return false;
            var removed = results[index];
            results.RemoveAt(index);
            OnCollectionChanged(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Remove, (object?)removed, index));
            return true;
        }
        catch (Exception ex) when (OwedInterrupts.IsFault(ex))
        {
            ReportComparison(ex, noted);
            isReported = true;
            return false;
        }
    }

    /// <summary>
    /// Forgets one of the instances of an element which still occurs, keeping another in its place where it is the one the results hold and occurs no more
    /// </summary>
    bool ForgetInstanceWithAccess(Instances instances, TElement element)
    {
        if (instances.Others is not { } others)
            return true;
        var kept = instances.Kept;
        if (!DirectRemake.IsSameInstance(kept, element))
        {
            for (var i = others.Count - 1; i >= 0; --i)
                if (DirectRemake.IsSameInstance(others[i], element))
                {
                    others.RemoveAt(i);
                    break;
                }
        }
        else if (instances.Count == others.Count)
        {
            var replacement = others[^1];
            for (var i = others.Count - 1; i >= 0; --i)
                if (DirectRemake.IsSameInstance(others[i], replacement))
                    others.RemoveAt(i);
            var keptAt = IndexOfWithAccess(element);
            if (keptAt < 0)
                return false;
            instancesByElement!.Remove(element);
            instances.Kept = replacement;
            instancesByElement.Add(replacement, instances);
            results[keptAt] = replacement;
            OnCollectionChanged(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Replace, (object?)replacement, (object?)element, keptAt));
        }
        if (others.Count == 0)
            instances.Others = null;
        return true;
    }

    /// <summary>
    /// Reports what the comparer, or the equality or hashing of an element which left, threw
    /// </summary>
    void ReportComparison(Exception exception, int noted)
    {
        HousekeepingFaults.Note(exception, ObserverFaultKind.ConsumerComparison, null, noted);
        Report(exception, ObserverFaultKind.LibraryDefect);
    }

    /// <summary>
    /// Shows the faults of the occurrences whose equality or hashing threw
    /// </summary>
    void ShowFaultsWithAccess()
    {
        if (faults is not { Count: > 0 } standing)
        {
            OperationFault = null;
            return;
        }
        var faultList = new FaultList();
        faultList.AddRange(standing);
        OperationFault = faultList.Fault;
    }

    void SourceCollectionChanged(NotifyCollectionChangedEventArgs e)
    {
        using var notificationDeferral = DeferNotificationsUntilMutationCompletes();
        int reading;
        using (ObservedLock.Enter(access, this, LockKind.Access))
        {
            if (released)
                return;
            reading = readings;
            PrepareResultsForChangeWithAccess();
            if (e.Action is NotifyCollectionChangedAction.Reset)
            {
                ReadSourceAgainWithAccess();
                return;
            }
            if (e.Action is NotifyCollectionChangedAction.Move)
            {
                if (faults is { Count: > 0 })
                    ReadSourceAgainWithAccess();
                return;
            }
            if (e.NewItems is null && e.OldItems is { Count: > 0 } removedAll && removedAll.Count == occurrences)
            {
                if (results.Count > 0)
                {
                    var removed = results;
                    results = [];
                    OnCollectionChanged(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Remove, removed, 0));
                }
                ForgetOccurrencesWithAccess();
                ShowFaultsWithAccess();
                return;
            }
        }
        if (e.OldItems is { } oldItems)
            for (int i = 0, ii = oldItems.Count; i < ii; ++i)
            {
                using (ObservedLock.Enter(access, this, LockKind.Access))
                {
                    if (released || readings != reading)
                        return;
                    PrepareResultsForChangeWithAccess();
                    var element = (TElement)oldItems[i]!;
                    if (!RemoveOccurrenceWithAccess(element, out var isReported))
                    {
                        ReadSourceAgainWithAccess(isReported, element);
                        return;
                    }
                }
                if (!RaiseElementTaken(i == ii - 1 && e.NewItems is not { Count: > 0 }))
                    return;
            }
        if (e.NewItems is { } newItems)
            for (int i = 0, ii = newItems.Count; i < ii; ++i)
            {
                using (ObservedLock.Enter(access, this, LockKind.Access))
                {
                    if (released || readings != reading)
                        return;
                    PrepareResultsForChangeWithAccess();
                    var element = (TElement)newItems[i]!;
                    if (AddOccurrenceWithAccess(element, e.NewStartingIndex + i))
                        OnCollectionChanged(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Add, (object?)element, results.Count - 1));
                    else
                        ShowFaultsWithAccess();
                }
                if (!RaiseElementTaken(i == ii - 1))
                    return;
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
