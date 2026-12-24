namespace Epiforge.Extensions.Expressions.Observable.Query;

sealed class ObservableCollectionSelectQuery<TElement, TResult>(CollectionObserver collectionObserver, ObservableCollectionQuery<TElement> source, Expression<Func<TElement, TResult>> selector) :
    ObservableCollectionQuery<TResult>(collectionObserver),
    IObservableQueryDependent
{
    sealed class Projection(IObservableExpression<TElement, TResult> observableExpression, TResult committedResult)
    {
        internal TResult CommittedResult = committedResult;
        internal readonly IObservableExpression<TElement, TResult> ObservableExpression = observableExpression;
    }

    sealed class SnapshotEnumerator :
        IEnumerator<TResult>
    {
        internal SnapshotEnumerator(ObservableCollectionSelectQuery<TElement, TResult> query, List<TResult> snapshot)
        {
            this.query = query;
            this.snapshot = snapshot;
            enumerator = snapshot.GetEnumerator();
        }

        List<TResult>.Enumerator enumerator;
        bool isDisposed;
        readonly ObservableCollectionSelectQuery<TElement, TResult> query;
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
    List<TResult>? enumerationSnapshot;
    int enumerationSnapshotPatches;
    bool enumerationSnapshotShared;
    int liveEnumerations;
    PropertyChangedEventHandler? observableExpressionPropertyChangedHandler;
    /// <summary>
    /// What the query keeps of each observation of an element, made with the first element, since a query built over a source with nothing in it often never has one
    /// </summary>
    Dictionary<IObservableExpression<TElement, TResult>, (Projection Projection, NodeSet<Projection> Nodes, Exception? Fault)>? observableExpressionStates;
    /// <summary>
    /// The number of the last change of contents of the source this query has heard, by which it tells a change reaching it ahead of one the source made before, as one a handler of that one makes does, from the next
    /// </summary>
    long heardNumber;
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
    /// The observations which announced a change on the thread taking a change of the source or observing the source as the query is built, from within that, as a getter read for an arriving element may for another element, left to be taken once the source is as the change left it, with the lock held, and how deep that thread is within such work
    /// </summary>
    List<IObservableExpression<TElement, TResult>>? raisedWhileTakingSource;
    /// <summary>
    /// How many of <see cref="raisedWhileTakingSource"/> have been taken, as they are taken one at a time from the front once the change of the source has been announced
    /// </summary>
    int raisedWhileTakingSourceTaken;
    bool released;
    int takingSource;
    /// <summary>
    /// Whether the query was let go of from within a change of the source or its building on the thread taking it, so that what it holds, and what the change goes on to observe, is let go of once the change has ended rather than from under it
    /// </summary>
    bool releasePending;
    /// <summary>
    /// What is held for each element whose observation could not be built, until an occurrence of it arrives whose observation can be, made with the first of them; an element of a reference type is told apart by identity, as the elements are listened to where the query observes them itself, so that an element equal to another but distinct from it is never taken for it, and one of a value type by equality, as each lookup boxes it anew
    /// </summary>
    Dictionary<object, List<UnheardObservation<TElement, TResult>>>? unheard;
    /// <summary>
    /// The observations built during the change of the source being taken for the occurrences of elements held by an <see cref="UnheardObservation{TArgument, TResult}"/>, in the order they arrived, the occurrences held so being given observations of their own once it has been
    /// </summary>
    List<IObservableExpression<TElement, TResult>>? heardAgain;
    UnheardLambda<TElement, TResult>? unheardLambda;
    readonly EqualityComparer<TResult> resultComparer = EqualityComparer<TResult>.Default;
    internal readonly Expression<Func<TElement, TResult>> Selector = selector;
    ObservableQuerySubscription? sourceSubscription;

    internal override object? ElementBehind(TResult held, int? index)
    {
        using (ObservedLock.Enter(access, this, LockKind.Access))
            return ProjectedPositions.Behind(positions, held, index, static projection => projection.CommittedResult) is { } behind ? behind.ObservableExpression.Argument : held;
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
        if (sender is not IObservableExpression<TElement, TResult> observableExpression || e.PropertyName != nameof(IObservableExpression<,>.Evaluation))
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
    /// Takes what an observation of an element evaluates to now, for each position of the element, with the lock held; a result committed which a held slot made again has let go of is never equal to another instance, so that the query never publishes a value once it is disposed of
    /// </summary>
    void TakeEvaluationWithAccess(IObservableExpression<TElement, TResult> observableExpression)
    {
        if (observableExpressionStates is not { } states || !states.TryGetValue(observableExpression, out var state))
            return;
        var (newFault, newResult) = observableExpression.Evaluation;
        var nodes = state.Nodes;
        if (!ReferenceEquals(state.Fault, newFault))
        {
            states[observableExpression] = (state.Projection, nodes, newFault);
            OperationFault = ExchangeOccurrenceFaults(observableExpression.Argument, observableExpression, state.Fault, newFault, nodes.Count);
        }
        var committedResult = state.Projection.CommittedResult;
        if (!DirectRemake.IsRetiring(committedResult, newResult) && ConsumerKeyedTables.AreEqual(resultComparer, committedResult, newResult))
            return;
        state.Projection.CommittedResult = newResult;
        if (nodes.Count == 1)
            ReplaceAtWithAccess(positions.IndexOf(nodes[0]), committedResult, newResult);
        else
        {
            var indicies = new List<int>(nodes.Count);
            for (int i = 0, ii = nodes.Count; i < ii; ++i)
                indicies.Add(positions.IndexOf(nodes[i]));
            indicies.Sort();
            for (int i = 0, ii = indicies.Count; i < ii; ++i)
                ReplaceAtWithAccess(indicies[i], committedResult, newResult);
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
    /// What a thread holds while it takes a change of the source or observes the source as the query is built, with the lock held: an observation which announces a change on that thread from within it is left to be taken once the source is as the change left it; as the query is built, that is when this is disposed of, still with the lock held, and for a change of the source, once what the change itself announces has been announced, so that nothing reading the query as it hears of the change finds what it is yet to be told
    /// </summary>
    readonly struct SourceTaking :
        IDisposable
    {
        public SourceTaking(ObservableCollectionSelectQuery<TElement, TResult> query, bool takesRaisedAsDisposed)
        {
            this.query = query;
            this.takesRaisedAsDisposed = takesRaisedAsDisposed;
            ++query.takingSource;
        }

        readonly ObservableCollectionSelectQuery<TElement, TResult> query;
        readonly bool takesRaisedAsDisposed;

        /// <summary>
        /// Takes, once the outermost such work has ended, what each observation which announced a change from within it evaluates to now; an observation let go of since is passed over, and what taking one throws is kept until the change being followed has been followed to its end; where the query was let go of from within the work, as by a getter, it lets go of what it holds, the work's own observations among them, instead
        /// </summary>
        public void Dispose()
        {
            if (--query.takingSource != 0)
                return;
            if (query.releasePending)
            {
                query.releasePending = false;
                ExceptionDispatchInfo? thrown = null;
                query.ReleaseObservationsWithAccess(ref thrown);
                query.KeepWhileMutating(thrown);
                return;
            }
            if (takesRaisedAsDisposed)
                query.TakeRaisedWhileTakingSourceWithAccess();
        }
    }

    /// <summary>
    /// Gives the occurrences of elements heard again observations of their own and takes what each observation which announced a change while the source was being observed evaluates to now, with the lock held; an observation let go of since is passed over, and what taking one throws is kept until the change being followed has been followed to its end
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
    /// Takes what each observation which announced a change on this thread while a change of the source was being taken evaluates to now, once no change of the source is being taken, one at a time, each announced before the next is taken, so that a handler reading the query as it hears of one finds it as that one leaves it, and is not told of a change it has already found; what taking one throws is thrown once all have been taken, the first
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

    /// <summary>
    /// Observes an element, subscribing to the first observation of it before reading it, so that a change made on another thread in between is taken up once the lock is released rather than lost, leaving what to do with its fault to the caller, so that a caller which needs a list of faults only where there is one need not make one beforehand
    /// </summary>
    /// <returns>The fault of the element's projection, if it has one; otherwise, <c>null</c></returns>
    Exception? ObserveElementWithAccess(TElement element, int index)
    {
        var observableExpression = ObserveWithAccess(element);
        ref var state = ref StateOfWithAccess(observableExpression);
        var isObserved = !Unsafe.IsNullRef(ref state);
        if (!isObserved)
            observableExpression.PropertyChanged += ObservableExpressionPropertyChangedHandler;
        var (fault, result) = observableExpression.Evaluation;
        if (isObserved)
            state.Nodes.Add(positions.Insert(index, state.Projection, 1));
        else
        {
            var projection = new Projection(observableExpression, result);
            (observableExpressionStates ??= []).Add(observableExpression, (projection, new(positions.Insert(index, projection, 1)), fault));
        }
        return fault;
    }

    /// <summary>
    /// Observes an element for one of its occurrences; where the observation cannot be built, as where the element refuses a handler, what was thrown is kept until the change being followed has been followed to its end, or thrown at once where no change is, and the occurrence is held by an <see cref="UnheardObservation{TArgument, TResult}"/> of the element, evaluated as it arrives, so that the query keeps a position for it and holds what its source does; where it can be built for an element held so, the occurrences held so are held by it from then on and taken as it evaluates once the change has been taken
    /// </summary>
    IObservableExpression<TElement, TResult> ObserveWithAccess(TElement element)
    {
        IObservableExpression<TElement, TResult> observableExpression;
        try
        {
            observableExpression = ObserveForThis(Selector, element);
        }
        catch (Exception ex) when (element is not null)
        {
            KeepWhileMutating(ExceptionDispatchInfo.Capture(ex));
            var lambda = unheardLambda ??= UnheardLambda<TElement, TResult>.Of(Selector);
            var held = new UnheardObservation<TElement, TResult>(collectionObserver.ExpressionObserver, element, lambda.Evaluate, ForgetUnheard);
            if (lambda.Hears)
                held.Hear(lambda, HearUnheard, KeepWhileMutating);
            if ((unheard ??= new(typeof(TElement).IsValueType ? EqualityComparer<object>.Default : ReferenceEqualityComparer.Instance)).TryGetKeyed(element, out var others))
            {
                foreach (var other in others)
                    other.Evaluate();
                others.Add(held);
            }
            else
                unheard.AddKeyed(element, [held]);
            held.Evaluate();
            return held;
        }
        if (unheard is { Count: > 0 } heldUnheard && element is not null && heldUnheard.ContainsKeyed(element))
            (heardAgain ??= []).Add(observableExpression);
        return observableExpression;
    }

    /// <summary>
    /// Evaluates again an occurrence whose observation could not be built once something its lambda reads for the element other than the element itself changed, as the query cannot hear the element but can hear that, taking what it evaluates to as it takes any observation's
    /// </summary>
    void HearUnheard(UnheardObservation<TElement, TResult> placeholder)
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

    void TakeUnheard(UnheardObservation<TElement, TResult> placeholder)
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
    void ForgetUnheard(UnheardObservation<TElement, TResult> placeholder)
    {
        ElementObservationSeams.Changing?.Invoke(this);
        if (unheard is { } heldUnheard && placeholder.Argument is { } element && heldUnheard.TryGetKeyed(element, out var held) && held.Remove(placeholder) && held.Count == 0)
            heldUnheard.RemoveKeyed(element);
    }

    /// <summary>
    /// Once a change of the source has been taken, gives every occurrence held by an <see cref="UnheardObservation{TArgument, TResult}"/> of an element whose observation could be built meanwhile an observation of its own, of the occurrence's own element, which may differ from the one which arrived in what equality passes over, and gives each occurrence of the element which arrived during the change from the first by which it was heard again an observation anew after those, so that the observations of the element announce a change of it in the order its occurrences arrived, as a query observing its elements itself does, and takes what each evaluates to; where building one throws, what was thrown is kept, and the element's occurrences stay as they are until it next arrives; what an occurrence held before is let go of once every occurrence has its observation, what letting go of one throws being kept, so that it keeps no occurrence from being given its observation or taken
    /// </summary>
    void MoveHeardAgainWithAccess()
    {
        while (heardAgain is { } arrivals)
        {
            heardAgain = null;
            for (var a = 0; a < arrivals.Count; ++a)
            {
                var element = arrivals[a].Argument;
                if (released || unheard is not { } heldUnheard || element is null || !heldUnheard.TryGetKeyed(element, out var held) || observableExpressionStates is not { } states)
                    continue;
                var replaced = new List<IObservableExpression<TElement, TResult>>(held.Count + arrivals.Count - a);
                foreach (var placeholder in held)
                    if (states.ContainsKey(placeholder))
                        replaced.Add(placeholder);
                if (replaced.Count == 0)
                    continue;
                var placeholderCount = replaced.Count;
                for (var later = a; later < arrivals.Count; ++later)
                    if (arrivals[later].Argument is { } arrived && ConsumerKeyedTables.AreEqual(heldUnheard.Comparer, arrived, element) && states.ContainsKey(arrivals[later]))
                        replaced.Add(arrivals[later]);
                var observations = new IObservableExpression<TElement, TResult>[replaced.Count];
                var built = 0;
                try
                {
                    for (; built < observations.Length; ++built)
                        observations[built] = ObserveForThis(Selector, replaced[built].Argument);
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
                    var before = replaced[i];
                    var state = states[before];
                    states.Remove(before);
                    if (i >= placeholderCount)
                        before.PropertyChanged -= ObservableExpressionPropertyChangedHandler;
                    var projection = new Projection(observations[i], state.Projection.CommittedResult);
                    for (int n = 0, nn = state.Nodes.Count; n < nn; ++n)
                        state.Nodes[n].ItemReference = projection;
                    states.Add(observations[i], (projection, state.Nodes, state.Fault));
                    if (state.Fault is not null)
                        FaultList.Retarget(OwnOperationFault, before, observations[i]);
                    observations[i].PropertyChanged += ObservableExpressionPropertyChangedHandler;
                }
                for (var i = 0; i < replaced.Count; ++i)
                    DisposeWhileMutating(replaced[i]);
                for (var i = 0; i < observations.Length; ++i)
                    TakeEvaluationWithAccess(observations[i]);
            }
        }
    }

    /// <summary>
    /// Observes an element as <see cref="ObserveElementWithAccess(TElement, int)"/> does, recording its projection to be placed together with those observed beside it by <see cref="PlaceObservedWithAccess"/> rather than placing it now
    /// </summary>
    /// <returns>The fault of the element's projection, if it has one; otherwise, <c>null</c></returns>
    Exception? ObserveElementForPlacementWithAccess(TElement element, List<(Projection Item, int Weight)> observed)
    {
        var observableExpression = ObserveWithAccess(element);
        ref var state = ref StateOfWithAccess(observableExpression);
        var isObserved = !Unsafe.IsNullRef(ref state);
        if (!isObserved)
            observableExpression.PropertyChanged += ObservableExpressionPropertyChangedHandler;
        var (fault, result) = observableExpression.Evaluation;
        if (isObserved)
            observed.Add((state.Projection, 1));
        else
        {
            var projection = new Projection(observableExpression, result);
            (observableExpressionStates ??= []).Add(observableExpression, (projection, default, fault));
            observed.Add((projection, 1));
        }
        return fault;
    }

    /// <summary>
    /// Observes every element of the source in order, placing them at the end at once; where observing one throws, the observations of the run not yet placed are let go of before the exception is thrown again, so that the caller need let go only of those placed
    /// </summary>
    void ObserveSourceWithAccess(ref FaultList? faultList)
    {
        var observed = new List<(Projection Item, int Weight)>(source.HasIndexerPenalty ? 0 : Math.Min(source.HeldCount, placementChunk));
        try
        {
            ObserveHeldWithAccess(source.BeginRead(sourceSubscription), observed, ref faultList);
        }
        catch
        {
            LetGoOfUnplacedWithAccess(observed);
            throw;
        }
    }

    void LetGoOfUnplacedWithAccess(List<(Projection Item, int Weight)> observed)
    {
        ExceptionDispatchInfo? alsoThrown = null;
        for (int i = 0, ii = observed.Count; i < ii; ++i)
        {
            var observableExpression = observed[i].Item.ObservableExpression;
            observableExpression.PropertyChanged -= ObservableExpressionPropertyChangedHandler;
            DisposePastAThrow(observableExpression, ref alsoThrown);
        }
    }

    void ObserveHeldWithAccess(HeldElements<TElement> held, List<(Projection Item, int Weight)> observed, ref FaultList? faultList)
    {
        heardNumber = held.Number;
        foreach (var element in held)
        {
            if (ObserveElementForPlacementWithAccess(element, observed) is { } fault)
                (faultList ??= new()).Add(new EvaluationFaultException(element, fault, observed[^1].Item.ObservableExpression));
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
            CollectionsMarshal.GetValueRefOrNullRef(observableExpressionStates!, nodes[i].Item.ObservableExpression).Nodes.Add(nodes[i]);
        return nodes;
    }

    private protected override List<Exception>? LetGoOfHeldForOccurrences(List<IDisposable?> leaving)
    {
        using (ObservedLock.EnterPastInterrupts(access, this, LockKind.Access))
            return LetGoOfHeldForOccurrencesWithAccess(leaving);
    }

    /// <summary>
    /// Takes the source up and evaluates what it held without holding it, taking what the elements announced as it did, and then what the source announced meanwhile (see <see cref="ObservableCollectionQuery{TElement}.TakeUp"/>); a throw in observing it or taking what the elements announced leaves the query holding nothing and subscribed to nothing
    /// </summary>
    protected override void OnInitialization()
    {
        using var building = BuildWithoutHolding();
        Queue<object>? observationsHeard;
        using (ObservedLock.Enter(access, this, LockKind.Access))
        {
            var sourceTaking = new SourceTaking(this, true);
            var observed = false;
            FaultList? faultList = null;
            var unplaced = new List<(Projection Item, int Weight)>(source.HasIndexerPenalty ? 0 : Math.Min(source.HeldCount, placementChunk));
            try
            {
                ObserveHeldWithAccess(source.TakeUp(this, ref sourceSubscription, out var sourceFault), unplaced, ref faultList);
                OperationFault = faultList?.Fault;
                InheritOperationFault(sourceFault);
                observed = true;
                sourceTaking.Dispose();
            }
            catch
            {
                if (!observed)
                    LetGoOfUnplacedWithAccess(unplaced);
                released = true;
                ExceptionDispatchInfo? alsoThrown = null;
                ReleaseObservationsWithAccess(ref alsoThrown);
                if (!observed)
                    sourceTaking.Dispose();
                throw;
            }
            observationsHeard = sourceSubscription.Heard?.StopHearingObservations();
        }
        TakeObservationsHeard(observationsHeard, TakeObservationHeard);
        source.HoldToEndTakingUp(sourceSubscription);
    }

    void TakeObservationHeard(object observation)
    {
        if (observation is UnheardObservation<TElement, TResult> placeholder)
            HearUnheard(placeholder);
        else
            ObservableExpressionPropertyChanged(observation, ObservableExpression.EvaluationPropertyChangedEventArgs);
    }

    /// <summary>
    /// Lets go of every observation of an element as many times as it is placed; one whose letting go throws does not keep the others from being let go of, and the first exception is kept in the place specified for the caller to throw once it has finished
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

    /// <summary>
    /// Finds what the query keeps of an observation, which is a null reference where it keeps nothing of it, including where it has yet to keep anything at all
    /// </summary>
    ref (Projection Projection, NodeSet<Projection> Nodes, Exception? Fault) StateOfWithAccess(IObservableExpression<TElement, TResult> observableExpression)
    {
        if (observableExpressionStates is { } states)
            return ref CollectionsMarshal.GetValueRefOrNullRef(states, observableExpression);
        return ref Unsafe.NullRef<(Projection Projection, NodeSet<Projection> Nodes, Exception? Fault)>();
    }

    void ReleaseProjectionWithAccess(PrefixWeightedSequenceNode<Projection> node)
    {
        var observableExpression = node.Item.ObservableExpression;
        ref var state = ref CollectionsMarshal.GetValueRefOrNullRef(observableExpressionStates!, observableExpression);
        state.Nodes.Remove(node);
        if (state.Nodes.Count == 0)
        {
            observableExpressionStates!.Remove(observableExpression);
            observableExpression.PropertyChanged -= ObservableExpressionPropertyChangedHandler;
        }
        DisposeWhileMutating(observableExpression);
    }

    void ReplaceAtWithAccess(int index, TResult oldResult, TResult newResult)
    {
        if (TryBeginEnumerationSnapshotPatchWithAccess(out var snapshot) && index < snapshot.Count)
            snapshot[index] = newResult;
        OnCollectionChanged(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Replace, newResult, oldResult, index));
    }

    NotifyCollectionChangedEventArgs ResetWithAccess()
    {
        if (observableExpressionStates is { } states)
        {
            foreach (var (observableExpression, state) in states)
            {
                observableExpression.PropertyChanged -= ObservableExpressionPropertyChangedHandler;
                for (int i = 0, ii = state.Nodes.Count; i < ii; ++i)
                    DisposeWhileMutating(observableExpression);
            }
            states.Clear();
        }
        positions.Clear();
        InvalidateEnumerationSnapshotWithAccess();
        FaultList? faultList = null;
        pendingSourceChanges?.Clear();
        ObserveSourceWithAccess(ref faultList);
        OperationFault = faultList?.Fault;
        return new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Reset);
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
    /// Takes a change of the source, and then, once what the change itself announces has been announced, what each observation which announced a change on this thread while the change was being taken evaluates to now; what taking either throws is thrown once both have been tried, the change's first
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
                            var observableExpression = node.Item.ObservableExpression;
                            var fault = observableExpressionStates![observableExpression].Fault;
                            var argument = observableExpression.Argument;
                            ReleaseProjectionWithAccess(node);
                            if (fault is not null)
                            {
                                faultList ??= new FaultList(OwnOperationFault);
                                faultList.RemoveOccurrence(observableExpression);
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
                                (faultList ??= new FaultList(OwnOperationFault)).Add(new EvaluationFaultException(element, fault, positions.NodeAt(e.NewStartingIndex).Item.ObservableExpression));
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
                                    (faultList ??= new FaultList(OwnOperationFault)).Add(new EvaluationFaultException(element, fault, observed[^1].Item.ObservableExpression));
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

    private protected override void TearDown()
    {
        if (!TryEnterToTearDown(access, out var entered))
            return;
        ExceptionDispatchInfo? thrown = null;
        using (entered)
        {
            released = true;
            if (takingSource > 0)
                releasePending = true;
            else
                ReleaseObservationsWithAccess(ref thrown);
            source.UnsubscribeDependent(sourceSubscription);
            enumerationSnapshot = null;
            enumerationSnapshotShared = false;
        }
        RemovedFromCache();
        thrown?.Throw();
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
