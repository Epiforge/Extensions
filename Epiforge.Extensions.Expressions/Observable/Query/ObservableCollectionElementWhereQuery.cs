namespace Epiforge.Extensions.Expressions.Observable.Query;

/// <summary>
/// A filtered view of a source whose predicate reads nothing which can change but members of the element it is given and subexpressions which read nothing of the element, and which therefore listens to each element itself and evaluates the predicate for the element which announced, keeping no observation of it, and observes what reads nothing of the element once, evaluating the predicate for every element when that changes
/// </summary>
/// <remarks>
/// What it keeps of an occurrence of an element is its place among the memberships, with when the predicate was first evaluated for it, and, where the element announces changes, an entry by which a change is traced to the places of its occurrences. The predicate is evaluated for an occurrence with the query's lock held when it arrives, as an observation of it would be built, and with no lock held when its element announces and when what is shared changes, the result being taken with the lock held only where the occurrence still has its place
/// </remarks>
sealed class ObservableCollectionElementWhereQuery<TElement>(CollectionObserver collectionObserver, ObservableCollectionQuery<TElement> source, Expression<Func<TElement, bool>> predicate, DirectEvaluator<TElement, bool> evaluator) :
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
    /// What one thread holds as it takes a change of what the predicate shares: the places in the order they are taken, what is noted of each, the evaluation of each still to be committed, and those still to be committed in the order they joined; a change the same thread makes meanwhile of one of these places is taken as a filter observing each element takes it
    /// </summary>
    sealed class Take(ObservableCollectionElementWhereQuery<TElement> query)
    {
        /// <summary>
        /// The places which arrived after the change began and before a getter's change of what the predicate shares taken within it, to be taken once the change has committed its own
        /// </summary>
        internal List<PrefixWeightedSequenceNode<Place>>? Arrived;
        internal ElementListener<TElement, bool>.Change[] Changes = [];
        internal bool Committing;
        internal Exception?[] Faults = [];
        Dictionary<object, int>? indices;
        /// <summary>
        /// Where among the places taken stands the one the calling thread is evaluating while it holds every place, and whether a change of it was asked for meanwhile on this thread, from within its own evaluation
        /// </summary>
        internal int Evaluating = -1;
        internal bool EvaluatingAsked;
        /// <summary>
        /// Whether the calling thread is evaluating the places taken while it holds every place
        /// </summary>
        internal bool HoldingAll;
        internal long[] Order = [];
        internal Take? Outer;
        internal int[] Pending = [];
        /// <summary>
        /// The elements heard again while the change was taken, whose occurrences are evaluated again once it has ended, so that each is evaluated beside apart where any other occurrence of its element is observed apart, which the change's own turns do not ask
        /// </summary>
        internal List<object>? Reheard;
        internal int PendingCount;
        internal readonly ObservableCollectionElementWhereQuery<TElement> Query = query;
        /// <summary>
        /// Where among the places taken stand those the calling thread is evaluating again for changes it made meanwhile, innermost last, so that a change any of those evaluations makes of a place one of them is evaluating is taken as one asked for by that evaluation itself, never as a change to evaluate the place again within it
        /// </summary>
        int[] reevaluating = new int[4];
        int reevaluatingDepth;
        internal ExceptionDispatchInfo? Thrown;
        internal int UnitCount;
        internal PrefixWeightedSequenceNode<Place>[] Units = [];

        /// <summary>
        /// Finds where among the places taken a place stands, where it is one of them
        /// </summary>
        internal bool IndexOf(PrefixWeightedSequenceNode<Place> node, out int index)
        {
            if (indices is null)
            {
                indices = new(UnitCount, ReferenceEqualityComparer.Instance);
                for (var i = 0; i < UnitCount; ++i)
                    indices[Units[i]] = i;
            }
            return indices.TryGetValue(node, out index);
        }

        /// <summary>
        /// Determines whether the calling thread is evaluating a place taken again, at any depth
        /// </summary>
        internal bool IsReevaluating(int index)
        {
            for (var i = 0; i < reevaluatingDepth; ++i)
                if (reevaluating[i] == index)
                    return true;
            return false;
        }

        /// <summary>
        /// Notes that the calling thread begins evaluating a place taken again, within any it is evaluating again already
        /// </summary>
        internal void BeginReevaluating(int index)
        {
            if (reevaluatingDepth == reevaluating.Length)
                Array.Resize(ref reevaluating, reevaluatingDepth * 2);
            reevaluating[reevaluatingDepth++] = index;
        }

        /// <summary>
        /// Notes that the calling thread has ended the innermost evaluation again it began
        /// </summary>
        internal void EndReevaluating() =>
            --reevaluatingDepth;

        /// <summary>
        /// Notes a place's evaluation as one to be committed in its turn, the place joining those still to be committed where it had not
        /// </summary>
        internal void Join(int index, long held, in ElementListener<TElement, bool>.Change change, bool evaluated, Exception? fault, bool again, bool asked = false, bool unsettled = false)
        {
            if ((Order[index] & pending) == 0)
                Pending[PendingCount++] = index;
            Changes[index] = change;
            Faults[index] = fault;
            Order[index] = held & (heldInRun | faultedInRun | 1) | pending | (evaluated ? evaluatedPending : 0) | (again ? evaluatePending : 0) | (asked ? askedPending : 0) | (unsettled ? unsettledPending : 0);
        }

        /// <summary>
        /// Begins a change of what the predicate shares with the places specified, in the order they are taken, renting what it notes of each and starting with nothing noted; which place is evaluated, evaluated again or held whole is put back by what sets it as it ends, whatever is thrown, and whether a change of the place being evaluated was asked for is cleared before each evaluation
        /// </summary>
        internal void Begin(PrefixWeightedSequenceNode<Place>[] units, long[] order, int unitCount, Take? outer)
        {
            PendingCount = 0;
            Units = units;
            Order = order;
            UnitCount = unitCount;
            Outer = outer;
            Changes = ArrayPool<ElementListener<TElement, bool>.Change>.Shared.Rent(unitCount);
            Faults = ArrayPool<Exception?>.Shared.Rent(unitCount);
            Pending = ArrayPool<int>.Shared.Rent(unitCount);
            Committing = false;
            reevaluatingDepth = 0;
        }

        /// <summary>
        /// Ends a change of what the predicate shares, giving back what it rented as it stands, what it notes of each place being written only as the place joins those to be committed and let go of by then, and letting go of everything it refers to, so that the next change begun with it starts from nothing and nothing is kept alive by it meanwhile
        /// </summary>
        internal void Return()
        {
            ArrayPool<ElementListener<TElement, bool>.Change>.Shared.Return(Changes);
            ArrayPool<Exception?>.Shared.Return(Faults);
            ArrayPool<int>.Shared.Return(Pending);
            Changes = [];
            Faults = [];
            Pending = [];
            Arrived = null;
            indices = null;
            Order = [];
            Outer = null;
            Thrown = null;
            Units = [];
        }
    }

    /// <summary>
    /// The change of what the predicate shares the calling thread is taking for this kind of query, the one it took up before reached through <see cref="Take.Outer"/>
    /// </summary>
    [ThreadStatic]
    static Take? currentTake;

    /// <summary>
    /// One occurrence of an element in the source: the element, when the predicate was first evaluated for it, and the word by which a thread claims it to evaluate for a change, which is only ever changed where the place is held, by exchange, and never by assigning the place as a whole
    /// </summary>
    struct Place(TElement element, long arrival)
    {
        internal readonly long Arrival = arrival;
        internal long Claim;
        internal readonly TElement Element = element;
    }

    /// <summary>
    /// The bit of a place's claim word which is set, with the lock held, while the place is held as faulted, where the listener takes changes at once or a change of what the predicate shares may hold every place at once, so that taking a change at once, which reads no fault, never claims such a place, and a change holding every place reads the fault with no lock
    /// </summary>
    const long faultHeld = 1L << 60;
    /// <summary>
    /// What the listener asks of every place for a change of a member the predicate reads outside every operand not always evaluated, or of an unnamed member, which every place heeds
    /// </summary>
    const long heededAlways = -1;
    /// <summary>
    /// What a change of what the predicate shares notes of a place: that the place has a fault, that the change holds the place, and that the place is to be taken by itself; the lowest bit is the place's weight
    /// </summary>
    const long faultedInRun = 2;
    const long heldInRun = 4;
    /// <summary>
    /// What a change of what the predicate shares notes of a place to be committed or taken by itself in its turn, that the evaluation yielded membership, that the place is to be evaluated again as it is committed, another change of it having been asked for, its evaluation having asked for another or thrown, or nothing having been noted of it, that its evaluation asked for another from within itself, which counts toward the limit of rounds asked for so, and that what is noted is not the evaluation the place settled on, its evaluation having asked for another or thrown
    /// </summary>
    const long pending = 16;
    const long evaluatedPending = 32;
    const long evaluatePending = 64;
    const long askedPending = 128;
    const long unsettledPending = 256;
    /// <summary>
    /// The bit of a place's claim word which is set, with the lock held, as the place is taken out of the memberships, nothing which could throw coming between the two, so that whether a place is still one of them is a test of the word; the two lowest bits are the listener's claim, the sixty above them the listener's marks of the operands the place's last evaluation entered, and each is changed leaving every other bit as it is found
    /// </summary>
    const long left = 1L << 62;
    const int maximumEnumerationSnapshotPatches = 128;
    const int placementChunk = 2048;
    /// <summary>
    /// The bit of a place's claim word which is set, with the lock held, on the lone place of an element as another occurrence of it arrives and before that one is evaluated, where the listener takes changes at once; a change taken at once claims the lone place alone, so one which claimed first then fails to let go and goes the ordinary way, and one which comes after cannot claim, while the arrival evaluates the other occurrence after a change the first made; it is cleared as the element becomes lone again
    /// </summary>
    const long oneOfSeveral = 1L << 61;
    /// <summary>
    /// The most places a change of what the predicate shares holds at once
    /// </summary>
    const int runLength = 32;
    const long takenSingly = 8;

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
    ReferenceTable? loneNodes;
    /// <summary>
    /// How many elements the table of lone occurrences is to have room for when it is made: as many as it kept when the query was last emptied, or as the source held as the query last observed it whole, whichever is more
    /// </summary>
    int loneRoom;
    /// <summary>
    /// The elements whose occurrences are recorded but to which listening threw, listened to again as an occurrence of one next arrives, and not stopped listening to, as nothing was added
    /// </summary>
    HashSet<object>? unheard;
    /// <summary>
    /// The elements an occurrence of which came to be observed apart while a later-arrived occurrence of it already was, so that their observations were not built in the order the occurrences arrived, made with the first of them
    /// </summary>
    HashSet<object>? builtOutOfOrder;
    /// <summary>
    /// The places other threads claimed while this query's listener was held whole by another for a change of what the predicate shares, left to that thread, and whether such a change was left to it as well, with the lock held
    /// </summary>
    List<PrefixWeightedSequenceNode<Place>>? leftToHolderOfAll;
    bool sharedChangeLeft;
    /// <summary>
    /// What a change of what the predicate shares holds while it is taken, kept for the next once one has ended, taken and given back by exchange; a change begun while another holds it is given one of its own
    /// </summary>
    Take? spareTake;
    ElementListener<TElement, bool>? listener;
    int liveEnumerations;
    /// <summary>
    /// Whether this query is taking a change of its source, during which a change the source announces, as where a getter read for an arriving element changes the source, waits until this one has been taken
    /// </summary>
    bool followingSourceChange;
    readonly PrefixWeightedSequence<Place> memberships = new();
    /// <summary>
    /// The changes the source announced while this query was taking another, in the order they were announced, made with the first of them
    /// </summary>
    Queue<NotifyCollectionChangedEventArgs>? pendingSourceChanges;
    internal readonly Expression<Func<TElement, bool>> Predicate = predicate;
    /// <summary>
    /// The elements which have left the query but which threw as it stopped listening to them, so that a change they announce still reaches it and is not taken for one announced by another sender, held weakly so that the query keeps none of them alive
    /// </summary>
    ConditionalWeakTable<object, object>? stillHeard;
    bool released;
    /// <summary>
    /// Whether the query has warned that an object which is not one of its elements announced a change to it, which it does once
    /// </summary>
    int warnedOfAnotherSender;
    ObservableQuerySubscription? sourceSubscription;

    public override TElement this[int index]
    {
        get
        {
            using (ObservedLock.Enter(access, this, LockKind.Access))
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
        listener ??= new(collectionObserver, collectionObserver.Engine, Predicate, evaluator, this) { OwnerHoldsByThread = true };

    internal override bool HasIndexerPenalty =>
        true;

    protected override bool Dispose(bool disposing)
    {
        if (disposing)
        {
            if (!source.QueryDisposed(this))
                return false;
            ExceptionDispatchInfo? thrown = null;
            using (ObservedLock.Enter(access, this, LockKind.Access))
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

    bool IElementListenerOwner.ElementChanged(object element, long wanted) =>
        ElementChanged(element, wanted, false);

    /// <summary>
    /// Evaluates every occurrence of an element heard again, each beside apart where any other occurrence of the element is observed apart, so that the element is left with every occurrence apart rather than with a direct one beside them
    /// </summary>
    void IElementListenerOwner.ElementReheard(object element) =>
        ElementChanged(element, -1, true);

    bool ElementChanged(object element, long wanted, bool reheard)
    {
        for (var take = currentTake; take is not null; take = take.Outer)
            if (ReferenceEquals(take.Query, this))
            {
                if (reheard)
                {
                    (take.Reheard ??= []).Add(element);
                    return true;
                }
                if (TakeWithinTake(take, element, wanted))
                    return true;
                break;
            }
        PrefixWeightedSequenceNode<Place>? only = null;
        PrefixWeightedSequenceNode<Place>[]? several = null;
        var heeding = 0;
        var begun = default(ElementListener<TElement, bool>.Change);
        var faulted = false;
        var heldByThread = false;
        ElementListener<TElement, bool>.Taking? taking = null;
        var weight = 0;
        using (ObservedLock.Enter(access, this, LockKind.Access))
        {
            if (released)
                return true;
            if (listenedTo is not { } elements || !elements.TryGetValue(element, out var nodes))
                return stillHeard is { } heard && heard.TryGetValue(element, out _);
            var evaluating = Listener;
            if (nodes.Count == 1)
            {
                if (!evaluating.Heeds(nodes[0], ref ClaimOf(nodes[0]), wanted))
                    return true;
                only = nodes[0];
                if (!IsPlacedWithAccess(only))
                    return true;
                begun = evaluating.Begin(only);
                if (begun.Apart is not null)
                    return true;
                weight = only.Weight;
                faulted = faults is { } known && known.ContainsKey(only);
                if (!faulted && evaluating.ClaimByThreadWithAccess(ref ClaimOf(only), begun))
                    heldByThread = true;
                else if (!evaluating.ClaimWithAccess(ref ClaimOf(only), 0, only, out taking))
                    return true;
            }
            else
            {
                several = new PrefixWeightedSequenceNode<Place>[nodes.Count];
                for (var i = 0; i < several.Length; ++i)
                    if (evaluating.Heeds(nodes[i], ref ClaimOf(nodes[i]), wanted) && !evaluating.IsObservedApart(nodes[i]))
                        several[heeding++] = nodes[i];
            }
        }
        if (heldByThread)
        {
            var evaluating = Listener;
            var evaluated = evaluating.EvaluateHeldByThread(ref ClaimOf(only!), only!.Item.Element, out var fault);
            if (fault is null && (evaluated ? 1 : 0) == weight && evaluating.RelinquishHeldByThread(ref ClaimOf(only)))
                return true;
            TakeClaimedChange(only, evaluating.HoldOrdinarily(ref ClaimOf(only)), true, begun, weight, false, true, evaluated, fault);
        }
        else if (only is not null)
            TakeClaimedChange(only, taking!, true, begun, weight, faulted, false, false, null);
        else
        {
            ExceptionDispatchInfo? thrown = null;
            for (var i = 0; i < heeding; ++i)
                try
                {
                    TakeChange(several![i], reheard);
                }
                catch (Exception ex)
                {
                    thrown ??= ExceptionDispatchInfo.Capture(ex);
                }
            thrown?.Throw();
        }
        return true;
    }

    /// <summary>
    /// Empties the memberships, marking each place as having left them
    /// </summary>
    void EmptyMembershipsWithAccess()
    {
        for (var node = memberships.FirstNode; node is not null; node = memberships.Next(node))
            Interlocked.Or(ref ClaimOf(node), left);
        memberships.Clear();
    }

    /// <summary>
    /// Evaluates the predicate for an occurrence of an element which has just been given its place, listening to the element first where the query does not already, so that a change made on another thread in between waits and then finds the place, and observing the occurrence apart where another occurrence of the element is observed apart already
    /// </summary>
    /// <remarks>
    /// Where listening to the element throws, the element is recorded as unheard, so that the next arrival of an occurrence of it listens to it again, and once that succeeds every occurrence of it is evaluated again, since a change made meanwhile was announced to no one; the occurrence is evaluated all the same; where evaluating throws, the occurrence keeps its place outside the query, to be evaluated again when the element next changes. Either exception is kept until the change being followed has been followed to its end, or thrown at once where no change is
    /// </remarks>
    bool EvaluatePlacedWithAccess(PrefixWeightedSequenceNode<Place> node, out Exception? fault, out bool isLone)
    {
        var element = node.Item.Element;
        var evaluating = Listener;
        ExceptionDispatchInfo? thrown = null;
        isLone = false;
        var besideApart = false;
        if (evaluating.IsListenedTo(element))
        {
            ref var nodes = ref CollectionsMarshal.GetValueRefOrAddDefault(listenedTo ??= new(ReferenceEqualityComparer.Instance), element!, out var exists);
            if (exists && nodes.Count == 1 && evaluating.TakesAtOnce)
                Interlocked.Or(ref ClaimOf(nodes[0]), oneOfSeveral);
            if (exists && evaluating.ObservesAnyApart)
                for (var i = 0; i < nodes.Count && !besideApart; ++i)
                    besideApart = evaluating.IsObservedApart(nodes[i]);
            nodes.Add(node);
            isLone = !exists;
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
            result = evaluating.EvaluateArriving(element, node, ref ClaimOf(node), out fault, besideApart);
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
    /// Determines whether a place is still one of the memberships, which one marked as having left is not: each place is marked as it is taken out of them, alone or among several, and as they are emptied
    /// </summary>
    static bool IsPlacedWithAccess(PrefixWeightedSequenceNode<Place> node) =>
        (Volatile.Read(ref ClaimOf(node)) & left) == 0;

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
            if (EvaluatePlacedWithAccess(node, out var fault, out var isLone))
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
            KeepArrivedWithAccess(node, fault, isLone);
        }
    }

    void IElementListenerOwner.ChangedByAnotherSender(object sender)
    {
        if (Interlocked.Exchange(ref warnedOfAnotherSender, 1) == 0)
            collectionObserver.WarnElementChangeAnnouncedByAnotherSender(ToString(), sender.GetType());
        ((IElementListenerOwner)this).SharedChanged();
    }

    /// <summary>
    /// Evaluates the predicate for every occurrence of every element, once the propagation of a change to what the predicate shares has ended, in the order it was first evaluated for them, which is the order an observation of each would announce in, as a filter observing each element announces: first every place is evaluated once with one state, held all at once by one word of the listener where <see cref="ElementListener{TElement, TResult}.HoldsAllWithAccess"/> allows, and otherwise held a stretch at a time under one hold of the lock, a place whose membership and fault the evaluation leaves as they were with nothing to record or asked for being let go with no lock taken and every other joining those to be committed with its evaluation; then each is committed in the order it joined, or evaluated again where another change of it was asked for meanwhile or its evaluation threw, places observed apart being taken by themselves in their turn. A change the same thread makes of a place meanwhile is taken by <see cref="TakeWithinTake"/>; a change of what the predicate shares made on another thread while this one holds every place is left to this one, which takes it again once it has taken this one
    /// </summary>
    void IElementListenerOwner.SharedChanged()
    {
        ExceptionDispatchInfo? thrown = null;
        var again = true;
        while (again)
        {
            again = false;
            try
            {
                TakeSharedChange(ref again);
            }
            catch (Exception ex)
            {
                thrown ??= ExceptionDispatchInfo.Capture(ex);
            }
        }
        thrown?.Throw();
    }

    /// <summary>
    /// Takes a change of what the predicate shares as <see cref="IElementListenerOwner.SharedChanged"/> describes, noting where it is to be taken again because another thread's change of it was left to this one as it held every place
    /// </summary>
    void TakeSharedChange(ref bool again)
    {
        for (var enclosing = currentTake; enclosing is not null; enclosing = enclosing.Outer)
            if (ReferenceEquals(enclosing.Query, this))
            {
                if (enclosing.HoldingAll)
                {
                    TakeSharedChangeWithinTake(enclosing);
                    return;
                }
                break;
            }
        PrefixWeightedSequenceNode<Place>[] units;
        long[] order;
        int unitCount;
        var isInOrder = true;
        var evaluating = Listener;
        bool holdsAll;
        using (ObservedLock.Enter(access, this, LockKind.Access))
        {
            if (released || memberships.Count == 0)
                return;
            holdsAll = evaluating.HoldsAllWithAccess;
            unitCount = memberships.Count;
            units = ArrayPool<PrefixWeightedSequenceNode<Place>>.Shared.Rent(unitCount);
            order = ArrayPool<long>.Shared.Rent(unitCount);
            var i = 0;
            var last = long.MinValue;
            for (var node = memberships.FirstNode; node is not null; node = memberships.Next(node))
            {
                var arrival = node.Item.Arrival;
                if (arrival < last)
                    isInOrder = false;
                last = arrival;
                units[i] = node;
                order[i++] = arrival;
            }
        }
        ElementListener<TElement, bool>.Taking? taking = null;
        Take? take = null;
        List<object>? reheard = null;
        ExceptionDispatchInfo? thrownAtEnd = null;
        try
        {
            if (!isInOrder)
                Array.Sort(order, units, 0, unitCount);
            Array.Clear(order, 0, unitCount);
            take = Interlocked.Exchange(ref spareTake, null) ?? new Take(this);
            take.Begin(units, order, unitCount, currentTake);
            currentTake = take;
            taking = evaluating.BeginRun();
            if (holdsAll && !EvaluateHoldingAll(take, taking, ref again))
                return;
            for (int start = holdsAll ? unitCount : 0, end; start < unitCount; start = end)
            {
                end = Math.Min(start + runLength, unitCount);
                using (ObservedLock.Enter(access, this, LockKind.Access))
                    for (var i = start; i < end; ++i)
                    {
                        var node = units[i];
                        if ((order[i] & pending) != 0 || released || !IsPlacedWithAccess(node))
                            continue;
                        if (evaluating.IsObservedApart(node))
                            order[i] = takenSingly;
                        else if (evaluating.Hold(ref ClaimOf(node), 0, node))
                            order[i] = heldInRun | (faults is { } known && known.ContainsKey(node) ? faultedInRun : 0) | (long)node.Weight;
                    }
                for (var i = start; i < end; ++i)
                {
                    if (order[i] == takenSingly)
                    {
                        order[i] = takenSingly | pending;
                        take.Pending[take.PendingCount++] = i;
                        continue;
                    }
                    EvaluateHeldInRun(take, i, taking);
                }
            }
            take.Committing = true;
            for (var p = 0; p < take.PendingCount; ++p)
            {
                var i = take.Pending[p];
                var held = order[i];
                if ((held & pending) == 0)
                    continue;
                order[i] = 0;
                var node = units[i];
                var change = take.Changes[i];
                take.Changes[i] = default;
                var fault = take.Faults[i];
                take.Faults[i] = null;
                try
                {
                    if ((held & takenSingly) != 0)
                        TakeChange(node);
                    else
                        CommitPending(node, held, change, fault, take);
                }
                catch (Exception ex)
                {
                    take.Thrown ??= ExceptionDispatchInfo.Capture(ex);
                }
            }
            for (var a = 0; take.Arrived is { } arrived && a < arrived.Count; ++a)
                try
                {
                    TakeChange(arrived[a]);
                }
                catch (Exception ex)
                {
                    take.Thrown ??= ExceptionDispatchInfo.Capture(ex);
                }
        }
        finally
        {
            ExceptionDispatchInfo? thrown = null;
            if (take is not null)
            {
                currentTake = take.Outer;
                thrown = take.Thrown;
            }
            try
            {
                if (taking is not null)
                {
                    for (var i = 0; i < unitCount; ++i)
                        if ((order[i] & heldInRun) != 0)
                            evaluating.Abandon(ref ClaimOf(units[i]), 0, taking);
                    evaluating.EndRun(taking);
                }
            }
            catch (Exception ex)
            {
                thrown ??= ExceptionDispatchInfo.Capture(ex);
            }
            if (take is not null)
            {
                for (var p = 0; p < take.PendingCount; ++p)
                {
                    var i = take.Pending[p];
                    take.Faults[i] = null;
                    var change = take.Changes[i];
                    take.Changes[i] = default;
                    try
                    {
                        ElementListener<TElement, bool>.Discard(ref change);
                    }
                    catch (Exception ex)
                    {
                        thrown ??= ExceptionDispatchInfo.Capture(ex);
                    }
                }
                reheard = take.Reheard;
                take.Reheard = null;
                take.Return();
                Volatile.Write(ref spareTake, take);
                thrownAtEnd = thrown;
            }
            Array.Clear(units, 0, unitCount);
            ArrayPool<PrefixWeightedSequenceNode<Place>>.Shared.Return(units);
            ArrayPool<long>.Shared.Return(order);
            if (reheard is not null)
                foreach (var element in reheard)
                    try
                    {
                        ElementChanged(element, -1, true);
                    }
                    catch (Exception ex)
                    {
                        thrownAtEnd ??= ExceptionDispatchInfo.Capture(ex);
                    }
        }
        thrownAtEnd?.Throw();
    }

    /// <summary>
    /// Evaluates a place a change of what the predicate shares holds by itself, once, with the one state of the change: a place whose membership and fault the evaluation leaves as they were with nothing to record or asked for is let go, and any other joins those to be committed with its evaluation; one which has left is let go unevaluated
    /// </summary>
    void EvaluateHeldInRun(Take take, int i, ElementListener<TElement, bool>.Taking taking)
    {
        var order = take.Order;
        var held = order[i];
        if ((held & heldInRun) == 0 || (held & pending) != 0)
            return;
        var evaluating = Listener;
        var node = take.Units[i];
        if (Volatile.Read(ref released) || !IsPlacedWithAccess(node))
        {
            order[i] = 0;
            evaluating.Abandon(ref ClaimOf(node), 0, taking);
            return;
        }
        var change = default(ElementListener<TElement, bool>.Change);
        taking.AskedByItself = false;
        taking.RoundsAskedByItself = 0;
        try
        {
            var evaluated = evaluating.EvaluateChange(node.Item.Element, node, taking, ref change, out var newFault);
            var asked = taking.AskedByItself;
            var again = asked;
            if (!asked && newFault is null && (held & faultedInRun) == 0 && (evaluated ? 1 : 0) == (int)(held & 1) && evaluating.EndsAtOnce(change, ref ClaimOf(node)))
            {
                if (!evaluating.Relinquish(ref ClaimOf(node), 0, taking))
                {
                    order[i] = 0;
                    return;
                }
                again = true;
            }
            take.Join(i, held, change, evaluated, newFault, again, asked, asked);
            change = default;
        }
        catch (Exception ex)
        {
            take.Thrown ??= ExceptionDispatchInfo.Capture(ex);
            take.Join(i, held, default, false, null, true, false, true);
        }
        finally
        {
            taking.AskedByItself = false;
            taking.RoundsAskedByItself = 0;
        }
        DiscardKeeping(ref change, take);
    }

    /// <summary>
    /// Evaluates every place of a change of what the predicate shares, in order, while the calling thread holds every place at once, writing nothing to a place the evaluation leaves as it was; a place which has left is passed over, one which another thread holds by itself or which has a fault is held and evaluated by itself, and one the evaluation moves, or whose evaluation threw or asked for another from within itself, is held by itself from then on and joins those to be committed. As it ends it lets every place go, with the lock held, and takes what other threads left to it meanwhile. Yields whether it held every place, which it does not where another thread holds them, the change then being left to that thread
    /// </summary>
    bool EvaluateHoldingAll(Take take, ElementListener<TElement, bool>.Taking taking, ref bool again)
    {
        var evaluating = Listener;
        while (!evaluating.HoldAll())
            using (ObservedLock.Enter(access, this, LockKind.Access))
                if (evaluating.AnotherHoldsAllWithAccess)
                {
                    sharedChangeLeft = true;
                    return false;
                }
        try
        {
            take.HoldingAll = true;
            for (var i = 0; i < take.UnitCount; ++i)
            {
                var node = take.Units[i];
                if ((take.Order[i] & pending) != 0)
                    continue;
                ref var word = ref ClaimOf(node);
                var kept = Volatile.Read(ref word);
                if ((kept & left) != 0 || Volatile.Read(ref released))
                    continue;
                if ((kept & (3 | faultHeld)) != 0)
                {
                    using (ObservedLock.Enter(access, this, LockKind.Access))
                    {
                        if (released || !IsPlacedWithAccess(node) || !evaluating.Hold(ref word, 0, node))
                            continue;
                        take.Order[i] = heldInRun | (faults is { } known && known.ContainsKey(node) ? faultedInRun : 0) | (long)node.Weight;
                    }
                    EvaluateHeldInRun(take, i, taking);
                    continue;
                }
                var weight = node.Weight;
                bool evaluated;
                Exception? fault;
                take.Evaluating = i;
                take.EvaluatingAsked = false;
                try
                {
                    evaluated = evaluating.EvaluateWithAll(node.Item.Element, taking, out fault);
                }
                catch (Exception ex)
                {
                    take.Evaluating = -1;
                    take.Thrown ??= ExceptionDispatchInfo.Capture(ex);
                    if (evaluating.Hold(ref word, 0, node))
                        take.Join(i, heldInRun | (long)weight, default, false, null, true, false, true);
                    continue;
                }
                take.Evaluating = -1;
                var asked = take.EvaluatingAsked;
                if ((take.Order[i] & pending) != 0 || !asked && fault is null && (evaluated ? 1 : 0) == weight || !evaluating.Hold(ref word, 0, node))
                    continue;
                take.Join(i, heldInRun | (long)weight, default, evaluated, fault, asked, asked, asked);
            }
        }
        finally
        {
            take.Evaluating = -1;
            take.HoldingAll = false;
            List<PrefixWeightedSequenceNode<Place>>? leftToThis = null;
            using (ObservedLock.Enter(access, this, LockKind.Access))
                if (evaluating.LetAllGoWithAccess())
                {
                    leftToThis = leftToHolderOfAll;
                    leftToHolderOfAll = null;
                    if (sharedChangeLeft)
                    {
                        sharedChangeLeft = false;
                        again = true;
                    }
                }
            for (var i = 0; leftToThis is not null && i < leftToThis.Count; ++i)
                try
                {
                    TakeChange(leftToThis[i]);
                }
                catch (Exception ex)
                {
                    take.Thrown ??= ExceptionDispatchInfo.Capture(ex);
                }
        }
        return true;
    }

    /// <summary>
    /// Takes a change of what the predicate shares which the calling thread makes while it evaluates the places of such a change holding every place, as a getter read for one of them may, within that change and in its order, as a filter observing each element takes it: the place being evaluated is to be evaluated again in its turn, joining those to be committed now, each place still to be committed is evaluated again and keeps its turn, and any other the change moves joins them; a place which has arrived since that change began is taken once that change has committed its own
    /// </summary>
    void TakeSharedChangeWithinTake(Take take)
    {
        var evaluating = Listener;
        ExceptionDispatchInfo? thrown = null;
        for (var i = 0; i < take.UnitCount; ++i)
            try
            {
                var node = take.Units[i];
                if (i == take.Evaluating)
                {
                    take.EvaluatingAsked = true;
                    if ((take.Order[i] & pending) == 0 && evaluating.Hold(ref ClaimOf(node), 0, node))
                        take.Join(i, heldInRun | (long)node.Weight, default, false, null, true, true, true);
                }
                else if (!TakeOccurrenceWithinTake(take, node))
                    TakeChange(node);
            }
            catch (Exception ex)
            {
                thrown ??= ExceptionDispatchInfo.Capture(ex);
            }
        using (ObservedLock.Enter(access, this, LockKind.Access))
            if (!released)
                for (var node = memberships.FirstNode; node is not null; node = memberships.Next(node))
                    if (!take.IndexOf(node, out _) && !(take.Arrived?.Contains(node) ?? false))
                        (take.Arrived ??= []).Add(node);
        thrown?.Throw();
    }

    bool IElementListenerOwner.LeftToHolderOfAll(object unit)
    {
        var node = (PrefixWeightedSequenceNode<Place>)unit;
        using (ObservedLock.Enter(access, this, LockKind.Access))
        {
            if (!Listener.AnotherHoldsAllWithAccess)
                return false;
            (leftToHolderOfAll ??= []).Add(node);
            ElementListener<TElement, bool>.AbandonHeld(ref ClaimOf(node));
            return true;
        }
    }

    /// <summary>
    /// Commits a place a change of what the predicate shares holds, in its turn, with the evaluation noted for it, or evaluating it again where that is noted or another change of it has been asked for meanwhile
    /// </summary>
    void CommitPending(PrefixWeightedSequenceNode<Place> node, long held, ElementListener<TElement, bool>.Change change, Exception? fault, Take take)
    {
        var evaluating = Listener;
        if ((held & evaluatePending) != 0 || ElementListener<TElement, bool>.IsRequested(ref ClaimOf(node)))
        {
            try
            {
                ElementListener<TElement, bool>.Discard(ref change);
            }
            catch (Exception ex)
            {
                take.Thrown ??= ExceptionDispatchInfo.Capture(ex);
            }
            ElementListener<TElement, bool>.TakeRequest(ref ClaimOf(node));
            TakeClaimedChange(node, evaluating.TakingForRun((held & askedPending) != 0, false), false, default, 0, false, false, false, null);
        }
        else if ((held & (askedPending | faultedInRun | unsettledPending)) != 0 || fault is not null || change.Apart is not null || !evaluating.EndsAtOnce(change, ref ClaimOf(node)))
            TakeClaimedChange(node, evaluating.TakingForRun((held & askedPending) != 0, true), true, change, (int)(held & 1), (held & faultedInRun) != 0, true, (held & evaluatedPending) != 0, fault);
        else
            CommitByHold(node, (held & evaluatedPending) != 0);
    }

    /// <summary>
    /// Commits the membership the calling thread evaluated for a place it holds with nothing taken to hold it by, where the evaluation built nothing and left nothing to record and the place has no fault before or after, and lets the place go before what was produced is raised; where another change of it was asked for meanwhile, or anything throws before it is let go, it stays held while what was produced is raised and is then evaluated again, as <see cref="TakeClaimedChange"/> takes a round it is asked to evaluate again, whatever a handler throws as that is raised
    /// </summary>
    void CommitByHold(PrefixWeightedSequenceNode<Place> node, bool evaluated)
    {
        var evaluating = Listener;
        var letGo = false;
        try
        {
            using var notificationDeferral = DeferNotificationsUntilMutationCompletes();
            using (ObservedLock.Enter(access, this, LockKind.Access))
            {
                if (released || !IsPlacedWithAccess(node))
                {
                    letGo = true;
                    ElementListener<TElement, bool>.AbandonHeld(ref ClaimOf(node));
                    return;
                }
                FlipMembershipWithAccess(node, evaluated);
            }
            ElementListenerSeams.CommittedByHold?.Invoke(node.Item.Element);
            letGo = evaluating.LetGoHeld(ref ClaimOf(node));
        }
        finally
        {
            if (!letGo)
            {
                ElementListener<TElement, bool>.TakeRequest(ref ClaimOf(node));
                TakeClaimedChange(node, evaluating.TakingForRun(false, false), false, default, 0, false, false, false, null);
            }
        }
    }

    /// <summary>
    /// Takes a change the calling thread makes of an element while it takes a change of what the predicate shares, for each of its occurrences but those observed apart, whose observations take it, and but those whose predicate does not read the member changed, what a place still to be committed reads being what its noted evaluation read, as a filter observing each element takes it, yielding whether it did: before any place is committed, a place still to be committed is evaluated again and keeps its turn, and any other the change moves joins those still to be committed; once places are being committed, a place still to be committed is evaluated again and keeps its turn where that yields what is noted for it, and is committed at once where it does not; anything else is left to be taken as any change is
    /// </summary>
    bool TakeWithinTake(Take take, object element, long wanted)
    {
        PrefixWeightedSequenceNode<Place>?[] occurrences;
        using (ObservedLock.Enter(access, this, LockKind.Access))
        {
            if (released || listenedTo is not { } elements || !elements.TryGetValue(element, out var nodes) || nodes.Count == 0)
                return false;
            occurrences = new PrefixWeightedSequenceNode<Place>?[nodes.Count];
            var evaluating = Listener;
            for (var i = 0; i < occurrences.Length; ++i)
                if ((nodes.Count == 1 || !evaluating.IsObservedApart(nodes[i])) && HeedsWithinTakeWithAccess(take, nodes[i], wanted))
                    occurrences[i] = nodes[i];
        }
        if (occurrences.Length == 1)
            return occurrences[0] is not { } only || TakeOccurrenceWithinTake(take, only);
        ExceptionDispatchInfo? thrown = null;
        for (var i = 0; i < occurrences.Length; ++i)
            try
            {
                if (occurrences[i] is { } occurrence && !TakeOccurrenceWithinTake(take, occurrence))
                    TakeChange(occurrence);
            }
            catch (Exception ex)
            {
                thrown ??= ExceptionDispatchInfo.Capture(ex);
            }
        thrown?.Throw();
        return true;
    }

    /// <summary>
    /// Determines, with the lock held, whether a change of a member is one an occurrence is evaluated for within a change of what the predicate shares: by what its noted evaluation read where it is still to be committed with an evaluation noted, by what its last evaluation read otherwise, and always where it is the place being evaluated holding every place or evaluated again, whose change is taken as one it asked for itself
    /// </summary>
    bool HeedsWithinTakeWithAccess(Take take, PrefixWeightedSequenceNode<Place> node, long wanted)
    {
        var evaluating = Listener;
        if (!take.IndexOf(node, out var index))
            return evaluating.Heeds(node, ref ClaimOf(node), wanted);
        if (index == take.Evaluating || take.IsReevaluating(index))
            return true;
        var held = take.Order[index];
        if ((held & pending) != 0 && (held & (evaluatePending | takenSingly)) == 0 && take.Changes[index].Built is null && take.Changes[index].Apart is null)
            return wanted == heededAlways || evaluating.EndsAtOnce(default) || (take.Changes[index].Reached & wanted) != 0;
        return evaluating.Heeds(node, ref ClaimOf(node), wanted);
    }

    /// <summary>
    /// Takes a change the calling thread makes of one occurrence of an element while it takes a change of what the predicate shares, as <see cref="TakeWithinTake"/> describes, yielding whether it did
    /// </summary>
    bool TakeOccurrenceWithinTake(Take take, PrefixWeightedSequenceNode<Place> node)
    {
        if (!take.IndexOf(node, out var index))
            return false;
        if (index == take.Evaluating)
        {
            take.EvaluatingAsked = true;
            return true;
        }
        if (take.IsReevaluating(index))
            return false;
        var held = take.Order[index];
        var evaluating = Listener;
        if ((held & takenSingly) != 0)
            return false;
        if (take.Committing)
        {
            if ((held & pending) == 0)
                return false;
            var reevaluated = Reevaluate(node, index, out var change, out var fault, take);
            if (!reevaluated.Settled)
            {
                take.Order[index] = held | evaluatePending | unsettledPending;
                return true;
            }
            if (!reevaluated.Asked && ((held & unsettledPending) != 0 || fault is null && take.Faults[index] is null && reevaluated.Evaluated == ((held & evaluatedPending) != 0)))
            {
                var kept = take.Changes[index];
                take.Join(index, held, change, reevaluated.Evaluated, fault, false);
                DiscardKeeping(ref kept, take);
                return true;
            }
            take.Order[index] = 0;
            var stale = take.Changes[index];
            take.Changes[index] = default;
            take.Faults[index] = null;
            DiscardKeeping(ref stale, take);
            TakeClaimedChange(node, evaluating.TakingForRun(reevaluated.Asked, true), true, change, (int)(held & 1), (held & faultedInRun) != 0, true, reevaluated.Evaluated, fault);
            return true;
        }
        if ((held & pending) != 0)
        {
            var reevaluated = Reevaluate(node, index, out var change, out var fault, take);
            if (!reevaluated.Settled)
            {
                take.Order[index] = held | evaluatePending | unsettledPending;
                return true;
            }
            var stale = take.Changes[index];
            take.Join(index, held, change, reevaluated.Evaluated, fault, reevaluated.Asked, reevaluated.Asked, reevaluated.Asked);
            DiscardKeeping(ref stale, take);
            return true;
        }
        if ((held & heldInRun) != 0)
            return false;
        int weight;
        bool faulted;
        using (ObservedLock.Enter(access, this, LockKind.Access))
        {
            if (released || !IsPlacedWithAccess(node) || evaluating.IsObservedApart(node))
                return false;
            if (!evaluating.Hold(ref ClaimOf(node), 0, node))
                return true;
            weight = node.Weight;
            faulted = faults is { } known && known.ContainsKey(node);
        }
        var heldNow = heldInRun | (faulted ? faultedInRun : 0) | (long)weight;
        var moved = Reevaluate(node, index, out var movedChange, out var movedFault, take);
        if (!moved.Settled)
        {
            take.Join(index, heldNow, default, false, null, true, false, true);
            return true;
        }
        if (!moved.Asked && movedFault is null && !faulted && (moved.Evaluated ? 1 : 0) == weight && evaluating.EndsAtOnce(movedChange, ref ClaimOf(node)))
        {
            var letGo = evaluating.TakingForRun(false, false);
            if (!evaluating.Relinquish(ref ClaimOf(node), 0, letGo))
                return true;
            evaluating.GiveBackTaking(letGo);
            take.Join(index, heldNow, movedChange, moved.Evaluated, null, true);
            return true;
        }
        take.Join(index, heldNow, movedChange, moved.Evaluated, movedFault, moved.Asked, moved.Asked, moved.Asked);
        return true;
    }

    /// <summary>
    /// Lets go of what an evaluation built for a change of what the predicate shares, keeping what that throws for the change to throw once it ends
    /// </summary>
    static void DiscardKeeping(ref ElementListener<TElement, bool>.Change change, Take take)
    {
        try
        {
            ElementListener<TElement, bool>.Discard(ref change);
        }
        catch (Exception ex)
        {
            take.Thrown ??= ExceptionDispatchInfo.Capture(ex);
        }
    }

    /// <summary>
    /// Evaluates a place the calling thread holds for a change of what the predicate shares, again, with what it takes to evaluate with for the purpose, a change the evaluation makes of the same place being taken as one it asked for itself, for which it is evaluated again until it settles as a filter observing the element evaluates it, faulting it where it never does; an observation an evaluation builds is taken at once as the one the place is observed apart by, as taking a change takes it, so that each evaluation after it reads that observation rather than the element, yielding whether the evaluation came back, what it yielded, and whether it still asked for another
    /// </summary>
    (bool Settled, bool Evaluated, bool Asked) Reevaluate(PrefixWeightedSequenceNode<Place> node, int index, out ElementListener<TElement, bool>.Change change, out Exception? fault, Take take)
    {
        var evaluating = Listener;
        var taking = evaluating.TakingForRun(false, false);
        take.BeginReevaluating(index);
        change = default;
        try
        {
            using (ObservedLock.Enter(access, this, LockKind.Access))
            {
                change = evaluating.Begin(node);
                change.BesideApart = change.Apart is null && IsBesideApartWithAccess(node);
            }
            var apartNow = change.Apart;
            for (var rounds = 0; ; ++rounds)
            {
                taking.AskedByItself = false;
                taking.RoundsAskedByItself = rounds;
                var evaluated = evaluating.EvaluateChange(node.Item.Element, node, taking, ref change, out fault);
                if (evaluating.NeverSettles(taking, change))
                {
                    fault = evaluating.NeverSettled(node.Item.Element);
                    return (true, false, false);
                }
                if (change.Built is not null)
                {
                    using (ObservedLock.Enter(access, this, LockKind.Access))
                        if (!released && IsPlacedWithAccess(node))
                        {
                            evaluating.End(node, ref ClaimOf(node), taking, ref change, ref evaluated, ref fault);
                            change = evaluating.Begin(node);
                            apartNow = change.Apart;
                        }
                    if (change.Built is not null)
                    {
                        DiscardKeeping(ref change, take);
                        change = default;
                        return (true, evaluated, false);
                    }
                }
                if (!taking.AskedByItself)
                    return (true, evaluated, false);
                if (rounds >= ObservableExpression.UnsettledEvaluationLimit - 1)
                    return (true, evaluated, true);
                DiscardKeeping(ref change, take);
                change = new() { Apart = apartNow };
            }
        }
        catch (Exception ex)
        {
            take.Thrown ??= ExceptionDispatchInfo.Capture(ex);
            fault = null;
            return (false, false, false);
        }
        finally
        {
            take.EndReevaluating();
            evaluating.GiveBackTaking(taking);
        }
    }

    /// <summary>
    /// Evaluates the predicate for one occurrence of an element with no lock held, and takes the result with the lock held where the occurrence still has its place, unless the result leaves the occurrence's membership as it was with no fault before or after and nothing to record of what was read, which only the thread holding the occurrence could have changed meanwhile; where another change of it arrived meanwhile, it is evaluated again before it is let go, and it is let go before what was produced is raised, so that a handler which changes something finds it free. What a handler throws is thrown again once nothing is left to evaluate
    /// </summary>
    void TakeChange(PrefixWeightedSequenceNode<Place> node, bool reheard = false)
    {
        if (Listener.Claim(ref ClaimOf(node), 0, node, out var taking))
            TakeClaimedChange(node, taking, false, default, 0, false, false, false, null, reheard);
    }

    /// <summary>
    /// Takes the change of a place the calling thread has claimed, as <see cref="TakeChange"/> describes; the first evaluation is begun already where the caller claimed the place with the lock held, having found it placed, and read under that same hold what beginning reads, in which case the lock is not taken again to begin it; it is made already too where the caller held the place by its thread's own number, evaluated, and found that not to be the end of the change; where its element is heard again, it is evaluated beside apart where any other occurrence of the element is observed apart
    /// </summary>
    void TakeClaimedChange(PrefixWeightedSequenceNode<Place> node, ElementListener<TElement, bool>.Taking taking, bool isBegun, ElementListener<TElement, bool>.Change begun, int begunWeight, bool begunFaulted, bool isEvaluated, bool begunEvaluated, Exception? begunFault, bool reheard = false)
    {
        var evaluating = Listener;
        var held = true;
        ExceptionDispatchInfo? thrown = null;
        List<LaterOccurrence>? laters = null;
        while (held)
        {
            var settled = false;
            var change = default(ElementListener<TElement, bool>.Change);
            try
            {
                int weight;
                bool faulted;
                if (isBegun)
                {
                    isBegun = false;
                    change = begun;
                    weight = begunWeight;
                    faulted = begunFaulted;
                }
                else
                    using (ObservedLock.Enter(access, this, LockKind.Access))
                    {
                        if (released || !IsPlacedWithAccess(node))
                        {
                            held = false;
                            settled = true;
                            evaluating.Abandon(ref ClaimOf(node), 0, taking);
                            break;
                        }
                        change = evaluating.Begin(node);
                        change.BesideApart = change.Apart is null && IsBesideApartWithAccess(node, reheard);
                        weight = node.Weight;
                        faulted = faults is { } known && known.ContainsKey(node);
                    }
                bool evaluated;
                Exception? newFault;
                if (isEvaluated)
                {
                    isEvaluated = false;
                    evaluated = begunEvaluated;
                    newFault = begunFault;
                }
                else
                    evaluated = evaluating.EvaluateChange(node.Item.Element, node, taking, ref change, out newFault);
                var neverSettled = evaluating.NeverSettles(taking, change);
                if (neverSettled)
                {
                    newFault = evaluating.NeverSettled(node.Item.Element);
                    evaluated = false;
                }
                if (change.Apart is null && newFault is null && !faulted && (evaluated ? 1 : 0) == weight && evaluating.EndsAtOnce(change, ref ClaimOf(node)))
                {
                    held = false;
                    settled = true;
                    held = evaluating.Relinquish(ref ClaimOf(node), 0, taking);
                    continue;
                }
                if (change.Built is not null && laters is null && !TakesSharedChangeOnThisThread())
                    laters = EvaluateLaterOccurrencesBesideApart(node, ref thrown);
                using (var notificationDeferral = DeferNotificationsUntilMutationCompletes())
                {
                    using (ObservedLock.Enter(access, this, LockKind.Access))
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
                            evaluating.End(node, ref ClaimOf(node), taking, ref change, ref evaluated, ref newFault);
                            if (change.Apart is { } observed && !neverSettled)
                                (newFault, evaluated) = observed.Evaluation;
                            if (laters is not null)
                                foreach (var later in laters)
                                    if (later.Change.Built is { } built && IsPlacedWithAccess(later.Node))
                                    {
                                        evaluating.ListenApart(later.Node, ref ClaimOf(later.Node), built);
                                        later.Change.Apart = built;
                                        later.Change.Built = null;
                                        var letGo = evaluating.TakingForRun(false, false);
                                        if (evaluating.Relinquish(ref ClaimOf(later.Node), 0, letGo))
                                            evaluating.GiveBackTaking(letGo);
                                        else
                                            later.LetGo = true;
                                    }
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
        if (laters is not null)
            foreach (var later in laters)
                try
                {
                    if (later.LetGo)
                        TakeChange(later.Node);
                    else if (later.Retake)
                    {
                        var letGo = evaluating.TakingForRun(false, true);
                        if (evaluating.Relinquish(ref ClaimOf(later.Node), 0, letGo))
                            TakeClaimedChange(later.Node, letGo, false, default, 0, false, false, false, null);
                    }
                    else
                        TakeClaimedChange(later.Node, evaluating.TakingForRun(later.Asked, true), true, later.Change, later.Weight, later.Faulted, true, later.Evaluated, later.Fault);
                }
                catch (Exception ex)
                {
                    thrown ??= ExceptionDispatchInfo.Capture(ex);
                }
        thrown?.Throw();
    }

    /// <summary>
    /// A later occurrence of an element evaluated beside apart as an earlier one is committed apart for the first time, held until that one is committed, to be committed itself in its turn
    /// </summary>
    sealed class LaterOccurrence(PrefixWeightedSequenceNode<Place> node, int weight, bool faulted)
    {
        internal bool Asked;
        internal ElementListener<TElement, bool>.Change Change;
        internal bool Evaluated;
        internal Exception? Fault;
        internal readonly bool Faulted = faulted;
        /// <summary>
        /// Whether it was let go once it was listened to, before the earlier one was announced, so that a change of it within that announcement is taken by its observation, in which case it is then taken as any change of it is
        /// </summary>
        internal bool LetGo;
        internal readonly PrefixWeightedSequenceNode<Place> Node = node;
        /// <summary>
        /// Whether evaluating it threw, in which case it is let go, and taken again only where a change of it was asked for meanwhile
        /// </summary>
        internal bool Retake;
        internal readonly int Weight = weight;
    }

    /// <summary>
    /// Determines whether the calling thread is taking a change of what the predicate shares for this query, whose first phase has evaluated every place already
    /// </summary>
    bool TakesSharedChangeOnThisThread()
    {
        for (var take = currentTake; take is not null; take = take.Outer)
            if (ReferenceEquals(take.Query, this))
                return true;
        return false;
    }

    /// <summary>
    /// Determines whether an occurrence is to be evaluated beside apart, an earlier-arrived occurrence of its element being observed apart, or any other where its element is heard again, with the lock held
    /// </summary>
    bool IsBesideApartWithAccess(PrefixWeightedSequenceNode<Place> node, bool reheard = false)
    {
        var evaluating = Listener;
        if (!evaluating.ObservesAnyApart || listenedTo is not { } elements || node.Item.Element is not { } element || !elements.TryGetValue(element, out var nodes) || nodes.Count < 2)
            return false;
        var arrival = node.Item.Arrival;
        for (var i = 0; i < nodes.Count; ++i)
            if ((reheard ? !ReferenceEquals(nodes[i], node) : nodes[i].Item.Arrival < arrival) && evaluating.IsObservedApart(nodes[i]))
                return true;
        return false;
    }

    /// <summary>
    /// Records the element of a place which has come to be observed apart where a later-arrived occurrence of it already is, so that a change of the element is taken by the occurrences' observations in the order the occurrences arrived rather than the order the observations were built in, with the lock held
    /// </summary>
    void IElementListenerOwner.ListenedApart(object unit)
    {
        var node = (PrefixWeightedSequenceNode<Place>)unit;
        if (listenedTo is not { } elements || node.Item.Element is not { } element || !elements.TryGetValue(element, out var nodes) || nodes.Count < 2 || builtOutOfOrder is { } recorded && recorded.Contains(element))
            return;
        var evaluating = Listener;
        var arrival = node.Item.Arrival;
        for (var i = 0; i < nodes.Count; ++i)
            if (nodes[i].Item.Arrival > arrival && evaluating.IsObservedApart(nodes[i]))
            {
                (builtOutOfOrder ??= new(ReferenceEqualityComparer.Instance)).Add(element);
                return;
            }
    }

    /// <summary>
    /// Takes, ahead of a place observed apart whose element was recorded as having its observations built out of the order its occurrences arrived in, what the observation of each earlier-arrived occurrence observed apart evaluates to, in the order they arrived, having each observation announce it first, so that its own announcement afterwards announces nothing, with the lock held
    /// </summary>
    void TakeEarlierObservedApartWithAccess(PrefixWeightedSequenceNode<Place> node)
    {
        if (builtOutOfOrder is not { } recorded || node.Item.Element is not { } element || !recorded.Contains(element) || listenedTo is not { } elements || !elements.TryGetValue(element, out var nodes))
            return;
        var evaluating = Listener;
        var arrival = node.Item.Arrival;
        List<PrefixWeightedSequenceNode<Place>>? earlier = null;
        for (var i = 0; i < nodes.Count; ++i)
            if (nodes[i].Item.Arrival < arrival && IsPlacedWithAccess(nodes[i]) && evaluating.IsObservedApart(nodes[i]))
                (earlier ??= []).Add(nodes[i]);
        if (earlier is null)
            return;
        earlier.Sort(static (x, y) => x.Item.Arrival.CompareTo(y.Item.Arrival));
        foreach (var occurrence in earlier)
        {
            var result = evaluating.Announced(evaluating.Begin(occurrence).Apart!, out var fault);
            TakeFaultWithAccess(occurrence, fault);
            FlipMembershipWithAccess(occurrence, fault is null && result);
        }
    }

    /// <summary>
    /// Holds every later-arrived occurrence of an element whose unit has just built an observation and is placed and not observed apart, and evaluates each beside apart with no lock, by the calling thread, which holds it, so that all are listened to as the unit is committed and none is taken directly ahead of it, each being let go once listened to; an occurrence another thread holds is asked for, and is evaluated beside apart when its holder next begins it; what evaluating one throws is kept, and that one is let go
    /// </summary>
    List<LaterOccurrence>? EvaluateLaterOccurrencesBesideApart(PrefixWeightedSequenceNode<Place> node, ref ExceptionDispatchInfo? thrown)
    {
        var evaluating = Listener;
        List<LaterOccurrence>? laters = null;
        using (ObservedLock.Enter(access, this, LockKind.Access))
        {
            if (released || listenedTo is not { } elements || node.Item.Element is not { } element || !elements.TryGetValue(element, out var nodes) || nodes.Count < 2)
                return null;
            var arrival = node.Item.Arrival;
            for (var i = 0; i < nodes.Count; ++i)
            {
                var occurrence = nodes[i];
                if (occurrence.Item.Arrival > arrival && IsPlacedWithAccess(occurrence) && !evaluating.IsObservedApart(occurrence) && evaluating.Hold(ref ClaimOf(occurrence), 0, occurrence))
                    (laters ??= []).Add(new(occurrence, occurrence.Weight, faults is { } known && known.ContainsKey(occurrence)));
            }
        }
        if (laters is null)
            return null;
        foreach (var later in laters)
        {
            var taking = evaluating.TakingForRun(false, false);
            later.Change.BesideApart = true;
            try
            {
                later.Evaluated = evaluating.EvaluateChange(later.Node.Item.Element, later.Node, taking, ref later.Change, out later.Fault);
                later.Asked = taking.AskedByItself;
            }
            catch (Exception ex)
            {
                thrown ??= ExceptionDispatchInfo.Capture(ex);
                later.Retake = true;
                try
                {
                    ElementListener<TElement, bool>.Discard(ref later.Change);
                }
                catch (Exception discarding)
                {
                    thrown ??= ExceptionDispatchInfo.Capture(discarding);
                }
            }
            finally
            {
                evaluating.GiveBackTaking(taking);
            }
        }
        return laters;
    }

    /// <summary>
    /// Records, where the listener takes changes at once, what taking a change at once must know of a place which has arrived, once its membership and fault are recorded and not before, so that a change on another thread finds the place only once there is nothing left to record of its arrival: the place's fault in its word, and the place itself where it is the lone occurrence of its element and is not observed apart
    /// </summary>
    void KeepArrivedWithAccess(PrefixWeightedSequenceNode<Place> node, Exception? fault, bool isLone)
    {
        var evaluating = Listener;
        if (fault is not null && evaluating.KeepsFaultsInWord)
            Interlocked.Or(ref ClaimOf(node), faultHeld);
        if (!evaluating.TakesAtOnce)
            return;
        if (isLone && evaluating.Begin(node).Apart is null)
            KeepLoneWithAccess(node.Item.Element!, node);
    }

    /// <summary>
    /// Keeps the lone occurrence of an element where a change of the element finds it with no lock held
    /// </summary>
    void KeepLoneWithAccess(object element, PrefixWeightedSequenceNode<Place> lone)
    {
        if (released)
            return;
        var table = loneNodes;
        if (table is null || table.IsFull)
            Volatile.Write(ref loneNodes, table = table is null ? ReferenceTable.WithRoomFor(loneRoom) : table.Regrown());
        table.Keep(element, lone);
    }

    bool IElementListenerOwner.TakenAtOnce(object element, long wanted)
    {
        if (Volatile.Read(ref loneNodes) is not { } table || table.Find(element) is not PrefixWeightedSequenceNode<Place> node || !ReferenceEquals(node.Item.Element, element))
            return false;
        var evaluating = Listener;
        ref var word = ref ClaimOf(node);
        var kept = Volatile.Read(ref word);
        if (!evaluating.HoldsOnlyMarks(kept, wanted, out var heeded))
            return false;
        if (!heeded)
        {
            Interlocked.MemoryBarrier();
            return Volatile.Read(ref word) == kept;
        }
        var inside = ElementInside.OfThread;
        if (inside.Unit is not null || !evaluating.ClaimWithMarks(ref word, kept))
            return false;
        inside.Unit = node;
        var weight = node.Weight;
        var evaluated = evaluating.EvaluateInside(inside, ref word, node.Item.Element, out var fault, out var entered);
        inside.Unit = null;
        if (fault is null && !inside.Asked && (evaluated ? 1 : 0) == weight && evaluating.EndsWithMarks(ref word, kept, entered))
            return true;
        TakeClaimedChange(node, evaluating.TakingForHeld(inside), true, new() { Reached = entered }, weight, false, true, evaluated, fault);
        return true;
    }

    bool IElementListenerOwner.TakenAtOnce(object element)
    {
        if (Volatile.Read(ref loneNodes) is not { } table || table.Find(element) is not PrefixWeightedSequenceNode<Place> node || !ReferenceEquals(node.Item.Element, element))
            return false;
        var evaluating = Listener;
        ref var word = ref ClaimOf(node);
        if (!evaluating.ClaimByThread(ref word, out var held))
            return false;
        var evaluated = evaluating.EvaluateHeldByThread(ref word, node.Item.Element, out var fault);
        if (fault is null && (evaluated ? 1 : 0) == node.Weight && Interlocked.CompareExchange(ref word, 0, held) == held)
            return true;
        TakeClaimedChange(node, evaluating.HoldOrdinarily(ref word), false, default, 0, false, true, evaluated, fault);
        return true;
    }

    /// <summary>
    /// Takes what the observation of a place observed apart now evaluates to, as the observation announces it, under one hold of the lock and with no claim, as a filter which observes each element takes what its observation announces: the observation has evaluated already, so nothing is evaluated under the lock, and each taking reads the observation as it stands under the lock, so a later reading is never undone by an earlier one
    /// </summary>
    void IElementListenerOwner.UnitChanged(object unit)
    {
        var node = (PrefixWeightedSequenceNode<Place>)unit;
        using var notificationDeferral = DeferNotificationsUntilMutationCompletes();
        using (ObservedLock.Enter(access, this, LockKind.Access))
        {
            if (released || !IsPlacedWithAccess(node) || Listener.Begin(node).Apart is not { } observation)
                return;
            TakeEarlierObservedApartWithAccess(node);
            var (fault, result) = observation.Evaluation;
            TakeFaultWithAccess(node, fault);
            FlipMembershipWithAccess(node, fault is null && result);
        }
    }

    /// <summary>
    /// Takes the fault the predicate threw for the element of a place, or its having thrown none, leaving a fault of the type and message of the one it had as it was; the operation fault counts faults per occurrence, so one entry for the element is taken out for the place's old fault and one put in for its new fault, leaving the entries of the element's other occurrences, and where comparing elements throws, the entry wrapping the place's old fault is taken out instead and what was thrown is kept until the change ends
    /// </summary>
    void TakeFaultWithAccess(PrefixWeightedSequenceNode<Place> node, Exception? newFault)
    {
        Exception? oldFault = null;
        faults?.TryGetValue(node, out oldFault);
        if (oldFault is null ? newFault is null : newFault is not null && oldFault.GetType() == newFault.GetType() && oldFault.Message == newFault.Message)
            return;
        var faultList = new FaultList(OwnOperationFault);
        if (oldFault is not null)
            try
            {
                faultList.RemoveElementOccurrence(node.Item.Element, elementComparer);
            }
            catch (Exception ex)
            {
                faultList.RemoveElementOccurrenceByReference(node.Item.Element, oldFault);
                KeepWhileMutating(ExceptionDispatchInfo.Capture(ex));
            }
        if (newFault is not null)
            faultList.Add(new EvaluationFaultException(node.Item.Element, newFault));
        var newOperationFault = faultList.Fault;
        if (newFault is null)
        {
            faults!.Remove(node);
            if (Listener.KeepsFaultsInWord)
                Interlocked.And(ref ClaimOf(node), ~faultHeld);
        }
        else
        {
            (faults ??= [])[node] = newFault;
            if (Listener.KeepsFaultsInWord)
                Interlocked.Or(ref ClaimOf(node), faultHeld);
        }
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
        using (ObservedLock.Enter(access, this, LockKind.Access))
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
        if (evaluating.TakesAtOnce)
            loneRoom = Math.Max(loneRoom, source.Count);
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
        using (ObservedLock.Enter(access, this, LockKind.Access))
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
        Interlocked.Or(ref ClaimOf(node), left);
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
                if (nodes.Count == 1 && evaluating.TakesAtOnce && !evaluating.ArrivesWithinArrival)
                {
                    var lone = nodes[0];
                    Interlocked.And(ref ClaimOf(lone), ~oneOfSeveral);
                    if (evaluating.Begin(lone).Apart is null)
                        KeepLoneWithAccess(element!, lone);
                }
                else if (nodes.Count == 0)
                {
                    elements.Remove(element!);
                    loneNodes?.Remove(element!);
                    builtOutOfOrder?.Remove(element!);
                    if (unheard is not { } refused || !refused.Remove(element!))
                        try
                        {
                            evaluating.StopListening(element);
                        }
                        catch (Exception ex)
                        {
                            (stillHeard ??= new()).AddOrUpdate(element!, element!);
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
    /// Makes the table of lone occurrences anew, once a change of the source which emptied the query has been taken, where the query kept any before it and none was kept since, so that elements arriving one by one after it find the room a dictionary emptied keeps
    /// </summary>
    void KeepRoomForLoneWithAccess()
    {
        if (loneNodes is null && !released)
            Volatile.Write(ref loneNodes, ReferenceTable.WithRoomFor(loneRoom));
    }

    /// <summary>
    /// Stops listening to every element and lets go of what each occurrence is observed apart by; one whose letting go throws does not keep the others from being let go of, and the first exception is kept in the place specified for the caller to throw once it has finished. The table of lone occurrences is let go of, the number it kept being remembered as the room to make it with anew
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
                        (stillHeard ??= new()).AddOrUpdate(element, element);
                        thrown ??= ExceptionDispatchInfo.Capture(ex);
                    }
            elements.Clear();
        }
        loneRoom = loneNodes?.Count ?? 0;
        Volatile.Write(ref loneNodes, null);
        unheard?.Clear();
        builtOutOfOrder?.Clear();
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
            using (ObservedLock.Enter(access, this, LockKind.Access))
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
            using (ObservedLock.Enter(access, this, LockKind.Access))
            {
                if (released)
                    return;
                if (followingSourceChange)
                {
                    (pendingSourceChanges ??= new()).Enqueue(e);
                    return;
                }
                Listener.BeginArrival();
                try
                {
                    TakeSourceChangesWithAccess(e);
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

    /// <summary>
    /// Takes a change of the source and then each change the source announced while it was being taken, each against what the query holds once the one before it has been taken, with the lock held; what taking one throws is thrown once all have been taken, the first
    /// </summary>
    void TakeSourceChangesWithAccess(NotifyCollectionChangedEventArgs e)
    {
        followingSourceChange = true;
        ExceptionDispatchInfo? thrown = null;
        var next = e;
        while (true)
        {
            try
            {
                TakeSourceChangeWithAccess(next);
            }
            catch (Exception ex)
            {
                thrown ??= ExceptionDispatchInfo.Capture(ex);
            }
            if (pendingSourceChanges is not { Count: > 0 } pending)
                break;
            next = pending.Dequeue();
        }
        followingSourceChange = false;
        thrown?.Throw();
    }

    void TakeSourceChangeWithAccess(NotifyCollectionChangedEventArgs e)
    {
        using var notificationDeferral = DeferNotificationsUntilMutationCompletes();
        using (ObservedLock.Enter(access, this, LockKind.Access))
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
                    if (loneRoom > 0)
                        KeepRoomForLoneWithAccess();
                    EmptyMembershipsWithAccess();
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
                        if (removedNodes is not null)
                            for (var i = 0; i < removedNodes.Length; ++i)
                                Interlocked.Or(ref ClaimOf(removedNodes[i]), left);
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
                        if (EvaluatePlacedWithAccess(node, out var fault, out var isLone))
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
                        KeepArrivedWithAccess(node, fault, isLone);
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
                    var keptLone = loneRoom > 0;
                    EmptyMembershipsWithAccess();
                    enumerationSnapshot = null;
                    enumerationSnapshotShared = false;
                    pendingSourceChanges?.Clear();
                    ObserveSourceWithAccess(ref faultList, ref newCount);
                    if (keptLone)
                        KeepRoomForLoneWithAccess();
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
        using (ObservedLock.Enter(access, this, LockKind.Access))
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
