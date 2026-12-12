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
    /// Tells elements apart as the ordering keeps them, each object by itself where elements are references, so that two equal objects are held and followed apart as LINQ orders them, and by value where they are not
    /// </summary>
    static readonly IEqualityComparer<TElement> elementIdentity = typeof(TElement).IsValueType ? EqualityComparer<TElement>.Default : (IEqualityComparer<TElement>)(object)ReferenceEqualityComparer.Instance;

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
        entries = new(elementIdentity);
        positions = new();
        SelectorsAndDirections = selectorsAndDirections;
        keySelectors = [..selectorsAndDirections.Select(selectorAndDirection => SharedKeySelector(selectorAndDirection.keySelectorExpression))];
        comparer = new([..selectorsAndDirections.Select(selectorAndDirection => selectorAndDirection.isDescending)]);
        if (collectionObserver.Engine.ObservesElementsDirectly)
        {
            if (typeof(TElement).IsValueType)
            {
                WhyElementsAreNotObservedDirectly = "its elements are of a value type";
                return;
            }
            if (keySelectors.Length > maximumKeysObservedDirectly)
            {
                WhyElementsAreNotObservedDirectly = $"it orders by {keySelectors.Length} keys, more than the {maximumKeysObservedDirectly} an ordering observes its elements itself by";
                return;
            }
            var listeners = new ElementListener<TElement, IComparable>[keySelectors.Length];
            for (var i = 0; i < listeners.Length; ++i)
            {
                if (collectionObserver.ElementSourcedEvaluator(keySelectors[i], out var ineligibility) is not { } evaluator)
                {
                    WhyElementsAreNotObservedDirectly = ineligibility;
                    return;
                }
                listeners[i] = new(collectionObserver, collectionObserver.Engine, keySelectors[i], evaluator, new KeyOwner(this, i)) { OwnerHoldsByThread = listeners.Length == 1 };
            }
            keyListeners = listeners;
            takesAtOnceByThread = listeners.Length == 1 && listeners[0].TakesAtOnce && listeners[0].EndsAtOnce(default);
        }
    }

    /// <summary>
    /// Takes what the listener of one key selector hears for the query, where the query listens to its elements themselves instead of observing each of their keys
    /// </summary>
    sealed class KeyOwner(ObservableCollectionOrderByQuery<TElement> query, int keyIndex) :
        IElementListenerOwner
    {
        bool IElementListenerOwner.ElementChanged(object element, long wanted) =>
            query.KeyOfElementChanged(element, keyIndex, wanted);

        void IElementListenerOwner.ChangedByAnotherSender(object sender) =>
            query.KeyChangedByAnotherSender(keyIndex, sender);

        void IElementListenerOwner.SharedChanged() =>
            query.KeyOfEveryElementChanged(keyIndex);

        bool IElementListenerOwner.TakenAtOnce(object element) =>
            query.KeyTakenAtOnce(element);

        void IElementListenerOwner.UnitChanged(object unit) =>
            query.KeyObservedApartChanged((ObservableCollectionOrderingComparer<TElement>.Entry)unit, keyIndex);
    }

    /// <summary>
    /// What one thread holds as it takes a change of what one key's selector shares: the elements in the order they are taken, what is noted of each, the evaluation of each still to be committed, and those still to be committed in the order they joined; a change the same thread makes meanwhile of one of these elements is taken as an ordering observing each key takes it
    /// </summary>
    sealed class KeyTake(ObservableCollectionOrderByQuery<TElement> query, int keyIndex, ObservableCollectionOrderingComparer<TElement>.Entry[] units, int unitCount, KeyTake? outer)
    {
        internal const byte None = 0;
        internal const byte Held = 1;
        internal const byte Joined = 2;
        internal const byte TakenSingly = 3;

        Dictionary<ObservableCollectionOrderingComparer<TElement>.Entry, int>? indices;
        internal readonly bool[] Again = new bool[unitCount];
        internal List<ObservableCollectionOrderingComparer<TElement>.Entry>? Arrived;
        internal readonly bool[] Asked = new bool[unitCount];
        internal readonly ElementListener<TElement, IComparable>.Change[] Changes = new ElementListener<TElement, IComparable>.Change[unitCount];
        internal bool Committing;
        internal readonly IComparable?[] Comparables = new IComparable?[unitCount];
        internal int Evaluating = -1;
        internal bool EvaluatingAsked;
        internal readonly Exception?[] Faults = new Exception?[unitCount];
        internal readonly int KeyIndex = keyIndex;
        internal readonly IComparable?[] KeptComparables = new IComparable?[unitCount];
        internal readonly Exception?[] KeptFaults = new Exception?[unitCount];
        internal readonly KeyTake? Outer = outer;
        internal readonly int[] Pending = new int[unitCount];
        internal int PendingCount;
        internal readonly ObservableCollectionOrderByQuery<TElement> Query = query;
        internal int Reevaluating = -1;
        internal readonly byte[] States = new byte[unitCount];
        internal ExceptionDispatchInfo? Thrown;
        internal readonly int UnitCount = unitCount;
        internal readonly ObservableCollectionOrderingComparer<TElement>.Entry[] Units = units;

        /// <summary>
        /// Finds where among the elements taken an element stands, where it is one of them
        /// </summary>
        internal bool IndexOf(ObservableCollectionOrderingComparer<TElement>.Entry entry, out int index)
        {
            if (indices is null)
            {
                indices = new(UnitCount, ReferenceEqualityComparer.Instance);
                for (var i = 0; i < UnitCount; ++i)
                    indices[Units[i]] = i;
            }
            return indices.TryGetValue(entry, out index);
        }

        /// <summary>
        /// Notes an element's evaluation as one to be committed in its turn, with what was begun for it and the key and fault it had as it was held, or the element as one to be taken by itself in its turn, the element joining those still to be committed where it had not
        /// </summary>
        internal void Join(int index, byte state, IComparable? comparable = null, Exception? fault = null, bool again = false, bool asked = false, ElementListener<TElement, IComparable>.Change change = default)
        {
            if (States[index] is not (Joined or TakenSingly))
                Pending[PendingCount++] = index;
            States[index] = state;
            Comparables[index] = comparable;
            Faults[index] = fault;
            Again[index] = again;
            Asked[index] = asked;
            Changes[index] = change;
        }

        /// <summary>
        /// Notes the key and fault an element had as the take held it, which its commit compares what it evaluated with
        /// </summary>
        internal void Keep(int index, IComparable? comparable, Exception? fault)
        {
            KeptComparables[index] = comparable;
            KeptFaults[index] = fault;
        }
    }

    /// <summary>
    /// The change of what a key's selector shares the calling thread is taking for this kind of query, the one it took up before reached through <see cref="KeyTake.Outer"/>
    /// </summary>
    [ThreadStatic]
    static KeyTake? currentTake;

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
    /// <summary>
    /// What a listener asks of every unit for a change of a member its lambda reads outside every operand not always evaluated, or of an unnamed member, which every unit heeds
    /// </summary>
    const long heededAlways = -1;
    /// <summary>
    /// The bit of an entry's claim word which is set, with the lock held, as the entry is let go of, where the ordering takes changes at once, so that a change which found the entry before it was let go of cannot claim it with no lock held, and one which claimed it first did so before the entry was let go of, so that an entry made anew for the element is evaluated after that change was stored
    /// </summary>
    const long left = 1L << 62;
    const int maximumEnumerationSnapshotPatches = 128;
    /// <summary>
    /// The most keys an ordering observes its elements itself by, each key having two bits of an entry's claim word; one by more builds an observation of each key of each element
    /// </summary>
    const int maximumKeysObservedDirectly = 32;

    readonly object access;
    /// <summary>
    /// The entry of each element, by the element itself, where the ordering orders by one key whose listener takes changes at once, found by a change of an element with no lock held; kept and removed with the lock held, and emptied in place as the ordering is, so that elements arriving after find the room it had
    /// </summary>
    ReferenceTable? atOnceEntries;
    /// <summary>
    /// How many entries the table of entries found at once is made with room for, which is the most elements the source has held as the ordering observed all of it, until the table is first made
    /// </summary>
    int atOnceRoom;
    /// <summary>
    /// Whether the ordering orders by one key whose listener holds an entry by a thread's own number and so offers a change of an element to be taken at once by <see cref="KeyTakenAtOnce"/>, which it does where that listener takes changes at once and its key records nothing of what it reads
    /// </summary>
    readonly bool takesAtOnceByThread;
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
        /// <summary>
    /// Counts the elements whose keys the query has evaluated itself, by which it knows the order they were first evaluated in
    /// </summary>
    long arrivals;
    /// <summary>
    /// What evaluates each key selector where every one of them reads nothing which can change but members of the element and what reads nothing of it, in which case no key of an element is observed; otherwise nothing
    /// </summary>
    readonly ElementListener<TElement, IComparable>[]? keyListeners;
    /// <summary>
    /// The first thing a handler threw while what a source change had produced so far was raised, thrown once that source change has been followed to its end
    /// </summary>
    ExceptionDispatchInfo? thrownWhileFollowing;
    /// <summary>
    /// The elements to which listening by a key threw, which are listened to by none of the keys, listened to again as an occurrence of one next arrives, and not stopped listening to, as nothing is listening; where the query builds an observation of each key instead, the elements an observation of a key of which could not be built, whose keys are held by an <see cref="UnheardObservation{TArgument, TResult}"/> each, hearing what the key reads for the element but the element itself, until an occurrence of one arrives whose observations can be built
    /// </summary>
    HashSet<object>? unheard;
    /// <summary>
    /// What following what a stand-in's element reads threw as the stand-in was evaluated outside a source change, kept until its key has been taken
    /// </summary>
    ExceptionDispatchInfo? hearingUnheardThrew;
    UnheardLambda<TElement, IComparable>?[]? unheardLambdas;
    readonly Expression<Func<TElement, IComparable>>[] keySelectors;
    /// <summary>
    /// The changes the source announced while this query was following another, in the order they were announced, made with the first of them
    /// </summary>
    Queue<NotifyCollectionChangedEventArgs>? pendingSourceChanges;
    readonly PrefixWeightedSequence<ObservableCollectionOrderingComparer<TElement>.Entry> positions;
    /// <summary>
    /// The elements which have left the query but which threw as it stopped listening to them, so that a change they announce still reaches it and is not taken for one announced by another sender, held weakly so that the query keeps none of them alive
    /// </summary>
    ConditionalWeakTable<object, object>? stillHeard;
    bool released;
    /// <summary>
    /// Whether the query has warned that an object which is not one of its elements announced a change to it, which it does once
    /// </summary>
    int warnedOfAnotherSender;
    readonly ObservableRangeCollection<TElement> results;
    readonly List<TElement> singleOccurrence = [default!];
    readonly ObservableCollectionQuery<TElement> source;
    ObservableQuerySubscription? sourceSubscription;
    int withheldOccurrences;

    internal readonly IReadOnlyList<(Expression<Func<TElement, IComparable>> keySelectorExpression, bool isDescending)> SelectorsAndDirections;
    /// <summary>
    /// Why the ordering builds an observation of each key of each element though its observer observes elements directly, where it does
    /// </summary>
    internal readonly string? WhyElementsAreNotObservedDirectly;

    public override TElement this[int index]
    {
        get
        {
            using (ObservedLock.Enter(access, this, LockKind.Access))
                return results[index];
        }
    }

    public override int CachedObservableQueries
    {
        get
        {
            var count = base.CachedObservableQueries;
            using (ObservedLock.Enter(access, this, LockKind.Access))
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
            using (ObservedLock.Enter(access, this, LockKind.Access))
                return results.Count;
        }
    }

    /// <summary>
    /// Yields the one handler this query attaches to every key it observes, since a method group converts to a new delegate at each conversion
    /// </summary>
    PropertyChangedEventHandler KeyEvaluationChangedHandler =>
        keyEvaluationChangedHandler ??= KeyEvaluationChanged;

    protected override bool Dispose(bool disposing)
    {
        if (disposing)
        {
            var removedFromCache = source.QueryDisposed(this);
            if (removedFromCache)
                using (ObservedLock.Enter(access, this, LockKind.Access))
                {
                    released = true;
                    if (sourceSubscription is not null)
                        source.UnsubscribeDependent(sourceSubscription);
                    ((INotifyPropertyChanged)results).PropertyChanged -= ResultsPropertyChanged;
                    results.CollectionChanged -= ResultsCollectionChanged;
                    ExceptionDispatchInfo? thrown = null;
                    ReleaseEntriesWithAccess(ref thrown);
                    if (keyListeners is { } listeners)
                        for (var i = 0; i < listeners.Length; ++i)
                            try
                            {
                                listeners[i].Release();
                            }
                            catch (Exception ex)
                            {
                                thrown ??= ExceptionDispatchInfo.Capture(ex);
                            }
                    RemovedFromCache();
                    thrown?.Throw();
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
        using (ObservedLock.Enter(access, this, LockKind.Access))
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
            HearAgainWithAccess(element);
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
        ExceptionDispatchInfo? comparingThrew = null;
        ExceptionDispatchInfo? thrown = null;
        try
        {
            using (var notificationDeferral = DeferNotificationsUntilMutationCompletes())
                using (ObservedLock.Enter(access, this, LockKind.Access))
                    if (!released)
                    {
                        keyChanged = KeyEvaluationChangedWithAccess(observation, ref comparingThrew);
                        TakeFaultWithAccess();
                    }
            if (keyChanged)
                NotifyDependents(KeysChangedNotification);
        }
        catch (Exception ex)
        {
            thrown = ExceptionDispatchInfo.Capture(ex);
        }
        (comparingThrew ?? thrown)?.Throw();
    }

    /// <summary>
    /// Evaluates again a key held by an <see cref="UnheardObservation{TArgument, TResult}"/> once something its selector reads for the element other than the element itself changed, as the query cannot hear the element but can hear that, taking what it evaluates to as it takes what any observation of a key announces
    /// </summary>
    void HearUnheard(UnheardObservation<TElement, IComparable> placeholder)
    {
        var keyChanged = false;
        ExceptionDispatchInfo? comparingThrew = null;
        ExceptionDispatchInfo? thrown = null;
        try
        {
            using (var notificationDeferral = DeferNotificationsUntilMutationCompletes())
                using (ObservedLock.Enter(access, this, LockKind.Access))
                    if (!released && !placeholder.IsDisposed)
                    {
                        placeholder.Evaluate();
                        comparingThrew = hearingUnheardThrew;
                        hearingUnheardThrew = null;
                        keyChanged = KeyEvaluationChangedWithAccess(placeholder, ref comparingThrew);
                        TakeFaultWithAccess();
                    }
            if (keyChanged)
                NotifyDependents(KeysChangedNotification);
        }
        catch (Exception ex)
        {
            thrown = ExceptionDispatchInfo.Capture(ex);
        }
        (comparingThrew ?? thrown)?.Throw();
    }

    /// <summary>
    /// Evaluates one key of every element again for a change an object which is not one of the query's elements announced, warning the observer's logger the first time the query hears such a change by any of its keys
    /// </summary>
    void KeyChangedByAnotherSender(int keyIndex, object sender)
    {
        if (Interlocked.Exchange(ref warnedOfAnotherSender, 1) == 0)
            collectionObserver.WarnElementChangeAnnouncedByAnotherSender(ToString(), sender.GetType());
        KeyOfEveryElementChanged(keyIndex);
    }

    /// <summary>
    /// Takes up a new evaluation of one key of an element, which moves the element where it stays in the order, takes it out where the key began faulting and puts it back where the last of its keys stopped
    /// </summary>
    /// <returns><c>true</c> if the key changed; otherwise, <c>false</c></returns>
    bool KeyEvaluationChangedWithAccess(IObservableExpression<TElement, IComparable> observation, ref ExceptionDispatchInfo? comparingThrew)
    {
        if (!entries.TryGetValue(observation.Argument, out var entry))
            return false;
        var keyCount = keySelectors.Length;
        var keyIndex = 0;
        while (keyIndex < keyCount && !ReferenceEquals(entry.KeyAt(keyIndex).Observation, observation))
            ++keyIndex;
        if (keyIndex == keyCount)
            return false;
        var (fault, comparable) = observation.Evaluation;
        return KeyChangedWithAccess(entry, keyIndex, fault, comparable, ref comparingThrew);
    }

    bool KeyOfElementChanged(object element, int keyIndex, long wanted)
    {
        for (var take = currentTake; take is not null; take = take.Outer)
            if (ReferenceEquals(take.Query, this) && take.KeyIndex == keyIndex)
            {
                if (TakeKeyWithinTake(take, element, wanted))
                    return true;
                break;
            }
        ObservableCollectionOrderingComparer<TElement>.Entry? entry;
        ElementListener<TElement, IComparable>.Change begun;
        IComparable? keptComparable;
        Exception? keptFault;
        bool faultPending;
        var heldByThread = false;
        ElementListener<TElement, IComparable>.Taking? taking = null;
        using (ObservedLock.Enter(access, this, LockKind.Access))
        {
            if (released)
                return true;
            if (element is not TElement typed || !entries.TryGetValue(typed, out entry) || !ReferenceEquals(entry.Element, element))
                return stillHeard is { } heard && heard.TryGetValue(element, out _);
            var listener = keyListeners![keyIndex];
            if (!listener.Heeds(entry, wanted))
                return true;
            begun = listener.Begin(entry);
            if (begun.Apart is not null)
                return true;
            ref var key = ref entry.KeyAt(keyIndex);
            keptComparable = key.Comparable;
            keptFault = key.Fault;
            faultPending = faultsChanged;
            if (keptFault is null && !faultPending && listener.ClaimByThreadWithAccess(ref entry.Claims, begun))
                heldByThread = true;
            else if (!listener.ClaimWithAccess(ref entry.Claims, keyIndex, entry, out taking))
                return true;
        }
        if (heldByThread)
        {
            var listener = keyListeners![keyIndex];
            var comparable = listener.EvaluateHeldByThread(ref entry.Claims, entry.Element, out var fault);
            if (fault is null && KeyEquals(keptComparable, ref comparable, ref fault) && listener.RelinquishHeldByThread(ref entry.Claims))
                return true;
            TakeClaimedKeyChange(entry, keyIndex, listener.HoldOrdinarily(ref entry.Claims), true, begun, keptComparable, keptFault, faultPending, true, comparable, fault);
        }
        else
            TakeClaimedKeyChange(entry, keyIndex, taking!, true, begun, keptComparable, keptFault, faultPending, false, null, null);
        return true;
    }

    /// <summary>
    /// Takes a change of an element at once on the calling thread, with no lock held, where the ordering orders by one key whose listener takes changes at once: the element's entry is found in the table kept for the purpose and claimed by the thread's own number, and the key is evaluated once; where it is the key the entry has, with no fault before or after and none waiting to be published, the entry is let go by one compare-exchange, and otherwise, or where that fails because the entry was asked for meanwhile, the change goes on the ordinary way with the evaluation made, begun by the key and fault read under the claim, so that the lock is taken once, to commit; an entry kept in the table is never observed apart, since an entry is observed apart only as it arrives or where an evaluation reaches beyond the element, which a key held by a thread's number never does. Only the thread holding the entry writes its key, and the claim orders this thread's reading of it after the last holder's writing
    /// </summary>
    bool KeyTakenAtOnce(object element)
    {
        if (Volatile.Read(ref atOnceEntries) is not { } table || table.Find(element) is not ObservableCollectionOrderingComparer<TElement>.Entry entry || !ReferenceEquals(entry.Element, element))
            return false;
        var listener = keyListeners![0];
        ref var word = ref entry.Claims;
        if (!listener.ClaimByThread(ref word, out var held))
            return false;
        ref var key = ref entry.KeyAt(0);
        var keptComparable = key.Comparable;
        var keptFault = key.Fault;
        var comparable = listener.EvaluateHeldByThread(ref word, entry.Element, out var fault);
        var faultPending = Volatile.Read(ref faultsChanged);
        if (fault is null && keptFault is null && !faultPending && KeyEquals(keptComparable, ref comparable, ref fault) && Interlocked.CompareExchange(ref word, 0, held) == held)
            return true;
        TakeClaimedKeyChange(entry, 0, listener.HoldOrdinarily(ref word), true, default, keptComparable, keptFault, faultPending, true, comparable, fault);
        return true;
    }

    /// <summary>
    /// Determines whether a key evaluated for a change is the key the element has, a comparison which throws becoming the key's fault, as it does for an observation of the key, which compares what it evaluated to before with what it evaluates to now: the change then goes on as one which faulted the key, taking the element out until its key compares cleanly again
    /// </summary>
    /// <returns><c>true</c> if the evaluated key equals the one the element has; otherwise, <c>false</c></returns>
    static bool KeyEquals(IComparable? kept, ref IComparable? evaluated, ref Exception? fault)
    {
        try
        {
            return Equals(kept, evaluated);
        }
        catch (Exception ex)
        {
            fault = ex;
            evaluated = null;
            return false;
        }
    }

    /// <summary>
    /// Keeps an element's entry where a change of the element taken at once finds it, once its key and fault are recorded and not before
    /// </summary>
    void KeepAtOnceWithAccess(ObservableCollectionOrderingComparer<TElement>.Entry entry)
    {
        if (released)
            return;
        var table = atOnceEntries;
        if (table is null || table.IsFull)
            Volatile.Write(ref atOnceEntries, table = table is null ? ReferenceTable.WithRoomFor(atOnceRoom) : table.Regrown());
        table.Keep(entry.Element!, entry);
    }

    /// <summary>
    /// Evaluates one key of every element once the propagation of a change to what its selector shares has ended, in the order the elements' keys were first evaluated, which is the order an observation of each key would announce in, and in two phases as an ordering observing each key announces: first each element is held and its key evaluated once, an element whose key and fault the evaluation leaves as they were with nothing to record or asked for being let go and every other joining those to be committed with its evaluation; then each is committed in the order it joined, or evaluated again where another change of it was asked for meanwhile or its evaluation asked for another from within itself, elements whose key is observed apart being taken by themselves in their turn. A change the same thread makes of an element meanwhile is taken by <see cref="TakeKeyWithinTake"/>
    /// </summary>
    void KeyOfEveryElementChanged(int keyIndex)
    {
        for (var enclosing = currentTake; enclosing is not null; enclosing = enclosing.Outer)
            if (ReferenceEquals(enclosing.Query, this) && enclosing.KeyIndex == keyIndex)
            {
                TakeSharedChangeWithinTake(enclosing);
                return;
            }
        ObservableCollectionOrderingComparer<TElement>.Entry[] units;
        long[] order;
        int unitCount;
        var isInOrder = true;
        using (ObservedLock.Enter(access, this, LockKind.Access))
        {
            if (released || entries.Count == 0)
                return;
            unitCount = entries.Count;
            units = ArrayPool<ObservableCollectionOrderingComparer<TElement>.Entry>.Shared.Rent(unitCount);
            order = ArrayPool<long>.Shared.Rent(unitCount);
            var i = 0;
            var last = long.MinValue;
            foreach (var entry in entries.Values)
            {
                var arrival = entry.Arrival;
                if (arrival < last)
                    isInOrder = false;
                last = arrival;
                units[i] = entry;
                order[i++] = arrival;
            }
        }
        var listener = keyListeners![keyIndex];
        var take = new KeyTake(this, keyIndex, units, unitCount, currentTake);
        var taking = listener.BeginRun();
        currentTake = take;
        try
        {
            if (!isInOrder)
                Array.Sort(order, units, 0, unitCount);
            for (var i = 0; i < unitCount; ++i)
                if (take.States[i] == KeyTake.None)
                    EvaluateKeyInTake(take, i, taking);
            take.Committing = true;
            for (var p = 0; p < take.PendingCount; ++p)
            {
                var i = take.Pending[p];
                var state = take.States[i];
                if (state is not (KeyTake.Joined or KeyTake.TakenSingly))
                    continue;
                take.States[i] = KeyTake.None;
                var entry = units[i];
                try
                {
                    if (state == KeyTake.TakenSingly)
                        TakeKeyChange(entry, keyIndex);
                    else if (take.Again[i] || (Volatile.Read(ref entry.Claims) & 2L << 2 * keyIndex) != 0)
                        TakeClaimedKeyChange(entry, keyIndex, listener.TakingForRun(take.Asked[i], false), false, default, null, null, false, false, null, null);
                    else
                        TakeClaimedKeyChange(entry, keyIndex, listener.TakingForRun(false, true), true, take.Changes[i], take.KeptComparables[i], take.KeptFaults[i], false, true, take.Comparables[i], take.Faults[i]);
                }
                catch (Exception ex)
                {
                    take.Thrown ??= ExceptionDispatchInfo.Capture(ex);
                }
            }
            for (var a = 0; take.Arrived is { } arrived && a < arrived.Count; ++a)
                try
                {
                    TakeKeyChange(arrived[a], keyIndex);
                }
                catch (Exception ex)
                {
                    take.Thrown ??= ExceptionDispatchInfo.Capture(ex);
                }
        }
        finally
        {
            currentTake = take.Outer;
            try
            {
                for (var i = 0; i < unitCount; ++i)
                    if (take.States[i] is KeyTake.Held or KeyTake.Joined)
                        listener.Abandon(ref units[i].Claims, keyIndex, taking);
                listener.EndRun(taking);
            }
            catch (Exception ex)
            {
                take.Thrown ??= ExceptionDispatchInfo.Capture(ex);
            }
            Array.Clear(units, 0, unitCount);
            ArrayPool<ObservableCollectionOrderingComparer<TElement>.Entry>.Shared.Return(units);
            ArrayPool<long>.Shared.Return(order);
        }
        take.Thrown?.Throw();
    }

    /// <summary>
    /// Holds and evaluates one key of an element in the first phase of a change of what the key's selector shares, once, with the one state of the change: an element whose key and fault the evaluation leaves as they were with nothing to record or asked for is let go, and any other joins those to be committed with its evaluation; an element which has left is passed over, one another thread holds is left to it, and one whose key is observed apart is taken by itself in its turn
    /// </summary>
    void EvaluateKeyInTake(KeyTake take, int i, ElementListener<TElement, IComparable>.Taking taking)
    {
        var keyIndex = take.KeyIndex;
        var listener = keyListeners![keyIndex];
        var entry = take.Units[i];
        ElementListener<TElement, IComparable>.Change change;
        IComparable? keptComparable;
        Exception? keptFault;
        bool faultPending;
        using (ObservedLock.Enter(access, this, LockKind.Access))
        {
            if (released || !entries.TryGetValue(entry.Element, out var current) || !ReferenceEquals(current, entry))
                return;
            change = listener.Begin(entry);
            if (change.Apart is not null)
            {
                take.Join(i, KeyTake.TakenSingly);
                return;
            }
            if (!listener.Hold(ref entry.Claims, keyIndex, entry))
                return;
            take.States[i] = KeyTake.Held;
            ref var key = ref entry.KeyAt(keyIndex);
            keptComparable = key.Comparable;
            keptFault = key.Fault;
            faultPending = faultsChanged;
            take.Keep(i, keptComparable, keptFault);
        }
        taking.AskedByItself = false;
        taking.RoundsAskedByItself = 0;
        take.Evaluating = i;
        take.EvaluatingAsked = false;
        try
        {
            var comparable = listener.EvaluateChange(entry.Element, entry, taking, ref change, out var fault);
            take.Evaluating = -1;
            var asked = take.EvaluatingAsked || taking.AskedByItself;
            if (change.Built is not null)
            {
                ElementListener<TElement, IComparable>.Discard(ref change);
                take.Join(i, KeyTake.Joined, null, null, true, asked);
                return;
            }
            if (!asked && fault is null && keptFault is null && !faultPending && listener.EndsAtOnce(change) && KeyEquals(keptComparable, ref comparable, ref fault))
            {
                take.States[i] = KeyTake.None;
                if (listener.Relinquish(ref entry.Claims, keyIndex, taking))
                    take.Join(i, KeyTake.Joined, null, null, true, false);
                return;
            }
            take.Join(i, KeyTake.Joined, comparable, fault, asked, asked, change);
        }
        catch (Exception ex)
        {
            take.Evaluating = -1;
            take.Thrown ??= ExceptionDispatchInfo.Capture(ex);
            ElementListener<TElement, IComparable>.Discard(ref change);
            take.Join(i, KeyTake.Joined, null, null, true, false);
        }
        finally
        {
            taking.AskedByItself = false;
            taking.RoundsAskedByItself = 0;
        }
    }

    /// <summary>
    /// Takes a change the calling thread makes of an element while it takes a change of what one key's selector shares, as an ordering observing each key takes it, yielding whether it did; a change of a member the element's key does not read is passed over, what an element still to be committed reads being what its noted evaluation read: in the first phase, an element still to be committed is evaluated again and keeps its turn, and any other the change moves joins those still to be committed; once elements are being committed, an element still to be committed is evaluated again and keeps its turn where that yields what is noted for it, and is committed at once where it does not; anything else is left to be taken as any change is
    /// </summary>
    bool TakeKeyWithinTake(KeyTake take, object element, long wanted)
    {
        var listener = keyListeners![take.KeyIndex];
        ObservableCollectionOrderingComparer<TElement>.Entry? entry;
        int i;
        using (ObservedLock.Enter(access, this, LockKind.Access))
        {
            if (released || element is not TElement typed || !entries.TryGetValue(typed, out entry) || !ReferenceEquals(entry.Element, element) || !take.IndexOf(entry, out i))
                return false;
            if (i != take.Evaluating && i != take.Reevaluating && !(take.States[i] == KeyTake.Joined && !take.Again[i] ? wanted == heededAlways || listener.EndsAtOnce(default) || (take.Changes[i].Reached & wanted) != 0 : listener.Heeds(entry, wanted)))
                return true;
        }
        if (i == take.Evaluating)
        {
            take.EvaluatingAsked = true;
            return true;
        }
        return TakeUnitWithinTake(take, i);
    }

    /// <summary>
    /// Takes a change the calling thread makes of what one key's selector shares while it takes another such change of the same key, within that change and in its order, as an ordering observing each key takes it: the element being evaluated is to be evaluated again and joins those to be committed now, each element still to be committed is evaluated again by the rules of <see cref="TakeKeyWithinTake"/>, an element not yet taken is evaluated at once and joins them where the change moves it, and an element which has arrived since that change began is taken once that change has committed its own
    /// </summary>
    void TakeSharedChangeWithinTake(KeyTake take)
    {
        ExceptionDispatchInfo? thrown = null;
        for (var i = 0; i < take.UnitCount; ++i)
            try
            {
                if (i == take.Evaluating)
                {
                    take.EvaluatingAsked = true;
                    take.Join(i, KeyTake.Joined, null, null, true, true);
                }
                else if (take.States[i] != KeyTake.TakenSingly && !TakeUnitWithinTake(take, i))
                    TakeKeyChange(take.Units[i], take.KeyIndex);
            }
            catch (Exception ex)
            {
                thrown ??= ExceptionDispatchInfo.Capture(ex);
            }
        using (ObservedLock.Enter(access, this, LockKind.Access))
            if (!released)
                foreach (var entry in entries.Values)
                    if (!take.IndexOf(entry, out _) && !(take.Arrived?.Contains(entry) ?? false))
                        (take.Arrived ??= []).Add(entry);
        thrown?.Throw();
    }

    /// <summary>
    /// Takes a change the calling thread makes of one element of a take while it takes it, as <see cref="TakeKeyWithinTake"/> describes, yielding whether it did
    /// </summary>
    bool TakeUnitWithinTake(KeyTake take, int i)
    {
        var keyIndex = take.KeyIndex;
        var listener = keyListeners![keyIndex];
        var entry = take.Units[i];
        if (i == take.Reevaluating)
            return false;
        var state = take.States[i];
        if (state is KeyTake.TakenSingly or KeyTake.Held)
            return false;
        if (state == KeyTake.Joined)
        {
            var (settled, comparable, fault, asked, change) = ReevaluateKeyInTake(take, i);
            if (!settled)
            {
                take.Again[i] = true;
                return true;
            }
            if (!take.Committing || !asked && fault is null && take.Faults[i] is null && !take.Again[i] && KeyEquals(take.Comparables[i], ref comparable, ref fault))
            {
                var stale = take.Changes[i];
                take.Join(i, KeyTake.Joined, comparable, fault, asked || take.Again[i], asked, change);
                if (stale.Built is not null)
                    ElementListener<TElement, IComparable>.Discard(ref stale);
                return true;
            }
            take.States[i] = KeyTake.None;
            take.Changes[i] = default;
            TakeClaimedKeyChange(entry, keyIndex, listener.TakingForRun(asked, true), true, change, take.KeptComparables[i], take.KeptFaults[i], false, true, comparable, fault);
            return true;
        }
        if (take.Committing)
            return false;
        IComparable? keptComparable;
        Exception? keptFault;
        bool faultPending;
        using (ObservedLock.Enter(access, this, LockKind.Access))
        {
            if (released || !entries.TryGetValue(entry.Element, out var current) || !ReferenceEquals(current, entry) || listener.IsObservedApart(entry))
                return false;
            if (!listener.Hold(ref entry.Claims, keyIndex, entry))
                return true;
            take.States[i] = KeyTake.Held;
            ref var key = ref entry.KeyAt(keyIndex);
            keptComparable = key.Comparable;
            keptFault = key.Fault;
            faultPending = faultsChanged;
            take.Keep(i, keptComparable, keptFault);
        }
        var moved = ReevaluateKeyInTake(take, i);
        if (!moved.Settled)
        {
            take.Join(i, KeyTake.Joined, null, null, true, false);
            return true;
        }
        if (!moved.Asked && moved.Fault is null && keptFault is null && !faultPending && listener.EndsAtOnce(moved.Change) && KeyEquals(keptComparable, ref moved.Comparable, ref moved.Fault))
        {
            take.States[i] = KeyTake.None;
            var letGo = listener.TakingForRun(false, false);
            if (listener.Relinquish(ref entry.Claims, keyIndex, letGo))
            {
                listener.GiveBackTaking(letGo);
                take.Join(i, KeyTake.Joined, null, null, true, false);
            }
            return true;
        }
        take.Join(i, KeyTake.Joined, moved.Comparable, moved.Fault, moved.Asked, moved.Asked, moved.Change);
        return true;
    }

    /// <summary>
    /// Evaluates one key of an element the calling thread holds for a change of what the key's selector shares, again, a change the evaluation makes of the same element being taken as one it asked for itself, for which it is evaluated again until it settles as an observation of the key evaluates it, faulting it where it never does; yields whether the evaluation came back with nothing built, what it yielded, and whether it still asked for another
    /// </summary>
    (bool Settled, IComparable? Comparable, Exception? Fault, bool Asked, ElementListener<TElement, IComparable>.Change Change) ReevaluateKeyInTake(KeyTake take, int i)
    {
        var keyIndex = take.KeyIndex;
        var listener = keyListeners![keyIndex];
        var entry = take.Units[i];
        var taking = listener.TakingForRun(false, false);
        var outer = take.Reevaluating;
        take.Reevaluating = i;
        var change = default(ElementListener<TElement, IComparable>.Change);
        try
        {
            for (var rounds = 0; ; ++rounds)
            {
                using (ObservedLock.Enter(access, this, LockKind.Access))
                    change = listener.Begin(entry);
                taking.AskedByItself = false;
                taking.RoundsAskedByItself = rounds;
                var comparable = listener.EvaluateChange(entry.Element, entry, taking, ref change, out var fault);
                if (listener.NeverSettles(taking, change))
                    return (true, null, listener.NeverSettled(entry.Element), false, change);
                if (change.Built is not null)
                {
                    ElementListener<TElement, IComparable>.Discard(ref change);
                    return (false, null, null, false, default);
                }
                if (!taking.AskedByItself)
                    return (true, comparable, fault, false, change);
                if (rounds >= ObservableExpression.UnsettledEvaluationLimit - 1)
                    return (true, comparable, fault, true, change);
            }
        }
        catch (Exception ex)
        {
            take.Thrown ??= ExceptionDispatchInfo.Capture(ex);
            ElementListener<TElement, IComparable>.Discard(ref change);
            return (false, null, null, false, default);
        }
        finally
        {
            take.Reevaluating = outer;
            listener.GiveBackTaking(taking);
        }
    }

    /// <summary>
    /// Evaluates one key of an element with no lock held, and takes it with the lock held where the element is still the one the query keeps, unless the key is the one the element has already with no fault before or after, nothing to record of what was read and no fault waiting to be published, which only the thread holding the key could have changed meanwhile; where another change of the element arrived meanwhile, it is evaluated again before it is let go, and it is let go before what was produced is raised, so that a handler which changes something finds it free. What a handler throws is thrown again once nothing is left to evaluate
    /// </summary>
    void TakeKeyChange(ObservableCollectionOrderingComparer<TElement>.Entry entry, int keyIndex)
    {
        if (keyListeners![keyIndex].Claim(ref entry.Claims, keyIndex, entry, out var taking))
            TakeClaimedKeyChange(entry, keyIndex, taking, false, default, null, null, false, false, null, null);
    }

    /// <summary>
    /// Takes the change of a key the calling thread has claimed, as <see cref="TakeKeyChange"/> describes; the first evaluation is begun already where the caller claimed the key with the lock held, having found the element to be the one the query keeps, and read under that same hold what beginning reads, in which case the lock is not taken again to begin it, and made already where the caller evaluated the key holding the entry by its thread's own number, in which case it is not made again; an evaluation which asked for another from within itself is not committed, the key being evaluated again until it settles or is held as never settling, as an observation evaluates again before it announces
    /// </summary>
    void TakeClaimedKeyChange(ObservableCollectionOrderingComparer<TElement>.Entry entry, int keyIndex, ElementListener<TElement, IComparable>.Taking taking, bool isBegun, ElementListener<TElement, IComparable>.Change begun, IComparable? begunComparable, Exception? begunFault, bool begunFaultPending, bool isEvaluated, IComparable? evaluatedComparable, Exception? evaluatedFault)
    {
        var listener = keyListeners![keyIndex];
        var held = true;
        ExceptionDispatchInfo? thrown = null;
        while (held)
        {
            var settled = false;
            ExceptionDispatchInfo? comparingThrew = null;
            var change = default(ElementListener<TElement, IComparable>.Change);
            try
            {
                IComparable? keptComparable;
                Exception? keptFault;
                bool faultPending;
                if (isBegun)
                {
                    isBegun = false;
                    change = begun;
                    keptComparable = begunComparable;
                    keptFault = begunFault;
                    faultPending = begunFaultPending;
                }
                else
                    using (ObservedLock.Enter(access, this, LockKind.Access))
                    {
                        if (released || !entries.TryGetValue(entry.Element, out var current) || !ReferenceEquals(current, entry))
                        {
                            held = false;
                            settled = true;
                            listener.Abandon(ref entry.Claims, keyIndex, taking);
                            break;
                        }
                        change = listener.Begin(entry);
                        ref var key = ref entry.KeyAt(keyIndex);
                        keptComparable = key.Comparable;
                        keptFault = key.Fault;
                        faultPending = faultsChanged;
                    }
                IComparable? comparable;
                Exception? fault;
                if (isEvaluated)
                {
                    isEvaluated = false;
                    comparable = evaluatedComparable;
                    fault = evaluatedFault;
                }
                else
                    comparable = listener.EvaluateChange(entry.Element, entry, taking, ref change, out fault);
                var neverSettled = listener.NeverSettles(taking, change);
                if (neverSettled)
                {
                    fault = listener.NeverSettled(entry.Element);
                    comparable = default!;
                }
                if (fault is null && keptFault is null && !faultPending && listener.EndsAtOnce(change) && KeyEquals(keptComparable, ref comparable, ref fault) || !neverSettled && taking.AskedByItself && change.Built is null)
                {
                    held = false;
                    settled = true;
                    held = listener.Relinquish(ref entry.Claims, keyIndex, taking);
                    continue;
                }
                var keyChanged = false;
                using (var notificationDeferral = DeferNotificationsUntilMutationCompletes())
                {
                    using (ObservedLock.Enter(access, this, LockKind.Access))
                    {
                        if (released || !entries.TryGetValue(entry.Element, out var kept) || !ReferenceEquals(kept, entry))
                        {
                            held = false;
                            settled = true;
                            try
                            {
                                listener.Abandon(ref entry.Claims, keyIndex, taking);
                            }
                            finally
                            {
                                ElementListener<TElement, IComparable>.Discard(ref change);
                            }
                        }
                        else
                        {
                            listener.End(entry, taking, ref change, ref comparable, ref fault);
                            if (change.Apart is { } observed && !neverSettled)
                                (fault, comparable) = observed.Evaluation;
                            keyChanged = CommitKeyWithAccess(entry, keyIndex, fault, comparable, ref comparingThrew);
                        }
                    }
                    if (!settled)
                    {
                        held = false;
                        settled = true;
                        held = listener.Relinquish(ref entry.Claims, keyIndex, taking);
                    }
                }
                if (keyChanged)
                    NotifyDependents(KeysChangedNotification);
                comparingThrew?.Throw();
            }
            catch (Exception ex)
            {
                thrown ??= comparingThrew ?? ExceptionDispatchInfo.Capture(ex);
                try
                {
                    ElementListener<TElement, IComparable>.Discard(ref change);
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
                        held = listener.Relinquish(ref entry.Claims, keyIndex, taking);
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
    /// Commits what one key of an element evaluated to, as the change of it is taken: a fault of the type and message of the one the key has is left as it was, the element is moved, taken out or put back as the key requires, and the operation's fault is taken up
    /// </summary>
    /// <returns><c>true</c> if the key changed; otherwise, <c>false</c></returns>
    bool CommitKeyWithAccess(ObservableCollectionOrderingComparer<TElement>.Entry entry, int keyIndex, Exception? fault, IComparable? comparable, ref ExceptionDispatchInfo? comparingThrew)
    {
        if (fault is not null && entry.KeyAt(keyIndex).Fault is { } oldFault && oldFault.GetType() == fault.GetType() && oldFault.Message == fault.Message)
            fault = oldFault;
        var keyChanged = KeyChangedWithAccess(entry, keyIndex, fault, comparable, ref comparingThrew);
        TakeFaultWithAccess();
        return keyChanged;
    }

    /// <summary>
    /// Takes what the observation of one key of an element observed apart now evaluates to, as the observation announces it, under one hold of the lock and with no claim, as an ordering which observes each key takes what its observation announces: the observation has evaluated already, so nothing is evaluated under the lock, and each taking reads the observation as it stands under the lock, so a later reading is never undone by an earlier one
    /// </summary>
    void KeyObservedApartChanged(ObservableCollectionOrderingComparer<TElement>.Entry entry, int keyIndex)
    {
        var keyChanged = false;
        ExceptionDispatchInfo? comparingThrew = null;
        ExceptionDispatchInfo? thrown = null;
        try
        {
            using (var notificationDeferral = DeferNotificationsUntilMutationCompletes())
                using (ObservedLock.Enter(access, this, LockKind.Access))
                {
                    if (released || !entries.TryGetValue(entry.Element, out var kept) || !ReferenceEquals(kept, entry) || keyListeners![keyIndex].Begin(entry).Apart is not { } observation)
                        return;
                    var (fault, comparable) = observation.Evaluation;
                    keyChanged = CommitKeyWithAccess(entry, keyIndex, fault, comparable, ref comparingThrew);
                }
            if (keyChanged)
                NotifyDependents(KeysChangedNotification);
        }
        catch (Exception ex)
        {
            thrown = ExceptionDispatchInfo.Capture(ex);
        }
        (comparingThrew ?? thrown)?.Throw();
    }

    bool KeyChangedWithAccess(ObservableCollectionOrderingComparer<TElement>.Entry entry, int keyIndex, Exception? fault, IComparable? comparable, ref ExceptionDispatchInfo? comparingThrew)
    {
        ref var key = ref entry.KeyAt(keyIndex);
        var oldFault = key.Fault;
        if (ReferenceEquals(oldFault, fault) && (fault is not null || KeyEquals(key.Comparable, ref comparable, ref fault)))
            return false;
        key.Fault = fault;
        key.Comparable = fault is null ? comparable : null;
        if (!ReferenceEquals(oldFault, fault))
        {
            entry.FaultedKeys += (fault is null ? 0 : 1) - (oldFault is null ? 0 : 1);
            RecordFaultsWithAccess(entry);
        }
        var keeping = comparer.KeepsWhatComparingThrows;
        comparer.KeepsWhatComparingThrows = true;
        try
        {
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
        }
        finally
        {
            comparer.KeepsWhatComparingThrows = keeping;
            if (!keeping)
            {
                comparingThrew ??= comparer.Thrown;
                comparer.Thrown = null;
            }
        }
        return true;
    }

    /// <summary>
    /// Listens to an element by every key; where listening by one throws, the keys already listening stop, the element is recorded as unheard so that its next arrival listens to it again, and the exception is kept until the source change being followed has been followed to its end, or thrown at once where none is
    /// </summary>
    void HearWithAccess(TElement element)
    {
        var listeners = keyListeners!;
        var listened = 0;
        try
        {
            for (; listened < listeners.Length; ++listened)
                listeners[listened].Listen(element);
            unheard?.Remove(element!);
        }
        catch (Exception ex)
        {
            var thrown = ExceptionDispatchInfo.Capture(ex);
            for (var i = 0; i < listened; ++i)
                try
                {
                    listeners[i].StopListening(element);
                }
                catch (Exception)
                {
                    (stillHeard ??= new()).AddOrUpdate(element!, element!);
                }
            (unheard ??= new(ReferenceEqualityComparer.Instance)).Add(element!);
            KeepWhileFollowingWithAccess(thrown);
        }
    }

    /// <summary>
    /// Listens again to an element to which listening threw, as another occurrence of it arrives, and once that succeeds has every key of the element evaluated again, since a change made meanwhile was announced to no one
    /// </summary>
    void HearAgainWithAccess(TElement element)
    {
        if (unheard is not { } refused || !refused.Contains(element!))
            return;
        if (keyListeners is null)
        {
            ObserveAgainWithAccess(element);
            return;
        }
        HearWithAccess(element);
        if (!refused.Contains(element!))
        {
            var reheard = element;
            var listeners = keyListeners!;
            DeferUntilChangeLocksReleased(() =>
            {
                ExceptionDispatchInfo? thrown = null;
                foreach (var listener in listeners)
                    try
                    {
                        listener.Reheard(reheard);
                    }
                    catch (Exception ex)
                    {
                        thrown ??= ExceptionDispatchInfo.Capture(ex);
                    }
                thrown?.Throw();
            });
        }
    }

    /// <summary>
    /// Keeps what following what a stand-in's element reads threw as the stand-in was evaluated: until the source change being followed has been followed to its end, or, where none is, until the key has been taken, so that its being taken is not cut short
    /// </summary>
    void KeepHearingUnheardWithAccess(ExceptionDispatchInfo thrown)
    {
        if (followingSourceChange)
            thrownWhileFollowing ??= thrown;
        else
            hearingUnheardThrew ??= thrown;
    }

    /// <summary>
    /// Keeps what was thrown until the source change being followed has been followed to its end, or throws it at once where none is, as when the query is being built
    /// </summary>
    void KeepWhileFollowingWithAccess(ExceptionDispatchInfo thrown)
    {
        if (!followingSourceChange)
            thrown.Throw();
        thrownWhileFollowing ??= thrown;
    }

    /// <summary>
    /// Observes the keys of an element, subscribing to each before reading any and reading them only once the element is recorded, so that a change made on another thread in between is taken up once the lock is released rather than lost
    /// </summary>
    ObservableCollectionOrderingComparer<TElement>.Entry ObserveElementWithAccess(TElement element)
    {
        var keyCount = keySelectors.Length;
        if (keyListeners is { } listeners)
        {
            var arriving = ObservableCollectionOrderingComparer<TElement>.Entry.CreateArriving(element, keyCount, ++arrivals);
            HearWithAccess(element);
            entries.Add(element, arriving);
            for (var i = 0; i < keyCount; ++i)
            {
                ref var key = ref arriving.KeyAt(i);
                ExceptionDispatchInfo? evaluationThrew = null;
                try
                {
                    key.Comparable = listeners[i].EvaluateArriving(element, arriving, out key.Fault);
                }
                catch (Exception ex)
                {
                    evaluationThrew = ExceptionDispatchInfo.Capture(ex);
                    key.Fault = ex;
                }
                if (key.Fault is { } fault)
                {
                    key.Comparable = null;
                    ++arriving.FaultedKeys;
                    faults.Add(new EvaluationFaultException(element, fault));
                    faultsChanged = true;
                }
                if (evaluationThrew is not null)
                    KeepWhileFollowingWithAccess(evaluationThrew);
            }
            if (takesAtOnceByThread && listeners[0].IsListenedTo(element) && listeners[0].Begin(arriving).Apart is null)
                KeepAtOnceWithAccess(arriving);
            return arriving;
        }
        var entry = ObservableCollectionOrderingComparer<TElement>.Entry.Create(element, keyCount);
        if (ObserveKeysWithAccess(element) is { } observations)
            for (var i = 0; i < keyCount; ++i)
                entry.KeyAt(i).Observation = observations[i];
        else
        {
            unheardLambdas ??= new UnheardLambda<TElement, IComparable>?[keyCount];
            for (var i = 0; i < keyCount; ++i)
            {
                var lambda = unheardLambdas[i] ??= UnheardLambda<TElement, IComparable>.Of(keySelectors[i]);
                var held = new UnheardObservation<TElement, IComparable>(collectionObserver.ExpressionObserver, element, lambda.Evaluate, static _ => { });
                if (lambda.Hears)
                    held.Hear(lambda, HearUnheard, KeepHearingUnheardWithAccess);
                held.Evaluate();
                entry.KeyAt(i).Observation = held;
            }
            (unheard ??= new(ReferenceEqualityComparer.Instance)).Add(element!);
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
    /// Observes every key of an element, subscribing to each, yielding the observations; where one cannot be built, as where the element refuses a handler, those already built are let go of, what was thrown is kept until the source change being followed has been followed to its end, or thrown at once where none is, and nothing is yielded
    /// </summary>
    IObservableExpression<TElement, IComparable>[]? ObserveKeysWithAccess(TElement element)
    {
        var keyCount = keySelectors.Length;
        var observations = new IObservableExpression<TElement, IComparable>[keyCount];
        var observed = 0;
        try
        {
            for (; observed < keyCount; ++observed)
            {
                observations[observed] = collectionObserver.ExpressionObserver.ObserveWithoutOptimization(keySelectors[observed], element);
                observations[observed].PropertyChanged += KeyEvaluationChangedHandler;
            }
            return observations;
        }
        catch (Exception ex) when (element is not null)
        {
            var thrown = ExceptionDispatchInfo.Capture(ex);
            for (var i = 0; i < observed; ++i)
                try
                {
                    observations[i].PropertyChanged -= KeyEvaluationChangedHandler;
                    observations[i].Dispose();
                }
                catch (Exception)
                {
                }
            KeepWhileFollowingWithAccess(thrown);
            return null;
        }
    }

    /// <summary>
    /// Observes again the keys of an element whose observations could not be built, as another occurrence of it arrives, and once that succeeds has every key of the element taken as its observation evaluates once the source change has been followed, since a change made meanwhile was announced to no one, and where it fails again has every key held by a stand-in evaluated again and taken so, for the same reason; the stand-ins are let go of once every key has its observation, what letting go of one throws being kept until the source change has been followed, so that it keeps no key from being given its observation
    /// </summary>
    void ObserveAgainWithAccess(TElement element)
    {
        if (unheard is not { } refused || !refused.Contains(element!) || !entries.TryGetValue(element, out var entry))
            return;
        if (ObserveKeysWithAccess(element) is not { } observations)
        {
            var held = new IObservableExpression<TElement, IComparable>[keySelectors.Length];
            for (var i = 0; i < held.Length; ++i)
            {
                held[i] = entry.KeyAt(i).Observation;
                (held[i] as UnheardObservation<TElement, IComparable>)?.Evaluate();
            }
            TakeKeysOnceChangeLocksReleased(held);
            return;
        }
        refused.Remove(element!);
        var placeholders = new IObservableExpression<TElement, IComparable>[observations.Length];
        for (var i = 0; i < observations.Length; ++i)
        {
            ref var key = ref entry.KeyAt(i);
            placeholders[i] = key.Observation;
            key.Observation = observations[i];
        }
        ExceptionDispatchInfo? lettingGoThrew = null;
        foreach (var placeholder in placeholders)
            try
            {
                placeholder.Dispose();
            }
            catch (Exception ex)
            {
                lettingGoThrew ??= ExceptionDispatchInfo.Capture(ex);
            }
        if (lettingGoThrew is not null)
            KeepWhileFollowingWithAccess(lettingGoThrew);
        TakeKeysOnceChangeLocksReleased(observations);
    }

    /// <summary>
    /// Has every key of an element taken as its observation evaluates once the source change has been followed, what taking one throws being thrown once every one has been taken
    /// </summary>
    void TakeKeysOnceChangeLocksReleased(IObservableExpression<TElement, IComparable>[] observations) =>
        DeferUntilChangeLocksReleased(() =>
        {
            ExceptionDispatchInfo? thrown = null;
            foreach (var observation in observations)
                try
                {
                    KeyEvaluationChanged(observation, new PropertyChangedEventArgs(nameof(IObservableExpression<,>.Evaluation)));
                }
                catch (Exception ex)
                {
                    thrown ??= ExceptionDispatchInfo.Capture(ex);
                }
            thrown?.Throw();
        });

    /// <summary>
    /// Observes the keys of every element of the source, in the order the source first holds each, counting the occurrences of each
    /// </summary>
    List<ObservableCollectionOrderingComparer<TElement>.Entry> ObserveSourceWithAccess()
    {
        var firstOccurrences = new List<ObservableCollectionOrderingComparer<TElement>.Entry>();
        if (takesAtOnceByThread)
            atOnceRoom = Math.Max(atOnceRoom, source.Count);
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
        {
            HearAgainWithAccess(element);
            ++entry.Occurrences;
        }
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
        using (ObservedLock.Enter(access, this, LockKind.Access))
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
        using (ObservedLock.Enter(access, this, LockKind.Access))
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
        return ObservableQuery.ReleaseLosingBuild(built, rankQuery.AsScoped());
    }

    /// <summary>
    /// Follows a change of the source one distinct element at a time, delivering the notification of each step before taking the next, so that a subscriber finds this query as each notification leaves it
    /// </summary>
    void FollowSourceChange(NotifyCollectionChangedEventArgs e)
    {
        if (e.Action is NotifyCollectionChangedAction.Reset)
        {
            using (ObservedLock.Enter(access, this, LockKind.Access))
            {
                if (released)
                    return;
                ReleaseEntriesWithAccess(ref thrownWhileFollowing);
                pendingSourceChanges?.Clear();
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
                using (ObservedLock.Enter(access, this, LockKind.Access))
                {
                    if (released)
                        return;
                    if (oldItems.Count == results.Count + withheldOccurrences)
                    {
                        ReleaseEntriesWithAccess(ref thrownWhileFollowing);
                        results.RemoveRange(0, results.Count);
                    }
                    else if (oldItems.Count == 1)
                        RemoveElementOccurrencesWithAccess((TElement)oldItems[0]!, 1);
                    else
                        removals = TakeRemovalsWithAccess(oldItems);
                }
                RaiseSoFarWhileFollowing();
                if (removals is not null)
                    for (var i = 0; i < removals.Count;)
                    {
                        using (ObservedLock.Enter(access, this, LockKind.Access))
                        {
                            if (released)
                                return;
                            i = RemoveRunWithAccess(removals, i);
                        }
                        RaiseSoFarWhileFollowing();
                    }
            }
            if (e.NewItems is { } newItems && newItems.Count > 0)
            {
                List<(int Index, ObservableCollectionOrderingComparer<TElement>.Entry Entry, int Count)>? grown = null;
                List<ObservableCollectionOrderingComparer<TElement>.Entry>? arrivals = null;
                using (ObservedLock.Enter(access, this, LockKind.Access))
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
                RaiseSoFarWhileFollowing();
                if (grown is not null)
                    foreach (var (_, entry, count) in grown)
                    {
                        using (ObservedLock.Enter(access, this, LockKind.Access))
                        {
                            if (released)
                                return;
                            InsertElementOccurrencesWithAccess(entry.Element, count, count == 1 ? null : Enumerable.Repeat(entry.Element, count).ToArray());
                        }
                        RaiseSoFarWhileFollowing();
                    }
                if (arrivals is not null)
                    for (var i = 0; i < arrivals.Count;)
                    {
                        using (ObservedLock.Enter(access, this, LockKind.Access))
                        {
                            if (released)
                                return;
                            i = PlaceRunWithAccess(arrivals, i);
                        }
                        RaiseSoFarWhileFollowing();
                    }
            }
        }
        using (ObservedLock.Enter(access, this, LockKind.Access))
            if (!released)
                TakeFaultWithAccess();
    }

    void IObservableQueryDependent.OnDependencyCollectionChanged(ObservableQuerySubscription subscription, NotifyCollectionChangedEventArgs e)
    {
        object?[]? raised = null;
        ExceptionDispatchInfo? thrown = null;
        try
        {
            using var notificationDeferral = DeferNotificationsUntilMutationCompletes();
            if (followingSourceChange)
            {
                (pendingSourceChanges ??= new()).Enqueue(e);
                return;
            }
            followingSourceChange = true;
            comparer.KeepsWhatComparingThrows = true;
            BeginArrivals();
            try
            {
                FollowSourceChange(e);
                while (pendingSourceChanges is { Count: > 0 } pending)
                    FollowSourceChange(pending.Dequeue());
            }
            finally
            {
                followingSourceChange = false;
                comparer.KeepsWhatComparingThrows = false;
                raised = EndArrivals();
                thrown = thrownWhileFollowing ?? comparer.Thrown;
                thrownWhileFollowing = null;
                comparer.Thrown = null;
            }
        }
        catch (Exception ex)
        {
            thrown ??= ExceptionDispatchInfo.Capture(ex);
        }
        try
        {
            TakeRaised(raised);
        }
        catch (Exception ex)
        {
            thrown ??= ExceptionDispatchInfo.Capture(ex);
        }
        thrown?.Throw();
    }

    /// <summary>
    /// Raises what the source change being followed has produced so far, as <see cref="ObservableQuery.RaiseNotificationsDeferredSoFar"/> does, with the taking of arrivals set aside meanwhile, so that a change a handler makes is taken there and then and not once the whole source change has been followed; what a handler throws is kept until the source change has been followed to its end, so that the order goes on holding what its source does
    /// </summary>
    void RaiseSoFarWhileFollowing()
    {
        var raised = EndArrivals();
        try
        {
            try
            {
                RaiseNotificationsDeferredSoFar();
            }
            finally
            {
                TakeRaised(raised);
            }
        }
        catch (Exception ex)
        {
            thrownWhileFollowing ??= ExceptionDispatchInfo.Capture(ex);
        }
        finally
        {
            BeginArrivals();
        }
    }

    /// <summary>
    /// Has the listener of each key leave the changes this thread raises itself until the arrivals it is about to take have been taken
    /// </summary>
    void BeginArrivals()
    {
        if (keyListeners is { } listeners)
            for (var i = 0; i < listeners.Length; ++i)
                listeners[i].BeginArrival();
    }

    object?[]? EndArrivals()
    {
        if (keyListeners is not { } listeners)
            return null;
        var raised = new object?[listeners.Length];
        for (var i = 0; i < listeners.Length; ++i)
            raised[i] = listeners[i].EndArrival();
        return raised;
    }

    void TakeRaised(object?[]? raised)
    {
        if (raised is null)
            return;
        ExceptionDispatchInfo? thrown = null;
        for (var i = 0; i < raised.Length; ++i)
            try
            {
                keyListeners![i].Take(raised[i]);
            }
            catch (Exception ex)
            {
                thrown ??= ExceptionDispatchInfo.Capture(ex);
            }
        thrown?.Throw();
    }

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

    protected override void OnInitialization()
    {
        using var changeHold = HoldChangesOf(source);
        object?[]? raised;
        using (ObservedLock.Enter(access, this, LockKind.Access))
        {
            var ordered = new List<TElement>();
            BeginArrivals();
            try
            {
                PlaceAllWithAccess(ObserveSourceWithAccess(), ordered);
            }
            catch
            {
                EndArrivals();
                released = true;
                ExceptionDispatchInfo? alsoThrown = null;
                ReleaseEntriesWithAccess(ref alsoThrown);
                if (keyListeners is { } listeners)
                    for (var i = 0; i < listeners.Length; ++i)
                        try
                        {
                            listeners[i].Release();
                        }
                        catch (Exception ex)
                        {
                            alsoThrown ??= ExceptionDispatchInfo.Capture(ex);
                        }
                throw;
            }
            raised = EndArrivals();
            results.Reset(ordered);
            results.CollectionChanged += ResultsCollectionChanged;
            ((INotifyPropertyChanged)results).PropertyChanged += ResultsPropertyChanged;
            TakeFaultWithAccess();
            InheritOperationFault(source.OperationFault);
            sourceSubscription = source.SubscribeDependent(this);
        }
        TakeRaised(raised);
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
        using (ObservedLock.Enter(access, this, LockKind.Access))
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
        using (ObservedLock.Enter(access, this, LockKind.Access))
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
        faults.RemoveKey(entry.Element, elementIdentity);
        for (int i = 0, ii = keySelectors.Length; i < ii; ++i)
            if (entry.KeyAt(i).Fault is { } fault)
                faults.Add(new EvaluationFaultException(entry.Element, fault));
        faultsChanged = true;
    }

    /// <summary>
    /// Lets go of every key of every element; one whose letting go throws does not keep the others from being let go of, nor the order from being emptied, and the first exception is kept in the place specified for the caller to throw once it has finished
    /// </summary>
    void ReleaseEntriesWithAccess(ref ExceptionDispatchInfo? thrown)
    {
        var table = atOnceEntries;
        foreach (var entry in entries.Values)
        {
            if (entry.Element is { } element)
                table?.Remove(element);
            if (takesAtOnceByThread)
                Interlocked.Or(ref entry.Claims, left);
            for (int i = 0, ii = keySelectors.Length; i < ii; ++i)
                ReleaseKeyWithAccess(entry, i, ref thrown);
        }
        unheard?.Clear();
        entries.Clear();
        positions.Clear();
        withheldOccurrences = 0;
        faults.Clear();
        faultsChanged = true;
    }

    /// <summary>
    /// Lets go of one key of an element, keeping what that throws in the place specified rather than throwing it
    /// </summary>
    void ReleaseKeyWithAccess(ObservableCollectionOrderingComparer<TElement>.Entry entry, int keyIndex, ref ExceptionDispatchInfo? thrown)
    {
        try
        {
            if (keyListeners is not { } listeners)
                entry.KeyAt(keyIndex).Observation.Dispose();
            else
                try
                {
                    if (unheard is not { } refused || !refused.Contains(entry.Element!))
                        listeners[keyIndex].StopListening(entry.Element);
                }
                catch
                {
                    (stillHeard ??= new()).AddOrUpdate(entry.Element!, entry.Element!);
                    throw;
                }
                finally
                {
                    listeners[keyIndex].Forget(entry);
                }
        }
        catch (Exception ex)
        {
            thrown ??= ExceptionDispatchInfo.Capture(ex);
        }
    }

    /// <summary>
    /// Lets go of an element no longer in the source, which is done only while a source change is followed, so that what letting go of a key throws is kept until the change has been followed to its end
    /// </summary>
    void ReleaseEntryWithAccess(ObservableCollectionOrderingComparer<TElement>.Entry entry)
    {
        entries.Remove(entry.Element);
        if (entry.Element is { } element)
            atOnceEntries?.Remove(element);
        if (takesAtOnceByThread)
            Interlocked.Or(ref entry.Claims, left);
        for (int i = 0, ii = keySelectors.Length; i < ii; ++i)
            ReleaseKeyWithAccess(entry, i, ref thrownWhileFollowing);
        unheard?.Remove(entry.Element!);
        if (entry.FaultedKeys > 0)
        {
            faults.RemoveKey(entry.Element, elementIdentity);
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
                HearAgainWithAccess(element);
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
