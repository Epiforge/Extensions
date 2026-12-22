namespace Epiforge.Extensions.Expressions.Observable.Query;

/// <summary>
/// Maps the elements of a source to a dictionary by a key and a value it observes for each distinct element directly, where the element earliest in the source wins a key more than one claims, and an element whose key or value faults claims no key
/// </summary>
sealed class ObservableCollectionToDictionaryQuery<TElement, TKey, TValue>(CollectionObserver collectionObserver, ObservableCollectionQuery<TElement> source, Expression<Func<TElement, TKey>> keySelector, Expression<Func<TElement, TValue>> valueSelector, IEqualityComparer<TKey> equalityComparer) :
    ObservableDictionaryQuery<TKey, TValue>(collectionObserver),
    IObservableQueryDependent
    where TKey : notnull
{
    /// <summary>
    /// Pairs an element's key with its value, comparing both with their types' default equality, where a <see cref="KeyValuePair{TKey, TValue}" /> is compared as a value type is by default, boxing it, and offering both as the parts of a tuple so that a pair holding a value a held slot made again let go of is told apart from one taken in its place
    /// </summary>
    internal readonly struct Claim(TKey key, TValue value) :
        IEquatable<Claim>,
        ITuple
    {
        object? ITuple.this[int index] =>
            index switch
            {
                0 => Key,
                1 => Value,
                _ => throw new IndexOutOfRangeException()
            };

        int ITuple.Length =>
            2;

        public TKey Key { get; } = key;

        public TValue Value { get; } = value;

        public bool Equals(Claim other) =>
            EqualityComparer<TKey>.Default.Equals(Key, other.Key) && EqualityComparer<TValue>.Default.Equals(Value, other.Value);

        public override bool Equals(object? obj) =>
            obj is Claim other && Equals(other);

        public override int GetHashCode() =>
            HashCode.Combine(Key, Value);
    }

    /// <summary>
    /// What is kept for one distinct element: the observation of its key and value, their latest evaluation, and the positions at which the element occurs in the source
    /// </summary>
    sealed class Entry(TElement element, IObservableExpression<TElement, Claim> observation)
    {
        internal Claim Claim;
        internal readonly TElement Element = element;
        internal Exception? Fault;
        internal NodeSet<Entry> Nodes;
        internal readonly IObservableExpression<TElement, Claim> Observation = observation;
    }

    /// <summary>
    /// The occurrences claiming one key; the instance of the key they are kept by; and, where keys are told apart, the instance of the key the dictionary holds, if it holds one
    /// </summary>
    struct Claimants
    {
        internal bool IsPublished;
        internal NodeSet<Entry> Nodes;
        internal TKey Published;
        internal TKey Stored;
    }

    static readonly bool keepsKeysApart = OwedInterrupts.Once(static () => DirectRemake.KeepsApart<TKey>());
    static readonly IEqualityComparer<TElement> elementComparer = typeof(TElement).IsValueType ? EqualityComparer<TElement>.Default : (IEqualityComparer<TElement>)(object)ReferenceEqualityComparer.Instance;
    static readonly PairedLambdas<Expression<Func<TElement, TValue>>, Expression<Func<TElement, TKey>>, Expression<Func<TElement, Claim>>> pairSelectors = new(static (valueSelector, keySelector) =>
    {
        var elementParameter = Expression.Parameter(typeof(TElement));
        var (key, value) = (LambdaInvocationRewriter.Apply(keySelector, elementParameter), LambdaInvocationRewriter.Apply(valueSelector, elementParameter));
        return (Expression.Lambda<Func<TElement, Claim>>(Expression.New(typeof(Claim).GetConstructor([typeof(TKey), typeof(TValue)])!, key ?? Expression.Invoke(keySelector, elementParameter), value ?? Expression.Invoke(valueSelector, elementParameter)), elementParameter), key is null || value is null);
    });

    /// <summary>
    /// Yields the lambda pairing an element's key with its value, built once for each pair of selectors and kept for as long as both are, since the observer's caches of optimized and compiled lambdas match by reference
    /// </summary>
    /// <remarks>
    /// The table is keyed first by the value selector because the library's own identity selector is the value selector whenever a caller names only a key, and a table keyed first by a selector which dies while the second key lives keeps its pairings until the inner table has been finalized twice
    /// </remarks>
    static Expression<Func<TElement, Claim>> PairSelector(Expression<Func<TElement, TKey>> keySelector, Expression<Func<TElement, TValue>> valueSelector) =>
        pairSelectors.For(valueSelector, keySelector);

    readonly object access = new();
    readonly Dictionary<TKey, Claimants> claimantsByKey = new(equalityComparer);
    PropertyChangedEventHandler? claimEvaluationChangedHandler;
    int claimedOccurrences;
    /// <summary>
    /// The number of keys whose claimants all withdrew during a change, kept until the change is reconciled so that a claim made on the key meanwhile finds the instance of the key the dictionary holds
    /// </summary>
    int emptyClaimants;
    readonly ObservableDictionary<TKey, TValue> dictionary = new(equalityComparer);
    HashSet<TKey>? spareKeySet;
    readonly ElementEntries<TElement, Entry> entries = new(elementComparer);
    IReadOnlyList<KeyValuePair<TKey, TValue>>? enumerationSnapshot;
    readonly FaultList evaluationFaults = new();
    bool faultsChanged = true;
    /// <summary>
    /// Whether this query is following a change of its source, during which it delivers a notification for each key it changes, so that a change its subscribers make to the source in the meantime waits until this one has been followed
    /// </summary>
    bool followingSourceChange;
    /// <summary>
    /// The number of the last change of the source taken or read, by which a change delivered out of the order the source made it is found
    /// </summary>
    long heardNumber;
    IReadOnlyList<TKey>? keysSnapshot;
    int nullKeys;
    readonly PrefixWeightedSequence<Entry> occurrences = new();
    Expression<Func<TElement, Claim>>? pairSelector;
    /// <summary>
    /// The changes the source announced while this query was following another, in the order they were announced, made with the first of them, each with the number it was delivered with
    /// </summary>
    Queue<(NotifyCollectionChangedEventArgs Change, long Number)>? pendingSourceChanges;
    bool released;
    /// <summary>
    /// Whether the query was let go of from within a change of the source on the thread following it, so that what it holds, and what the change goes on to observe, is let go of once the change has been followed to its end rather than from under it
    /// </summary>
    bool releasePending;
    int reportedDuplicateClaims;
    int reportedNullKeys;
    ObservableQuerySubscription? sourceSubscription;
    /// <summary>
    /// How deep the thread following a change of the source is within following it, with the lock held to change it
    /// </summary>
    int takingSource;
    IReadOnlyList<TValue>? valuesSnapshot;
    internal readonly IEqualityComparer<TKey> EqualityComparer = equalityComparer;
    internal readonly Expression<Func<TElement, TKey>> KeySelector = collectionObserver.Engine.Observable(keySelector);
    internal readonly Expression<Func<TElement, TValue>> ValueSelector = collectionObserver.Engine.Observable(valueSelector);

    public override TValue this[TKey key]
    {
        get
        {
            using (ObservedLock.Enter(access, this, LockKind.Access))
                return dictionary[key];
        }
    }

    internal override IEqualityComparer<TKey> KeyComparer =>
        EqualityComparer;

    private protected override int CountAtInitialization =>
        dictionary.Count;

    private protected override int CurrentCount
    {
        get
        {
            using (ObservedLock.Enter(access, this, LockKind.Access))
                return dictionary.Count;
        }
    }

    public override IEnumerable<TKey> Keys
    {
        get
        {
            using (ObservedLock.Enter(access, this, LockKind.Access))
                return keysSnapshot ??= dictionary.Keys.ToList().AsReadOnly();
        }
    }

    public override IEnumerable<TValue> Values
    {
        get
        {
            using (ObservedLock.Enter(access, this, LockKind.Access))
                return valuesSnapshot ??= dictionary.Values.ToList().AsReadOnly();
        }
    }

    /// <summary>
    /// Yields the one handler this query attaches to every element it observes, since a method group converts to a new delegate at each conversion
    /// </summary>
    PropertyChangedEventHandler ClaimEvaluationChangedHandler =>
        claimEvaluationChangedHandler ??= ClaimEvaluationChanged;

    void AddOccurrenceWithAccess(TElement element, int index, HashSet<TKey>? touched)
    {
        if (!TryGetEntryWithAccess(element, out var entry))
            entry = ObserveElementWithAccess(element);
        else
            TryAgainRefusedBy(entry.Observation);
        var node = occurrences.Insert(index, entry, 1);
        entry.Nodes.Add(node);
        ClaimWithAccess(entry, node, touched);
    }

    void BuildWithAccess(HeldElements<TElement> held)
    {
        var index = 0;
        heardNumber = held.Number;
        foreach (var element in held)
            AddOccurrenceWithAccess(element, index++, null);
    }

    /// <summary>
    /// Records that an occurrence of an element claims the element's key, where the element's evaluation did not fault
    /// </summary>
    void ClaimWithAccess(Entry entry, PrefixWeightedSequenceNode<Entry> node, HashSet<TKey>? touched)
    {
        if (entry.Fault is not null)
            return;
        var key = entry.Claim.Key;
        if (key is null)
        {
            ++nullKeys;
            return;
        }
        ++claimedOccurrences;
        var noted = HousekeepingFaults.Noted;
        try
        {
            ref var claimants = ref CollectionsMarshal.GetValueRefOrAddDefault(claimantsByKey, key, out var exists);
            if (!exists)
                claimants.Stored = key;
            else if (claimants.Nodes.Count == 0)
                --emptyClaimants;
            claimants.Nodes.Add(node);
            touched?.Add(key);
        }
        catch (Exception ex) when (HousekeepingFaults.Note(ex, ObserverFaultKind.ConsumerComparison, null, noted))
        {
        }
    }

    /// <summary>
    /// Takes a change of an element's claim as its observation announces it, reporting what that throws as this query's rather than letting it be taken for the throw of a handler of the consumer's
    /// </summary>
    void ClaimEvaluationChanged(object? sender, PropertyChangedEventArgs e)
    {
        try
        {
            HearClaimChange(sender, e);
        }
        catch (Exception ex) when (OwedInterrupts.IsFault(ex))
        {
            Report(ex, ObserverFaultKind.LibraryDefect);
        }
    }

    void HearClaimChange(object? sender, PropertyChangedEventArgs e)
    {
        try
        {
            TakeClaimChange(sender, e);
        }
        catch (Exception ex) when (CutHearing(sourceSubscription, ex))
        {
            source.OweWhole(sourceSubscription!, ex);
        }
    }

    void TakeClaimChange(object? sender, PropertyChangedEventArgs e)
    {
        using var notificationDeferral = DeferNotificationsUntilMutationCompletes();
        if (sender is not IObservableExpression<TElement, Claim> observation || e.PropertyName != nameof(IObservableExpression<,>.Evaluation))
            return;
        HashSet<TKey>? touched = null;
        if (!TryEnterToTake(access, observation, out var entered))
            return;
        using (entered)
        {
            if (released || !TryGetEntryWithAccess(observation.Argument, out var entry) || !ReferenceEquals(entry.Observation, observation))
                return;
            var (fault, claim) = observation.Evaluation;
            var oldFault = entry.Fault;
            var oldClaim = entry.Claim;
            if (ReferenceEquals(oldFault, fault) && (fault is not null || !DirectRemake.IsRetiring(oldClaim, claim) && IsSameClaim(oldClaim, claim)))
                return;
            if (!ReferenceEquals(oldFault, fault))
            {
                if (oldFault is not null)
                    evaluationFaults.RemoveOccurrence(entry);
                if (fault is not null)
                    evaluationFaults.Add(new EvaluationFaultException(entry.Element, fault, entry));
                faultsChanged = true;
            }
            if (oldFault is null && fault is null && (oldClaim.Key is null ? claim.Key is null : claim.Key is not null && IsSameKey(oldClaim.Key, claim.Key)))
            {
                entry.Claim = claim;
                if (claim.Key is not null)
                    TakeClaimOnSameKeyWithAccess(entry, oldClaim.Key!, claim);
            }
            else
            {
                touched = TakeKeySetWithAccess();
                var nodes = entry.Nodes;
                for (int i = 0, ii = nodes.Count; i < ii; ++i)
                    RelinquishWithAccess(entry, nodes[i], touched);
                entry.Fault = fault;
                entry.Claim = fault is null ? claim : default;
                for (int i = 0, ii = nodes.Count; i < ii; ++i)
                    ClaimWithAccess(entry, nodes[i], touched);
            }
            if (touched is null)
                SetOperationFaultWithAccess();
        }
        if (touched is not null)
            Reconcile(touched);
    }

    /// <summary>
    /// Sets what an element's key maps to as the element claims it with another value or with another instance of the key
    /// </summary>
    void TakeClaimOnSameKeyWithAccess(Entry entry, TKey oldKey, Claim claim)
    {
        var key = claim.Key;
        var noted = HousekeepingFaults.Noted;
        try
        {
            if (keepsKeysApart)
            {
                StandOnWinnerWithAccess(key, ReferenceEquals(WinningClaimantWithAccess(claimantsByKey[key].Nodes).Item, entry));
                return;
            }
            var replacesKey = DirectRemake.IsRetiring(oldKey, key);
            if (replacesKey && claimantsByKey.Remove(key, out var claimants))
                claimantsByKey.Add(key, claimants);
            if (ReferenceEquals(WinningClaimantWithAccess(claimantsByKey[key].Nodes).Item, entry))
            {
                if (replacesKey)
                    dictionary.ReplaceRange([oldKey], [new KeyValuePair<TKey, TValue>(key, claim.Value)]);
                else
                    dictionary[key] = claim.Value;
            }
        }
        catch (Exception ex) when (HousekeepingFaults.Note(ex, ObserverFaultKind.ConsumerComparison, null, noted))
        {
        }
    }

    public override bool Contains(KeyValuePair<TKey, TValue> item)
    {
        using (ObservedLock.Enter(access, this, LockKind.Access))
            return dictionary.Contains(item);
    }

    public override bool ContainsKey(TKey key)
    {
        using (ObservedLock.Enter(access, this, LockKind.Access))
            return dictionary.ContainsKey(key);
    }

    public override void CopyTo(KeyValuePair<TKey, TValue>[] array, int arrayIndex)
    {
        using (ObservedLock.Enter(access, this, LockKind.Access))
            ((ICollection<KeyValuePair<TKey, TValue>>)dictionary).CopyTo(array, arrayIndex);
    }

    void DiscardSnapshots()
    {
        enumerationSnapshot = null;
        keysSnapshot = null;
        valuesSnapshot = null;
    }

    void DictionaryCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        DiscardSnapshots();
        OnCollectionChanged(e);
    }

    void DictionaryDictionaryChanged(object? sender, NotifyDictionaryChangedEventArgs<TKey, TValue> e)
    {
        DiscardSnapshots();
        OnDictionaryChanged(e);
    }

    void DictionaryDictionaryChangedBoxed(object? sender, NotifyDictionaryChangedEventArgs<object?, object?> e) =>
        OnDictionaryChangedBoxed(e);

    void DictionaryPropertyChanged(object? sender, PropertyChangedEventArgs e) =>
        OnPropertyChanged(e);

    void DictionaryPropertyChanging(object? sender, PropertyChangingEventArgs e) =>
        OnPropertyChanging(e);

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

    public override IEnumerator<KeyValuePair<TKey, TValue>> GetEnumerator()
    {
        using (ObservedLock.Enter(access, this, LockKind.Access))
            return (enumerationSnapshot ??= dictionary.ToList().AsReadOnly()).GetEnumerator();
    }

    public override IReadOnlyList<KeyValuePair<TKey, TValue>> GetRange(IEnumerable<TKey> keys)
    {
        using (ObservedLock.Enter(access, this, LockKind.Access))
            return dictionary.GetRange(keys);
    }

    static bool IsSameClaim(Claim oldClaim, Claim claim)
    {
        var noted = HousekeepingFaults.Noted;
        try
        {
            return oldClaim.Equals(claim);
        }
        catch (Exception ex) when (HousekeepingFaults.Note(ex, ObserverFaultKind.ConsumerComparison, null, noted))
        {
            throw;
        }
    }

    bool IsSameKey(TKey oldKey, TKey key)
    {
        var noted = HousekeepingFaults.Noted;
        try
        {
            return EqualityComparer.Equals(oldKey, key);
        }
        catch (Exception ex) when (HousekeepingFaults.Note(ex, ObserverFaultKind.ConsumerComparison, null, noted))
        {
            throw;
        }
    }

    /// <summary>
    /// Observes the claim of an element, subscribing before reading it and reading it only once the element is recorded, so that a change made on another thread in between is taken up once the lock is released rather than lost
    /// </summary>
    Entry ObserveElementWithAccess(TElement element)
    {
        var observation = ObserveForThis(pairSelector!, element);
        observation.PropertyChanged += ClaimEvaluationChangedHandler;
        var entry = new Entry(element, observation);
        var noted = HousekeepingFaults.Noted;
        try
        {
            entries.Add(element, entry);
        }
        catch (Exception ex) when (HousekeepingFaults.Note(ex, ObserverFaultKind.ConsumerComparison, null, noted))
        {
        }
        var (fault, claim) = observation.Evaluation;
        entry.Fault = fault;
        if (fault is null)
            entry.Claim = claim;
        else
        {
            evaluationFaults.Add(new EvaluationFaultException(element, fault, entry));
            faultsChanged = true;
        }
        return entry;
    }

    /// <summary>
    /// Maps every key claimed to its winning claimant's value
    /// </summary>
    void MapClaimedKeysWithAccess(ObservableDictionary<TKey, TValue> into)
    {
        var noted = HousekeepingFaults.Noted;
        try
        {
            foreach (var key in claimantsByKey.Keys)
            {
                ref var claimants = ref CollectionsMarshal.GetValueRefOrNullRef(claimantsByKey, key);
                if (keepsKeysApart)
                {
                    claimants.Published = key;
                    claimants.IsPublished = true;
                }
                into.Add(key, WinningClaimantWithAccess(claimants.Nodes).Item.Claim.Value);
            }
        }
        catch (Exception ex) when (HousekeepingFaults.Note(ex, ObserverFaultKind.ConsumerComparison, null, noted))
        {
        }
    }

    /// <summary>
    /// Follows a change of the source, changing the dictionary one key at a time and delivering the notification of each before the next, so that a subscriber finds this query as each notification leaves it
    /// </summary>
    void FollowSourceChange(NotifyCollectionChangedEventArgs e)
    {
        HashSet<TKey>? touched = null;
        using (ObservedLock.Enter(access, this, LockKind.Access))
        {
            if (released)
                return;
            var oldCount = e.OldItems?.Count ?? 0;
            var newCount = e.NewItems?.Count ?? 0;
            if (e.Action is NotifyCollectionChangedAction.Reset || oldCount > 0 && (e.OldStartingIndex < 0 || e.OldStartingIndex + oldCount > occurrences.Count) || e.Action is not NotifyCollectionChangedAction.Move && newCount > 0 && e.NewStartingIndex < 0)
                RebuildWithAccess();
            else if (e.Action is NotifyCollectionChangedAction.Remove && newCount == 0 && e.OldStartingIndex == 0 && oldCount == occurrences.Count)
            {
                ReleaseEntriesWhileMutatingWithAccess();
                dictionary.Clear();
            }
            else if (e.Action is NotifyCollectionChangedAction.Move)
            {
                if (oldCount > 0 && e.NewStartingIndex >= 0 && e.OldStartingIndex != e.NewStartingIndex)
                {
                    occurrences.MoveRange(e.OldStartingIndex, e.NewStartingIndex, oldCount);
                    touched = TakeKeySetWithAccess();
                    for (var i = 0; i < oldCount; ++i)
                        TouchIfSharedWithAccess(occurrences.NodeAt(e.NewStartingIndex + i).Item, touched);
                }
            }
            else
            {
                touched = TakeKeySetWithAccess();
                for (var i = oldCount - 1; i >= 0; --i)
                    RemoveOccurrenceAtWithAccess(e.OldStartingIndex + i, touched);
                for (var i = 0; i < newCount; ++i)
                    AddOccurrenceWithAccess((TElement)e.NewItems![i]!, e.NewStartingIndex + i, touched);
            }
            if (touched is null)
                SetOperationFaultWithAccess();
        }
        if (touched is not null)
            Reconcile(touched);
    }

    /// <summary>
    /// Follows a change of the source in the order the source made it, as it is taken rather than as it is heard, so that a reset reads the source's contents as they stand when it is taken (see <see cref="ObservableQuery.PlaceSourceChange"/>)
    /// </summary>
    void TakeSourceChange(NotifyCollectionChangedEventArgs e, long number)
    {
        if (PlaceSourceChange(source, number, ref heardNumber, ref e))
            FollowSourceChange(e);
    }

    void IObservableQueryDependent.OnDependencyCollectionChanged(ObservableQuerySubscription subscription, NotifyCollectionChangedEventArgs e)
    {
        var number = DeliveringNumber;
        using var notificationDeferral = DeferNotificationsUntilMutationCompletes();
        if (followingSourceChange)
        {
            (pendingSourceChanges ??= new()).Enqueue((e, number));
            return;
        }
        using (ObservedLock.Enter(access, this, LockKind.Access))
            ++takingSource;
        followingSourceChange = true;
        try
        {
            TakeSourceChange(e, number);
            while (pendingSourceChanges is { Count: > 0 } pending)
            {
                var (change, changeNumber) = pending.Dequeue();
                TakeSourceChange(change, changeNumber);
            }
        }
        finally
        {
            followingSourceChange = false;
            EndTakingSource();
        }
    }

    /// <summary>
    /// Ends following a change of the source on this thread; where the query was let go of from within it, as by a getter, it lets go of what it holds, the change's own observations among them, once the outermost following has ended
    /// </summary>
    void EndTakingSource()
    {
        using (ObservedLock.EnterPastInterrupts(access, this, LockKind.Access))
        {
            if (--takingSource != 0 || !releasePending)
                return;
            releasePending = false;
            ExceptionDispatchInfo? thrown = null;
            ReleaseEntriesWithAccess(ref thrown);
            KeepWhileMutating(thrown);
        }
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
    /// Takes the source up, evaluates what it held without holding it, and then takes what was announced meanwhile (see <see cref="ObservableCollectionQuery{TElement}.TakeUp"/>)
    /// </summary>
    protected override void OnInitialization()
    {
        pairSelector = PairSelector(KeySelector, ValueSelector);
        using var building = BuildWithoutHolding();
        Queue<object>? observationsHeard;
        using (ObservedLock.Enter(access, this, LockKind.Access))
        {
            BuildWithAccess(source.TakeUp(this, ref sourceSubscription, out var sourceFault));
            MapClaimedKeysWithAccess(dictionary);
            SetOperationFaultWithAccess();
            InheritOperationFault(sourceFault);
            dictionary.CollectionChanged += DictionaryCollectionChanged;
            ((INotifyDictionaryChanged)dictionary).DictionaryChanged += DictionaryDictionaryChangedBoxed;
            dictionary.DictionaryChanged += DictionaryDictionaryChanged;
            dictionary.PropertyChanging += DictionaryPropertyChanging;
            dictionary.PropertyChanged += DictionaryPropertyChanged;
            observationsHeard = sourceSubscription.Heard?.StopHearingObservations();
        }
        TakeObservationsHeard(observationsHeard, observation => HearClaimChange(observation, ObservableExpression.EvaluationPropertyChangedEventArgs));
        source.HoldToEndTakingUp(sourceSubscription);
    }

    void RebuildWithAccess()
    {
        ReleaseEntriesWhileMutatingWithAccess();
        pendingSourceChanges?.Clear();
        BuildWithAccess(source.BeginRead(sourceSubscription));
        var replacement = new ObservableDictionary<TKey, TValue>(EqualityComparer);
        MapClaimedKeysWithAccess(replacement);
        dictionary.Reset(replacement);
    }

    /// <summary>
    /// Takes the set this query keeps for gathering the keys a change touches, or a new one where it is in use further up the stack, so that a change does not allocate a set of its own
    /// </summary>
    HashSet<TKey> TakeKeySetWithAccess()
    {
        var keySet = spareKeySet ?? new HashSet<TKey>(EqualityComparer);
        spareKeySet = null;
        return keySet;
    }

    /// <summary>
    /// Keeps a set for the next change once it is emptied, unless it grew large, since emptying a set costs as much as its capacity and a large one would tax every change after the one that grew it
    /// </summary>
    void GiveBackKeySetWithAccess(HashSet<TKey> keySet)
    {
        if (keySet.Count > 64)
            return;
        keySet.Clear();
        spareKeySet = keySet;
    }

    /// <summary>
    /// Brings the dictionary into line with the claims on the keys a change touched, one key at a time, delivering the notification of each before the next, and then sets the query's own fault; a key whose claimants all withdrew is let go of here, and where keys are told apart a key still claimed stands on the instance of its winning claimant, so that neither the dictionary nor the claimants keep a key whose claimant has let go of it; the observations of the elements the change removed are disposed of once the change has been announced
    /// </summary>
    void Reconcile(HashSet<TKey> touched)
    {
        foreach (var key in touched)
        {
            using (ObservedLock.Enter(access, this, LockKind.Access))
            {
                if (released)
                    break;
                ReconcileWithAccess(key);
            }
            RaiseNotificationsDeferredSoFar();
        }
        using (ObservedLock.Enter(access, this, LockKind.Access))
        {
            GiveBackKeySetWithAccess(touched);
            if (!released)
                SetOperationFaultWithAccess();
        }
    }

    void ReconcileWithAccess(TKey key)
    {
        var noted = HousekeepingFaults.Noted;
        try
        {
            ref var claimants = ref CollectionsMarshal.GetValueRefOrNullRef(claimantsByKey, key);
            if (Unsafe.IsNullRef(ref claimants))
                dictionary.Remove(key);
            else if (claimants.Nodes.Count == 0)
            {
                claimantsByKey.Remove(key);
                --emptyClaimants;
                dictionary.Remove(key);
            }
            else if (keepsKeysApart)
                StandOnWinnerWithAccess(key, true);
            else
                dictionary[key] = WinningClaimantWithAccess(claimants.Nodes).Item.Claim.Value;
        }
        catch (Exception ex) when (HousekeepingFaults.Note(ex, ObserverFaultKind.ConsumerComparison, null, noted))
        {
        }
    }

    /// <summary>
    /// Lets go of every element as a change of the source empties or rebuilds the query, what letting go throws being kept until the change has been followed to its end
    /// </summary>
    void ReleaseEntriesWhileMutatingWithAccess()
    {
        foreach (var entry in entries.Values)
        {
            entry.Observation.PropertyChanged -= ClaimEvaluationChangedHandler;
            DisposeWhileMutating(entry.Observation);
        }
        ForgetEntriesWithAccess();
    }

    /// <summary>
    /// Lets go of every element; one whose letting go throws does not keep the others from being let go of, and the first exception is kept in the place specified for the caller to throw once it has finished
    /// </summary>
    void ReleaseEntriesWithAccess(ref ExceptionDispatchInfo? thrown)
    {
        foreach (var entry in entries.Values)
        {
            entry.Observation.PropertyChanged -= ClaimEvaluationChangedHandler;
            DisposePastAThrow(entry.Observation, ref thrown);
        }
        ForgetEntriesWithAccess();
    }

    /// <summary>
    /// Forgets every element once each has been let go of
    /// </summary>
    void ForgetEntriesWithAccess()
    {
        entries.Clear();
        occurrences.Clear();
        claimantsByKey.Clear();
        claimedOccurrences = 0;
        emptyClaimants = 0;
        nullKeys = 0;
        evaluationFaults.Clear();
        faultsChanged = true;
    }

    /// <summary>
    /// Withdraws the claim an occurrence of an element made on the element's key, where it made one, a key left with no claimants being kept until the change is reconciled
    /// </summary>
    void RelinquishWithAccess(Entry entry, PrefixWeightedSequenceNode<Entry> node, HashSet<TKey> touched)
    {
        if (entry.Fault is not null)
            return;
        var key = entry.Claim.Key;
        if (key is null)
        {
            --nullKeys;
            return;
        }
        --claimedOccurrences;
        var noted = HousekeepingFaults.Noted;
        try
        {
            ref var claimants = ref CollectionsMarshal.GetValueRefOrNullRef(claimantsByKey, key);
            if (!Unsafe.IsNullRef(ref claimants))
            {
                claimants.Nodes.Remove(node);
                if (claimants.Nodes.Count == 0)
                    ++emptyClaimants;
            }
            touched.Add(key);
        }
        catch (Exception ex) when (HousekeepingFaults.Note(ex, ObserverFaultKind.ConsumerComparison, null, noted))
        {
        }
    }

    void RemoveOccurrenceAtWithAccess(int index, HashSet<TKey> touched)
    {
        var node = occurrences.RemoveAt(index);
        var entry = node.Item;
        RelinquishWithAccess(entry, node, touched);
        entry.Nodes.Remove(node);
        if (entry.Nodes.Count > 0)
            return;
        entries.Remove(entry.Element, entry);
        entry.Observation.PropertyChanged -= ClaimEvaluationChangedHandler;
        if (entry.Fault is not null)
        {
            evaluationFaults.RemoveOccurrence(entry);
            faultsChanged = true;
        }
        DisposeWhileMutating(entry.Observation);
    }

    /// <summary>
    /// Sets the query's own fault from the faults of the evaluations and from the null and repeated keys claimed, where any of these has changed since it was last set
    /// </summary>
    void SetOperationFaultWithAccess()
    {
        var duplicateClaims = claimedOccurrences - (claimantsByKey.Count - emptyClaimants);
        if (!faultsChanged && nullKeys == reportedNullKeys && duplicateClaims == reportedDuplicateClaims)
            return;
        faultsChanged = false;
        reportedNullKeys = nullKeys;
        reportedDuplicateClaims = duplicateClaims;
        var faultList = new FaultList();
        for (var i = 0; i < nullKeys; ++i)
            faultList.Add(ExceptionHelper.KeyNull);
        for (var i = 0; i < duplicateClaims; ++i)
            faultList.Add(ExceptionHelper.SameKeyAlreadyAdded);
        if (evaluationFaults.Fault is { } evaluationFault)
            faultList.Add(evaluationFault);
        OperationFault = faultList.Fault;
    }

    /// <summary>
    /// Stands a key's claimants, and its entry in the dictionary where it has one, on the instance of the key its winning claimant holds, setting the entry's value to the winner's where specified or where the entry stands on another instance
    /// </summary>
    void StandOnWinnerWithAccess(TKey key, bool setsValue)
    {
        ref var claimants = ref CollectionsMarshal.GetValueRefOrNullRef(claimantsByKey, key);
        var claim = WinningClaimantWithAccess(claimants.Nodes).Item.Claim;
        var winnerKey = claim.Key!;
        if (!DirectRemake.IsSameInstance(claimants.Stored, winnerKey))
        {
            claimantsByKey.Remove(key, out var moved);
            moved.Stored = winnerKey;
            claimantsByKey.Add(winnerKey, moved);
            claimants = ref CollectionsMarshal.GetValueRefOrNullRef(claimantsByKey, winnerKey);
        }
        var published = claimants.Published;
        var wasPublished = claimants.IsPublished;
        claimants.Published = winnerKey;
        claimants.IsPublished = true;
        if (wasPublished && !DirectRemake.IsSameInstance(published, winnerKey))
            dictionary.ReplaceRange([published], [new KeyValuePair<TKey, TValue>(winnerKey, claim.Value)]);
        else if (setsValue || !wasPublished)
            dictionary[winnerKey] = claim.Value;
    }

    /// <summary>
    /// Has a key more than one occurrence claims reconciled, since the occurrence claiming it which moved can win it or no longer win it
    /// </summary>
    void TouchIfSharedWithAccess(Entry entry, HashSet<TKey> touched)
    {
        if (entry.Fault is not null || entry.Claim.Key is not { } key)
            return;
        var noted = HousekeepingFaults.Noted;
        try
        {
            if (claimantsByKey.TryGetValue(key, out var claimants) && claimants.Nodes.Count > 1)
                touched.Add(key);
        }
        catch (Exception ex) when (HousekeepingFaults.Note(ex, ObserverFaultKind.ConsumerComparison, null, noted))
        {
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
            if (sourceSubscription is not null)
                source.UnsubscribeDependent(sourceSubscription);
            if (takingSource > 0)
                releasePending = true;
            else
                ReleaseEntriesWithAccess(ref thrown);
        }
        dictionary.CollectionChanged -= DictionaryCollectionChanged;
        ((INotifyDictionaryChanged)dictionary).DictionaryChanged -= DictionaryDictionaryChangedBoxed;
        dictionary.DictionaryChanged -= DictionaryDictionaryChanged;
        dictionary.PropertyChanging -= DictionaryPropertyChanging;
        dictionary.PropertyChanged -= DictionaryPropertyChanged;
        RemovedFromCache();
        thrown?.Throw();
    }

    public override string ToString() =>
        $"conversion of {source} to a dictionary mapping keys using {KeySelector} and values using {ValueSelector}";

    bool TryGetEntryWithAccess(TElement element, [NotNullWhen(true)] out Entry? entry)
    {
        var noted = HousekeepingFaults.Noted;
        try
        {
            return entries.TryGetValue(element, out entry);
        }
        catch (Exception ex) when (HousekeepingFaults.Note(ex, ObserverFaultKind.ConsumerComparison, null, noted))
        {
            throw;
        }
    }

    public override bool TryGetValue(TKey key, out TValue value)
    {
        using (ObservedLock.Enter(access, this, LockKind.Access))
            return dictionary.TryGetValue(key, out value);
    }

    /// <summary>
    /// Finds which of the occurrences claiming a key stands earliest in the source, which is the one whose value the key maps to
    /// </summary>
    PrefixWeightedSequenceNode<Entry> WinningClaimantWithAccess(NodeSet<Entry> claimants)
    {
        var winner = claimants[0];
        if (claimants.Count > 1)
        {
            var winningIndex = occurrences.IndexOf(winner);
            for (int i = 1, ii = claimants.Count; i < ii; ++i)
            {
                var index = occurrences.IndexOf(claimants[i]);
                if (index < winningIndex)
                {
                    winner = claimants[i];
                    winningIndex = index;
                }
            }
        }
        return winner;
    }
}
