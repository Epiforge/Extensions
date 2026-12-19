namespace Epiforge.Extensions.Expressions.Observable.Query;

/// <summary>
/// A filtered view of a source whose predicate reads nothing which can change but members of the element it is given and subexpressions which read nothing of the element, and which therefore listens to each element itself and evaluates the predicate for the element which announced, keeping no observation of it, and observes what reads nothing of the element once, evaluating the predicate for every element when that changes
/// </summary>
/// <remarks>
/// What it keeps of an occurrence of an element is its place among the memberships, with when the predicate was first evaluated for it, and, where the element announces changes, an entry by which a change is traced to the places of its occurrences. Such an element is one unit however many times it occurs, from the arrival of its first occurrence until its last leaves: the predicate is evaluated for it once, an occurrence which arrives while it is kept takes what it last committed, and each occurrence is committed in turn as what the unit yields changes; the unit's word is the first of its places'. Every change is taken in the query's turn, one at a time, on whichever thread has the turn: the predicate is evaluated with no lock held, what the evaluation changes is committed under the query's change lock and then its lock, and what the commit announces is raised once both are let go, before the next step begins. A change which finds the turn taken, by another thread or by this one further up its stack, is left for whoever has it
/// </remarks>
sealed class ObservableCollectionElementWhereQuery<TElement> :
    ObservableCollectionQuery<TElement>,
    IElementListenerOwner,
    IObservableQueryDependent,
    IQueryTurnTaker<ObservableCollectionElementWhereQuery<TElement>.TurnChange>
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
    /// A change entered in the query's turn, whole from the moment it is heard: what it is, the element, unit or sender it concerns with what it asks of each unit, the source's change with its number, a copy of the source the hearing thread made, or the source's fault the hearing thread read
    /// </summary>
    internal readonly struct TurnChange(int kind, object? target = null, long wanted = 0, NotifyCollectionChangedEventArgs? sourceChange = null, TElement[]? copy = null, Exception? fault = null)
    {
        internal readonly TElement[]? Copy = copy;
        internal readonly Exception? Fault = fault;
        internal readonly int Kind = kind;
        internal readonly NotifyCollectionChangedEventArgs? SourceChange = sourceChange;
        internal readonly object? Target = target;
        internal readonly long Wanted = wanted;
    }

    /// <summary>
    /// A stretch of elements arriving, read as the places they are given, each numbered by when it arrived, made as each is read, so that nothing is allocated for each element
    /// </summary>
    sealed class Arrivals(IReadOnlyList<TElement> elements) :
        IReadOnlyList<(Place Item, int Weight)>
    {
        internal long FirstArrival;
        internal int Length;
        internal int Offset;

        public (Place Item, int Weight) this[int index] =>
            (new Place(elements[Offset + index], FirstArrival + Offset + index), 0);

        public int Count =>
            Length;

        public IEnumerator<(Place Item, int Weight)> GetEnumerator()
        {
            for (var i = 0; i < Length; ++i)
                yield return this[i];
        }

        IEnumerator IEnumerable.GetEnumerator() =>
            GetEnumerator();
    }

    /// <summary>
    /// One occurrence of an element in the source: the element, when the predicate was first evaluated for it, or for its unit where it carries its unit's word, and the word in which its having left the memberships is set and, where it is the place which carries its unit's word, the operands the unit's last evaluation entered are marked
    /// </summary>
    struct Place(TElement element, long arrival)
    {
        internal long Arrival = arrival;
        internal readonly TElement Element = element;
        internal long Word;
    }

    /// <summary>
    /// The bit of an arriving place's word which is set, before the place is committed, where its evaluation yielded membership, so that the commit which makes the place a member reads it there and clears it; the sign bit, which no mark of an operand the listener keeps in the word (bits 2 to 61) and not the bit of having left reaches
    /// </summary>
    const long arrivingMember = long.MinValue;
    const int elementChanged = 0;
    const int elementReheard = 1;
    /// <summary>
    /// The query was told everything its source holds, an interrupt having cut short what it was being told, and is to announce everything in turn
    /// </summary>
    const int everythingTold = 11;
    const int firstRead = 2;
    /// <summary>
    /// What the listener asks of every place for a change of a member the predicate reads outside every operand not always evaluated, or of an unnamed member, which every place heeds
    /// </summary>
    const long heededAlways = -1;
    /// <summary>
    /// The bit of a place's word which is set, with the lock held, as the place is taken out of the memberships, so that whether a place is still one of them is a test of the word
    /// </summary>
    const long left = 1L << 62;
    const int maximumEnumerationSnapshotPatches = 128;
    /// <summary>
    /// The bits of a place's word which are the place's own rather than its unit's, which stay with the place where the unit's word moves to another
    /// </summary>
    const long placeBits = arrivingMember | left;
    /// <summary>
    /// How many arriving places are inserted at once, which keeps every array made to insert them under the size the runtime puts on the large object heap
    /// </summary>
    const int placementChunk = 2048;
    static readonly bool isValueType = typeof(TElement).IsValueType;
    /// <summary>
    /// No change, taken only so that what an interrupt of a thread left is evaluated again, as it is before any change is taken
    /// </summary>
    const int owedTurn = 10;
    const int release = 3;
    const int senderChanged = 4;
    const int sharedChanged = 5;
    const int sourceChanged = 6;
    const int sourceFaulted = 7;
    const int targetChanged = 9;
    const int unitChanged = 8;

    public ObservableCollectionElementWhereQuery(CollectionObserver collectionObserver, ObservableCollectionQuery<TElement> source, Expression<Func<TElement, bool>> predicate, DirectEvaluator<TElement, bool> evaluator) :
        base(collectionObserver)
    {
        this.evaluator = evaluator;
        Predicate = predicate;
        this.source = source;
        turn = new(this, collectionObserver.Engine.Values);
    }

    readonly object access = new();
    /// <summary>
    /// What the predicate is evaluated with for a change, held for as long as the query is and touched only by the thread which has the turn
    /// </summary>
    ElementListener<TElement, bool>.Taking? changeTaking;
    int count;
    int cursorIndex = -1;
    PrefixWeightedSequenceNode<Place>? cursorNode;
    List<TElement>? enumerationSnapshot;
    int enumerationSnapshotPatches;
    bool enumerationSnapshotShared;
    /// <summary>
    /// The element the thread which has the turn is evaluating the predicate for a change of, so that a change of it which that evaluation causes is taken as one it asked for itself
    /// </summary>
    object? evaluatingElement;
    readonly DirectEvaluator<TElement, bool> evaluator;
    /// <summary>
    /// The fault of each place whose element the predicate threw for, made with the first of them
    /// </summary>
    Dictionary<PrefixWeightedSequenceNode<Place>, Exception>? faults;
    /// <summary>
    /// How many places the query will hold once every change of the source entered so far has been taken, which the thread hearing a change of the source tests the change's ranges against before it enters it
    /// </summary>
    int heardCount;
    /// <summary>
    /// The number of the last change of the source entered or copied, by which a change delivered out of the order the source made it is found
    /// </summary>
    long heardNumber;
    /// <summary>
    /// The places of each element the query keeps as one unit, in the order they arrived, by which a change it announces is traced to them and the first of which carries the word of the element's unit, made with the first of them
    /// </summary>
    Dictionary<object, NodeSet<Place>>? listenedTo;
    /// <summary>
    /// The elements listened to before a reset of the source which the reset has yet to bring back, so that one it brings back is listened to still rather than again, and the rest are stopped listening to once it is committed; kept empty between resets, made with the first
    /// </summary>
    HashSet<object>? retiring;
    ElementListener<TElement, bool>? listener;
    int liveEnumerations;
    readonly PrefixWeightedSequence<Place> memberships = new();
    internal readonly Expression<Func<TElement, bool>> Predicate;
    bool released;
    /// <summary>
    /// Whether a take found what the query holds out of step with its source, in which case it follows no change of its source until a copy of it, made by the thread hearing the next, puts it right
    /// </summary>
    bool outOfStep;
    readonly ObservableCollectionQuery<TElement> source;
    ObservableQuerySubscription? sourceSubscription;
    /// <summary>
    /// The elements which have left the query but which threw as it stopped listening to them, so that a change they announce still reaches it and is not taken for one announced by another sender, held weakly so that the query keeps none of them alive
    /// </summary>
    ConditionalWeakTable<object, object>? stillHeard;
    /// <summary>
    /// The units a defect of the library left with no answer, made by the first defect
    /// </summary>
    OwedUnits? owedUnits;
    readonly QueryTurn<TurnChange> turn;
    /// <summary>
    /// The elements whose occurrences are recorded but to which listening threw, listened to again as an occurrence of one next arrives, and not stopped listening to, as nothing was added
    /// </summary>
    HashSet<object>? unheard;
    /// <summary>
    /// Whether the query has warned that an object which is not one of its elements announced a change to it, which it does once
    /// </summary>
    int warnedOfAnotherSender;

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
        listener ??= new(collectionObserver, collectionObserver.Engine, Predicate, evaluator, this);

    internal override bool HasIndexerPenalty =>
        true;

    void IElementListenerOwner.ChangedByAnotherSender(object sender) =>
        turn.Enter(new(senderChanged, sender, heededAlways));

    /// <summary>
    /// Copies what the source holds on the thread hearing it, inside its raise or under a hold of its change lock, where it is as the change being heard left it
    /// </summary>
    TElement[] CopySource()
    {
        if (!source.HasIndexerPenalty)
        {
            var copy = new TElement[source.HeldCount];
            for (var i = 0; i < copy.Length; ++i)
                copy[i] = source[i];
            return copy;
        }
        return [.. source.ReadHeld()];
    }

    /// <summary>
    /// Copies what the source holds as <see cref="CopySource"/> does, under a hold of its change lock, into an array rented for a read which needs the copy no longer than it lasts, which is to return the array, where there is one
    /// </summary>
    IReadOnlyList<TElement> CopySourceForRead(out TElement[]? rented)
    {
        rented = null;
        if (source.HasIndexerPenalty)
            return source.ReadHeld();
        var heldCount = source.HeldCount;
        rented = RentedArrays.Rent<TElement>(heldCount);
        for (var i = 0; i < heldCount; ++i)
            rented[i] = source[i];
        return new ArraySegment<TElement>(rented, 0, heldCount);
    }

    protected override bool Dispose(bool disposing)
    {
        if (disposing)
        {
            if (!source.QueryDisposed(this))
                return false;
            if (Volatile.Read(ref released))
                return true;
            Volatile.Write(ref released, true);
            turn.Enter(new(release));
            RemovedFromCache();
        }
        return true;
    }

    bool IElementListenerOwner.ElementChanged(object element, long wanted)
    {
        EnterElementChange(elementChanged, element, wanted);
        return true;
    }

    void IElementListenerOwner.ElementReheard(object element) =>
        turn.Enter(new(elementReheard, element, heededAlways));

    void EnumerationEnded() =>
        Interlocked.Decrement(ref liveEnumerations);

    /// <summary>
    /// Enters a change of an element, unless the thread which has the turn is evaluating the predicate for that element for a change, in which case the evaluation is noted as having asked for another of itself, as an observation's evaluation would be
    /// </summary>
    void EnterElementChange(int kind, object element, long wanted)
    {
        if (Volatile.Read(ref released))
            return;
        if (evaluatingElement is { } evaluating && ReferenceEquals(evaluating, element) && turn.IsHeldByCurrentThread)
        {
            changeTaking!.AskedByItself = true;
            return;
        }
        turn.Enter(new(kind, element, wanted));
    }

    /// <summary>
    /// Determines whether a change of the source's contents names ranges which fit how many places the query will hold once every change entered before it has been taken, moving that count by what it adds and removes where it does; a range given no index does not fit
    /// </summary>
    bool Fits(NotifyCollectionChangedEventArgs e)
    {
        var oldCount = e.OldItems?.Count ?? 0;
        var newCount = e.NewItems?.Count ?? 0;
        switch (e.Action)
        {
            case NotifyCollectionChangedAction.Add:
                if (e.NewStartingIndex < 0 || e.NewStartingIndex > heardCount)
                    return false;
                heardCount += newCount;
                return true;
            case NotifyCollectionChangedAction.Remove:
                if (e.OldStartingIndex < 0 || e.OldStartingIndex + oldCount > heardCount)
                    return false;
                heardCount -= oldCount;
                return true;
            case NotifyCollectionChangedAction.Replace:
                if (e.OldStartingIndex < 0 || e.OldStartingIndex + oldCount > heardCount || e.NewStartingIndex != e.OldStartingIndex)
                    return false;
                heardCount += newCount - oldCount;
                return true;
            case NotifyCollectionChangedAction.Move:
                return e.OldStartingIndex >= 0 && e.OldStartingIndex + oldCount <= heardCount && e.NewStartingIndex >= 0 && e.NewStartingIndex + oldCount <= heardCount;
            default:
                return false;
        }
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

    /// <summary>
    /// Determines whether the query keeps an element as one unit however many times it occurs, which it does for every element but null and a value, listening to it besides where it announces changes the predicate is evaluated again for
    /// </summary>
    static bool KeepsUnit(TElement element) =>
        !isValueType && element is not null;

    /// <summary>
    /// Determines whether a place is still one of the memberships, which one marked as having left is not
    /// </summary>
    static bool IsPlaced(PrefixWeightedSequenceNode<Place> node) =>
        (Volatile.Read(ref WordOf(node)) & left) == 0;

    /// <summary>
    /// Determines whether two faults are the same as far as a place's commit is concerned: both none, or of one type with one message
    /// </summary>
    static bool IsSameFault(Exception? oldFault, Exception? newFault) =>
        oldFault is null ? newFault is null : newFault is not null && oldFault.GetType() == newFault.GetType() && oldFault.Message == newFault.Message;

    /// <summary>
    /// Begins to keep an occurrence which has just been given its place by its element, listening to the element where the query does not already, or where listening to it threw before; where listening throws, the element is recorded as unheard, and what was thrown kept. Where the element's unit is kept already, the occurrence joins it
    /// </summary>
    void Keep(PrefixWeightedSequenceNode<Place> node, out bool joined, ref ExceptionDispatchInfo? thrown)
    {
        joined = false;
        var element = node.Item.Element;
        var evaluating = Listener;
        if (!KeepsUnit(element))
            return;
        ref var nodes = ref CollectionsMarshal.GetValueRefOrAddDefault(listenedTo ??= new(ReferenceEqualityComparer.Instance), element!, out var exists);
        nodes.Add(node);
        joined = exists;
        if (exists && (unheard is not { } refused || !refused.Contains(element!)))
            return;
        if (!exists && retiring is { } retired && retired.Remove(element!) && (unheard is not { } refusedBefore || !refusedBefore.Contains(element!)))
            return;
        try
        {
            evaluating.Listen(element);
            if (unheard is { } heardAgain && heardAgain.Remove(element!) && exists)
                turn.Enter(new(elementReheard, element, heededAlways));
        }
        catch (Exception ex)
        {
            KeepOrReport(ref thrown, ex);
            (unheard ??= new(ReferenceEqualityComparer.Instance)).Add(element!);
        }
    }

    /// <summary>
    /// Marks a place taken out of the memberships as having left them, taking its fault out of the operation fault and gathering its element where it was a member, with the lock held
    /// </summary>
    void Leave(PrefixWeightedSequenceNode<Place> node, ref ChangedElements<TElement> oldItems, ref FaultList? faultList, ref ExceptionDispatchInfo? thrown)
    {
        Interlocked.Or(ref WordOf(node), left);
        if (faults is { } known && known.Remove(node, out var fault))
        {
            faultList ??= new FaultList(OwnOperationFault);
            faultList.RemoveOccurrence(node);
        }
        if (node.Weight == 1)
            oldItems.Add(node.Item.Element);
    }

    /// <summary>
    /// Lets go of what the query keeps of an occurrence which has left the memberships: an occurrence of an element kept as a unit is taken out of the unit, whose word moves to the next of its places where it was this one's, and the unit is let go of and its element stopped listening to once no occurrence of it is left; what letting go throws is kept
    /// </summary>
    void LetGo(PrefixWeightedSequenceNode<Place> node, ref ExceptionDispatchInfo? thrown)
    {
        var evaluating = Listener;
        var element = node.Item.Element;
        if (!KeepsUnit(element))
        {
            SettleOwed(node);
            try
            {
                evaluating.Forget(node);
            }
            catch (Exception ex)
            {
                KeepOrReport(ref thrown, ex);
            }
            return;
        }
        if (listenedTo is not { } elements)
            return;
        ref var nodes = ref CollectionsMarshal.GetValueRefOrNullRef(elements, (object)element!);
        if (Unsafe.IsNullRef(ref nodes) || nodes.Count == 0)
            return;
        var carried = ReferenceEquals(nodes[0], node);
        nodes.Remove(node);
        if (nodes.Count != 0)
        {
            if (carried)
            {
                ref var next = ref nodes[0].ItemReference;
                Volatile.Write(ref next.Word, Volatile.Read(ref next.Word) & placeBits | Volatile.Read(ref WordOf(node)) & ~placeBits);
                next.Arrival = node.Item.Arrival;
            }
            return;
        }
        elements.Remove(element!);
        SettleOwed(element!);
        try
        {
            evaluating.Forget(element!);
        }
        catch (Exception ex)
        {
            KeepOrReport(ref thrown, ex);
        }
        if (unheard is { } refused && refused.Remove(element!))
            return;
        try
        {
            evaluating.StopListening(element);
        }
        catch (Exception ex)
        {
            OwedInterrupts.Leaf((heard: stillHeard ??= new(), element: (object)element!), static hearing => hearing.heard.AddOrUpdate(hearing.element, hearing.element));
            KeepOrReport(ref thrown, ex);
        }
    }

    void IObservableQueryDependent.OnDependencyCollectionChanged(ObservableQuerySubscription subscription, NotifyCollectionChangedEventArgs e)
    {
        var number = DeliveringNumber;
        if (Volatile.Read(ref released))
            return;
        if (number != 0 && number <= heardNumber)
            return;
        if ((number == 0 || number == heardNumber + 1) && e.Action != NotifyCollectionChangedAction.Reset && !Volatile.Read(ref outOfStep) && Fits(e))
        {
            if (number != 0)
                heardNumber = number;
            turn.Enter(new(sourceChanged, sourceChange: e));
            return;
        }
        TElement[] copy;
        using (HoldChangesOf(source))
        {
            copy = CopySource();
            heardNumber = source.ContentsNumber;
        }
        heardCount = copy.Length;
        turn.Enter(new(sourceChanged, sourceChange: new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Reset), copy: copy));
    }

    void IObservableQueryDependent.OnDependencyPropertyChanged(ObservableQuerySubscription subscription, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(OperationFault) && !Volatile.Read(ref released))
            turn.Enter(new(sourceFaulted, fault: source.OperationFault));
    }

    protected override void OnInitialization() =>
        turn.Enter(new(firstRead));

    void IElementListenerOwner.SenderChanged(object sender, long wanted) =>
        EnterElementChange(senderChanged, sender, wanted);

    void IElementListenerOwner.SharedChanged(long wanted) =>
        turn.Enter(new(sharedChanged, null, wanted));

    /// <summary>
    /// Stops listening to every element and lets go of what each occurrence is observed apart by, past what any of them throws, the first exception being kept
    /// </summary>
    void StopListeningToAll(ref ExceptionDispatchInfo? thrown)
    {
        var evaluating = Listener;
        for (var node = memberships.FirstNode; node is not null; node = memberships.Next(node))
            if (!KeepsUnit(node.Item.Element))
                try
                {
                    evaluating.Forget(node);
                }
                catch (Exception ex)
                {
                    KeepOrReport(ref thrown, ex);
                }
        if (listenedTo is { } elements)
        {
            foreach (var element in elements.Keys)
            {
                try
                {
                    evaluating.Forget(element);
                }
                catch (Exception ex)
                {
                    KeepOrReport(ref thrown, ex);
                }
                if (unheard is not { } refused || !refused.Contains(element))
                    try
                    {
                        evaluating.StopListening((TElement)element);
                    }
                    catch (Exception ex)
                    {
                        OwedInterrupts.Leaf((heard: stillHeard ??= new(), element: (object)element), static hearing => hearing.heard.AddOrUpdate(hearing.element, hearing.element));
                        KeepOrReport(ref thrown, ex);
                    }
            }
            elements.Clear();
        }
        StopListeningToRetired(ref thrown);
        unheard?.Clear();
        faults?.Clear();
    }

    void IQueryTurnTaker<TurnChange>.ReportLoop(int generations)
    {
        ReportHandlerLoop(generations);
    }

    bool IQueryTurnTaker<TurnChange>.IsCutShort(TurnChange change, Exception exception) =>
        change.Kind != firstRead && (change.Kind == release ? exception is ThreadInterruptedException : CutHearing(sourceSubscription, exception));

    void IQueryTurnTaker<TurnChange>.OweRest(TurnChange change, Exception exception)
    {
        if (change.Kind != release)
        {
            source.OweWhole(sourceSubscription!, exception);
            return;
        }
        OwedInterrupts.Owe(exception);
        collectionObserver.Engine.Owed.Owe(this, () => turn.Enter(new(release)));
    }

    void IQueryTurnTaker<TurnChange>.ReportUncaught(Exception exception) =>
        Report(exception, ObserverFaultKind.LibraryDefect);

    void IQueryTurnTaker<TurnChange>.Take(TurnChange change) =>
        TakeKeepingRaiseThrown(takeCore ??= TakeCore, change);

    bool IQueryTurnTaker<TurnChange>.ThrowsToCaller(TurnChange change) =>
        change.Kind is release or firstRead;

    /// <summary>
    /// The take itself, delegated to once so that taking allocates no delegate
    /// </summary>
    Action<TurnChange>? takeCore;

    void TakeCore(TurnChange change)
    {
        if (change.Kind == release)
        {
            TakesForCall = true;
            try
            {
                TakeRelease();
            }
            finally
            {
                TakesForCall = false;
            }
            return;
        }
        if (change.Kind == firstRead)
        {
            try
            {
                TakeFirstRead();
            }
            finally
            {
                EndTake();
                ReportOwed();
            }
            return;
        }
        if (released)
            return;
        if (change.Kind == everythingTold)
        {
            AnnounceEverythingTold((ObservableQuerySubscription)change.Target!);
            return;
        }
        try
        {
            TakeOwed();
            TakeChange(change);
        }
        finally
        {
            EndTake();
            ReportOwed();
        }
    }

    private protected override bool HasTurn =>
        turn.IsHeldByCurrentThread;

    private protected override void HaveEverythingToldAnnounced(ObservableQuerySubscription subscription) =>
        turn.Enter(new(everythingTold, subscription));

    /// <summary>
    /// Has the listener let go of what no unit holds any more, once a take has committed
    /// </summary>
    void EndTake()
    {
        if (!released)
            listener?.EndTake();
    }

    /// <summary>
    /// Takes a change which is neither the query's first read nor its release
    /// </summary>
    void TakeChange(TurnChange change)
    {
        if (released)
            return;
        switch (change.Kind)
        {
            case elementChanged:
            case senderChanged:
            case elementReheard:
                TakeElementChange(change.Kind, change.Target!, change.Wanted);
                break;
            case sharedChanged:
                TakeSharedChange(change.Wanted);
                break;
            case sourceChanged:
                if (change.Copy is null)
                {
                    if (Volatile.Read(ref outOfStep))
                        break;
                    if (!FitsHeld(change.SourceChange!, memberships.Count))
                    {
                        Volatile.Write(ref outOfStep, true);
                        Interlocked.MemoryBarrier();
                        var shown = ReportOutOfStep();
                        using (BeginCommit())
                        using (ObservedLock.Enter(access, this, LockKind.Access))
                            if (!released)
                                ExchangeOwedWithAccess(null, shown);
                        break;
                    }
                }
                else
                    Volatile.Write(ref outOfStep, false);
                TakeSourceChange(change.SourceChange!, change.Copy);
                break;
            case sourceFaulted:
                using (BeginCommit())
                using (ObservedLock.Enter(access, this, LockKind.Access))
                    InheritOperationFault(change.Fault);
                break;
            case unitChanged:
                TakeUnitChanged(change.Target!);
                break;
            case targetChanged:
                TakeTargetChange(change.Target!, change.Wanted);
                break;
        }
    }

    /// <summary>
    /// Takes a change an element announced, or the element's being heard again, for its unit, unless the unit is observed apart, whose observation takes it, or its predicate does not read the member changed; an object which is not one of the elements, and is not one the query could not stop listening to, is taken as another sender, for which every unit is evaluated again, warning the observer's logger the first time
    /// </summary>
    void TakeElementChange(int kind, object element, long wanted)
    {
        if (listenedTo is not { } elements || !elements.TryGetValue(element, out var nodes) || nodes.Count == 0)
        {
            Listener.MarkRemakes(element, null);
            if (kind == senderChanged && (stillHeard is not { } heard || !heard.TryGetValue(element, out _)))
            {
                if (Interlocked.Exchange(ref warnedOfAnotherSender, 1) == 0)
                    collectionObserver.WarnElementChangeAnnouncedByAnotherSender(ToString(), element.GetType());
                TakeSharedChange(heededAlways);
            }
            return;
        }
        var evaluating = Listener;
        evaluating.MarkRemakes(element, element);
        var node = nodes[0];
        if (!IsPlaced(node) || evaluating.IsObservedApart(element) || !evaluating.Heeds(element, ref WordOf(node), wanted))
            return;
        TakeUnit(node);
    }

    /// <summary>
    /// Takes the query's first read, holding the source's change lock only to copy it, read its number and fault and subscribe to it; then each occurrence is given its place, listened to and evaluated, with no lock held, and every place committed at once, the query having nothing to announce to yet. Where reading throws, the query lets go of everything it took and is released
    /// </summary>
    void TakeFirstRead()
    {
        IReadOnlyList<TElement> copy;
        TElement[]? rented;
        Exception? sourceFault;
        using (HoldChangesOf(source))
        {
            copy = CopySourceForRead(out rented);
            heardNumber = source.ContentsNumber;
            heardCount = copy.Count;
            sourceFault = source.OperationFault;
            sourceSubscription = source.SubscribeDependent(this);
        }
        try
        {
            ExceptionDispatchInfo? refused = null;
            FaultList? faultList = null;
            if (!isValueType && copy.Count > 0)
                listenedTo ??= new(copy.Count, ReferenceEqualityComparer.Instance);
            var first = PlaceArrivals(0, copy, null, ref faultList, ref refused);
            refused?.Throw();
            using (ObservedLock.Enter(access, this, LockKind.Access))
            {
                count = CommitArrivals(first, copy.Count, null);
                OperationFault = faultList?.Fault;
                InheritOperationFault(sourceFault);
            }
        }
        catch
        {
            released = true;
            ExceptionDispatchInfo? alsoThrown = null;
            StopListeningToAll(ref alsoThrown);
            try
            {
                Listener.Release();
            }
            catch (Exception ex)
            {
                Keep(ref alsoThrown, ex);
            }
            source.UnsubscribeDependent(sourceSubscription);
            if (alsoThrown is not null)
                Report(alsoThrown.SourceException, ObserverFaultKind.LibraryDefect);
            throw;
        }
        finally
        {
            if (rented is not null)
            {
                Array.Clear(rented, 0, copy.Count);
                RentedArrays.Return(rented);
            }
        }
    }

    /// <summary>
    /// Makes the places of occurrences which have arrived members where their evaluations yielded membership, and patches what the specified changed elements gather, with the lock held; yields how many became members
    /// </summary>
    int CommitArrivals(PrefixWeightedSequenceNode<Place>? first, int arrivals, List<TElement>? added)
    {
        var members = 0;
        var node = first;
        for (var i = 0; i < arrivals && node is not null; ++i, node = memberships.Next(node))
        {
            ref var word = ref WordOf(node);
            if ((Volatile.Read(ref word) & arrivingMember) == 0)
                continue;
            Interlocked.And(ref word, ~arrivingMember);
            memberships.SetWeight(node, 1);
            added?.Add(node.Item.Element);
            ++members;
        }
        return members;
    }

    /// <summary>
    /// Inserts occurrences arriving at the specified index among the memberships as non-members, which no reader counts, a chunk at a time, and then, one at a time with no lock held, listens to each one's element and evaluates the predicate for it, marking in its word whether it is to be a member and recording its fault; yields the first place inserted. What listening throws is kept
    /// </summary>
    PrefixWeightedSequenceNode<Place>? PlaceArrivals(int index, IReadOnlyList<TElement> elements, Exception? faultedBy, ref FaultList? faultList, ref ExceptionDispatchInfo? refused)
    {
        PrefixWeightedSequenceNode<Place>? first = null;
        var arrivals = new Arrivals(elements) { FirstArrival = Listener.ReserveArrivals(elements.Count) };
        for (var placed = 0; placed < elements.Count && !released;)
        {
            arrivals.Offset = placed;
            arrivals.Length = Math.Min(elements.Count - placed, placementChunk);
            PrefixWeightedSequenceNode<Place>[] nodes;
            using (ObservedLock.Enter(access, this, LockKind.Access))
                nodes = memberships.InsertRange(index + placed, arrivals);
            first ??= nodes.Length > 0 ? nodes[0] : null;
            for (var i = 0; i < nodes.Length && !released; ++i)
                EvaluateArrival(nodes[i], faultedBy, ref faultList, ref refused);
            placed += nodes.Length;
        }
        return first;
    }

    /// <summary>
    /// Inserts one occurrence arriving at the specified index among the memberships as a non-member, and then listens to its element and evaluates the predicate for it with no lock held, as <see cref="PlaceArrivals"/> does for several
    /// </summary>
    PrefixWeightedSequenceNode<Place> PlaceArrival(int index, TElement element, Exception? faultedBy, ref FaultList? faultList, ref ExceptionDispatchInfo? refused)
    {
        PrefixWeightedSequenceNode<Place> node;
        using (ObservedLock.Enter(access, this, LockKind.Access))
            node = memberships.Insert(index, new Place(element, Listener.NextArrival()), 0);
        EvaluateArrival(node, faultedBy, ref faultList, ref refused);
        return node;
    }

    /// <summary>
    /// Listens to an arriving place's element and evaluates the predicate for it with no lock held, marking in its word whether it is to be a member and recording its fault; a place whose element's unit is kept already is evaluated for not at all, and takes what the unit last committed, membership and fault, instead
    /// </summary>
    void EvaluateArrival(PrefixWeightedSequenceNode<Place> node, Exception? faultedBy, ref FaultList? faultList, ref ExceptionDispatchInfo? refused)
    {
        Keep(node, out var joined, ref refused);
        bool result;
        Exception? fault;
        if (joined)
        {
            var unitNode = listenedTo![node.Item.Element!][0];
            result = unitNode.Weight == 1 || (Volatile.Read(ref WordOf(unitNode)) & arrivingMember) != 0;
            fault = null;
            faults?.TryGetValue(unitNode, out fault);
        }
        else
            try
            {
                var element = node.Item.Element;
                result = Listener.EvaluateArriving(element, KeepsUnit(element) ? element! : node, ref WordOf(node), out fault);
            }
            catch (ThreadInterruptedException ex) when (OwedInterrupts.Owe(ex))
            {
                fault = ex;
                result = false;
            }
            catch (Exception ex) when (ex is not ThreadAbortException)
            {
                var element = node.Item.Element;
                var made = (owedUnits ??= new()).Owe(KeepsUnit(element) ? element! : node, element, ex, out var shown);
                faultList ??= faultedBy is null ? new FaultList() : new FaultList(faultedBy);
                if (shown is not null)
                    faultList.Remove(shown);
                faultList.Add(made);
                fault = null;
                result = false;
            }
        if (OwedInterrupts.IsInterrupt(fault))
            (owedUnits ??= new()).OweInterrupted(KeepsUnit(node.Item.Element) ? node.Item.Element! : node);
        if (fault is null && result)
            Interlocked.Or(ref WordOf(node), arrivingMember);
        else if (fault is not null)
        {
            (faults ??= [])[node] = fault;
            (faultList ??= faultedBy is null ? new FaultList() : new FaultList(faultedBy)).Add(new EvaluationFaultException(node.Item.Element, fault, node));
        }
    }

    /// <summary>
    /// Takes the query's release: every element is stopped listening to and every unit let go of, the listener's state with them, and the query's subscription to its source taken off, each past what the others throw
    /// </summary>
    void TakeRelease()
    {
        released = true;
        ExceptionDispatchInfo? thrown = null;
        using (ObservedLock.Enter(access, this, LockKind.Access))
        {
            StopListeningToAll(ref thrown);
            enumerationSnapshot = null;
            enumerationSnapshotShared = false;
        }
        try
        {
            if (changeTaking is { } taking)
            {
                changeTaking = null;
                Listener.EndRun(taking);
            }
            Listener.Release();
        }
        catch (Exception ex)
        {
            KeepOrReport(ref thrown, ex);
        }
        if (sourceSubscription is { } subscription)
            source.UnsubscribeDependent(subscription);
        thrown?.Throw();
    }

    /// <summary>
    /// Takes a change of what the predicate shares: each unit the change asks of, by <paramref name="wanted"/>, is evaluated in the order the predicate was first evaluated for them, which is the order an observation of each would announce in, and committed just after it is evaluated, before the next is evaluated
    /// </summary>
    void TakeSharedChange(long wanted)
    {
        var listening = Listener;
        if (!listening.BeginScan(wanted))
            return;
        try
        {
            TakeSharedChangeScanned(wanted);
        }
        finally
        {
            listening.EndScan();
        }
    }

    void TakeSharedChangeScanned(long wanted)
    {
        if (memberships.Count == 0)
            return;
        var placeCount = memberships.Count;
        var unitCount = 0;
        var units = RentedArrays.Rent<PrefixWeightedSequenceNode<Place>>(placeCount);
        var order = RentedArrays.Rent<long>(placeCount);
        SharedChangeSeams.Rented?.Invoke(this, units, order);
        ExceptionDispatchInfo? thrown = null;
        try
        {
            var i = 0;
            var isInOrder = true;
            var last = long.MinValue;
            var evaluating = Listener;
            for (var node = memberships.FirstNode; node is not null; node = memberships.Next(node))
            {
                if (KeepsUnit(node.Item.Element) && listenedTo is { } elements && elements.TryGetValue(node.Item.Element!, out var nodes) && nodes.Count > 0 && !ReferenceEquals(nodes[0], node))
                    continue;
                var arrival = node.Item.Arrival;
                if (arrival < last)
                    isInOrder = false;
                last = arrival;
                units[i] = node;
                order[i++] = arrival;
            }
            unitCount = i;
            if (!isInOrder)
                Array.Sort(order, units, 0, unitCount);
            for (i = 0; i < unitCount && !released; ++i)
            {
                var node = units[i];
                if (!IsPlaced(node) || !evaluating.Wants(KeepsUnit(node.Item.Element) ? node.Item.Element! : node, ref WordOf(node), wanted))
                    continue;
                try
                {
                    TakeUnit(node);
                }
                catch (Exception ex)
                {
                    KeepOrReport(ref thrown, ex);
                }
            }
        }
        finally
        {
            Array.Clear(units, 0, unitCount);
            RentedArrays.Return(units);
            RentedArrays.Return(order);
        }
        thrown?.Throw();
    }

    /// <summary>
    /// Takes a change of the source, or a copy of it the hearing thread made: the occurrences which arrive are given their places as non-members, listened to and evaluated with no lock held, and then one commit takes the occurrences which leave out of the memberships, makes the arrivals members where they are and announces the change; what each occurrence which left was is let go of after the commit
    /// </summary>
    void TakeSourceChange(NotifyCollectionChangedEventArgs e, TElement[]? copy)
    {
        ExceptionDispatchInfo? thrown = null;
        PrefixWeightedSequenceNode<Place>? leavingOne = null;
        PrefixWeightedSequenceNode<Place>[]? leaving = null;
        switch (e.Action)
        {
            case NotifyCollectionChangedAction.Reset:
            {
                var oldCount = memberships.Count;
                RetireUnits(ref thrown);
                FaultList? faultList = null;
                var first = copy!.Length == 0 ? null : PlaceArrivals(oldCount, copy, null, ref faultList, ref thrown);
                using (BeginCommit())
                using (ObservedLock.Enter(access, this, LockKind.Access))
                {
                    if (released)
                        break;
                    cursorNode = null;
                    leaving = oldCount == 0 ? [] : memberships.RemoveRange(0, oldCount);
                    foreach (var node in leaving)
                    {
                        Interlocked.Or(ref WordOf(node), left);
                        faults?.Remove(node);
                    }
                    enumerationSnapshot = null;
                    enumerationSnapshotShared = false;
                    count = CommitArrivals(first, copy.Length, null);
                    OperationFault = faultList?.Fault;
                    OnCollectionChanged(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Reset));
                }
                break;
            }
            case NotifyCollectionChangedAction.Add:
            case NotifyCollectionChangedAction.Replace:
            case NotifyCollectionChangedAction.Remove:
            {
                var oldCount = e.OldItems?.Count ?? 0;
                var newCount = e.NewItems?.Count ?? 0;
                var oldStart = e.OldStartingIndex;
                var newStart = e.NewStartingIndex;
                FaultList? faultList = null;
                PrefixWeightedSequenceNode<Place>? first = null;
                if (newCount > 0)
                {
                    var arrivalIndex = oldCount > 0 ? oldStart + oldCount : newStart;
                    first = newCount == 1 ? PlaceArrival(arrivalIndex, (TElement)e.NewItems![0]!, OwnOperationFault, ref faultList, ref thrown) : PlaceArrivals(arrivalIndex, e.NewItems!.Cast<TElement>().ToArray(), OwnOperationFault, ref faultList, ref thrown);
                }
                using (BeginCommit())
                using (ObservedLock.Enter(access, this, LockKind.Access))
                {
                    if (released)
                        break;
                    cursorNode = null;
                    var oldItems = new ChangedElements<TElement>();
                    if (oldCount == 1)
                    {
                        leavingOne = memberships.RemoveAt(oldStart);
                        Leave(leavingOne, ref oldItems, ref faultList, ref thrown);
                    }
                    else if (oldCount > 1)
                    {
                        leaving = memberships.RemoveRange(oldStart, oldCount);
                        foreach (var leftNode in leaving)
                            Leave(leftNode, ref oldItems, ref faultList, ref thrown);
                    }
                    var newItems = new ChangedElements<TElement>();
                    var node = first;
                    for (var i = 0; i < newCount && node is not null; ++i, node = memberships.Next(node))
                    {
                        ref var word = ref WordOf(node);
                        if ((Volatile.Read(ref word) & arrivingMember) == 0)
                            continue;
                        Interlocked.And(ref word, ~arrivingMember);
                        memberships.SetWeight(node, 1);
                        newItems.Add(node.Item.Element);
                    }
                    NotifyCollectionChangedEventArgs? eventArgs = null;
                    if (newItems.Count > 0)
                    {
                        var translatedIndex = memberships.PrefixWeightBefore(newStart);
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
                        var translatedIndex = memberships.PrefixWeightBefore(oldStart);
                        eventArgs = oldItems.ToRemoval(translatedIndex);
                        if (TryBeginEnumerationSnapshotPatchWithAccess(out var snapshot))
                            snapshot.RemoveRange(translatedIndex, oldItems.Count);
                    }
                    if (faultList is not null)
                        OperationFault = faultList.Fault;
                    if (eventArgs is not null)
                    {
                        count += newItems.Count - oldItems.Count;
                        OnCollectionChanged(eventArgs);
                    }
                    else if (newCount > 0 || oldCount > 0)
                        AnnounceCountOfUnobservedChange();
                }
                break;
            }
            case NotifyCollectionChangedAction.Move:
                if (e.OldItems is not { Count: > 0 } moved)
                    break;
                using (BeginCommit())
                using (ObservedLock.Enter(access, this, LockKind.Access))
                {
                    if (released)
                        break;
                    cursorNode = null;
                    var oldStartingIndex = memberships.PrefixWeightBefore(e.OldStartingIndex);
                    var movedItems = new ChangedElements<TElement>();
                    var movedNode = memberships.NodeAt(e.OldStartingIndex);
                    for (var i = 0; i < moved.Count && movedNode is not null; ++i)
                    {
                        if (movedNode.Weight == 1)
                            movedItems.Add(movedNode.Item.Element);
                        movedNode = memberships.Next(movedNode);
                    }
                    memberships.MoveRange(e.OldStartingIndex, e.NewStartingIndex, moved.Count);
                    var newStartingIndex = memberships.PrefixWeightBefore(e.NewStartingIndex);
                    if (oldStartingIndex != newStartingIndex && movedItems.Count > 0)
                    {
                        if (TryBeginEnumerationSnapshotPatchWithAccess(out var snapshot))
                        {
                            snapshot.RemoveRange(oldStartingIndex, movedItems.Count);
                            movedItems.InsertInto(snapshot, newStartingIndex);
                        }
                        OnCollectionChanged(movedItems.ToMove(newStartingIndex, oldStartingIndex));
                    }
                }
                break;
            default:
                throw new NotSupportedException($"collection changed action {e.Action} is not supported");
        }
        if (leavingOne is not null)
            LetGo(leavingOne, ref thrown);
        if (leaving is not null)
            foreach (var node in leaving)
                LetGo(node, ref thrown);
        StopListeningToRetired(ref thrown);
        if (e.Action == NotifyCollectionChangedAction.Replace && !released)
            TakeReplacedByThemselves(e.OldItems!, e.NewItems!, ref thrown);
        thrown?.Throw();
    }

    /// <summary>
    /// Lets go of the unit of every element listened to as a reset of the source begins, the reset's elements arriving as units of their own, and keeps the elements as retiring until the reset is committed, so that one it brings back is listened to still
    /// </summary>
    void RetireUnits(ref ExceptionDispatchInfo? thrown)
    {
        if (listenedTo is not { Count: > 0 } elements)
            return;
        var evaluating = Listener;
        owedUnits?.Clear();
        var retired = retiring ??= new(ReferenceEqualityComparer.Instance);
        foreach (var element in elements.Keys)
        {
            retired.Add(element);
            try
            {
                evaluating.Forget(element);
            }
            catch (Exception ex)
            {
                KeepOrReport(ref thrown, ex);
            }
        }
        elements.Clear();
    }

    /// <summary>
    /// Stops listening to each element listened to before a reset of the source which the reset did not bring back, once it is committed
    /// </summary>
    void StopListeningToRetired(ref ExceptionDispatchInfo? thrown)
    {
        if (retiring is not { Count: > 0 } retired)
            return;
        var evaluating = Listener;
        foreach (var element in retired)
        {
            if (unheard is { } refused && refused.Remove(element))
                continue;
            try
            {
                evaluating.StopListening((TElement)element);
            }
            catch (Exception ex)
            {
                OwedInterrupts.Leaf((heard: stillHeard ??= new(), element: (object)element), static hearing => hearing.heard.AddOrUpdate(hearing.element, hearing.element));
                KeepOrReport(ref thrown, ex);
            }
        }
        retired.Clear();
    }

    /// <summary>
    /// Evaluates again, with the pins it has, the unit of each element a replacement put where it already was, once the replacement is committed, the element never having left
    /// </summary>
    void TakeReplacedByThemselves(IList oldItems, IList newItems, ref ExceptionDispatchInfo? thrown)
    {
        if (listenedTo is not { } elements)
            return;
        var evaluating = Listener;
        List<object>? taken = null;
        for (int i = 0, ii = Math.Min(oldItems.Count, newItems.Count); i < ii && !released; ++i)
        {
            if (oldItems[i] is not TElement element || !ReferenceEquals(element, newItems[i]) || !KeepsUnit(element) || !elements.TryGetValue(element!, out var nodes) || nodes.Count == 0 || taken is not null && taken.Contains(element!))
                continue;
            (taken ??= []).Add(element!);
            try
            {
                TakeUnit(nodes[0]);
            }
            catch (Exception ex)
            {
                KeepOrReport(ref thrown, ex);
            }
        }
    }

    /// <summary>
    /// Evaluates the predicate for a unit with no lock held, given the place which carries its word, and commits what it yields to each of its places in turn where their membership or fault changed: a change the evaluation causes of the unit's own element is taken as one it asked for itself, for which it is evaluated again, until it settles as an observation's evaluation would, the unit being held as faulted where it never does; an evaluation which reaches beyond the element builds an observation, by which the unit is observed apart from then on; one an interrupt of the thread ended commits nothing, the unit keeping what it last committed and being evaluated again in the query's next turn
    /// </summary>
    /// <summary>
    /// Records that a defect ended a unit's evaluation for a change with no answer, showing it in the query's own fault in a commit section of its own; nothing of the evaluation is committed, and the unit keeps what it last committed
    /// </summary>
    void Owe(object unit, object? element, Exception defect)
    {
        var made = (owedUnits ??= new()).Owe(unit, element, defect, out var shown);
        using (BeginCommit())
        using (ObservedLock.Enter(access, this, LockKind.Access))
            if (!released)
                ExchangeOwedWithAccess(shown, made);
    }

    /// <summary>
    /// Reports the units the take under way left owed an answer, one report for all of them, where it left any, and owes the observer a turn for any an interrupt left
    /// </summary>
    void ReportOwed()
    {
        if (owedUnits is not { Count: > 0 } owed)
            return;
        owed.OweTurn(collectionObserver.Engine.Owed, this, () => turn.Enter(new(owedTurn)));
        if (owed.TakeReport() is { } report)
            Report(report, ObserverFaultKind.LibraryDefect);
    }

    /// <summary>
    /// Records that a unit owed an answer has one or has left the query, no longer showing it in the query's own fault, in a commit section of its own
    /// </summary>
    void SettleOwed(object unit)
    {
        if (owedUnits?.Settle(unit) is not { } shown)
            return;
        using (BeginCommit())
        using (ObservedLock.Enter(access, this, LockKind.Access))
            if (!released)
                ExchangeOwedWithAccess(shown, null);
    }

    /// <summary>
    /// Evaluates again every unit a defect left with no answer, before the query takes anything else
    /// </summary>
    void TakeOwed()
    {
        collectionObserver.Engine.Owed.TryAgain();
        if (owedUnits is not { Count: > 0 } owed)
            return;
        foreach (var unit in owed.Units())
        {
            if (released)
                return;
            if (owed.IsLeft(unit))
                continue;
            var node = unit as PrefixWeightedSequenceNode<Place>;
            if (node is null && listenedTo is { } elements && elements.TryGetValue(unit, out var nodes) && nodes.Count > 0)
                node = nodes[0];
            if (node is null || !IsPlaced(node))
            {
                SettleOwed(unit);
                continue;
            }
            TakeUnit(node);
        }
    }

    void TakeUnit(PrefixWeightedSequenceNode<Place> node)
    {
        var evaluating = Listener;
        var taking = changeTaking ??= evaluating.BeginRun();
        var element = node.Item.Element;
        var unit = KeepsUnit(element) ? element! : (object)node;
        var wasApart = evaluating.IsObservedApart(unit);
        var rounds = 0;
        var first = wasApart ? 1 : EvaluationLine.NumberFor(evaluating, unit);
        while (true)
        {
            if (released || !IsPlaced(node))
                return;
            if (first + rounds > ObservableExpression.UnsettledEvaluationLimit)
            {
                Commit(node, false, evaluating.NeverSettled(element));
                return;
            }
            var change = evaluating.Begin(unit);
            taking.AskedByItself = false;
            taking.Requested = false;
            taking.RoundsAskedByItself = first - 1 + rounds;
            bool evaluated;
            Exception? fault;
            evaluatingElement = element;
            try
            {
                evaluated = evaluating.EvaluateChange(element, unit, taking, ref change, out fault);
            }
            catch (Exception ex) when (ex is not ThreadAbortException)
            {
                ElementListener<TElement, bool>.Discard(ref change);
                if (OwedInterrupts.Owe(ex))
                    (owedUnits ??= new()).OweInterrupted(unit);
                else
                    Owe(unit, element, ex);
                return;
            }
            catch
            {
                ElementListener<TElement, bool>.Discard(ref change);
                throw;
            }
            finally
            {
                evaluatingElement = null;
            }
            if (OwedInterrupts.IsInterrupt(fault))
            {
                ElementListener<TElement, bool>.Discard(ref change);
                (owedUnits ??= new()).OweInterrupted(unit);
                return;
            }
            var neverSettled = evaluating.NeverSettles(taking, change);
            if (neverSettled)
            {
                fault = evaluating.NeverSettled(element);
                evaluated = false;
            }
            var asked = taking.AskedByItself;
            if (asked && !neverSettled && !wasApart && change.Built is null && change.Apart is null)
            {
                ElementListener<TElement, bool>.Discard(ref change);
                ++rounds;
                continue;
            }
            if (!released && IsPlaced(node))
                evaluating.End(unit, ref WordOf(node), taking, ref change, ref evaluated, ref fault);
            else
                ElementListener<TElement, bool>.Discard(ref change);
            if (taking.Requested && !neverSettled && change.Built is null && change.Apart is null && !released && IsPlaced(node))
                continue;
            if (change.Apart is { } observed && !neverSettled)
                (fault, evaluated) = observed.Evaluation;
            Commit(node, fault is null && evaluated, fault);
            if (ElementListener<TElement, bool>.HasDecided(taking))
                evaluating.ReleaseDecidedAfterCommit(taking, unit, null);
            SettleOwed(unit);
            if (released || !asked && !taking.Requested)
                return;
            if (asked)
                ++rounds;
        }
    }

    /// <summary>
    /// Takes a change of something the units read through their links by evaluating again each unit reading it through a link the change concerns, as they stand when the change is taken
    /// </summary>
    void TakeTargetChange(object target, long links)
    {
        foreach (var unit in Listener.ReadersOf(target, links))
        {
            if (released)
                return;
            var node = unit as PrefixWeightedSequenceNode<Place>;
            if (node is null && listenedTo is { } elements && elements.TryGetValue(unit, out var nodes) && nodes.Count > 0)
                node = nodes[0];
            if (node is not null && IsPlaced(node))
                TakeUnit(node);
        }
    }

    /// <summary>
    /// Takes what the observation of a unit observed apart now evaluates to, as the observation announces it, committing it to each of the unit's places in turn
    /// </summary>
    void TakeUnitChanged(object unit)
    {
        var node = unit as PrefixWeightedSequenceNode<Place>;
        if (node is null && listenedTo is { } elements && elements.TryGetValue(unit, out var nodes) && nodes.Count > 0)
            node = nodes[0];
        if (node is null || !IsPlaced(node) || Listener.Begin(unit).Apart is not { } observation)
            return;
        var (fault, result) = observation.Evaluation;
        if (OwedInterrupts.IsInterrupt(fault))
            (owedUnits ??= new()).OweInterrupted(unit);
        else
            Commit(node, fault is null && result, fault);
    }

    /// <summary>
    /// Commits the membership and fault an evaluation of a unit yielded, given the place which carries its word, to each of the unit's places in turn whose membership or fault differs, each in a commit section of its own; the first of those sections takes the fault for every place of the unit at once, the fault being the unit's
    /// </summary>
    void Commit(PrefixWeightedSequenceNode<Place> node, bool member, Exception? fault)
    {
        Exception? oldFault = null;
        faults?.TryGetValue(node, out oldFault);
        var faultTaken = IsSameFault(oldFault, fault);
        var weight = member ? 1 : 0;
        if (!KeepsUnit(node.Item.Element) || listenedTo is not { } elements || !elements.TryGetValue(node.Item.Element!, out var nodes) || nodes.Count < 2)
        {
            if (weight == node.Weight && faultTaken)
                return;
            using (BeginCommit())
            using (ObservedLock.Enter(access, this, LockKind.Access))
            {
                if (released || !IsPlaced(node))
                    return;
                TakeFaultWithAccess(node, fault);
                FlipMembershipWithAccess(node, member);
            }
            return;
        }
        for (var i = 0; i < nodes.Count; ++i)
        {
            var occurrence = nodes[i];
            if (weight == occurrence.Weight && faultTaken || !IsPlaced(occurrence))
                continue;
            using (BeginCommit())
            using (ObservedLock.Enter(access, this, LockKind.Access))
            {
                if (released)
                    return;
                if (!faultTaken)
                {
                    TakeUnitFaultWithAccess(nodes, fault);
                    faultTaken = true;
                }
                if (IsPlaced(occurrence))
                    FlipMembershipWithAccess(occurrence, member);
            }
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
            faultList.RemoveOccurrence(node);
        if (newFault is not null)
            faultList.Add(new EvaluationFaultException(node.Item.Element, newFault, node));
        var newOperationFault = faultList.Fault;
        if (newFault is null)
            faults!.Remove(node);
        else
            (faults ??= [])[node] = newFault;
        OperationFault = newOperationFault;
    }

    /// <summary>
    /// Takes the fault the predicate threw for a unit, or its having thrown none, for every place of the unit at once, as <see cref="TakeFaultWithAccess"/> does for one, setting the operation fault once
    /// </summary>
    void TakeUnitFaultWithAccess(NodeSet<Place> nodes, Exception? newFault)
    {
        FaultList? faultList = null;
        for (var i = 0; i < nodes.Count; ++i)
        {
            var node = nodes[i];
            if (!IsPlaced(node))
                continue;
            Exception? oldFault = null;
            faults?.TryGetValue(node, out oldFault);
            if (IsSameFault(oldFault, newFault))
                continue;
            faultList ??= new FaultList(OwnOperationFault);
            if (oldFault is not null)
                faultList.RemoveOccurrence(node);
            if (newFault is not null)
                faultList.Add(new EvaluationFaultException(node.Item.Element, newFault, node));
            if (newFault is null)
                faults!.Remove(node);
            else
                (faults ??= [])[node] = newFault;
        }
        if (faultList is not null)
            OperationFault = faultList.Fault;
    }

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

    public override string ToString() =>
        $"{source} matching {Predicate}";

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

    void IElementListenerOwner.UnitChanged(object unit) =>
        turn.Enter(new(unitChanged, unit));

    void IElementListenerOwner.TargetChanged(object target, long links) =>
        turn.Enter(new(targetChanged, target, links));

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

    /// <summary>
    /// Gets the word of a place, the one use made of the reference to a place where it is held
    /// </summary>
    static ref long WordOf(PrefixWeightedSequenceNode<Place> node) =>
        ref node.ItemReference.Word;
}
