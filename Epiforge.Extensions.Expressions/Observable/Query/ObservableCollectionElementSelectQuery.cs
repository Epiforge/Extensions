namespace Epiforge.Extensions.Expressions.Observable.Query;

/// <summary>
/// A mapped view of a source whose selector reads nothing which can change but members of the element it is given and subexpressions which read nothing of the element, and which therefore listens to each element itself and evaluates the selector for the element which announced, keeping no observation of it
/// </summary>
sealed class ObservableCollectionElementSelectQuery<TElement, TResult> :
    ObservableCollectionQuery<TResult>,
    IElementListenerOwner,
    IObservableQueryDependent
{
    /// <summary>
    /// What the query keeps of one occurrence of an element: what the selector last yielded for it, when it was first evaluated, its place while it has one, and the word by which a thread claims it to evaluate for a change, which is only ever changed by exchange
    /// </summary>
    sealed class Projection(TElement element)
    {
        internal long Arrival;
        internal long Claim;
        internal TResult CommittedResult = default!;
        internal readonly TElement Element = element;
        internal PrefixWeightedSequenceNode<Projection>? Node;
    }

    internal ObservableCollectionElementSelectQuery(CollectionObserver collectionObserver, ExpressionObserver expressionObserver, ObservableCollectionQuery<TElement> source, Expression<Func<TElement, TResult>> selector, DirectEvaluator<TElement, TResult> evaluator) :
        base(collectionObserver)
    {
        this.source = source;
        Selector = selector;
        listener = new(collectionObserver, expressionObserver, selector, evaluator, this);
    }

    sealed class SnapshotEnumerator :
        IEnumerator<TResult>
    {
        internal SnapshotEnumerator(ObservableCollectionElementSelectQuery<TElement, TResult> query, List<TResult> snapshot)
        {
            this.query = query;
            this.snapshot = snapshot;
            enumerator = snapshot.GetEnumerator();
        }

        List<TResult>.Enumerator enumerator;
        bool isDisposed;
        readonly ObservableCollectionElementSelectQuery<TElement, TResult> query;
        readonly List<TResult> snapshot;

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
            enumerator = snapshot.GetEnumerator();
    }

    const int maximumEnumerationSnapshotPatches = 128;
    /// <summary>
    /// How many observations are placed into the positions at once, which keeps every array made to place them under the size the runtime puts on the large object heap
    /// </summary>
    const int placementChunk = 2048;

    readonly object access = new();
    int cursorIndex = -1;
    PrefixWeightedSequenceNode<Projection>? cursorNode;
    readonly IEqualityComparer<TElement> elementComparer = EqualityComparer<TElement>.Default;
    List<TResult>? enumerationSnapshot;
    int enumerationSnapshotPatches;
    bool enumerationSnapshotShared;
    int liveEnumerations;
    /// <summary>
    /// The fault of each projection whose element the selector threw for, made with the first of them
    /// </summary>
    Dictionary<Projection, Exception>? faults;
    /// <summary>
    /// The places of each element the query listens to, by which a change it announces is traced to them, made with the first of them
    /// </summary>
    Dictionary<object, NodeSet<Projection>>? followed;
    /// <summary>
    /// The elements whose occurrences are recorded but to which listening threw, listened to again as an occurrence of one next arrives, and not stopped listening to, as nothing was added
    /// </summary>
    HashSet<object>? unheard;
    readonly ElementListener<TElement, TResult> listener;
    readonly PrefixWeightedSequence<Projection> positions = new();
    bool released;
    readonly EqualityComparer<TResult> resultComparer = EqualityComparer<TResult>.Default;
    internal readonly Expression<Func<TElement, TResult>> Selector;
    readonly ObservableCollectionQuery<TElement> source;
    ObservableQuerySubscription? sourceSubscription;

    public override TResult this[int index]
    {
        get
        {
            lock (access)
            {
                if (index < 0 || index >= positions.Count)
                    throw ExceptionHelper.IndexArgumentWasOutOfRange;
                if (enumerationSnapshot is { } snapshot)
                    return snapshot[index];
                var node = cursorNode is { } finger ? positions.NodeAtFrom(finger, cursorIndex, index) : positions.NodeAt(index);
                cursorIndex = index;
                cursorNode = node;
                return node.Item.CommittedResult;
            }
        }
    }

    private protected override int CountAtInitialization =>
        positions.Count;

    private protected override int CurrentCount
    {
        get
        {
            lock (access)
                return positions.Count;
        }
    }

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
                    StopFollowingAllWithAccess(ref thrown);
                    try
                    {
                        listener.Release();
                    }
                    catch (Exception ex)
                    {
                        thrown ??= ExceptionDispatchInfo.Capture(ex);
                    }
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

    public override IEnumerator<TResult> GetEnumerator()
    {
        lock (access)
        {
            var snapshot = UseEnumerationSnapshotWithAccess();
            enumerationSnapshotShared = true;
            Interlocked.Increment(ref liveEnumerations);
            return new SnapshotEnumerator(this, snapshot);
        }
    }

    void InvalidateEnumerationSnapshotWithAccess()
    {
        enumerationSnapshot = null;
        enumerationSnapshotShared = false;
    }

    void IElementListenerOwner.ElementChanged(object element, long wanted)
    {
        Projection? only = null;
        Projection[]? several = null;
        var heeding = 0;
        lock (access)
        {
            if (released || followed is not { } elements || !elements.TryGetValue(element, out var nodes))
                return;
            if (nodes.Count == 1)
            {
                if (!listener.Heeds(nodes[0].Item, wanted))
                    return;
                only = nodes[0].Item;
            }
            else
            {
                several = new Projection[nodes.Count];
                for (var i = 0; i < several.Length; ++i)
                    if (listener.Heeds(nodes[i].Item, wanted))
                        several[heeding++] = nodes[i].Item;
            }
        }
        if (only is not null)
            TakeChange(only);
        else
        {
            ExceptionDispatchInfo? thrown = null;
            for (var i = 0; i < heeding; ++i)
                try
                {
                    TakeChange(several![i]);
                }
                catch (Exception ex)
                {
                    thrown ??= ExceptionDispatchInfo.Capture(ex);
                }
            thrown?.Throw();
        }
    }

    /// <summary>
    /// Evaluates the selector for every occurrence of every element, once the propagation of a change to what the selector shares has ended, in the order it was first evaluated for them, which is the order an observation of each would announce in
    /// </summary>
    void IElementListenerOwner.SharedChanged()
    {
        Projection[] units;
        long[] order;
        int unitCount;
        lock (access)
        {
            if (released || positions.Count == 0)
                return;
            unitCount = positions.Count;
            units = ArrayPool<Projection>.Shared.Rent(unitCount);
            order = ArrayPool<long>.Shared.Rent(unitCount);
            var i = 0;
            for (var node = positions.FirstNode; node is not null; node = positions.Next(node))
            {
                units[i] = node.Item;
                order[i++] = node.Item.Arrival;
            }
        }
        try
        {
            Array.Sort(order, units, 0, unitCount);
            ExceptionDispatchInfo? thrown = null;
            for (var i = 0; i < unitCount; ++i)
                try
                {
                    TakeChange(units[i]);
                }
                catch (Exception ex)
                {
                    thrown ??= ExceptionDispatchInfo.Capture(ex);
                }
            thrown?.Throw();
        }
        finally
        {
            Array.Clear(units, 0, unitCount);
            ArrayPool<Projection>.Shared.Return(units);
            ArrayPool<long>.Shared.Return(order);
        }
    }

    /// <summary>
    /// Evaluates the selector for one occurrence of an element with no lock held, and takes the result with the lock held where the occurrence still has its place; where another change of it arrived meanwhile, it is evaluated again before it is let go, and it is let go before what was produced is raised, so that a handler which changes something finds it free. What a handler throws is thrown again once nothing is left to evaluate
    /// </summary>
    void TakeChange(Projection projection)
    {
        if (!listener.Claim(ref projection.Claim, 0, projection, out var taking))
            return;
        var held = true;
        ExceptionDispatchInfo? thrown = null;
        while (held)
        {
            var settled = false;
            var change = default(ElementListener<TElement, TResult>.Change);
            try
            {
                lock (access)
                {
                    if (released || projection.Node is null)
                    {
                        held = false;
                        settled = true;
                        listener.Abandon(ref projection.Claim, 0, taking);
                        break;
                    }
                    change = listener.Begin(projection);
                }
                var newResult = listener.EvaluateChange(projection.Element, projection, taking, ref change, out var newFault);
                if (listener.NeverSettles(taking, change))
                {
                    newFault = listener.NeverSettled(projection.Element);
                    newResult = default!;
                }
                using (var notificationDeferral = DeferNotificationsUntilMutationCompletes())
                {
                    lock (access)
                    {
                        if (released || projection.Node is null)
                        {
                            held = false;
                            settled = true;
                            try
                            {
                                listener.Abandon(ref projection.Claim, 0, taking);
                            }
                            finally
                            {
                                ElementListener<TElement, TResult>.Discard(ref change);
                            }
                        }
                        else
                        {
                            listener.End(projection, taking, ref change, ref newResult, ref newFault);
                            TakeEvaluationWithAccess(projection, newResult, newFault);
                        }
                    }
                    if (!settled)
                    {
                        held = false;
                        settled = true;
                        held = listener.Relinquish(ref projection.Claim, 0, taking);
                    }
                }
            }
            catch (Exception ex)
            {
                thrown ??= ExceptionDispatchInfo.Capture(ex);
                try
                {
                    ElementListener<TElement, TResult>.Discard(ref change);
                }
                catch (Exception discarding)
                {
                    thrown ??= ExceptionDispatchInfo.Capture(discarding);
                }
                if (!settled)
                {
                    held = false;
                    settled = true;
                    try
                    {
                        held = listener.Relinquish(ref projection.Claim, 0, taking);
                    }
                    catch (Exception relinquishing)
                    {
                        thrown ??= ExceptionDispatchInfo.Capture(relinquishing);
                    }
                }
            }
        }
        thrown?.Throw();
    }

    /// <summary>
    /// Takes what the selector now yields for one occurrence of an element, leaving a fault of the type and message of the one it had as it was
    /// </summary>
    void TakeEvaluationWithAccess(Projection projection, TResult newResult, Exception? newFault)
    {
        Exception? oldFault = null;
        faults?.TryGetValue(projection, out oldFault);
        if (!(oldFault is null ? newFault is null : newFault is not null && oldFault.GetType() == newFault.GetType() && oldFault.Message == newFault.Message) && ExchangeElementFaultWithAccess(projection, oldFault, newFault, out var newOperationFault))
        {
            if (newFault is null)
                faults!.Remove(projection);
            else
                (faults ??= [])[projection] = newFault;
            OperationFault = newOperationFault;
        }
        var committedResult = projection.CommittedResult;
        bool unchanged;
        try
        {
            unchanged = resultComparer.Equals(committedResult, newResult);
        }
        catch (Exception ex)
        {
            unchanged = false;
            KeepWhileMutating(ExceptionDispatchInfo.Capture(ex));
        }
        if (unchanged)
            return;
        projection.CommittedResult = newResult;
        ReplaceAtWithAccess(positions.IndexOf(projection.Node!), committedResult, newResult);
    }

    /// <summary>
    /// Rebuilds the operation fault around a change to one occurrence's fault, and where comparing elements throws, rebuilds it without comparing them and keeps the exception until the change ends, so that the change is still taken
    /// </summary>
    bool ExchangeElementFaultWithAccess(Projection projection, Exception? oldFault, Exception? newFault, out Exception? newOperationFault)
    {
        try
        {
            return FaultList.ExchangeElementFault(OwnOperationFault, projection.Element, elementComparer, oldFault, newFault, out newOperationFault);
        }
        catch (Exception ex)
        {
            newOperationFault = FaultList.ExchangeElementFaultByReference(OwnOperationFault, projection.Element, oldFault, newFault);
            KeepWhileMutating(ExceptionDispatchInfo.Capture(ex));
            return true;
        }
    }

    void IElementListenerOwner.UnitChanged(object unit)
    {
        TakeChange((Projection)unit);
    }

    /// <summary>
    /// Makes the projection of an occurrence of an element which has arrived, listening to the element first where the query does not already, so that a change made on another thread in between waits and then finds the occurrence's place
    /// </summary>
    /// <remarks>
    /// Where listening to the element throws, the element is recorded as unheard, so that the next arrival of an occurrence of it listens to it again, and once that succeeds every occurrence of it is evaluated again, since a change made meanwhile was announced to no one; the projection is made all the same; where evaluating throws, the projection holds the default of its type until the element next changes. Either exception is kept until the change being followed has been followed to its end, or thrown at once where no change is
    /// </remarks>
    Projection ProjectWithAccess(TElement element, out Exception? fault)
    {
        var projection = new Projection(element) { Arrival = listener.NextArrival() };
        ExceptionDispatchInfo? thrown = null;
        if (listener.IsListenedTo(element))
        {
            CollectionsMarshal.GetValueRefOrAddDefault(followed ??= new(ReferenceEqualityComparer.Instance), element!, out var exists);
            if (!exists || unheard is { } refused && refused.Contains(element!))
                try
                {
                    listener.Listen(element);
                    if (unheard is { } heardAgain && heardAgain.Remove(element!) && exists)
                    {
                        var reheard = element;
                        var reevaluating = listener;
                        DeferUntilChangeLocksReleased(() => reevaluating.Reheard(reheard));
                    }
                }
                catch (Exception ex)
                {
                    thrown = ExceptionDispatchInfo.Capture(ex);
                    (unheard ??= new(ReferenceEqualityComparer.Instance)).Add(element!);
                }
        }
        try
        {
            projection.CommittedResult = listener.EvaluateArriving(element, projection, out fault);
        }
        catch (Exception ex)
        {
            thrown ??= ExceptionDispatchInfo.Capture(ex);
            fault = null;
        }
        if (fault is not null)
            (faults ??= [])[projection] = fault;
        KeepWhileMutating(thrown);
        return projection;
    }

    void RecordPlaceWithAccess(PrefixWeightedSequenceNode<Projection> node)
    {
        node.Item.Node = node;
        if (followed is not { } elements || node.Item.Element is not { } element)
            return;
        ref var nodes = ref CollectionsMarshal.GetValueRefOrNullRef(elements, (object)element);
        if (!Unsafe.IsNullRef(ref nodes))
            nodes.Add(node);
    }

    /// <summary>
    /// Observes an element and places its projection
    /// </summary>
    /// <returns>The fault of the element's projection, if it has one; otherwise, <c>null</c></returns>
    Exception? ObserveElementWithAccess(TElement element, int index)
    {
        var projection = ProjectWithAccess(element, out var fault);
        RecordPlaceWithAccess(positions.Insert(index, projection, 1));
        return fault;
    }

    /// <summary>
    /// Observes an element as <see cref="ObserveElementWithAccess(TElement, int)"/> does, recording its projection to be placed together with those observed beside it by <see cref="PlaceObservedWithAccess"/> rather than placing it now
    /// </summary>
    /// <returns>The fault of the element's projection, if it has one; otherwise, <c>null</c></returns>
    Exception? ObserveElementForPlacementWithAccess(TElement element, List<(Projection Item, int Weight)> observed)
    {
        observed.Add((ProjectWithAccess(element, out var fault), 1));
        return fault;
    }

    /// <summary>
    /// Observes every element of the source in order, placing them at the end at once
    /// </summary>
    void ObserveSourceWithAccess(ref FaultList? faultList)
    {
        var observed = new List<(Projection Item, int Weight)>(source.HasIndexerPenalty ? 0 : Math.Min(source.Count, placementChunk));
        if (!source.HasIndexerPenalty)
            for (int i = 0, ii = source.Count; i < ii; ++i)
            {
                var element = source[i];
                if (ObserveElementForPlacementWithAccess(element, observed) is { } fault)
                    (faultList ??= new()).Add(new EvaluationFaultException(element, fault));
                if (observed.Count == placementChunk)
                {
                    PlaceObservedWithAccess(positions.Count, observed);
                    observed.Clear();
                }
            }
        else
            foreach (var element in source)
            {
                if (ObserveElementForPlacementWithAccess(element, observed) is { } fault)
                    (faultList ??= new()).Add(new EvaluationFaultException(element, fault));
                if (observed.Count == placementChunk)
                {
                    PlaceObservedWithAccess(positions.Count, observed);
                    observed.Clear();
                }
            }
        PlaceObservedWithAccess(positions.Count, observed);
    }

    /// <summary>
    /// Places projections recorded by <see cref="ObserveElementForPlacementWithAccess"/> at once, adding each node to what the query keeps of its observation
    /// </summary>
    PrefixWeightedSequenceNode<Projection>[] PlaceObservedWithAccess(int index, List<(Projection Item, int Weight)> observed)
    {
        var nodes = positions.InsertRange(index, observed);
        for (var i = 0; i < nodes.Length; ++i)
            RecordPlaceWithAccess(nodes[i]);
        return nodes;
    }

    protected override void OnInitialization()
    {
        using var changeHold = HoldChangesOf(source);
        object? raised;
        lock (access)
        {
            FaultList? faultList = null;
            listener.BeginArrival();
            try
            {
                ObserveSourceWithAccess(ref faultList);
            }
            catch
            {
                listener.EndArrival();
                released = true;
                ExceptionDispatchInfo? alsoThrown = null;
                StopFollowingAllWithAccess(ref alsoThrown);
                try
                {
                    listener.Release();
                }
                catch (Exception ex)
                {
                    alsoThrown ??= ExceptionDispatchInfo.Capture(ex);
                }
                throw;
            }
            raised = listener.EndArrival();
            OperationFault = faultList?.Fault;
            InheritOperationFault(source.OperationFault);
            sourceSubscription = source.SubscribeDependent(this);
        }
        listener.Take(raised);
    }

    /// <summary>
    /// Forgets an occurrence of an element which has left the source, and stops listening to the element once none of its occurrences is left; what letting go throws is kept until the change being followed has been followed to its end
    /// </summary>
    /// <returns>The fault of the projection, if it has one; otherwise, <c>null</c></returns>
    Exception? ReleaseProjectionWithAccess(PrefixWeightedSequenceNode<Projection> node)
    {
        var projection = node.Item;
        projection.Node = null;
        Exception? fault = null;
        faults?.Remove(projection, out fault);
        ExceptionDispatchInfo? thrown = null;
        try
        {
            listener.Forget(projection);
        }
        catch (Exception ex)
        {
            thrown = ExceptionDispatchInfo.Capture(ex);
        }
        if (followed is { } elements && projection.Element is { } element)
        {
            ref var nodes = ref CollectionsMarshal.GetValueRefOrNullRef(elements, (object)element);
            if (!Unsafe.IsNullRef(ref nodes))
            {
                nodes.Remove(node);
                if (nodes.Count == 0)
                {
                    elements.Remove(element);
                    if (unheard is not { } refused || !refused.Remove(element))
                        try
                        {
                            listener.StopListening(projection.Element);
                        }
                        catch (Exception ex)
                        {
                            thrown ??= ExceptionDispatchInfo.Capture(ex);
                        }
                }
            }
        }
        KeepWhileMutating(thrown);
        return fault;
    }

    /// <summary>
    /// Stops listening to every element and lets go of what each occurrence is observed apart by; one whose letting go throws does not keep the others from being let go of, and the first exception is kept in the place specified for the caller to throw once it has finished
    /// </summary>
    void StopFollowingAllWithAccess(ref ExceptionDispatchInfo? thrown)
    {
        for (var node = positions.FirstNode; node is not null; node = positions.Next(node))
        {
            node.Item.Node = null;
            try
            {
                listener.Forget(node.Item);
            }
            catch (Exception ex)
            {
                thrown ??= ExceptionDispatchInfo.Capture(ex);
            }
        }
        if (followed is { } elements)
        {
            foreach (var element in elements.Keys)
                if (unheard is not { } refused || !refused.Contains(element))
                    try
                    {
                        listener.StopListening((TElement)element);
                    }
                    catch (Exception ex)
                    {
                        thrown ??= ExceptionDispatchInfo.Capture(ex);
                    }
            elements.Clear();
        }
        unheard?.Clear();
        faults?.Clear();
    }

    void ReplaceAtWithAccess(int index, TResult oldResult, TResult newResult)
    {
        if (TryBeginEnumerationSnapshotPatchWithAccess(out var snapshot) && index < snapshot.Count)
            snapshot[index] = newResult;
        OnCollectionChanged(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Replace, newResult, oldResult, index));
    }

    /// <summary>
    /// Takes the source afresh as a change of it resets the query, what letting go of the elements held throws being kept until the change has been followed to its end
    /// </summary>
    NotifyCollectionChangedEventArgs ResetWithAccess()
    {
        ExceptionDispatchInfo? thrown = null;
        StopFollowingAllWithAccess(ref thrown);
        KeepWhileMutating(thrown);
        positions.Clear();
        InvalidateEnumerationSnapshotWithAccess();
        FaultList? faultList = null;
        ObserveSourceWithAccess(ref faultList);
        OperationFault = faultList?.Fault;
        return new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Reset);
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
        object? raised = null;
        ExceptionDispatchInfo? thrown = null;
        try
        {
            using var notificationDeferral = DeferNotificationsUntilMutationCompletes();
            lock (access)
            {
                if (released)
                    return;
                listener.BeginArrival();
                try
                {
                    TakeSourceChangeWithAccess(e);
                }
                finally
                {
                    raised = listener.EndArrival();
                }
            }
        }
        catch (Exception ex)
        {
            thrown = ExceptionDispatchInfo.Capture(ex);
        }
        try
        {
            listener.Take(raised);
        }
        catch (Exception ex)
        {
            thrown ??= ExceptionDispatchInfo.Capture(ex);
        }
        thrown?.Throw();
    }

    void TakeSourceChangeWithAccess(NotifyCollectionChangedEventArgs e)
    {
        using var notificationDeferral = DeferNotificationsUntilMutationCompletes();
        lock (access)
        {
            if (released)
                return;
            cursorNode = null;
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
                        if (e.OldStartingIndex + e.OldItems.Count > positions.Count)
                        {
                            eventArgs = ResetWithAccess();
                            break;
                        }
                        var removedNodes = e.OldItems.Count == 1 ? null : positions.RemoveRange(e.OldStartingIndex, e.OldItems.Count);
                        for (var i = e.OldItems.Count - 1; i >= 0; --i)
                        {
                            var node = removedNodes is null ? positions.RemoveAt(e.OldStartingIndex) : removedNodes[i];
                            oldItems.Add(node.Item.CommittedResult);
                            var argument = node.Item.Element;
                            var fault = ReleaseProjectionWithAccess(node);
                            if (fault is not null)
                            {
                                faultList ??= new FaultList(OwnOperationFault);
                                try
                                {
                                    faultList.RemoveElementOccurrence(argument, elementComparer);
                                }
                                catch (Exception ex)
                                {
                                    faultList.RemoveElementOccurrenceByReference(argument, fault);
                                    KeepWhileMutating(ExceptionDispatchInfo.Capture(ex));
                                }
                            }
                        }
                        oldItems.Reverse();
                    }
                    var newItems = new ChangedElements<TResult>();
                    if (e.NewItems is not null && e.NewStartingIndex >= 0)
                    {
                        if (e.NewItems.Count == 1)
                        {
                            var element = (TElement)e.NewItems[0]!;
                            if (ObserveElementWithAccess(element, e.NewStartingIndex) is { } fault)
                                (faultList ??= new FaultList(OwnOperationFault)).Add(new EvaluationFaultException(element, fault));
                            newItems.Add(positions.NodeAt(e.NewStartingIndex).Item.CommittedResult);
                        }
                        else
                        {
                            var observed = new List<(Projection Item, int Weight)>(Math.Min(e.NewItems.Count, placementChunk));
                            var placed = 0;
                            for (var i = 0; i < e.NewItems.Count; ++i)
                            {
                                var element = (TElement)e.NewItems[i]!;
                                if (ObserveElementForPlacementWithAccess(element, observed) is { } fault)
                                    (faultList ??= new FaultList(OwnOperationFault)).Add(new EvaluationFaultException(element, fault));
                                if (observed.Count == placementChunk || i == e.NewItems.Count - 1)
                                {
                                    foreach (var node in PlaceObservedWithAccess(e.NewStartingIndex + placed, observed))
                                        newItems.Add(node.Item.CommittedResult);
                                    placed += observed.Count;
                                    observed.Clear();
                                }
                            }
                        }
                    }
                    if (faultList is not null)
                        OperationFault = faultList.Fault;
                    if (oldItems.Count > 0)
                    {
                        eventArgs = newItems.Count > 0 ? newItems.ToReplacementOf(oldItems, e.OldStartingIndex) : oldItems.ToRemoval(e.OldStartingIndex);
                    }
                    else if (newItems.Count > 0)
                        eventArgs = newItems.ToAddition(e.NewStartingIndex);
                    if (eventArgs is not null && TryBeginEnumerationSnapshotPatchWithAccess(out var patched))
                    {
                        if (oldItems.Count > 0)
                            patched.RemoveRange(e.OldStartingIndex, oldItems.Count);
                        if (newItems.Count > 0)
                            newItems.InsertInto(patched, e.NewStartingIndex);
                    }
                    break;
                case NotifyCollectionChangedAction.Move:
                    if (e.OldItems is not null && e.OldItems.Count > 0 && e.OldStartingIndex != e.NewStartingIndex)
                    {
                        if (e.OldStartingIndex + e.OldItems.Count > positions.Count)
                        {
                            eventArgs = ResetWithAccess();
                            break;
                        }
                        var movedItems = new ChangedElements<TResult>();
                        var movedNode = positions.NodeAt(e.OldStartingIndex);
                        for (var i = 0; i < e.OldItems.Count && movedNode is not null; ++i)
                        {
                            movedItems.Add(movedNode.Item.CommittedResult);
                            movedNode = positions.Next(movedNode);
                        }
                        positions.MoveRange(e.OldStartingIndex, e.NewStartingIndex, e.OldItems.Count);
                        eventArgs = movedItems.ToMove(e.NewStartingIndex, e.OldStartingIndex);
                        if (TryBeginEnumerationSnapshotPatchWithAccess(out var movedSnapshot))
                        {
                            movedSnapshot.RemoveRange(e.OldStartingIndex, movedItems.Count);
                            movedItems.InsertInto(movedSnapshot, e.NewStartingIndex);
                        }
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

    public override string ToString() =>
        $"mapping {source} with {Selector}";

    bool TryBeginEnumerationSnapshotPatchWithAccess([NotNullWhen(true)] out List<TResult>? snapshot)
    {
        if (enumerationSnapshot is { } existing && ++enumerationSnapshotPatches <= maximumEnumerationSnapshotPatches)
        {
            if (enumerationSnapshotShared)
            {
                if (Volatile.Read(ref liveEnumerations) > 0)
                {
                    existing = new List<TResult>(existing);
                    enumerationSnapshot = existing;
                }
                enumerationSnapshotShared = false;
            }
            snapshot = existing;
            return true;
        }
        InvalidateEnumerationSnapshotWithAccess();
        snapshot = null;
        return false;
    }

    private protected override bool TryCopyTo(TResult[] array, int arrayIndex)
    {
        lock (access)
        {
            if (array.Length - arrayIndex < positions.Count)
                return false;
            UseEnumerationSnapshotWithAccess().CopyTo(array, arrayIndex);
            return true;
        }
    }

    /// <summary>
    /// Gets the snapshot of the results kept for reading them in order, taking one where none is kept, and restarts the count of changes it may be patched for, since it is being read
    /// </summary>
    List<TResult> UseEnumerationSnapshotWithAccess()
    {
        if (enumerationSnapshot is null)
        {
            var results = new List<TResult>(positions.Count);
            for (var node = positions.FirstNode; node is not null; node = positions.Next(node))
                results.Add(node.Item.CommittedResult);
            enumerationSnapshot = results;
        }
        enumerationSnapshotPatches = 0;
        return enumerationSnapshot;
    }
}
