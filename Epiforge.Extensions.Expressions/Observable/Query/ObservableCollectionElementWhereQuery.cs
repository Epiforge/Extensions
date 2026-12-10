namespace Epiforge.Extensions.Expressions.Observable.Query;

/// <summary>
/// A filtered view of a source whose predicate reads nothing which can change but members of the element it is given and subexpressions which read nothing of the element, and which therefore listens to each element itself and evaluates the predicate for the element which announced, keeping no observation of it, and observes what reads nothing of the element once, evaluating the predicate for every element when that changes
/// </summary>
/// <remarks>
/// What it keeps of an occurrence of an element is its place among the memberships, with when the predicate was first evaluated for it, and, where the element announces changes, an entry by which a change is traced to the places of its occurrences. The predicate is evaluated for an occurrence with the query's lock held when it arrives, as an observation of it would be built, and with no lock held when its element announces and when what is shared changes, the result being taken with the lock held only where the occurrence still has its place
/// </remarks>
sealed class ObservableCollectionElementWhereQuery<TElement>(CollectionObserver collectionObserver, ExpressionObserver expressionObserver, ObservableCollectionQuery<TElement> source, Expression<Func<TElement, bool>> predicate, DirectEvaluator<TElement, bool> evaluator) :
    ObservableCollectionQuery<TElement>(collectionObserver),
    IElementListenerOwner,
    IObservableQueryDependent
{
    sealed class SnapshotEnumerator :
        IEnumerator<TElement>
    {
        internal SnapshotEnumerator(ObservableCollectionElementWhereQuery<TElement> query, List<TElement> snapshot)
        {
            this.query = query;
            this.snapshot = snapshot;
            enumerator = snapshot.GetEnumerator();
        }

        List<TElement>.Enumerator enumerator;
        bool isDisposed;
        readonly ObservableCollectionElementWhereQuery<TElement> query;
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

    /// <summary>
    /// One occurrence of an element in the source: the element, when the predicate was first evaluated for it, and the word by which a thread claims it to evaluate for a change, which is only ever changed where the place is held, by exchange, and never by assigning the place as a whole
    /// </summary>
    struct Place(TElement element, long arrival)
    {
        internal readonly long Arrival = arrival;
        internal long Claim;
        internal readonly TElement Element = element;
    }

    const int maximumEnumerationSnapshotPatches = 128;
    const int placementChunk = 2048;

    readonly object access = new();
    int count;
    int cursorIndex = -1;
    PrefixWeightedSequenceNode<Place>? cursorNode;
    readonly IEqualityComparer<TElement> elementComparer = EqualityComparer<TElement>.Default;
    List<TElement>? enumerationSnapshot;
    int enumerationSnapshotPatches;
    bool enumerationSnapshotShared;
    /// <summary>
    /// The fault of each place whose element the predicate threw for, made with the first of them
    /// </summary>
    Dictionary<PrefixWeightedSequenceNode<Place>, Exception>? faults;
    /// <summary>
    /// The places of each element the query listens to, by which a change it announces is traced to them, made with the first of them
    /// </summary>
    Dictionary<object, NodeSet<Place>>? listenedTo;
    /// <summary>
    /// The elements whose occurrences are recorded but to which listening threw, listened to again as an occurrence of one next arrives, and not stopped listening to, as nothing was added
    /// </summary>
    HashSet<object>? unheard;
    ElementListener<TElement, bool>? listener;
    int liveEnumerations;
    readonly PrefixWeightedSequence<Place> memberships = new();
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
                return node.Item.Element;
            }
        }
    }

    private protected override int CurrentCount =>
        count;

    ElementListener<TElement, bool> Listener =>
        listener ??= new(collectionObserver, expressionObserver, Predicate, evaluator, this);

    internal override bool HasIndexerPenalty =>
        true;

    protected override bool Dispose(bool disposing)
    {
        if (disposing)
        {
            if (!source.QueryDisposed(this))
                return false;
            ExceptionDispatchInfo? thrown = null;
            lock (access)
            {
                if (released)
                    return true;
                released = true;
                StopListeningToAllWithAccess(ref thrown);
                try
                {
                    Listener.Release();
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
        return true;
    }

    void IElementListenerOwner.ElementChanged(object element, long wanted)
    {
        PrefixWeightedSequenceNode<Place>? only = null;
        PrefixWeightedSequenceNode<Place>[]? several = null;
        var heeding = 0;
        lock (access)
        {
            if (released || listenedTo is not { } elements || !elements.TryGetValue(element, out var nodes))
                return;
            var evaluating = Listener;
            if (nodes.Count == 1)
            {
                if (!evaluating.Heeds(nodes[0], wanted))
                    return;
                only = nodes[0];
            }
            else
            {
                several = new PrefixWeightedSequenceNode<Place>[nodes.Count];
                for (var i = 0; i < several.Length; ++i)
                    if (evaluating.Heeds(nodes[i], wanted))
                        several[heeding++] = nodes[i];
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
    /// Evaluates the predicate for an occurrence of an element which has just been given its place, listening to the element first where the query does not already, so that a change made on another thread in between waits and then finds the place
    /// </summary>
    /// <remarks>
    /// Where listening to the element throws, the element is recorded as unheard, so that the next arrival of an occurrence of it listens to it again, and once that succeeds every occurrence of it is evaluated again, since a change made meanwhile was announced to no one; the occurrence is evaluated all the same; where evaluating throws, the occurrence keeps its place outside the query, to be evaluated again when the element next changes. Either exception is kept until the change being followed has been followed to its end, or thrown at once where no change is
    /// </remarks>
    bool EvaluatePlacedWithAccess(PrefixWeightedSequenceNode<Place> node, out Exception? fault)
    {
        var element = node.Item.Element;
        var evaluating = Listener;
        ExceptionDispatchInfo? thrown = null;
        if (evaluating.IsListenedTo(element))
        {
            ref var nodes = ref CollectionsMarshal.GetValueRefOrAddDefault(listenedTo ??= new(ReferenceEqualityComparer.Instance), element!, out var exists);
            nodes.Add(node);
            if (!exists || unheard is { } refused && refused.Contains(element!))
                try
                {
                    evaluating.Listen(element);
                    if (unheard is { } heardAgain && heardAgain.Remove(element!) && exists)
                    {
                        var reheard = element;
                        var reevaluating = evaluating;
                        DeferUntilChangeLocksReleased(() => reevaluating.Reheard(reheard));
                    }
                }
                catch (Exception ex)
                {
                    thrown = ExceptionDispatchInfo.Capture(ex);
                    (unheard ??= new(ReferenceEqualityComparer.Instance)).Add(element!);
                }
        }
        bool result;
        try
        {
            result = evaluating.EvaluateArriving(element, node, out fault);
        }
        catch (Exception ex)
        {
            thrown ??= ExceptionDispatchInfo.Capture(ex);
            fault = null;
            result = false;
        }
        KeepWhileMutating(thrown);
        return fault is null && result;
    }

    /// <summary>
    /// Determines whether a place is still one of the memberships, which one taken out of them is not, and neither is one of memberships since cleared
    /// </summary>
    bool IsPlacedWithAccess(PrefixWeightedSequenceNode<Place> node)
    {
        var index = memberships.IndexOf(node);
        return index < memberships.Count && ReferenceEquals(memberships.NodeAt(index), node);
    }

    /// <summary>
    /// Gives the occurrences which have arrived their places, as non-members, and then evaluates the predicate for each, so that each has its place before anything can announce a change of it
    /// </summary>
    void PlaceArrivedWithAccess(int index, List<(Place Item, int Weight)> arrived, bool changing, ref FaultList? faultList, ref ChangedElements<TElement> members, ref int memberCount)
    {
        if (arrived.Count == 0)
            return;
        var nodes = memberships.InsertRange(index, arrived);
        for (var i = 0; i < nodes.Length; ++i)
        {
            var node = nodes[i];
            if (EvaluatePlacedWithAccess(node, out var fault))
            {
                memberships.SetWeight(node, 1);
                ++memberCount;
                if (changing)
                    members.Add(node.Item.Element);
            }
            if (fault is not null)
            {
                (faults ??= [])[node] = fault;
                (faultList ??= changing ? new FaultList(OwnOperationFault) : new FaultList()).Add(new EvaluationFaultException(node.Item.Element, fault));
            }
        }
    }

    /// <summary>
    /// Evaluates the predicate for every occurrence of every element, once the propagation of a change to what the predicate shares has ended, in the order it was first evaluated for them, which is the order an observation of each would announce in
    /// </summary>
    void IElementListenerOwner.SharedChanged()
    {
        PrefixWeightedSequenceNode<Place>[] units;
        long[] order;
        int unitCount;
        lock (access)
        {
            if (released || memberships.Count == 0)
                return;
            unitCount = memberships.Count;
            units = ArrayPool<PrefixWeightedSequenceNode<Place>>.Shared.Rent(unitCount);
            order = ArrayPool<long>.Shared.Rent(unitCount);
            var i = 0;
            for (var node = memberships.FirstNode; node is not null; node = memberships.Next(node))
            {
                units[i] = node;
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
            ArrayPool<PrefixWeightedSequenceNode<Place>>.Shared.Return(units);
            ArrayPool<long>.Shared.Return(order);
        }
    }

    /// <summary>
    /// Evaluates the predicate for one occurrence of an element with no lock held, and takes the result with the lock held where the occurrence still has its place, unless the result leaves the occurrence's membership as it was with no fault before or after and nothing to record of what was read, which only the thread holding the occurrence could have changed meanwhile; where another change of it arrived meanwhile, it is evaluated again before it is let go, and it is let go before what was produced is raised, so that a handler which changes something finds it free. What a handler throws is thrown again once nothing is left to evaluate
    /// </summary>
    void TakeChange(PrefixWeightedSequenceNode<Place> node)
    {
        var evaluating = Listener;
        if (!evaluating.Claim(ref ClaimOf(node), 0, node, out var taking))
            return;
        var held = true;
        ExceptionDispatchInfo? thrown = null;
        while (held)
        {
            var settled = false;
            var change = default(ElementListener<TElement, bool>.Change);
            try
            {
                int weight;
                bool faulted;
                lock (access)
                {
                    if (released || !IsPlacedWithAccess(node))
                    {
                        held = false;
                        settled = true;
                        evaluating.Abandon(ref ClaimOf(node), 0, taking);
                        break;
                    }
                    change = evaluating.Begin(node);
                    weight = node.Weight;
                    faulted = faults is { } known && known.ContainsKey(node);
                }
                var evaluated = evaluating.EvaluateChange(node.Item.Element, node, taking, ref change, out var newFault);
                if (evaluating.NeverSettles(taking, change))
                {
                    newFault = evaluating.NeverSettled(node.Item.Element);
                    evaluated = false;
                }
                if (newFault is null && !faulted && (evaluated ? 1 : 0) == weight && evaluating.EndsAtOnce(change))
                {
                    held = false;
                    settled = true;
                    held = evaluating.Relinquish(ref ClaimOf(node), 0, taking);
                    continue;
                }
                using (var notificationDeferral = DeferNotificationsUntilMutationCompletes())
                {
                    lock (access)
                    {
                        if (released || !IsPlacedWithAccess(node))
                        {
                            held = false;
                            settled = true;
                            try
                            {
                                evaluating.Abandon(ref ClaimOf(node), 0, taking);
                            }
                            finally
                            {
                                ElementListener<TElement, bool>.Discard(ref change);
                            }
                        }
                        else
                        {
                            evaluating.End(node, taking, ref change, ref evaluated, ref newFault);
                            TakeFaultWithAccess(node, newFault);
                            FlipMembershipWithAccess(node, newFault is null && evaluated);
                        }
                    }
                    if (!settled)
                    {
                        held = false;
                        settled = true;
                        held = evaluating.Relinquish(ref ClaimOf(node), 0, taking);
                    }
                }
            }
            catch (Exception ex)
            {
                thrown ??= ExceptionDispatchInfo.Capture(ex);
                try
                {
                    ElementListener<TElement, bool>.Discard(ref change);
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
                        held = evaluating.Relinquish(ref ClaimOf(node), 0, taking);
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

    void IElementListenerOwner.UnitChanged(object unit)
    {
        TakeChange((PrefixWeightedSequenceNode<Place>)unit);
    }

    /// <summary>
    /// Takes the fault the predicate threw for the element of a place, or its having thrown none, leaving a fault of the type and message of the one it had as it was
    /// </summary>
    void TakeFaultWithAccess(PrefixWeightedSequenceNode<Place> node, Exception? newFault)
    {
        Exception? oldFault = null;
        faults?.TryGetValue(node, out oldFault);
        if (oldFault is null ? newFault is null : newFault is not null && oldFault.GetType() == newFault.GetType() && oldFault.Message == newFault.Message)
            return;
        Exception? newOperationFault;
        try
        {
            if (!FaultList.ExchangeElementFault(OwnOperationFault, node.Item.Element, elementComparer, oldFault, newFault, out newOperationFault))
                return;
        }
        catch (Exception ex)
        {
            newOperationFault = FaultList.ExchangeElementFaultByReference(OwnOperationFault, node.Item.Element, oldFault, newFault);
            KeepWhileMutating(ExceptionDispatchInfo.Capture(ex));
        }
        if (newFault is null)
            faults!.Remove(node);
        else
            (faults ??= [])[node] = newFault;
        OperationFault = newOperationFault;
    }

    /// <summary>
    /// Gets the word by which a thread claims a place, the one use made of the reference to a place where it is held
    /// </summary>
    static ref long ClaimOf(PrefixWeightedSequenceNode<Place> node) =>
        ref node.ItemReference.Claim;

    void EnumerationEnded() =>
        Interlocked.Decrement(ref liveEnumerations);

    void FlipMembershipWithAccess(PrefixWeightedSequenceNode<Place> node, bool newResult)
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
                snapshot!.Insert(translatedIndex, node.Item.Element);
            else
                snapshot!.RemoveAt(translatedIndex);
        }
        count += newResult ? 1 : -1;
        if (isChangeObserved)
            OnCollectionChanged(new NotifyCollectionChangedEventArgs(newResult ? NotifyCollectionChangedAction.Add : NotifyCollectionChangedAction.Remove, node.Item.Element, translatedIndex));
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

    void ObserveSourceWithAccess(ref FaultList? faultList, ref int runningCount)
    {
        var arrived = new List<(Place Item, int Weight)>(source.HasIndexerPenalty ? 0 : Math.Min(source.Count, placementChunk));
        var evaluating = Listener;
        var members = new ChangedElements<TElement>();
        if (!source.HasIndexerPenalty)
            for (int i = 0, ii = source.Count; i < ii; ++i)
            {
                arrived.Add((new Place(source[i], evaluating.NextArrival()), 0));
                if (arrived.Count == placementChunk)
                {
                    PlaceArrivedWithAccess(memberships.Count, arrived, false, ref faultList, ref members, ref runningCount);
                    arrived.Clear();
                }
            }
        else
            foreach (var element in source)
            {
                arrived.Add((new Place(element, evaluating.NextArrival()), 0));
                if (arrived.Count == placementChunk)
                {
                    PlaceArrivedWithAccess(memberships.Count, arrived, false, ref faultList, ref members, ref runningCount);
                    arrived.Clear();
                }
            }
        PlaceArrivedWithAccess(memberships.Count, arrived, false, ref faultList, ref members, ref runningCount);
    }

    protected override void OnInitialization()
    {
        using var changeHold = HoldChangesOf(source);
        object? raised;
        lock (access)
        {
            FaultList? faultList = null;
            var runningCount = 0;
            Listener.BeginArrival();
            try
            {
                ObserveSourceWithAccess(ref faultList, ref runningCount);
            }
            catch
            {
                Listener.EndArrival();
                released = true;
                ExceptionDispatchInfo? alsoThrown = null;
                StopListeningToAllWithAccess(ref alsoThrown);
                try
                {
                    Listener.Release();
                }
                catch (Exception ex)
                {
                    alsoThrown ??= ExceptionDispatchInfo.Capture(ex);
                }
                throw;
            }
            raised = Listener.EndArrival();
            count = runningCount;
            OperationFault = faultList?.Fault;
            InheritOperationFault(source.OperationFault);
            sourceSubscription = source.SubscribeDependent(this);
        }
        Listener.Take(raised);
    }

    /// <summary>
    /// Forgets the place of an occurrence of an element which has left the source, and stops listening to the element once none of its occurrences is left; what letting go throws is kept until the change being followed has been followed to its end
    /// </summary>
    Exception? ReleasePlaceWithAccess(PrefixWeightedSequenceNode<Place> node)
    {
        Exception? fault = null;
        faults?.Remove(node, out fault);
        var evaluating = Listener;
        ExceptionDispatchInfo? thrown = null;
        try
        {
            evaluating.Forget(node);
        }
        catch (Exception ex)
        {
            thrown = ExceptionDispatchInfo.Capture(ex);
        }
        var element = node.Item.Element;
        if (listenedTo is { } elements && evaluating.IsListenedTo(element))
        {
            ref var nodes = ref CollectionsMarshal.GetValueRefOrNullRef(elements, (object)element!);
            if (!Unsafe.IsNullRef(ref nodes))
            {
                nodes.Remove(node);
                if (nodes.Count == 0)
                {
                    elements.Remove(element!);
                    if (unheard is not { } refused || !refused.Remove(element!))
                        try
                        {
                            evaluating.StopListening(element);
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
    /// Stops listening to every element as a change of the source empties the query, what letting go throws being kept until the change has been followed to its end
    /// </summary>
    void StopListeningToAllWhileMutatingWithAccess()
    {
        ExceptionDispatchInfo? thrown = null;
        StopListeningToAllWithAccess(ref thrown);
        KeepWhileMutating(thrown);
    }

    /// <summary>
    /// Stops listening to every element and lets go of what each occurrence is observed apart by; one whose letting go throws does not keep the others from being let go of, and the first exception is kept in the place specified for the caller to throw once it has finished
    /// </summary>
    void StopListeningToAllWithAccess(ref ExceptionDispatchInfo? thrown)
    {
        var evaluating = Listener;
        for (var node = memberships.FirstNode; node is not null; node = memberships.Next(node))
            try
            {
                evaluating.Forget(node);
            }
            catch (Exception ex)
            {
                thrown ??= ExceptionDispatchInfo.Capture(ex);
            }
        if (listenedTo is { } elements)
        {
            foreach (var element in elements.Keys)
                if (unheard is not { } refused || !refused.Contains(element))
                    try
                    {
                        evaluating.StopListening((TElement)element);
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
                Listener.BeginArrival();
                try
                {
                    TakeSourceChangeWithAccess(e);
                }
                finally
                {
                    raised = Listener.EndArrival();
                }
            }
        }
        catch (Exception ex)
        {
            thrown = ExceptionDispatchInfo.Capture(ex);
        }
        try
        {
            Listener.Take(raised);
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
            var newCount = 0;
            switch (e.Action)
            {
                case NotifyCollectionChangedAction.Remove when e.NewItems is null && e.OldStartingIndex == 0 && e.OldItems is { } removedAll && removedAll.Count == memberships.Count:
                    var removedItems = new ChangedElements<TElement>();
                    for (var node = memberships.FirstNode; node is not null; node = memberships.Next(node))
                        if (node.Weight == 1)
                            removedItems.Add(node.Item.Element);
                    if (faults is { Count: > 0 })
                        faultList = new FaultList();
                    StopListeningToAllWhileMutatingWithAccess();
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
                            if (ReleasePlaceWithAccess(node) is { } fault)
                            {
                                faultList ??= new FaultList(OwnOperationFault);
                                try
                                {
                                    faultList.RemoveElementOccurrence(node.Item.Element, elementComparer);
                                }
                                catch (Exception ex)
                                {
                                    faultList.RemoveElementOccurrenceByReference(node.Item.Element, fault);
                                    KeepWhileMutating(ExceptionDispatchInfo.Capture(ex));
                                }
                            }
                            if (node.Weight == 1)
                                oldItems.Add(element);
                        }
                    }
                    oldItems.Reverse();
                    var newItems = new ChangedElements<TElement>();
                    if (e.NewItems is { Count: 1 } && e.NewStartingIndex >= 0)
                    {
                        var element = (TElement)e.NewItems[0]!;
                        var node = memberships.Insert(e.NewStartingIndex, new Place(element, Listener.NextArrival()), 0);
                        if (EvaluatePlacedWithAccess(node, out var fault))
                        {
                            memberships.SetWeight(node, 1);
                            newItems.Add(element);
                        }
                        if (fault is not null)
                        {
                            (faults ??= [])[node] = fault;
                            faultList ??= new FaultList(OwnOperationFault);
                            faultList.Add(new EvaluationFaultException(element, fault));
                        }
                    }
                    else if (e.NewItems is not null && e.NewStartingIndex >= 0)
                    {
                        var arrived = new List<(Place Item, int Weight)>(Math.Min(e.NewItems.Count, placementChunk));
                        var placed = 0;
                        var arrivedMembers = 0;
                        for (var i = 0; i < e.NewItems.Count; ++i)
                        {
                            arrived.Add((new Place((TElement)e.NewItems[i]!, Listener.NextArrival()), 0));
                            if (arrived.Count == placementChunk || i == e.NewItems.Count - 1)
                            {
                                PlaceArrivedWithAccess(e.NewStartingIndex + placed, arrived, true, ref faultList, ref newItems, ref arrivedMembers);
                                placed += arrived.Count;
                                arrived.Clear();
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
                                movedItems.Add(movedNode.Item.Element);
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
                    StopListeningToAllWhileMutatingWithAccess();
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

    List<TElement> UseEnumerationSnapshotWithAccess()
    {
        if (enumerationSnapshot is null)
        {
            var elements = new List<TElement>(count);
            for (var node = memberships.FirstNode; node is not null; node = memberships.Next(node))
                if (node.Weight == 1)
                    elements.Add(node.Item.Element);
            enumerationSnapshot = elements;
        }
        enumerationSnapshotPatches = 0;
        return enumerationSnapshot;
    }
}
