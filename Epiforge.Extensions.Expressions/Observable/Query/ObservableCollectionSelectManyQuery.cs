namespace Epiforge.Extensions.Expressions.Observable.Query;

sealed class ObservableCollectionSelectManyQuery<TElement, TResult>(CollectionObserver collectionObserver, ObservableCollectionQuery<TElement> source, Expression<Func<TElement, IEnumerable<TResult>>> selector) :
    ObservableCollectionQuery<TResult>(collectionObserver),
    IObservableQueryDependent
{
    /// <summary>
    /// Tells whether two elements are the very same one, or equal values where they are not references
    /// </summary>
    static readonly IEqualityComparer<TResult> sameElement = typeof(TResult).IsValueType ? EqualityComparer<TResult>.Default : (IEqualityComparer<TResult>)(object)ReferenceEqualityComparer.Instance;

    readonly object access = new();
    /// <summary>
    /// What this query was told each sequence which announces its changes holds, and how far into those changes that is
    /// </summary>
    /// <summary>
    /// What is kept of each sequence which announces its changes, whether a change was not made to it since the sequence could not be read again, so that the sequence is to be read for the next, and whether no change has been made to it since the sequence was read, so that the next may be one it holds already
    /// </summary>
    Dictionary<IEnumerable<TResult>, (List<TResult> Elements, TakenUpSequence TakenUp, bool IsBehind, bool IsAsRead)>? copies;
    /// <summary>
    /// How many changes this query has begun to take, by which one is told to have been taken while the sequence announcing another was being read
    /// </summary>
    long changesTaken;
    int count;
    /// <summary>
    /// Where each enumerable a projection yielded sits, made with the first of them, since a query built over a source with nothing in it often never has one
    /// </summary>
    Dictionary<IEnumerable<TResult>, NodeSet<IEnumerable<TResult>?>>? enumerableNodes;
    List<TResult>? enumerationSnapshot;
    readonly PrefixWeightedSequence<IEnumerable<TResult>?> positions = new();
    [SuppressMessage("Usage", "CA2213: Disposable fields should be disposed")]
    IObservableCollectionQuery<IEnumerable<TResult>>? select;
    ObservableQuerySubscription? selectSubscription;
    internal readonly Expression<Func<TElement, IEnumerable<TResult>>> Selector = selector;

    public override TResult this[int index]
    {
        get
        {
            IEnumerable<TResult> enumerable;
            int offset;
            using (ObservedLock.Enter(access, this, LockKind.Access))
            {
                if (index < 0 || index >= count)
                    throw new IndexOutOfRangeException();
                if (enumerationSnapshot is { } snapshot)
                    return snapshot[index];
                if (positions.NodeAtWeight(index) is not { } node || node.Item is not { } spanningEnumerable)
                    throw new IndexOutOfRangeException();
                offset = index - positions.PrefixWeightBefore(node);
                if (copies is not null && copies.TryGetValue(spanningEnumerable, out var copy))
                    return copy.Elements[offset];
                enumerable = spanningEnumerable;
            }
            return enumerable.ElementAt(offset);
        }
    }

    private protected override int CurrentCount =>
        count;

    internal override bool HasIndexerPenalty =>
        true;

    void CollectionChangedNotifierCollectionChangedWithinCall(object? sender, NotifyCollectionChangedEventArgs e)
    {
        try
        {
            TakeInnerChange(sender, e);
        }
        catch (Exception ex) when (CutHearing(selectSubscription, ex))
        {
            ((ScopedObservableCollectionQuery<IEnumerable<TResult>>)select!).query.OweWhole(selectSubscription!, ex);
        }
    }

    void CollectionChangedNotifierCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        using var call = OwedInterrupts.ThrowFree(this, "a change of its source");
        CollectionChangedNotifierCollectionChangedWithinCall(sender, e);
        call.Done();
    }

    void TakeInnerChange(object? sender, NotifyCollectionChangedEventArgs e)
    {
        using var notificationDeferral = DeferNotificationsUntilMutationCompletes();
        if (sender is not IEnumerable<TResult> enumerable)
            return;
        ExceptionDispatchInfo? thrown = null;
        if (enumerable is not IObservableQueryHandle)
            try
            {
                e = ChangeDescription.Read<TResult>(e);
            }
            catch (Exception ex)
            {
                thrown = ExceptionDispatchInfo.Capture(ex);
                e = new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Reset);
            }
        FollowInnerChange(enumerable, e, ref thrown);
        thrown?.Throw();
    }

    /// <summary>
    /// Takes a change a sequence announced, which is answered with a reset where it does not say precisely what changed, or where taking it throws, what that is being kept in the place specified
    /// </summary>
    void FollowInnerChange(IEnumerable<TResult> enumerable, NotifyCollectionChangedEventArgs e, ref ExceptionDispatchInfo? thrown)
    {
        using (ObservedLock.Enter(access, this, LockKind.Access))
        {
            if (enumerableNodes is null || !enumerableNodes.TryGetValue(enumerable, out var nodes) || copies is null || !copies.TryGetValue(enumerable, out var copy) || !copy.TakenUp.Place(ref e))
                return;
            var taken = ++changesTaken;
            if (copy.IsBehind || e.Action is not NotifyCollectionChangedAction.Reset && !ChangeDescription.IsPrecise(e, copy.Elements.Count))
                e = new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Reset);
            if (copy.IsAsRead && !copy.TakenUp.IsOfQuery && e.Action is not NotifyCollectionChangedAction.Reset)
            {
                copy.IsAsRead = false;
                copies[enumerable] = copy;
                var isHeld = IsHeldAlready(copy.Elements, enumerable, e);
                if (changesTaken != taken)
                {
                    FollowInnerChange(enumerable, new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Reset), ref thrown);
                    return;
                }
                if (isHeld)
                {
                    copy.IsAsRead = true;
                    copies[enumerable] = copy;
                    return;
                }
            }
            enumerationSnapshot = null;
            try
            {
                copy.Elements = FollowInnerChange(copy.Elements, ref copy.TakenUp, e, enumerable);
            }
            catch (Exception ex)
            {
                Keep(ref thrown, ex);
                e = new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Reset);
                try
                {
                    copy.Elements = copy.TakenUp.Read(enumerable);
                }
                catch
                {
                    copy.IsBehind = true;
                    copies[enumerable] = copy;
                    throw;
                }
            }
            copy.IsBehind = false;
            copy.IsAsRead = e.Action is NotifyCollectionChangedAction.Reset;
            copies[enumerable] = copy;
            var newWeight = copy.Elements.Count;
            if (e.Action is NotifyCollectionChangedAction.Reset || nodes.Count > 1)
            {
                for (int i = 0, ii = nodes.Count; i < ii; ++i)
                    positions.SetWeight(nodes[i], newWeight);
                count = positions.TotalWeight;
                OnCollectionChanged(e.Action is NotifyCollectionChangedAction.Reset ? e : new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Reset));
                return;
            }
            TranslateInnerChangeWithAccess(nodes[0], newWeight, e);
            count = positions.TotalWeight;
        }
    }

    /// <summary>
    /// Gets what this query has been told the specified sequence holds, which is its copy of it where the sequence announces its changes
    /// </summary>
    IEnumerable<TResult> ContentsWithAccess(IEnumerable<TResult> enumerable) =>
        copies is not null && copies.TryGetValue(enumerable, out var copy) ? copy.Elements : enumerable;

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

    /// <summary>
    /// Applies an announced change to a copy of the sequence which announced it, reading the sequence again only when the change cannot be applied to the copy
    /// </summary>
    static List<TResult> FollowInnerChange(List<TResult> copy, ref TakenUpSequence takenUp, NotifyCollectionChangedEventArgs e, IEnumerable<TResult> enumerable)
    {
        switch (e.Action)
        {
            case NotifyCollectionChangedAction.Add when e.NewItems is { } newItems && e.NewStartingIndex >= 0 && e.NewStartingIndex <= copy.Count:
                ListEdits.InsertAll(copy, e.NewStartingIndex, newItems);
                return copy;
            case NotifyCollectionChangedAction.Remove when e.OldItems is { } oldItems && e.OldStartingIndex >= 0 && e.OldStartingIndex + oldItems.Count <= copy.Count:
                copy.RemoveRange(e.OldStartingIndex, oldItems.Count);
                return copy;
            case NotifyCollectionChangedAction.Replace when e.OldItems is { } replacedItems && e.NewItems is { } replacementItems && e.OldStartingIndex >= 0 && e.OldStartingIndex + replacedItems.Count <= copy.Count:
                if (replacedItems.Count == replacementItems.Count)
                    for (var i = 0; i < replacementItems.Count; ++i)
                        copy[e.OldStartingIndex + i] = (TResult)replacementItems[i]!;
                else
                {
                    copy.RemoveRange(e.OldStartingIndex, replacedItems.Count);
                    ListEdits.InsertAll(copy, e.OldStartingIndex, replacementItems);
                }
                return copy;
            case NotifyCollectionChangedAction.Move when e.OldItems is { } movedItems && e.OldStartingIndex >= 0 && e.NewStartingIndex >= 0 && e.OldStartingIndex + movedItems.Count <= copy.Count && e.NewStartingIndex + movedItems.Count <= copy.Count:
                ListEdits.MoveRange(copy, e.OldStartingIndex, e.NewStartingIndex, movedItems.Count);
                return copy;
            default:
                return takenUp.Read(enumerable);
        }
    }

    public override IEnumerator<TResult> GetEnumerator()
    {
        using (ObservedLock.Enter(access, this, LockKind.Access))
        {
            if (enumerationSnapshot is null)
            {
                var results = new List<TResult>(count);
                for (var node = positions.FirstNode; node is not null; node = positions.Next(node))
                    if (node.Item is { } enumerable)
                        results.AddRange(ContentsWithAccess(enumerable));
                enumerationSnapshot = results;
            }
            return enumerationSnapshot.GetEnumerator();
        }
    }

    /// <summary>
    /// Finds where an enumerable sits, which is a null reference where it sits nowhere, including where nothing has been placed yet
    /// </summary>
    ref NodeSet<IEnumerable<TResult>?> NodesOfWithAccess(IEnumerable<TResult> enumerable)
    {
        if (enumerableNodes is { } observedEnumerables)
            return ref CollectionsMarshal.GetValueRefOrNullRef(observedEnumerables, enumerable);
        return ref Unsafe.NullRef<NodeSet<IEnumerable<TResult>?>>();
    }

    /// <summary>
    /// Determines whether a copy no change has been made to since its sequence was read holds the change the sequence is announcing, having been read once the sequence had made the change and before this query was told of it, as one is which is read when something else which hears the sequence changes what this query flattens
    /// </summary>
    /// <remarks>
    /// A copy which does not hold the change differs from the sequence unless the change leaves the sequence as it was, which is found first, from the copy alone, and is not one the copy holds, so that it is made and announced as any other; where the sequence cannot be read as it announces, the change is taken as one the copy does not hold
    /// </remarks>
    static bool IsHeldAlready(List<TResult> copy, IEnumerable<TResult> enumerable, NotifyCollectionChangedEventArgs e)
    {
        try
        {
            return !LeavesAsItWas(copy, e) && enumerable.SequenceEqual(copy, sameElement);
        }
        catch (ThreadInterruptedException ex) when (OwedInterrupts.Owe(ex))
        {
            return false;
        }
        catch (Exception)
        {
            return false;
        }
    }

    /// <summary>
    /// Determines whether a change which says precisely what it did would leave a copy as it is
    /// </summary>
    static bool LeavesAsItWas(List<TResult> copy, NotifyCollectionChangedEventArgs e)
    {
        switch (e.Action)
        {
            case NotifyCollectionChangedAction.Add:
                return e.NewItems!.Count == 0;
            case NotifyCollectionChangedAction.Remove:
                return e.OldItems!.Count == 0;
            case NotifyCollectionChangedAction.Replace:
                return e.OldItems!.Cast<TResult>().SequenceEqual(e.NewItems!.Cast<TResult>(), sameElement);
            default:
                var moved = e.OldItems!.Count;
                var first = Math.Min(e.OldStartingIndex, e.NewStartingIndex);
                var affected = Math.Abs(e.OldStartingIndex - e.NewStartingIndex) + moved;
                for (var i = 0; i < affected; ++i)
                    if (!sameElement.Equals(copy[first + i], copy[first + (i + moved) % affected]))
                        return false;
                return true;
        }
    }

    void ObserveProjectionWithAccess(int index, IEnumerable<TResult>? enumerable)
    {
        if (enumerable is null)
        {
            positions.Insert(index, enumerable, 0);
            return;
        }
        ref var nodes = ref NodesOfWithAccess(enumerable);
        if (!Unsafe.IsNullRef(ref nodes))
            nodes.Add(positions.Insert(index, enumerable, ContentsWithAccess(enumerable).Count()));
        else if (enumerable is INotifyCollectionChanged collectionChangedNotifier)
        {
            var noted = HousekeepingFaults.Noted;
            try
            {
                collectionChangedNotifier.CollectionChanged += CollectionChangedNotifierCollectionChanged;
            }
            catch (Exception ex) when (HousekeepingFaults.Note(ex, ObserverFaultKind.EventAccessor, collectionChangedNotifier, noted))
            {
            }
            catch (Exception ex)
            {
                KeepWhileMutating(ExceptionDispatchInfo.Capture(ex));
            }
            ObservableQuerySeams.TakingUp?.Invoke(enumerable);
            var takenUp = new TakenUpSequence(enumerable);
            List<TResult> copy;
            try
            {
                copy = takenUp.Read(enumerable);
            }
            catch (ThreadInterruptedException)
            {
                OwedInterrupts.Leaf((collectionChangedNotifier, this), static hearing => hearing.collectionChangedNotifier.CollectionChanged -= hearing.Item2.CollectionChangedNotifierCollectionChanged);
                throw;
            }
            (copies ??= []).Add(enumerable, (copy, takenUp, false, true));
            (enumerableNodes ??= []).Add(enumerable, new(positions.Insert(index, enumerable, copy.Count)));
        }
        else
            (enumerableNodes ??= []).Add(enumerable, new(positions.Insert(index, enumerable, enumerable.Count())));
    }

    /// <summary>
    /// Stops hearing every sequence the query hears, the first exception doing so throws being kept in the place specified
    /// </summary>
    void StopHearingWithAccess(ref ExceptionDispatchInfo? thrown)
    {
        if (enumerableNodes is { } observedEnumerables)
            foreach (var (enumerable, _) in observedEnumerables)
                if (enumerable is INotifyCollectionChanged collectionChangedNotifier)
                {
                    var noted = HousekeepingFaults.Noted;
                    try
                    {
                        collectionChangedNotifier.CollectionChanged -= CollectionChangedNotifierCollectionChanged;
                    }
                    catch (ThreadInterruptedException ex) when (OwedInterrupts.Owe(ex))
                    {
                        OweStoppingHearing(collectionChangedNotifier);
                    }
                    catch (Exception ex) when (HousekeepingFaults.Note(ex, ObserverFaultKind.EventAccessor, collectionChangedNotifier, noted))
                    {
                    }
                    catch (Exception ex)
                    {
                        Keep(ref thrown, ex);
                    }
                }
    }

    void OweStoppingHearing(INotifyCollectionChanged collectionChangedNotifier) =>
        OweLettingGo(() => collectionChangedNotifier.CollectionChanged -= CollectionChangedNotifierCollectionChanged);

    /// <summary>
    /// Has the query's handler taken off a sequence it stopped hearing as it changed, which an interrupt kept the sequence from doing, when the engine is next used, leaving the sequence with the handler once where the query hears it again by then and with none otherwise, since the sequence may have let go of it all the same
    /// </summary>
    void OweHearingSettled(IEnumerable<TResult> enumerable, INotifyCollectionChanged collectionChangedNotifier) =>
        OweLettingGo(() =>
        {
            using (ObservedLock.Enter(access, this, LockKind.Access))
            {
                collectionChangedNotifier.CollectionChanged -= CollectionChangedNotifierCollectionChanged;
                if (Unsafe.IsNullRef(ref NodesOfWithAccess(enumerable)))
                    return;
                collectionChangedNotifier.CollectionChanged -= CollectionChangedNotifierCollectionChanged;
                collectionChangedNotifier.CollectionChanged += CollectionChangedNotifierCollectionChanged;
            }
        });

    /// <summary>
    /// Observes every projection of the source in order, as they stood when it began, since enumerating one may change the source
    /// </summary>
    void ObserveSelectWithAccess()
    {
        foreach (var enumerable in ((ScopedObservableCollectionQuery<IEnumerable<TResult>>)select!).query.BeginRead(selectSubscription))
            ObserveProjectionWithAccess(positions.Count, enumerable);
    }

    protected override void OnInitialization()
    {
        select = source.ObserveSelect(Selector);
        using var changeHold = HoldChangesOf(((ScopedObservableCollectionQuery<IEnumerable<TResult>>)select).query);
        using (ObservedLock.Enter(access, this, LockKind.Access))
        {
            selectSubscription = ((ScopedObservableCollectionQuery<IEnumerable<TResult>>)select).query.SubscribeDependent(this, true);
            OperationFault = select.OperationFault;
            ObserveSelectWithAccess();
            count = positions.TotalWeight;
        }
        ((ScopedObservableCollectionQuery<IEnumerable<TResult>>)select).query.EndTakingUp(selectSubscription);
    }

    void ReleaseProjectionWithAccess(PrefixWeightedSequenceNode<IEnumerable<TResult>?> node)
    {
        if (node.Item is not { } enumerable)
            return;
        ref var nodes = ref NodesOfWithAccess(enumerable);
        if (Unsafe.IsNullRef(ref nodes))
            return;
        nodes.Remove(node);
        if (nodes.Count == 0)
        {
            enumerableNodes!.Remove(enumerable);
            copies?.Remove(enumerable);
            if (enumerable is INotifyCollectionChanged collectionChangedNotifier)
            {
                var noted = HousekeepingFaults.Noted;
                try
                {
                    collectionChangedNotifier.CollectionChanged -= CollectionChangedNotifierCollectionChanged;
                }
                catch (ThreadInterruptedException ex) when (OwedInterrupts.Owe(ex))
                {
                    OweHearingSettled(enumerable, collectionChangedNotifier);
                }
                catch (Exception ex) when (HousekeepingFaults.Note(ex, ObserverFaultKind.EventAccessor, collectionChangedNotifier, noted))
                {
                }
                catch (Exception ex)
                {
                    KeepWhileMutating(ExceptionDispatchInfo.Capture(ex));
                }
            }
        }
    }

    [SuppressMessage("Maintainability", "CA1502: Avoid excessive complexity", Justification = @"Splitting this up into more methods is ¯\_(ツ)_/¯")]
    void IObservableQueryDependent.OnDependencyCollectionChanged(ObservableQuerySubscription subscription, NotifyCollectionChangedEventArgs e) =>
        SelectCollectionChanged(e);

    void IObservableQueryDependent.OnDependencyPropertyChanged(ObservableQuerySubscription subscription, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(OperationFault))
        {
            using var changeHold = HoldOwnChanges();
            OperationFault = select!.OperationFault;
            OnPropertyChanged(e);
        }
    }

    void IObservableQueryDependent.OnDependencyPropertyChanging(ObservableQuerySubscription subscription, PropertyChangingEventArgs e)
    {
        if (e.PropertyName == nameof(OperationFault))
        {
            using var changeHold = HoldOwnChanges();
            OnPropertyChanging(e);
        }
    }

    void SelectCollectionChanged(NotifyCollectionChangedEventArgs e)
    {
        using var notificationDeferral = DeferNotificationsUntilMutationCompletes();
        using (ObservedLock.Enter(access, this, LockKind.Access))
        {
            ++changesTaken;
            enumerationSnapshot = null;
            NotifyCollectionChangedEventArgs? eventArgs = null;
            switch (e.Action)
            {
                case NotifyCollectionChangedAction.Add:
                case NotifyCollectionChangedAction.Remove:
                case NotifyCollectionChangedAction.Replace:
                    var oldItems = new List<TResult>();
                    if (e.OldItems is not null && e.OldStartingIndex >= 0)
                        for (var i = 0; i < e.OldItems.Count; ++i)
                        {
                            var node = positions.RemoveAt(e.OldStartingIndex);
                            if (node.Item is { } oldEnumerable)
                                oldItems.AddRange(ContentsWithAccess(oldEnumerable));
                            ReleaseProjectionWithAccess(node);
                        }
                    var newItems = new List<TResult>();
                    if (e.NewItems is not null && e.NewStartingIndex >= 0)
                        for (var i = 0; i < e.NewItems.Count; ++i)
                        {
                            var newEnumerable = e.NewItems[i] as IEnumerable<TResult>;
                            ObserveProjectionWithAccess(e.NewStartingIndex + i, newEnumerable);
                            if (newEnumerable is not null)
                                newItems.AddRange(ContentsWithAccess(newEnumerable));
                        }
                    if (oldItems.Count > 0)
                    {
                        var reducedOldStartingIndex = positions.PrefixWeightBefore(e.OldStartingIndex);
                        if (e.OldStartingIndex > e.NewStartingIndex)
                            reducedOldStartingIndex += newItems.Count;
                        if (newItems.Count > 0)
                            eventArgs = new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Replace, newItems, oldItems, reducedOldStartingIndex);
                        else
                            eventArgs = new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Remove, oldItems, reducedOldStartingIndex);
                    }
                    else if (newItems.Count > 0)
                        eventArgs = new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Add, newItems, positions.PrefixWeightBefore(e.NewStartingIndex));
                    break;
                case NotifyCollectionChangedAction.Move:
                    if (e.OldItems is not null && e.OldItems.Count > 0 && e.OldStartingIndex != e.NewStartingIndex)
                    {
                        var reducedOldStartingIndex = positions.PrefixWeightBefore(e.OldStartingIndex);
                        var movedItems = new List<TResult>();
                        var movedNode = positions.NodeAt(e.OldStartingIndex);
                        for (var i = 0; i < e.OldItems.Count && movedNode is not null; ++i)
                        {
                            if (movedNode.Item is { } movedEnumerable)
                                movedItems.AddRange(ContentsWithAccess(movedEnumerable));
                            movedNode = positions.Next(movedNode);
                        }
                        positions.MoveRange(e.OldStartingIndex, e.NewStartingIndex, e.OldItems.Count);
                        var reducedNewStartingIndex = positions.PrefixWeightBefore(e.NewStartingIndex);
                        if (reducedOldStartingIndex != reducedNewStartingIndex && movedItems.Count > 0)
                            eventArgs = new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Move, movedItems, reducedNewStartingIndex, reducedOldStartingIndex);
                    }
                    break;
                case NotifyCollectionChangedAction.Reset:
                    if (enumerableNodes is { } resetEnumerables)
                    {
                        ExceptionDispatchInfo? thrown = null;
                        foreach (var (enumerable, _) in resetEnumerables)
                            if (enumerable is INotifyCollectionChanged collectionChangedNotifier)
                            {
                                var noted = HousekeepingFaults.Noted;
                                try
                                {
                                    collectionChangedNotifier.CollectionChanged -= CollectionChangedNotifierCollectionChanged;
                                }
                                catch (ThreadInterruptedException ex) when (OwedInterrupts.Owe(ex))
                                {
                                    OweHearingSettled(enumerable, collectionChangedNotifier);
                                }
                                catch (Exception ex) when (HousekeepingFaults.Note(ex, ObserverFaultKind.EventAccessor, collectionChangedNotifier, noted))
                                {
                                }
                                catch (Exception ex)
                                {
                                    Keep(ref thrown, ex);
                                }
                            }
                        resetEnumerables.Clear();
                        KeepWhileMutating(thrown);
                    }
                    copies?.Clear();
                    positions.Clear();
                    ObserveSelectWithAccess();
                    eventArgs = new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Reset);
                    break;
                default:
                    throw new NotSupportedException($"collection changed action {e.Action} is not supported");
            }
            if (eventArgs is not null)
            {
                if (eventArgs.Action is not NotifyCollectionChangedAction.Move)
                    count = positions.TotalWeight;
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
            StopHearingWithAccess(ref thrown);
            enumerableNodes = null;
            if (select is not null)
            {
                ((ScopedObservableCollectionQuery<IEnumerable<TResult>>)select).query.UnsubscribeDependent(selectSubscription);
                DisposePastAThrow(select, ref thrown);
            }
            RemovedFromCache();
        }
        thrown?.Throw();
    }

    public override string ToString() =>
        $"reduction of mapping {source} with {Selector}";

    void TranslateInnerChangeWithAccess(PrefixWeightedSequenceNode<IEnumerable<TResult>?> node, int newWeight, NotifyCollectionChangedEventArgs e)
    {
        positions.SetWeight(node, newWeight, out var reducedIndex);
        OnCollectionChanged(e.Action switch
        {
            NotifyCollectionChangedAction.Add => new NotifyCollectionChangedEventArgs(e.Action, e.NewItems, reducedIndex + e.NewStartingIndex),
            NotifyCollectionChangedAction.Move => new NotifyCollectionChangedEventArgs(e.Action, e.NewItems ?? e.OldItems, reducedIndex + e.NewStartingIndex, reducedIndex + e.OldStartingIndex),
            NotifyCollectionChangedAction.Remove => new NotifyCollectionChangedEventArgs(e.Action, e.OldItems, reducedIndex + e.OldStartingIndex),
            NotifyCollectionChangedAction.Replace => new NotifyCollectionChangedEventArgs(e.Action, e.NewItems!, e.OldItems!, reducedIndex + e.OldStartingIndex),
            _ => throw new NotSupportedException($"collection changed action {e.Action} is not supported")
        });
    }
}
