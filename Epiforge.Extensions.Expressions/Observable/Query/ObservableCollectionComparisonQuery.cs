namespace Epiforge.Extensions.Expressions.Observable.Query;

/// <summary>
/// Continuously finds the greatest or least value in a collection according to a comparer
/// </summary>
/// <remarks>
/// The distinct values are kept in a set ordered by the comparer, each with the number of times it occurs, so that when the value held leaves the next one is read from the set rather than found by comparing every element again. An eviction costs a logarithmic number of comparisons where it had cost one for each element, at the price of the same logarithmic number for every other change, which had cost none, and for every element when the query is built.
/// The set merges values the comparer cannot tell apart even when they are not equal, as two elements with one key are when the values are elements paired with keys. An entry therefore reports one of them and keeps the others, and promotes one of the others when the one it reports leaves, so that the query never reports a value the collection no longer holds.
/// Where a value of the result type could be disposed of, equal values which are other instances are kept apart as well, and when the instance an entry reports leaves while equal ones stay, one of those is reported instead, so that the query never reports an instance the collection no longer holds, which may have been disposed of as it left. A tuple a part of which could be disposed of is kept apart in the same way, by the instances of those parts.
/// A value whose comparison or equality throws as it is taken is kept out of the set, and the query faults with it until it leaves or the source is read whole again, since nothing tells of a value which has come to compare without throwing; as another leaves or is moved while the query faults, the source is read whole again, since that may be what a value kept out could not be compared with; where one throws as it leaves, what it threw is reported and the source is read whole again, which needs nothing of the value
/// Null values, and values paired with null keys, are kept in one entry at the end of the set away from the one sought and are never given to the comparer, so that they are passed over, as LINQ passes over them, while the collection holds any other; where every key is null, the first of the values is the one shown
/// </remarks>
sealed class ObservableCollectionComparisonQuery<TResult>(CollectionObserver collectionObserver, ObservableCollectionQuery<TResult> observableCollectionQuery, int soughtComparison, IComparer<TResult> comparer) :
    ObservableScalarQuery<TResult>(collectionObserver),
    IObservableQueryDependent
{
    /// <summary>
    /// A value the comparer distinguishes, the number of times it occurs, and the occurrences of any other values the comparer cannot tell from it
    /// </summary>
    class Occurrences(TResult value)
    {
        public int Count = 1;
        public NullableKeyDictionary<TResult, int>? Indistinguishable;
        public TResult Value = value;

        /// <summary>
        /// Counts an occurrence of a value equal to the one reported
        /// </summary>
        public virtual void CountEqual(TResult value) =>
            ++Count;

        /// <summary>
        /// Counts an occurrence of a value the comparer cannot tell from the one reported which is not equal to it
        /// </summary>
        public virtual void CountIndistinguishable(TResult value)
        {
            var indistinguishable = Indistinguishable ??= [];
            indistinguishable[value] = indistinguishable.TryGetValue(value, out var count) ? count + 1 : 1;
        }

        /// <summary>
        /// Reports one of the values the comparer cannot tell from the one reported in its place, with its occurrences, where there are any
        /// </summary>
        /// <returns><c>true</c> if one was promoted; otherwise, <c>false</c></returns>
        public virtual bool TryPromote()
        {
            if (Indistinguishable is not { Count: > 0 } promotable)
                return false;
            foreach (var (promoted, promotedCount) in promotable)
            {
                Value = promoted;
                Count = promotedCount;
                break;
            }
            promotable.Remove(Value);
            return true;
        }

        /// <summary>
        /// Forgets an occurrence of a value equal to the one reported
        /// </summary>
        /// <returns><c>true</c> if no occurrence is left; otherwise, <c>false</c></returns>
        public virtual bool UncountEqual(TResult value) =>
            --Count == 0;

        /// <summary>
        /// Forgets an occurrence of a value the comparer cannot tell from the one reported which is not equal to it
        /// </summary>
        public virtual void UncountIndistinguishable(TResult value)
        {
            if (Indistinguishable is not { } others || !others.TryGetValue(value, out var remaining))
                return;
            if (remaining == 1)
                others.Remove(value);
            else
                others[value] = remaining - 1;
        }
    }

    /// <summary>
    /// The occurrences of a value which could be disposed of, keeping apart the occurrences of equal values which are other instances and those of each value the comparer cannot tell from it, and keeping each of those by the instance it reports, so that when the instance reported leaves while equal ones stay one of those is reported, and kept by, instead
    /// </summary>
    sealed class ApartOccurrences(TResult value) :
        Occurrences(value)
    {
        public NullableKeyDictionary<TResult, ApartOccurrences>? Apart;
        public List<TResult>? Others;

        public override void CountEqual(TResult value)
        {
            ++Count;
            if (!DirectRemake.IsSameInstance(Value, value))
                (Others ??= []).Add(value);
        }

        public override void CountIndistinguishable(TResult value)
        {
            var apart = Apart ??= [];
            if (apart.TryGetValue(value, out var equal))
                equal.CountEqual(value);
            else
                apart.Add(value, new ApartOccurrences(value));
        }

        public override bool TryPromote()
        {
            if (Apart is not { Count: > 0 } promotable)
                return false;
            foreach (var (_, promoted) in promotable)
            {
                Value = promoted.Value;
                Count = promoted.Count;
                Others = promoted.Others;
                break;
            }
            promotable.Remove(Value);
            return true;
        }

        public override bool UncountEqual(TResult value)
        {
            if (--Count == 0)
            {
                Others = null;
                return true;
            }
            if (Others is not { } others)
                return false;
            if (!DirectRemake.IsSameInstance(Value, value))
            {
                for (var i = others.Count - 1; i >= 0; --i)
                    if (DirectRemake.IsSameInstance(others[i], value))
                    {
                        others.RemoveAt(i);
                        break;
                    }
            }
            else if (Count == others.Count)
            {
                var reported = others[^1];
                Value = reported;
                for (var i = others.Count - 1; i >= 0; --i)
                    if (DirectRemake.IsSameInstance(others[i], reported))
                        others.RemoveAt(i);
            }
            if (others.Count == 0)
                Others = null;
            return false;
        }

        public override void UncountIndistinguishable(TResult value)
        {
            if (Apart is not { } apart || !apart.TryGetValue(value, out var remaining))
                return;
            var reported = remaining.Value;
            if (remaining.UncountEqual(value))
                apart.Remove(value);
            else if (!DirectRemake.IsSameInstance(reported, remaining.Value))
            {
                apart.Remove(value);
                apart.Add(remaining.Value, remaining);
            }
        }
    }

    /// <summary>
    /// Compares what the set keeps by its values, keeping what the consumer's comparison throws rather than throwing it through the set, which balances itself on the way to where a value belongs and would be left in pieces; from then until what was thrown is taken it yields one answer, so that the set ends what it is doing with nothing added or removed; null values are placed after every other where the least is sought and before every other where the greatest is, and never given to the consumer's comparison
    /// </summary>
    sealed class OccurrencesComparer(IComparer<TResult> comparer, int soughtComparison) :
        IComparer<Occurrences>
    {
        Exception? thrown;

        /// <summary>
        /// Gets or sets what comparing yields once it has thrown: that the values are alike, which ends a search or an addition, or that they are not, which ends a removal having found nothing
        /// </summary>
        internal int OnceThrown { get; set; }

        public int Compare(Occurrences? x, Occurrences? y)
        {
            if (thrown is not null)
                return OnceThrown;
            if (default(TResult) is null)
            {
                if (x!.Value is null)
                    return y!.Value is null ? 0 : -soughtComparison;
                if (y!.Value is null)
                    return soughtComparison;
            }
            try
            {
                return comparer.Compare(x!.Value, y!.Value);
            }
            catch (Exception ex)
            {
                thrown = ex;
                return OnceThrown;
            }
        }

        /// <summary>
        /// Takes what the consumer's comparison threw, throwing it where it is an interrupt of the thread rather than a fault
        /// </summary>
        internal Exception? TakeThrown()
        {
            if (thrown is not { } taken)
                return null;
            thrown = null;
            if (!OwedInterrupts.IsFault(taken))
                ExceptionDispatchInfo.Throw(taken);
            return taken;
        }
    }

#if IS_NET_9_0_OR_GREATER
    readonly Lock access = new();
#else
    readonly object access = new();
#endif
    /// <summary>
    /// The faults of the occurrences whose comparison or equality threw as they were taken, made with the first
    /// </summary>
    List<EvaluationFaultException>? faults;
    /// <summary>
    /// The number of the last change of contents of the source this query has taken, which is that of the contents it read whole where it last read them whole, so that a change it has read already is not taken again as it is announced
    /// </summary>
    long heardNumber;
    ObservableQuerySubscription? observableCollectionQuerySubscription;
    SortedSet<Occurrences>? occurrences;
    readonly OccurrencesComparer occurrencesComparer = new(comparer, soughtComparison);
    readonly Occurrences probe = new(default!);
    static readonly bool keepsInstancesApart = OwedInterrupts.Once(static () => DirectRemake.KeepsApart<TResult>());

    internal readonly IComparer<TResult> Comparer = comparer;
    internal readonly int SoughtComparison = soughtComparison;

    /// <summary>
    /// Counts an occurrence of a value, or keeps its fault where its comparison or equality throws, which leaves the set as it was
    /// </summary>
    void AddWithAccess(SortedSet<Occurrences> set, TResult value, int index)
    {
        Exception? thrown;
        probe.Value = value;
        occurrencesComparer.OnceThrown = 0;
        try
        {
            var isFound = set.TryGetValue(probe, out var found);
            thrown = occurrencesComparer.TakeThrown();
            if (thrown is null)
            {
                if (!isFound)
                {
                    set.Add(keepsInstancesApart ? new ApartOccurrences(value) : new Occurrences(value));
                    thrown = occurrencesComparer.TakeThrown();
                }
                else if (EqualityComparer<TResult>.Default.Equals(found!.Value, value))
                    found.CountEqual(value);
                else
                    found.CountIndistinguishable(value);
            }
        }
        catch (Exception ex) when (OwedInterrupts.IsFault(ex))
        {
            thrown = ex;
        }
        finally
        {
            probe.Value = default!;
        }
        if (thrown is not null)
            (faults ??= []).Add(FaultOf(value, thrown, index));
    }

    protected override bool Dispose(bool disposing)
    {
        if (disposing)
        {
            var removedFromCache = observableCollectionQuery.QueryDisposed(this);
            if (removedFromCache)
            {
                observableCollectionQuery.UnsubscribeDependent(observableCollectionQuerySubscription);
                RemovedFromCache();
            }
            return removedFromCache;
        }
        return true;
    }

    void Evaluate()
    {
        using var notificationDeferral = DeferNotificationsUntilMutationCompletes();
        heardNumber = observableCollectionQuery.ContentsNumber;
        using (ObservedLock.Enter(access, this, LockKind.Access))
        {
            faults?.Clear();
            if (observableCollectionQuery.OperationFault is { } queryFault)
            {
                occurrences = null;
                Evaluation = (queryFault, default!);
                return;
            }
            var set = new SortedSet<Occurrences>(occurrencesComparer);
            var held = observableCollectionQuery.BeginRead(observableCollectionQuerySubscription);
            heardNumber = held.Number;
            var index = 0;
            foreach (var value in held)
                AddWithAccess(set, value, index++);
            occurrences = set;
            ReportExtremeWithAccess(set, true);
        }
    }

    void IObservableQueryDependent.OnDependencyCollectionChanged(ObservableQuerySubscription subscription, NotifyCollectionChangedEventArgs e)
    {
        using var notificationDeferral = DeferNotificationsUntilMutationCompletes();
        if (!PlaceSourceChange(observableCollectionQuery, DeliveringNumber, ref heardNumber, ref e))
            return;
        using (ObservedLock.Enter(access, this, LockKind.Access))
        {
            if (observableCollectionQuery.OperationFault is not null)
                return;
            if (e.Action is NotifyCollectionChangedAction.Move && faults is not { Count: > 0 })
            {
                if (Comparer is IKeyedComparer<TResult> keyedComparer && occurrences is { Count: > 0 } moved && keyedComparer.IsWithoutKey(SoughtWithAccess(moved)))
                    ReportExtremeWithAccess(moved, false);
                return;
            }
            if (e.Action is NotifyCollectionChangedAction.Move or NotifyCollectionChangedAction.Reset || occurrences is not { } set)
            {
                Evaluate();
                return;
            }
            if (e.OldItems is { } oldItems)
                for (int i = 0, ii = oldItems.Count; i < ii; ++i)
                    if (!RemoveWithAccess(set, (TResult)oldItems[i]!))
                    {
                        Evaluate();
                        return;
                    }
            if (e.NewItems is { } newItems)
                for (int i = 0, ii = newItems.Count; i < ii; ++i)
                    AddWithAccess(set, (TResult)newItems[i]!, e.NewStartingIndex + i);
            ReportExtremeWithAccess(set, false);
        }
    }

    void IObservableQueryDependent.OnDependencyPropertyChanged(ObservableQuerySubscription subscription, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ObservableCollectionQuery<>.OperationFault))
        {
            using var changeHold = HoldOwnChanges();
            Evaluate();
        }
    }

    protected override void OnInitialization()
    {
        using var changeHold = HoldChangesOf(observableCollectionQuery);
        observableCollectionQuerySubscription = observableCollectionQuery.SubscribeDependent(this, true);
        Evaluate();
        observableCollectionQuery.EndTakingUp(observableCollectionQuerySubscription);
    }

    /// <summary>
    /// Makes the fault of a value, naming the element it was made of, sought about the index the value was read or announced at where that is known
    /// </summary>
    EvaluationFaultException FaultOf(TResult value, Exception thrown, int? index) =>
        new(observableCollectionQuery.ElementBehind(value, index), thrown, value!);

    /// <summary>
    /// Lets go of the fault of an occurrence, found by the instance or by what a structure holds, so that no code of the value's runs
    /// </summary>
    bool TryForgetFaultWithAccess(TResult value)
    {
        if (faults is not { Count: > 0 } standing)
            return false;
        var occurrence = (object?)value;
        for (var i = 0; i < standing.Count; ++i)
            if (RuntimeHelpers.Equals(standing[i].Occurrence, occurrence))
            {
                standing.RemoveAt(i);
                return true;
            }
        return false;
    }

    /// <summary>
    /// Forgets an occurrence of a value
    /// </summary>
    /// <returns><c>true</c> if the occurrence was forgotten; otherwise, <c>false</c>, where the value's comparison or equality threw, which is reported, or others are faulted, which it may be that they could not be compared with, so that the source is to be read whole again</returns>
    bool RemoveWithAccess(SortedSet<Occurrences> set, TResult value)
    {
        if (TryForgetFaultWithAccess(value))
            return true;
        if (faults is { Count: > 0 })
            return false;
        var noted = HousekeepingFaults.Noted;
        Exception? thrown;
        probe.Value = value;
        occurrencesComparer.OnceThrown = 0;
        try
        {
            var isFound = set.TryGetValue(probe, out var found);
            thrown = occurrencesComparer.TakeThrown();
            if (thrown is null)
            {
                if (!isFound)
                    return true;
                if (!EqualityComparer<TResult>.Default.Equals(found!.Value, value))
                    found.UncountIndistinguishable(value);
                else if (found.UncountEqual(value) && !found.TryPromote())
                {
                    occurrencesComparer.OnceThrown = 1;
                    set.Remove(found);
                    thrown = occurrencesComparer.TakeThrown();
                }
            }
        }
        catch (Exception ex) when (OwedInterrupts.IsFault(ex))
        {
            thrown = ex;
        }
        finally
        {
            probe.Value = default!;
        }
        if (thrown is null)
            return true;
        HousekeepingFaults.Note(thrown, ObserverFaultKind.ConsumerComparison, null, noted);
        Report(thrown, ObserverFaultKind.LibraryDefect);
        return false;
    }

    /// <summary>
    /// Shows the faults of the occurrences whose comparison threw, or else the value sought, or the fault of that value where its own equality throws; where that of the value shown before does, which may have left, the one sought is taken to differ from it; a value whose own equality throws may be one which left while an equal one stayed, so the source is read whole again before it is faulted, unless it just was
    /// </summary>
    void ReportExtremeWithAccess(SortedSet<Occurrences> set, bool isJustRead)
    {
        if (faults is { Count: > 0 } standing)
        {
            var faultList = new FaultList();
            faultList.AddRange(standing);
            if (!FaultList.DescribeTheSame(Evaluation.Fault, faultList.Fault))
                Evaluation = (faultList.Fault, default!);
            return;
        }
        if (set.Count == 0)
        {
            Evaluation = (OwnFault(ExceptionHelper.SequenceContainsNoElements), default!);
            return;
        }
        var sought = SoughtWithAccess(set);
        if (IsWithoutKey(sought))
        {
            List<TResult> first = [];
            if (observableCollectionQuery.TryReadRange(0, 1, first) && IsWithoutKey(first[0]))
                sought = first[0];
        }
        try
        {
            Evaluation = (null, sought);
        }
        catch (Exception ex) when (OwedInterrupts.IsFault(ex))
        {
            if (IsEqualityThrowing(sought))
            {
                if (!isJustRead)
                {
                    Evaluate();
                    return;
                }
                Evaluation = (FaultOf(sought, ex, null), default!);
                return;
            }
            Evaluation = (ex, default!);
            Evaluation = (null, sought);
        }
    }

    /// <summary>
    /// Yields the value at the end of the set which is sought
    /// </summary>
    TResult SoughtWithAccess(SortedSet<Occurrences> set) =>
        (SoughtComparison > 0 ? set.Max : set.Min)!.Value;

    /// <summary>
    /// Yields whether a value is one its comparer passes over for want of a key, which the value sought is only where every one is
    /// </summary>
    bool IsWithoutKey(TResult value) =>
        Comparer is IKeyedComparer<TResult> keyedComparer && keyedComparer.IsWithoutKey(value);

    /// <summary>
    /// Yields whether a value's own equality throws, asking it whether it equals itself
    /// </summary>
    static bool IsEqualityThrowing(TResult value)
    {
        try
        {
            _ = EqualityComparer<TResult>.Default.Equals(value, value);
            return false;
        }
        catch (Exception ex) when (OwedInterrupts.IsFault(ex))
        {
            return true;
        }
    }

    public override string ToString() =>
        $"{(SoughtComparison > 0 ? "max" : "min")} of {observableCollectionQuery}";
}
