namespace Epiforge.Extensions.Expressions.Observable.Query;

/// <summary>
/// A mapped view of a source whose selector reads nothing which can change but members of the element it is given and subexpressions which read nothing of the element, and which therefore listens to each element itself and evaluates the selector for the element which announced, keeping no observation of it
/// </summary>
/// <remarks>
/// An element which announces changes is one unit however many times it occurs, from the arrival of its first occurrence until its last leaves: the selector is evaluated for it once, an occurrence which arrives while it is kept takes what it last committed, and each occurrence is committed in turn as what the unit yields changes; the unit's word is its first projection's. Every change is taken in the query's turn, one at a time, on whichever thread has the turn: the selector is evaluated and its result compared with the one committed with no lock held, what changed is committed under the query's change lock and then its lock, and what the commit announces is raised once both are let go, before the next step begins. A change which finds the turn taken, by another thread or by this one further up its stack, is left for whoever has it
/// </remarks>
sealed class ObservableCollectionElementSelectQuery<TElement, TResult> :
    ObservableCollectionQuery<TResult>,
    IElementListenerOwner,
    IObservableQueryDependent,
    IQueryTurnTaker<ObservableCollectionElementSelectQuery<TElement, TResult>.TurnChange>
{
    /// <summary>
    /// What the query keeps of one occurrence of an element: what it publishes, when it arrived, or its unit did where it carries its unit's word, its place while it has one, and, where it carries its unit's word, the word in which the listener marks the operands the unit's last evaluation entered
    /// </summary>
    sealed class Projection(TElement element)
    {
        internal long Arrival;
        internal TResult CommittedResult = default!;
        internal readonly TElement Element = element;
        internal PrefixWeightedSequenceNode<Projection>? Node;
        internal long Word;
    }

    /// <summary>
    /// A change entered in the query's turn, whole from the moment it is heard: what it is, the element, unit or object read through links it concerns with what it asks of each unit, the source's change, a copy of the source the hearing thread made, or the source's fault the hearing thread read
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

    const int elementChanged = 0;
    /// <summary>
    /// A change of an element evaluated for already as it was tried at once, to be carried on with from that evaluation
    /// </summary>
    const int elementEvaluated = 10;
    const int elementReheard = 1;
    const int firstRead = 2;
    /// <summary>
    /// What the listener asks of every occurrence for a change of a member the selector reads outside every operand not always evaluated, or of an unnamed member, which every occurrence heeds
    /// </summary>
    const long heededAlways = -1;
    const int maximumEnumerationSnapshotPatches = 128;
    /// <summary>
    /// How many projections are placed into the positions at once, which keeps every array made to place them under the size the runtime puts on the large object heap
    /// </summary>
    const int placementChunk = 2048;
    static readonly bool isValueType = typeof(TElement).IsValueType;

    /// <summary>
    /// Whether a result can hold anything that could be disposed of, so that a projection publishes an instance of another's only where it is the very instance or the observer did not make it
    /// </summary>
    static readonly bool keepsResultsApart = DirectRemake.KeepsApart<TResult>();

    /// <summary>
    /// Whether a result can be or hold what an equal result does not stand for, so that results of a type which cannot are never looked at for it
    /// </summary>
    static readonly bool looksIntoResults = EqualResult.IsLookedInto(typeof(TResult));
    const int release = 3;
    const int sharedChanged = 5;
    const int sourceChanged = 6;
    const int sourceFaulted = 7;
    const int targetChanged = 9;
    const int unitChanged = 8;

    internal ObservableCollectionElementSelectQuery(CollectionObserver collectionObserver, ObservableCollectionQuery<TElement> source, Expression<Func<TElement, TResult>> selector, DirectEvaluator<TElement, TResult> evaluator) :
        base(collectionObserver)
    {
        this.source = source;
        Selector = selector;
        listener = new(collectionObserver, collectionObserver.Engine, selector, evaluator, this);
        turn = new(this, collectionObserver.Engine.Values);
    }

    readonly object access = new();
    /// <summary>
    /// What the selector is evaluated with for a change, held for as long as the query is and touched only by the thread which has the turn
    /// </summary>
    ElementListener<TElement, TResult>.Taking? changeTaking;
    int cursorIndex = -1;
    PrefixWeightedSequenceNode<Projection>? cursorNode;
    List<TResult>? enumerationSnapshot;
    int enumerationSnapshotPatches;
    bool enumerationSnapshotShared;
    /// <summary>
    /// What the evaluation of a change tried at once yielded, and the comparison of it with the result committed where one was made, which the take carrying on from it takes; only touched by the thread which has the turn
    /// </summary>
    (TResult Result, Exception? Fault, ExceptionDispatchInfo? Threw, bool IsCompared, bool IsEqual, ExceptionDispatchInfo? ComparingThrew) evaluatedAtOnce;
    /// <summary>
    /// The element the thread which has the turn is evaluating the selector for a change of, so that a change of it which that evaluation causes is taken as one it asked for itself
    /// </summary>
    object? evaluatingElement;
    /// <summary>
    /// The fault of each projection whose element the selector threw for, made with the first of them
    /// </summary>
    Dictionary<Projection, Exception>? faults;
    /// <summary>
    /// The places of each element the query keeps as one unit, in the order they arrived, by which a change it announces is traced to them and the first of which carries the word of the element's unit, made with the first of them
    /// </summary>
    Dictionary<object, NodeSet<Projection>>? followed;
    /// <summary>
    /// How many places the query will hold once every change of the source entered so far has been taken, which the thread hearing a change of the source tests the change's ranges against before it enters it
    /// </summary>
    int heardCount;
    /// <summary>
    /// The number of the last change of the source entered or copied, by which a change delivered out of the order the source made it is found
    /// </summary>
    long heardNumber;
    readonly ElementListener<TElement, TResult> listener;
    int liveEnumerations;
    readonly PrefixWeightedSequence<Projection> positions = new();
    bool released;
    /// <summary>
    /// Whether a take found what the query holds out of step with its source, in which case it follows no change of its source until a copy of it, made by the thread hearing the next, puts it right
    /// </summary>
    bool outOfStep;
    readonly EqualityComparer<TResult> resultComparer = EqualityComparer<TResult>.Default;
    /// <summary>
    /// The elements listened to before a reset of the source which the reset has yet to bring back, so that one it brings back is listened to still rather than again, and the rest are stopped listening to once it is committed; kept empty between resets, made with the first
    /// </summary>
    HashSet<object>? retiring;
    internal readonly Expression<Func<TElement, TResult>> Selector;
    readonly ObservableCollectionQuery<TElement> source;
    ObservableQuerySubscription? sourceSubscription;
    /// <summary>
    /// The units a defect of the library left with no answer, made by the first defect
    /// </summary>
    OwedUnits? owedUnits;
    readonly QueryTurn<TurnChange> turn;
    /// <summary>
    /// The elements whose occurrences are recorded but to which listening threw, listened to again as an occurrence of one next arrives, and not stopped listening to, as nothing was added
    /// </summary>
    HashSet<object>? unheard;

    internal override object? ElementBehind(TResult held, int? index)
    {
        using (ObservedLock.Enter(access, this, LockKind.Access))
            return ProjectedPositions.Behind(positions, held, index, static projection => projection.CommittedResult) is { } behind ? behind.Element : held;
    }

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

    /// <summary>
    /// Commits what the selector yielded for a unit, given the projection which carries its word, to each of the unit's projections in turn where its result or its fault changed, each in a commit section of its own, the first of which takes the fault for every projection of the unit at once, the fault being the unit's; the result was compared with the one committed with no lock held and is not compared again, and where comparing them threw, what was thrown is the unit's fault where the selector threw none, and the unit publishes the default of the result's type, as a faulted unit does; where the evaluation decided against a branch the unit holds something in, the unit lets go of it within the section of the last projection committed, since that commit ends the publication of what it held, or, where none is committed, once the projections are as they were, keeping what they still publish
    /// </summary>
    void Commit(Projection projection, TResult result, Exception? fault, bool equal, ExceptionDispatchInfo? comparingThrew, ElementListener<TElement, TResult>.Taking? releasing = null, object? unit = null)
    {
        if (comparingThrew is not null)
        {
            fault ??= comparingThrew.SourceException;
            result = default!;
            equal = false;
        }
        Exception? oldFault = null;
        faults?.TryGetValue(projection, out oldFault);
        var faultTaken = IsSameFault(oldFault, fault);
        if (!KeepsUnit(projection.Element) || followed is not { } elements || !elements.TryGetValue(projection.Element!, out var nodes) || nodes.Count < 2)
        {
            if (equal && faultTaken)
            {
                if (releasing is not null)
                    listener.ReleaseDecidedAfterCommit(releasing, unit!, projection.CommittedResult);
                return;
            }
            object? committed;
            using (BeginCommit())
            using (ObservedLock.Enter(access, this, LockKind.Access))
            {
                if (released || projection.Node is null)
                    return;
                TakeEvaluationWithAccess(projection, result, fault, equal);
                committed = projection.CommittedResult;
            }
            if (releasing is not null)
                listener.ReleaseDecidedAfterCommit(releasing, unit!, committed);
            return;
        }
        var last = -1;
        var takesFault = faultTaken;
        for (var i = 0; i < nodes.Count; ++i)
            if (!(equal && takesFault) && nodes[i].Item.Node is not null)
            {
                last = i;
                takesFault = true;
            }
        for (var i = 0; i < nodes.Count; ++i)
        {
            var occurrence = nodes[i].Item;
            if (equal && faultTaken || occurrence.Node is null)
                continue;
            object? committed;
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
                if (occurrence.Node is not null)
                    TakeEvaluationWithAccess(occurrence, result, fault, equal);
                committed = occurrence.CommittedResult;
            }
            if (i == last && releasing is not null)
            {
                listener.ReleaseDecidedAfterCommit(releasing, unit!, committed);
                releasing = null;
            }
        }
        if (releasing is not null)
            listener.ReleaseDecidedAfterCommit(releasing, unit!, projection.CommittedResult);
    }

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

    protected override bool Dispose(bool disposing)
    {
        if (disposing)
        {
            var removedFromCache = source.QueryDisposed(this);
            if (removedFromCache && !Volatile.Read(ref released))
            {
                Volatile.Write(ref released, true);
                turn.Enter(new(release));
                RemovedFromCache();
            }
            return removedFromCache;
        }
        return true;
    }

    void IElementListenerOwner.ElementChanged(object element, long wanted) =>
        EnterElementChange(element, wanted);

    void IElementListenerOwner.ElementReheard(object element) =>
        turn.Enter(new(elementReheard, element, heededAlways));

    void EnumerationEnded() =>
        Interlocked.Decrement(ref liveEnumerations);

    /// <summary>
    /// Enters a change of an element, unless the thread which has the turn is evaluating the selector for that element for a change, in which case the evaluation is noted as having asked for another of itself, as an observation's evaluation would be
    /// </summary>
    void EnterElementChange(object element, long wanted)
    {
        if (Volatile.Read(ref released))
            return;
        if (evaluatingElement is { } evaluating && ReferenceEquals(evaluating, element) && turn.IsHeldByCurrentThread)
        {
            changeTaking!.AskedByItself = true;
            return;
        }
        turn.Enter(new(elementChanged, element, wanted), true);
    }

    /// <summary>
    /// Rebuilds the operation fault around a change to one occurrence's fault: the operation fault counts faults per occurrence, so one entry for the element is taken out for the occurrence's old fault and one put in for its new fault, leaving the entries of the element's other occurrences, and where comparing elements throws, the entry wrapping the occurrence's old fault is taken out instead and what was thrown is kept until the change ends, so that the change is still taken
    /// </summary>
    Exception? ExchangeOccurrenceFaultWithAccess(Projection projection, Exception? oldFault, Exception? newFault)
    {
        var faultList = new FaultList(OwnOperationFault);
        if (oldFault is not null)
            faultList.RemoveOccurrence(projection);
        if (newFault is not null)
            faultList.Add(new EvaluationFaultException(projection.Element, newFault, projection));
        return faultList.Fault;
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

    void InvalidateEnumerationSnapshotWithAccess()
    {
        enumerationSnapshot = null;
        enumerationSnapshotShared = false;
    }

    /// <summary>
    /// Determines whether the unit of a projection made the result it has, so that the observer will dispose of it as the unit lets go of it
    /// </summary>
    bool MadeByItsUnit(Projection projection) =>
        projection.CommittedResult is { } result && listener.Made(KeepsUnit(projection.Element) ? projection.Element! : projection, result);

    /// <summary>
    /// Determines whether the query keeps an element as one unit however many times it occurs, which it does for every element but null and a value, listening to it besides where it announces changes the selector is evaluated again for
    /// </summary>
    static bool KeepsUnit(TElement element) =>
        !isValueType && element is not null;

    /// <summary>
    /// Determines whether two faults are the same as far as a commit is concerned: both none, or of one type with one message
    /// </summary>
    static bool IsSameFault(Exception? oldFault, Exception? newFault) =>
        oldFault is null ? newFault is null : newFault is not null && oldFault.GetType() == newFault.GetType() && oldFault.Message == newFault.Message;

    /// <summary>
    /// Determines whether a result is the one an occurrence has already, asked with no lock held; where comparing them throws it is taken not to be and what was thrown is yielded, to become the fault of the unit whose result was compared; a result committed which a held slot made again has let go of is never equal to another instance, so that the query never publishes a value once it is disposed of, and one which compares equal is only where it stands for the other (see <see cref="EqualResult.StandsFor"/>) or the unit specified, which is nothing where the one having it is leaving, keeps it for as long as it is published
    /// </summary>
    bool IsCommittedResult(object? unit, TResult committedResult, TResult newResult, out ExceptionDispatchInfo? comparingThrew)
    {
        comparingThrew = null;
        try
        {
            return !DirectRemake.IsRetiring(committedResult, newResult) && resultComparer.Equals(committedResult, newResult) && (!looksIntoResults || EqualResult.StandsFor(committedResult, newResult) || IsKeptByUnit(unit, committedResult, newResult));
        }
        catch (Exception ex)
        {
            comparingThrew = ExceptionDispatchInfo.Capture(ex);
            return false;
        }
    }

    /// <summary>
    /// Determines whether a result committed is itself an object the unit specified made, which the unit disposes of only once the query publishes it no longer, so that it can stay in place of an equal one unless either announces its own changes; one which only holds such an object is not, since the unit lets go of the object whatever holds it
    /// </summary>
    bool IsKeptByUnit(object? unit, TResult committedResult, TResult newResult) =>
        unit is not null && committedResult is not ValueType and (IDisposable or IAsyncDisposable) && !EqualResult.Announces(committedResult) && !EqualResult.Announces(newResult) && listener.Made(unit, committedResult);

    /// <summary>
    /// Lets go of what the query keeps of a projection which has left the positions: a projection of an element kept as a unit is taken out of the unit, whose word moves to the next of its projections where it was this one's, and the unit is let go of and its element stopped listening to once no projection of it is left; what letting go throws is kept
    /// </summary>
    void LetGo(PrefixWeightedSequenceNode<Projection> node, ref ExceptionDispatchInfo? thrown)
    {
        var projection = node.Item;
        if (!KeepsUnit(projection.Element))
        {
            SettleOwed(projection);
            try
            {
                listener.Forget(projection);
            }
            catch (Exception ex)
            {
                KeepOrReport(ref thrown, ex);
            }
            return;
        }
        if (followed is not { } elements || projection.Element is not { } element)
            return;
        ref var nodes = ref CollectionsMarshal.GetValueRefOrNullRef(elements, (object)element);
        if (Unsafe.IsNullRef(ref nodes) || nodes.Count == 0)
            return;
        var carried = ReferenceEquals(nodes[0], node);
        nodes.Remove(node);
        if (nodes.Count != 0)
        {
            if (carried)
            {
                var next = nodes[0].Item;
                Volatile.Write(ref next.Word, Volatile.Read(ref projection.Word));
                next.Arrival = projection.Arrival;
            }
            return;
        }
        elements.Remove(element);
        SettleOwed(element);
        try
        {
            listener.Forget(element);
        }
        catch (Exception ex)
        {
            KeepOrReport(ref thrown, ex);
        }
        if (unheard is { } refused && refused.Remove(element))
            return;
        try
        {
            listener.StopListening(projection.Element);
        }
        catch (Exception ex)
        {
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

    /// <summary>
    /// Makes the projection of an occurrence of an element which has arrived, with no lock held, listening to the element first where the query does not already, or where listening to it threw before; where listening throws, the element is recorded as unheard and what was thrown kept, and the projection is made all the same; where evaluating throws, the projection holds the default of its type until the element next changes. A projection of an element whose unit is kept already, or arrived earlier in the same change, is evaluated for not at all, and takes what the unit last committed, result and fault, instead
    /// </summary>
    Projection Project(TElement element, List<(Projection Item, int Weight)>? batch, ref Dictionary<object, Projection>? arrivedInBatch, ref FaultList? faultList, Exception? faultedBy, ref ExceptionDispatchInfo? refused)
    {
        var projection = new Projection(element) { Arrival = listener.NextArrival() };
        Projection? unit = null;
        if (KeepsUnit(element))
        {
            ref var nodes = ref CollectionsMarshal.GetValueRefOrAddDefault(followed ??= new(ReferenceEqualityComparer.Instance), element!, out var exists);
            if (nodes.Count > 0)
                unit = nodes[0].Item;
            else if (exists && batch is not null)
                unit = ArrivedEarlierInBatch(element!, batch, ref arrivedInBatch);
            else
                arrivedInBatch?.Add(element!, projection);
            var carriedOver = !exists && retiring is { } retired && retired.Remove(element!) && (unheard is not { } refusedBefore || !refusedBefore.Contains(element!));
            if (!carriedOver && (!exists || unheard is { } refused2 && refused2.Contains(element!)))
                try
                {
                    listener.Listen(element);
                    if (unheard is { } heardAgain && heardAgain.Remove(element!) && exists)
                        turn.Enter(new(elementReheard, element, heededAlways));
                }
                catch (Exception ex)
                {
                    KeepOrReport(ref refused, ex);
                    (unheard ??= new(ReferenceEqualityComparer.Instance)).Add(element!);
                }
        }
        Exception? fault = null;
        if (unit is not null)
        {
            projection.CommittedResult = unit.CommittedResult;
            faults?.TryGetValue(unit, out fault);
        }
        else
            try
            {
                projection.CommittedResult = listener.EvaluateArriving(element, KeepsUnit(element) ? element! : projection, ref projection.Word, out fault);
            }
            catch (Exception ex) when (ex is not ThreadAbortException)
            {
                var made = (owedUnits ??= new()).Owe(KeepsUnit(element) ? element! : projection, element, ex, out var shown);
                faultList ??= faultedBy is null ? new FaultList() : new FaultList(faultedBy);
                if (shown is not null)
                    faultList.Remove(shown);
                faultList.Add(made);
                fault = null;
            }
        if (fault is not null)
        {
            (faults ??= [])[projection] = fault;
            (faultList ??= faultedBy is null ? new FaultList() : new FaultList(faultedBy)).Add(new EvaluationFaultException(element, fault, projection));
        }
        return projection;
    }

    /// <summary>
    /// Makes the projections of the specified elements, one at a time with no lock held, as <see cref="Project"/> does
    /// </summary>
    List<(Projection Item, int Weight)> ProjectAll(IReadOnlyList<TElement> elements, ref FaultList? faultList, Exception? faultedBy, ref ExceptionDispatchInfo? refused)
    {
        var projected = new List<(Projection Item, int Weight)>(elements.Count);
        Dictionary<object, Projection>? arrivedInBatch = null;
        for (var i = 0; i < elements.Count && !released; ++i)
            projected.Add((Project(elements[i], projected, ref arrivedInBatch, ref faultList, faultedBy, ref refused), 1));
        return projected;
    }

    /// <summary>
    /// Finds the first projection of an element made earlier in the same batch, which a later projection of it joins, indexing the batch by element the first time one is looked for, so that a batch which repeats no element indexes nothing
    /// </summary>
    Projection ArrivedEarlierInBatch(object element, List<(Projection Item, int Weight)> batch, ref Dictionary<object, Projection>? arrivedInBatch)
    {
        if (arrivedInBatch is null)
        {
            arrivedInBatch = new(ReferenceEqualityComparer.Instance);
            foreach (var (made, _) in batch)
                if (KeepsUnit(made.Element))
                    arrivedInBatch.TryAdd(made.Element!, made);
        }
        return arrivedInBatch[element];
    }

    /// <summary>
    /// Places projections at the specified index, a chunk at a time, recording each one's place among its element's, with the lock held; yields the results placed, where they are gathered
    /// </summary>
    void PlaceWithAccess(int index, List<(Projection Item, int Weight)> projected, ref ChangedElements<TResult> newItems, bool gathers)
    {
        if (projected.Count == 1)
        {
            RecordPlaceWithAccess(positions.Insert(index, projected[0].Item, 1));
            if (gathers)
                newItems.Add(projected[0].Item.CommittedResult);
            return;
        }
        for (var placed = 0; placed < projected.Count; placed += placementChunk)
        {
            var chunk = placed == 0 && projected.Count <= placementChunk ? projected : projected.GetRange(placed, Math.Min(placementChunk, projected.Count - placed));
            foreach (var node in positions.InsertRange(index + placed, chunk))
            {
                RecordPlaceWithAccess(node);
                if (gathers)
                    newItems.Add(node.Item.CommittedResult);
            }
        }
    }

    /// <summary>
    /// Records the place of a projection among its element's, with the lock held
    /// </summary>
    void RecordPlaceWithAccess(PrefixWeightedSequenceNode<Projection> node)
    {
        node.Item.Node = node;
        if (followed is not { } elements || node.Item.Element is not { } element)
            return;
        ref var nodes = ref CollectionsMarshal.GetValueRefOrNullRef(elements, (object)element);
        if (!Unsafe.IsNullRef(ref nodes))
            nodes.Add(node);
    }

    void ReplaceAtWithAccess(int index, TResult oldResult, TResult newResult)
    {
        if (TryBeginEnumerationSnapshotPatchWithAccess(out var snapshot) && index < snapshot.Count)
            snapshot[index] = newResult;
        OnCollectionChanged(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Replace, newResult, oldResult, index));
    }

    void IElementListenerOwner.SharedChanged(long wanted) =>
        turn.Enter(new(sharedChanged, null, wanted));

    /// <summary>
    /// Stops listening to every element and lets go of what each occurrence is observed apart by, marking each as having left; one whose letting go throws does not keep the others from being let go of, and the first exception is kept
    /// </summary>
    void StopFollowingAll(ref ExceptionDispatchInfo? thrown)
    {
        for (var node = positions.FirstNode; node is not null; node = positions.Next(node))
        {
            node.Item.Node = null;
            if (!KeepsUnit(node.Item.Element))
                try
                {
                    listener.Forget(node.Item);
                }
                catch (Exception ex)
                {
                    KeepOrReport(ref thrown, ex);
                }
        }
        if (followed is { } elements)
        {
            foreach (var element in elements.Keys)
            {
                try
                {
                    listener.Forget(element);
                }
                catch (Exception ex)
                {
                    KeepOrReport(ref thrown, ex);
                }
                if (unheard is not { } refused || !refused.Contains(element))
                    try
                    {
                        listener.StopListening((TElement)element);
                    }
                    catch (Exception ex)
                    {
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

    void IQueryTurnTaker<TurnChange>.ReportUncaught(Exception exception) =>
        Report(exception, ObserverFaultKind.LibraryDefect);

    void IQueryTurnTaker<TurnChange>.Take(TurnChange change) =>
        TakeKeepingRaiseThrown(takeCore ??= TakeCore, change);

    /// <summary>
    /// Evaluates the selector for a change of an element where that is all the change can ask for: a lone occurrence of it, a selector which reads nothing but members of its element (see <see cref="ElementListener{TElement, TResult}.IsPlain"/>) and no unit owed an answer; where the unit is left as it was there is nothing to commit, and otherwise the change becomes one which carries on from the evaluation
    /// </summary>
    bool IQueryTurnTaker<TurnChange>.TakesAtOnce(ref TurnChange change)
    {
        if (released || !listener.IsPlain || owedUnits is { Count: > 0 } || followed is not { } elements || !elements.TryGetValue(change.Target!, out var nodes) || nodes.Count != 1)
            return false;
        var projection = nodes[0].Item;
        if (projection.Node is null)
            return false;
        var element = projection.Element;
        var taking = changeTaking ??= listener.BeginRun();
        taking.AskedByItself = false;
        taking.Requested = false;
        taking.RoundsAskedByItself = 0;
        var evaluation = default(ElementListener<TElement, TResult>.Change);
        var result = default(TResult)!;
        Exception? fault = null;
        ExceptionDispatchInfo? threw = null;
        evaluatingElement = element;
        try
        {
            result = listener.EvaluateChange(element, element!, taking, ref evaluation, out fault);
        }
        catch (Exception ex) when (ex is not ThreadAbortException)
        {
            threw = ExceptionDispatchInfo.Capture(ex);
        }
        finally
        {
            evaluatingElement = null;
        }
        var equal = false;
        ExceptionDispatchInfo? comparingThrew = null;
        var isCompared = threw is null && fault is null && !taking.AskedByItself;
        if (isCompared)
        {
            var noted = EvaluationLine.Note(listener, element!, 1);
            try
            {
                equal = IsCommittedResult(element, projection.CommittedResult, result, out comparingThrew);
            }
            finally
            {
                EvaluationLine.Unnote(noted);
            }
            if (equal && (faults is not { Count: > 0 } known || !known.ContainsKey(projection)))
                return true;
        }
        evaluatedAtOnce = (result, fault, threw, isCompared, equal, comparingThrew);
        change = new(elementEvaluated, projection);
        return false;
    }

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

    /// <summary>
    /// Has the listener let go of what no unit holds any more, once a take has committed
    /// </summary>
    void EndTake()
    {
        if (!released)
            listener.EndTake();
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
            case elementReheard:
                TakeElementChange(change.Target!, change.Wanted);
                break;
            case elementEvaluated:
                TakeUnit((Projection)change.Target!, true);
                break;
            case sharedChanged:
                TakeSharedChange(change.Wanted);
                break;
            case sourceChanged:
                if (change.Copy is null)
                {
                    if (Volatile.Read(ref outOfStep))
                        break;
                    if (!FitsHeld(change.SourceChange!, positions.Count))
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
    /// Takes a change an element announced, or the element's being heard again, for its unit, unless the unit is observed apart, whose observation takes it, or its selector does not read the member changed; for an object which is not one of the elements there is nothing to take
    /// </summary>
    void TakeElementChange(object element, long wanted)
    {
        if (followed is not { } elements || !elements.TryGetValue(element, out var nodes) || nodes.Count == 0)
        {
            listener.MarkRemakes(element, null);
            return;
        }
        listener.MarkRemakes(element, element);
        var projection = nodes[0].Item;
        if (projection.Node is null || listener.IsObservedApart(element) || !listener.Heeds(element, ref projection.Word, wanted))
            return;
        TakeUnit(projection);
    }

    /// <summary>
    /// Takes the fault the selector threw for a unit, or its having thrown none, for every projection of the unit at once, as <see cref="TakeFaultWithAccess"/> does for one, setting the operation fault once
    /// </summary>
    void TakeUnitFaultWithAccess(NodeSet<Projection> nodes, Exception? newFault)
    {
        FaultList? faultList = null;
        for (var i = 0; i < nodes.Count; ++i)
        {
            var projection = nodes[i].Item;
            if (projection.Node is null)
                continue;
            Exception? oldFault = null;
            faults?.TryGetValue(projection, out oldFault);
            if (IsSameFault(oldFault, newFault))
                continue;
            faultList ??= new FaultList(OwnOperationFault);
            if (oldFault is not null)
                faultList.RemoveOccurrence(projection);
            if (newFault is not null)
                faultList.Add(new EvaluationFaultException(projection.Element, newFault, projection));
            if (newFault is null)
                faults!.Remove(projection);
            else
                (faults ??= [])[projection] = newFault;
        }
        if (faultList is not null)
            OperationFault = faultList.Fault;
    }

    /// <summary>
    /// Takes the fault the selector threw for the element of one occurrence, or its having thrown none, leaving a fault of the type and message of the one it had as it was, with the lock held
    /// </summary>
    void TakeFaultWithAccess(Projection projection, Exception? newFault)
    {
        Exception? oldFault = null;
        faults?.TryGetValue(projection, out oldFault);
        if (IsSameFault(oldFault, newFault))
            return;
        var newOperationFault = ExchangeOccurrenceFaultWithAccess(projection, oldFault, newFault);
        if (newFault is null)
            faults!.Remove(projection);
        else
            (faults ??= [])[projection] = newFault;
        OperationFault = newOperationFault;
    }

    /// <summary>
    /// Takes what the selector now yields for one occurrence of an element, leaving a fault of the type and message of the one it had as it was; the result was already compared with the one the occurrence has, with no lock held, and is taken only where it was found not to be that one
    /// </summary>
    void TakeEvaluationWithAccess(Projection projection, TResult newResult, Exception? newFault, bool unchanged)
    {
        TakeFaultWithAccess(projection, newFault);
        if (unchanged)
            return;
        var committedResult = projection.CommittedResult;
        projection.CommittedResult = newResult;
        ReplaceAtWithAccess(positions.IndexOf(projection.Node!), committedResult, newResult);
    }

    /// <summary>
    /// Takes the query's first read, holding the source's change lock only to subscribe to it, copy it, again where copying it changed it, and read its number and fault; then each element is projected with no lock held, and every projection placed at once, the query having nothing to announce to yet. Where reading throws, the query lets go of everything it took and is released
    /// </summary>
    void TakeFirstRead()
    {
        TElement[] copy;
        Exception? sourceFault;
        using (HoldChangesOf(source))
        {
            sourceSubscription = source.SubscribeDependent(this, true);
            do
                copy = CopySource();
            while (source.IsToBeReadAgain(sourceSubscription));
            heardNumber = source.ContentsNumber;
            heardCount = copy.Length;
            sourceFault = source.OperationFault;
        }
        try
        {
            ExceptionDispatchInfo? refused = null;
            FaultList? faultList = null;
            if (!isValueType && copy.Length > 0)
                followed ??= new(copy.Length, ReferenceEqualityComparer.Instance);
            var projected = ProjectAll(copy, ref faultList, null, ref refused);
            refused?.Throw();
            using (ObservedLock.Enter(access, this, LockKind.Access))
            {
                var ignored = new ChangedElements<TResult>();
                PlaceWithAccess(0, projected, ref ignored, false);
                OperationFault = faultList?.Fault;
                InheritOperationFault(sourceFault);
            }
        }
        catch
        {
            released = true;
            ExceptionDispatchInfo? alsoThrown = null;
            StopFollowingAll(ref alsoThrown);
            try
            {
                listener.Release();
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
    }

    void ReleaseListener()
    {
        if (changeTaking is { } taking)
        {
            changeTaking = null;
            listener.EndRun(taking);
        }
        listener.Release();
    }

    /// <summary>
    /// Takes the query's release: every element is stopped listening to and every projection let go of, the listener's state with them, and the query's subscription to its source taken off, each past what the others throw
    /// </summary>
    void TakeRelease()
    {
        released = true;
        evaluatedAtOnce = default;
        ExceptionDispatchInfo? thrown = null;
        using (ObservedLock.Enter(access, this, LockKind.Access))
        {
            StopFollowingAll(ref thrown);
            InvalidateEnumerationSnapshotWithAccess();
        }
        try
        {
            ReleaseListener();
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
    /// Takes a change of what the selector shares: each unit the change asks of, by <paramref name="wanted"/>, is evaluated in the order the selector was first evaluated for them, which is the order an observation of each would announce in, and committed just after it is evaluated, before the next is evaluated
    /// </summary>
    void TakeSharedChange(long wanted)
    {
        if (!listener.BeginScan(wanted))
            return;
        try
        {
            TakeSharedChangeScanned(wanted);
        }
        finally
        {
            listener.EndScan();
        }
    }

    void TakeSharedChangeScanned(long wanted)
    {
        if (positions.Count == 0)
            return;
        var placeCount = positions.Count;
        var unitCount = 0;
        var units = ArrayPool<Projection>.Shared.Rent(placeCount);
        var order = ArrayPool<long>.Shared.Rent(placeCount);
        SharedChangeSeams.Rented?.Invoke(this, units, order);
        ExceptionDispatchInfo? thrown = null;
        try
        {
            var i = 0;
            var isInOrder = true;
            var last = long.MinValue;
            for (var node = positions.FirstNode; node is not null; node = positions.Next(node))
            {
                if (KeepsUnit(node.Item.Element) && followed is { } elements && elements.TryGetValue(node.Item.Element!, out var nodes) && nodes.Count > 0 && !ReferenceEquals(nodes[0], node))
                    continue;
                var arrival = node.Item.Arrival;
                if (arrival < last)
                    isInOrder = false;
                last = arrival;
                units[i] = node.Item;
                order[i++] = arrival;
            }
            unitCount = i;
            if (!isInOrder)
                Array.Sort(order, units, 0, unitCount);
            for (i = 0; i < unitCount && !released; ++i)
            {
                var projection = units[i];
                if (projection.Node is null || !listener.Wants(KeepsUnit(projection.Element) ? projection.Element! : projection, ref projection.Word, wanted))
                    continue;
                try
                {
                    TakeUnit(projection);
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
            ArrayPool<Projection>.Shared.Return(units);
            ArrayPool<long>.Shared.Return(order);
        }
        thrown?.Throw();
    }

    /// <summary>
    /// Takes a change of the source, or a copy of it the hearing thread made: the elements which arrive are projected with no lock held, and then one commit takes the projections which leave out of the positions, places the new ones and announces the change; what each projection which left was is let go of after the commit
    /// </summary>
    void TakeSourceChange(NotifyCollectionChangedEventArgs e, TElement[]? copy)
    {
        ExceptionDispatchInfo? thrown = null;
        List<(object Element, Exception Fault)>? unitsFaulted = null;
        PrefixWeightedSequenceNode<Projection>? leavingOne = null;
        PrefixWeightedSequenceNode<Projection>[]? leaving = null;
        switch (e.Action)
        {
            case NotifyCollectionChangedAction.Reset:
            {
                RetireUnits(ref thrown);
                FaultList? faultList = null;
                var projected = ProjectAll(copy!, ref faultList, null, ref thrown);
                using (BeginCommit())
                using (ObservedLock.Enter(access, this, LockKind.Access))
                {
                    if (released)
                        break;
                    cursorNode = null;
                    leaving = positions.Count == 0 ? [] : positions.RemoveRange(0, positions.Count);
                    foreach (var node in leaving)
                    {
                        node.Item.Node = null;
                        faults?.Remove(node.Item);
                    }
                    InvalidateEnumerationSnapshotWithAccess();
                    var ignored = new ChangedElements<TResult>();
                    PlaceWithAccess(0, projected, ref ignored, false);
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
                FaultList? faultList = null;
                Projection? projectedOne = null;
                List<(Projection Item, int Weight)>? projected = null;
                if (newCount == 1)
                {
                    Dictionary<object, Projection>? none = null;
                    projectedOne = Project((TElement)e.NewItems![0]!, null, ref none, ref faultList, OwnOperationFault, ref thrown);
                }
                else if (newCount > 1)
                    projected = ProjectAll(e.NewItems!.Cast<TElement>().ToArray(), ref faultList, OwnOperationFault, ref thrown);
                var equalAt = e.Action == NotifyCollectionChangedAction.Replace && oldCount == newCount && !released ? EqualResults(e.OldStartingIndex, projectedOne, projected, ref faultList, ref unitsFaulted) : null;
                var unchanged = equalAt is not null && Array.TrueForAll(equalAt, static equal => equal);
                if (equalAt is not null && !unchanged)
                {
                    leaving = TakeReplacementInRuns(e.OldStartingIndex, projected!, equalAt, faultList, ref thrown);
                    break;
                }
                using (BeginCommit())
                using (ObservedLock.Enter(access, this, LockKind.Access))
                {
                    if (released)
                        break;
                    cursorNode = null;
                    var oldItems = new ChangedElements<TResult>();
                    if (oldCount == 1)
                    {
                        leavingOne = positions.RemoveAt(e.OldStartingIndex);
                        Leave(leavingOne, ref oldItems, ref faultList, ref thrown);
                    }
                    else if (oldCount > 1)
                    {
                        leaving = positions.RemoveRange(e.OldStartingIndex, oldCount);
                        foreach (var leftNode in leaving)
                            Leave(leftNode, ref oldItems, ref faultList, ref thrown);
                    }
                    var newItems = new ChangedElements<TResult>();
                    if (projectedOne is not null)
                    {
                        RecordPlaceWithAccess(positions.Insert(e.NewStartingIndex, projectedOne, 1));
                        newItems.Add(projectedOne.CommittedResult);
                    }
                    else if (projected is not null)
                        PlaceWithAccess(e.NewStartingIndex, projected, ref newItems, true);
                    if (faultList is not null)
                        OperationFault = faultList.Fault;
                    NotifyCollectionChangedEventArgs? eventArgs = null;
                    if (unchanged)
                    {
                    }
                    else if (oldItems.Count > 0)
                        eventArgs = newItems.Count > 0 ? newItems.ToReplacementOf(oldItems, e.OldStartingIndex) : oldItems.ToRemoval(e.OldStartingIndex);
                    else if (newItems.Count > 0)
                        eventArgs = newItems.ToAddition(e.NewStartingIndex);
                    if (eventArgs is not null)
                    {
                        if (TryBeginEnumerationSnapshotPatchWithAccess(out var patched))
                        {
                            if (oldItems.Count > 0)
                                patched.RemoveRange(e.OldStartingIndex, oldItems.Count);
                            if (newItems.Count > 0)
                                newItems.InsertInto(patched, e.NewStartingIndex);
                        }
                        OnCollectionChanged(eventArgs);
                    }
                }
                break;
            }
            case NotifyCollectionChangedAction.Move:
                if (e.OldItems is not { Count: > 0 } moved || e.OldStartingIndex == e.NewStartingIndex)
                    break;
                using (BeginCommit())
                using (ObservedLock.Enter(access, this, LockKind.Access))
                {
                    if (released)
                        break;
                    cursorNode = null;
                    var movedItems = new ChangedElements<TResult>();
                    var movedNode = positions.NodeAt(e.OldStartingIndex);
                    for (var i = 0; i < moved.Count && movedNode is not null; ++i)
                    {
                        movedItems.Add(movedNode.Item.CommittedResult);
                        movedNode = positions.Next(movedNode);
                    }
                    positions.MoveRange(e.OldStartingIndex, e.NewStartingIndex, moved.Count);
                    if (TryBeginEnumerationSnapshotPatchWithAccess(out var movedSnapshot))
                    {
                        movedSnapshot.RemoveRange(e.OldStartingIndex, movedItems.Count);
                        movedItems.InsertInto(movedSnapshot, e.NewStartingIndex);
                    }
                    OnCollectionChanged(movedItems.ToMove(e.NewStartingIndex, e.OldStartingIndex));
                }
                break;
        }
        if (unitsFaulted is not null)
            foreach (var (element, fault) in unitsFaulted)
                if (!released && followed is { } elements && elements.TryGetValue(element, out var nodes) && nodes.Count > 0 && nodes[0].Item.Node is not null)
                    Commit(nodes[0].Item, default!, fault, false, null);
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
    /// Compares, with no lock held, the result each index a replacement of as many elements as it takes away gives another projection is to publish with the one it publishes now, by the result type's own equality, yielding which are equal, or nothing where none is; each new projection whose result is equal publishes the instance its index has. A result which could hold anything that could be disposed of, where the unit leaving the index made the instance it has, is equal only where it is the very instance, since that unit disposes of it. Where comparing throws, the results are taken not to be equal, and what was thrown faults the new projection's unit where the selector faulted it not: a new projection of a unit the query holds already is gathered, for the unit's every occurrence to be faulted once the replacement is committed, and any other publishes the default of the result's type, and is gathered as well where its unit arrives at another index of the replacement
    /// </summary>
    bool[]? EqualResults(int index, Projection? projectedOne, List<(Projection Item, int Weight)>? projected, ref FaultList? faultList, ref List<(object Element, Exception Fault)>? unitsFaulted)
    {
        var count = projectedOne is not null ? 1 : projected?.Count ?? 0;
        if (count == 0 || index + count > positions.Count)
            return null;
        bool[]? equalAt = null;
        var node = positions.NodeAt(index);
        for (var i = 0; i < count && node is not null; ++i, node = positions.Next(node))
        {
            var arriving = projectedOne ?? projected![i].Item;
            ExceptionDispatchInfo? comparingThrew = null;
            if ((!keepsResultsApart || DirectRemake.IsSameInstance(node.Item.CommittedResult, arriving.CommittedResult) || !MadeByItsUnit(node.Item)) && IsCommittedResult(null, node.Item.CommittedResult, arriving.CommittedResult, out comparingThrew))
            {
                (equalAt ??= new bool[count])[i] = true;
                arriving.CommittedResult = node.Item.CommittedResult;
            }
            else if (comparingThrew is not null && KeepsUnit(arriving.Element) && followed is { } elements && elements.TryGetValue(arriving.Element!, out var nodes) && nodes.Count > 0)
                (unitsFaulted ??= []).Add((arriving.Element!, comparingThrew.SourceException));
            else if (comparingThrew is not null && (faults is not { } faulted || !faulted.ContainsKey(arriving)))
            {
                (faults ??= [])[arriving] = comparingThrew.SourceException;
                (faultList ??= new FaultList(OwnOperationFault)).Add(new EvaluationFaultException(arriving.Element, comparingThrew.SourceException, arriving));
                arriving.CommittedResult = default!;
                if (KeepsUnit(arriving.Element) && projected is not null && ArrivesAgain(arriving.Element!, projected, i))
                    (unitsFaulted ??= []).Add((arriving.Element!, comparingThrew.SourceException));
            }
        }
        return equalAt;
    }

    /// <summary>
    /// Determines whether an element arriving at one index of a batch arrives at another of its indices as well, so that a fault its comparison met at one faults every occurrence once the batch is committed (R2-6)
    /// </summary>
    static bool ArrivesAgain(object element, List<(Projection Item, int Weight)> projected, int at)
    {
        for (var i = 0; i < projected.Count; ++i)
            if (i != at && ReferenceEquals(projected[i].Item.Element, element))
                return true;
        return false;
    }

    /// <summary>
    /// Takes a replacement some of whose indices publish an equal result and some not, a run of unequal indices at a time, each a step of its own which replaces its projections and those of the equal indices before it, and announces a replacement of the run alone; the last step takes the equal indices after the last run as well. The first step takes every fault the replacement takes away and gives at once. Yields the projections which left, to be let go of
    /// </summary>
    PrefixWeightedSequenceNode<Projection>[] TakeReplacementInRuns(int index, List<(Projection Item, int Weight)> projected, bool[] equalAt, FaultList? faultList, ref ExceptionDispatchInfo? thrown)
    {
        var left = new List<PrefixWeightedSequenceNode<Projection>>(equalAt.Length);
        var faultsTaken = false;
        for (var start = 0; start < equalAt.Length && !released;)
        {
            var runStart = start;
            while (runStart < equalAt.Length && equalAt[runStart])
                ++runStart;
            var runEnd = runStart;
            while (runEnd < equalAt.Length && !equalAt[runEnd])
                ++runEnd;
            var end = runEnd;
            while (end < equalAt.Length && equalAt[end])
                ++end;
            if (end < equalAt.Length)
                end = runEnd;
            using (BeginCommit())
            using (ObservedLock.Enter(access, this, LockKind.Access))
            {
                if (released)
                    break;
                cursorNode = null;
                if (!faultsTaken)
                {
                    var leavingNode = positions.NodeAt(index);
                    for (var i = 0; i < equalAt.Length && leavingNode is not null; ++i, leavingNode = positions.Next(leavingNode))
                        TakeOutFaultWithAccess(leavingNode.Item, ref faultList, ref thrown);
                    if (faultList is not null)
                        OperationFault = faultList.Fault;
                    faultsTaken = true;
                }
                var oldItems = new ChangedElements<TResult>();
                var newItems = new ChangedElements<TResult>();
                var passedOver = new ChangedElements<TResult>();
                for (var i = start; i < end; ++i)
                {
                    var leftNode = positions.RemoveAt(index + i);
                    left.Add(leftNode);
                    var inRun = i >= runStart && i < runEnd;
                    if (inRun)
                        Leave(leftNode, ref oldItems, ref faultList, ref thrown);
                    else
                        Leave(leftNode, ref passedOver, ref faultList, ref thrown);
                    var arriving = projected[i].Item;
                    RecordPlaceWithAccess(positions.Insert(index + i, arriving, 1));
                    if (inRun)
                        newItems.Add(arriving.CommittedResult);
                }
                if (runEnd > runStart)
                {
                    if (TryBeginEnumerationSnapshotPatchWithAccess(out var patched))
                    {
                        patched.RemoveRange(index + runStart, oldItems.Count);
                        newItems.InsertInto(patched, index + runStart);
                    }
                    OnCollectionChanged(newItems.ToReplacementOf(oldItems, index + runStart));
                }
            }
            start = end;
        }
        return [.. left];
    }

    /// <summary>
    /// Lets go of the unit of every element listened to as a reset of the source begins, the reset's elements arriving as units of their own, and keeps the elements as retiring until the reset is committed, so that one it brings back is listened to still
    /// </summary>
    void RetireUnits(ref ExceptionDispatchInfo? thrown)
    {
        if (followed is not { Count: > 0 } elements)
            return;
        owedUnits?.Clear();
        var retired = retiring ??= new(ReferenceEqualityComparer.Instance);
        foreach (var element in elements.Keys)
        {
            retired.Add(element);
            try
            {
                listener.Forget(element);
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
        foreach (var element in retired)
        {
            if (unheard is { } refused && refused.Remove(element))
                continue;
            try
            {
                listener.StopListening((TElement)element);
            }
            catch (Exception ex)
            {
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
        if (followed is not { } elements)
            return;
        List<object>? taken = null;
        for (int i = 0, ii = Math.Min(oldItems.Count, newItems.Count); i < ii && !released; ++i)
        {
            if (oldItems[i] is not TElement element || !ReferenceEquals(element, newItems[i]) || !KeepsUnit(element) || !elements.TryGetValue(element!, out var nodes) || nodes.Count == 0 || taken is not null && taken.Contains(element!))
                continue;
            (taken ??= []).Add(element!);
            try
            {
                TakeUnit(nodes[0].Item);
            }
            catch (Exception ex)
            {
                KeepOrReport(ref thrown, ex);
            }
        }
    }

    /// <summary>
    /// Takes a projection out of the positions as having left them, taking its fault out of the operation fault and gathering its result, with the lock held
    /// </summary>
    void Leave(PrefixWeightedSequenceNode<Projection> node, ref ChangedElements<TResult> oldItems, ref FaultList? faultList, ref ExceptionDispatchInfo? thrown)
    {
        var projection = node.Item;
        projection.Node = null;
        oldItems.Add(projection.CommittedResult);
        TakeOutFaultWithAccess(projection, ref faultList, ref thrown);
    }

    /// <summary>
    /// Takes the fault of a projection which is leaving the positions out of the operation fault, with the lock held, where it has one
    /// </summary>
    void TakeOutFaultWithAccess(Projection projection, ref FaultList? faultList, ref ExceptionDispatchInfo? thrown)
    {
        if (faults is not { } known || !known.Remove(projection, out var fault))
            return;
        faultList ??= new FaultList(OwnOperationFault);
        faultList.RemoveOccurrence(projection);
    }

    /// <summary>
    /// Evaluates the selector for a unit with no lock held, given the projection which carries its word, compares what it yields with the result committed, and commits it to each of the unit's projections in turn where the result or the fault changed: a change the evaluation causes of the unit's own element is taken as one it asked for itself, for which it is evaluated again, until it settles as an observation's evaluation would, the unit being held as faulted where it never does; an evaluation which reaches beyond the element builds an observation, by which the unit is observed apart from then on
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
    /// Reports the units the take under way left owed an answer, one report for all of them, where it left any
    /// </summary>
    void ReportOwed()
    {
        if (owedUnits is not { Count: > 0 } owed)
            return;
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
        if (owedUnits is not { Count: > 0 } owed)
            return;
        foreach (var unit in owed.Units())
        {
            if (released)
                return;
            var projection = unit as Projection;
            if (projection is null && followed is { } elements && elements.TryGetValue(unit, out var nodes) && nodes.Count > 0)
                projection = nodes[0].Item;
            if (projection is null || projection.Node is null)
            {
                SettleOwed(unit);
                continue;
            }
            TakeUnit(projection);
        }
    }

    void TakeUnit(Projection projection, bool isEvaluated = false)
    {
        var taking = changeTaking ??= listener.BeginRun();
        var element = projection.Element;
        var unit = KeepsUnit(element) ? element! : (object)projection;
        var wasApart = listener.IsObservedApart(unit);
        var rounds = 0;
        var first = wasApart ? 1 : EvaluationLine.NumberFor(listener, unit);
        while (true)
        {
            if (released || projection.Node is null)
                return;
            if (first + rounds > ObservableExpression.UnsettledEvaluationLimit)
            {
                var unsettled = listener.NeverSettled(element);
                var unchanged = IsCommittedResult(unit, projection.CommittedResult, default!, out var comparingUnsettledThrew);
                Commit(projection, default!, unsettled, unchanged, comparingUnsettledThrew);
                return;
            }
            var change = listener.Begin(unit);
            if (!isEvaluated)
            {
                taking.AskedByItself = false;
                taking.Requested = false;
                taking.RoundsAskedByItself = first - 1 + rounds;
            }
            TResult result;
            Exception? fault;
            var isCompared = false;
            var equal = false;
            ExceptionDispatchInfo? comparingThrew = null;
            evaluatingElement = element;
            try
            {
                if (isEvaluated)
                {
                    isEvaluated = false;
                    (result, fault, var threw, isCompared, equal, comparingThrew) = evaluatedAtOnce;
                    evaluatedAtOnce = default;
                    threw?.Throw();
                }
                else
                    result = listener.EvaluateChange(element, unit, taking, ref change, out fault);
            }
            catch (Exception ex) when (ex is not ThreadAbortException)
            {
                ElementListener<TElement, TResult>.Discard(ref change);
                Owe(unit, element, ex);
                return;
            }
            catch
            {
                ElementListener<TElement, TResult>.Discard(ref change);
                throw;
            }
            finally
            {
                evaluatingElement = null;
            }
            var neverSettled = listener.NeverSettles(taking, change);
            if (neverSettled)
            {
                fault = listener.NeverSettled(element);
                result = default!;
            }
            var asked = taking.AskedByItself;
            if (asked && !neverSettled && !wasApart && change.Built is null && change.Apart is null)
            {
                ElementListener<TElement, TResult>.Discard(ref change);
                ++rounds;
                continue;
            }
            if (!released && projection.Node is not null)
                listener.End(unit, ref projection.Word, taking, ref change, ref result, ref fault);
            else
                ElementListener<TElement, TResult>.Discard(ref change);
            if (taking.Requested && !neverSettled && change.Built is null && change.Apart is null && !released && projection.Node is not null)
                continue;
            if (change.Apart is { } observed && !neverSettled)
                (fault, result) = observed.Evaluation;
            if (!isCompared)
            {
                var noted = EvaluationLine.Note(listener, unit, first + rounds);
                try
                {
                    equal = IsCommittedResult(unit, projection.CommittedResult, result, out comparingThrew);
                }
                finally
                {
                    EvaluationLine.Unnote(noted);
                }
            }
            Commit(projection, result, fault, equal, comparingThrew, ElementListener<TElement, TResult>.HasDecided(taking) ? taking : null, unit);
            SettleOwed(unit);
            if (released || !asked && !taking.Requested)
                return;
            if (asked)
                ++rounds;
        }
    }

    /// <summary>
    /// Takes what the observation of a unit observed apart now evaluates to, as the observation announces it, committing it to each of the unit's projections in turn
    /// </summary>
    /// <summary>
    /// Takes a change of something the units read through their links by evaluating again each unit reading it through a link the change concerns, as they stand when the change is taken
    /// </summary>
    void TakeTargetChange(object target, long links)
    {
        foreach (var unit in listener.ReadersOf(target, links))
        {
            if (released)
                return;
            var projection = unit as Projection;
            if (projection is null && followed is { } elements && elements.TryGetValue(unit, out var nodes) && nodes.Count > 0)
                projection = nodes[0].Item;
            if (projection is not null && projection.Node is not null)
                TakeUnit(projection);
        }
    }

    void TakeUnitChanged(object unit)
    {
        var projection = unit as Projection;
        if (projection is null && followed is { } elements && elements.TryGetValue(unit, out var nodes) && nodes.Count > 0)
            projection = nodes[0].Item;
        if (projection is null || projection.Node is null || listener.Begin(unit).Apart is not { } observation)
            return;
        var (fault, result) = observation.Evaluation;
        var equal = IsCommittedResult(unit, projection.CommittedResult, result, out var comparingThrew);
        Commit(projection, result, fault, equal, comparingThrew);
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

    void IElementListenerOwner.UnitChanged(object unit) =>
        turn.Enter(new(unitChanged, unit));

    void IElementListenerOwner.TargetChanged(object target, long links) =>
        turn.Enter(new(targetChanged, target, links));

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

/// <summary>
/// Determines whether a result a query holds can stay in place of an equal one it is given
/// </summary>
static class EqualResult
{
    static readonly ConcurrentDictionary<Type, FieldInfo[]> fieldsLookedInto = new();

    /// <summary>
    /// Determines whether a result held stands for an equal one given, which it does unless either, or a part of either which a tuple or a structure holds, followed through theirs, can be disposed of or announces its own changes, and the two are not the very same instance: the one held could be disposed of with what it was made for, and only the one given goes on changing as the source does; what an object of any other class holds is not looked into
    /// </summary>
    internal static bool StandsFor(object? held, object? given)
    {
        if (ReferenceEquals(held, given))
            return true;
        if (IsWatched(held) || IsWatched(given))
            return MadeInstance.IsSame(held, given);
        if (held is ITuple heldTuple && given is ITuple givenTuple)
        {
            if (heldTuple.Length != givenTuple.Length)
                return false;
            for (var i = 0; i < heldTuple.Length; ++i)
                if (!StandsFor(heldTuple[i], givenTuple[i]))
                    return false;
            return true;
        }
        if (held is not ValueType || given is not ValueType)
            return true;
        var fields = FieldsLookedInto(held.GetType());
        if (held.GetType() != given.GetType())
            return fields.Length == 0 && FieldsLookedInto(given.GetType()).Length == 0;
        for (var i = 0; i < fields.Length; ++i)
            if (!StandsFor(fields[i].GetValue(held), fields[i].GetValue(given)))
                return false;
        return true;
    }

    /// <summary>
    /// Determines whether a value of a type can be, or hold as a part which is looked into, one which can be disposed of or announces its own changes
    /// </summary>
    internal static bool IsLookedInto(Type type)
    {
        type = Nullable.GetUnderlyingType(type) ?? type;
        if (typeof(IDisposable).IsAssignableFrom(type) || typeof(IAsyncDisposable).IsAssignableFrom(type) || typeof(INotifyCollectionChanged).IsAssignableFrom(type) || typeof(INotifyDictionaryChanged).IsAssignableFrom(type) || typeof(INotifyPropertyChanged).IsAssignableFrom(type))
            return true;
        if (!type.IsValueType)
            return !type.IsPointer && !type.IsByRef && (!type.IsSealed || typeof(ITuple).IsAssignableFrom(type));
        return FieldsLookedInto(type).Length != 0;
    }

    static FieldInfo[] FieldsLookedInto(Type type) =>
        type.IsPrimitive || type.IsEnum || type.IsByRefLike ? [] : fieldsLookedInto.GetOrAdd(type, static type => [.. StructureFields.Of(type).Where(field => IsLookedInto(field.FieldType))]);

    internal static bool Announces(object? value) =>
        value is INotifyCollectionChanged or INotifyDictionaryChanged or INotifyPropertyChanged;

    static bool IsWatched(object? value) =>
        value is IDisposable or IAsyncDisposable || Announces(value);
}
