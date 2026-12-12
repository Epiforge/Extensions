namespace Epiforge.Extensions.Expressions.Observable.Query;

class ScopedObservableDictionaryQuery<TKey, TValue> :
    IObservableDictionaryQuery<TKey, TValue>,
    IObservableQueryDependent
    where TKey : notnull
{
    internal ScopedObservableDictionaryQuery(ObservableDictionaryQuery<TKey, TValue> query)
    {
        ArgumentNullException.ThrowIfNull(query);
        this.query = query;
    }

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
            using (ObservedLock.Enter(ChangeAccess, query, LockKind.Subscription))
            {
                if (propertyChanged is null)
                    return;
                EventHandlers.Remove(ref propertyChanged, value);
                StopListeningWithAccess();
            }
        }
    }

    public event PropertyChangingEventHandler? PropertyChanging
    {
        add
        {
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
            using (ObservedLock.Enter(ChangeAccess, query, LockKind.Subscription))
            {
                if (propertyChanging is null)
                    return;
                EventHandlers.Remove(ref propertyChanging, value);
                StopListeningWithAccess();
            }
        }
    }

    public event NotifyCollectionChangedEventHandler? CollectionChanged
    {
        add
        {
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
            using (ObservedLock.Enter(ChangeAccess, query, LockKind.Subscription))
            {
                if (collectionChanged is null)
                    return;
                EventHandlers.Remove(ref collectionChanged, value);
                if (collectionChanged is null)
                    query.EndHandleObservation(ObservableDictionaryChangeObservation.Collection);
                StopListeningWithAccess();
            }
        }
    }

    public event EventHandler<NotifyDictionaryChangedEventArgs<TKey, TValue>>? DictionaryChanged
    {
        add
        {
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
            using (ObservedLock.Enter(ChangeAccess, query, LockKind.Subscription))
            {
                if (dictionaryChanged is null)
                    return;
                EventHandlers.Remove(ref dictionaryChanged, value);
                if (dictionaryChanged is null)
                    query.EndHandleObservation(ObservableDictionaryChangeObservation.Dictionary);
                StopListeningWithAccess();
            }
        }
    }

    event EventHandler<NotifyDictionaryChangedEventArgs<object?, object?>>? INotifyDictionaryChanged.DictionaryChanged
    {
        add
        {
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
            using (ObservedLock.Enter(ChangeAccess, query, LockKind.Subscription))
            {
                if (boxedDictionaryChanged is null)
                    return;
                EventHandlers.Remove(ref boxedDictionaryChanged, value);
                if (boxedDictionaryChanged is null)
                    query.EndHandleObservation(ObservableDictionaryChangeObservation.BoxedDictionary);
                StopListeningWithAccess();
            }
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
        var e = EventArgs.Empty;
        ExceptionDispatchInfo? thrown = null;
        try
        {
            EventHandlers.Raise(Volatile.Read(ref disposingHandlers), this, e);
        }
        catch (Exception ex)
        {
            thrown = ExceptionDispatchInfo.Capture(ex);
        }
        if (Volatile.Read(ref changeAccess) is { } access)
            try
            {
                using (ObservedLock.Enter(access, query, LockKind.Subscription))
                    DetachWithAccess();
            }
            catch (Exception ex)
            {
                thrown ??= ExceptionDispatchInfo.Capture(ex);
            }
        try
        {
            query.Release();
        }
        catch (Exception ex)
        {
            thrown ??= ExceptionDispatchInfo.Capture(ex);
        }
        try
        {
            EventHandlers.Raise(Volatile.Read(ref disposedHandlers), this, e);
        }
        catch (Exception ex)
        {
            thrown ??= ExceptionDispatchInfo.Capture(ex);
        }
        thrown?.Throw();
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

    void IObservableQueryDependent.OnDependencyCollectionChanged(ObservableQuerySubscription subscription, NotifyCollectionChangedEventArgs e) =>
        EventHandlers.Raise(Volatile.Read(ref collectionChanged), this, e);

    void IObservableQueryDependent.OnDependencyDictionaryChanged(ObservableQuerySubscription subscription, object e) =>
        EventHandlers.Raise(Volatile.Read(ref dictionaryChanged), this, (NotifyDictionaryChangedEventArgs<TKey, TValue>)e);

    void IObservableQueryDependent.OnDependencyDictionaryChangedBoxed(ObservableQuerySubscription subscription, NotifyDictionaryChangedEventArgs<object?, object?> e) =>
        EventHandlers.Raise(Volatile.Read(ref boxedDictionaryChanged), this, e);

    void IObservableQueryDependent.OnDependencyPropertyChanged(ObservableQuerySubscription subscription, PropertyChangedEventArgs e) =>
        EventHandlers.Raise(Volatile.Read(ref propertyChanged), this, e);

    void IObservableQueryDependent.OnDependencyPropertyChanging(ObservableQuerySubscription subscription, PropertyChangingEventArgs e) =>
        EventHandlers.Raise(Volatile.Read(ref propertyChanging), this, e);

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

    public override string ToString() =>
        query.ToString() ?? string.Empty;

    public bool IsReadOnly =>
        query.IsReadOnly;

    public bool IsSynchronized =>
        query.IsSynchronized;

    public object SyncRoot =>
        query.SyncRoot;

    public IEnumerable<TKey> Keys =>
        query.Keys;

    public IEnumerable<TValue> Values =>
        query.Values;

    public bool ContainsKey(TKey key) =>
        query.ContainsKey(key);

    public void CopyTo(KeyValuePair<TKey, TValue>[] array, int arrayIndex) =>
        query.CopyTo(array, arrayIndex);

    public IEnumerator<KeyValuePair<TKey, TValue>> GetEnumerator() =>
        query.GetEnumerator();

    public IReadOnlyList<KeyValuePair<TKey, TValue>> GetRange(IEnumerable<TKey> keys) =>
        query.GetRange(keys);

    public bool TryGetValue(TKey key, out TValue value) =>
        query.TryGetValue(key, out value);

    public TValue this[TKey key] =>
        query[key];

    TValue IDictionary<TKey, TValue>.this[TKey key]
    {
        get => ((IDictionary<TKey, TValue>)query)[key];
        set => ((IDictionary<TKey, TValue>)query)[key] = value;
    }

    ICollection<TKey> IDictionary<TKey, TValue>.Keys =>
        ((IDictionary<TKey, TValue>)query).Keys;

    ICollection<TValue> IDictionary<TKey, TValue>.Values =>
        ((IDictionary<TKey, TValue>)query).Values;

    IEnumerator IEnumerable.GetEnumerator() =>
        ((IEnumerable)query).GetEnumerator();

    void IDictionary<TKey, TValue>.Add(TKey key, TValue value) =>
        ((IDictionary<TKey, TValue>)query).Add(key, value);

    void ICollection<KeyValuePair<TKey, TValue>>.Add(KeyValuePair<TKey, TValue> item) =>
        ((ICollection<KeyValuePair<TKey, TValue>>)query).Add(item);

    void ICollection<KeyValuePair<TKey, TValue>>.Clear() =>
        ((ICollection<KeyValuePair<TKey, TValue>>)query).Clear();

    bool ICollection<KeyValuePair<TKey, TValue>>.Contains(KeyValuePair<TKey, TValue> item) =>
        ((ICollection<KeyValuePair<TKey, TValue>>)query).Contains(item);

    bool IDictionary<TKey, TValue>.Remove(TKey key) =>
        ((IDictionary<TKey, TValue>)query).Remove(key);

    bool ICollection<KeyValuePair<TKey, TValue>>.Remove(KeyValuePair<TKey, TValue> item) =>
        ((ICollection<KeyValuePair<TKey, TValue>>)query).Remove(item);

    public IObservableScalarQuery<TResult> ObserveAggregate<TAccumulate, TResult>(Func<TAccumulate> seedFactory, Func<TAccumulate, TKey, TValue, TAccumulate> func, Func<TAccumulate, TResult> resultSelector) =>
        query.ObserveAggregate<TAccumulate, TResult>(seedFactory, func, resultSelector);

    public IObservableScalarQuery<bool> ObserveAll(Expression<Func<TKey, TValue, bool>> predicate) =>
        query.ObserveAll(predicate);

    public IObservableScalarQuery<bool> ObserveAny() =>
        query.ObserveAny();

    public IObservableScalarQuery<bool> ObserveAny(Expression<Func<TKey, TValue, bool>> predicate) =>
        query.ObserveAny(predicate);

    public IObservableScalarQuery<TValue> ObserveAverage() =>
        query.ObserveAverage();

    public IObservableScalarQuery<TResult> ObserveAverage<TResult>(Expression<Func<TKey, TValue, TResult>> selector) =>
        query.ObserveAverage<TResult>(selector);

    public IObservableDictionaryQuery<TKey, TResult> ObserveCast<TResult>() =>
        query.ObserveCast<TResult>();

    public IObservableDictionaryQuery<TKey, TValue> ObserveConcurrently() =>
        query.ObserveConcurrently();

    public IObservableScalarQuery<int> ObserveCount() =>
        query.ObserveCount();

    public IObservableScalarQuery<int> ObserveCount(Expression<Func<TKey, TValue, bool>> predicate) =>
        query.ObserveCount(predicate);

    public IObservableScalarQuery<KeyValuePair<TKey, TValue>> ObserveFirst() =>
        query.ObserveFirst();

    public IObservableScalarQuery<KeyValuePair<TKey, TValue>> ObserveFirst(Expression<Func<TKey, TValue, bool>> predicate) =>
        query.ObserveFirst(predicate);

    public IObservableScalarQuery<KeyValuePair<TKey, TValue>> ObserveFirst(IComparer<TKey> comparer) =>
        query.ObserveFirst(comparer);

    public IObservableScalarQuery<KeyValuePair<TKey, TValue>> ObserveFirst(Expression<Func<TKey, TValue, bool>> predicate, IComparer<TKey> comparer) =>
        query.ObserveFirst(predicate, comparer);

    public IObservableScalarQuery<KeyValuePair<TKey, TValue>> ObserveFirstOrDefault() =>
        query.ObserveFirstOrDefault();

    public IObservableScalarQuery<KeyValuePair<TKey, TValue>> ObserveFirstOrDefault(Expression<Func<TKey, TValue, bool>> predicate) =>
        query.ObserveFirstOrDefault(predicate);

    public IObservableScalarQuery<KeyValuePair<TKey, TValue>> ObserveFirstOrDefault(IComparer<TKey> comparer) =>
        query.ObserveFirstOrDefault(comparer);

    public IObservableScalarQuery<KeyValuePair<TKey, TValue>> ObserveFirstOrDefault(Expression<Func<TKey, TValue, bool>> predicate, IComparer<TKey> comparer) =>
        query.ObserveFirstOrDefault(predicate, comparer);

    public IObservableScalarQuery<KeyValuePair<TKey, TValue>> ObserveLast() =>
        query.ObserveLast();

    public IObservableScalarQuery<KeyValuePair<TKey, TValue>> ObserveLast(Expression<Func<TKey, TValue, bool>> predicate) =>
        query.ObserveLast(predicate);

    public IObservableScalarQuery<KeyValuePair<TKey, TValue>> ObserveLast(IComparer<TKey> comparer) =>
        query.ObserveLast(comparer);

    public IObservableScalarQuery<KeyValuePair<TKey, TValue>> ObserveLast(Expression<Func<TKey, TValue, bool>> predicate, IComparer<TKey> comparer) =>
        query.ObserveLast(predicate, comparer);

    public IObservableScalarQuery<KeyValuePair<TKey, TValue>> ObserveLastOrDefault() =>
        query.ObserveLastOrDefault();

    public IObservableScalarQuery<KeyValuePair<TKey, TValue>> ObserveLastOrDefault(Expression<Func<TKey, TValue, bool>> predicate) =>
        query.ObserveLastOrDefault(predicate);

    public IObservableScalarQuery<KeyValuePair<TKey, TValue>> ObserveLastOrDefault(IComparer<TKey> comparer) =>
        query.ObserveLastOrDefault(comparer);

    public IObservableScalarQuery<KeyValuePair<TKey, TValue>> ObserveLastOrDefault(Expression<Func<TKey, TValue, bool>> predicate, IComparer<TKey> comparer) =>
        query.ObserveLastOrDefault(predicate, comparer);

    public IObservableScalarQuery<TValue> ObserveMax() =>
        query.ObserveMax();

    public IObservableScalarQuery<TResult> ObserveMax<TResult>(Expression<Func<TKey, TValue, TResult>> selector) =>
        query.ObserveMax<TResult>(selector);

    public IObservableScalarQuery<TValue> ObserveMin() =>
        query.ObserveMin();

    public IObservableScalarQuery<TResult> ObserveMin<TResult>(Expression<Func<TKey, TValue, TResult>> selector) =>
        query.ObserveMin<TResult>(selector);

    public IObservableDictionaryQuery<TKey, TResult> ObserveOfType<TResult>() =>
        query.ObserveOfType<TResult>();

    public IObservableDictionaryQuery<TResultKey, TResultValue> ObserveSelect<TResultKey, TResultValue>(Expression<Func<TKey, TValue, TResultKey>> keySelector, Expression<Func<TKey, TValue, TResultValue>> valueSelector) where TResultKey : notnull =>
        query.ObserveSelect<TResultKey, TResultValue>(keySelector, valueSelector);

    public IObservableDictionaryQuery<TResultKey, TResultValue> ObserveSelect<TResultKey, TResultValue>(Expression<Func<TKey, TValue, TResultKey>> keySelector, Expression<Func<TKey, TValue, TResultValue>> valueSelector, IEqualityComparer<TResultKey> equalityComparer) where TResultKey : notnull =>
        query.ObserveSelect<TResultKey, TResultValue>(keySelector, valueSelector, equalityComparer);

    public IObservableScalarQuery<KeyValuePair<TKey, TValue>> ObserveSingle() =>
        query.ObserveSingle();

    public IObservableScalarQuery<KeyValuePair<TKey, TValue>> ObserveSingle(Expression<Func<TKey, TValue, bool>> predicate) =>
        query.ObserveSingle(predicate);

    public IObservableScalarQuery<KeyValuePair<TKey, TValue>> ObserveSingleOrDefault() =>
        query.ObserveSingleOrDefault();

    public IObservableScalarQuery<KeyValuePair<TKey, TValue>> ObserveSingleOrDefault(Expression<Func<TKey, TValue, bool>> predicate) =>
        query.ObserveSingleOrDefault(predicate);

    public IObservableScalarQuery<TValue> ObserveSum() =>
        query.ObserveSum();

    public IObservableScalarQuery<TResult> ObserveSum<TResult>(Expression<Func<TKey, TValue, TResult>> selector) =>
        query.ObserveSum<TResult>(selector);

    public IObservableCollectionQuery<TValue> ObserveToCollection() =>
        query.ObserveToCollection();

    public IObservableCollectionQuery<TElement> ObserveToCollection<TElement>(Expression<Func<TKey, TValue, TElement>> selector) =>
        query.ObserveToCollection<TElement>(selector);

    public IObservableDictionaryQuery<TKey, TValue> ObserveUsingSynchronizationContext(SynchronizationContext synchronizationContext) =>
        query.ObserveUsingSynchronizationContext(synchronizationContext);

    public IObservableDictionaryQuery<TKey, TValue> ObserveUsingSynchronizationContextEventually(SynchronizationContext synchronizationContext) =>
        query.ObserveUsingSynchronizationContextEventually(synchronizationContext);

    public IObservableScalarQuery<TValue> ObserveValueFor(TKey key) =>
        query.ObserveValueFor(key);

    public IObservableScalarQuery<TValue> ObserveValueForOrDefault(TKey key) =>
        query.ObserveValueForOrDefault(key);

    public IObservableDictionaryQuery<TKey, TValue> ObserveWhere(Expression<Func<TKey, TValue, bool>> predicate) =>
        query.ObserveWhere(predicate);

    public int Count =>
        query.Count;

    public Exception? OperationFault =>
        query.OperationFault;
}
