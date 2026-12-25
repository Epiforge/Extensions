namespace Epiforge.Extensions.Expressions.Observable.Query;

sealed class ScopedObservableLookupQuery<TKey, TElement> :
    ScopedObservableCollectionQuery<IObservableGrouping<TKey, TElement>>,
    IObservableLookupQuery<TKey, TElement>
    where TKey : notnull
{
    internal ScopedObservableLookupQuery(ObservableCollectionLookupQuery<TKey, TElement> lookup) :
        base(lookup)
    {
        this.lookup = lookup;
    }

    /// <summary>
    /// Tells a lookup wrapper of the changes of the query which holds its lookup's groupings by their keys, which the wrapper cannot be told of as itself because it is told of the changes of its lookup so
    /// </summary>
    sealed class Groupings(ScopedObservableLookupQuery<TKey, TElement> wrapper) :
        IObservableQueryDependent
    {
        void IObservableQueryDependent.OnDependencyDictionaryChanged(ObservableQuerySubscription subscription, object e) =>
            EventHandlers.Raise(Volatile.Read(ref wrapper.dictionaryChanged), wrapper, (NotifyDictionaryChangedEventArgs<TKey, IObservableGrouping<TKey, TElement>>)e, wrapper);

        void IObservableQueryDependent.OnDependencyDictionaryChangedBoxed(ObservableQuerySubscription subscription, NotifyDictionaryChangedEventArgs<object?, object?> e) =>
            EventHandlers.Raise(Volatile.Read(ref wrapper.boxedDictionaryChanged), wrapper, e, wrapper);
    }

    EventHandler<NotifyDictionaryChangedEventArgs<object?, object?>>[]? boxedDictionaryChanged;
    EventHandler<NotifyDictionaryChangedEventArgs<TKey, IObservableGrouping<TKey, TElement>>>[]? dictionaryChanged;
    ObservableQuerySubscription? groupingsSubscription;
    readonly ObservableCollectionLookupQuery<TKey, TElement> lookup;

    event EventHandler<NotifyDictionaryChangedEventArgs<TKey, IObservableGrouping<TKey, TElement>>>? INotifyDictionaryChanged<TKey, IObservableGrouping<TKey, TElement>>.DictionaryChanged
    {
        add
        {
            query.BeginUse();
            using (ObservedLock.Enter(ChangeAccess, query, LockKind.Subscription))
            {
                if (IsDisposed)
                    return;
                if (dictionaryChanged is null)
                    lookup.GroupingByKeyQuery.BeginHandleObservation(ObservableDictionaryChangeObservation.Dictionary);
                groupingsSubscription ??= lookup.GroupingByKeyQuery.SubscribeHandle(new Groupings(this));
                EventHandlers.Add(ref dictionaryChanged, value);
            }
        }
        remove
        {
            query.BeginUse();
            using (ObservedLock.Enter(ChangeAccess, query, LockKind.Subscription))
            {
                if (dictionaryChanged is null)
                    return;
                EventHandlers.Remove(ref dictionaryChanged, value);
                if (dictionaryChanged is null)
                    lookup.GroupingByKeyQuery.EndHandleObservation(ObservableDictionaryChangeObservation.Dictionary);
                StopListeningToGroupingsWithAccess();
            }
        }
    }

    event EventHandler<NotifyDictionaryChangedEventArgs<object?, object?>>? INotifyDictionaryChanged.DictionaryChanged
    {
        add
        {
            query.BeginUse();
            using (ObservedLock.Enter(ChangeAccess, query, LockKind.Subscription))
            {
                if (IsDisposed)
                    return;
                if (boxedDictionaryChanged is null)
                    lookup.GroupingByKeyQuery.BeginHandleObservation(ObservableDictionaryChangeObservation.BoxedDictionary);
                groupingsSubscription ??= lookup.GroupingByKeyQuery.SubscribeHandle(new Groupings(this));
                EventHandlers.Add(ref boxedDictionaryChanged, value);
            }
        }
        remove
        {
            query.BeginUse();
            using (ObservedLock.Enter(ChangeAccess, query, LockKind.Subscription))
            {
                if (boxedDictionaryChanged is null)
                    return;
                EventHandlers.Remove(ref boxedDictionaryChanged, value);
                if (boxedDictionaryChanged is null)
                    lookup.GroupingByKeyQuery.EndHandleObservation(ObservableDictionaryChangeObservation.BoxedDictionary);
                StopListeningToGroupingsWithAccess();
            }
        }
    }

    private protected override void DetachWithAccess()
    {
        base.DetachWithAccess();
        if (dictionaryChanged is not null)
        {
            lookup.GroupingByKeyQuery.EndHandleObservation(ObservableDictionaryChangeObservation.Dictionary);
            dictionaryChanged = null;
        }
        if (boxedDictionaryChanged is not null)
        {
            lookup.GroupingByKeyQuery.EndHandleObservation(ObservableDictionaryChangeObservation.BoxedDictionary);
            boxedDictionaryChanged = null;
        }
        StopListeningToGroupingsWithAccess();
    }

    /// <summary>
    /// Has this wrapper told of the changes of its lookup's groupings by their keys no longer, with its lock held, once no handler is subscribed to them
    /// </summary>
    void StopListeningToGroupingsWithAccess()
    {
        if (groupingsSubscription is not { } subscription || dictionaryChanged is not null || boxedDictionaryChanged is not null)
            return;
        lookup.GroupingByKeyQuery.UnsubscribeDependent(subscription);
        groupingsSubscription = null;
    }

    /// <summary>
    /// Gets the query for a consumer's read of it, once what interrupts of threads kept its observer from doing is done
    /// </summary>
    new ObservableCollectionLookupQuery<TKey, TElement> Read
    {
        get
        {
            lookup.BeginRead();
            return lookup;
        }
    }

    public IObservableGrouping<TKey, TElement> this[TKey key]
    {
        get
        {
            using var unrefused = StackRoom.RefuseNothing();
            return Read[key];
        }
    }

    IObservableGrouping<TKey, TElement> IDictionary<TKey, IObservableGrouping<TKey, TElement>>.this[TKey key]
    {
        get
        {
            using var unrefused = StackRoom.RefuseNothing();
            return ((IDictionary<TKey, IObservableGrouping<TKey, TElement>>)Read)[key];
        }
        set => ((IDictionary<TKey, IObservableGrouping<TKey, TElement>>)lookup)[key] = value;
    }

    public bool IsReadOnly =>
        lookup.IsReadOnly;

    public ICollection<TKey> Keys
    {
        get
        {
            using var unrefused = StackRoom.RefuseNothing();
            return Read.Keys;
        }
    }

    IEnumerable<TKey> IReadOnlyRangeDictionary<TKey, IObservableGrouping<TKey, TElement>>.Keys
    {
        get
        {
            using var unrefused = StackRoom.RefuseNothing();
            return ((IReadOnlyRangeDictionary<TKey, IObservableGrouping<TKey, TElement>>)Read).Keys;
        }
    }

    IEnumerable<TKey> IReadOnlyDictionary<TKey, IObservableGrouping<TKey, TElement>>.Keys
    {
        get
        {
            using var unrefused = StackRoom.RefuseNothing();
            return ((IReadOnlyDictionary<TKey, IObservableGrouping<TKey, TElement>>)Read).Keys;
        }
    }

    public ICollection<IObservableGrouping<TKey, TElement>> Values
    {
        get
        {
            using var unrefused = StackRoom.RefuseNothing();
            return Read.Values;
        }
    }

    IEnumerable<IObservableGrouping<TKey, TElement>> IReadOnlyRangeDictionary<TKey, IObservableGrouping<TKey, TElement>>.Values
    {
        get
        {
            using var unrefused = StackRoom.RefuseNothing();
            return ((IReadOnlyRangeDictionary<TKey, IObservableGrouping<TKey, TElement>>)Read).Values;
        }
    }

    IEnumerable<IObservableGrouping<TKey, TElement>> IReadOnlyDictionary<TKey, IObservableGrouping<TKey, TElement>>.Values
    {
        get
        {
            using var unrefused = StackRoom.RefuseNothing();
            return ((IReadOnlyDictionary<TKey, IObservableGrouping<TKey, TElement>>)Read).Values;
        }
    }

    public bool ContainsKey(TKey key)
    {
        using var unrefused = StackRoom.RefuseNothing();
        return Read.ContainsKey(key);
    }

    public void CopyTo(KeyValuePair<TKey, IObservableGrouping<TKey, TElement>>[] array, int arrayIndex)
    {
        using var unrefused = StackRoom.RefuseNothing();
        Read.CopyTo(array, arrayIndex);
    }

    public IReadOnlyList<KeyValuePair<TKey, IObservableGrouping<TKey, TElement>>> GetRange(IEnumerable<TKey> keys)
    {
        using var unrefused = StackRoom.RefuseNothing();
        return Read.GetRange(keys);
    }

    public bool TryGetValue(TKey key, out IObservableGrouping<TKey, TElement> value)
    {
        using var unrefused = StackRoom.RefuseNothing();
        return Read.TryGetValue(key, out value);
    }

    IEnumerator<KeyValuePair<TKey, IObservableGrouping<TKey, TElement>>> IEnumerable<KeyValuePair<TKey, IObservableGrouping<TKey, TElement>>>.GetEnumerator()
    {
        using var unrefused = StackRoom.RefuseNothing();
        return ((IEnumerable<KeyValuePair<TKey, IObservableGrouping<TKey, TElement>>>)Read).GetEnumerator();
    }

    void IDictionary<TKey, IObservableGrouping<TKey, TElement>>.Add(TKey key, IObservableGrouping<TKey, TElement> value) =>
        ((IDictionary<TKey, IObservableGrouping<TKey, TElement>>)lookup).Add(key, value);

    void ICollection<KeyValuePair<TKey, IObservableGrouping<TKey, TElement>>>.Add(KeyValuePair<TKey, IObservableGrouping<TKey, TElement>> item) =>
        ((ICollection<KeyValuePair<TKey, IObservableGrouping<TKey, TElement>>>)lookup).Add(item);

    void ICollection<KeyValuePair<TKey, IObservableGrouping<TKey, TElement>>>.Clear() =>
        ((ICollection<KeyValuePair<TKey, IObservableGrouping<TKey, TElement>>>)lookup).Clear();

    bool ICollection<KeyValuePair<TKey, IObservableGrouping<TKey, TElement>>>.Contains(KeyValuePair<TKey, IObservableGrouping<TKey, TElement>> item)
    {
        using var unrefused = StackRoom.RefuseNothing();
        return ((ICollection<KeyValuePair<TKey, IObservableGrouping<TKey, TElement>>>)Read).Contains(item);
    }

    bool IDictionary<TKey, IObservableGrouping<TKey, TElement>>.Remove(TKey key) =>
        ((IDictionary<TKey, IObservableGrouping<TKey, TElement>>)lookup).Remove(key);

    bool ICollection<KeyValuePair<TKey, IObservableGrouping<TKey, TElement>>>.Remove(KeyValuePair<TKey, IObservableGrouping<TKey, TElement>> item) =>
        ((ICollection<KeyValuePair<TKey, IObservableGrouping<TKey, TElement>>>)lookup).Remove(item);

}
