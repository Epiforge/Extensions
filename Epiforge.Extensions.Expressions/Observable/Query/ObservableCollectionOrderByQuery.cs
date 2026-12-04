namespace Epiforge.Extensions.Expressions.Observable.Query;

/// <summary>
/// Orders the elements of a source by keys it observes for each distinct element directly, leaving an element out while any of its keys faults
/// </summary>
sealed class ObservableCollectionOrderByQuery<TElement> :
    ObservableCollectionQuery<TElement>,
    IObservableQueryDependent
{
    /// <summary>
    /// Tells whether an element stands before where an element with a changed or new key belongs: one whose key it follows, or one whose key it equals where the element is new or moving earlier, since such an element goes after those whose keys equal its own and one moving later goes before them; the element itself stands before its destination only where it is moving later
    /// </summary>
    static readonly Func<(ObservableCollectionOrderingComparer<TElement> Comparer, ObservableCollectionOrderingComparer<TElement>.Entry Entry, bool IsMovingLater), ObservableCollectionOrderingComparer<TElement>.Entry, bool> precedesDestination = static (state, other) =>
        ReferenceEquals(other, state.Entry) ? state.IsMovingLater : state.IsMovingLater ? state.Comparer.Compare(state.Entry, other) > 0 : state.Comparer.Compare(state.Entry, other) >= 0;
    static readonly ConcurrentDictionary<Expression<Func<TElement, IComparable>>, Expression<Func<TElement, IComparable>>> stableKeySelectors = new(ExpressionEqualityComparer.Default);

    /// <summary>
    /// Yields one instance for every key selector equal in structure where every constant it holds compares by value, so that a caller writing a selector which captures nothing where it is used still shares one compilation, since the observer's caches of optimized and compiled lambdas match by reference; a selector holding a closure is used as it is and never retained
    /// </summary>
    static Expression<Func<TElement, IComparable>> SharedKeySelector(Expression<Func<TElement, IComparable>> keySelector) =>
        ExpressionKeyStability.IsStable(keySelector) ? stableKeySelectors.GetOrAdd(keySelector, keySelector) : keySelector;

    public ObservableCollectionOrderByQuery(CollectionObserver collectionObserver, ObservableCollectionQuery<TElement> source, IReadOnlyList<(Expression<Func<TElement, IComparable>> keySelectorExpression, bool isDescending)> selectorsAndDirections) :
        base(collectionObserver)
    {
        access = new();
        this.source = source;
        results = Logger is null ? new() : new(Logger);
        entries = [];
        positions = new();
        SelectorsAndDirections = selectorsAndDirections;
        keySelectors = [..selectorsAndDirections.Select(selectorAndDirection => SharedKeySelector(selectorAndDirection.keySelectorExpression))];
        comparer = new([..selectorsAndDirections.Select(selectorAndDirection => selectorAndDirection.isDescending)]);
    }

    sealed class SnapshotEnumerator :
        IEnumerator<TElement>
    {
        internal SnapshotEnumerator(ObservableCollectionOrderByQuery<TElement> query, List<TElement> snapshot)
        {
            this.query = query;
            this.snapshot = snapshot;
            enumerator = snapshot.GetEnumerator();
        }

        List<TElement>.Enumerator enumerator;
        bool isDisposed;
        readonly ObservableCollectionOrderByQuery<TElement> query;
        readonly List<TElement> snapshot;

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
            enumerator = snapshot.GetEnumerator();
    }

    const int farthestGallopingStep = 8;
    const int maximumEnumerationSnapshotPatches = 128;

    readonly object access;
    NullableKeyDictionary<TElement, ObservableCollectionRankQuery<TElement>>? cachedRankQueries;
    readonly ObservableCollectionOrderingComparer<TElement> comparer;
    List<TElement>? enumerationSnapshot;
    int enumerationSnapshotPatches;
    bool enumerationSnapshotShared;
    readonly NullableKeyDictionary<TElement, ObservableCollectionOrderingComparer<TElement>.Entry> entries;
    readonly FaultList faults = new();
    bool faultsChanged;
    /// <summary>
    /// Whether this query is following a change of its source, during which it delivers a notification for each step it takes, so that a change its subscribers make to the source in the meantime waits until this one has been followed
    /// </summary>
    bool followingSourceChange;
    int liveEnumerations;
    PropertyChangedEventHandler? keyEvaluationChangedHandler;
    readonly Expression<Func<TElement, IComparable>>[] keySelectors;
    /// <summary>
    /// The changes the source announced while this query was following another, in the order they were announced, made with the first of them
    /// </summary>
    Queue<NotifyCollectionChangedEventArgs>? pendingSourceChanges;
    readonly PrefixWeightedSequence<ObservableCollectionOrderingComparer<TElement>.Entry> positions;
    bool released;
    readonly ObservableRangeCollection<TElement> results;
    readonly List<TElement> singleOccurrence = [default!];
    readonly ObservableCollectionQuery<TElement> source;
    ObservableQuerySubscription? sourceSubscription;
    int withheldOccurrences;

    internal readonly IReadOnlyList<(Expression<Func<TElement, IComparable>> keySelectorExpression, bool isDescending)> SelectorsAndDirections;

    public override TElement this[int index]
    {
        get
        {
            lock (access)
                return results[index];
        }
    }

    public override int CachedObservableQueries
    {
        get
        {
            var count = base.CachedObservableQueries;
            lock (access)
                count += cachedRankQueries?.Values.Sum(rankQuery => 1 + rankQuery.CachedObservableQueries) ?? 0;
            return count;
        }
    }

    private protected override int CountAtInitialization =>
        results.Count;

    private protected override int CurrentCount
    {
        get
        {
            lock (access)
                return results.Count;
        }
    }

    /// <summary>
    /// Yields the one handler this query attaches to every key it observes, since a method group converts to a new delegate at each conversion
    /// </summary>
    PropertyChangedEventHandler KeyEvaluationChangedHandler =>
        keyEvaluationChangedHandler ??= KeyEvaluationChanged;

    /// <summary>
    /// Occurs when the key of an element in the ordering changes, whether or not the element moves
    /// </summary>
    internal event EventHandler? KeysChanged;

    protected override bool Dispose(bool disposing)
    {
        if (disposing)
        {
            var removedFromCache = source.QueryDisposed(this);
            if (removedFromCache)
                lock (access)
                {
                    released = true;
                    if (sourceSubscription is not null)
                        source.UnsubscribeDependent(sourceSubscription);
                    ((INotifyPropertyChanged)results).PropertyChanged -= ResultsPropertyChanged;
                    results.CollectionChanged -= ResultsCollectionChanged;
                    ReleaseEntriesWithAccess();
                    RemovedFromCache();
                }
            return removedFromCache;
        }
        return true;
    }

    /// <summary>
    /// Takes the element at a position in the order, counting as though the element being repositioned were not in it, and leaves the node it found as the finger for the next call
    /// </summary>
    /// <remarks>
    /// The search which uses this probes positions which converge on one another, so each node is found from the one before it rather than from the root of the sequence. <c>NodeAtFrom</c> decides for itself whether the finger is nearer than the root and descends from the root when it is not, so this cannot reach a different node than a descent would
    /// </remarks>
    ObservableCollectionOrderingComparer<TElement>.Entry EntryAtExcludingWithAccess(int index, int excludedIndex, ref PrefixWeightedSequenceNode<ObservableCollectionOrderingComparer<TElement>.Entry> finger, ref int fingerIndex)
    {
        var positionIndex = index < excludedIndex ? index : index + 1;
        var node = positions.NodeAtFrom(finger, fingerIndex, positionIndex);
        finger = node;
        fingerIndex = positionIndex;
        return node.Item;
    }

    /// <summary>
    /// Finds where an element whose key changed belongs, counting as though it were not in the order, by comparing it with its neighbors and then with elements one, two, four and eight places further on, before searching by halves whatever the last comparison left, or descending the order once where the element belongs further on than that
    /// </summary>
    /// <remarks>
    /// A key change usually moves an element a few places, which this settles in a few comparisons near the element; a move further than that costs one comparison at each level of the order, where a search by halves would walk the order to find each element it compares
    /// </remarks>
    int FindDestinationWithAccess(ObservableCollectionOrderingComparer<TElement>.Entry entry, PrefixWeightedSequenceNode<ObservableCollectionOrderingComparer<TElement>.Entry> node, int currentIndex)
    {
        var finger = node;
        var fingerIndex = currentIndex;
        if (currentIndex > 0 && comparer.Compare(entry, EntryAtExcludingWithAccess(currentIndex - 1, currentIndex, ref finger, ref fingerIndex)) < 0)
        {
            var low = 0;
            var high = currentIndex - 1;
            var isBracketed = false;
            for (var step = 1; step <= farthestGallopingStep; step <<= 1)
            {
                var probe = high - step;
                if (probe < 0)
                {
                    isBracketed = true;
                    break;
                }
                if (comparer.Compare(entry, EntryAtExcludingWithAccess(probe, currentIndex, ref finger, ref fingerIndex)) >= 0)
                {
                    low = probe + 1;
                    isBracketed = true;
                    break;
                }
                high = probe;
            }
            if (!isBracketed)
                return positions.CountWhile(precedesDestination, (comparer, entry, false));
            while (low < high)
            {
                var middle = low + (high - low) / 2;
                if (comparer.Compare(entry, EntryAtExcludingWithAccess(middle, currentIndex, ref finger, ref fingerIndex)) < 0)
                    high = middle;
                else
                    low = middle + 1;
            }
            return low;
        }
        var reducedCount = positions.Count - 1;
        if (currentIndex < reducedCount && comparer.Compare(entry, EntryAtExcludingWithAccess(currentIndex, currentIndex, ref finger, ref fingerIndex)) > 0)
        {
            var low = currentIndex + 1;
            var high = reducedCount;
            var isBracketed = false;
            for (var step = 1; step <= farthestGallopingStep; step <<= 1)
            {
                var probe = low - 1 + step;
                if (probe >= reducedCount)
                {
                    isBracketed = true;
                    break;
                }
                if (comparer.Compare(entry, EntryAtExcludingWithAccess(probe, currentIndex, ref finger, ref fingerIndex)) <= 0)
                {
                    high = probe;
                    isBracketed = true;
                    break;
                }
                low = probe + 1;
            }
            if (!isBracketed)
                return positions.CountWhile(precedesDestination, (comparer, entry, true)) - 1;
            while (low < high)
            {
                var middle = low + (high - low) / 2;
                if (comparer.Compare(entry, EntryAtExcludingWithAccess(middle, currentIndex, ref finger, ref fingerIndex)) <= 0)
                    high = middle;
                else
                    low = middle + 1;
            }
            return low;
        }
        return currentIndex;
    }

    /// <summary>
    /// Finds where a new element belongs, after any whose keys equal its own, by descending the order once
    /// </summary>
    int FindInsertionIndexWithAccess(ObservableCollectionOrderingComparer<TElement>.Entry entry) =>
        positions.CountWhile(precedesDestination, (comparer, entry, false));

    public override IEnumerator<TElement> GetEnumerator()
    {
        lock (access)
        {
            var snapshot = enumerationSnapshot ??= results.ToList();
            enumerationSnapshotPatches = 0;
            enumerationSnapshotShared = true;
            Interlocked.Increment(ref liveEnumerations);
            return new SnapshotEnumerator(this, snapshot);
        }
    }

    /// <summary>
    /// Places the specified number of occurrences of an element, which finds it a place in the order where it has none yet and holds them back where one of its keys faults
    /// </summary>
    /// <param name="element">The element to place</param>
    /// <param name="count">The number of occurrences of it to place</param>
    /// <param name="occurrences">The occurrences to place, which is <c>null</c> for a single one, in which case the buffer this keeps for the purpose stands in for them</param>
    /// <remarks>
    /// The buffer is safe to reuse because every caller holds the query's lock and <see cref="ObservableRangeCollection{T}.InsertRange(int, IEnumerable{T})" /> copies what it is given before it announces anything
    /// </remarks>
    void InsertElementOccurrencesWithAccess(TElement element, int count, IEnumerable<TElement>? occurrences)
    {
        if (occurrences is null)
        {
            singleOccurrence[0] = element;
            occurrences = singleOccurrence;
        }
        if (entries.TryGetValue(element, out var entry))
        {
            entry.Occurrences += count;
            if (entry.Node is { } node)
            {
                results.InsertRange(positions.PrefixWeightBefore(node), occurrences);
                positions.SetWeight(node, node.Weight + count);
            }
            else
                withheldOccurrences += count;
        }
        else
        {
            entry = ObserveElementWithAccess(element);
            entry.Occurrences = count;
            if (entry.FaultedKeys == 0)
                PlaceWithAccess(entry, occurrences);
            else
                withheldOccurrences += count;
        }
        singleOccurrence[0] = default!;
    }

    void KeyEvaluationChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (sender is not IObservableExpression<TElement, IComparable> observation || e.PropertyName != nameof(IObservableExpression<,>.Evaluation))
            return;
        var keyChanged = false;
        using (var notificationDeferral = DeferNotificationsUntilMutationCompletes())
            lock (access)
                if (!released)
                {
                    keyChanged = KeyEvaluationChangedWithAccess(observation);
                    TakeFaultWithAccess();
                }
        if (keyChanged)
            KeysChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// Takes up a new evaluation of one key of an element, which moves the element where it stays in the order, takes it out where the key began faulting and puts it back where the last of its keys stopped
    /// </summary>
    /// <returns><c>true</c> if the key changed; otherwise, <c>false</c></returns>
    bool KeyEvaluationChangedWithAccess(IObservableExpression<TElement, IComparable> observation)
    {
        if (!entries.TryGetValue(observation.Argument, out var entry))
            return false;
        var keyCount = keySelectors.Length;
        var keyIndex = 0;
        while (keyIndex < keyCount && !ReferenceEquals(entry.KeyAt(keyIndex).Observation, observation))
            ++keyIndex;
        if (keyIndex == keyCount)
            return false;
        ref var key = ref entry.KeyAt(keyIndex);
        var (fault, comparable) = observation.Evaluation;
        var oldFault = key.Fault;
        if (ReferenceEquals(oldFault, fault) && (fault is not null || Equals(key.Comparable, comparable)))
            return false;
        key.Fault = fault;
        key.Comparable = fault is null ? comparable : null;
        if (!ReferenceEquals(oldFault, fault))
        {
            entry.FaultedKeys += (fault is null ? 0 : 1) - (oldFault is null ? 0 : 1);
            RecordFaultsWithAccess(entry);
        }
        if (entry.Node is { } node)
        {
            if (entry.FaultedKeys > 0)
            {
                results.RemoveRange(positions.PrefixWeightBefore(node), node.Weight);
                positions.RemoveAt(positions.IndexOf(node));
                entry.Node = null;
                withheldOccurrences += entry.Occurrences;
            }
            else
                RepositionWithAccess(entry, node);
        }
        else if (entry.FaultedKeys == 0)
        {
            withheldOccurrences -= entry.Occurrences;
            PlaceWithAccess(entry, Enumerable.Repeat(entry.Element, entry.Occurrences));
        }
        return true;
    }

    /// <summary>
    /// Observes the keys of an element, subscribing to each before reading any and reading them only once the element is recorded, so that a change made on another thread in between is taken up once the lock is released rather than lost
    /// </summary>
    ObservableCollectionOrderingComparer<TElement>.Entry ObserveElementWithAccess(TElement element)
    {
        var keyCount = keySelectors.Length;
        var entry = ObservableCollectionOrderingComparer<TElement>.Entry.Create(element, keyCount);
        for (var i = 0; i < keyCount; ++i)
        {
            var observation = collectionObserver.ExpressionObserver.ObserveWithoutOptimization(keySelectors[i], element);
            observation.PropertyChanged += KeyEvaluationChangedHandler;
            entry.KeyAt(i).Observation = observation;
        }
        entries.Add(element, entry);
        for (var i = 0; i < keyCount; ++i)
        {
            ref var key = ref entry.KeyAt(i);
            (key.Fault, key.Comparable) = key.Observation.Evaluation;
            if (key.Fault is { } fault)
            {
                key.Comparable = null;
                ++entry.FaultedKeys;
                faults.Add(new EvaluationFaultException(element, fault));
                faultsChanged = true;
            }
        }
        return entry;
    }

    /// <summary>
    /// Observes the keys of every element of the source, in the order the source first holds each, counting the occurrences of each
    /// </summary>
    List<ObservableCollectionOrderingComparer<TElement>.Entry> ObserveSourceWithAccess()
    {
        var firstOccurrences = new List<ObservableCollectionOrderingComparer<TElement>.Entry>();
        if (!source.HasIndexerPenalty)
            for (int i = 0, ii = source.Count; i < ii; ++i)
                ObserveOccurrenceWithAccess(source[i], firstOccurrences);
        else
            foreach (var element in source)
                ObserveOccurrenceWithAccess(element, firstOccurrences);
        return firstOccurrences;
    }

    void ObserveOccurrenceWithAccess(TElement element, List<ObservableCollectionOrderingComparer<TElement>.Entry> firstOccurrences)
    {
        if (entries.TryGetValue(element, out var entry))
            ++entry.Occurrences;
        else
        {
            entry = ObserveElementWithAccess(element);
            entry.Occurrences = 1;
            firstOccurrences.Add(entry);
        }
    }

    [return: DisposeWhenDiscarded]
    internal IObservableScalarQuery<(int Ahead, int Tied)> ObserveRank(TElement element)
    {
        ObservableCollectionRankQuery<TElement> rankQuery;
        lock (access)
        {
            cachedRankQueries ??= [];
            if (cachedRankQueries.TryGetValue(element, out rankQuery!))
            {
                ++rankQuery.Observations;
                return rankQuery.AsScoped();
            }
        }
        var built = new ObservableCollectionRankQuery<TElement>(collectionObserver, this, element);
        built.Observations = 1;
        built.Initialize();
        lock (access)
        {
            cachedRankQueries ??= [];
            if (!cachedRankQueries.TryGetValue(element, out rankQuery!))
            {
                cachedRankQueries.Add(element, built);
                built.IsCached = true;
                return built.AsScoped();
            }
            ++rankQuery.Observations;
        }
        built.Release();
        return rankQuery.AsScoped();
    }

    /// <summary>
    /// Follows a change of the source one distinct element at a time, delivering the notification of each step before taking the next, so that a subscriber finds this query as each notification leaves it
    /// </summary>
    void FollowSourceChange(NotifyCollectionChangedEventArgs e)
    {
        if (e.Action is NotifyCollectionChangedAction.Reset)
        {
            lock (access)
            {
                if (released)
                    return;
                ReleaseEntriesWithAccess();
                var ordered = new List<TElement>();
                PlaceAllWithAccess(ObserveSourceWithAccess(), ordered);
                results.Reset(ordered);
                TakeFaultWithAccess();
            }
            return;
        }
        if (e.Action is not NotifyCollectionChangedAction.Move)
        {
            if (e.OldItems is { } oldItems && oldItems.Count > 0)
            {
                List<(int Index, ObservableCollectionOrderingComparer<TElement>.Entry Entry, int Count)>? removals = null;
                lock (access)
                {
                    if (released)
                        return;
                    if (oldItems.Count == results.Count + withheldOccurrences)
                    {
                        ReleaseEntriesWithAccess();
                        results.RemoveRange(0, results.Count);
                    }
                    else if (oldItems.Count == 1)
                        RemoveElementOccurrencesWithAccess((TElement)oldItems[0]!, 1);
                    else
                        removals = TakeRemovalsWithAccess(oldItems);
                }
                RaiseNotificationsDeferredSoFar();
                if (removals is not null)
                    for (var i = 0; i < removals.Count;)
                    {
                        lock (access)
                        {
                            if (released)
                                return;
                            i = RemoveRunWithAccess(removals, i);
                        }
                        RaiseNotificationsDeferredSoFar();
                    }
            }
            if (e.NewItems is { } newItems && newItems.Count > 0)
            {
                List<(int Index, ObservableCollectionOrderingComparer<TElement>.Entry Entry, int Count)>? grown = null;
                List<ObservableCollectionOrderingComparer<TElement>.Entry>? arrivals = null;
                lock (access)
                {
                    if (released)
                        return;
                    if (results.Count == 0)
                    {
                        var firstOccurrences = new List<ObservableCollectionOrderingComparer<TElement>.Entry>();
                        for (int i = 0, ii = newItems.Count; i < ii; ++i)
                            ObserveOccurrenceWithAccess((TElement)newItems[i]!, firstOccurrences);
                        var ordered = new List<TElement>();
                        PlaceAllWithAccess(firstOccurrences, ordered);
                        results.InsertRange(0, ordered);
                    }
                    else if (newItems.Count == 1)
                        InsertElementOccurrencesWithAccess((TElement)newItems[0]!, 1, null);
                    else
                        (grown, arrivals) = TakeInsertionsWithAccess(newItems);
                }
                RaiseNotificationsDeferredSoFar();
                if (grown is not null)
                    foreach (var (_, entry, count) in grown)
                    {
                        lock (access)
                        {
                            if (released)
                                return;
                            InsertElementOccurrencesWithAccess(entry.Element, count, count == 1 ? null : Enumerable.Repeat(entry.Element, count).ToArray());
                        }
                        RaiseNotificationsDeferredSoFar();
                    }
                if (arrivals is not null)
                    for (var i = 0; i < arrivals.Count;)
                    {
                        lock (access)
                        {
                            if (released)
                                return;
                            i = PlaceRunWithAccess(arrivals, i);
                        }
                        RaiseNotificationsDeferredSoFar();
                    }
            }
        }
        lock (access)
            if (!released)
                TakeFaultWithAccess();
    }

    void IObservableQueryDependent.OnDependencyCollectionChanged(ObservableQuerySubscription subscription, NotifyCollectionChangedEventArgs e)
    {
        using var notificationDeferral = DeferNotificationsUntilMutationCompletes();
        if (followingSourceChange)
        {
            (pendingSourceChanges ??= new()).Enqueue(e);
            return;
        }
        followingSourceChange = true;
        try
        {
            FollowSourceChange(e);
            while (pendingSourceChanges is { Count: > 0 } pending)
                FollowSourceChange(pending.Dequeue());
        }
        finally
        {
            followingSourceChange = false;
        }
    }

    void IObservableQueryDependent.OnDependencyPropertyChanged(ObservableQuerySubscription subscription, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(OperationFault))
        {
            using var changeHold = HoldOwnChanges();
            lock (access)
                if (!released)
                    InheritOperationFault(source.OperationFault);
        }
    }

    protected override void OnInitialization()
    {
        using var changeHold = HoldChangesOf(source);
        lock (access)
        {
            var ordered = new List<TElement>();
            PlaceAllWithAccess(ObserveSourceWithAccess(), ordered);
            results.Reset(ordered);
            results.CollectionChanged += ResultsCollectionChanged;
            ((INotifyPropertyChanged)results).PropertyChanged += ResultsPropertyChanged;
            TakeFaultWithAccess();
            InheritOperationFault(source.OperationFault);
            sourceSubscription = source.SubscribeDependent(this);
        }
    }

    /// <summary>
    /// Places elements newly observed into an order holding none, sorting those whose keys are all known and holding back those with a key which faults, and lists the whole order
    /// </summary>
    /// <remarks>
    /// The sort is stable, so elements whose keys tie stand in the order the source first holds them, as they would had they been placed one at a time. Occurrences held back are counted afresh, since elements held back before these arrived may have gained occurrences among them
    /// </remarks>
    void PlaceAllWithAccess(List<ObservableCollectionOrderingComparer<TElement>.Entry> firstOccurrences, List<TElement> intoOrder)
    {
        var placeable = new List<ObservableCollectionOrderingComparer<TElement>.Entry>(firstOccurrences.Count);
        foreach (var entry in firstOccurrences)
            if (entry.FaultedKeys == 0)
                placeable.Add(entry);
        var ordered = new List<(ObservableCollectionOrderingComparer<TElement>.Entry Item, int Weight)>(Math.Min(placeable.Count, 2048));
        foreach (var entry in placeable.OrderBy(entry => entry, comparer))
        {
            ordered.Add((entry, entry.Occurrences));
            if (ordered.Count == 2048)
            {
                foreach (var node in positions.InsertRange(positions.Count, ordered))
                    node.Item.Node = node;
                ordered.Clear();
            }
        }
        foreach (var node in positions.InsertRange(positions.Count, ordered))
            node.Item.Node = node;
        withheldOccurrences = 0;
        foreach (var (_, entry) in entries)
            if (entry.Node is null)
                withheldOccurrences += entry.Occurrences;
        intoOrder.Clear();
        for (var node = positions.FirstNode; node is not null; node = positions.Next(node))
            for (int i = 0, ii = node.Weight; i < ii; ++i)
                intoOrder.Add(node.Item.Element);
    }

    void PlaceWithAccess(ObservableCollectionOrderingComparer<TElement>.Entry entry, IEnumerable<TElement> occurrences)
    {
        var index = FindInsertionIndexWithAccess(entry);
        entry.Node = positions.Insert(index, entry, entry.Occurrences);
        results.InsertRange(positions.PrefixWeightBefore(index), occurrences);
    }

    /// <summary>
    /// Places the next of a change's new elements and those after it which belong between the same two elements of the order, as one step, and returns where the next step begins
    /// </summary>
    /// <remarks>
    /// The new elements are sorted and stand held back until placed, so one whose key changes in the meantime has been placed by that change and is passed over here
    /// </remarks>
    int PlaceRunWithAccess(List<ObservableCollectionOrderingComparer<TElement>.Entry> arrivals, int start)
    {
        var entry = arrivals[start];
        if (entry.Node is not null || entry.FaultedKeys > 0)
            return start + 1;
        var index = FindInsertionIndexWithAccess(entry);
        ObservableCollectionOrderingComparer<TElement>.Entry? successor = null;
        var end = start + 1;
        var weight = entry.Occurrences;
        while (end < arrivals.Count && arrivals[end] is { Node: null, FaultedKeys: 0 } next && (index == positions.Count || comparer.Compare(next, successor ??= positions.NodeAt(index).Item) < 0))
        {
            weight += next.Occurrences;
            ++end;
        }
        withheldOccurrences -= weight;
        if (end == start + 1)
        {
            entry.Node = positions.Insert(index, entry, weight);
            if (weight == 1)
            {
                singleOccurrence[0] = entry.Element;
                results.InsertRange(positions.PrefixWeightBefore(index), singleOccurrence);
                singleOccurrence[0] = default!;
            }
            else
                results.InsertRange(positions.PrefixWeightBefore(index), Enumerable.Repeat(entry.Element, weight).ToArray());
            return end;
        }
        var placed = new (ObservableCollectionOrderingComparer<TElement>.Entry Item, int Weight)[end - start];
        var occurrences = new TElement[weight];
        var occurrence = 0;
        for (var i = start; i < end; ++i)
        {
            var arrival = arrivals[i];
            placed[i - start] = (arrival, arrival.Occurrences);
            for (var j = 0; j < arrival.Occurrences; ++j)
                occurrences[occurrence++] = arrival.Element;
        }
        foreach (var node in positions.InsertRange(index, placed))
            node.Item.Node = node;
        results.InsertRange(positions.PrefixWeightBefore(index), occurrences);
        return end;
    }

    internal bool QueryDisposed(ObservableCollectionRankQuery<TElement> rankQuery)
    {
        lock (access)
        {
            var remaining = --rankQuery.Observations;
            if (remaining < 0)
                throw new InvalidOperationException("an observation was released more times than it was acquired");
            if (remaining == 0)
            {
                if (rankQuery.IsCached)
                    cachedRankQueries!.Remove(rankQuery.Element);
                return true;
            }
        }
        return false;
    }

    /// <summary>
    /// Counts the occurrences which sort strictly ahead of an element and those which sort level with it, the element's own included
    /// </summary>
    /// <remarks>
    /// The distinct elements level with the element sit together around its own place in the order, so two gallops outward from that place, each followed by a search over the span it found, give the first of them and the first after them; the weights before each are the counts. Where nothing is level with it this compares it with its two neighbors only
    /// </remarks>
    internal (Exception? Fault, (int Ahead, int Tied) Result, bool Unmatched) RankOf(TElement element)
    {
        lock (access)
        {
            if (OperationFault is { } fault)
                return (fault, default, false);
            if (!entries.TryGetValue(element, out var entry) || entry.Node is null)
                return (ExceptionHelper.SequenceContainsNoMatchingElement, default, true);
            var own = entry.Node;
            var index = positions.IndexOf(own);
            var firstLevel = LevelBoundaryWithAccess(entry, own, index, -1);
            var firstAfter = LevelBoundaryWithAccess(entry, own, index, 1);
            var ahead = positions.PrefixWeightBefore(firstLevel);
            return (null, (ahead, positions.PrefixWeightBefore(firstAfter) - ahead), false);
        }
    }

    /// <summary>
    /// Finds, from an element's own place in the order, the first distinct element level with it when searching back, or the first after those level with it when searching forward, by galloping away from its place until something is not level with it and then searching the last step
    /// </summary>
    int LevelBoundaryWithAccess(ObservableCollectionOrderingComparer<TElement>.Entry entry, PrefixWeightedSequenceNode<ObservableCollectionOrderingComparer<TElement>.Entry> own, int index, int direction)
    {
        var finger = own;
        var fingerIndex = index;
        var level = index;
        var step = 1;
        var count = positions.Count;
        int unlevel;
        while (true)
        {
            var probe = index + direction * step;
            if (probe < 0 || probe >= count)
            {
                unlevel = probe < 0 ? -1 : count;
                break;
            }
            var node = positions.NodeAtFrom(finger, fingerIndex, probe);
            finger = node;
            fingerIndex = probe;
            if (comparer.Compare(entry, node.Item) != 0)
            {
                unlevel = probe;
                break;
            }
            level = probe;
            step <<= 1;
        }
        var low = direction < 0 ? unlevel + 1 : level + 1;
        var high = direction < 0 ? level : unlevel;
        while (low < high)
        {
            var middle = low + (high - low) / 2;
            var node = positions.NodeAtFrom(finger, fingerIndex, middle);
            finger = node;
            fingerIndex = middle;
            if (comparer.Compare(entry, node.Item) == 0 == direction < 0)
                high = middle;
            else
                low = middle + 1;
        }
        return low;
    }

    /// <summary>
    /// Records the faults of an element's keys afresh, which is how one of them changing is recorded
    /// </summary>
    void RecordFaultsWithAccess(ObservableCollectionOrderingComparer<TElement>.Entry entry)
    {
        faults.RemoveKey(entry.Element, EqualityComparer<TElement>.Default);
        for (int i = 0, ii = keySelectors.Length; i < ii; ++i)
            if (entry.KeyAt(i).Fault is { } fault)
                faults.Add(new EvaluationFaultException(entry.Element, fault));
        faultsChanged = true;
    }

    void ReleaseEntriesWithAccess()
    {
        foreach (var entry in entries.Values)
            for (int i = 0, ii = keySelectors.Length; i < ii; ++i)
                entry.KeyAt(i).Observation.Dispose();
        entries.Clear();
        positions.Clear();
        withheldOccurrences = 0;
        faults.Clear();
        faultsChanged = true;
    }

    void ReleaseEntryWithAccess(ObservableCollectionOrderingComparer<TElement>.Entry entry)
    {
        entries.Remove(entry.Element);
        for (int i = 0, ii = keySelectors.Length; i < ii; ++i)
            entry.KeyAt(i).Observation.Dispose();
        if (entry.FaultedKeys > 0)
        {
            faults.RemoveKey(entry.Element, EqualityComparer<TElement>.Default);
            faultsChanged = true;
        }
    }

    /// <summary>
    /// Forgets the specified number of occurrences of an element, which takes it out of the order and stops observing its keys where none remain
    /// </summary>
    void RemoveElementOccurrencesWithAccess(TElement element, int removedCount)
    {
        if (!entries.TryGetValue(element, out var entry))
            return;
        if (entry.Node is { } node)
        {
            results.RemoveRange(positions.PrefixWeightBefore(node), removedCount);
            if (removedCount < node.Weight)
                positions.SetWeight(node, node.Weight - removedCount);
            else
            {
                positions.RemoveAt(positions.IndexOf(node));
                entry.Node = null;
            }
        }
        else
            withheldOccurrences -= removedCount;
        entry.Occurrences -= removedCount;
        if (entry.Occurrences <= 0)
            ReleaseEntryWithAccess(entry);
    }

    /// <summary>
    /// Takes the next of a change's removals and those after it which stand immediately before it in the order and leave it entirely out of the order as one step, and returns where the next step begins
    /// </summary>
    /// <remarks>
    /// The removals run from the last place in the order to the first, so the places they recorded stay true as each step is taken unless a key changes in the meantime; a step of more than one removal is taken only once each of their places is confirmed
    /// </remarks>
    int RemoveRunWithAccess(List<(int Index, ObservableCollectionOrderingComparer<TElement>.Entry Entry, int Count)> removals, int start)
    {
        var (_, entry, count) = removals[start];
        var end = start + 1;
        if (entry.Node is { } node && count == node.Weight)
            while (end < removals.Count && removals[end].Index == removals[end - 1].Index - 1 && removals[end].Entry.Node is { } nextNode && removals[end].Count == nextNode.Weight)
                ++end;
        if (end > start + 1)
            for (var i = start; i < end; ++i)
                if (positions.IndexOf(removals[i].Entry.Node!) != removals[i].Index)
                {
                    end = start + 1;
                    break;
                }
        if (end == start + 1)
        {
            RemoveElementOccurrencesWithAccess(entry.Element, count);
            return end;
        }
        var first = removals[end - 1].Index;
        var weight = 0;
        for (var i = start; i < end; ++i)
            weight += removals[i].Count;
        results.RemoveRange(positions.PrefixWeightBefore(first), weight);
        positions.RemoveRange(first, end - start);
        for (var i = start; i < end; ++i)
        {
            var removed = removals[i].Entry;
            removed.Node = null;
            removed.Occurrences = 0;
            ReleaseEntryWithAccess(removed);
        }
        return end;
    }

    void RepositionWithAccess(ObservableCollectionOrderingComparer<TElement>.Entry entry, PrefixWeightedSequenceNode<ObservableCollectionOrderingComparer<TElement>.Entry> node)
    {
        var currentIndex = positions.IndexOf(node);
        var destinationIndex = FindDestinationWithAccess(entry, node, currentIndex);
        if (destinationIndex == currentIndex)
            return;
        var startingIndex = positions.PrefixWeightBefore(currentIndex);
        positions.Move(node, destinationIndex);
        results.MoveRange(startingIndex, positions.PrefixWeightBefore(node), node.Weight);
    }

    /// <summary>
    /// Patches the snapshot kept for enumerations with a change of one element of the results, copying it first where an enumeration still reads it, and lets it go for any other change or once it has been patched more often than it has been read
    /// </summary>
    void PatchEnumerationSnapshotWithAccess(NotifyCollectionChangedEventArgs e)
    {
        if (enumerationSnapshot is not { } snapshot)
            return;
        var single = e.Action switch
        {
            NotifyCollectionChangedAction.Add => e.NewItems is { Count: 1 },
            NotifyCollectionChangedAction.Remove => e.OldItems is { Count: 1 },
            NotifyCollectionChangedAction.Move => e.OldItems is { Count: 1 },
            _ => false
        };
        if (!single || ++enumerationSnapshotPatches > maximumEnumerationSnapshotPatches)
        {
            enumerationSnapshot = null;
            enumerationSnapshotShared = false;
            return;
        }
        if (enumerationSnapshotShared)
        {
            if (Volatile.Read(ref liveEnumerations) > 0)
                enumerationSnapshot = snapshot = new List<TElement>(snapshot);
            enumerationSnapshotShared = false;
        }
        switch (e.Action)
        {
            case NotifyCollectionChangedAction.Add:
                snapshot.Insert(e.NewStartingIndex, (TElement)e.NewItems![0]!);
                break;
            case NotifyCollectionChangedAction.Remove:
                snapshot.RemoveAt(e.OldStartingIndex);
                break;
            default:
                var items = CollectionsMarshal.AsSpan(snapshot);
                var oldIndex = e.OldStartingIndex;
                var newIndex = e.NewStartingIndex;
                var moved = items[oldIndex];
                if (oldIndex < newIndex)
                    items.Slice(oldIndex + 1, newIndex - oldIndex).CopyTo(items[oldIndex..]);
                else
                    items.Slice(newIndex, oldIndex - newIndex).CopyTo(items[(newIndex + 1)..]);
                items[newIndex] = moved;
                break;
        }
    }

    void ResultsCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        PatchEnumerationSnapshotWithAccess(e);
        OnCollectionChanged(e);
    }

    void ResultsPropertyChanged(object? sender, PropertyChangedEventArgs e) =>
        OnPropertyChanged(e);

    /// <summary>
    /// Merges the entries of a list which stand at one place in the order, counting their occurrences together, after sorting it from the last place to the first
    /// </summary>
    static void MergeByPlace(List<(int Index, ObservableCollectionOrderingComparer<TElement>.Entry Entry, int Count)> listed)
    {
        listed.Sort(static (x, y) => y.Index.CompareTo(x.Index));
        var distinct = 0;
        for (int i = 0, ii = listed.Count; i < ii; ++i)
        {
            var item = listed[i];
            if (distinct > 0 && ReferenceEquals(listed[distinct - 1].Entry, item.Entry))
            {
                var previous = listed[distinct - 1];
                listed[distinct - 1] = (previous.Index, previous.Entry, previous.Count + item.Count);
            }
            else
                listed[distinct++] = item;
        }
        listed.RemoveRange(distinct, listed.Count - distinct);
    }

    void TakeFaultWithAccess()
    {
        if (!faultsChanged)
            return;
        faultsChanged = false;
        OperationFault = faults.Fault;
    }

    /// <summary>
    /// Takes up a change's new elements at once where they need no step of their own: observes each element new to this query and holds its occurrences back until it is placed, and adds occurrences of an element held back to those held back; lists the elements already in the order with how many occurrences each gains, and those new to this query whose keys are known, sorted, with elements whose keys tie in the order they arrived
    /// </summary>
    (List<(int Index, ObservableCollectionOrderingComparer<TElement>.Entry Entry, int Count)>? Grown, List<ObservableCollectionOrderingComparer<TElement>.Entry> Arrivals) TakeInsertionsWithAccess(IList newItems)
    {
        List<(int Index, ObservableCollectionOrderingComparer<TElement>.Entry Entry, int Count)>? grown = null;
        var arrivals = new List<ObservableCollectionOrderingComparer<TElement>.Entry>(newItems.Count);
        for (int i = 0, ii = newItems.Count; i < ii; ++i)
        {
            var element = (TElement)newItems[i]!;
            if (entries.TryGetValue(element, out var entry))
            {
                if (entry.Node is { } node)
                    (grown ??= []).Add((positions.IndexOf(node), entry, 1));
                else
                {
                    ++entry.Occurrences;
                    ++withheldOccurrences;
                }
            }
            else
            {
                entry = ObserveElementWithAccess(element);
                entry.Occurrences = 1;
                ++withheldOccurrences;
                if (entry.FaultedKeys == 0)
                    arrivals.Add(entry);
            }
        }
        if (grown is not null)
            MergeByPlace(grown);
        if (arrivals.Count > 16)
            return (grown, [..arrivals.OrderBy(entry => entry, comparer)]);
        for (var i = 1; i < arrivals.Count; ++i)
        {
            var arrival = arrivals[i];
            var j = i;
            while (j > 0 && comparer.Compare(arrivals[j - 1], arrival) > 0)
            {
                arrivals[j] = arrivals[j - 1];
                --j;
            }
            arrivals[j] = arrival;
        }
        return (grown, arrivals);
    }

    /// <summary>
    /// Takes the occurrences of a change's removed elements which are held back out at once, and lists the elements in the order with how many occurrences of each to remove, from the last place in the order to the first
    /// </summary>
    List<(int Index, ObservableCollectionOrderingComparer<TElement>.Entry Entry, int Count)> TakeRemovalsWithAccess(IList oldItems)
    {
        var removals = new List<(int Index, ObservableCollectionOrderingComparer<TElement>.Entry Entry, int Count)>(oldItems.Count);
        for (int i = 0, ii = oldItems.Count; i < ii; ++i)
        {
            if (!entries.TryGetValue((TElement)oldItems[i]!, out var entry))
                continue;
            if (entry.Node is { } node)
                removals.Add((positions.IndexOf(node), entry, 1));
            else
            {
                --withheldOccurrences;
                if (--entry.Occurrences <= 0)
                    ReleaseEntryWithAccess(entry);
            }
        }
        MergeByPlace(removals);
        return removals;
    }

    public override string ToString() =>
        $"ordering of {source} by {string.Join(" then ", SelectorsAndDirections.Select(selectorAndDirection => $"{selectorAndDirection.keySelectorExpression}{(selectorAndDirection.isDescending ? " descending" : string.Empty)}"))}";
}
