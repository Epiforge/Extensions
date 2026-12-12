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
    /// What the query keeps of one occurrence of an element: what the selector last yielded for it, when it was first evaluated, its place while it has one, and the word by which a thread claims it to evaluate for a change, which is only ever changed by exchange; the two lowest bits are the listener's claim, those above them the listener's marks of the operands the occurrence's last evaluation entered, and the sixtieth to sixty-second the query's own, each changed leaving every other bit as it is found
    /// </summary>
    sealed class Projection(TElement element)
    {
        internal long Arrival;
        internal long Claim;
        internal TResult CommittedResult = default!;
        internal readonly TElement Element = element;
        internal PrefixWeightedSequenceNode<Projection>? Node;
    }

    /// <summary>
    /// What a thread holds while it takes a change which moves several occurrences at once, a change of what the selector shares or of an element occurring more than once: the occurrences in the order they are taken, what is noted of each, and the evaluations to be committed in their turn
    /// </summary>
    sealed class Take(ObservableCollectionElementSelectQuery<TElement, TResult> query)
    {
        internal ElementListener<TElement, TResult>.Change[] Changes = [];
        /// <summary>
        /// What comparing each evaluation noted with the result its occurrence has threw, kept to be thrown as the evaluation is committed
        /// </summary>
        internal ExceptionDispatchInfo?[] ComparingThrew = [];
        internal bool Committing;
        /// <summary>
        /// Where among the occurrences taken stands the one the first phase is evaluating, so that a change its evaluation makes of the same occurrence is taken as one asked for by the evaluation itself
        /// </summary>
        internal int Evaluating = -1;
        internal Exception?[] Faults = [];
        Dictionary<object, int>? indices;
        internal long[] Order = [];
        internal Take? Outer;
        internal int[] Pending = [];
        internal int PendingCount;
        internal readonly ObservableCollectionElementSelectQuery<TElement, TResult> Query = query;
        /// <summary>
        /// The elements heard again while the change was taken, whose occurrences are evaluated again once it has ended, so that each is evaluated beside apart where any other occurrence of its element is observed apart, which the change's own turns do not ask
        /// </summary>
        internal List<object>? Reheard;
        /// <summary>
        /// Where among the occurrences taken stand those the calling thread is evaluating again for changes it made meanwhile, innermost last, so that a change any of those evaluations makes of an occurrence one of them is evaluating is taken as one asked for by that evaluation itself, never as a change to evaluate the occurrence again within it
        /// </summary>
        int[] reevaluating = new int[4];
        int reevaluatingDepth;
        internal TResult[] Results = [];
        internal ExceptionDispatchInfo? Thrown;
        internal int UnitCount;
        internal Projection[] Units = [];

        /// <summary>
        /// Finds where among the occurrences taken an occurrence stands, where it is one of them
        /// </summary>
        internal bool IndexOf(Projection projection, out int index)
        {
            if (indices is null)
            {
                indices = new(UnitCount, ReferenceEqualityComparer.Instance);
                for (var i = 0; i < UnitCount; ++i)
                    indices[Units[i]] = i;
            }
            return indices.TryGetValue(projection, out index);
        }

        /// <summary>
        /// Determines whether the calling thread is evaluating an occurrence taken again, at any depth
        /// </summary>
        internal bool IsReevaluating(int index)
        {
            for (var i = 0; i < reevaluatingDepth; ++i)
                if (reevaluating[i] == index)
                    return true;
            return false;
        }

        /// <summary>
        /// Notes that the calling thread begins evaluating an occurrence taken again, within any it is evaluating again already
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
        /// Notes an occurrence's evaluation as one to be committed in its turn, the occurrence joining those still to be committed where it had not, with whether the evaluation was found not to be the result the occurrence has, and what comparing them threw
        /// </summary>
        internal void Join(int index, long held, in ElementListener<TElement, TResult>.Change change, TResult result, Exception? fault, bool again, bool asked = false, bool unsettled = false, bool unequal = false, ExceptionDispatchInfo? comparingThrew = null)
        {
            if ((Order[index] & pending) == 0)
                Pending[PendingCount++] = index;
            Changes[index] = change;
            Faults[index] = fault;
            Results[index] = result;
            ComparingThrew[index] = comparingThrew;
            Order[index] = held & (heldInRun | faultedInRun) | pending | (unequal ? unequalPending : 0) | (again ? evaluatePending : 0) | (asked ? askedPending : 0) | (unsettled ? unsettledPending : 0);
        }

        /// <summary>
        /// Begins a change which moves the occurrences specified, in the order they are taken, renting what it notes of each and starting with nothing noted
        /// </summary>
        internal void Begin(Projection[] units, long[] order, int unitCount, Take? outer)
        {
            PendingCount = 0;
            Units = units;
            Order = order;
            UnitCount = unitCount;
            Outer = outer;
            Changes = ArrayPool<ElementListener<TElement, TResult>.Change>.Shared.Rent(unitCount);
            ComparingThrew = ArrayPool<ExceptionDispatchInfo?>.Shared.Rent(unitCount);
            Faults = ArrayPool<Exception?>.Shared.Rent(unitCount);
            Pending = ArrayPool<int>.Shared.Rent(unitCount);
            Results = ArrayPool<TResult>.Shared.Rent(unitCount);
            Committing = false;
            Evaluating = -1;
            reevaluatingDepth = 0;
        }

        /// <summary>
        /// Ends a change which moves several occurrences, giving back what it rented as it stands, what it notes of each occurrence being written only as the occurrence joins those to be committed and let go of by then, and letting go of everything it refers to, so that the next change begun with it starts from nothing and nothing is kept alive by it meanwhile
        /// </summary>
        internal void Return()
        {
            ArrayPool<ElementListener<TElement, TResult>.Change>.Shared.Return(Changes);
            ArrayPool<ExceptionDispatchInfo?>.Shared.Return(ComparingThrew);
            ArrayPool<Exception?>.Shared.Return(Faults);
            ArrayPool<int>.Shared.Return(Pending);
            ArrayPool<TResult>.Shared.Return(Results);
            Changes = [];
            ComparingThrew = [];
            Faults = [];
            Pending = [];
            Results = [];
            indices = null;
            Order = [];
            Outer = null;
            Thrown = null;
            Units = [];
        }
    }

    /// <summary>
    /// The change which moves several occurrences the calling thread is taking for this kind of query, the one it took up before reached through <see cref="Take.Outer"/>
    /// </summary>
    [ThreadStatic]
    static Take? currentTake;

    internal ObservableCollectionElementSelectQuery(CollectionObserver collectionObserver, ObservableCollectionQuery<TElement> source, Expression<Func<TElement, TResult>> selector, DirectEvaluator<TElement, TResult> evaluator) :
        base(collectionObserver)
    {
        this.source = source;
        Selector = selector;
        listener = new(collectionObserver, collectionObserver.Engine, selector, evaluator, this) { OwnerHoldsByThread = true };
        canReachBeyond = ReachesBeyond(evaluator);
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

    /// <summary>
    /// What a change which moves several occurrences notes of an occurrence: that the occurrence has a fault, that the change holds the occurrence, and that the occurrence is to be taken by itself
    /// </summary>
    const long faultedInRun = 2;
    const long heldInRun = 4;
    /// <summary>
    /// What the listener asks of every occurrence for a change of a member the selector reads outside every operand not always evaluated, or of an unnamed member, which every occurrence heeds
    /// </summary>
    const long heededAlways = -1;
    const long takenSingly = 8;
    /// <summary>
    /// What a change which moves several occurrences notes of an occurrence to be committed or taken by itself in its turn, that the evaluation noted was found not to be the result the occurrence has, that the occurrence is to be evaluated again as it is committed, another change of it having been asked for, its evaluation having asked for another or thrown, or nothing having been noted of it, that its evaluation asked for another from within itself, which counts toward the limit of rounds asked for so, and that what is noted is not the evaluation the occurrence settled on, its evaluation having asked for another or thrown
    /// </summary>
    const long pending = 16;
    const long unequalPending = 32;
    const long evaluatePending = 64;
    const long askedPending = 128;
    const long unsettledPending = 256;
    /// <summary>
    /// The most occurrences a change which moves several holds at once
    /// </summary>
    const int runLength = 32;
    /// <summary>
    /// The bit of a projection's claim word which is set, with the lock held, while the projection holds a fault, where the listener takes changes at once, so that taking a change at once, which reads no fault, never claims such a projection
    /// </summary>
    const long faultHeld = 1L << 60;
    /// <summary>
    /// The bit of a projection's claim word which is set, with the lock held, as the projection leaves the positions, so that a change taken at once of a projection found before it left cannot claim it, or fails to let it go and goes the ordinary way, and a change of its element is then taken for whatever occurrences the element has
    /// </summary>
    const long left = 1L << 62;
    const int maximumEnumerationSnapshotPatches = 128;
    /// <summary>
    /// The bit of a projection's claim word which is set, with the lock held, on the lone projection of an element as another occurrence of it arrives and before that one is evaluated, where the listener takes changes at once; a change taken at once claims the lone projection alone, so one which claimed first then fails to let go and goes the ordinary way, and one which comes after cannot claim, while the arrival evaluates the other occurrence after a change the first made; it is cleared as the element becomes lone again
    /// </summary>
    const long oneOfSeveral = 1L << 61;
    /// <summary>
    /// How many observations are placed into the positions at once, which keeps every array made to place them under the size the runtime puts on the large object heap
    /// </summary>
    const int placementChunk = 2048;

    readonly object access = new();
    /// <summary>
    /// Whether the selector can reach something which is neither of its element nor shared, so that an evaluation for a change may come to be observed apart, in which case the occurrences of an element are taken one by one, as an earlier one which comes to be observed apart has its later ones evaluated beside it
    /// </summary>
    readonly bool canReachBeyond;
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
    /// <summary>
    /// The elements a projection of which came to be observed apart while a later-arrived projection of it already was, so that their observations were not built in the order the projections arrived, made with the first of them
    /// </summary>
    HashSet<object>? builtOutOfOrder;
    readonly ElementListener<TElement, TResult> listener;
    /// <summary>
    /// The lone projection of each element which has one occurrence, is placed and is not observed apart, where the listener takes changes at once, found with no lock held by a change taken at once
    /// </summary>
    ReferenceTable? loneProjections;
    /// <summary>
    /// How many elements the table of lone projections is to have room for when it is made: as many as it kept when the query was last emptied, or as the source held as the query last observed it whole, whichever is more
    /// </summary>
    int loneRoom;
    /// <summary>
    /// Whether this query is taking a change of its source, during which a change the source announces, as where a getter read for an arriving element changes the source, waits until this one has been taken
    /// </summary>
    bool followingSourceChange;
    /// <summary>
    /// The changes the source announced while this query was taking another, in the order they were announced, made with the first of them
    /// </summary>
    Queue<NotifyCollectionChangedEventArgs>? pendingSourceChanges;
    readonly PrefixWeightedSequence<Projection> positions = new();
    /// <summary>
    /// The elements which have left the query but which threw as it stopped listening to them, so that a change they announce still reaches it and is not taken for one announced by another sender, held weakly so that the query keeps none of them alive
    /// </summary>
    ConditionalWeakTable<object, object>? stillHeard;
    bool released;
    /// <summary>
    /// Whether the query has warned that an object which is not one of its elements announced a change to it, which it does once
    /// </summary>
    int warnedOfAnotherSender;
    /// <summary>
    /// What a change which moves several occurrences holds while it is taken, kept for the next once one has ended, taken and given back by exchange; a change begun while another holds it is given one of its own
    /// </summary>
    Take? spareTake;
    readonly EqualityComparer<TResult> resultComparer = EqualityComparer<TResult>.Default;
    internal readonly Expression<Func<TElement, TResult>> Selector;
    readonly ObservableCollectionQuery<TElement> source;
    ObservableQuerySubscription? sourceSubscription;

    public override TResult this[int index]
    {
        get
        {
            using (ObservedLock.Enter(access, this, LockKind.Access))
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
            using (ObservedLock.Enter(access, this, LockKind.Access))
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
                using (ObservedLock.Enter(access, this, LockKind.Access))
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
        using (ObservedLock.Enter(access, this, LockKind.Access))
        {
            var snapshot = UseEnumerationSnapshotWithAccess();
            enumerationSnapshotShared = true;
            Interlocked.Increment(ref liveEnumerations);
            return new SnapshotEnumerator(this, snapshot);
        }
    }

    static bool ReachesBeyond(DirectEvaluator evaluator)
    {
        if (evaluator.LinkCount != 0)
            return true;
        var sites = evaluator.Sites!;
        for (var i = 0; i < sites.Length; ++i)
            if (!sites[i].IsOfArgumentAlone)
                return true;
        return false;
    }

    void InvalidateEnumerationSnapshotWithAccess()
    {
        enumerationSnapshot = null;
        enumerationSnapshotShared = false;
    }

    bool IElementListenerOwner.ElementChanged(object element, long wanted) =>
        ElementChanged(element, wanted, false);

    /// <summary>
    /// Evaluates every projection of an element heard again, each beside apart where any other projection of the element is observed apart, so that the element is left with every projection apart rather than with a direct one beside them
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
        Projection? only = null;
        Projection[]? several = null;
        long[]? arrivals = null;
        var isInOrder = true;
        var oneByOne = canReachBeyond;
        var heeding = 0;
        var begun = default(ElementListener<TElement, TResult>.Change);
        var committedResult = default(TResult)!;
        var faulted = false;
        var heldByThread = false;
        ElementListener<TElement, TResult>.Taking? taking = null;
        using (ObservedLock.Enter(access, this, LockKind.Access))
        {
            if (released)
                return true;
            if (followed is not { } elements || !elements.TryGetValue(element, out var nodes))
                return stillHeard is { } heard && heard.TryGetValue(element, out _);
            if (nodes.Count == 1)
            {
                if (!listener.Heeds(nodes[0].Item, ref nodes[0].Item.Claim, wanted))
                    return true;
                only = nodes[0].Item;
                if (only.Node is null)
                    return true;
                begun = listener.Begin(only);
                if (begun.Apart is not null)
                    return true;
                committedResult = only.CommittedResult;
                faulted = faults is { } known && known.ContainsKey(only);
                if (!faulted && listener.ClaimByThreadWithAccess(ref only.Claim, begun))
                    heldByThread = true;
                else if (!listener.ClaimWithAccess(ref only.Claim, 0, only, out taking))
                    return true;
            }
            else
            {
                several = ArrayPool<Projection>.Shared.Rent(nodes.Count);
                arrivals = ArrayPool<long>.Shared.Rent(nodes.Count);
                var last = long.MinValue;
                for (var i = 0; i < nodes.Count; ++i)
                    if (listener.IsObservedApart(nodes[i].Item))
                        oneByOne = true;
                    else if (listener.Heeds(nodes[i].Item, ref nodes[i].Item.Claim, wanted))
                    {
                        var arrival = nodes[i].Item.Arrival;
                        if (arrival < last)
                            isInOrder = false;
                        last = arrival;
                        several[heeding] = nodes[i].Item;
                        arrivals[heeding++] = arrival;
                    }
            }
        }
        if (heldByThread)
        {
            var result = listener.EvaluateHeldByThread(ref only!.Claim, only.Element, out var fault);
            bool? equal = null;
            ExceptionDispatchInfo? comparingThrew = null;
            if (fault is null)
                equal = IsCommittedResult(committedResult, result, out comparingThrew);
            if (equal == true && listener.RelinquishHeldByThread(ref only.Claim))
                return true;
            TakeClaimedChange(only, listener.HoldOrdinarily(ref only.Claim), true, begun, committedResult, false, true, result, fault, equal, comparingThrew);
        }
        else if (only is not null)
            TakeClaimedChange(only, taking!, true, begun, committedResult, faulted);
        else if (heeding > 1 && !oneByOne)
            TakeTogether(several!, arrivals!, heeding, isInOrder);
        else
        {
            ExceptionDispatchInfo? thrown = null;
            try
            {
                for (var i = 0; i < heeding; ++i)
                    try
                    {
                        TakeChange(several![i], reheard);
                    }
                    catch (Exception ex)
                    {
                        thrown ??= ExceptionDispatchInfo.Capture(ex);
                    }
            }
            finally
            {
                Array.Clear(several!, 0, heeding);
                ArrayPool<Projection>.Shared.Return(several!);
                ArrayPool<long>.Shared.Return(arrivals!);
            }
            thrown?.Throw();
        }
        return true;
    }

    void IElementListenerOwner.ChangedByAnotherSender(object sender)
    {
        if (Interlocked.Exchange(ref warnedOfAnotherSender, 1) == 0)
            collectionObserver.WarnElementChangeAnnouncedByAnotherSender(ToString(), sender.GetType());
        ((IElementListenerOwner)this).SharedChanged();
    }

    /// <summary>
    /// Evaluates the selector for every occurrence of every element, once the propagation of a change to what the selector shares has ended, in the order it was first evaluated for them, which is the order an observation of each would announce in, as <see cref="TakeTogether"/> describes
    /// </summary>
    void IElementListenerOwner.SharedChanged()
    {
        Projection[] units;
        long[] order;
        int unitCount;
        var isInOrder = true;
        using (ObservedLock.Enter(access, this, LockKind.Access))
        {
            if (released || positions.Count == 0)
                return;
            unitCount = positions.Count;
            units = ArrayPool<Projection>.Shared.Rent(unitCount);
            order = ArrayPool<long>.Shared.Rent(unitCount);
            var i = 0;
            var last = long.MinValue;
            for (var node = positions.FirstNode; node is not null; node = positions.Next(node))
            {
                var arrival = node.Item.Arrival;
                if (arrival < last)
                    isInOrder = false;
                last = arrival;
                units[i] = node.Item;
                order[i++] = arrival;
            }
        }
        TakeTogether(units, order, unitCount, isInOrder);
    }

    /// <summary>
    /// Takes a change which moves the occurrences specified, rented with the order they arrived in, which it sorts by where they are not in it and gives back as it ends, as a projection observing each element announces: first every occurrence is evaluated once, held a stretch at a time under one hold of the lock, one whose result and fault the evaluation leaves as they were with nothing to record or asked for being let go and every other joining those to be committed with its evaluation; then each is committed in the order it joined, or evaluated again where another change of it was asked for meanwhile or its evaluation threw, occurrences observed apart being taken by themselves in their turn. What the first phase evaluates with is given back before the first commit, so that no handler runs while the change holds a share of what the selector shares. A change the same thread makes of an occurrence meanwhile is taken by <see cref="TakeWithinTake"/>, and an element heard again meanwhile is evaluated again once the change has ended, each occurrence beside apart where any other occurrence of the element is observed apart
    /// </summary>
    void TakeTogether(Projection[] units, long[] order, int unitCount, bool isInOrder)
    {
        ElementListener<TElement, TResult>.Taking? taking = null;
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
            taking = listener.BeginRun();
            for (int start = 0, end; start < unitCount; start = end)
            {
                end = Math.Min(start + runLength, unitCount);
                using (ObservedLock.Enter(access, this, LockKind.Access))
                    for (var i = start; i < end; ++i)
                    {
                        var projection = units[i];
                        if ((order[i] & pending) != 0 || released || projection.Node is null)
                            continue;
                        if (listener.IsObservedApart(projection))
                            order[i] = takenSingly;
                        else if (listener.Hold(ref projection.Claim, 0, projection))
                            order[i] = heldInRun | (faults is { } known && known.ContainsKey(projection) ? faultedInRun : 0);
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
            listener.EndRun(taking);
            taking = null;
            take.Committing = true;
            for (var p = 0; p < take.PendingCount; ++p)
            {
                var i = take.Pending[p];
                var held = order[i];
                if ((held & pending) == 0)
                    continue;
                if (Volatile.Read(ref released))
                    break;
                order[i] = 0;
                var projection = units[i];
                var change = take.Changes[i];
                take.Changes[i] = default;
                var fault = take.Faults[i];
                take.Faults[i] = null;
                var result = take.Results[i];
                take.Results[i] = default!;
                var comparingThrew = take.ComparingThrew[i];
                take.ComparingThrew[i] = null;
                try
                {
                    if ((held & takenSingly) != 0)
                        TakeChange(projection);
                    else
                        CommitPending(projection, held, change, result, fault, comparingThrew, take);
                }
                catch (Exception ex)
                {
                    take.Thrown ??= ExceptionDispatchInfo.Capture(ex);
                }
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
                for (var i = 0; i < unitCount; ++i)
                    if ((order[i] & heldInRun) != 0)
                        ElementListener<TElement, TResult>.AbandonHeld(ref units[i].Claim);
                if (taking is not null)
                    listener.EndRun(taking);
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
                    take.Results[i] = default!;
                    take.ComparingThrew[i] = null;
                    var change = take.Changes[i];
                    take.Changes[i] = default;
                    try
                    {
                        ElementListener<TElement, TResult>.Discard(ref change);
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
            ArrayPool<Projection>.Shared.Return(units);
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
    /// Evaluates an occurrence a change which moves several holds by itself, once, with the one state of the change: an occurrence whose result and fault the evaluation leaves as they were with nothing to record or asked for is let go, and any other joins those to be committed with its evaluation and with whether it was found not to be the result the occurrence has; one which has left is let go unevaluated
    /// </summary>
    void EvaluateHeldInRun(Take take, int i, ElementListener<TElement, TResult>.Taking taking)
    {
        var order = take.Order;
        var held = order[i];
        if ((held & heldInRun) == 0 || (held & pending) != 0)
            return;
        var projection = take.Units[i];
        if (Volatile.Read(ref released) || projection.Node is null)
        {
            order[i] = 0;
            listener.Abandon(ref projection.Claim, 0, taking);
            return;
        }
        var change = default(ElementListener<TElement, TResult>.Change);
        taking.AskedByItself = false;
        taking.RoundsAskedByItself = 0;
        try
        {
            take.Evaluating = i;
            TResult result;
            Exception? newFault;
            try
            {
                result = listener.EvaluateChange(projection.Element, projection, taking, ref change, out newFault);
            }
            finally
            {
                take.Evaluating = -1;
            }
            var asked = taking.AskedByItself;
            var again = asked;
            var unequal = false;
            ExceptionDispatchInfo? comparingThrew = null;
            if (!asked && newFault is null && (held & faultedInRun) == 0 && listener.EndsAtOnce(change, ref projection.Claim))
            {
                if (IsCommittedResult(projection.CommittedResult, result, out comparingThrew))
                {
                    if (!listener.Relinquish(ref projection.Claim, 0, taking))
                    {
                        order[i] = 0;
                        return;
                    }
                    again = true;
                }
                else
                    unequal = true;
            }
            take.Join(i, held, change, result, newFault, again, asked, asked, unequal, comparingThrew);
            change = default;
        }
        catch (Exception ex)
        {
            take.Thrown ??= ExceptionDispatchInfo.Capture(ex);
            take.Join(i, held, default, default!, null, true, false, true);
        }
        finally
        {
            taking.AskedByItself = false;
            taking.RoundsAskedByItself = 0;
        }
        DiscardKeeping(ref change, take);
    }

    /// <summary>
    /// Commits an occurrence a change which moves several holds, in its turn, with the evaluation noted for it, not comparing its result again where it was found not to be the one the occurrence has, or evaluating it again where that is noted or another change of it has been asked for meanwhile
    /// </summary>
    void CommitPending(Projection projection, long held, ElementListener<TElement, TResult>.Change change, TResult result, Exception? fault, ExceptionDispatchInfo? comparingThrew, Take take)
    {
        if ((held & evaluatePending) != 0 || ElementListener<TElement, TResult>.IsRequested(ref projection.Claim))
        {
            try
            {
                ElementListener<TElement, TResult>.Discard(ref change);
            }
            catch (Exception ex)
            {
                take.Thrown ??= ExceptionDispatchInfo.Capture(ex);
            }
            ElementListener<TElement, TResult>.TakeRequest(ref projection.Claim);
            TakeClaimedChange(projection, listener.TakingForRun((held & askedPending) != 0, false), false, default, default!, false);
        }
        else
            TakeClaimedChange(projection, listener.TakingForRun((held & askedPending) != 0, true), true, change, projection.CommittedResult, (held & faultedInRun) != 0, true, result, fault, (held & unequalPending) != 0 && change.Apart is null ? false : null, comparingThrew);
    }

    /// <summary>
    /// Takes a change the calling thread makes of an element while it takes a change which moves several occurrences, for each of its occurrences but those observed apart, whose observations take it, and but those whose selector does not read the member changed, what an occurrence still to be committed reads being what its noted evaluation read, as a projection observing each element takes it, yielding whether it did: before any occurrence is committed, one still to be committed is evaluated again and keeps its turn, and any other the change moves joins those still to be committed; once occurrences are being committed, one still to be committed is evaluated again and keeps its turn where that yields what is noted for it, and is committed at once where it does not; anything else is left to be taken as any change is, and an element none of whose occurrences the change took is left whole
    /// </summary>
    bool TakeWithinTake(Take take, object element, long wanted)
    {
        Projection?[] occurrences;
        using (ObservedLock.Enter(access, this, LockKind.Access))
        {
            if (released || followed is not { } elements || !elements.TryGetValue(element, out var nodes) || nodes.Count == 0)
                return false;
            occurrences = new Projection?[nodes.Count];
            var anyTaken = false;
            for (var i = 0; i < occurrences.Length; ++i)
                if (nodes.Count == 1 || !listener.IsObservedApart(nodes[i].Item))
                {
                    anyTaken |= take.IndexOf(nodes[i].Item, out _);
                    if (HeedsWithinTakeWithAccess(take, nodes[i].Item, wanted))
                        occurrences[i] = nodes[i].Item;
                }
            if (!anyTaken)
                return false;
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
    /// Determines, with the lock held, whether a change of a member is one an occurrence is evaluated for within a change which moves several occurrences: by what its noted evaluation read where it is still to be committed with an evaluation noted, by what its last evaluation read otherwise, and always where it is the occurrence being evaluated or evaluated again, whose change is taken as one it asked for itself
    /// </summary>
    bool HeedsWithinTakeWithAccess(Take take, Projection projection, long wanted)
    {
        if (!take.IndexOf(projection, out var index))
            return listener.Heeds(projection, ref projection.Claim, wanted);
        if (index == take.Evaluating || take.IsReevaluating(index))
            return true;
        var held = take.Order[index];
        if ((held & pending) != 0 && (held & (evaluatePending | takenSingly)) == 0 && take.Changes[index].Built is null && take.Changes[index].Apart is null)
            return wanted == heededAlways || listener.EndsAtOnce(default) || (take.Changes[index].Reached & wanted) != 0;
        return listener.Heeds(projection, ref projection.Claim, wanted);
    }

    /// <summary>
    /// Takes a change the calling thread makes of one occurrence of an element while it takes a change which moves several occurrences, as <see cref="TakeWithinTake"/> describes, yielding whether it did
    /// </summary>
    bool TakeOccurrenceWithinTake(Take take, Projection projection)
    {
        if (!take.IndexOf(projection, out var index) || take.IsReevaluating(index) || index == take.Evaluating)
            return false;
        var held = take.Order[index];
        if ((held & takenSingly) != 0)
            return false;
        if (take.Committing)
        {
            if ((held & pending) == 0)
                return false;
            var reevaluated = Reevaluate(projection, index, out var change, out var fault, take);
            if (!reevaluated.Settled)
            {
                take.Order[index] = held | evaluatePending | unsettledPending;
                return true;
            }
            if (!reevaluated.Asked && ((held & unsettledPending) != 0 || fault is null && take.Faults[index] is null && IsNotedResult(take, index, reevaluated.Result)))
            {
                var kept = take.Changes[index];
                var keepsUnequal = (held & (unequalPending | unsettledPending)) == unequalPending;
                take.Join(index, held, change, reevaluated.Result, fault, false, unequal: keepsUnequal, comparingThrew: keepsUnequal ? take.ComparingThrew[index] : null);
                DiscardKeeping(ref kept, take);
                return true;
            }
            take.Order[index] = 0;
            var stale = take.Changes[index];
            take.Changes[index] = default;
            take.Faults[index] = null;
            take.Results[index] = default!;
            take.ComparingThrew[index] = null;
            DiscardKeeping(ref stale, take);
            TakeClaimedChange(projection, listener.TakingForRun(reevaluated.Asked, true), true, change, projection.CommittedResult, (held & faultedInRun) != 0, true, reevaluated.Result, fault);
            return true;
        }
        if ((held & pending) != 0)
        {
            var reevaluated = Reevaluate(projection, index, out var change, out var fault, take);
            if (!reevaluated.Settled)
            {
                take.Order[index] = held | evaluatePending | unsettledPending;
                return true;
            }
            var stale = take.Changes[index];
            take.Join(index, held, change, reevaluated.Result, fault, reevaluated.Asked, reevaluated.Asked, reevaluated.Asked);
            DiscardKeeping(ref stale, take);
            return true;
        }
        bool faulted;
        if ((held & heldInRun) != 0)
            faulted = (held & faultedInRun) != 0;
        else
            using (ObservedLock.Enter(access, this, LockKind.Access))
            {
                if (released || projection.Node is null || listener.IsObservedApart(projection))
                    return false;
                if (!listener.Hold(ref projection.Claim, 0, projection))
                    return true;
                faulted = faults is { } known && known.ContainsKey(projection);
            }
        var heldNow = heldInRun | (faulted ? faultedInRun : 0);
        var moved = Reevaluate(projection, index, out var movedChange, out var movedFault, take);
        if (!moved.Settled)
        {
            take.Join(index, heldNow, default, default!, null, true, false, true);
            return true;
        }
        if (!moved.Asked && movedFault is null && !faulted && listener.EndsAtOnce(movedChange, ref projection.Claim))
        {
            if (IsCommittedResult(projection.CommittedResult, moved.Result, out var comparingThrew))
            {
                var letGo = listener.TakingForRun(false, false);
                if (!listener.Relinquish(ref projection.Claim, 0, letGo))
                {
                    take.Order[index] = 0;
                    return true;
                }
                listener.GiveBackTaking(letGo);
                take.Join(index, heldNow, movedChange, moved.Result, null, true);
                return true;
            }
            take.Join(index, heldNow, movedChange, moved.Result, null, false, unequal: true, comparingThrew: comparingThrew);
            return true;
        }
        take.Join(index, heldNow, movedChange, moved.Result, movedFault, moved.Asked, moved.Asked, moved.Asked);
        return true;
    }

    /// <summary>
    /// Determines whether an occurrence's evaluation again is the evaluation noted for it, where comparing them throws taking it not to be, the evaluation then being committed at once and compared with the result the occurrence has as any is
    /// </summary>
    bool IsNotedResult(Take take, int index, TResult result)
    {
        try
        {
            return resultComparer.Equals(take.Results[index], result);
        }
        catch (Exception)
        {
            return false;
        }
    }

    /// <summary>
    /// Lets go of what an evaluation built for a change which moves several occurrences, keeping what that throws for the change to throw once it ends
    /// </summary>
    static void DiscardKeeping(ref ElementListener<TElement, TResult>.Change change, Take take)
    {
        try
        {
            ElementListener<TElement, TResult>.Discard(ref change);
        }
        catch (Exception ex)
        {
            take.Thrown ??= ExceptionDispatchInfo.Capture(ex);
        }
    }

    /// <summary>
    /// Evaluates an occurrence the calling thread holds for a change which moves several, again, with what it takes to evaluate with for the purpose, a change the evaluation makes of the same occurrence being taken as one it asked for itself, for which it is evaluated again until it settles as a projection observing the element evaluates it, faulting it where it never does; an observation an evaluation builds is taken at once as the one the occurrence is observed apart by, as taking a change takes it, so that each evaluation after it reads that observation rather than the element, yielding whether the evaluation came back, what it yielded, and whether it still asked for another
    /// </summary>
    (bool Settled, TResult Result, bool Asked) Reevaluate(Projection projection, int index, out ElementListener<TElement, TResult>.Change change, out Exception? fault, Take take)
    {
        var taking = listener.TakingForRun(false, false);
        take.BeginReevaluating(index);
        change = default;
        try
        {
            using (ObservedLock.Enter(access, this, LockKind.Access))
            {
                change = listener.Begin(projection);
                change.BesideApart = change.Apart is null && IsBesideApartWithAccess(projection);
            }
            var apartNow = change.Apart;
            for (var rounds = 0; ; ++rounds)
            {
                taking.AskedByItself = false;
                taking.RoundsAskedByItself = rounds;
                var result = listener.EvaluateChange(projection.Element, projection, taking, ref change, out fault);
                if (listener.NeverSettles(taking, change))
                {
                    fault = listener.NeverSettled(projection.Element);
                    return (true, default!, false);
                }
                if (change.Built is not null)
                {
                    using (ObservedLock.Enter(access, this, LockKind.Access))
                        if (!released && projection.Node is not null)
                        {
                            listener.End(projection, ref projection.Claim, taking, ref change, ref result, ref fault);
                            change = listener.Begin(projection);
                            apartNow = change.Apart;
                        }
                    if (change.Built is not null)
                    {
                        DiscardKeeping(ref change, take);
                        change = default;
                        return (true, result, false);
                    }
                }
                if (!taking.AskedByItself)
                    return (true, result, false);
                if (rounds >= ObservableExpression.UnsettledEvaluationLimit - 1)
                    return (true, result, true);
                DiscardKeeping(ref change, take);
                change = new() { Apart = apartNow };
            }
        }
        catch (Exception ex)
        {
            take.Thrown ??= ExceptionDispatchInfo.Capture(ex);
            fault = null;
            return (false, default!, false);
        }
        finally
        {
            take.EndReevaluating();
            listener.GiveBackTaking(taking);
        }
    }

    /// <summary>
    /// Determines whether the calling thread is taking a change which moves several occurrences of this query, whose first phase evaluated every occurrence it took
    /// </summary>
    bool TakesOnThisThread()
    {
        for (var take = currentTake; take is not null; take = take.Outer)
            if (ReferenceEquals(take.Query, this))
                return true;
        return false;
    }

    /// <summary>
    /// Evaluates the selector for one occurrence of an element with no lock held, and takes the result with the lock held where the occurrence still has its place, unless the occurrence is not observed apart and the result is the one it has already with no fault before or after and nothing to record of what was read, which only the thread holding such an occurrence could have changed meanwhile, an occurrence observed apart being committed by its observation's announcement with no claim as well; where another change of it arrived meanwhile, it is evaluated again before it is let go, and it is let go before what was produced is raised, so that a handler which changes something finds it free. What a handler throws is thrown again once nothing is left to evaluate
    /// </summary>
    void TakeChange(Projection projection, bool reheard = false)
    {
        if (listener.Claim(ref projection.Claim, 0, projection, out var taking))
            TakeClaimedChange(projection, taking, false, default, default!, false, reheard: reheard);
    }

    /// <summary>
    /// Takes the change of an occurrence the calling thread has claimed, as <see cref="TakeChange"/> describes; the first evaluation is begun already where the caller claimed the occurrence with the lock held, having found it placed, and read under that same hold what beginning reads, in which case the lock is not taken again to begin it; it is made already too where the caller held the occurrence by its thread's own number or with its marks, evaluated, and found that not to be the end of the change, in which case whether its result is the one the occurrence has is not asked again where the caller asked it, so that each evaluation is compared once; where its element is heard again, it is evaluated beside apart where any other projection of the element is observed apart
    /// </summary>
    void TakeClaimedChange(Projection projection, ElementListener<TElement, TResult>.Taking taking, bool isBegun, ElementListener<TElement, TResult>.Change begun, TResult begunCommittedResult, bool begunFaulted, bool isEvaluated = false, TResult begunResult = default!, Exception? begunFault = null, bool? begunEqual = null, ExceptionDispatchInfo? begunComparingThrew = null, bool reheard = false)
    {
        var held = true;
        ExceptionDispatchInfo? thrown = null;
        List<LaterOccurrence>? laters = null;
        while (held)
        {
            var settled = false;
            var change = default(ElementListener<TElement, TResult>.Change);
            try
            {
                TResult committedResult;
                bool faulted;
                if (isBegun)
                {
                    isBegun = false;
                    change = begun;
                    committedResult = begunCommittedResult;
                    faulted = begunFaulted;
                }
                else
                    using (ObservedLock.Enter(access, this, LockKind.Access))
                    {
                        if (released || projection.Node is null)
                        {
                            held = false;
                            settled = true;
                            listener.Abandon(ref projection.Claim, 0, taking);
                            break;
                        }
                        change = listener.Begin(projection);
                        change.BesideApart = change.Apart is null && IsBesideApartWithAccess(projection, reheard);
                        committedResult = projection.CommittedResult;
                        faulted = faults is { } known && known.ContainsKey(projection);
                    }
                TResult newResult;
                Exception? newFault;
                bool? knownEqual = null;
                ExceptionDispatchInfo? knownComparingThrew = null;
                if (isEvaluated)
                {
                    isEvaluated = false;
                    newResult = begunResult;
                    newFault = begunFault;
                    knownEqual = begunEqual;
                    knownComparingThrew = begunComparingThrew;
                }
                else
                    newResult = listener.EvaluateChange(projection.Element, projection, taking, ref change, out newFault);
                var neverSettled = listener.NeverSettles(taking, change);
                if (neverSettled)
                {
                    newFault = listener.NeverSettled(projection.Element);
                    newResult = default!;
                }
                var compared = change.Apart is null && newFault is null && !faulted && listener.EndsAtOnce(change, ref projection.Claim);
                ExceptionDispatchInfo? comparingThrew = null;
                var equal = compared && (knownEqual is { } wasEqual ? wasEqual : IsCommittedResult(committedResult, newResult, out comparingThrew));
                if (knownEqual is not null)
                    comparingThrew = knownComparingThrew;
                if (equal)
                {
                    held = false;
                    settled = true;
                    held = listener.Relinquish(ref projection.Claim, 0, taking);
                    continue;
                }
                if (change.Built is not null && laters is null && !TakesOnThisThread())
                    laters = EvaluateLaterOccurrencesBesideApart(projection, ref thrown);
                using (var notificationDeferral = DeferNotificationsUntilMutationCompletes())
                {
                    using (ObservedLock.Enter(access, this, LockKind.Access))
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
                            listener.End(projection, ref projection.Claim, taking, ref change, ref newResult, ref newFault);
                            if (change.Apart is { } observed && !neverSettled)
                                (newFault, newResult) = observed.Evaluation;
                            if (laters is not null)
                                foreach (var later in laters)
                                    if (later.Change.Built is { } built && later.Projection.Node is not null)
                                    {
                                        listener.ListenApart(later.Projection, ref later.Projection.Claim, built);
                                        later.Change.Apart = built;
                                        later.Change.Built = null;
                                        var letGo = listener.TakingForRun(false, false);
                                        if (listener.Relinquish(ref later.Projection.Claim, 0, letGo))
                                            listener.GiveBackTaking(letGo);
                                        else
                                            later.LetGo = true;
                                    }
                            TakeEvaluationWithAccess(projection, newResult, newFault, compared || knownEqual == false, comparingThrew, knownEqual == true);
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
        if (laters is not null)
            foreach (var later in laters)
                try
                {
                    if (later.LetGo)
                        TakeChange(later.Projection);
                    else if (later.Retake)
                    {
                        var letGo = listener.TakingForRun(false, true);
                        if (listener.Relinquish(ref later.Projection.Claim, 0, letGo))
                            TakeClaimedChange(later.Projection, letGo, false, default, default!, false);
                    }
                    else
                        TakeClaimedChange(later.Projection, listener.TakingForRun(later.Asked, true), true, later.Change, later.CommittedResult, later.Faulted);
                }
                catch (Exception ex)
                {
                    thrown ??= ExceptionDispatchInfo.Capture(ex);
                }
        thrown?.Throw();
    }

    /// <summary>
    /// A later projection of an element evaluated beside apart as an earlier one is committed apart for the first time, held until that one is committed, to be committed itself in its turn
    /// </summary>
    sealed class LaterOccurrence(Projection projection, TResult committedResult, bool faulted)
    {
        internal bool Asked;
        internal ElementListener<TElement, TResult>.Change Change;
        internal readonly TResult CommittedResult = committedResult;
        internal readonly bool Faulted = faulted;
        /// <summary>
        /// Whether it was let go once it was listened to, before the earlier one was announced, so that a change of it within that announcement is taken by its observation, in which case it is then taken as any change of it is
        /// </summary>
        internal bool LetGo;
        internal readonly Projection Projection = projection;
        /// <summary>
        /// Whether evaluating it threw, in which case it is let go, and taken again only where a change of it was asked for meanwhile
        /// </summary>
        internal bool Retake;
    }

    /// <summary>
    /// Determines whether a projection is to be evaluated beside apart, an earlier-arrived projection of its element being observed apart, or any other where its element is heard again, with the lock held
    /// </summary>
    bool IsBesideApartWithAccess(Projection projection, bool reheard = false)
    {
        if (!listener.ObservesAnyApart || followed is not { } elements || projection.Element is not { } element || !elements.TryGetValue(element, out var nodes) || nodes.Count < 2)
            return false;
        for (var i = 0; i < nodes.Count; ++i)
            if ((reheard ? !ReferenceEquals(nodes[i].Item, projection) : nodes[i].Item.Arrival < projection.Arrival) && listener.IsObservedApart(nodes[i].Item))
                return true;
        return false;
    }

    /// <summary>
    /// Records the element of a projection which has come to be observed apart where a later-arrived projection of it already is, so that a change of the element is taken by the projections' observations in the order the projections arrived rather than the order the observations were built in, with the lock held
    /// </summary>
    void IElementListenerOwner.ListenedApart(object unit)
    {
        var projection = (Projection)unit;
        if (followed is not { } elements || projection.Element is not { } element || !elements.TryGetValue(element, out var nodes) || nodes.Count < 2 || builtOutOfOrder is { } recorded && recorded.Contains(element))
            return;
        for (var i = 0; i < nodes.Count; ++i)
            if (nodes[i].Item.Arrival > projection.Arrival && listener.IsObservedApart(nodes[i].Item))
            {
                (builtOutOfOrder ??= new(ReferenceEqualityComparer.Instance)).Add(element);
                return;
            }
    }

    /// <summary>
    /// Takes, ahead of a projection observed apart whose element was recorded as having its observations built out of the order its projections arrived in, what the observation of each earlier-arrived projection observed apart evaluates to, in the order they arrived, having each observation announce it first, so that its own announcement afterwards announces nothing, with the lock held
    /// </summary>
    void TakeEarlierObservedApartWithAccess(Projection projection)
    {
        if (builtOutOfOrder is not { } recorded || projection.Element is not { } element || !recorded.Contains(element) || followed is not { } elements || !elements.TryGetValue(element, out var nodes))
            return;
        List<Projection>? earlier = null;
        for (var i = 0; i < nodes.Count; ++i)
            if (nodes[i].Item.Arrival < projection.Arrival && nodes[i].Item.Node is not null && listener.IsObservedApart(nodes[i].Item))
                (earlier ??= []).Add(nodes[i].Item);
        if (earlier is null)
            return;
        earlier.Sort(static (x, y) => x.Arrival.CompareTo(y.Arrival));
        foreach (var occurrence in earlier)
        {
            var result = listener.Announced(listener.Begin(occurrence).Apart!, out var fault);
            TakeEvaluationWithAccess(occurrence, result, fault);
        }
    }

    /// <summary>
    /// Holds every later-arrived projection of an element whose projection has just built an observation and is placed and not observed apart, and evaluates each beside apart with no lock, by the calling thread, which holds it, so that all are listened to as the projection is committed and none is taken directly ahead of it, each being let go once listened to; one another thread holds is asked for, and is evaluated beside apart when its holder next begins it; what evaluating one throws is kept, and that one is let go
    /// </summary>
    List<LaterOccurrence>? EvaluateLaterOccurrencesBesideApart(Projection projection, ref ExceptionDispatchInfo? thrown)
    {
        List<LaterOccurrence>? laters = null;
        using (ObservedLock.Enter(access, this, LockKind.Access))
        {
            if (released || followed is not { } elements || projection.Element is not { } element || !elements.TryGetValue(element, out var nodes) || nodes.Count < 2)
                return null;
            for (var i = 0; i < nodes.Count; ++i)
            {
                var occurrence = nodes[i].Item;
                if (occurrence.Arrival > projection.Arrival && occurrence.Node is not null && !listener.IsObservedApart(occurrence) && listener.Hold(ref occurrence.Claim, 0, occurrence))
                    (laters ??= []).Add(new(occurrence, occurrence.CommittedResult, faults is { } known && known.ContainsKey(occurrence)));
            }
        }
        if (laters is null)
            return null;
        foreach (var later in laters)
        {
            var taking = listener.TakingForRun(false, false);
            later.Change.BesideApart = true;
            try
            {
                listener.EvaluateChange(later.Projection.Element, later.Projection, taking, ref later.Change, out _);
                later.Asked = taking.AskedByItself;
            }
            catch (Exception ex)
            {
                thrown ??= ExceptionDispatchInfo.Capture(ex);
                later.Retake = true;
                try
                {
                    ElementListener<TElement, TResult>.Discard(ref later.Change);
                }
                catch (Exception discarding)
                {
                    thrown ??= ExceptionDispatchInfo.Capture(discarding);
                }
            }
            finally
            {
                listener.GiveBackTaking(taking);
            }
        }
        return laters;
    }

    /// <summary>
    /// Takes what the selector now yields for one occurrence of an element, leaving a fault of the type and message of the one it had as it was; where the result was already compared with the one the occurrence has, with no lock held, it is not compared again, the result of an occurrence not observed apart being written only by what holds its claim: it was found not to be the one the occurrence has, or comparing them threw, so the result is taken, and what was thrown is kept until the change ends, as where comparing them throws here; or it was found to be the one the occurrence has, so it is not taken
    /// </summary>
    void TakeEvaluationWithAccess(Projection projection, TResult newResult, Exception? newFault, bool compared = false, ExceptionDispatchInfo? comparingThrew = null, bool foundUnchanged = false)
    {
        Exception? oldFault = null;
        faults?.TryGetValue(projection, out oldFault);
        if (!(oldFault is null ? newFault is null : newFault is not null && oldFault.GetType() == newFault.GetType() && oldFault.Message == newFault.Message))
        {
            var newOperationFault = ExchangeOccurrenceFaultWithAccess(projection, oldFault, newFault);
            if (newFault is null)
            {
                faults!.Remove(projection);
                if (listener.TakesAtOnce)
                    Interlocked.And(ref projection.Claim, ~faultHeld);
            }
            else
            {
                (faults ??= [])[projection] = newFault;
                if (listener.TakesAtOnce)
                    Interlocked.Or(ref projection.Claim, faultHeld);
            }
            OperationFault = newOperationFault;
        }
        var committedResult = projection.CommittedResult;
        bool unchanged;
        if (compared)
        {
            unchanged = false;
            if (comparingThrew is not null)
                KeepWhileMutating(comparingThrew);
        }
        else if (foundUnchanged)
            unchanged = true;
        else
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
    /// Determines whether a result is the one an occurrence has already, asked with no lock held; where comparing them throws it is taken not to be and what was thrown is yielded, so that the result is taken with the lock held and what was thrown is kept until the change ends
    /// </summary>
    bool IsCommittedResult(TResult committedResult, TResult newResult, out ExceptionDispatchInfo? comparingThrew)
    {
        comparingThrew = null;
        try
        {
            return resultComparer.Equals(committedResult, newResult);
        }
        catch (Exception ex)
        {
            comparingThrew = ExceptionDispatchInfo.Capture(ex);
            return false;
        }
    }

    /// <summary>
    /// Rebuilds the operation fault around a change to one occurrence's fault: the operation fault counts faults per occurrence, so one entry for the element is taken out for the occurrence's old fault and one put in for its new fault, leaving the entries of the element's other occurrences, and where comparing elements throws, the entry wrapping the occurrence's old fault is taken out instead and what was thrown is kept until the change ends, so that the change is still taken
    /// </summary>
    Exception? ExchangeOccurrenceFaultWithAccess(Projection projection, Exception? oldFault, Exception? newFault)
    {
        var faultList = new FaultList(OwnOperationFault);
        if (oldFault is not null)
            try
            {
                faultList.RemoveElementOccurrence(projection.Element, elementComparer);
            }
            catch (Exception ex)
            {
                faultList.RemoveElementOccurrenceByReference(projection.Element, oldFault);
                KeepWhileMutating(ExceptionDispatchInfo.Capture(ex));
            }
        if (newFault is not null)
            faultList.Add(new EvaluationFaultException(projection.Element, newFault));
        return faultList.Fault;
    }

    /// <summary>
    /// Finds the lone projection of an element with no lock held, where one is kept for it
    /// </summary>
    Projection? FindLone(object element) =>
        Volatile.Read(ref loneProjections) is { } table && table.Find(element) is Projection projection && ReferenceEquals(projection.Element, element) ? projection : null;

    bool IElementListenerOwner.TakenAtOnce(object element, long wanted)
    {
        if (FindLone(element) is not { } projection)
            return false;
        ref var word = ref projection.Claim;
        var kept = Volatile.Read(ref word);
        if (!listener.HoldsOnlyMarks(kept, wanted, out var heeded))
            return false;
        if (!heeded)
        {
            Interlocked.MemoryBarrier();
            return Volatile.Read(ref word) == kept;
        }
        var inside = ElementInside.OfThread;
        if (inside.Unit is not null || !listener.ClaimWithMarks(ref word, kept))
            return false;
        inside.Unit = projection;
        var result = listener.EvaluateInside(inside, ref word, projection.Element, out var fault, out var entered);
        inside.Unit = null;
        var committedResult = projection.CommittedResult;
        bool? equal = null;
        ExceptionDispatchInfo? comparingThrew = null;
        if (fault is null && !inside.Asked)
            equal = IsCommittedResult(committedResult, result, out comparingThrew);
        if (equal == true && listener.EndsWithMarks(ref word, kept, entered))
            return true;
        TakeClaimedChange(projection, listener.TakingForHeld(inside), true, new() { Reached = entered }, committedResult, false, true, result, fault, equal, comparingThrew);
        return true;
    }

    bool IElementListenerOwner.TakenAtOnce(object element)
    {
        if (FindLone(element) is not { } projection)
            return false;
        ref var word = ref projection.Claim;
        if (!listener.ClaimByThread(ref word, out var held))
            return false;
        var result = listener.EvaluateHeldByThread(ref word, projection.Element, out var fault);
        bool? equal = null;
        ExceptionDispatchInfo? comparingThrew = null;
        if (fault is null)
            equal = IsCommittedResult(projection.CommittedResult, result, out comparingThrew);
        if (equal == true && Interlocked.CompareExchange(ref word, 0, held) == held)
            return true;
        TakeClaimedChange(projection, listener.HoldOrdinarily(ref word), false, default, default!, false, true, result, fault, equal, comparingThrew);
        return true;
    }

    /// <summary>
    /// Keeps the lone projection of an element where a change of the element finds it with no lock held, where the listener takes changes at once, the projection is not observed apart, and arrivals are not being taken within arrivals, since an arrival a getter makes within another may place a projection of an element whose other projection, evaluated already, is placed only once the outer arrival ends
    /// </summary>
    void KeepLoneWithAccess(Projection lone)
    {
        if (released || !listener.TakesAtOnce || listener.ArrivesWithinArrival || lone.Element is not { } element || listener.Begin(lone).Apart is not null)
            return;
        var table = loneProjections;
        if (table is null || table.IsFull)
            Volatile.Write(ref loneProjections, table = table is null ? ReferenceTable.WithRoomFor(loneRoom) : table.Regrown());
        table.Keep(element, lone);
    }

    /// <summary>
    /// Takes what the observation of an occurrence observed apart now evaluates to, as the observation announces it, under one hold of the lock and with no claim, as a projection which observes each element takes what its observation announces: the observation has evaluated already, so nothing is evaluated under the lock, and each taking reads the observation as it stands under the lock, so a later reading is never undone by an earlier one
    /// </summary>
    void IElementListenerOwner.UnitChanged(object unit)
    {
        var projection = (Projection)unit;
        using var notificationDeferral = DeferNotificationsUntilMutationCompletes();
        using (ObservedLock.Enter(access, this, LockKind.Access))
        {
            if (released || projection.Node is null || listener.Begin(projection).Apart is not { } observation)
                return;
            TakeEarlierObservedApartWithAccess(projection);
            var (fault, result) = observation.Evaluation;
            TakeEvaluationWithAccess(projection, result, fault);
        }
    }

    /// <summary>
    /// Makes the projection of an occurrence of an element which has arrived, listening to the element first where the query does not already, so that a change made on another thread in between waits and then finds the occurrence's place, and observing the occurrence apart where another occurrence of the element is observed apart already
    /// </summary>
    /// <remarks>
    /// Where listening to the element throws, the element is recorded as unheard, so that the next arrival of an occurrence of it listens to it again, and once that succeeds every occurrence of it is evaluated again, since a change made meanwhile was announced to no one; the projection is made all the same; where evaluating throws, the projection holds the default of its type until the element next changes. Either exception is kept until the change being followed has been followed to its end, or thrown at once where no change is
    /// </remarks>
    Projection ProjectWithAccess(TElement element, out Exception? fault)
    {
        var projection = new Projection(element) { Arrival = listener.NextArrival() };
        ExceptionDispatchInfo? thrown = null;
        var besideApart = false;
        if (listener.IsListenedTo(element))
        {
            ref var nodes = ref CollectionsMarshal.GetValueRefOrAddDefault(followed ??= new(ReferenceEqualityComparer.Instance), element!, out var exists);
            if (exists && nodes.Count == 1 && listener.TakesAtOnce)
                Interlocked.Or(ref nodes[0].Item.Claim, oneOfSeveral);
            if (exists && listener.ObservesAnyApart)
                for (var i = 0; i < nodes.Count && !besideApart; ++i)
                    besideApart = listener.IsObservedApart(nodes[i].Item);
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
            projection.CommittedResult = listener.EvaluateArriving(element, projection, ref projection.Claim, out fault, besideApart);
        }
        catch (Exception ex)
        {
            thrown ??= ExceptionDispatchInfo.Capture(ex);
            fault = null;
        }
        if (fault is not null)
        {
            (faults ??= [])[projection] = fault;
            if (listener.TakesAtOnce)
                Interlocked.Or(ref projection.Claim, faultHeld);
        }
        KeepWhileMutating(thrown);
        return projection;
    }

    /// <summary>
    /// Records the place of a projection, and yields whether it is the lone placed projection of an element the query listens to
    /// </summary>
    bool RecordPlaceWithAccess(PrefixWeightedSequenceNode<Projection> node)
    {
        node.Item.Node = node;
        if (followed is not { } elements || node.Item.Element is not { } element)
            return false;
        ref var nodes = ref CollectionsMarshal.GetValueRefOrNullRef(elements, (object)element);
        if (Unsafe.IsNullRef(ref nodes))
            return false;
        nodes.Add(node);
        return nodes.Count == 1;
    }

    /// <summary>
    /// Observes an element and places its projection
    /// </summary>
    /// <returns>The fault of the element's projection, if it has one; otherwise, <c>null</c></returns>
    Exception? ObserveElementWithAccess(TElement element, int index)
    {
        var projection = ProjectWithAccess(element, out var fault);
        if (RecordPlaceWithAccess(positions.Insert(index, projection, 1)))
            KeepLoneWithAccess(projection);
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
        if (listener.TakesAtOnce)
            loneRoom = Math.Max(loneRoom, source.Count);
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
    /// Places projections recorded by <see cref="ObserveElementForPlacementWithAccess"/> at once, adding each node to what the query keeps of its observation, and then keeps each which is still the lone projection of its element once all are placed, since a later projection of its element was evaluated before it was placed
    /// </summary>
    PrefixWeightedSequenceNode<Projection>[] PlaceObservedWithAccess(int index, List<(Projection Item, int Weight)> observed)
    {
        var nodes = positions.InsertRange(index, observed);
        var anyLone = false;
        for (var i = 0; i < nodes.Length; ++i)
            anyLone |= RecordPlaceWithAccess(nodes[i]);
        if (anyLone && listener.TakesAtOnce)
            for (var i = 0; i < nodes.Length; ++i)
                if (nodes[i].Item.Element is { } element && followed!.TryGetValue(element, out var placed) && placed.Count == 1)
                    KeepLoneWithAccess(nodes[i].Item);
        return nodes;
    }

    protected override void OnInitialization()
    {
        using var changeHold = HoldChangesOf(source);
        object? raised;
        using (ObservedLock.Enter(access, this, LockKind.Access))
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
        Interlocked.Or(ref projection.Claim, left);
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
                if (nodes.Count == 1 && listener.TakesAtOnce && !listener.ArrivesWithinArrival)
                {
                    var lone = nodes[0].Item;
                    Interlocked.And(ref lone.Claim, ~oneOfSeveral);
                    KeepLoneWithAccess(lone);
                }
                else if (nodes.Count == 0)
                {
                    elements.Remove(element);
                    builtOutOfOrder?.Remove(element);
                    loneProjections?.Remove(element);
                    if (unheard is not { } refused || !refused.Remove(element))
                        try
                        {
                            listener.StopListening(projection.Element);
                        }
                        catch (Exception ex)
                        {
                            (stillHeard ??= new()).AddOrUpdate(element, element);
                            thrown ??= ExceptionDispatchInfo.Capture(ex);
                        }
                }
            }
        }
        KeepWhileMutating(thrown);
        return fault;
    }

    /// <summary>
    /// Stops listening to every element and lets go of what each occurrence is observed apart by, marking each as having left; one whose letting go throws does not keep the others from being let go of, and the first exception is kept in the place specified for the caller to throw once it has finished. The table of lone projections is let go of, the number it kept being remembered as the room to make it with anew
    /// </summary>
    void StopFollowingAllWithAccess(ref ExceptionDispatchInfo? thrown)
    {
        for (var node = positions.FirstNode; node is not null; node = positions.Next(node))
        {
            node.Item.Node = null;
            Interlocked.Or(ref node.Item.Claim, left);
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
                        (stillHeard ??= new()).AddOrUpdate(element, element);
                        thrown ??= ExceptionDispatchInfo.Capture(ex);
                    }
            elements.Clear();
        }
        loneRoom = loneProjections?.Count ?? 0;
        Volatile.Write(ref loneProjections, null);
        unheard?.Clear();
        builtOutOfOrder?.Clear();
        faults?.Clear();
    }

    void ReplaceAtWithAccess(int index, TResult oldResult, TResult newResult)
    {
        if (TryBeginEnumerationSnapshotPatchWithAccess(out var snapshot) && index < snapshot.Count)
            snapshot[index] = newResult;
        OnCollectionChanged(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Replace, newResult, oldResult, index));
    }

    /// <summary>
    /// Takes the source afresh as a change of it resets the query, the changes of the source left to be taken after the one being taken being dropped, since the source as it is read already holds them, what letting go of the elements held throws being kept until the change has been followed to its end, and makes the table of lone projections anew where the query kept any and the source kept none, so that elements arriving one by one after it find the room a dictionary emptied keeps
    /// </summary>
    NotifyCollectionChangedEventArgs ResetWithAccess()
    {
        ExceptionDispatchInfo? thrown = null;
        StopFollowingAllWithAccess(ref thrown);
        KeepWhileMutating(thrown);
        var keptLone = loneRoom > 0;
        positions.Clear();
        InvalidateEnumerationSnapshotWithAccess();
        FaultList? faultList = null;
        pendingSourceChanges?.Clear();
        ObserveSourceWithAccess(ref faultList);
        if (keptLone && loneProjections is null && !released)
            Volatile.Write(ref loneProjections, ReferenceTable.WithRoomFor(loneRoom));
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
                listener.BeginArrival();
                try
                {
                    TakeSourceChangesWithAccess(e);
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
        using (ObservedLock.Enter(access, this, LockKind.Access))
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
