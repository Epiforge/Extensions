namespace Epiforge.Extensions.Expressions.Observable.Query;

sealed class ObservableCollectionWhereQuery<TElement>(CollectionObserver collectionObserver, ObservableCollectionQuery<TElement> source, Expression<Func<TElement, bool>> predicate) :
    ObservableCollectionQuery<TElement>(collectionObserver),
    IObservableQueryDependent
{
    sealed class SnapshotEnumerator :
        IEnumerator<TElement>
    {
        internal SnapshotEnumerator(ObservableCollectionWhereQuery<TElement> query, List<TElement> snapshot)
        {
            this.query = query;
            this.snapshot = snapshot;
            enumerator = snapshot.GetEnumerator();
        }

        List<TElement>.Enumerator enumerator;
        bool isDisposed;
        readonly ObservableCollectionWhereQuery<TElement> query;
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
            query.EnumerationEnded();
        }

        public bool MoveNext() =>
            enumerator.MoveNext();

        public void Reset() =>
            enumerator = snapshot.GetEnumerator();
    }

    const int maximumEnumerationSnapshotPatches = 128;
    /// <summary>
    /// How many observations are placed into the memberships at once, which keeps every array made to place them under the size the runtime puts on the large object heap
    /// </summary>
    const int placementChunk = 2048;

    readonly object access = new();
    int count;
    int cursorIndex = -1;
    PrefixWeightedSequenceNode<IObservableExpression<TElement, bool>>? cursorNode;
    readonly IEqualityComparer<TElement> elementComparer = EqualityComparer<TElement>.Default;
    List<TElement>? enumerationSnapshot;
    int enumerationSnapshotPatches;
    bool enumerationSnapshotShared;
    int liveEnumerations;
    readonly PrefixWeightedSequence<IObservableExpression<TElement, bool>> memberships = new();
    PropertyChangedEventHandler? observableExpressionPropertyChangedHandler;
    /// <summary>
    /// What the query keeps of each observation of an element, made with the first element, since a query built over a source with nothing in it often never has one
    /// </summary>
    Dictionary<IObservableExpression<TElement, bool>, (NodeSet<IObservableExpression<TElement, bool>> Nodes, Exception? Fault)>? observableExpressionStates;
    internal readonly Expression<Func<TElement, bool>> Predicate = predicate;
    bool released;
    ObservableQuerySubscription? sourceSubscription;

    public override TElement this[int index]
    {
        get
        {
            lock (access)
            {
                if (index < 0 || index >= count)
                    throw ExceptionHelper.IndexArgumentWasOutOfRange;
                if (enumerationSnapshot is { } snapshot)
                    return snapshot[index];
                var node = cursorNode is { } finger ? memberships.NodeAtWeightFrom(finger, cursorIndex, index) : memberships.NodeAtWeight(index);
                if (node is null)
                    throw ExceptionHelper.IndexArgumentWasOutOfRange;
                cursorIndex = index;
                cursorNode = node;
                return node.Item.Argument;
            }
        }
    }

    private protected override int CurrentCount =>
        count;

    internal override bool HasIndexerPenalty =>
        true;

    protected override bool Dispose(bool disposing)
    {
        if (disposing)
        {
            var removedFromCache = source.QueryDisposed(this);
            if (removedFromCache)
            {
                ExceptionDispatchInfo? thrown = null;
                lock (access)
                {
                    released = true;
                    ReleaseObservationsWithAccess(ref thrown);
                    source.UnsubscribeDependent(sourceSubscription!);
                    enumerationSnapshot = null;
                    enumerationSnapshotShared = false;
                }
                RemovedFromCache();
                thrown?.Throw();
            }
            return removedFromCache;
        }
        return true;
    }

    void EnumerationEnded() =>
        Interlocked.Decrement(ref liveEnumerations);

    void FlipMembershipWithAccess(PrefixWeightedSequenceNode<IObservableExpression<TElement, bool>> node, bool newResult)
    {
        var newWeight = newResult ? 1 : 0;
        if (node.Weight == newWeight)
            return;
        var isPatchingSnapshot = TryBeginEnumerationSnapshotPatchWithAccess(out var snapshot);
        var isChangeObserved = IsChangeObserved;
        var translatedIndex = 0;
        if (isPatchingSnapshot || isChangeObserved)
            memberships.SetWeight(node, newWeight, out translatedIndex);
        else
            memberships.SetWeight(node, newWeight);
        cursorNode = null;
        if (isPatchingSnapshot)
        {
            if (newResult)
                snapshot!.Insert(translatedIndex, node.Item.Argument);
            else
                snapshot!.RemoveAt(translatedIndex);
        }
        count += newResult ? 1 : -1;
        if (isChangeObserved)
            OnCollectionChanged(new NotifyCollectionChangedEventArgs(newResult ? NotifyCollectionChangedAction.Add : NotifyCollectionChangedAction.Remove, node.Item.Argument, translatedIndex));
        else
            AnnounceCountOfUnobservedChange();
    }

    public override IEnumerator<TElement> GetEnumerator()
    {
        lock (access)
        {
            var snapshot = UseEnumerationSnapshotWithAccess();
            enumerationSnapshotShared = true;
            Interlocked.Increment(ref liveEnumerations);
            return new SnapshotEnumerator(this, snapshot);
        }
    }

    /// <summary>
    /// Yields the one handler this query attaches to every observation it makes, since a method group converts to a new delegate at each conversion and this one is converted twice for every element
    /// </summary>
    PropertyChangedEventHandler ObservableExpressionPropertyChangedHandler =>
        observableExpressionPropertyChangedHandler ??= ObservableExpressionPropertyChanged;

    void ObservableExpressionPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        using var notificationDeferral = DeferNotificationsUntilMutationCompletes();
        if (sender is not IObservableExpression<TElement, bool> observableExpression || e.PropertyName != nameof(IObservableExpression<,>.Evaluation))
            return;
        lock (access)
        {
            if (released)
                return;
            if (observableExpressionStates is not { } states || !states.TryGetValue(observableExpression, out var state))
                return;
            var (newFault, newResult) = observableExpression.Evaluation;
            if (FaultList.ExchangeElementFault(OwnOperationFault, observableExpression.Argument, elementComparer, state.Fault, newFault, out var newOperationFault))
            {
                states[observableExpression] = (state.Nodes, newFault);
                OperationFault = newOperationFault;
            }
            var nodes = state.Nodes;
            if (nodes.Count == 1)
                FlipMembershipWithAccess(nodes[0], newResult);
            else
            {
                var orderedNodes = new List<(int Index, PrefixWeightedSequenceNode<IObservableExpression<TElement, bool>> Node)>(nodes.Count);
                for (int i = 0, ii = nodes.Count; i < ii; ++i)
                    orderedNodes.Add((memberships.IndexOf(nodes[i]), nodes[i]));
                orderedNodes.Sort((first, second) => first.Index.CompareTo(second.Index));
                for (int i = 0, ii = orderedNodes.Count; i < ii; ++i)
                    FlipMembershipWithAccess(orderedNodes[i].Node, newResult);
            }
        }
    }

    /// <summary>
    /// Observes an element, subscribing to the first observation of it before reading it, so that a change made on another thread in between is taken up once the lock is released rather than lost
    /// </summary>
    /// <summary>
    /// Observes an element, subscribing to the observation before reading it, and records it to be placed in the memberships by <see cref="PlaceObservedWithAccess"/> together with those observed beside it
    /// </summary>
    void ObserveElementWithAccess(TElement element, Observed observed, ref FaultList? faultList, ref int runningCount)
    {
        var observableExpression = collectionObserver.ExpressionObserver.ObserveWithoutOptimization(Predicate, element);
        observableExpression.PropertyChanged += ObservableExpressionPropertyChangedHandler;
        var (fault, result) = observableExpression.Evaluation;
        observed.Add(observableExpression, result ? 1 : 0, fault);
        if (fault is not null)
            (faultList ??= new()).Add(new EvaluationFaultException(element, fault));
        if (result)
            ++runningCount;
    }

    /// <summary>
    /// The observations made of a run of elements, in order, each with its weight, and their faults, kept only where one of them has a fault
    /// </summary>
    sealed class Observed(int capacity) :
        IReadOnlyList<(IObservableExpression<TElement, bool> Item, int Weight)>
    {
        int count;
        Exception?[]? faults;
        (IObservableExpression<TElement, bool> Item, int Weight)[] items = capacity == 0 ? [] : new (IObservableExpression<TElement, bool> Item, int Weight)[capacity];

        public (IObservableExpression<TElement, bool> Item, int Weight) this[int index] =>
            items[index];

        public int Count =>
            count;

        internal void Add(IObservableExpression<TElement, bool> item, int weight, Exception? fault)
        {
            if (count == items.Length)
                Array.Resize(ref items, Math.Max(4, count * 2));
            if (fault is not null)
            {
                faults ??= new Exception?[items.Length];
                if (faults.Length < items.Length)
                    Array.Resize(ref faults, items.Length);
                faults[count] = fault;
            }
            items[count++] = (item, weight);
        }

        internal void Clear()
        {
            count = 0;
            if (faults is { } recorded)
                Array.Clear(recorded);
        }

        internal Exception? FaultAt(int index) =>
            faults is { } recorded && index < recorded.Length ? recorded[index] : null;

        public IEnumerator<(IObservableExpression<TElement, bool> Item, int Weight)> GetEnumerator()
        {
            for (var i = 0; i < count; ++i)
                yield return items[i];
        }

        IEnumerator IEnumerable.GetEnumerator() =>
            GetEnumerator();
    }

    /// <summary>
    /// Places observations made by <see cref="ObserveElementWithAccess"/> into the memberships at once and records what the query keeps of each, letting go of a second subscription where two of them were one observation
    /// </summary>
    /// <summary>
    /// Observes every element of the source in order, placing them at the end in runs short enough that no array made to place them is large enough for the large object heap
    /// </summary>
    /// <summary>
    /// Observes every element of the source; where observing one throws, the observations of the run not yet placed are let go of before the exception is thrown again, so that the caller need let go only of those placed
    /// </summary>
    void ObserveSourceWithAccess(ref FaultList? faultList, ref int runningCount)
    {
        var observed = new Observed(source.HasIndexerPenalty ? 0 : Math.Min(source.Count, placementChunk));
        try
        {
            ObserveSourceWithAccess(observed, ref faultList, ref runningCount);
        }
        catch
        {
            ExceptionDispatchInfo? alsoThrown = null;
            for (int i = 0, ii = observed.Count; i < ii; ++i)
            {
                var observableExpression = observed[i].Item;
                observableExpression.PropertyChanged -= ObservableExpressionPropertyChangedHandler;
                DisposePastAThrow(observableExpression, ref alsoThrown);
            }
            throw;
        }
    }

    void ObserveSourceWithAccess(Observed observed, ref FaultList? faultList, ref int runningCount)
    {
        if (!source.HasIndexerPenalty)
            for (int i = 0, ii = source.Count; i < ii; ++i)
            {
                ObserveElementWithAccess(source[i], observed, ref faultList, ref runningCount);
                if (observed.Count == placementChunk)
                {
                    PlaceObservedWithAccess(memberships.Count, observed);
                    observed.Clear();
                }
            }
        else
            foreach (var element in source)
            {
                ObserveElementWithAccess(element, observed, ref faultList, ref runningCount);
                if (observed.Count == placementChunk)
                {
                    PlaceObservedWithAccess(memberships.Count, observed);
                    observed.Clear();
                }
            }
        PlaceObservedWithAccess(memberships.Count, observed);
    }

    void PlaceObservedWithAccess(int index, Observed observed)
    {
        if (observed.Count == 0)
            return;
        var nodes = memberships.InsertRange(index, observed);
        for (var i = 0; i < nodes.Length; ++i)
        {
            var node = nodes[i];
            var observableExpression = node.Item;
            ref var state = ref StateOfWithAccess(observableExpression);
            if (Unsafe.IsNullRef(ref state))
                (observableExpressionStates ??= []).Add(observableExpression, (new(node), observed.FaultAt(i)));
            else
            {
                observableExpression.PropertyChanged -= ObservableExpressionPropertyChangedHandler;
                state.Nodes.Add(node);
            }
        }
    }

    protected override void OnInitialization()
    {
        using var changeHold = HoldChangesOf(source);
        lock (access)
        {
            FaultList? faultList = null;
            var runningCount = 0;
            try
            {
                ObserveSourceWithAccess(ref faultList, ref runningCount);
            }
            catch
            {
                released = true;
                ExceptionDispatchInfo? alsoThrown = null;
                ReleaseObservationsWithAccess(ref alsoThrown);
                throw;
            }
            count = runningCount;
            OperationFault = faultList?.Fault;
            InheritOperationFault(source.OperationFault);
            sourceSubscription = source.SubscribeDependent(this);
        }
    }

    /// <summary>
    /// Finds what the query keeps of an observation, which is a null reference where it keeps nothing of it, including where it has yet to keep anything at all
    /// </summary>
    ref (NodeSet<IObservableExpression<TElement, bool>> Nodes, Exception? Fault) StateOfWithAccess(IObservableExpression<TElement, bool> observableExpression)
    {
        if (observableExpressionStates is { } states)
            return ref CollectionsMarshal.GetValueRefOrNullRef(states, observableExpression);
        return ref Unsafe.NullRef<(NodeSet<IObservableExpression<TElement, bool>> Nodes, Exception? Fault)>();
    }

    /// <summary>
    /// Lets go of every observation of an element; one whose letting go throws does not keep the others from being let go of, and the first exception is kept in the place specified for the caller to throw once it has finished
    /// </summary>
    void ReleaseObservationsWithAccess(ref ExceptionDispatchInfo? thrown)
    {
        if (observableExpressionStates is not { } states)
            return;
        foreach (var (observableExpression, state) in states)
        {
            observableExpression.PropertyChanged -= ObservableExpressionPropertyChangedHandler;
            for (int i = 0, ii = state.Nodes.Count; i < ii; ++i)
                DisposePastAThrow(observableExpression, ref thrown);
        }
        states.Clear();
    }

    void ReleaseMembershipWithAccess(PrefixWeightedSequenceNode<IObservableExpression<TElement, bool>> node)
    {
        var observableExpression = node.Item;
        ref var state = ref CollectionsMarshal.GetValueRefOrNullRef(observableExpressionStates!, observableExpression);
        state.Nodes.Remove(node);
        if (state.Nodes.Count == 0)
        {
            observableExpressionStates!.Remove(observableExpression);
            observableExpression.PropertyChanged -= ObservableExpressionPropertyChangedHandler;
        }
    }

    bool TryBeginEnumerationSnapshotPatchWithAccess([NotNullWhen(true)] out List<TElement>? snapshot)
    {
        if (enumerationSnapshot is { } existing && ++enumerationSnapshotPatches <= maximumEnumerationSnapshotPatches)
        {
            if (enumerationSnapshotShared)
            {
                if (Volatile.Read(ref liveEnumerations) > 0)
                {
                    existing = new List<TElement>(existing);
                    enumerationSnapshot = existing;
                }
                enumerationSnapshotShared = false;
            }
            snapshot = existing;
            return true;
        }
        enumerationSnapshot = null;
        enumerationSnapshotShared = false;
        snapshot = null;
        return false;
    }

    [SuppressMessage("Maintainability", "CA1502: Avoid excessive complexity", Justification = @"Splitting this up into more methods is ¯\_(ツ)_/¯")]
    void IObservableQueryDependent.OnDependencyCollectionChanged(ObservableQuerySubscription subscription, NotifyCollectionChangedEventArgs e) =>
        SourceCollectionChanged(e);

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

    void SourceCollectionChanged(NotifyCollectionChangedEventArgs e)
    {
        using var notificationDeferral = DeferNotificationsUntilMutationCompletes();
        lock (access)
        {
            if (released)
                return;
            cursorNode = null;
            FaultList? faultList = null;
            NotifyCollectionChangedEventArgs? eventArgs = null;
            var newCount = 0;
            switch (e.Action)
            {
                case NotifyCollectionChangedAction.Remove when e.NewItems is null && e.OldStartingIndex == 0 && e.OldItems is { } removedAll && removedAll.Count == memberships.Count:
                    var removedItems = new ChangedElements<TElement>();
                    for (var node = memberships.FirstNode; node is not null; node = memberships.Next(node))
                        if (node.Weight == 1)
                            removedItems.Add(node.Item.Argument);
                    if (observableExpressionStates is { } removedStates)
                    {
                        foreach (var (observableExpression, state) in removedStates)
                        {
                            if (state.Fault is not null)
                                faultList ??= new FaultList();
                            observableExpression.PropertyChanged -= ObservableExpressionPropertyChangedHandler;
                            for (int i = 0, ii = state.Nodes.Count; i < ii; ++i)
                                DisposeWhileMutating(observableExpression);
                        }
                        removedStates.Clear();
                    }
                    memberships.Clear();
                    enumerationSnapshot = null;
                    enumerationSnapshotShared = false;
                    if (removedItems.Count > 0)
                        eventArgs = removedItems.ToRemoval(0);
                    break;
                case NotifyCollectionChangedAction.Add:
                case NotifyCollectionChangedAction.Replace:
                case NotifyCollectionChangedAction.Remove:
                    var oldItems = new ChangedElements<TElement>();
                    if (e.OldItems is not null && e.OldStartingIndex >= 0)
                    {
                        var removedNodes = e.OldItems.Count == 1 ? null : memberships.RemoveRange(e.OldStartingIndex, e.OldItems.Count);
                        for (var i = e.OldItems.Count - 1; i >= 0; --i)
                        {
                            var element = (TElement)e.OldItems[i]!;
                            var node = removedNodes is null ? memberships.RemoveAt(e.OldStartingIndex) : removedNodes[i];
                            var observableExpression = node.Item;
                            var fault = observableExpressionStates![observableExpression].Fault;
                            ReleaseMembershipWithAccess(node);
                            if (fault is not null)
                            {
                                faultList ??= new FaultList(OwnOperationFault);
                                faultList.RemoveElementOccurrence(observableExpression.Argument, elementComparer);
                            }
                            if (node.Weight == 1)
                                oldItems.Add(element);
                            DisposeWhileMutating(observableExpression);
                        }
                    }
                    oldItems.Reverse();
                    var newItems = new ChangedElements<TElement>();
                    if (e.NewItems is { Count: 1 } && e.NewStartingIndex >= 0)
                    {
                        var element = (TElement)e.NewItems[0]!;
                        var observableExpression = collectionObserver.ExpressionObserver.ObserveWithoutOptimization(Predicate, element);
                        ref var state = ref StateOfWithAccess(observableExpression);
                        var isObserved = !Unsafe.IsNullRef(ref state);
                        if (!isObserved)
                            observableExpression.PropertyChanged += ObservableExpressionPropertyChangedHandler;
                        var (fault, result) = observableExpression.Evaluation;
                        var node = memberships.Insert(e.NewStartingIndex, observableExpression, result ? 1 : 0);
                        if (isObserved)
                            state.Nodes.Add(node);
                        else
                            (observableExpressionStates ??= []).Add(observableExpression, (new(node), fault));
                        if (fault is not null)
                        {
                            faultList ??= new FaultList(OwnOperationFault);
                            faultList.Check(observableExpression);
                        }
                        if (result)
                            newItems.Add(element);
                    }
                    else if (e.NewItems is not null && e.NewStartingIndex >= 0)
                    {
                        var observed = new Observed(Math.Min(e.NewItems.Count, placementChunk));
                        var placed = 0;
                        for (var i = 0; i < e.NewItems.Count; ++i)
                        {
                            var element = (TElement)e.NewItems[i]!;
                            var observableExpression = collectionObserver.ExpressionObserver.ObserveWithoutOptimization(Predicate, element);
                            observableExpression.PropertyChanged += ObservableExpressionPropertyChangedHandler;
                            var (fault, result) = observableExpression.Evaluation;
                            observed.Add(observableExpression, result ? 1 : 0, fault);
                            if (result)
                                newItems.Add(element);
                            if (observed.Count == placementChunk || i == e.NewItems.Count - 1)
                            {
                                PlaceObservedWithAccess(e.NewStartingIndex + placed, observed);
                                for (var j = 0; j < observed.Count; ++j)
                                    if (observed.FaultAt(j) is not null)
                                    {
                                        faultList ??= new FaultList(OwnOperationFault);
                                        faultList.Check(observed[j].Item);
                                    }
                                placed += observed.Count;
                                observed.Clear();
                            }
                        }
                    }
                    if (newItems.Count > 0)
                    {
                        var translatedIndex = memberships.PrefixWeightBefore(e.NewStartingIndex);
                        eventArgs = oldItems.Count > 0 ? newItems.ToReplacementOf(oldItems, translatedIndex) : newItems.ToAddition(translatedIndex);
                        if (TryBeginEnumerationSnapshotPatchWithAccess(out var snapshot))
                        {
                            if (oldItems.Count > 0)
                                snapshot.RemoveRange(translatedIndex, oldItems.Count);
                            newItems.InsertInto(snapshot, translatedIndex);
                        }
                    }
                    else if (oldItems.Count > 0)
                    {
                        var translatedIndex = memberships.PrefixWeightBefore(e.OldStartingIndex);
                        eventArgs = oldItems.ToRemoval(translatedIndex);
                        if (TryBeginEnumerationSnapshotPatchWithAccess(out var snapshot))
                            snapshot.RemoveRange(translatedIndex, oldItems.Count);
                    }
                    newCount = count + newItems.Count - oldItems.Count;
                    break;
                case NotifyCollectionChangedAction.Move:
                    if (e.OldItems is not null && e.OldItems.Count > 0)
                    {
                        var oldStartingIndex = memberships.PrefixWeightBefore(e.OldStartingIndex);
                        var movedItems = new ChangedElements<TElement>();
                        var movedNode = memberships.NodeAt(e.OldStartingIndex);
                        for (var i = 0; i < e.OldItems.Count && movedNode is not null; ++i)
                        {
                            if (movedNode.Weight == 1)
                                movedItems.Add(movedNode.Item.Argument);
                            movedNode = memberships.Next(movedNode);
                        }
                        memberships.MoveRange(e.OldStartingIndex, e.NewStartingIndex, e.OldItems.Count);
                        var newStartingIndex = memberships.PrefixWeightBefore(e.NewStartingIndex);
                        if (oldStartingIndex != newStartingIndex && movedItems.Count > 0)
                        {
                            eventArgs = movedItems.ToMove(newStartingIndex, oldStartingIndex);
                            if (TryBeginEnumerationSnapshotPatchWithAccess(out var snapshot))
                            {
                                snapshot.RemoveRange(oldStartingIndex, movedItems.Count);
                                movedItems.InsertInto(snapshot, newStartingIndex);
                            }
                        }
                    }
                    break;
                case NotifyCollectionChangedAction.Reset:
                    faultList = new FaultList();
                    if (observableExpressionStates is { } resetStates)
                    {
                        foreach (var (observableExpression, state) in resetStates)
                        {
                            observableExpression.PropertyChanged -= ObservableExpressionPropertyChangedHandler;
                            for (int i = 0, ii = state.Nodes.Count; i < ii; ++i)
                                DisposeWhileMutating(observableExpression);
                        }
                        resetStates.Clear();
                    }
                    memberships.Clear();
                    enumerationSnapshot = null;
                    enumerationSnapshotShared = false;
                    ObserveSourceWithAccess(ref faultList, ref newCount);
                    eventArgs = new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Reset);
                    break;
                default:
                    throw new NotSupportedException($"collection changed action {e.Action} is not supported");
            }
            if (faultList is not null)
                OperationFault = faultList.Fault;
            if (eventArgs is not null)
            {
                if (eventArgs.Action != NotifyCollectionChangedAction.Move)
                    count = newCount;
                OnCollectionChanged(eventArgs);
            }
        }
    }

    public override string ToString() =>
        $"{source} matching {Predicate}";

    private protected override bool TryCopyTo(TElement[] array, int arrayIndex)
    {
        lock (access)
        {
            if (array.Length - arrayIndex < count)
                return false;
            UseEnumerationSnapshotWithAccess().CopyTo(array, arrayIndex);
            return true;
        }
    }

    /// <summary>
    /// Gets the snapshot of the elements kept for reading them in order, taking one where none is kept, and restarts the count of changes it may be patched for, since it is being read
    /// </summary>
    List<TElement> UseEnumerationSnapshotWithAccess()
    {
        if (enumerationSnapshot is null)
        {
            var elements = new List<TElement>(count);
            for (var node = memberships.FirstNode; node is not null; node = memberships.Next(node))
                if (node.Weight == 1)
                    elements.Add(node.Item.Argument);
            enumerationSnapshot = elements;
        }
        enumerationSnapshotPatches = 0;
        return enumerationSnapshot;
    }
}
