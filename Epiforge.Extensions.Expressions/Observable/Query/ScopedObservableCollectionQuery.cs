namespace Epiforge.Extensions.Expressions.Observable.Query;

class ScopedObservableCollectionQuery<TElement> :
    IObservableCollectionQuery<TElement>,
    IObservableQueryDependent
{
    internal ScopedObservableCollectionQuery(ObservableCollectionQuery<TElement> query)
    {
        ArgumentNullException.ThrowIfNull(query);
        this.query = query;
    }

#if IS_NET_9_0_OR_GREATER
    Lock? changeAccess;
#else
    object? changeAccess;
#endif
    NotifyCollectionChangedEventHandler[]? collectionChanged;
    EventHandler[]? disposedHandlers;
    EventHandler[]? disposingHandlers;
    PropertyChangedEventHandler[]? propertyChanged;
    PropertyChangingEventHandler[]? propertyChanging;
    internal readonly ObservableCollectionQuery<TElement> query;
    ObservableQuerySubscription? querySubscription;
    int disposed;

    /// <summary>
    /// Gets the lock guarding this wrapper's subscriptions to its query, created by whichever subscription first needs it, so that a wrapper nothing subscribes to allocates none
    /// </summary>
#if IS_NET_9_0_OR_GREATER
    private protected Lock ChangeAccess
#else
    private protected object ChangeAccess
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
                ListenWithAccess();
                if (collectionChanged is null)
                    query.SetObservesChanges(querySubscription!, true);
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
                    query.SetObservesChanges(querySubscription!, false);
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

    public virtual void Dispose()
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
    private protected virtual void DetachWithAccess()
    {
        collectionChanged = null;
        propertyChanged = null;
        propertyChanging = null;
        StopListeningWithAccess();
    }

    /// <summary>
    /// Determines whether any handler is subscribed to this wrapper, with its lock held, which a wrapper of a query with events of its own extends to count them
    /// </summary>
    private protected virtual bool IsListenedToWithAccess =>
        collectionChanged is not null || propertyChanged is not null || propertyChanging is not null;

    void IObservableQueryDependent.OnDependencyCollectionChanged(ObservableQuerySubscription subscription, NotifyCollectionChangedEventArgs e) =>
        EventHandlers.Raise(Volatile.Read(ref collectionChanged), this, e);

    void IObservableQueryDependent.OnDependencyPropertyChanged(ObservableQuerySubscription subscription, PropertyChangedEventArgs e) =>
        EventHandlers.Raise(Volatile.Read(ref propertyChanged), this, e);

    void IObservableQueryDependent.OnDependencyPropertyChanging(ObservableQuerySubscription subscription, PropertyChangingEventArgs e) =>
        EventHandlers.Raise(Volatile.Read(ref propertyChanging), this, e);

    /// <summary>
    /// Has this wrapper told of its query's changes from here on, with its lock held, which it is for as long as any handler is subscribed to it
    /// </summary>
    private protected void ListenWithAccess() =>
        querySubscription ??= query.SubscribeHandle(this, false);

    /// <summary>
    /// Has this wrapper told of its query's changes no longer, with its lock held, once no handler is subscribed to it
    /// </summary>
    private protected void StopListeningWithAccess()
    {
        if (querySubscription is not { } subscription || IsListenedToWithAccess)
            return;
        query.UnsubscribeDependent(subscription);
        querySubscription = null;
    }

    public override string ToString() =>
        query.ToString() ?? string.Empty;

    public bool IsSynchronized =>
        query.IsSynchronized;

    public object SyncRoot =>
        query.SyncRoot;

    public bool Contains(TElement item) =>
        query.Contains(item);

    public void CopyTo(Array array, int index) =>
        query.CopyTo(array, index);

    public void CopyTo(TElement[] array, int arrayIndex) =>
        query.CopyTo(array, arrayIndex);

    public IEnumerator<TElement> GetEnumerator() =>
        query.GetEnumerator();

    public int IndexOf(TElement item) =>
        query.IndexOf(item);

    object? IList.this[int index]
    {
        get => ((IList)query)[index];
        set => ((IList)query)[index] = value;
    }

    TElement IList<TElement>.this[int index]
    {
        get => ((IList<TElement>)query)[index];
        set => ((IList<TElement>)query)[index] = value;
    }

    int ICollection.Count =>
        query.Count;

    int IReadOnlyCollection<TElement>.Count =>
        query.Count;

    bool IList.IsFixedSize =>
        ((IList)query).IsFixedSize;

    bool IList.IsReadOnly =>
        ((IList)query).IsReadOnly;

    bool ICollection<TElement>.IsReadOnly =>
        ((ICollection<TElement>)query).IsReadOnly;

    bool IList.Contains(object? value) =>
        ((IList)query).Contains(value);

    IEnumerator IEnumerable.GetEnumerator() =>
        ((IEnumerable)query).GetEnumerator();

    int IList.IndexOf(object? value) =>
        ((IList)query).IndexOf(value);

    int IList.Add(object? value) =>
        ((IList)query).Add(value);

    void ICollection<TElement>.Add(TElement item) =>
        ((ICollection<TElement>)query).Add(item);

    void IList.Clear() =>
        ((IList)query).Clear();

    void ICollection<TElement>.Clear() =>
        ((ICollection<TElement>)query).Clear();

    void IList.Insert(int index, object? value) =>
        ((IList)query).Insert(index, value);

    void IList<TElement>.Insert(int index, TElement item) =>
        ((IList<TElement>)query).Insert(index, item);

    void IList.Remove(object? value) =>
        ((IList)query).Remove(value);

    bool ICollection<TElement>.Remove(TElement item) =>
        ((ICollection<TElement>)query).Remove(item);

    void IList.RemoveAt(int index) =>
        ((IList)query).RemoveAt(index);

    void IList<TElement>.RemoveAt(int index) =>
        ((IList<TElement>)query).RemoveAt(index);

    public IObservableScalarQuery<TResult> ObserveAggregate<TAccumulate, TResult>(Func<TAccumulate> seedFactory, Func<TAccumulate, TElement, TAccumulate> func, Func<TAccumulate, TResult> resultSelector) =>
        query.ObserveAggregate<TAccumulate, TResult>(seedFactory, func, resultSelector);

    public IObservableScalarQuery<bool> ObserveAll(Expression<Func<TElement, bool>> predicate) =>
        query.ObserveAll(predicate);

    public IObservableScalarQuery<bool> ObserveAny() =>
        query.ObserveAny();

    public IObservableScalarQuery<bool> ObserveAny(Expression<Func<TElement, bool>> predicate) =>
        query.ObserveAny(predicate);

    public IObservableCollectionQuery<TElement> ObserveAppend(TElement element) =>
        query.ObserveAppend(element);

    public IObservableScalarQuery<TElement> ObserveAverage() =>
        query.ObserveAverage();

    public IObservableScalarQuery<TResult> ObserveAverage<TResult>(Expression<Func<TElement, TResult>> selector) =>
        query.ObserveAverage<TResult>(selector);

    public IObservableCollectionQuery<TResult> ObserveCast<TResult>() =>
        query.ObserveCast<TResult>();

    public IObservableCollectionQuery<TElement> ObserveConcat(IObservableCollectionQuery<TElement> second) =>
        query.ObserveConcat(second);

    public IObservableScalarQuery<int> ObserveCount() =>
        query.ObserveCount();

    public IObservableScalarQuery<int> ObserveCount(Expression<Func<TElement, bool>> predicate) =>
        query.ObserveCount(predicate);

    public IObservableCollectionQuery<TElement> ObserveDistinct() =>
        query.ObserveDistinct();

    public IObservableCollectionQuery<TElement> ObserveDistinct(IEqualityComparer<TElement> comparer) =>
        query.ObserveDistinct(comparer);

    public IObservableScalarQuery<TElement> ObserveElementAt(int index) =>
        query.ObserveElementAt(index);

    public IObservableScalarQuery<TElement> ObserveElementAt(Func<int, int> indexForCount) =>
        query.ObserveElementAt(indexForCount);

    public IObservableScalarQuery<TElement> ObserveElementAtOrDefault(int index) =>
        query.ObserveElementAtOrDefault(index);

    public IObservableScalarQuery<TElement> ObserveFirst() =>
        query.ObserveFirst();

    public IObservableScalarQuery<TElement> ObserveFirst(Expression<Func<TElement, bool>> predicate) =>
        query.ObserveFirst(predicate);

    public IObservableScalarQuery<TElement> ObserveFirstOrDefault() =>
        query.ObserveFirstOrDefault();

    public IObservableScalarQuery<TElement> ObserveFirstOrDefault(Expression<Func<TElement, bool>> predicate) =>
        query.ObserveFirstOrDefault(predicate);

    public IObservableCollectionQuery<TElement> ObserveIndividualChanges() =>
        query.ObserveIndividualChanges();

    public IObservableCollectionQuery<IObservableGrouping<TKey, TElement>> ObserveGroupBy<TKey>(Expression<Func<TElement, TKey>> keySelector) =>
        query.ObserveGroupBy<TKey>(keySelector);

    public IObservableCollectionQuery<IObservableGrouping<TKey, TElement>> ObserveGroupBy<TKey>(Expression<Func<TElement, TKey>> keySelector, IEqualityComparer<TKey> keyEqualityComparer) =>
        query.ObserveGroupBy<TKey>(keySelector, keyEqualityComparer);

    public IObservableScalarQuery<TElement> ObserveLast() =>
        query.ObserveLast();

    public IObservableScalarQuery<TElement> ObserveLast(Expression<Func<TElement, bool>> predicate) =>
        query.ObserveLast(predicate);

    public IObservableScalarQuery<TElement> ObserveLastOrDefault() =>
        query.ObserveLastOrDefault();

    public IObservableScalarQuery<TElement> ObserveLastOrDefault(Expression<Func<TElement, bool>> predicate) =>
        query.ObserveLastOrDefault(predicate);

    public IObservableScalarQuery<TElement> ObserveMax() =>
        query.ObserveMax();

    public IObservableScalarQuery<TElement> ObserveMax(IComparer<TElement> comparer) =>
        query.ObserveMax(comparer);

    public IObservableScalarQuery<TResult> ObserveMax<TResult>(Expression<Func<TElement, TResult>> selector) =>
        query.ObserveMax<TResult>(selector);

    public IObservableScalarQuery<TResult> ObserveMax<TResult>(Expression<Func<TElement, TResult>> selector, IComparer<TResult> comparer) =>
        query.ObserveMax<TResult>(selector, comparer);

    public IObservableScalarQuery<TElement> ObserveMaxBy<TKey>(Expression<Func<TElement, TKey>> keySelector) =>
        query.ObserveMaxBy<TKey>(keySelector);

    public IObservableScalarQuery<TElement> ObserveMaxBy<TKey>(Expression<Func<TElement, TKey>> keySelector, IComparer<TKey> comparer) =>
        query.ObserveMaxBy<TKey>(keySelector, comparer);

    public IObservableScalarQuery<TElement> ObserveMin() =>
        query.ObserveMin();

    public IObservableScalarQuery<TElement> ObserveMin(IComparer<TElement> comparer) =>
        query.ObserveMin(comparer);

    public IObservableScalarQuery<TResult> ObserveMin<TResult>(Expression<Func<TElement, TResult>> selector) =>
        query.ObserveMin<TResult>(selector);

    public IObservableScalarQuery<TResult> ObserveMin<TResult>(Expression<Func<TElement, TResult>> selector, IComparer<TResult> comparer) =>
        query.ObserveMin<TResult>(selector, comparer);

    public IObservableScalarQuery<TElement> ObserveMinBy<TKey>(Expression<Func<TElement, TKey>> keySelector) =>
        query.ObserveMinBy<TKey>(keySelector);

    public IObservableScalarQuery<TElement> ObserveMinBy<TKey>(Expression<Func<TElement, TKey>> keySelector, IComparer<TKey> comparer) =>
        query.ObserveMinBy<TKey>(keySelector, comparer);

    public IObservableCollectionQuery<TResult> ObserveOfType<TResult>() =>
        query.ObserveOfType<TResult>();

    public IObservableCollectionQuery<TElement> ObserveOrderBy(Expression<Func<TElement, IComparable>> selector) =>
        query.ObserveOrderBy(selector);

    public IObservableCollectionQuery<TElement> ObserveOrderBy(Expression<Func<TElement, IComparable>> selector, bool isDescending) =>
        query.ObserveOrderBy(selector, isDescending);

    public IObservableCollectionQuery<TElement> ObserveOrderBy(params (Expression<Func<TElement, IComparable>> selector, bool isDescending)[] selectorsAndDirections) =>
        query.ObserveOrderBy(selectorsAndDirections);

    public IObservableCollectionQuery<TElement> ObservePrepend(TElement element) =>
        query.ObservePrepend(element);

    public IObservableScalarQuery<(int Ahead, int Tied)> ObserveRank(TElement element, Expression<Func<TElement, IComparable>> selector, bool isDescending) =>
        query.ObserveRank(element, selector, isDescending);

    public IObservableScalarQuery<(int Ahead, int Tied)> ObserveRank(TElement element, params (Expression<Func<TElement, IComparable>> selector, bool isDescending)[] selectorsAndDirections) =>
        query.ObserveRank(element, selectorsAndDirections);

    public IObservableCollectionQuery<TResult> ObserveSelect<TResult>(Expression<Func<TElement, TResult>> selector) =>
        query.ObserveSelect<TResult>(selector);

    public IObservableCollectionQuery<TResult> ObserveSelectMany<TResult>(Expression<Func<TElement, IEnumerable<TResult>>> selector) =>
        query.ObserveSelectMany<TResult>(selector);

    public IObservableScalarQuery<TElement> ObserveSingle() =>
        query.ObserveSingle();

    public IObservableScalarQuery<TElement> ObserveSingle(Expression<Func<TElement, bool>> predicate) =>
        query.ObserveSingle(predicate);

    public IObservableScalarQuery<TElement> ObserveSingleOrDefault() =>
        query.ObserveSingleOrDefault();

    public IObservableScalarQuery<TElement> ObserveSingleOrDefault(Expression<Func<TElement, bool>> predicate) =>
        query.ObserveSingleOrDefault(predicate);

    public IObservableCollectionQuery<TElement> ObserveSkip(int count) =>
        query.ObserveSkip(count);

    public IObservableCollectionQuery<TElement> ObserveSlice(Range range) =>
        query.ObserveSlice(range);

    public IObservableScalarQuery<TElement> ObserveSum() =>
        query.ObserveSum();

    public IObservableScalarQuery<TResult> ObserveSum<TResult>(Expression<Func<TElement, TResult>> selector) =>
        query.ObserveSum<TResult>(selector);

    public IObservableCollectionQuery<TElement> ObserveTake(int count) =>
        query.ObserveTake(count);

    public IObservableDictionaryQuery<TKey, TElement> ObserveToDictionary<TKey>(Expression<Func<TElement, TKey>> keySelector) where TKey : notnull =>
        query.ObserveToDictionary<TKey>(keySelector);

    public IObservableDictionaryQuery<TKey, TElement> ObserveToDictionary<TKey>(Expression<Func<TElement, TKey>> keySelector, IEqualityComparer<TKey> equalityComparer) where TKey : notnull =>
        query.ObserveToDictionary<TKey>(keySelector, equalityComparer);

    public IObservableDictionaryQuery<TKey, TValue> ObserveToDictionary<TKey, TValue>(Expression<Func<TElement, TKey>> keySelector, Expression<Func<TElement, TValue>> valueSelector) where TKey : notnull =>
        query.ObserveToDictionary<TKey, TValue>(keySelector, valueSelector);

    public IObservableDictionaryQuery<TKey, TValue> ObserveToDictionary<TKey, TValue>(Expression<Func<TElement, TKey>> keySelector, Expression<Func<TElement, TValue>> valueSelector, IEqualityComparer<TKey> equalityComparer) where TKey : notnull =>
        query.ObserveToDictionary<TKey, TValue>(keySelector, valueSelector, equalityComparer);

    public IObservableLookupQuery<TKey, TElement> ObserveToLookup<TKey>(Expression<Func<TElement, TKey>> keySelector) where TKey : notnull =>
        query.ObserveToLookup<TKey>(keySelector);

    public IObservableLookupQuery<TKey, TElement> ObserveToLookup<TKey>(Expression<Func<TElement, TKey>> keySelector, IEqualityComparer<TKey> keyEqualityComparer) where TKey : notnull =>
        query.ObserveToLookup<TKey>(keySelector, keyEqualityComparer);

    public IObservableCollectionQuery<TElement> ObserveUsingSynchronizationCallback(object context, CollectionSynchronizationCallback synchronizationCallback) =>
        query.ObserveUsingSynchronizationCallback(context, synchronizationCallback);

    public IObservableCollectionQuery<TElement> ObserveUsingSynchronizationCallbackEventually(object context, CollectionSynchronizationCallback synchronizationCallback) =>
        query.ObserveUsingSynchronizationCallbackEventually(context, synchronizationCallback);

    public IObservableCollectionQuery<TElement> ObserveUsingSynchronizationContext(SynchronizationContext synchronizationContext) =>
        query.ObserveUsingSynchronizationContext(synchronizationContext);

    public IObservableCollectionQuery<TElement> ObserveUsingSynchronizationContextEventually(SynchronizationContext synchronizationContext) =>
        query.ObserveUsingSynchronizationContextEventually(synchronizationContext);

    public IObservableCollectionQuery<TElement> ObserveUsingSyncRoot(object lockObject) =>
        query.ObserveUsingSyncRoot(lockObject);

    public IObservableCollectionQuery<TElement> ObserveUsingSyncRootEventually(object lockObject) =>
        query.ObserveUsingSyncRootEventually(lockObject);

    public IObservableCollectionQuery<TElement> ObserveWhere(Expression<Func<TElement, bool>> predicate) =>
        query.ObserveWhere(predicate);

    public TElement this[int index] =>
        query[index];

    public int Count =>
        query.Count;

    public Exception? OperationFault =>
        query.OperationFault;

    public IReadOnlyList<TElement> GetRange(int index, int count) =>
        query.GetRange(index, count);

}
