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
    List<TElement>? enumerationSnapshot;
    UnheardLambda<TElement, bool>? unheardLambda;
    int enumerationSnapshotPatches;
    bool enumerationSnapshotShared;
    /// <summary>
    /// The number of the last change of contents of the source this query has heard, by which it tells a change reaching it ahead of one the source made before, as one a handler of that one makes does, from the next
    /// </summary>
    long heardNumber;
    int liveEnumerations;
    readonly PrefixWeightedSequence<IObservableExpression<TElement, bool>> memberships = new();
    PropertyChangedEventHandler? observableExpressionPropertyChangedHandler;
    /// <summary>
    /// What the query keeps of each observation of an element, made with the first element, since a query built over a source with nothing in it often never has one
    /// </summary>
    Dictionary<IObservableExpression<TElement, bool>, (NodeSet<IObservableExpression<TElement, bool>> Nodes, Exception? Fault)>? observableExpressionStates;
    internal readonly Expression<Func<TElement, bool>> Predicate = predicate;
    /// <summary>
    /// Whether this query is taking a change of its source, during which a change the source announces, as where a getter read for an arriving element changes the source, waits until this one has been taken
    /// </summary>
    bool followingSourceChange;
    /// <summary>
    /// The changes the source announced while this query was taking another, in the order they were announced, made with the first of them
    /// </summary>
    Queue<NotifyCollectionChangedEventArgs>? pendingSourceChanges;
    /// <summary>
    /// The observations which announced a change on the thread taking a change of the source or observing the source as the query is built, from within that, as a getter read for an arriving element may for another element, left to be taken once the source is as the change left it, with the lock held, and how deep that thread is within such work
    /// </summary>
    List<IObservableExpression<TElement, bool>>? raisedWhileTakingSource;
    /// <summary>
    /// How many of <see cref="raisedWhileTakingSource"/> have been taken, as they are taken one at a time from the front once the change of the source has been announced
    /// </summary>
    int raisedWhileTakingSourceTaken;
    bool released;
    int takingSource;
    ObservableQuerySubscription? sourceSubscription;
    /// <summary>
    /// What is held for each element whose observation could not be built, until an occurrence of it arrives whose observation can be, made with the first of them; an element of a reference type is told apart by identity, as the elements are listened to where the query observes them itself, so that an element equal to another but distinct from it is never taken for it, and one of a value type by equality, as each lookup boxes it anew
    /// </summary>
    Dictionary<object, List<UnheardObservation<TElement, bool>>>? unheard;
    /// <summary>
    /// The elements held by an <see cref="UnheardObservation{TArgument, TResult}"/> whose observation could be built during the change of the source being taken, whose occurrences are given observations of their own once it has been
    /// </summary>
    List<object>? heardAgain;
    /// <summary>
    /// The observations built for occurrences held by an <see cref="UnheardObservation{TArgument, TResult}"/> as a later occurrence of their element arrived and was heard, ahead of the later occurrence's own, so that a change of the element is announced for its occurrences in the order they arrived, kept until they are given to the occurrences once the change has been taken
    /// </summary>
    Dictionary<UnheardObservation<TElement, bool>, IObservableExpression<TElement, bool>>? heardAhead;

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
                return node.Item.Argument;
            }
        }
    }

    private protected override int CurrentCount =>
        count;

    internal override bool HasIndexerPenalty =>
        true;

    private protected override ObservableQuerySubscription? EvaluatedSource =>
        sourceSubscription;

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
        using (ObservedLock.Enter(access, this, LockKind.Access))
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
        try
        {
            TakeObservationChange(sender, e);
        }
        catch (Exception ex) when (CutHearing(sourceSubscription, ex))
        {
            source.OweWhole(sourceSubscription!, ex);
        }
    }

    void TakeObservationChange(object? sender, PropertyChangedEventArgs e)
    {
        using var notificationDeferral = DeferNotificationsUntilMutationCompletes();
        if (sender is not IObservableExpression<TElement, bool> observableExpression || e.PropertyName != nameof(IObservableExpression<,>.Evaluation))
            return;
        if (!TryEnterToTake(access, observableExpression, out var entered))
            return;
        using (entered)
        {
            if (released)
                return;
            if (takingSource > 0)
            {
                (raisedWhileTakingSource ??= []).Add(observableExpression);
                return;
            }
            TakeEvaluationWithAccess(observableExpression);
        }
    }

    /// <summary>
    /// Takes what an observation of an element evaluates to now, for each place of the element, with the lock held
    /// </summary>
    void TakeEvaluationWithAccess(IObservableExpression<TElement, bool> observableExpression)
    {
        if (observableExpressionStates is not { } states || !states.TryGetValue(observableExpression, out var state))
            return;
        var (newFault, newResult) = observableExpression.Evaluation;
        var nodes = state.Nodes;
        if (!ReferenceEquals(state.Fault, newFault))
        {
            states[observableExpression] = (nodes, newFault);
            OperationFault = ExchangeOccurrenceFaults(observableExpression.Argument, observableExpression, state.Fault, newFault, nodes.Count);
        }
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

    /// <summary>
    /// Rebuilds the operation fault around a change of the fault of the occurrences an observation holds, an entry for each: as many entries for the element are taken out as the observation holds occurrences and as many wrapping its new fault put in, so that the element keeps an entry for each of its other occurrences, held by other observations
    /// </summary>
    Exception? ExchangeOccurrenceFaults(TElement element, object occurrence, Exception? oldFault, Exception? newFault, int occurrences)
    {
        var faultList = new FaultList(OwnOperationFault);
        for (var i = 0; i < occurrences; ++i)
        {
            if (oldFault is not null)
                faultList.RemoveOccurrence(occurrence);
            if (newFault is not null)
                faultList.Add(new EvaluationFaultException(element, newFault, occurrence));
        }
        return faultList.Fault;
    }

    /// <summary>
    /// What a thread holds while it takes a change of the source or observes the source as the query is built, with the lock held: an observation which announces a change on that thread from within it is left to be taken once the source is as the change left it; as the query is built, that is when this is disposed of, still with the lock held, and for a change of the source, once what the change itself announces has been announced, as a query observing its elements itself takes what it heard as an element arrived, so that nothing reading the query as it hears of the change finds what it is yet to be told
    /// </summary>
    readonly struct SourceTaking :
        IDisposable
    {
        public SourceTaking(ObservableCollectionWhereQuery<TElement> query, bool takesRaisedAsDisposed)
        {
            this.query = query;
            this.takesRaisedAsDisposed = takesRaisedAsDisposed;
            ++query.takingSource;
        }

        readonly ObservableCollectionWhereQuery<TElement> query;
        readonly bool takesRaisedAsDisposed;

        /// <summary>
        /// Takes, once the outermost such work has ended, where it is the building of the query, what each observation which announced a change from within it evaluates to now; where the query was let go of from within the work, as by a getter, it lets go of what the work went on to observe instead
        /// </summary>
        public void Dispose()
        {
            if (--query.takingSource != 0)
                return;
            if (query.released)
                query.ReleaseObservedSinceReleaseWithAccess();
            else if (takesRaisedAsDisposed)
                query.TakeRaisedWhileTakingSourceWithAccess();
        }
    }

    /// <summary>
    /// Lets go of what a change of the source or the building of the query went on to observe once the query was let go of from within it, with the lock held, keeping what that throws until the change being followed has been followed to its end
    /// </summary>
    void ReleaseObservedSinceReleaseWithAccess()
    {
        ExceptionDispatchInfo? thrown = null;
        ReleaseObservationsWithAccess(ref thrown);
        KeepWhileMutating(thrown);
    }

    /// <summary>
    /// Gives the occurrences of elements heard again observations of their own and takes what each observation which announced a change while the source was being taken evaluates to now, with the lock held; an observation let go of since is passed over, and what taking one throws is kept until the change being followed has been followed to its end
    /// </summary>
    void TakeRaisedWhileTakingSourceWithAccess()
    {
        MoveHeardAgainWithAccess();
        while (raisedWhileTakingSource is { } raised)
        {
            var taken = raisedWhileTakingSourceTaken;
            raisedWhileTakingSource = null;
            raisedWhileTakingSourceTaken = 0;
            for (var i = taken; i < raised.Count && !released; ++i)
                try
                {
                    TakeEvaluationWithAccess(raised[i]);
                }
                catch (Exception ex)
                {
                    KeepWhileMutating(ExceptionDispatchInfo.Capture(ex));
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
        var observableExpression = ObserveWithAccess(element);
        observableExpression.PropertyChanged += ObservableExpressionPropertyChangedHandler;
        var (fault, result) = observableExpression.Evaluation;
        observed.Add(observableExpression, result ? 1 : 0, fault);
        if (fault is not null)
            (faultList ??= new()).Add(new EvaluationFaultException(element, fault, observableExpression));
        if (result)
            ++runningCount;
    }

    /// <summary>
    /// Observes an element for one of its occurrences; where the observation cannot be built, as where the element refuses a handler, what was thrown is kept until the change being followed has been followed to its end, or thrown at once where no change is, and the occurrence is held by an <see cref="UnheardObservation{TArgument, TResult}"/> of the element, evaluated as it arrives, so that the query keeps a place for it and holds what its source does; where it can be built for an element held so, the occurrences held so are held by it from then on and taken as it evaluates once the change has been taken
    /// </summary>
    IObservableExpression<TElement, bool> ObserveWithAccess(TElement element)
    {
        IObservableExpression<TElement, bool> observableExpression;
        try
        {
            observableExpression = ObserveForThis(Predicate, element);
        }
        catch (Exception ex) when (element is not null)
        {
            return HoldUnheardWithAccess(element, ex);
        }
        if (unheard is { Count: > 0 } heldUnheard && element is not null && heldUnheard.TryGetKeyed(element, out var placeholders))
        {
            (heardAgain ??= []).Add(element);
            if (HearAheadWithAccess(placeholders))
            {
                DisposeWhileMutating(observableExpression);
                try
                {
                    observableExpression = ObserveForThis(Predicate, element);
                }
                catch (Exception ex)
                {
                    return HoldUnheardWithAccess(element, ex);
                }
            }
        }
        return observableExpression;
    }

    /// <summary>
    /// Holds an occurrence of an element whose observation could not be built by an <see cref="UnheardObservation{TArgument, TResult}"/> of it, hearing what the predicate reads for the element but the element itself and evaluated as it arrives, with what was thrown kept, evaluating the element's other occurrences held so again
    /// </summary>
    UnheardObservation<TElement, bool> HoldUnheardWithAccess(TElement element, Exception ex)
    {
        KeepWhileMutating(ExceptionDispatchInfo.Capture(ex));
        var lambda = unheardLambda ??= UnheardLambda<TElement, bool>.Of(Predicate);
        var held = new UnheardObservation<TElement, bool>(collectionObserver.ExpressionObserver, element, lambda.Evaluate, ForgetUnheard);
        if (lambda.Hears)
            held.Hear(lambda, HearUnheard, KeepWhileMutating);
        if ((unheard ??= new(typeof(TElement).IsValueType ? EqualityComparer<object>.Default : ReferenceEqualityComparer.Instance)).TryGetKeyed(element!, out var others))
        {
            foreach (var other in others)
                other.Evaluate();
            others.Add(held);
        }
        else
            unheard.AddKeyed(element!, [held]);
        held.Evaluate();
        return held;
    }

    /// <summary>
    /// Builds an observation for each occurrence of an element held by an <see cref="UnheardObservation{TArgument, TResult}"/> which has none built yet, as a later occurrence of the element arrives and is heard, so that each is listened to ahead of the later occurrence; where building one throws, what was thrown is kept, those built here are let go of, and the occurrences are left to be given observations once the change has been taken; returns whether any was built
    /// </summary>
    bool HearAheadWithAccess(List<UnheardObservation<TElement, bool>> placeholders)
    {
        var builtAhead = new List<(UnheardObservation<TElement, bool> Placeholder, IObservableExpression<TElement, bool> Observation)>(placeholders.Count);
        try
        {
            foreach (var placeholder in placeholders)
                if (heardAhead is null || !heardAhead.ContainsKey(placeholder))
                    builtAhead.Add((placeholder, ObserveForThis(Predicate, placeholder.Argument)));
        }
        catch (Exception ex)
        {
            KeepWhileMutating(ExceptionDispatchInfo.Capture(ex));
            foreach (var (_, observation) in builtAhead)
                DisposeWhileMutating(observation);
            return false;
        }
        if (builtAhead.Count == 0)
            return false;
        heardAhead ??= [];
        foreach (var (placeholder, observation) in builtAhead)
            heardAhead.Add(placeholder, observation);
        return true;
    }

    /// <summary>
    /// Evaluates again an occurrence whose observation could not be built once something its predicate reads for the element other than the element itself changed, as the query cannot hear the element but can hear that, taking what it evaluates to as it takes any observation's
    /// </summary>
    void HearUnheard(UnheardObservation<TElement, bool> placeholder)
    {
        try
        {
            TakeUnheard(placeholder);
        }
        catch (Exception ex) when (CutHearing(sourceSubscription, ex))
        {
            source.OweWhole(sourceSubscription!, ex);
        }
    }

    void TakeUnheard(UnheardObservation<TElement, bool> placeholder)
    {
        using var notificationDeferral = DeferNotificationsUntilMutationCompletes();
        if (!TryEnterToTake(access, placeholder, out var entered))
            return;
        using (entered)
            if (!released && !placeholder.IsDisposed)
                placeholder.Evaluate();
    }

    /// <summary>
    /// Forgets what was held for an occurrence whose observation could not be built, once it is let go of
    /// </summary>
    void ForgetUnheard(UnheardObservation<TElement, bool> placeholder)
    {
        ElementObservationSeams.Changing?.Invoke(this);
        if (unheard is { } heldUnheard && placeholder.Argument is { } element && heldUnheard.TryGetKeyed(element, out var held) && held.Remove(placeholder) && held.Count == 0)
            heldUnheard.RemoveKeyed(element);
    }

    /// <summary>
    /// Once a change of the source has been taken, gives every occurrence held by an <see cref="UnheardObservation{TArgument, TResult}"/> of an element whose observation could be built meanwhile an observation of its own, of the occurrence's own element, which may differ from the one which arrived in what equality passes over, and leaves what each evaluates to to be taken ahead of what observations announced while the change was being taken; where building one throws, what was thrown is kept, and the element's occurrences stay as they are until it next arrives; the stand-ins are let go of once every occurrence has its observation, what letting go of one throws being kept, so that it keeps no occurrence from being given its observation or taken
    /// </summary>
    void MoveHeardAgainWithAccess()
    {
        List<IObservableExpression<TElement, bool>>? moved = null;
        while (heardAgain is { } elements)
        {
            heardAgain = null;
            foreach (var element in elements)
            {
                if (released || unheard is not { } heldUnheard || !heldUnheard.TryGetKeyed(element, out var held) || observableExpressionStates is not { } states)
                    continue;
                var placeholders = held.FindAll(states.ContainsKey);
                var observations = new IObservableExpression<TElement, bool>[placeholders.Count];
                var built = 0;
                try
                {
                    for (; built < observations.Length; ++built)
                        observations[built] = heardAhead is { } ahead && ahead.Remove(placeholders[built], out var builtAhead) ? builtAhead : ObserveForThis(Predicate, placeholders[built].Argument);
                }
                catch (Exception ex)
                {
                    KeepWhileMutating(ExceptionDispatchInfo.Capture(ex));
                    for (var i = 0; i < built; ++i)
                        DisposeWhileMutating(observations[i]);
                    continue;
                }
                for (var i = 0; i < observations.Length; ++i)
                {
                    var placeholder = placeholders[i];
                    var state = states[placeholder];
                    states.Remove(placeholder);
                    for (int n = 0, nn = state.Nodes.Count; n < nn; ++n)
                        state.Nodes[n].ItemReference = observations[i];
                    states.Add(observations[i], state);
                    if (state.Fault is not null)
                        FaultList.Retarget(OwnOperationFault, placeholder, observations[i]);
                    observations[i].PropertyChanged += ObservableExpressionPropertyChangedHandler;
                }
                for (var i = 0; i < placeholders.Count; ++i)
                    DisposeWhileMutating(placeholders[i]);
                (moved ??= []).AddRange(observations);
            }
        }
        if (moved is not null)
        {
            if (raisedWhileTakingSource is { } raised)
                for (var i = raisedWhileTakingSourceTaken; i < raised.Count; ++i)
                    moved.Add(raised[i]);
            raisedWhileTakingSource = moved;
            raisedWhileTakingSourceTaken = 0;
        }
        if (heardAhead is { } leftAhead)
        {
            heardAhead = null;
            foreach (var observation in leftAhead.Values)
                DisposeWhileMutating(observation);
        }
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
        var observed = new Observed(source.HasIndexerPenalty ? 0 : Math.Min(source.HeldCount, placementChunk));
        try
        {
            ObserveHeldWithAccess(source.BeginRead(sourceSubscription), observed, ref faultList, ref runningCount);
        }
        catch
        {
            LetGoOfUnplacedWithAccess(observed);
            throw;
        }
    }

    void LetGoOfUnplacedWithAccess(Observed observed)
    {
        ExceptionDispatchInfo? alsoThrown = null;
        for (int i = 0, ii = observed.Count; i < ii; ++i)
        {
            var observableExpression = observed[i].Item;
            observableExpression.PropertyChanged -= ObservableExpressionPropertyChangedHandler;
            DisposePastAThrow(observableExpression, ref alsoThrown);
        }
    }

    void ObserveHeldWithAccess(HeldElements<TElement> held, Observed observed, ref FaultList? faultList, ref int runningCount)
    {
        heardNumber = held.Number;
        foreach (var element in held)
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

    private protected override List<Exception>? LetGoOfHeldForOccurrences(List<IDisposable?> leaving)
    {
        using (ObservedLock.EnterPastInterrupts(access, this, LockKind.Access))
            return LetGoOfHeldForOccurrencesWithAccess(leaving);
    }

    /// <summary>
    /// Takes the source up, evaluates what it held without holding it, and then takes what was announced meanwhile (see <see cref="ObservableCollectionQuery{TElement}.TakeUp"/>)
    /// </summary>
    protected override void OnInitialization()
    {
        using var building = BuildWithoutHolding();
        Queue<object>? observationsHeard;
        using (ObservedLock.Enter(access, this, LockKind.Access))
        {
            using (new SourceTaking(this, true))
            {
                FaultList? faultList = null;
                var runningCount = 0;
                Exception? sourceFault;
                var observed = new Observed(source.HasIndexerPenalty ? 0 : Math.Min(source.HeldCount, placementChunk));
                try
                {
                    ObserveHeldWithAccess(source.TakeUp(this, ref sourceSubscription, out sourceFault), observed, ref faultList, ref runningCount);
                }
                catch
                {
                    LetGoOfUnplacedWithAccess(observed);
                    released = true;
                    ExceptionDispatchInfo? alsoThrown = null;
                    ReleaseObservationsWithAccess(ref alsoThrown);
                    throw;
                }
                count = runningCount;
                OperationFault = faultList?.Fault;
                InheritOperationFault(sourceFault);
            }
            observationsHeard = sourceSubscription.Heard?.StopHearingObservations();
        }
        TakeObservationsHeard(observationsHeard, TakeObservationHeard);
        source.HoldToEndTakingUp(sourceSubscription);
    }

    void TakeObservationHeard(object observation)
    {
        if (observation is UnheardObservation<TElement, bool> placeholder)
            HearUnheard(placeholder);
        else
            ObservableExpressionPropertyChanged(observation, ObservableExpression.EvaluationPropertyChangedEventArgs);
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
    /// Lets go of every observation of an element, those built ahead for occurrences of elements heard again included, and forgets what is left to be taken once a change of the source has been announced; one whose letting go throws does not keep the others from being let go of, and the first exception is kept in the place specified for the caller to throw once it has finished
    /// </summary>
    void ReleaseObservationsWithAccess(ref ExceptionDispatchInfo? thrown)
    {
        heardAgain = null;
        raisedWhileTakingSource = null;
        raisedWhileTakingSourceTaken = 0;
        if (heardAhead is { } leftAhead)
        {
            heardAhead = null;
            foreach (var observation in leftAhead.Values)
                DisposePastAThrow(observation, ref thrown);
        }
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

    /// <summary>
    /// Takes a change of the source, and then, once what the change itself announces has been announced, what each observation which announced a change on this thread while the change was being taken evaluates to now, as a query observing its elements itself does; what taking either throws is thrown once both have been tried, the change's first
    /// </summary>
    void SourceCollectionChanged(NotifyCollectionChangedEventArgs e)
    {
        ExceptionDispatchInfo? thrown = null;
        try
        {
            TakeSourceChanges(e);
        }
        catch (Exception ex)
        {
            thrown = ExceptionDispatchInfo.Capture(ex);
        }
        try
        {
            TakeRaisedWhileTakingSource();
        }
        catch (Exception ex)
        {
            KeepFirst(ref thrown, ex);
        }
        thrown?.Throw();
    }

    /// <summary>
    /// Takes what each observation which announced a change on this thread while a change of the source was being taken evaluates to now, once no change of the source is being taken, one at a time, each announced before the next is taken, as a query observing its elements itself takes what it heard as an element arrived, so that a handler changing the query as it hears of one is not told of its own change ahead of one taken before it; what taking one throws is thrown once all have been taken, the first
    /// </summary>
    void TakeRaisedWhileTakingSource()
    {
        ExceptionDispatchInfo? thrown = null;
        var taking = true;
        while (taking)
            try
            {
                taking = TakeNextRaisedWhileTakingSource();
            }
            catch (Exception ex)
            {
                KeepFirst(ref thrown, ex);
            }
        thrown?.Throw();
    }

    /// <summary>
    /// Takes what the next observation which announced a change on this thread while a change of the source was being taken evaluates to now, giving the occurrences of elements heard again observations of their own first, and announces it; returns whether there was one
    /// </summary>
    bool TakeNextRaisedWhileTakingSource()
    {
        using var notificationDeferral = DeferNotificationsUntilMutationCompletes();
        using (ObservedLock.Enter(access, this, LockKind.Access))
        {
            if (takingSource != 0 || released)
                return false;
            MoveHeardAgainWithAccess();
            if (raisedWhileTakingSource is not { } raised)
                return false;
            var observableExpression = raised[raisedWhileTakingSourceTaken++];
            if (raisedWhileTakingSourceTaken == raised.Count)
            {
                raisedWhileTakingSource = null;
                raisedWhileTakingSourceTaken = 0;
            }
            try
            {
                TakeEvaluationWithAccess(observableExpression);
            }
            catch (Exception ex)
            {
                KeepWhileMutating(ExceptionDispatchInfo.Capture(ex));
            }
            return true;
        }
    }

    void TakeSourceChanges(NotifyCollectionChangedEventArgs e)
    {
        using var notificationDeferral = DeferNotificationsUntilMutationCompletes();
        using (ObservedLock.Enter(access, this, LockKind.Access))
        {
            if (followingSourceChange)
            {
                (pendingSourceChanges ??= new()).Enqueue(e);
                return;
            }
            TakeSourceChangesWithAccess(e);
        }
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
                TakeSourceChange(next);
            }
            catch (Exception ex)
            {
                KeepFirst(ref thrown, ex);
            }
            if (pendingSourceChanges is not { Count: > 0 } pending)
                break;
            next = pending.Dequeue();
        }
        followingSourceChange = false;
        thrown?.Throw();
    }

    void TakeSourceChange(NotifyCollectionChangedEventArgs e)
    {
        using var notificationDeferral = DeferNotificationsUntilMutationCompletes();
        using (ObservedLock.Enter(access, this, LockKind.Access))
        {
            if (released)
                return;
            using var sourceTaking = new SourceTaking(this, false);
            cursorNode = null;
            if (e.Action != NotifyCollectionChangedAction.Reset && !NamesItsIndices(e))
                e = new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Reset);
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
                                faultList.RemoveOccurrence(observableExpression);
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
                        var observableExpression = ObserveWithAccess(element);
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
                            faultList.Check(observableExpression, fault);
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
                            var observableExpression = ObserveWithAccess(element);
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
                                        faultList.Check(observed[j].Item, observed.FaultAt(j));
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
                    pendingSourceChanges?.Clear();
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

    private protected override void TearDown()
    {
        if (!TryEnterToTearDown(access, out var entered))
            return;
        ExceptionDispatchInfo? thrown = null;
        using (entered)
        {
            released = true;
            ReleaseObservationsWithAccess(ref thrown);
            source.UnsubscribeDependent(sourceSubscription);
            enumerationSnapshot = null;
            enumerationSnapshotShared = false;
        }
        RemovedFromCache();
        thrown?.Throw();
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
