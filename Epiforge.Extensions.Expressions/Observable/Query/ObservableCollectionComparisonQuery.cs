namespace Epiforge.Extensions.Expressions.Observable.Query;

/// <summary>
/// Continuously finds the greatest or least value in a collection according to a comparer
/// </summary>
/// <remarks>
/// The distinct values are kept in a set ordered by the comparer, each with the number of times it occurs, so that when the value held leaves the next one is read from the set rather than found by comparing every element again. An eviction costs a logarithmic number of comparisons where it had cost one for each element, at the price of the same logarithmic number for every other change, which had cost none, and for every element when the query is built.
/// The set merges values the comparer cannot tell apart even when they are not equal, as two elements with one key are when the values are elements paired with keys. An entry therefore reports one of them and keeps the others, and promotes one of the others when the one it reports leaves, so that the query never reports a value the collection no longer holds.
/// Where a value of the result type could be disposed of, equal values which are other instances are kept apart as well, and when the instance an entry reports leaves while equal ones stay, one of those is reported instead, so that the query never reports an instance the collection no longer holds, which may have been disposed of as it left. A tuple a part of which could be disposed of is kept apart in the same way, by the instances of those parts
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

    sealed class OccurrencesComparer(IComparer<TResult> comparer) :
        IComparer<Occurrences>
    {
        public int Compare(Occurrences? x, Occurrences? y) =>
            comparer.Compare(x!.Value, y!.Value);
    }

#if IS_NET_9_0_OR_GREATER
    readonly Lock access = new();
#else
    readonly object access = new();
#endif
    /// <summary>
    /// The number of the last change of contents of the source this query has taken, which is that of the contents it read whole where it last read them whole, so that a change it has read already is not taken again as it is announced
    /// </summary>
    long heardNumber;
    ObservableQuerySubscription? observableCollectionQuerySubscription;
    SortedSet<Occurrences>? occurrences;
    readonly Occurrences probe = new(default!);
    static readonly bool keepsInstancesApart = OwedInterrupts.Once(static () => DirectRemake.KeepsApart<TResult>());

    internal readonly IComparer<TResult> Comparer = comparer;
    internal readonly int SoughtComparison = soughtComparison;

    void AddWithAccess(SortedSet<Occurrences> set, TResult value)
    {
        var noted = HousekeepingFaults.Noted;
        try
        {
            probe.Value = value;
            if (set.TryGetValue(probe, out var found))
            {
                if (EqualityComparer<TResult>.Default.Equals(found.Value, value))
                    found.CountEqual(value);
                else
                    found.CountIndistinguishable(value);
            }
            else
                set.Add(keepsInstancesApart ? new ApartOccurrences(value) : new Occurrences(value));
            probe.Value = default!;
        }
        catch (Exception ex) when (HousekeepingFaults.Note(ex, ObserverFaultKind.ConsumerComparison, null, noted))
        {
        }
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
            if (observableCollectionQuery.OperationFault is { } queryFault)
            {
                occurrences = null;
                Evaluation = (queryFault, default!);
                return;
            }
            var set = new SortedSet<Occurrences>(new OccurrencesComparer(Comparer));
            var held = observableCollectionQuery.BeginRead(observableCollectionQuerySubscription);
            heardNumber = held.Number;
            foreach (var value in held)
                AddWithAccess(set, value);
            occurrences = set;
            ReportExtremeWithAccess(set);
        }
    }

    void IObservableQueryDependent.OnDependencyCollectionChanged(ObservableQuerySubscription subscription, NotifyCollectionChangedEventArgs e)
    {
        using var notificationDeferral = DeferNotificationsUntilMutationCompletes();
        if (!PlaceSourceChange(observableCollectionQuery, DeliveringNumber, ref heardNumber, ref e) || e.Action is NotifyCollectionChangedAction.Move)
            return;
        using (ObservedLock.Enter(access, this, LockKind.Access))
        {
            if (observableCollectionQuery.OperationFault is not null)
                return;
            if (e.Action is NotifyCollectionChangedAction.Reset || occurrences is not { } set)
            {
                Evaluate();
                return;
            }
            if (e.OldItems is { } oldItems)
                for (int i = 0, ii = oldItems.Count; i < ii; ++i)
                    RemoveWithAccess(set, (TResult)oldItems[i]!);
            if (e.NewItems is { } newItems)
                for (int i = 0, ii = newItems.Count; i < ii; ++i)
                    AddWithAccess(set, (TResult)newItems[i]!);
            ReportExtremeWithAccess(set);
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

    void RemoveWithAccess(SortedSet<Occurrences> set, TResult value)
    {
        var noted = HousekeepingFaults.Noted;
        try
        {
            probe.Value = value;
            if (set.TryGetValue(probe, out var found))
            {
                if (!EqualityComparer<TResult>.Default.Equals(found.Value, value))
                    found.UncountIndistinguishable(value);
                else if (found.UncountEqual(value) && !found.TryPromote())
                    set.Remove(found);
            }
            probe.Value = default!;
        }
        catch (Exception ex) when (HousekeepingFaults.Note(ex, ObserverFaultKind.ConsumerComparison, null, noted))
        {
        }
    }

    void ReportExtremeWithAccess(SortedSet<Occurrences> set)
    {
        var noted = HousekeepingFaults.Noted;
        try
        {
            Evaluation = set.Count == 0 ? (OwnFault(ExceptionHelper.SequenceContainsNoElements), default!) : (null, (SoughtComparison > 0 ? set.Max : set.Min)!.Value);
        }
        catch (Exception ex) when (HousekeepingFaults.Note(ex, ObserverFaultKind.ConsumerComparison, null, noted))
        {
        }
    }

    public override string ToString() =>
        $"{(SoughtComparison > 0 ? "max" : "min")} of {observableCollectionQuery}";
}
