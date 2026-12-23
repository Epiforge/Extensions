namespace Epiforge.Extensions.Expressions.Observable.Query;

class ScopedObservableDictionaryQuery<TKey, TValue> :
    IObservableDictionaryQuery<TKey, TValue>,
    IObservableQueryDependent,
    IHandlerFaultReporter
    where TKey : notnull
{
    internal ScopedObservableDictionaryQuery(ObservableDictionaryQuery<TKey, TValue> query, bool releasesQuery = true)
    {
        ArgumentNullException.ThrowIfNull(query);
        this.query = query;
        this.releasesQuery = releasesQuery;
    }

    /// <summary>
    /// Whether disposing of this wrapper releases an observation of its query, which it does where it was handed out as one, and not where a report made it for the length of its raise
    /// </summary>
    readonly bool releasesQuery;

    EventHandler<NotifyDictionaryChangedEventArgs<object?, object?>>[]? boxedDictionaryChanged;
#if IS_NET_9_0_OR_GREATER
    Lock? changeAccess;
#else
    object? changeAccess;
#endif
    NotifyCollectionChangedEventHandler[]? collectionChanged;
    EventHandler<NotifyDictionaryChangedEventArgs<TKey, TValue>>[]? dictionaryChanged;
    PropertyChangedEventHandler[]? propertyChanged;
    PropertyChangingEventHandler[]? propertyChanging;
    internal readonly ObservableDictionaryQuery<TKey, TValue> query;
    ObservableQuerySubscription? querySubscription;
    int disposed;
    EventHandler[]? disposedHandlers;
    EventHandler[]? disposingHandlers;

    /// <summary>
    /// Gets the lock guarding this wrapper's subscriptions to its query, created by whichever subscription first needs it, so that a wrapper nothing subscribes to allocates none
    /// </summary>
#if IS_NET_9_0_OR_GREATER
    Lock ChangeAccess
#else
    object ChangeAccess
#endif
    {
        get
        {
            if (Volatile.Read(ref changeAccess) is { } access)
                return access;
            access = new();
            return Interlocked.CompareExchange(ref changeAccess, access, null) ?? access;
        }
    }

    public int CachedObservableQueries =>
        query.CachedObservableQueries;

    public ICollectionObserver CollectionObserver =>
        query.CollectionObserver;

    public bool IsDisposed =>
        disposed != 0;

    public event PropertyChangedEventHandler? PropertyChanged
    {
        add
        {
            using var call = OwedInterrupts.ThrowFree(query, "adding a handler");
            query.BeginUse();
            using (ObservedLock.Enter(ChangeAccess, query, LockKind.Subscription))
            {
                if (IsDisposed)
                    return;
                ListenWithAccess();
                EventHandlers.Add(ref propertyChanged, value);
            }
        }
        remove
        {
            using var call = OwedInterrupts.MayThrow(query, "removing a handler");
            query.BeginUse();
            using (ObservedLock.Enter(ChangeAccess, query, LockKind.Subscription))
            {
                if (propertyChanged is null)
                {
                    call.Done();
                    return;
                }
                EventHandlers.Remove(ref propertyChanged, value);
                StopListeningWithAccess();
            }
            call.Done();
        }
    }

    public event PropertyChangingEventHandler? PropertyChanging
    {
        add
        {
            using var call = OwedInterrupts.ThrowFree(query, "adding a handler");
            query.BeginUse();
            using (ObservedLock.Enter(ChangeAccess, query, LockKind.Subscription))
            {
                if (IsDisposed)
                    return;
                ListenWithAccess();
                EventHandlers.Add(ref propertyChanging, value);
            }
        }
        remove
        {
            using var call = OwedInterrupts.MayThrow(query, "removing a handler");
            query.BeginUse();
            using (ObservedLock.Enter(ChangeAccess, query, LockKind.Subscription))
            {
                if (propertyChanging is null)
                {
                    call.Done();
                    return;
                }
                EventHandlers.Remove(ref propertyChanging, value);
                StopListeningWithAccess();
            }
            call.Done();
        }
    }

    public event NotifyCollectionChangedEventHandler? CollectionChanged
    {
        add
        {
            using var call = OwedInterrupts.ThrowFree(query, "adding a handler");
            query.BeginUse();
            using (ObservedLock.Enter(ChangeAccess, query, LockKind.Subscription))
            {
                if (IsDisposed)
                    return;
                if (collectionChanged is null)
                    query.BeginHandleObservation(ObservableDictionaryChangeObservation.Collection);
                ListenWithAccess();
                EventHandlers.Add(ref collectionChanged, value);
            }
        }
        remove
        {
            using var call = OwedInterrupts.MayThrow(query, "removing a handler");
            query.BeginUse();
            using (ObservedLock.Enter(ChangeAccess, query, LockKind.Subscription))
            {
                if (collectionChanged is null)
                {
                    call.Done();
                    return;
                }
                EventHandlers.Remove(ref collectionChanged, value);
                if (collectionChanged is null)
                    query.EndHandleObservation(ObservableDictionaryChangeObservation.Collection);
                StopListeningWithAccess();
            }
            call.Done();
        }
    }

    public event EventHandler<NotifyDictionaryChangedEventArgs<TKey, TValue>>? DictionaryChanged
    {
        add
        {
            using var call = OwedInterrupts.ThrowFree(query, "adding a handler");
            query.BeginUse();
            using (ObservedLock.Enter(ChangeAccess, query, LockKind.Subscription))
            {
                if (IsDisposed)
                    return;
                if (dictionaryChanged is null)
                    query.BeginHandleObservation(ObservableDictionaryChangeObservation.Dictionary);
                ListenWithAccess();
                EventHandlers.Add(ref dictionaryChanged, value);
            }
        }
        remove
        {
            using var call = OwedInterrupts.MayThrow(query, "removing a handler");
            query.BeginUse();
            using (ObservedLock.Enter(ChangeAccess, query, LockKind.Subscription))
            {
                if (dictionaryChanged is null)
                {
                    call.Done();
                    return;
                }
                EventHandlers.Remove(ref dictionaryChanged, value);
                if (dictionaryChanged is null)
                    query.EndHandleObservation(ObservableDictionaryChangeObservation.Dictionary);
                StopListeningWithAccess();
            }
            call.Done();
        }
    }

    event EventHandler<NotifyDictionaryChangedEventArgs<object?, object?>>? INotifyDictionaryChanged.DictionaryChanged
    {
        add
        {
            using var call = OwedInterrupts.ThrowFree(query, "adding a handler");
            query.BeginUse();
            using (ObservedLock.Enter(ChangeAccess, query, LockKind.Subscription))
            {
                if (IsDisposed)
                    return;
                if (boxedDictionaryChanged is null)
                    query.BeginHandleObservation(ObservableDictionaryChangeObservation.BoxedDictionary);
                ListenWithAccess();
                EventHandlers.Add(ref boxedDictionaryChanged, value);
            }
        }
        remove
        {
            using var call = OwedInterrupts.MayThrow(query, "removing a handler");
            query.BeginUse();
            using (ObservedLock.Enter(ChangeAccess, query, LockKind.Subscription))
            {
                if (boxedDictionaryChanged is null)
                {
                    call.Done();
                    return;
                }
                EventHandlers.Remove(ref boxedDictionaryChanged, value);
                if (boxedDictionaryChanged is null)
                    query.EndHandleObservation(ObservableDictionaryChangeObservation.BoxedDictionary);
                StopListeningWithAccess();
            }
            call.Done();
        }
    }

    public event EventHandler? Disposed
    {
        add => EventHandlers.Add(ref disposedHandlers, value);
        remove => EventHandlers.Remove(ref disposedHandlers, value);
    }

    public event EventHandler? Disposing
    {
        add => EventHandlers.Add(ref disposingHandlers, value);
        remove => EventHandlers.Remove(ref disposingHandlers, value);
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref disposed, 1) != 0)
            return;
        using var call = OwedInterrupts.ThrowFree(query, "a disposal");
        var e = EventArgs.Empty;
        EventHandlers.Raise(Volatile.Read(ref disposingHandlers), this, e, this);
        if (Volatile.Read(ref changeAccess) is not null)
            try
            {
                Detach();
            }
            catch (Exception ex)
            {
                query.ReportTeardownFault(ex);
            }
        if (releasesQuery)
            try
            {
                query.Release();
            }
            catch (Exception ex)
            {
                query.ReportTeardownFault(ex);
            }
        EventHandlers.Raise(Volatile.Read(ref disposedHandlers), this, e, this);
    }

    /// <summary>
    /// Detaches from the query as <see cref="DetachWithAccess"/> does, which is owed where an interrupt ended the wait to do so
    /// </summary>
    void Detach()
    {
        if (!ObservedLock.TryEnterUninterrupted(ChangeAccess, query, LockKind.Subscription, out var entered))
        {
            query.OweLettingGo(Detach);
            return;
        }
        using (entered)
            DetachWithAccess();
    }

    /// <summary>
    /// Detaches from the query every handler this wrapper attached on behalf of its own subscribers, and forgets those subscribers
    /// </summary>
    void DetachWithAccess()
    {
        if (collectionChanged is not null)
        {
            query.EndHandleObservation(ObservableDictionaryChangeObservation.Collection);
            collectionChanged = null;
        }
        if (dictionaryChanged is not null)
        {
            query.EndHandleObservation(ObservableDictionaryChangeObservation.Dictionary);
            dictionaryChanged = null;
        }
        if (boxedDictionaryChanged is not null)
        {
            query.EndHandleObservation(ObservableDictionaryChangeObservation.BoxedDictionary);
            boxedDictionaryChanged = null;
        }
        propertyChanged = null;
        propertyChanging = null;
        StopListeningWithAccess();
    }

    void IHandlerFaultReporter.ReportHandlerFault(Exception exception, Delegate handler) =>
        query.ReportHandlerFault(exception, handler.Target, this);

    void IObservableQueryDependent.OnDependencyCollectionChanged(ObservableQuerySubscription subscription, NotifyCollectionChangedEventArgs e) =>
        EventHandlers.Raise(Volatile.Read(ref collectionChanged), this, e, this);

    void IObservableQueryDependent.OnDependencyDictionaryChanged(ObservableQuerySubscription subscription, object e) =>
        EventHandlers.Raise(Volatile.Read(ref dictionaryChanged), this, (NotifyDictionaryChangedEventArgs<TKey, TValue>)e, this);

    void IObservableQueryDependent.OnDependencyDictionaryChangedBoxed(ObservableQuerySubscription subscription, NotifyDictionaryChangedEventArgs<object?, object?> e) =>
        EventHandlers.Raise(Volatile.Read(ref boxedDictionaryChanged), this, e, this);

    void IObservableQueryDependent.OnDependencyPropertyChanged(ObservableQuerySubscription subscription, PropertyChangedEventArgs e) =>
        EventHandlers.Raise(Volatile.Read(ref propertyChanged), this, e, this);

    void IObservableQueryDependent.OnDependencyPropertyChanging(ObservableQuerySubscription subscription, PropertyChangingEventArgs e) =>
        EventHandlers.Raise(Volatile.Read(ref propertyChanging), this, e, this);

    /// <summary>
    /// Has this wrapper told of its query's changes from here on, with its lock held, which it is for as long as any handler is subscribed to it
    /// </summary>
    void ListenWithAccess() =>
        querySubscription ??= query.SubscribeHandle(this);

    /// <summary>
    /// Has this wrapper told of its query's changes no longer, with its lock held, once no handler is subscribed to it
    /// </summary>
    void StopListeningWithAccess()
    {
        if (querySubscription is not { } subscription || collectionChanged is not null || dictionaryChanged is not null || boxedDictionaryChanged is not null || propertyChanged is not null || propertyChanging is not null)
            return;
        query.UnsubscribeDependent(subscription);
        querySubscription = null;
    }

    /// <summary>
    /// Gets the query for a consumer's read of it, once what interrupts of threads kept its observer from doing is done
    /// </summary>
    ObservableDictionaryQuery<TKey, TValue> Read
    {
        get
        {
            query.BeginRead();
            return query;
        }
    }

    public override string ToString() =>
        query.ToString() ?? string.Empty;

    public bool IsReadOnly =>
        query.IsReadOnly;

    public bool IsSynchronized =>
        query.IsSynchronized;

    public object SyncRoot =>
        query.SyncRoot;

    public IEnumerable<TKey> Keys
    {
        get
        {
            using var call = OwedInterrupts.MayThrow(query, "a read");
            return call.Done(Read.Keys);
        }
    }

    public IEnumerable<TValue> Values
    {
        get
        {
            using var call = OwedInterrupts.MayThrow(query, "a read");
            return call.Done(Read.Values);
        }
    }

    public bool ContainsKey(TKey key)
    {
        using var call = OwedInterrupts.MayThrow(query, "a read");
        var read = Read;
        using var lookUp = KeyLookUp.Begin();
        return call.Done(read.ContainsKey(key));
    }

    public void CopyTo(KeyValuePair<TKey, TValue>[] array, int arrayIndex)
    {
        using var call = OwedInterrupts.MayThrow(query, "a read");
        Read.CopyTo(array, arrayIndex);
        call.Done();
    }

    public IEnumerator<KeyValuePair<TKey, TValue>> GetEnumerator()
    {
        using var call = OwedInterrupts.MayThrow(query, "a read");
        return call.Done(Read.GetEnumerator());
    }

    public IReadOnlyList<KeyValuePair<TKey, TValue>> GetRange(IEnumerable<TKey> keys)
    {
        using var call = OwedInterrupts.MayThrow(query, "a read");
        var read = Read;
        using var lookUp = KeyLookUp.Begin();
        return call.Done(read.GetRange(keys));
    }

    public bool TryGetValue(TKey key, out TValue value)
    {
        using var call = OwedInterrupts.MayThrow(query, "a read");
        var read = Read;
        using var lookUp = KeyLookUp.Begin();
        return call.Done(read.TryGetValue(key, out value));
    }

    public TValue this[TKey key]
    {
        get
        {
            using var call = OwedInterrupts.MayThrow(query, "a read");
            var read = Read;
            using var lookUp = KeyLookUp.Begin();
            return call.Done(read[key]);
        }
    }

    TValue IDictionary<TKey, TValue>.this[TKey key]
    {
        get
        {
            using var call = OwedInterrupts.MayThrow(query, "a read");
            var read = (IDictionary<TKey, TValue>)Read;
            using var lookUp = KeyLookUp.Begin();
            return call.Done(read[key]);
        }
        set => ((IDictionary<TKey, TValue>)query)[key] = value;
    }

    ICollection<TKey> IDictionary<TKey, TValue>.Keys
    {
        get
        {
            using var call = OwedInterrupts.MayThrow(query, "a read");
            return call.Done(((IDictionary<TKey, TValue>)Read).Keys);
        }
    }

    ICollection<TValue> IDictionary<TKey, TValue>.Values
    {
        get
        {
            using var call = OwedInterrupts.MayThrow(query, "a read");
            return call.Done(((IDictionary<TKey, TValue>)Read).Values);
        }
    }

    IEnumerator IEnumerable.GetEnumerator()
    {
        using var call = OwedInterrupts.MayThrow(query, "a read");
        return call.Done(((IEnumerable)Read).GetEnumerator());
    }

    void IDictionary<TKey, TValue>.Add(TKey key, TValue value) =>
        ((IDictionary<TKey, TValue>)query).Add(key, value);

    void ICollection<KeyValuePair<TKey, TValue>>.Add(KeyValuePair<TKey, TValue> item) =>
        ((ICollection<KeyValuePair<TKey, TValue>>)query).Add(item);

    void ICollection<KeyValuePair<TKey, TValue>>.Clear() =>
        ((ICollection<KeyValuePair<TKey, TValue>>)query).Clear();

    bool ICollection<KeyValuePair<TKey, TValue>>.Contains(KeyValuePair<TKey, TValue> item)
    {
        using var call = OwedInterrupts.MayThrow(query, "a read");
        var read = (ICollection<KeyValuePair<TKey, TValue>>)Read;
        using var lookUp = KeyLookUp.Begin();
        return call.Done(read.Contains(item));
    }

    bool IDictionary<TKey, TValue>.Remove(TKey key) =>
        ((IDictionary<TKey, TValue>)query).Remove(key);

    bool ICollection<KeyValuePair<TKey, TValue>>.Remove(KeyValuePair<TKey, TValue> item) =>
        ((ICollection<KeyValuePair<TKey, TValue>>)query).Remove(item);

    public IObservableScalarQuery<TResult> ObserveAggregate<TAccumulate, TResult>(Func<TAccumulate> seedFactory, Func<TAccumulate, TKey, TValue, TAccumulate> func, Func<TAccumulate, TResult> resultSelector)
    {
        using var call = OwedInterrupts.ThrowFree(query, "a make");
        return query.ObserveAggregate<TAccumulate, TResult>(seedFactory, func, resultSelector);
    }

    public IObservableScalarQuery<bool> ObserveAll(Expression<Func<TKey, TValue, bool>> predicate)
    {
        using var call = OwedInterrupts.ThrowFree(query, "a make");
        return query.ObserveAll(predicate);
    }

    public IObservableScalarQuery<bool> ObserveAny()
    {
        using var call = OwedInterrupts.ThrowFree(query, "a make");
        return query.ObserveAny();
    }

    public IObservableScalarQuery<bool> ObserveAny(Expression<Func<TKey, TValue, bool>> predicate)
    {
        using var call = OwedInterrupts.ThrowFree(query, "a make");
        return query.ObserveAny(predicate);
    }

    public IObservableScalarQuery<TValue> ObserveAverage()
    {
        using var call = OwedInterrupts.ThrowFree(query, "a make");
        return query.ObserveAverage();
    }

    public IObservableScalarQuery<TResult> ObserveAverage<TResult>(Expression<Func<TKey, TValue, TResult>> selector)
    {
        using var call = OwedInterrupts.ThrowFree(query, "a make");
        return query.ObserveAverage<TResult>(selector);
    }

    public IObservableDictionaryQuery<TKey, TResult> ObserveCast<TResult>()
    {
        using var call = OwedInterrupts.ThrowFree(query, "a make");
        return query.ObserveCast<TResult>();
    }

    public IObservableDictionaryQuery<TKey, TValue> ObserveConcurrently()
    {
        using var call = OwedInterrupts.ThrowFree(query, "a make");
        return query.ObserveConcurrently();
    }

    public IObservableScalarQuery<int> ObserveCount()
    {
        using var call = OwedInterrupts.ThrowFree(query, "a make");
        return query.ObserveCount();
    }

    public IObservableScalarQuery<int> ObserveCount(Expression<Func<TKey, TValue, bool>> predicate)
    {
        using var call = OwedInterrupts.ThrowFree(query, "a make");
        return query.ObserveCount(predicate);
    }

    public IObservableScalarQuery<KeyValuePair<TKey, TValue>> ObserveFirst()
    {
        using var call = OwedInterrupts.ThrowFree(query, "a make");
        return query.ObserveFirst();
    }

    public IObservableScalarQuery<KeyValuePair<TKey, TValue>> ObserveFirst(Expression<Func<TKey, TValue, bool>> predicate)
    {
        using var call = OwedInterrupts.ThrowFree(query, "a make");
        return query.ObserveFirst(predicate);
    }

    public IObservableScalarQuery<KeyValuePair<TKey, TValue>> ObserveFirst(IComparer<TKey> comparer)
    {
        using var call = OwedInterrupts.ThrowFree(query, "a make");
        return query.ObserveFirst(comparer);
    }

    public IObservableScalarQuery<KeyValuePair<TKey, TValue>> ObserveFirst(Expression<Func<TKey, TValue, bool>> predicate, IComparer<TKey> comparer)
    {
        using var call = OwedInterrupts.ThrowFree(query, "a make");
        return query.ObserveFirst(predicate, comparer);
    }

    public IObservableScalarQuery<KeyValuePair<TKey, TValue>> ObserveFirstOrDefault()
    {
        using var call = OwedInterrupts.ThrowFree(query, "a make");
        return query.ObserveFirstOrDefault();
    }

    public IObservableScalarQuery<KeyValuePair<TKey, TValue>> ObserveFirstOrDefault(Expression<Func<TKey, TValue, bool>> predicate)
    {
        using var call = OwedInterrupts.ThrowFree(query, "a make");
        return query.ObserveFirstOrDefault(predicate);
    }

    public IObservableScalarQuery<KeyValuePair<TKey, TValue>> ObserveFirstOrDefault(IComparer<TKey> comparer)
    {
        using var call = OwedInterrupts.ThrowFree(query, "a make");
        return query.ObserveFirstOrDefault(comparer);
    }

    public IObservableScalarQuery<KeyValuePair<TKey, TValue>> ObserveFirstOrDefault(Expression<Func<TKey, TValue, bool>> predicate, IComparer<TKey> comparer)
    {
        using var call = OwedInterrupts.ThrowFree(query, "a make");
        return query.ObserveFirstOrDefault(predicate, comparer);
    }

    public IObservableScalarQuery<KeyValuePair<TKey, TValue>> ObserveLast()
    {
        using var call = OwedInterrupts.ThrowFree(query, "a make");
        return query.ObserveLast();
    }

    public IObservableScalarQuery<KeyValuePair<TKey, TValue>> ObserveLast(Expression<Func<TKey, TValue, bool>> predicate)
    {
        using var call = OwedInterrupts.ThrowFree(query, "a make");
        return query.ObserveLast(predicate);
    }

    public IObservableScalarQuery<KeyValuePair<TKey, TValue>> ObserveLast(IComparer<TKey> comparer)
    {
        using var call = OwedInterrupts.ThrowFree(query, "a make");
        return query.ObserveLast(comparer);
    }

    public IObservableScalarQuery<KeyValuePair<TKey, TValue>> ObserveLast(Expression<Func<TKey, TValue, bool>> predicate, IComparer<TKey> comparer)
    {
        using var call = OwedInterrupts.ThrowFree(query, "a make");
        return query.ObserveLast(predicate, comparer);
    }

    public IObservableScalarQuery<KeyValuePair<TKey, TValue>> ObserveLastOrDefault()
    {
        using var call = OwedInterrupts.ThrowFree(query, "a make");
        return query.ObserveLastOrDefault();
    }

    public IObservableScalarQuery<KeyValuePair<TKey, TValue>> ObserveLastOrDefault(Expression<Func<TKey, TValue, bool>> predicate)
    {
        using var call = OwedInterrupts.ThrowFree(query, "a make");
        return query.ObserveLastOrDefault(predicate);
    }

    public IObservableScalarQuery<KeyValuePair<TKey, TValue>> ObserveLastOrDefault(IComparer<TKey> comparer)
    {
        using var call = OwedInterrupts.ThrowFree(query, "a make");
        return query.ObserveLastOrDefault(comparer);
    }

    public IObservableScalarQuery<KeyValuePair<TKey, TValue>> ObserveLastOrDefault(Expression<Func<TKey, TValue, bool>> predicate, IComparer<TKey> comparer)
    {
        using var call = OwedInterrupts.ThrowFree(query, "a make");
        return query.ObserveLastOrDefault(predicate, comparer);
    }

    public IObservableScalarQuery<TValue> ObserveMax()
    {
        using var call = OwedInterrupts.ThrowFree(query, "a make");
        return query.ObserveMax();
    }

    public IObservableScalarQuery<TResult> ObserveMax<TResult>(Expression<Func<TKey, TValue, TResult>> selector)
    {
        using var call = OwedInterrupts.ThrowFree(query, "a make");
        return query.ObserveMax<TResult>(selector);
    }

    public IObservableScalarQuery<TValue> ObserveMin()
    {
        using var call = OwedInterrupts.ThrowFree(query, "a make");
        return query.ObserveMin();
    }

    public IObservableScalarQuery<TResult> ObserveMin<TResult>(Expression<Func<TKey, TValue, TResult>> selector)
    {
        using var call = OwedInterrupts.ThrowFree(query, "a make");
        return query.ObserveMin<TResult>(selector);
    }

    public IObservableDictionaryQuery<TKey, TResult> ObserveOfType<TResult>()
    {
        using var call = OwedInterrupts.ThrowFree(query, "a make");
        return query.ObserveOfType<TResult>();
    }

    public IObservableDictionaryQuery<TResultKey, TResultValue> ObserveSelect<TResultKey, TResultValue>(Expression<Func<TKey, TValue, TResultKey>> keySelector, Expression<Func<TKey, TValue, TResultValue>> valueSelector) where TResultKey : notnull
    {
        using var call = OwedInterrupts.ThrowFree(query, "a make");
        return query.ObserveSelect<TResultKey, TResultValue>(keySelector, valueSelector);
    }

    public IObservableDictionaryQuery<TResultKey, TResultValue> ObserveSelect<TResultKey, TResultValue>(Expression<Func<TKey, TValue, TResultKey>> keySelector, Expression<Func<TKey, TValue, TResultValue>> valueSelector, IEqualityComparer<TResultKey> equalityComparer) where TResultKey : notnull
    {
        using var call = OwedInterrupts.ThrowFree(query, "a make");
        return query.ObserveSelect<TResultKey, TResultValue>(keySelector, valueSelector, equalityComparer);
    }

    public IObservableScalarQuery<KeyValuePair<TKey, TValue>> ObserveSingle()
    {
        using var call = OwedInterrupts.ThrowFree(query, "a make");
        return query.ObserveSingle();
    }

    public IObservableScalarQuery<KeyValuePair<TKey, TValue>> ObserveSingle(Expression<Func<TKey, TValue, bool>> predicate)
    {
        using var call = OwedInterrupts.ThrowFree(query, "a make");
        return query.ObserveSingle(predicate);
    }

    public IObservableScalarQuery<KeyValuePair<TKey, TValue>> ObserveSingleOrDefault()
    {
        using var call = OwedInterrupts.ThrowFree(query, "a make");
        return query.ObserveSingleOrDefault();
    }

    public IObservableScalarQuery<KeyValuePair<TKey, TValue>> ObserveSingleOrDefault(Expression<Func<TKey, TValue, bool>> predicate)
    {
        using var call = OwedInterrupts.ThrowFree(query, "a make");
        return query.ObserveSingleOrDefault(predicate);
    }

    public IObservableScalarQuery<TValue> ObserveSum()
    {
        using var call = OwedInterrupts.ThrowFree(query, "a make");
        return query.ObserveSum();
    }

    public IObservableScalarQuery<TResult> ObserveSum<TResult>(Expression<Func<TKey, TValue, TResult>> selector)
    {
        using var call = OwedInterrupts.ThrowFree(query, "a make");
        return query.ObserveSum<TResult>(selector);
    }

    public IObservableCollectionQuery<TValue> ObserveToCollection()
    {
        using var call = OwedInterrupts.ThrowFree(query, "a make");
        return query.ObserveToCollection();
    }

    public IObservableCollectionQuery<TElement> ObserveToCollection<TElement>(Expression<Func<TKey, TValue, TElement>> selector)
    {
        using var call = OwedInterrupts.ThrowFree(query, "a make");
        return query.ObserveToCollection<TElement>(selector);
    }

    public IObservableDictionaryQuery<TKey, TValue> ObserveUsingSynchronizationContext(SynchronizationContext synchronizationContext)
    {
        using var call = OwedInterrupts.ThrowFree(query, "a make");
        return query.ObserveUsingSynchronizationContext(synchronizationContext);
    }

    public IObservableDictionaryQuery<TKey, TValue> ObserveUsingSynchronizationContextEventually(SynchronizationContext synchronizationContext)
    {
        using var call = OwedInterrupts.ThrowFree(query, "a make");
        return query.ObserveUsingSynchronizationContextEventually(synchronizationContext);
    }

    public IObservableScalarQuery<TValue> ObserveValueFor(TKey key)
    {
        using var call = OwedInterrupts.ThrowFree(query, "a make");
        return query.ObserveValueFor(key);
    }

    public IObservableScalarQuery<TValue> ObserveValueForOrDefault(TKey key)
    {
        using var call = OwedInterrupts.ThrowFree(query, "a make");
        return query.ObserveValueForOrDefault(key);
    }

    public IObservableDictionaryQuery<TKey, TValue> ObserveWhere(Expression<Func<TKey, TValue, bool>> predicate)
    {
        using var call = OwedInterrupts.ThrowFree(query, "a make");
        return query.ObserveWhere(predicate);
    }

    public int Count
    {
        get
        {
            using var call = OwedInterrupts.MayThrow(query, "a read");
            return call.Done(Read.Count);
        }
    }

    public Exception? OperationFault
    {
        get
        {
            using var call = OwedInterrupts.MayThrow(query, "a read");
            return call.Done(Read.OperationFault);
        }
    }
}
