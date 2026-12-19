namespace Epiforge.Extensions.Expressions.Observable.Query;

/// <summary>
/// Orders the elements of a source by keys it observes for each distinct element directly, leaving an element out while any of its keys faults
/// </summary>
/// <remarks>
/// Every change is taken in the query's turn, one at a time, on whichever thread has the turn: keys are evaluated, compared and searched for a place with no lock held, what moves is committed under the query's change lock and then its lock, and what the commit announces is raised once both are let go, before the next step begins. A change which finds the turn taken, by another thread or by this one further up its stack, is left for whoever has it
/// </remarks>
sealed class ObservableCollectionOrderByQuery<TElement> :
    ObservableCollectionQuery<TElement>,
    IObservableQueryDependent,
    IQueryTurnTaker<ObservableCollectionOrderByQuery<TElement>.TurnChange>
{
    /// <summary>
    /// Tells whether an element stands before where an element with a changed or new key belongs: one whose key it follows or equals, since an element goes after every element already tied with it, whether it is new or moving; the element itself stands before its destination only where it is moving later. Its new keys are read from a probe made for the search, so that the element keeps the keys it has until the move is committed
    /// </summary>
    static readonly Func<(ObservableCollectionOrderingComparer<TElement> Comparer, ObservableCollectionOrderingComparer<TElement>.Entry Probe, ObservableCollectionOrderingComparer<TElement>.Entry? Self, bool IsMovingLater), ObservableCollectionOrderingComparer<TElement>.Entry, bool> precedesDestination = static (state, other) =>
        ReferenceEquals(other, state.Self) ? state.IsMovingLater : state.Comparer.Compare(state.Probe, other) >= 0;

    /// <summary>
    /// Tells elements apart as the ordering keeps them, each object by itself where elements are references, so that two equal objects are held and followed apart as LINQ orders them, and by value where they are not
    /// </summary>
    static readonly IEqualityComparer<TElement> elementIdentity = typeof(TElement).IsValueType ? EqualityComparer<TElement>.Default : (IEqualityComparer<TElement>)(object)ReferenceEqualityComparer.Instance;

    public ObservableCollectionOrderByQuery(CollectionObserver collectionObserver, ObservableCollectionQuery<TElement> source, IReadOnlyList<(Expression<Func<TElement, IComparable>> keySelectorExpression, bool isDescending)> selectorsAndDirections) :
        base(collectionObserver)
    {
        access = new();
        this.source = source;
        results = Logger is null ? new() : new(Logger);
        entries = new(elementIdentity);
        positions = new();
        SelectorsAndDirections = selectorsAndDirections;
        keySelectors = [..selectorsAndDirections.Select(selectorAndDirection => collectionObserver.Engine.SharedKeySelector(collectionObserver.Engine.Observable(selectorAndDirection.keySelectorExpression)))];
        bool[] directions = [..selectorsAndDirections.Select(selectorAndDirection => selectorAndDirection.isDescending)];
        comparer = new(directions);
        searchComparer = new(directions);
        turn = new(this, collectionObserver.Engine.Values);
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
                listeners[i] = new(collectionObserver, collectionObserver.Engine, keySelectors[i], evaluator, new KeyOwner(this, i));
            }
            keyListeners = listeners;
            changeTakings = new ElementListener<TElement, IComparable>.Taking?[listeners.Length];
        }
    }

    /// <summary>
    /// Takes what the listener of one key selector hears for the query, where the query listens to its elements themselves instead of observing each of their keys
    /// </summary>
    sealed class KeyOwner(ObservableCollectionOrderByQuery<TElement> query, int keyIndex) :
        IElementListenerOwner
    {
        bool IElementListenerOwner.ElementChanged(object element, long wanted)
        {
            query.EnterKeyChange(elementChanged, element, keyIndex, wanted);
            return true;
        }

        void IElementListenerOwner.ElementReheard(object element) =>
            query.turn.Enter(new(elementReheard, element, keyIndex, heededAlways));

        void IElementListenerOwner.ChangedByAnotherSender(object sender) =>
            query.turn.Enter(new(senderChanged, sender, keyIndex, heededAlways));

        void IElementListenerOwner.SenderChanged(object sender, long wanted) =>
            query.EnterKeyChange(senderChanged, sender, keyIndex, wanted);

        void IElementListenerOwner.SharedChanged(long wanted) =>
            query.turn.Enter(new(sharedChanged, null, keyIndex, wanted));

        void IElementListenerOwner.UnitChanged(object unit) =>
            query.turn.Enter(new(unitChanged, unit, keyIndex));

        void IElementListenerOwner.TargetChanged(object target, long links) =>
            query.turn.Enter(new(targetChanged, target, keyIndex, links));

        void IHousekeepingReporter.ReportHousekeeping(Exception exception, ObserverFaultKind kind, object? subject) =>
            ((IHousekeepingReporter)query).ReportHousekeeping(exception, kind, subject);
    }

    /// <summary>
    /// A change entered in the query's turn, whole from the moment it is heard: what it is, the element, entry, observation or sender it concerns, the key it is of with what it asks of each element, the source's change, a copy of the source the hearing thread made, or the source's fault the hearing thread read
    /// </summary>
    internal readonly struct TurnChange(int kind, object? target = null, int keyIndex = 0, long wanted = 0, NotifyCollectionChangedEventArgs? sourceChange = null, TElement[]? copy = null, Exception? fault = null)
    {
        internal readonly TElement[]? Copy = copy;
        internal readonly Exception? Fault = fault;
        internal readonly int KeyIndex = keyIndex;
        internal readonly int Kind = kind;
        internal readonly NotifyCollectionChangedEventArgs? SourceChange = sourceChange;
        internal readonly object? Target = target;
        internal readonly long Wanted = wanted;
    }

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

    const int elementChanged = 0;
    const int elementReheard = 1;
    /// <summary>
    /// The query was told everything its source holds, an interrupt having cut short what it was being told, and is to announce everything in turn
    /// </summary>
    const int everythingTold = 13;
    const int farthestGallopingStep = 8;
    const int firstRead = 2;
    /// <summary>
    /// What a listener asks of every unit for a change of a member its lambda reads outside every operand not always evaluated, or of an unnamed member, which every unit heeds
    /// </summary>
    const long heededAlways = -1;
    const int keyObserved = 3;
    const int maximumEnumerationSnapshotPatches = 128;
    /// <summary>
    /// The most keys an ordering observes its elements itself by; one by more builds an observation of each key of each element
    /// </summary>
    const int maximumKeysObservedDirectly = 32;
    /// <summary>
    /// No change, taken only so that what an interrupt of a thread left is evaluated again, as it is before any change is taken
    /// </summary>
    const int owedTurn = 12;
    const int release = 4;
    const int senderChanged = 5;
    const int sharedChanged = 6;
    const int sourceChanged = 7;
    const int sourceFaulted = 8;
    const int unheardHeard = 9;
    const int targetChanged = 11;
    const int unitChanged = 10;

    readonly object access;
    /// <summary>
    /// Counts the elements whose keys the query has evaluated itself, by which it knows the order they were first evaluated in
    /// </summary>
    long arrivals;
    NullableKeyDictionary<TElement, ObservableCollectionRankQuery<TElement>>? cachedRankQueries;
    /// <summary>
    /// What each key's selector is evaluated with for a change, held for as long as the query is and touched only by the thread which has the turn
    /// </summary>
    readonly ElementListener<TElement, IComparable>.Taking?[]? changeTakings;
    readonly ObservableCollectionOrderingComparer<TElement> comparer;
    List<TElement>? enumerationSnapshot;
    int enumerationSnapshotPatches;
    bool enumerationSnapshotShared;
    ElementEntries<TElement, ObservableCollectionOrderingComparer<TElement>.Entry> entries;
    /// <summary>
    /// The entry and the key the thread which has the turn is evaluating for a change, so that a change of that key which the evaluation causes is taken as one it asked for itself
    /// </summary>
    ObservableCollectionOrderingComparer<TElement>.Entry? evaluatingEntry;
    int evaluatingKey = -1;
    readonly FaultList faults = new();
    /// <summary>
    /// The entry of each occurrence in the source's order, kept only where elements are of a value type, so that a leaving occurrence's entry is found by its place and none of the element's code runs as it leaves; nothing where elements are references, which are found by reference, or where a change of the source gave no place, after which leaving occurrences are found by their elements until the source is next read whole
    /// </summary>
    List<ObservableCollectionOrderingComparer<TElement>.Entry?>? sourceOrder;
    /// <summary>
    /// The entries a defect of the library left with no answer for a key, made by the first defect
    /// </summary>
    OwedUnits? owedUnits;
    /// <summary>
    /// Whether a defect ended an evaluation of a key with no answer since the query began evaluating an owed entry's keys again
    /// </summary>
    bool owedAgain;
    bool faultsChanged;
    /// <summary>
    /// The number of the last change of the source entered or copied, by which a change delivered out of the order the source made it is found
    /// </summary>
    long heardNumber;
    PropertyChangedEventHandler? keyEvaluationChangedHandler;
    /// <summary>
    /// What evaluates each key selector where every one of them reads nothing which can change but members of the element and what reads nothing of it, in which case no key of an element is observed; otherwise nothing
    /// </summary>
    readonly ElementListener<TElement, IComparable>[]? keyListeners;
    readonly Expression<Func<TElement, IComparable>>[] keySelectors;
    /// <summary>
    /// The entries a commit of the take under way let go of, whose keys stop being listened to or observed once the commit has ended
    /// </summary>
    readonly List<ObservableCollectionOrderingComparer<TElement>.Entry> leaving = [];
    /// <summary>
    /// The entries the take observed for arriving elements, so that one the take never went on to record, as where the query was let go of from within it by a getter, has its keys let go of once the take has ended
    /// </summary>
    readonly List<ObservableCollectionOrderingComparer<TElement>.Entry> observedInTake = [];
    int liveEnumerations;
    readonly PrefixWeightedSequence<ObservableCollectionOrderingComparer<TElement>.Entry> positions;
    bool released;
    /// <summary>
    /// Whether a take found what the query holds out of step with its source, in which case it follows no change of its source until a copy of it, made by the thread hearing the next, puts it right
    /// </summary>
    bool outOfStep;
    readonly ObservableRangeCollection<TElement> results;
    /// <summary>
    /// Compares keys for the thread which has the turn as it searches for a place, outside every lock, keeping what a comparison throws rather than throwing it, so that the search finishes
    /// </summary>
    readonly ObservableCollectionOrderingComparer<TElement> searchComparer;
    readonly List<TElement> singleOccurrence = [default!];
    readonly ObservableCollectionQuery<TElement> source;
    ObservableQuerySubscription? sourceSubscription;
    /// <summary>
    /// The elements which have left the query but which threw as it stopped listening to them, so that a change they announce still reaches it and is not taken for one announced by another sender, held weakly so that the query keeps none of them alive
    /// </summary>
    ConditionalWeakTable<object, object>? stillHeard;
    /// <summary>
    /// The first thing the take under way kept to throw once it has ended: what listening, observing, evaluating or letting go threw
    /// </summary>
    readonly QueryTurn<TurnChange> turn;
    /// <summary>
    /// The elements to which listening by a key threw, which are listened to by none of the keys, listened to again as an occurrence of one next arrives, and not stopped listening to, as nothing is listening; where the query builds an observation of each key instead, the elements an observation of a key of which could not be built, whose keys are held by an <see cref="UnheardObservation{TArgument, TResult}"/> each, hearing what the key reads for the element but the element itself, until an occurrence of one arrives whose observations can be built
    /// </summary>
    HashSet<object>? unheard;
    UnheardLambda<TElement, IComparable>?[]? unheardLambdas;
    /// <summary>
    /// Whether the query has warned that an object which is not one of its elements announced a change to it, which it does once
    /// </summary>
    int warnedOfAnotherSender;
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

    /// <summary>
    /// Commits a new evaluation of one key of an element: where the key or its fault changed, the element's new place is searched for with no lock held, by a probe holding the keys it will have, and then, in a commit section, the key is taken, and the element moved, taken out where the key began faulting, or put back where the last of its keys stopped; a fault of the type and message of the one the key has is left as it was where the key is evaluated directly; where the evaluation decided against a branch the unit holds something in, the unit lets go of it within the commit section, once the key is committed, or, where the key did not change, as it is, keeping the key the ordering still holds
    /// </summary>
    void CommitKey(ObservableCollectionOrderingComparer<TElement>.Entry entry, int keyIndex, Exception? fault, IComparable? comparable, bool keepsFaultLikeIt, int number = 0, ElementListener<TElement, IComparable>.Taking? releasing = null)
    {
        ref var key = ref entry.KeyAt(keyIndex);
        var oldFault = key.Fault;
        if (keepsFaultLikeIt && fault is not null && oldFault is not null && oldFault.GetType() == fault.GetType() && oldFault.Message == fault.Message)
            fault = oldFault;
        int faultedKeys;
        var destination = -1;
        var comparedKey = -1;
        Exception? comparedFault = null;
        var noted = number == 0 ? default : EvaluationLine.Note(keyListeners![keyIndex], entry, number);
        try
        {
            if (ReferenceEquals(oldFault, fault) && (fault is not null || KeyEquals(key.Comparable, ref comparable, ref fault)))
            {
                if (releasing is not null)
                    keyListeners![keyIndex].ReleaseDecidedAfterCommit(releasing, entry, key.Comparable);
                return;
            }
            faultedKeys = entry.FaultedKeys + (fault is null ? 0 : 1) - (oldFault is null ? 0 : 1);
            if (faultedKeys == 0)
            {
                var probe = Probe(entry, keyIndex, comparable);
                try
                {
                    if (entry.Node is { } node)
                    {
                        var currentIndex = positions.IndexOf(node);
                        destination = FindDestination(probe, entry, node, currentIndex);
                    }
                    else
                        destination = positions.CountWhile(precedesDestination, (searchComparer, probe, (ObservableCollectionOrderingComparer<TElement>.Entry?)null, false));
                }
                catch (ThreadInterruptedException ex) when (OwedInterrupts.Owe(ex))
                {
                    OweInterrupted(entry);
                    if (releasing is not null)
                        keyListeners![keyIndex].ReleaseDecidedAfterCommit(releasing, entry, key.Comparable);
                    return;
                }
                catch (Exception ex)
                {
                    destination = -1;
                    faultedKeys = 1;
                    if (searchComparer.KeyCompared == keyIndex)
                    {
                        fault = ex;
                        comparable = null;
                    }
                    else
                    {
                        comparedKey = searchComparer.KeyCompared;
                        comparedFault = ex;
                    }
                }
            }
        }
        finally
        {
            if (number != 0)
                EvaluationLine.Unnote(noted);
        }
        object? published;
        using (BeginCommit())
        {
            using (ObservedLock.Enter(access, this, LockKind.Access))
            {
                if (released || !IsCurrent(entry))
                    return;
                key.Fault = fault;
                key.Comparable = fault is null ? comparable : null;
                published = key.Comparable;
                if (comparedFault is not null)
                {
                    ref var compared = ref entry.KeyAt(comparedKey);
                    compared.Fault = comparedFault;
                    compared.Comparable = null;
                }
                if (!ReferenceEquals(oldFault, fault) || comparedFault is not null)
                {
                    entry.FaultedKeys = faultedKeys;
                    RecordFaultsWithAccess(entry);
                }
                if (entry.Node is { } node)
                {
                    if (faultedKeys > 0)
                    {
                        results.RemoveRange(positions.PrefixWeightBefore(node), node.Weight);
                        positions.RemoveAt(positions.IndexOf(node));
                        entry.Node = null;
                        withheldOccurrences += entry.Occurrences;
                    }
                    else if (destination != positions.IndexOf(node))
                    {
                        var startingIndex = positions.PrefixWeightBefore(node);
                        positions.Move(node, destination);
                        results.MoveRange(startingIndex, positions.PrefixWeightBefore(node), node.Weight);
                    }
                }
                else if (faultedKeys == 0)
                {
                    withheldOccurrences -= entry.Occurrences;
                    entry.Node = positions.Insert(destination, entry, entry.Occurrences);
                    results.InsertRange(positions.PrefixWeightBefore(destination), Enumerable.Repeat(entry.Element, entry.Occurrences).ToArray());
                }
                TakeFaultWithAccess();
            }
        }
        if (releasing is not null)
            keyListeners![keyIndex].ReleaseDecidedAfterCommit(releasing, entry, published);
        NotifyDependents(KeysChangedNotification);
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

    /// <summary>
    /// Enters a change of an element heard by one key's listener, unless the thread which has the turn is evaluating that key of that element for a change, in which case the evaluation is noted as having asked for another of itself, as an observation's evaluation would be
    /// </summary>
    void EnterKeyChange(int kind, object element, int keyIndex, long wanted)
    {
        if (Volatile.Read(ref released))
            return;
        if (evaluatingEntry is { } evaluating && evaluatingKey == keyIndex && ReferenceEquals(evaluating.Element, element) && turn.IsHeldByCurrentThread)
        {
            changeTakings![keyIndex]!.AskedByItself = true;
            return;
        }
        turn.Enter(new(kind, element, keyIndex, wanted));
    }

    ObservableCollectionOrderingComparer<TElement>.Entry EntryAtExcluding(int index, int excludedIndex, ref PrefixWeightedSequenceNode<ObservableCollectionOrderingComparer<TElement>.Entry> finger, ref int fingerIndex)
    {
        var positionIndex = index < excludedIndex ? index : index + 1;
        var node = positions.NodeAtFrom(finger, fingerIndex, positionIndex);
        finger = node;
        fingerIndex = positionIndex;
        return node.Item;
    }

    /// <summary>
    /// Finds where an element whose key changed belongs, which is after every element whose key its own now equals, or where it stands if its new keys compare equal to those it has, counting as though it were not in the order, by comparing the probe holding its new keys with its neighbors and then with elements one, two, four and eight places further on, before searching by halves whatever the last comparison left, or descending the order once where the element belongs further on than that; made with no lock held by the thread which has the turn, which alone moves anything in the order
    /// </summary>
    int FindDestination(ObservableCollectionOrderingComparer<TElement>.Entry probe, ObservableCollectionOrderingComparer<TElement>.Entry self, PrefixWeightedSequenceNode<ObservableCollectionOrderingComparer<TElement>.Entry> node, int currentIndex)
    {
        var finger = node;
        var fingerIndex = currentIndex;
        if (currentIndex > 0 && searchComparer.Compare(probe, EntryAtExcluding(currentIndex - 1, currentIndex, ref finger, ref fingerIndex)) < 0)
        {
            var low = 0;
            var high = currentIndex - 1;
            var isBracketed = false;
            for (var step = 1; step <= farthestGallopingStep; step <<= 1)
            {
                var probeIndex = high - step;
                if (probeIndex < 0)
                {
                    isBracketed = true;
                    break;
                }
                if (searchComparer.Compare(probe, EntryAtExcluding(probeIndex, currentIndex, ref finger, ref fingerIndex)) >= 0)
                {
                    low = probeIndex + 1;
                    isBracketed = true;
                    break;
                }
                high = probeIndex;
            }
            if (!isBracketed)
                return positions.CountWhile(precedesDestination, (searchComparer, probe, (ObservableCollectionOrderingComparer<TElement>.Entry?)self, false));
            while (low < high)
            {
                var middle = low + (high - low) / 2;
                if (searchComparer.Compare(probe, EntryAtExcluding(middle, currentIndex, ref finger, ref fingerIndex)) < 0)
                    high = middle;
                else
                    low = middle + 1;
            }
            return low;
        }
        var reducedCount = positions.Count - 1;
        if (currentIndex < reducedCount && searchComparer.Compare(probe, EntryAtExcluding(currentIndex, currentIndex, ref finger, ref fingerIndex)) is var comparison && (comparison > 0 || comparison == 0 && searchComparer.Compare(probe, self) != 0))
        {
            var low = currentIndex + 1;
            var high = reducedCount;
            var isBracketed = false;
            for (var step = 1; step <= farthestGallopingStep; step <<= 1)
            {
                var probeIndex = low - 1 + step;
                if (probeIndex >= reducedCount)
                {
                    isBracketed = true;
                    break;
                }
                if (searchComparer.Compare(probe, EntryAtExcluding(probeIndex, currentIndex, ref finger, ref fingerIndex)) < 0)
                {
                    high = probeIndex;
                    isBracketed = true;
                    break;
                }
                low = probeIndex + 1;
            }
            if (!isBracketed)
                return positions.CountWhile(precedesDestination, (searchComparer, probe, (ObservableCollectionOrderingComparer<TElement>.Entry?)self, true)) - 1;
            while (low < high)
            {
                var middle = low + (high - low) / 2;
                if (searchComparer.Compare(probe, EntryAtExcluding(middle, currentIndex, ref finger, ref fingerIndex)) < 0)
                    high = middle;
                else
                    low = middle + 1;
            }
            return low;
        }
        return currentIndex;
    }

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
    /// Listens to an element by every key; where listening by one throws, the keys already listening stop, the element is recorded as unheard so that its next arrival listens to it again, and the exception is kept until the take has ended
    /// </summary>
    void Hear(TElement element)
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
            KeepInTake(ex);
            for (var i = 0; i < listened; ++i)
                try
                {
                    listeners[i].StopListening(element);
                }
                catch (Exception)
                {
                    OwedInterrupts.Leaf((heard: stillHeard ??= new(), element: (object)element!), static hearing => hearing.heard.AddOrUpdate(hearing.element, hearing.element));
                }
            (unheard ??= new(ReferenceEqualityComparer.Instance)).Add(element!);
        }
    }

    /// <summary>
    /// Listens again to an element to which listening threw, or observes its keys again where observing them threw, as another occurrence of it arrives, and once that succeeds has every key of the element taken again, since a change made meanwhile was announced to no one
    /// </summary>
    void HearAgain(ObservableCollectionOrderingComparer<TElement>.Entry entry)
    {
        var element = entry.Element;
        if (keyListeners is null)
            for (int i = 0, ii = keySelectors.Length; i < ii; ++i)
                if (entry.KeyAt(i).Observation is { } observation)
                    TryAgainRefusedBy(observation);
        if (unheard is not { } refused || !refused.Contains(element!))
            return;
        if (keyListeners is not { } listeners)
        {
            ObserveAgain(element);
            return;
        }
        Hear(element);
        if (refused.Contains(element!))
            return;
        for (var i = 0; i < listeners.Length; ++i)
            turn.Enter(new(elementReheard, element, i, heededAlways));
    }

    void HearUnheard(UnheardObservation<TElement, IComparable> placeholder) =>
        turn.Enter(new(unheardHeard, placeholder));

    bool IsCurrent(ObservableCollectionOrderingComparer<TElement>.Entry entry) =>
        entries.Contains(entry.Element, entry);

    void KeepHearingUnheard(ExceptionDispatchInfo thrown) =>
        KeepInTake(thrown.SourceException);

    /// <summary>
    /// Reports what a take caught rather than let it leave the change, by the role noted for it where it passed the consumer's code, and otherwise as a defect of the library
    /// </summary>
    void KeepInTake(Exception exception) =>
        Report(exception, ObserverFaultKind.LibraryDefect);

    void KeyEvaluationChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (sender is IObservableExpression<TElement, IComparable> observation && e.PropertyName == nameof(IObservableExpression<,>.Evaluation) && !Volatile.Read(ref released))
            turn.Enter(new(keyObserved, observation));
    }

    /// <summary>
    /// Determines whether a key evaluated for a change is the key the element has, a comparison which throws becoming the key's fault, as it does for an observation of the key, which compares what it evaluated to before with what it evaluates to now: the change then goes on as one which faulted the key, taking the element out until its key compares cleanly again; a key kept which a held slot made again has let go of is never equal to another instance, so that the ordering never keeps a key once it is disposed of
    /// </summary>
    static bool KeyEquals(IComparable? kept, ref IComparable? evaluated, ref Exception? fault)
    {
        try
        {
            return !DirectRemake.IsRetiring(kept, evaluated) && Equals(kept, evaluated);
        }
        catch (ThreadInterruptedException ex) when (OwedInterrupts.Owe(ex))
        {
            return false;
        }
        catch (Exception ex)
        {
            fault = ex;
            evaluated = null;
            return false;
        }
    }

    /// <summary>
    /// Lets go of the keys of the entries the commits of the take let go of, stopping listening to their elements or disposing of the observations of their keys, past what any of them throws, which is kept
    /// </summary>
    /// <summary>
    /// Lets go of the keys of each entry the take observed and never recorded, where the query was let go of from within the take, past what any of them throws, which is kept; whichever it is, the take's observed entries are forgotten
    /// </summary>
    void LetGoOfUnrecorded()
    {
        if (observedInTake.Count == 0)
            return;
        if (released)
            for (var e = 0; e < observedInTake.Count; ++e)
                if (!observedInTake[e].Recorded)
                    for (int i = 0, ii = keySelectors.Length; i < ii; ++i)
                    {
                        ExceptionDispatchInfo? thrown = null;
                        ReleaseKey(observedInTake[e], i, ref thrown);
                        if (thrown is not null)
                            KeepInTake(thrown.SourceException);
                    }
        observedInTake.Clear();
    }

    void LetGoOfLeaving()
    {
        for (var e = 0; e < leaving.Count; ++e)
            for (int i = 0, ii = keySelectors.Length; i < ii; ++i)
            {
                ExceptionDispatchInfo? thrown = null;
                ReleaseKey(leaving[e], i, ref thrown);
                if (thrown is not null)
                    KeepInTake(thrown.SourceException);
            }
        leaving.Clear();
    }

    /// <summary>
    /// Observes the keys of an element, with no lock held, by listening to it by every key and evaluating each, or by building an observation of each, subscribing to each before reading any; nothing of the query records the entry yet, which <see cref="RecordWithAccess"/> does in the commit
    /// </summary>
    ObservableCollectionOrderingComparer<TElement>.Entry ObserveElement(TElement element)
    {
        var keyCount = keySelectors.Length;
        if (keyListeners is { } listeners)
        {
            var arriving = ObservableCollectionOrderingComparer<TElement>.Entry.CreateArriving(element, keyCount, ++arrivals);
            Hear(element);
            for (var i = 0; i < keyCount && !released; ++i)
            {
                ref var key = ref arriving.KeyAt(i);
                try
                {
                    key.Comparable = listeners[i].EvaluateArriving(element, arriving, out key.Fault);
                }
                catch (ThreadInterruptedException ex) when (OwedInterrupts.Owe(ex))
                {
                    key.Fault = ex;
                }
                catch (Exception ex) when (ex is not ThreadAbortException)
                {
                    key.Fault = (owedUnits ??= new()).Owe(arriving, element, ex, out _);
                }
                if (key.Fault is not null)
                {
                    key.Comparable = null;
                    ++arriving.FaultedKeys;
                }
            }
            return arriving;
        }
        var entry = ObservableCollectionOrderingComparer<TElement>.Entry.Create(element, keyCount);
        if (ObserveKeys(element) is { } observations)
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
                    held.Hear(lambda, HearUnheard, KeepHearingUnheard);
                held.Evaluate();
                entry.KeyAt(i).Observation = held;
            }
            (unheard ??= new(ReferenceEqualityComparer.Instance)).Add(element!);
        }
        for (var i = 0; i < keyCount; ++i)
        {
            ref var key = ref entry.KeyAt(i);
            (key.Fault, key.Comparable) = key.Observation.Evaluation;
            if (key.Fault is not null)
            {
                key.Comparable = null;
                ++entry.FaultedKeys;
            }
        }
        return entry;
    }

    /// <summary>
    /// Observes again the keys of an element whose observations could not be built, as another occurrence of it arrives, and once that succeeds has every key of the element taken as its observation evaluates, since a change made meanwhile was announced to no one, and where it fails again has every key held by a stand-in evaluated again and taken so, for the same reason; the stand-ins are let go of once every key has its observation, past what letting go of one throws, which is kept
    /// </summary>
    void ObserveAgain(TElement element)
    {
        if (unheard is not { } refused || !refused.Contains(element!) || !entries.TryGetValue(element, out var entry))
            return;
        if (ObserveKeys(element) is not { } observations)
        {
            for (var i = 0; i < keySelectors.Length; ++i)
            {
                var held = entry.KeyAt(i).Observation;
                (held as UnheardObservation<TElement, IComparable>)?.Evaluate();
                turn.Enter(new(keyObserved, held));
            }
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
        foreach (var placeholder in placeholders)
            try
            {
                placeholder.Dispose();
            }
            catch (Exception ex)
            {
                KeepInTake(ex);
            }
        foreach (var observation in observations)
            turn.Enter(new(keyObserved, observation));
    }

    /// <summary>
    /// Observes every key of an element, subscribing to each, yielding the observations; where one cannot be built, as where the element refuses a handler, those already built are let go of, what was thrown is kept until the take has ended, and nothing is yielded
    /// </summary>
    IObservableExpression<TElement, IComparable>[]? ObserveKeys(TElement element)
    {
        var keyCount = keySelectors.Length;
        var observations = new IObservableExpression<TElement, IComparable>[keyCount];
        var observed = 0;
        try
        {
            for (; observed < keyCount; ++observed)
            {
                observations[observed] = ObserveForThis(keySelectors[observed], element);
                observations[observed].PropertyChanged += KeyEvaluationChangedHandler;
            }
            return observations;
        }
        catch (Exception ex) when (element is not null)
        {
            KeepInTake(ex);
            for (var i = 0; i < observed; ++i)
                try
                {
                    observations[i].PropertyChanged -= KeyEvaluationChangedHandler;
                    observations[i].Dispose();
                }
                catch (Exception)
                {
                }
            return null;
        }
    }

    /// <summary>
    /// Observes the keys of every element of the specified list new to the query, with no lock held, in the order the list holds them, counting the occurrences of each, of the elements the query already keeps as well, which are yielded with how many occurrences each gains; an element observed by an earlier call is counted, not observed again
    /// </summary>
    (List<ObservableCollectionOrderingComparer<TElement>.Entry> Arrived, Dictionary<ObservableCollectionOrderingComparer<TElement>.Entry, int>? Grown) ObserveArrivals(IReadOnlyList<TElement> elements, ElementEntries<TElement, ObservableCollectionOrderingComparer<TElement>.Entry> known)
    {
        var arrived = new List<ObservableCollectionOrderingComparer<TElement>.Entry>();
        Dictionary<ObservableCollectionOrderingComparer<TElement>.Entry, int>? grown = null;
        var observed = new NullableKeyDictionary<TElement, ObservableCollectionOrderingComparer<TElement>.Entry>(elements.Count, elementIdentity);
        for (var i = 0; i < elements.Count && !released; ++i)
        {
            var element = elements[i];
            if (observed.TryGetValue(element, out var entry))
                ++entry.Occurrences;
            else if (known.TryGetValue(element, out entry))
            {
                HearAgain(entry);
                grown ??= new(ReferenceEqualityComparer.Instance);
                grown[entry] = grown.TryGetValue(entry, out var count) ? count + 1 : 1;
            }
            else
            {
                entry = ObserveElement(element);
                observedInTake.Add(entry);
                entry.Occurrences = 1;
                observed.Add(element, entry);
                arrived.Add(entry);
            }
        }
        return (arrived, grown);
    }

    void IObservableQueryDependent.OnDependencyCollectionChanged(ObservableQuerySubscription subscription, NotifyCollectionChangedEventArgs e)
    {
        var number = DeliveringNumber;
        if (Volatile.Read(ref released))
            return;
        if (number != 0 && number <= heardNumber)
            return;
        if ((number == 0 || number == heardNumber + 1) && e.Action != NotifyCollectionChangedAction.Reset && !Volatile.Read(ref outOfStep) && NamesItsIndices(e))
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
        turn.Enter(new(sourceChanged, sourceChange: new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Reset), copy: copy));
    }

    void IObservableQueryDependent.OnDependencyPropertyChanged(ObservableQuerySubscription subscription, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(OperationFault) && !Volatile.Read(ref released))
            turn.Enter(new(sourceFaulted, fault: source.OperationFault));
    }

    protected override void OnInitialization() =>
        turn.Enter(new(firstRead));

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
        using (ObservedLock.EnterPastInterrupts(access, this, LockKind.Access))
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
    /// Sorts the entries of the specified list whose keys are all known, with no lock held, stably, so that elements whose keys tie stand in the order they arrived
    /// </summary>
    List<ObservableCollectionOrderingComparer<TElement>.Entry> Placeable(List<ObservableCollectionOrderingComparer<TElement>.Entry> arrived)
    {
        var placeable = new List<ObservableCollectionOrderingComparer<TElement>.Entry>(arrived.Count);
        foreach (var entry in arrived)
            if (entry.FaultedKeys == 0)
                placeable.Add(entry);
        try
        {
            return [.. placeable.OrderBy(entry => entry, searchComparer)];
        }
        catch (Exception ex)
        {
            OwedInterrupts.Owe(ex.InnerException ?? ex);
            return PlaceableOneAtATime(placeable);
        }
    }

    /// <summary>
    /// Compares two entries, yielding nothing where a key refuses to be compared or an interrupt ends the comparison, which is owed
    /// </summary>
    int? CompareIfPossible(ObservableCollectionOrderingComparer<TElement>.Entry entry, ObservableCollectionOrderingComparer<TElement>.Entry other)
    {
        try
        {
            return searchComparer.Compare(entry, other);
        }
        catch (Exception ex) when (ex is not ThreadAbortException)
        {
            OwedInterrupts.Owe(ex);
            return null;
        }
    }

    /// <summary>
    /// Sorts the entries of the specified list which have every key, made as the source is read again, as <see cref="Placeable"/> does, save that each element which stands in the order, and whose keys compare equal to those it stands by, keeps its place among the others which do, every other going after those its keys tie with, in the order the list has them; where a key changed in place, so that those elements are no longer in order as they stand, they are sorted stably as they stand, so that no two whose keys did not change trade places, and an element whose key changed without notice stands in its new tie by its old place
    /// </summary>
    List<ObservableCollectionOrderingComparer<TElement>.Entry> PlaceableAfterKept(List<ObservableCollectionOrderingComparer<TElement>.Entry> arrived)
    {
        if (positions.Count == 0)
            return Placeable(arrived);
        var arrivedByPlace = new ObservableCollectionOrderingComparer<TElement>.Entry?[positions.Count];
        foreach (var entry in arrived)
            if (entry.FaultedKeys == 0 && entries.TryGetValue(entry.Element, out var held) && held.Node is { } node && CompareIfPossible(entry, held) == 0)
                arrivedByPlace[positions.IndexOf(node)] = entry;
        var kept = new List<ObservableCollectionOrderingComparer<TElement>.Entry>(arrived.Count);
        foreach (var entry in arrivedByPlace)
        {
            if (entry is null)
                continue;
            var comparison = kept.Count == 0 ? 0 : CompareIfPossible(kept[^1], entry);
            if (comparison > 0)
            {
                kept = Placeable([.. arrivedByPlace.OfType<ObservableCollectionOrderingComparer<TElement>.Entry>()]);
                break;
            }
            if (comparison is not null)
                kept.Add(entry);
        }
        if (kept.Count == arrived.Count)
            return kept;
        if (kept.Count == 0)
            return Placeable(arrived);
        var standing = new HashSet<ObservableCollectionOrderingComparer<TElement>.Entry>(kept, ReferenceEqualityComparer.Instance);
        var joining = Placeable(arrived.FindAll(entry => !standing.Contains(entry)));
        var placeable = new List<ObservableCollectionOrderingComparer<TElement>.Entry>(kept.Count + joining.Count);
        var next = 0;
        foreach (var entry in joining)
        {
            int destination;
            try
            {
                destination = FindJoin(entry, kept, next);
            }
            catch (Exception ex) when (ex is not ThreadAbortException)
            {
                FaultByComparison(entry, ex);
                continue;
            }
            placeable.AddRange(kept.GetRange(next, destination - next));
            placeable.Add(entry);
            next = destination;
        }
        placeable.AddRange(kept.GetRange(next, kept.Count - next));
        return placeable;
    }

    /// <summary>
    /// Finds where an entry belongs in a sorted list from the specified place on, which is after every entry its keys tie with, by comparing it with entries one, two, four and so on places further on and then searching by halves whatever the last comparison left
    /// </summary>
    int FindJoin(ObservableCollectionOrderingComparer<TElement>.Entry entry, List<ObservableCollectionOrderingComparer<TElement>.Entry> sorted, int low)
    {
        var high = sorted.Count;
        for (var step = 1; low + step <= high; step *= 2)
            if (searchComparer.Compare(entry, sorted[low + step - 1]) < 0)
                high = low + step - 1;
            else
                low += step;
        while (low < high)
        {
            var middle = low + (high - low) / 2;
            if (searchComparer.Compare(entry, sorted[middle]) < 0)
                high = middle;
            else
                low = middle + 1;
        }
        return low;
    }

    /// <summary>
    /// Sorts entries one at a time, as <see cref="Placeable"/> does where a comparison throws in sorting them all at once, so that each comparison which throws has the entry it was placing, which it faults; the entries left stand in the order they arrived where their keys tie
    /// </summary>
    List<ObservableCollectionOrderingComparer<TElement>.Entry> PlaceableOneAtATime(List<ObservableCollectionOrderingComparer<TElement>.Entry> placeable)
    {
        var sorted = new List<ObservableCollectionOrderingComparer<TElement>.Entry>(placeable.Count);
        foreach (var entry in placeable)
        {
            var low = 0;
            var high = sorted.Count;
            try
            {
                while (low < high)
                {
                    var middle = low + (high - low) / 2;
                    if (searchComparer.Compare(entry, sorted[middle]) < 0)
                        high = middle;
                    else
                        low = middle + 1;
                }
            }
            catch (Exception ex)
            {
                FaultByComparison(entry, ex);
                continue;
            }
            sorted.Insert(low, entry);
        }
        return sorted;
    }

    /// <summary>
    /// Faults an entry being placed by the key whose comparison threw, as the fault of that key, so that the entry is withheld as one with a faulted key is until that key is taken again
    /// </summary>
    void FaultByComparison(ObservableCollectionOrderingComparer<TElement>.Entry entry, Exception exception)
    {
        ref var key = ref entry.KeyAt(searchComparer.KeyCompared);
        if (key.Fault is null)
            ++entry.FaultedKeys;
        OwedInterrupts.Owe(exception);
        key.Fault = exception;
        key.Comparable = null;
    }

    /// <summary>
    /// Faults an entry the query has recorded but not placed by the key whose comparison threw as it was being placed, in a commit section of its own
    /// </summary>
    void FaultRecordedByComparison(ObservableCollectionOrderingComparer<TElement>.Entry entry, Exception exception)
    {
        using (BeginCommit())
        using (ObservedLock.Enter(access, this, LockKind.Access))
        {
            if (released || !IsCurrent(entry))
                return;
            FaultByComparison(entry, exception);
            RecordFaultsWithAccess(entry);
            TakeFaultWithAccess();
        }
    }

    /// <summary>
    /// Makes an entry standing for one which is to have a new key, for a search of the order to compare with no lock held, the entry itself keeping the keys it has until the move is committed
    /// </summary>
    ObservableCollectionOrderingComparer<TElement>.Entry Probe(ObservableCollectionOrderingComparer<TElement>.Entry entry, int keyIndex, IComparable? comparable)
    {
        var probe = ObservableCollectionOrderingComparer<TElement>.Entry.Create(entry.Element, keySelectors.Length);
        for (var i = 0; i < keySelectors.Length; ++i)
            probe.KeyAt(i).Comparable = i == keyIndex ? comparable : entry.KeyAt(i).Comparable;
        return probe;
    }

    internal bool QueryDisposed(ObservableCollectionRankQuery<TElement> rankQuery)
    {
        if (!ObservedLock.TryEnterUninterrupted(access, this, LockKind.Access, out var entered))
            return rankQuery.OweRelease();
        using (entered)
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
    /// The distinct elements level with the element sit together around its own place in the order, so two gallops outward from that place, each followed by a search over the span it found, give the first of them and the first after them; the weights before each are the counts. Where nothing is level with it this compares it with its two neighbors only. The search compares keys, which is the consumer's code, so it is made with no lock held: the caller is a rank being built, which holds the ordering's change lock, or one hearing the ordering's raise, on the thread which has the ordering's turn, and the order changes only in a commit, under the change lock, by the thread which has the turn; what a comparison throws is the rank's fault
    /// </remarks>
    internal (Exception? Fault, (int Ahead, int Tied) Result, bool Unmatched) RankOf(TElement element)
    {
        ObservableCollectionOrderingComparer<TElement>.Entry entry;
        PrefixWeightedSequenceNode<ObservableCollectionOrderingComparer<TElement>.Entry> own;
        int index;
        using (ObservedLock.Enter(access, this, LockKind.Access))
        {
            if (OperationFault is { } fault)
                return (fault, default, false);
            if (!entries.TryGetValue(element, out entry!) || entry.Node is null)
                return (ExceptionHelper.SequenceContainsNoMatchingElement, default, true);
            own = entry.Node;
            index = positions.IndexOf(own);
        }
        int firstLevel, firstAfter;
        try
        {
            firstLevel = LevelBoundary(entry, own, index, -1);
            firstAfter = LevelBoundary(entry, own, index, 1);
        }
        catch (Exception ex)
        {
            return (ex, default, false);
        }
        var ahead = positions.PrefixWeightBefore(firstLevel);
        return (null, (ahead, positions.PrefixWeightBefore(firstAfter) - ahead), false);
    }

    /// <summary>
    /// Finds, from an element's own place in the order, the first distinct element level with it when searching back, or the first after those level with it when searching forward, by galloping away from its place until something is not level with it and then searching the last step
    /// </summary>
    int LevelBoundary(ObservableCollectionOrderingComparer<TElement>.Entry entry, PrefixWeightedSequenceNode<ObservableCollectionOrderingComparer<TElement>.Entry> own, int index, int direction)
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
    /// Records an entry an arrival observed, and the faults of its keys, with the lock held
    /// </summary>
    void RecordWithAccess(ObservableCollectionOrderingComparer<TElement>.Entry entry)
    {
        entry.Recorded = true;
        entries.Add(entry.Element, entry);
        if (entry.FaultedKeys > 0)
        {
            RecordFaultsWithAccess(entry);
            withheldOccurrences += entry.Occurrences;
        }
    }

    /// <summary>
    /// Records every entry an arrival observed where the query keeps none, as <see cref="RecordWithAccess"/> does one, making room for them all first, with the lock held
    /// </summary>
    void RecordAllWithAccess(List<ObservableCollectionOrderingComparer<TElement>.Entry> arrived)
    {
        entries.EnsureCapacity(arrived.Count);
        foreach (var entry in arrived)
            RecordWithAccess(entry);
    }

    /// <summary>
    /// Records the faults of an element's keys afresh, one for each faulted key for each occurrence the element has, which is how one of them changing, or the element gaining or losing occurrences, is recorded
    /// </summary>
    void RecordFaultsWithAccess(ObservableCollectionOrderingComparer<TElement>.Entry entry)
    {
        faults.RemoveOccurrences(entry);
        for (var occurrence = 0; occurrence < entry.Occurrences; ++occurrence)
            for (int i = 0, ii = keySelectors.Length; i < ii; ++i)
                if (entry.KeyAt(i).Fault is { } fault and not UnsettledUnitException)
                {
                    if (OwedInterrupts.IsInterrupt(fault))
                        OweInterrupted(entry);
                    faults.Add(new EvaluationFaultException(entry.Element, fault, entry));
                }
        if (owedUnits?.Shown(entry) is { } owed)
            faults.Add(owed);
        faultsChanged = true;
    }

    /// <summary>
    /// Lets go of one key of an element, keeping what that throws in the place specified rather than throwing it
    /// </summary>
    void ReleaseKey(ObservableCollectionOrderingComparer<TElement>.Entry entry, int keyIndex, ref ExceptionDispatchInfo? thrown)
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
                    OwedInterrupts.Leaf((heard: stillHeard ??= new(), element: (object)entry.Element!), static hearing => hearing.heard.AddOrUpdate(hearing.element, hearing.element));
                    throw;
                }
                finally
                {
                    listeners[keyIndex].Forget(entry);
                }
        }
        catch (Exception ex)
        {
            KeepOrReport(ref thrown, ex);
        }
    }

    /// <summary>
    /// Forgets an element no longer in the source, with the lock held, its keys being let go of once the commit has ended
    /// </summary>
    void ReleaseEntryWithAccess(ObservableCollectionOrderingComparer<TElement>.Entry entry)
    {
        entries.Remove(entry.Element, entry);
        leaving.Add(entry);
        if (entry.FaultedKeys > 0 | owedUnits?.Settle(entry) is not null)
        {
            faults.RemoveOccurrences(entry);
            faultsChanged = true;
        }
    }

    /// <summary>
    /// Forgets the specified number of occurrences of an element, with the lock held, which takes it out of the order and lets go of it where none remain
    /// </summary>
    void RemoveElementOccurrencesWithAccess(ObservableCollectionOrderingComparer<TElement>.Entry entry, int removedCount)
    {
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
        else if (entry.FaultedKeys > 0)
            RecordFaultsWithAccess(entry);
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
                LetGoOfUnrecorded();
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
            switch (change.Kind)
            {
                case elementChanged:
                case senderChanged:
                case elementReheard:
                    TakeKeyChange(change.Kind, change.Target!, change.KeyIndex, change.Wanted);
                    break;
                case sharedChanged:
                    TakeSharedChange(change.KeyIndex, change.Wanted);
                    break;
                case unitChanged:
                    TakeUnitChanged((ObservableCollectionOrderingComparer<TElement>.Entry)change.Target!, change.KeyIndex);
                    break;
                case targetChanged:
                    TakeTargetChange(change.Target!, change.KeyIndex, change.Wanted);
                    break;
                case keyObserved:
                    TakeKeyObserved((IObservableExpression<TElement, IComparable>)change.Target!);
                    break;
                case unheardHeard:
                    var placeholder = (UnheardObservation<TElement, IComparable>)change.Target!;
                    if (!placeholder.IsDisposed)
                    {
                        placeholder.Evaluate();
                        TakeKeyObserved(placeholder);
                    }
                    break;
                case sourceChanged:
                    if (change.Copy is null)
                    {
                        if (Volatile.Read(ref outOfStep))
                            break;
                        if (!FitsHeld(change.SourceChange!, results.Count + withheldOccurrences))
                        {
                            Volatile.Write(ref outOfStep, true);
                            Interlocked.MemoryBarrier();
                            var shown = ReportOutOfStep();
                            using (BeginCommit())
                            using (ObservedLock.Enter(access, this, LockKind.Access))
                                if (!released)
                                {
                                    faults.Add(shown);
                                    faultsChanged = true;
                                    TakeFaultWithAccess();
                                }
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
            }
        }
        finally
        {
            LetGoOfLeaving();
            LetGoOfUnrecorded();
            EndTake();
            ReportOwed();
        }
    }

    /// <summary>
    /// Has each key's listener let go of what no unit holds any more, once a take has committed
    /// </summary>
    void EndTake()
    {
        if (released || keyListeners is not { } listeners)
            return;
        for (var i = 0; i < listeners.Length; ++i)
            listeners[i].EndTake();
    }

    /// <summary>
    /// Takes the query's first read, holding the source's change lock only to copy it, read its number and fault and subscribe to it; then each distinct element's keys are observed and the elements sorted with no lock held, and every element placed at once, the query having nothing to announce to yet. Where reading throws, the query lets go of everything it took and is released
    /// </summary>
    void TakeFirstRead()
    {
        TElement[] copy;
        Exception? sourceFault;
        using (HoldChangesOf(source))
        {
            copy = CopySource();
            heardNumber = source.ContentsNumber;
            sourceFault = source.OperationFault;
            sourceSubscription = source.SubscribeDependent(this);
        }
        List<ObservableCollectionOrderingComparer<TElement>.Entry>? observed = null;
        try
        {
            var (arrived, _) = ObserveArrivals(copy, entries);
            observed = arrived;
            var placeable = Placeable(arrived);
            using (ObservedLock.Enter(access, this, LockKind.Access))
            {
                RecordAllWithAccess(arrived);
                results.Reset(PlaceAllWithAccess(placeable));
                results.CollectionChanged += ResultsCollectionChanged;
                ((INotifyPropertyChanged)results).PropertyChanged += ResultsPropertyChanged;
                TakeFaultWithAccess();
                InheritOperationFault(sourceFault);
            }
            sourceOrder = SourceOrderOf(copy);
        }
        catch
        {
            released = true;
            ExceptionDispatchInfo? alsoThrown = null;
            var recorded = new HashSet<ObservableCollectionOrderingComparer<TElement>.Entry>(ReferenceEqualityComparer.Instance);
            foreach (var entry in entries.Values)
            {
                recorded.Add(entry);
                for (int i = 0, ii = keySelectors.Length; i < ii; ++i)
                    ReleaseKey(entry, i, ref alsoThrown);
            }
            if (observed is not null)
                foreach (var entry in observed)
                    if (!recorded.Contains(entry))
                        for (int i = 0, ii = keySelectors.Length; i < ii; ++i)
                            ReleaseKey(entry, i, ref alsoThrown);
            entries.Clear();
            if (keyListeners is { } listeners)
                for (var i = 0; i < listeners.Length; ++i)
                    try
                    {
                        listeners[i].Release();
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

    /// <summary>
    /// Places entries sorted already into an order holding none and lists the whole order, with the lock held; occurrences held back are counted afresh
    /// </summary>
    List<TElement> PlaceAllWithAccess(List<ObservableCollectionOrderingComparer<TElement>.Entry> sorted)
    {
        positions.Clear();
        var ordered = new List<(ObservableCollectionOrderingComparer<TElement>.Entry Item, int Weight)>(Math.Min(sorted.Count, 2048));
        foreach (var entry in sorted)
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
        foreach (var entry in entries.Values)
            if (entry.Node is null)
                withheldOccurrences += entry.Occurrences;
        var intoOrder = new List<TElement>(positions.TotalWeight);
        for (var node = positions.FirstNode; node is not null; node = positions.Next(node))
            for (int i = 0, ii = node.Weight; i < ii; ++i)
                intoOrder.Add(node.Item.Element);
        return intoOrder;
    }

    /// <summary>
    /// Takes a change of one key of an element heard by its listener, or the element's being heard again: an object which is not one of the elements, and is not one the query could not stop listening to, is taken as another sender, for which that key of every element is evaluated again, warning the observer's logger the first time the query hears such a change by any of its keys
    /// </summary>
    void TakeKeyChange(int kind, object element, int keyIndex, long wanted)
    {
        if (element is not TElement typed || !entries.TryGetValue(typed, out var entry) || !ReferenceEquals(entry.Element, element))
        {
            keyListeners![keyIndex].MarkRemakes(element, null);
            if (kind == senderChanged && (stillHeard is not { } heard || !heard.TryGetValue(element, out _)))
            {
                if (Interlocked.Exchange(ref warnedOfAnotherSender, 1) == 0)
                    collectionObserver.WarnElementChangeAnnouncedByAnotherSender(ToString(), element.GetType());
                TakeSharedChange(keyIndex, heededAlways);
            }
            return;
        }
        var listener = keyListeners![keyIndex];
        listener.MarkRemakes(element, entry);
        if (listener.Begin(entry).Apart is not null || kind != elementReheard && !listener.Heeds(entry, wanted))
            return;
        TakeKey(entry, keyIndex);
    }

    /// <summary>
    /// Evaluates one key of an element with no lock held and commits what it yields: a change the evaluation causes of the same key of the same element is taken as one it asked for itself, for which the key is evaluated again without committing, until it settles or is held as never settling, as an observation evaluates again before it announces
    /// </summary>
    /// <summary>
    /// Records that a defect ended the evaluation of an element's key for a change with no answer, showing it in the query's fault in a commit section of its own; nothing of the evaluation is committed, and the element keeps its keys and its place
    /// </summary>
    void Owe(ObservableCollectionOrderingComparer<TElement>.Entry entry, Exception defect)
    {
        (owedUnits ??= new()).Owe(entry, entry.Element, defect, out _);
        owedAgain = true;
        using (BeginCommit())
        using (ObservedLock.Enter(access, this, LockKind.Access))
        {
            if (released || !IsCurrent(entry))
                return;
            RecordFaultsWithAccess(entry);
            TakeFaultWithAccess();
        }
    }

    private protected override bool HasTurn =>
        turn.IsHeldByCurrentThread;

    private protected override void HaveEverythingToldAnnounced(ObservableQuerySubscription subscription) =>
        turn.Enter(new(everythingTold, subscription));

    /// <summary>
    /// Records that an interrupt of the thread ended the evaluation of an element's key, or a comparison of it, the element keeping what it holds until every key of it is evaluated again in the query's next turn
    /// </summary>
    void OweInterrupted(ObservableCollectionOrderingComparer<TElement>.Entry entry)
    {
        (owedUnits ??= new()).OweInterrupted(entry);
        owedAgain = true;
    }

    /// <summary>
    /// Reports the entries the take under way left owed an answer, one report for all of them, where it left any, and owes the observer a turn for any an interrupt left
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
    /// Records that an entry owed an answer has one, no longer showing it in the query's fault, in a commit section of its own
    /// </summary>
    void SettleOwed(ObservableCollectionOrderingComparer<TElement>.Entry entry)
    {
        if (owedUnits?.Settle(entry) is null)
            return;
        using (BeginCommit())
        using (ObservedLock.Enter(access, this, LockKind.Access))
        {
            if (released || !IsCurrent(entry))
                return;
            RecordFaultsWithAccess(entry);
            TakeFaultWithAccess();
        }
    }

    /// <summary>
    /// Evaluates again every key of every entry a defect left with no answer, before the query takes anything else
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
            var entry = (ObservableCollectionOrderingComparer<TElement>.Entry)unit;
            if (!IsCurrent(entry) || keyListeners is null)
            {
                owed.Settle(entry);
                continue;
            }
            owedAgain = false;
            for (var i = 0; i < keySelectors.Length && !released; ++i)
                TakeKey(entry, i);
            if (!owedAgain)
                SettleOwed(entry);
        }
    }

    void TakeKey(ObservableCollectionOrderingComparer<TElement>.Entry entry, int keyIndex)
    {
        var listener = keyListeners![keyIndex];
        var taking = changeTakings![keyIndex] ??= listener.BeginRun();
        var rounds = 0;
        var first = listener.IsObservedApart(entry) ? 1 : EvaluationLine.NumberFor(listener, entry);
        while (true)
        {
            if (released || !IsCurrent(entry))
                return;
            if (first + rounds > ObservableExpression.UnsettledEvaluationLimit)
            {
                CommitKey(entry, keyIndex, listener.NeverSettled(entry.Element), null, true);
                return;
            }
            var change = listener.Begin(entry);
            taking.AskedByItself = false;
            taking.Requested = false;
            taking.RoundsAskedByItself = first - 1 + rounds;
            IComparable? comparable;
            Exception? fault;
            evaluatingEntry = entry;
            evaluatingKey = keyIndex;
            try
            {
                comparable = listener.EvaluateChange(entry.Element, entry, taking, ref change, out fault);
            }
            catch (Exception ex) when (ex is not ThreadAbortException)
            {
                ElementListener<TElement, IComparable>.Discard(ref change);
                if (OwedInterrupts.Owe(ex))
                    OweInterrupted(entry);
                else
                    Owe(entry, ex);
                return;
            }
            catch
            {
                ElementListener<TElement, IComparable>.Discard(ref change);
                throw;
            }
            finally
            {
                evaluatingEntry = null;
                evaluatingKey = -1;
            }
            if (OwedInterrupts.IsInterrupt(fault))
            {
                ElementListener<TElement, IComparable>.Discard(ref change);
                OweInterrupted(entry);
                return;
            }
            var neverSettled = listener.NeverSettles(taking, change);
            if (neverSettled)
            {
                fault = listener.NeverSettled(entry.Element);
                comparable = null;
            }
            if (!neverSettled && taking.AskedByItself && change.Built is null)
            {
                ElementListener<TElement, IComparable>.Discard(ref change);
                ++rounds;
                continue;
            }
            listener.End(entry, taking, ref change, ref comparable, ref fault);
            if (taking.Requested && !neverSettled && change.Built is null && change.Apart is null && !released && IsCurrent(entry))
                continue;
            if (change.Apart is { } observed && !neverSettled)
                (fault, comparable) = observed.Evaluation;
            CommitKey(entry, keyIndex, fault, comparable, true, first + rounds, ElementListener<TElement, IComparable>.HasDecided(taking) ? taking : null);
            if (released || !taking.Requested)
                return;
        }
    }

    /// <summary>
    /// Takes what an observation of a key, or a stand-in for one, now evaluates to
    /// </summary>
    void TakeKeyObserved(IObservableExpression<TElement, IComparable> observation)
    {
        if (!entries.TryGetValue(observation.Argument, out var entry))
            return;
        var keyCount = keySelectors.Length;
        var keyIndex = 0;
        while (keyIndex < keyCount && !ReferenceEquals(entry.KeyAt(keyIndex).Observation, observation))
            ++keyIndex;
        if (keyIndex == keyCount)
            return;
        var (fault, comparable) = observation.Evaluation;
        if (OwedInterrupts.IsInterrupt(fault))
            OweInterrupted(entry);
        else
            CommitKey(entry, keyIndex, fault, comparable, false);
    }

    /// <summary>
    /// Takes the query's release: every key of every element is let go of, the listeners' states with them, the results are let go of, and the query's subscription to its source taken off, each past what the others throw
    /// </summary>
    void TakeRelease()
    {
        released = true;
        ExceptionDispatchInfo? thrown = null;
        List<ObservableCollectionOrderingComparer<TElement>.Entry> all;
        using (ObservedLock.Enter(access, this, LockKind.Access))
        {
            if (sourceSubscription is not null)
                source.UnsubscribeDependent(sourceSubscription);
            ((INotifyPropertyChanged)results).PropertyChanged -= ResultsPropertyChanged;
            results.CollectionChanged -= ResultsCollectionChanged;
            all = [.. entries.Values];
        }
        foreach (var entry in all)
            for (int i = 0, ii = keySelectors.Length; i < ii; ++i)
                ReleaseKey(entry, i, ref thrown);
        using (ObservedLock.Enter(access, this, LockKind.Access))
        {
            unheard?.Clear();
            entries.Clear();
            sourceOrder = null;
            positions.Clear();
            withheldOccurrences = 0;
            faults.Clear();
            owedUnits?.Clear();
            faultsChanged = true;
        }
        if (keyListeners is { } listeners)
            for (var i = 0; i < listeners.Length; ++i)
                try
                {
                    if (changeTakings![i] is { } taking)
                    {
                        changeTakings[i] = null;
                        listeners[i].EndRun(taking);
                    }
                    listeners[i].Release();
                }
                catch (Exception ex)
                {
                    KeepOrReport(ref thrown, ex);
                }
        thrown?.Throw();
    }

    /// <summary>
    /// Takes a change of what one key's selector shares: that key of each element the change asks of, by <paramref name="wanted"/>, is evaluated in the order the elements' keys were first evaluated, which is the order an observation of each key would announce in, and committed by itself just after it is evaluated, before the next is evaluated
    /// </summary>
    void TakeSharedChange(int keyIndex, long wanted)
    {
        var listener = keyListeners![keyIndex];
        if (!listener.BeginScan(wanted))
            return;
        List<ObservableCollectionOrderingComparer<TElement>.Entry> units;
        try
        {
            units = new(entries.Count);
            foreach (var entry in entries.Values)
                if (listener.Wants(entry, wanted))
                    units.Add(entry);
        }
        finally
        {
            listener.EndScan();
        }
        units.Sort(static (x, y) => x.Arrival.CompareTo(y.Arrival));
        ExceptionDispatchInfo? thrown = null;
        foreach (var entry in units)
        {
            if (released)
                break;
            try
            {
                TakeKey(entry, keyIndex);
            }
            catch (Exception ex)
            {
                KeepOrReport(ref thrown, ex);
            }
        }
        thrown?.Throw();
    }

    /// <summary>
    /// Takes a change of the source, or a copy of it the hearing thread made, one step at a time: the elements which leave go out in runs, each run a commit of its own, and the elements which arrive are observed and sorted with no lock held and then placed in runs, each a commit of its own, the occurrences an element already placed gains a commit of their own as well; a copy replaces what the query holds in one commit, elements it held keeping their places among those their keys tie with (see <see cref="PlaceableAfterKept"/>), the keys of what it held being let go of after it
    /// </summary>
    void TakeSourceChange(NotifyCollectionChangedEventArgs e, TElement[]? copy)
    {
        if (e.Action is NotifyCollectionChangedAction.Reset)
        {
            ObservableCollectionOrderingComparer<TElement>.Entry[] oldEntries = [.. entries.Values];
            var oldUnheard = unheard;
            unheard = null;
            owedUnits?.Clear();
            var (arrived, _) = ObserveArrivals(copy!, new ElementEntries<TElement, ObservableCollectionOrderingComparer<TElement>.Entry>(elementIdentity));
            var placeable = PlaceableAfterKept(arrived);
            using (BeginCommit())
            using (ObservedLock.Enter(access, this, LockKind.Access))
            {
                if (released)
                    return;
                entries.Clear();
                faults.Clear();
                faultsChanged = true;
                RecordAllWithAccess(arrived);
                results.Reset(PlaceAllWithAccess(placeable));
                enumerationSnapshot = null;
                enumerationSnapshotShared = false;
                TakeFaultWithAccess();
            }
            var newUnheard = unheard;
            unheard = oldUnheard;
            foreach (var entry in oldEntries)
                for (int i = 0, ii = keySelectors.Length; i < ii; ++i)
                {
                    ExceptionDispatchInfo? thrown = null;
                    ReleaseKey(entry, i, ref thrown);
                    if (thrown is not null)
                        KeepInTake(thrown.SourceException);
                }
            unheard = newUnheard;
            sourceOrder = SourceOrderOf(copy!);
            return;
        }
        if (e.Action is NotifyCollectionChangedAction.Move)
        {
            if (sourceOrder is { } order && e.OldItems is { Count: > 0 } moved)
            {
                if (e.OldStartingIndex >= 0 && e.NewStartingIndex >= 0 && e.OldStartingIndex + moved.Count <= order.Count && e.NewStartingIndex + moved.Count <= order.Count)
                    ListEdits.MoveRange(order, e.OldStartingIndex, e.NewStartingIndex, moved.Count);
                else
                    sourceOrder = null;
            }
            return;
        }
        var oldItems = e.OldItems;
        var newItems = e.NewItems;
        ObservableCollectionOrderingComparer<TElement>.Entry? lone = null;
        ObservableCollectionOrderingComparer<TElement>.Entry?[]? leavingEntries = null;
        List<ObservableCollectionOrderingComparer<TElement>.Entry>? leaving = null;
        if (oldItems is { Count: > 0 })
        {
            if (oldItems.Count == 1 && newItems is not { Count: > 0 })
                lone = LeavingEntry(e, oldItems);
            else
            {
                leavingEntries = LeavingEntries(e, oldItems);
                leaving = new(leavingEntries.Length);
                foreach (var entry in leavingEntries)
                    if (entry is not null)
                        leaving.Add(entry);
                if (newItems is { Count: > 0 })
                    Balance(ref leaving, ref newItems);
            }
        }
        if (lone is not null || leaving is { Count: > 0 })
            try
            {
                TakeRemovals(lone, leaving);
            }
            catch (Exception ex)
            {
                KeepInTake(ex);
            }
        if (newItems is { Count: > 0 } && !released)
            try
            {
                TakeInsertions(newItems);
            }
            catch (Exception ex)
            {
                KeepInTake(ex);
            }
        if (e.Action is NotifyCollectionChangedAction.Replace && leavingEntries is not null && !released)
            TakeReplacedByThemselves(leavingEntries, e.NewItems!);
        if (sourceOrder is { } arrivalOrder && e.NewItems is { Count: > 0 } added && !released)
        {
            if (e.NewStartingIndex >= 0 && e.NewStartingIndex <= arrivalOrder.Count)
                arrivalOrder.InsertRange(e.NewStartingIndex, SourceOrderOf(added)!);
            else
                sourceOrder = null;
        }
    }

    /// <summary>
    /// Yields the entry of each of the specified elements, in their order, found by each element's identity as it arrives, where the ordering keeps its elements' entries in the source's order, and otherwise nothing
    /// </summary>
    List<ObservableCollectionOrderingComparer<TElement>.Entry?>? SourceOrderOf(IList elements)
    {
        if (!typeof(TElement).IsValueType)
            return null;
        var order = new List<ObservableCollectionOrderingComparer<TElement>.Entry?>(elements.Count);
        for (int i = 0, ii = elements.Count; i < ii; ++i)
            order.Add(entries.TryGetValue((TElement)elements[i]!, out var entry) ? entry : null);
        return order;
    }

    /// <summary>
    /// Yields the entry of the one occurrence a change of the source took away: by its place where the ordering keeps its entries in the source's order, and otherwise by its element, which is told apart by reference where elements are references
    /// </summary>
    ObservableCollectionOrderingComparer<TElement>.Entry? LeavingEntry(NotifyCollectionChangedEventArgs e, IList oldItems)
    {
        if (sourceOrder is { } order)
        {
            if (e.OldStartingIndex >= 0 && e.OldStartingIndex < order.Count)
            {
                var entry = order[e.OldStartingIndex];
                order.RemoveAt(e.OldStartingIndex);
                return entry;
            }
            sourceOrder = null;
        }
        return entries.TryGetValue((TElement)oldItems[0]!, out var found) ? found : null;
    }

    /// <summary>
    /// Yields the entry of each occurrence a change of the source took away, in the change's order, as <see cref="LeavingEntry"/> does for one
    /// </summary>
    ObservableCollectionOrderingComparer<TElement>.Entry?[] LeavingEntries(NotifyCollectionChangedEventArgs e, IList oldItems)
    {
        var leaving = new ObservableCollectionOrderingComparer<TElement>.Entry?[oldItems.Count];
        if (sourceOrder is { } order)
        {
            if (e.OldStartingIndex >= 0 && e.OldStartingIndex + oldItems.Count <= order.Count)
            {
                order.CopyTo(e.OldStartingIndex, leaving, 0, oldItems.Count);
                order.RemoveRange(e.OldStartingIndex, oldItems.Count);
                return leaving;
            }
            sourceOrder = null;
        }
        for (var i = 0; i < leaving.Length; ++i)
            leaving[i] = entries.TryGetValue((TElement)oldItems[i]!, out var entry) ? entry : null;
        return leaving;
    }

    /// <summary>
    /// Counts the occurrences a replacement takes away and brings by entry, an arriving element's entry being found by its identity as it arrives, and leaves out of each what the other balances, since an element whose number of occurrences the replacement leaves as it was neither leaves the order nor arrives in it, and one whose number changed gains or loses only the difference
    /// </summary>
    void Balance(ref List<ObservableCollectionOrderingComparer<TElement>.Entry> leaving, ref IList newItems)
    {
        var net = new Dictionary<ObservableCollectionOrderingComparer<TElement>.Entry, int>(ReferenceEqualityComparer.Instance);
        foreach (var entry in leaving)
            net[entry] = (net.TryGetValue(entry, out var count) ? count : 0) - 1;
        var balanced = false;
        var arriving = new ObservableCollectionOrderingComparer<TElement>.Entry?[newItems.Count];
        for (int i = 0, ii = newItems.Count; i < ii; ++i)
            if (entries.TryGetValue((TElement)newItems[i]!, out var entry) && net.TryGetValue(entry, out var count))
            {
                arriving[i] = entry;
                net[entry] = count + 1;
                balanced |= count < 0;
            }
        if (!balanced)
            return;
        var stillLeaving = new List<ObservableCollectionOrderingComparer<TElement>.Entry>();
        foreach (var entry in leaving)
            if (net[entry] < 0)
            {
                stillLeaving.Add(entry);
                ++net[entry];
            }
        var stillArriving = new List<TElement>();
        for (int i = 0, ii = newItems.Count; i < ii; ++i)
            if (arriving[i] is not { } entry)
                stillArriving.Add((TElement)newItems[i]!);
            else if (net[entry] > 0)
            {
                stillArriving.Add((TElement)newItems[i]!);
                --net[entry];
            }
        leaving = stillLeaving;
        newItems = stillArriving;
    }

    /// <summary>
    /// Evaluates again, with the pins they have, the keys of each element a replacement put where it already was, once the replacement is taken, the element never having left, listening to it again or observing its keys again first where that threw before; keys observed each by an observation of its own are evaluated by those observations, which the replacement leaves as they were
    /// </summary>
    void TakeReplacedByThemselves(ObservableCollectionOrderingComparer<TElement>.Entry?[] oldEntries, IList newItems)
    {
        List<ObservableCollectionOrderingComparer<TElement>.Entry>? taken = null;
        for (int i = 0, ii = Math.Min(oldEntries.Length, newItems.Count); i < ii && !released; ++i)
        {
            if (oldEntries[i] is not { } entry || !entries.TryGetValue((TElement)newItems[i]!, out var arrived) || !ReferenceEquals(arrived, entry) || taken is not null && taken.Contains(entry))
                continue;
            (taken ??= []).Add(entry);
            HearAgain(entry);
            if (keyListeners is null)
                continue;
            for (var keyIndex = 0; keyIndex < keySelectors.Length && !released; ++keyIndex)
                try
                {
                    TakeKey(entry, keyIndex);
                }
                catch (Exception ex)
                {
                    KeepInTake(ex);
                }
        }
    }

    /// <summary>
    /// Takes the elements a change of the source added: those new to the query are observed with no lock held and sorted, those already kept gain their occurrences, each element already placed in a commit of its own, and the new ones are placed in runs which land between the same two elements of the order, each run a commit of its own
    /// </summary>
    void TakeInsertions(IList newItems)
    {
        if (newItems.Count == 1)
        {
            TakeInsertion((TElement)newItems[0]!);
            return;
        }
        var elements = new TElement[newItems.Count];
        for (var i = 0; i < elements.Length; ++i)
            elements[i] = (TElement)newItems[i]!;
        var (arrived, grown) = ObserveArrivals(elements, entries);
        if (released)
            return;
        var placeable = Placeable(arrived);
        if (positions.Count == 0 && withheldOccurrences == 0 && grown is null)
        {
            using (BeginCommit())
            using (ObservedLock.Enter(access, this, LockKind.Access))
            {
                if (released)
                    return;
                RecordAllWithAccess(arrived);
                var ordered = PlaceAllWithAccess(placeable);
                if (ordered.Count > 0)
                    results.InsertRange(0, ordered);
                TakeFaultWithAccess();
            }
            return;
        }
        if (arrived.Count > 0)
            using (BeginCommit())
            using (ObservedLock.Enter(access, this, LockKind.Access))
            {
                if (released)
                    return;
                foreach (var entry in arrived)
                {
                    RecordWithAccess(entry);
                    if (entry.FaultedKeys == 0)
                        withheldOccurrences += entry.Occurrences;
                }
                TakeFaultWithAccess();
            }
        if (grown is not null)
            foreach (var (entry, count) in grown)
                try
                {
                    using (BeginCommit())
                    using (ObservedLock.Enter(access, this, LockKind.Access))
                    {
                        if (released || !IsCurrent(entry))
                            continue;
                        entry.Occurrences += count;
                        if (entry.FaultedKeys > 0)
                        {
                            RecordFaultsWithAccess(entry);
                            TakeFaultWithAccess();
                        }
                        if (entry.Node is { } node)
                        {
                            var occurrences = count == 1 ? singleOccurrence : (IEnumerable<TElement>)Enumerable.Repeat(entry.Element, count).ToArray();
                            singleOccurrence[0] = entry.Element;
                            results.InsertRange(positions.PrefixWeightBefore(node), occurrences);
                            singleOccurrence[0] = default!;
                            positions.SetWeight(node, node.Weight + count);
                        }
                        else
                            withheldOccurrences += count;
                    }
                }
                catch (Exception ex)
                {
                    KeepInTake(ex);
                }
        for (var start = 0; start < placeable.Count && !released;)
        {
            var entry = placeable[start];
            if (entry.Node is not null || entry.FaultedKeys > 0 || !IsCurrent(entry))
            {
                ++start;
                continue;
            }
            int index;
            try
            {
                index = positions.CountWhile(precedesDestination, (searchComparer, entry, (ObservableCollectionOrderingComparer<TElement>.Entry?)null, false));
            }
            catch (Exception ex)
            {
                FaultRecordedByComparison(entry, ex);
                ++start;
                continue;
            }
            var end = start + 1;
            ObservableCollectionOrderingComparer<TElement>.Entry? successor = null;
            while (end < placeable.Count && placeable[end] is { Node: null, FaultedKeys: 0 } next)
            {
                if (index != positions.Count)
                    try
                    {
                        if (searchComparer.Compare(next, successor ??= positions.NodeAt(index).Item) >= 0)
                            break;
                    }
                    catch (Exception ex)
                    {
                        FaultRecordedByComparison(next, ex);
                        break;
                    }
                ++end;
            }
            try
            {
                using (BeginCommit())
                using (ObservedLock.Enter(access, this, LockKind.Access))
                {
                    if (released)
                        return;
                    var weight = 0;
                    var placed = new (ObservableCollectionOrderingComparer<TElement>.Entry Item, int Weight)[end - start];
                    for (var i = start; i < end; ++i)
                    {
                        placed[i - start] = (placeable[i], placeable[i].Occurrences);
                        weight += placeable[i].Occurrences;
                    }
                    var occurrences = new TElement[weight];
                    var occurrence = 0;
                    foreach (var (arrival, count) in placed)
                        for (var j = 0; j < count; ++j)
                            occurrences[occurrence++] = arrival.Element;
                    withheldOccurrences -= weight;
                    if (placed.Length == 1)
                        placed[0].Item.Node = positions.Insert(index, placed[0].Item, weight);
                    else
                        foreach (var node in positions.InsertRange(index, placed))
                            node.Item.Node = node;
                    results.InsertRange(positions.PrefixWeightBefore(index), occurrences);
                    TakeFaultWithAccess();
                }
            }
            catch (Exception ex)
            {
                KeepInTake(ex);
            }
            start = end;
        }
    }

    /// <summary>
    /// Takes one element a change of the source added, as <see cref="TakeInsertions"/> does for several, with nothing allocated for the purpose but what observing a new element makes
    /// </summary>
    void TakeInsertion(TElement element)
    {
        if (entries.TryGetValue(element, out var known))
        {
            HearAgain(known);
            using (BeginCommit())
            using (ObservedLock.Enter(access, this, LockKind.Access))
            {
                if (released || !IsCurrent(known))
                    return;
                ++known.Occurrences;
                if (known.FaultedKeys > 0)
                {
                    RecordFaultsWithAccess(known);
                    TakeFaultWithAccess();
                }
                if (known.Node is { } node)
                {
                    singleOccurrence[0] = element;
                    results.InsertRange(positions.PrefixWeightBefore(node), singleOccurrence);
                    singleOccurrence[0] = default!;
                    positions.SetWeight(node, node.Weight + 1);
                }
                else
                    ++withheldOccurrences;
            }
            return;
        }
        var entry = ObserveElement(element);
        observedInTake.Add(entry);
        entry.Occurrences = 1;
        if (released)
            return;
        var index = -1;
        if (entry.FaultedKeys == 0)
            try
            {
                index = positions.CountWhile(precedesDestination, (searchComparer, entry, (ObservableCollectionOrderingComparer<TElement>.Entry?)null, false));
            }
            catch (Exception ex)
            {
                FaultByComparison(entry, ex);
            }
        using (BeginCommit())
        using (ObservedLock.Enter(access, this, LockKind.Access))
        {
            if (released)
                return;
            RecordWithAccess(entry);
            if (index >= 0)
            {
                entry.Node = positions.Insert(index, entry, 1);
                singleOccurrence[0] = element;
                results.InsertRange(positions.PrefixWeightBefore(index), singleOccurrence);
                singleOccurrence[0] = default!;
            }
            TakeFaultWithAccess();
        }
    }

    /// <summary>
    /// Takes the elements a change of the source removed: all of them at once where the change empties the source, and otherwise the occurrences held back at once, and those in the order in runs which stand next to one another and leave the order entirely, from the last place to the first, each run a commit of its own
    /// </summary>
    void TakeRemovals(ObservableCollectionOrderingComparer<TElement>.Entry? lone, List<ObservableCollectionOrderingComparer<TElement>.Entry>? several)
    {
        if ((lone is not null ? 1 : several!.Count) == results.Count + withheldOccurrences)
        {
            using (BeginCommit())
            using (ObservedLock.Enter(access, this, LockKind.Access))
            {
                if (released)
                    return;
                foreach (var entry in entries.Values)
                    leaving.Add(entry);
                entries.Clear();
                positions.Clear();
                withheldOccurrences = 0;
                faults.Clear();
                owedUnits?.Clear();
                faultsChanged = true;
                if (results.Count > 0)
                    results.RemoveRange(0, results.Count);
                TakeFaultWithAccess();
            }
            return;
        }
        if (lone is not null || several!.Count == 1)
        {
            var entry = lone ?? several![0];
            using (BeginCommit())
            using (ObservedLock.Enter(access, this, LockKind.Access))
            {
                if (released || !IsCurrent(entry))
                    return;
                RemoveElementOccurrencesWithAccess(entry, 1);
                TakeFaultWithAccess();
            }
            return;
        }
        List<(int Index, ObservableCollectionOrderingComparer<TElement>.Entry Entry, int Count)> removals;
        using (BeginCommit())
        using (ObservedLock.Enter(access, this, LockKind.Access))
        {
            if (released)
                return;
            removals = new(several!.Count);
            for (int i = 0, ii = several.Count; i < ii; ++i)
            {
                var entry = several[i];
                if (!IsCurrent(entry))
                    continue;
                if (entry.Node is { } node)
                    removals.Add((positions.IndexOf(node), entry, 1));
                else
                {
                    --withheldOccurrences;
                    if (--entry.Occurrences <= 0)
                        ReleaseEntryWithAccess(entry);
                    else if (entry.FaultedKeys > 0)
                        RecordFaultsWithAccess(entry);
                }
            }
            TakeFaultWithAccess();
        }
        MergeByPlace(removals);
        for (var start = 0; start < removals.Count && !released;)
            try
            {
                using (BeginCommit())
                using (ObservedLock.Enter(access, this, LockKind.Access))
                {
                    if (released)
                        return;
                    start = RemoveRunWithAccess(removals, start);
                    TakeFaultWithAccess();
                }
            }
            catch (Exception ex)
            {
                KeepInTake(ex);
            }
    }

    /// <summary>
    /// Takes the next of a change's removals and those after it which stand immediately before it in the order and leave it entirely out of the order as one step, and returns where the next step begins
    /// </summary>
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
            if (IsCurrent(entry))
                RemoveElementOccurrencesWithAccess(entry, count);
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

    /// <summary>
    /// Takes a change of something one key's units read through their links by evaluating that key again for each element reading it through a link the change concerns, as they stand when the change is taken
    /// </summary>
    void TakeTargetChange(object target, int keyIndex, long links)
    {
        foreach (var unit in keyListeners![keyIndex].ReadersOf(target, links))
        {
            if (released)
                return;
            if (unit is ObservableCollectionOrderingComparer<TElement>.Entry entry && IsCurrent(entry))
                TakeKey(entry, keyIndex);
        }
    }

    /// <summary>
    /// Takes what the observation of one key of an element observed apart now evaluates to, as the observation announces it
    /// </summary>
    void TakeUnitChanged(ObservableCollectionOrderingComparer<TElement>.Entry entry, int keyIndex)
    {
        if (!IsCurrent(entry) || keyListeners![keyIndex].Begin(entry).Apart is not { } observation)
            return;
        var (fault, comparable) = observation.Evaluation;
        CommitKey(entry, keyIndex, fault, comparable, true);
    }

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

    public override string ToString() =>
        $"ordering of {source} by {string.Join(" then ", SelectorsAndDirections.Select(selectorAndDirection => $"{selectorAndDirection.keySelectorExpression}{(selectorAndDirection.isDescending ? " descending" : string.Empty)}"))}";
}
