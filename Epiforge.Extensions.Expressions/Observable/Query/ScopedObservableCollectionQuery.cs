namespace Epiforge.Extensions.Expressions.Observable.Query;

class ScopedObservableCollectionQuery<TElement> :
    IObservableCollectionQuery<TElement>,
    IObservableQueryDependent,
    IObservableQueryHandle,
    IHandlerFaultReporter
{
    internal ScopedObservableCollectionQuery(ObservableCollectionQuery<TElement> query, bool releasesQuery = true)
    {
        ArgumentNullException.ThrowIfNull(query);
        this.query = query;
        this.releasesQuery = releasesQuery;
    }

    /// <summary>
    /// Whether disposing of this wrapper releases an observation of its query, which it does where it was handed out as one, and not where a report made it for the length of its raise
    /// </summary>
    readonly bool releasesQuery;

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
    /// The thread which let go of this wrapper, so that a delivery on another thread calls none of its subscribers' handlers once that letting go has begun
    /// </summary>
    int disposingThread;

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

    ObservableQuery IObservableQueryHandle.Query =>
        query;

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
                ListenWithAccess();
                if (collectionChanged is null)
                    query.SetObservesChanges(querySubscription!, true);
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
                    query.SetObservesChanges(querySubscription!, false);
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

    public virtual void Dispose()
    {
        Interlocked.CompareExchange(ref disposingThread, Environment.CurrentManagedThreadId, 0);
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
        call.Done();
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

    void IHandlerFaultReporter.ReportHandlerFault(Exception exception, Delegate handler) =>
        query.ReportHandlerFault(exception, handler.Target, this);

    /// <summary>
    /// Gets whether another thread has begun letting go of this wrapper, after which a delivery on this thread calls no further handler of its subscribers
    /// </summary>
    bool IsLetGoOfElsewhere =>
        Volatile.Read(ref disposed) != 0 && Volatile.Read(ref disposingThread) != Environment.CurrentManagedThreadId;

    void IObservableQueryDependent.OnDependencyCollectionChanged(ObservableQuerySubscription subscription, NotifyCollectionChangedEventArgs e)
    {
        if (Volatile.Read(ref collectionChanged) is not { } handlers)
            return;
        for (var i = 0; i < handlers.Length && !IsLetGoOfElsewhere; ++i)
            try
            {
                handlers[i](this, e);
            }
            catch (Exception ex)
            {
                ((IHandlerFaultReporter)this).ReportHandlerFault(ex, handlers[i]);
            }
    }

    void IObservableQueryDependent.OnDependencyPropertyChanged(ObservableQuerySubscription subscription, PropertyChangedEventArgs e)
    {
        if (Volatile.Read(ref propertyChanged) is not { } handlers)
            return;
        for (var i = 0; i < handlers.Length && !IsLetGoOfElsewhere; ++i)
            try
            {
                handlers[i](this, e);
            }
            catch (Exception ex)
            {
                ((IHandlerFaultReporter)this).ReportHandlerFault(ex, handlers[i]);
            }
    }

    void IObservableQueryDependent.OnDependencyPropertyChanging(ObservableQuerySubscription subscription, PropertyChangingEventArgs e)
    {
        if (Volatile.Read(ref propertyChanging) is not { } handlers)
            return;
        for (var i = 0; i < handlers.Length && !IsLetGoOfElsewhere; ++i)
            try
            {
                handlers[i](this, e);
            }
            catch (Exception ex)
            {
                ((IHandlerFaultReporter)this).ReportHandlerFault(ex, handlers[i]);
            }
    }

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

    /// <summary>
    /// Gets the query for a consumer's read of it, once what interrupts of threads kept its observer from doing is done
    /// </summary>
    ObservableCollectionQuery<TElement> Read
    {
        get
        {
            query.BeginRead();
            return query;
        }
    }

    public override string ToString() =>
        query.ToString() ?? string.Empty;

    public bool IsSynchronized =>
        query.IsSynchronized;

    public object SyncRoot =>
        query.SyncRoot;

    public bool Contains(TElement item)
    {
        using var call = OwedInterrupts.MayThrow(query, "a read");
        return call.Done(Read.Contains(item));
    }

    public void CopyTo(Array array, int index)
    {
        using var call = OwedInterrupts.MayThrow(query, "a read");
        Read.CopyTo(array, index);
        call.Done();
    }

    public void CopyTo(TElement[] array, int arrayIndex)
    {
        using var call = OwedInterrupts.MayThrow(query, "a read");
        Read.CopyTo(array, arrayIndex);
        call.Done();
    }

    public IEnumerator<TElement> GetEnumerator()
    {
        using var call = OwedInterrupts.MayThrow(query, "a read");
        return call.Done(Read.GetEnumerator());
    }

    public int IndexOf(TElement item)
    {
        using var call = OwedInterrupts.MayThrow(query, "a read");
        return call.Done(Read.IndexOf(item));
    }

    object? IList.this[int index]
    {
        get
        {
            using var call = OwedInterrupts.MayThrow(query, "a read");
            return call.Done(((IList)Read)[index]);
        }
        set => ((IList)query)[index] = value;
    }

    TElement IList<TElement>.this[int index]
    {
        get
        {
            using var call = OwedInterrupts.MayThrow(query, "a read");
            return call.Done(((IList<TElement>)Read)[index]);
        }
        set => ((IList<TElement>)query)[index] = value;
    }

    int ICollection.Count
    {
        get
        {
            using var call = OwedInterrupts.MayThrow(query, "a read");
            return call.Done(Read.Count);
        }
    }

    int IReadOnlyCollection<TElement>.Count
    {
        get
        {
            using var call = OwedInterrupts.MayThrow(query, "a read");
            return call.Done(Read.Count);
        }
    }

    bool IList.IsFixedSize =>
        ((IList)query).IsFixedSize;

    bool IList.IsReadOnly =>
        ((IList)query).IsReadOnly;

    bool ICollection<TElement>.IsReadOnly =>
        ((ICollection<TElement>)query).IsReadOnly;

    bool IList.Contains(object? value)
    {
        using var call = OwedInterrupts.MayThrow(query, "a read");
        return call.Done(((IList)Read).Contains(value));
    }

    IEnumerator IEnumerable.GetEnumerator()
    {
        using var call = OwedInterrupts.MayThrow(query, "a read");
        return call.Done(((IEnumerable)Read).GetEnumerator());
    }

    int IList.IndexOf(object? value)
    {
        using var call = OwedInterrupts.MayThrow(query, "a read");
        return call.Done(((IList)Read).IndexOf(value));
    }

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

    public IObservableScalarQuery<TResult> ObserveAggregate<TAccumulate, TResult>(Func<TAccumulate> seedFactory, Func<TAccumulate, TElement, TAccumulate> func, Func<TAccumulate, TResult> resultSelector)
    {
        using var call = OwedInterrupts.ThrowFree(query, "a make");
        return query.ObserveAggregate<TAccumulate, TResult>(seedFactory, func, resultSelector);
    }

    public IObservableScalarQuery<bool> ObserveAll(Expression<Func<TElement, bool>> predicate)
    {
        using var call = OwedInterrupts.ThrowFree(query, "a make");
        return query.ObserveAll(predicate);
    }

    public IObservableScalarQuery<bool> ObserveAny()
    {
        using var call = OwedInterrupts.ThrowFree(query, "a make");
        return query.ObserveAny();
    }

    public IObservableScalarQuery<bool> ObserveAny(Expression<Func<TElement, bool>> predicate)
    {
        using var call = OwedInterrupts.ThrowFree(query, "a make");
        return query.ObserveAny(predicate);
    }

    public IObservableCollectionQuery<TElement> ObserveAppend(TElement element)
    {
        using var call = OwedInterrupts.ThrowFree(query, "a make");
        return query.ObserveAppend(element);
    }

    public IObservableScalarQuery<TElement> ObserveAverage()
    {
        using var call = OwedInterrupts.ThrowFree(query, "a make");
        return query.ObserveAverage();
    }

    public IObservableScalarQuery<TResult> ObserveAverage<TResult>(Expression<Func<TElement, TResult>> selector)
    {
        using var call = OwedInterrupts.ThrowFree(query, "a make");
        return query.ObserveAverage<TResult>(selector);
    }

    public IObservableCollectionQuery<TResult> ObserveCast<TResult>()
    {
        using var call = OwedInterrupts.ThrowFree(query, "a make");
        return query.ObserveCast<TResult>();
    }

    public IObservableCollectionQuery<TElement> ObserveConcat(IObservableCollectionQuery<TElement> second)
    {
        using var call = OwedInterrupts.ThrowFree(query, "a make");
        return query.ObserveConcat(second);
    }

    public IObservableScalarQuery<int> ObserveCount()
    {
        using var call = OwedInterrupts.ThrowFree(query, "a make");
        return query.ObserveCount();
    }

    public IObservableScalarQuery<int> ObserveCount(Expression<Func<TElement, bool>> predicate)
    {
        using var call = OwedInterrupts.ThrowFree(query, "a make");
        return query.ObserveCount(predicate);
    }

    public IObservableCollectionQuery<TElement> ObserveDistinct()
    {
        using var call = OwedInterrupts.ThrowFree(query, "a make");
        return query.ObserveDistinct();
    }

    public IObservableCollectionQuery<TElement> ObserveDistinct(IEqualityComparer<TElement> comparer)
    {
        using var call = OwedInterrupts.ThrowFree(query, "a make");
        return query.ObserveDistinct(comparer);
    }

    public IObservableScalarQuery<TElement> ObserveElementAt(int index)
    {
        using var call = OwedInterrupts.ThrowFree(query, "a make");
        return query.ObserveElementAt(index);
    }

    public IObservableScalarQuery<TElement> ObserveElementAt(Func<int, int> indexForCount)
    {
        using var call = OwedInterrupts.ThrowFree(query, "a make");
        return query.ObserveElementAt(indexForCount);
    }

    public IObservableScalarQuery<TElement> ObserveElementAtOrDefault(int index)
    {
        using var call = OwedInterrupts.ThrowFree(query, "a make");
        return query.ObserveElementAtOrDefault(index);
    }

    public IObservableScalarQuery<TElement> ObserveFirst()
    {
        using var call = OwedInterrupts.ThrowFree(query, "a make");
        return query.ObserveFirst();
    }

    public IObservableScalarQuery<TElement> ObserveFirst(Expression<Func<TElement, bool>> predicate)
    {
        using var call = OwedInterrupts.ThrowFree(query, "a make");
        return query.ObserveFirst(predicate);
    }

    public IObservableScalarQuery<TElement> ObserveFirstOrDefault()
    {
        using var call = OwedInterrupts.ThrowFree(query, "a make");
        return query.ObserveFirstOrDefault();
    }

    public IObservableScalarQuery<TElement> ObserveFirstOrDefault(Expression<Func<TElement, bool>> predicate)
    {
        using var call = OwedInterrupts.ThrowFree(query, "a make");
        return query.ObserveFirstOrDefault(predicate);
    }

    public IObservableCollectionQuery<TElement> ObserveIndividualChanges()
    {
        using var call = OwedInterrupts.ThrowFree(query, "a make");
        return query.ObserveIndividualChanges();
    }

    public IObservableCollectionQuery<IObservableGrouping<TKey, TElement>> ObserveGroupBy<TKey>(Expression<Func<TElement, TKey>> keySelector)
    {
        using var call = OwedInterrupts.ThrowFree(query, "a make");
        return query.ObserveGroupBy<TKey>(keySelector);
    }

    public IObservableCollectionQuery<IObservableGrouping<TKey, TElement>> ObserveGroupBy<TKey>(Expression<Func<TElement, TKey>> keySelector, IEqualityComparer<TKey> keyEqualityComparer)
    {
        using var call = OwedInterrupts.ThrowFree(query, "a make");
        return query.ObserveGroupBy<TKey>(keySelector, keyEqualityComparer);
    }

    public IObservableScalarQuery<TElement> ObserveLast()
    {
        using var call = OwedInterrupts.ThrowFree(query, "a make");
        return query.ObserveLast();
    }

    public IObservableScalarQuery<TElement> ObserveLast(Expression<Func<TElement, bool>> predicate)
    {
        using var call = OwedInterrupts.ThrowFree(query, "a make");
        return query.ObserveLast(predicate);
    }

    public IObservableScalarQuery<TElement> ObserveLastOrDefault()
    {
        using var call = OwedInterrupts.ThrowFree(query, "a make");
        return query.ObserveLastOrDefault();
    }

    public IObservableScalarQuery<TElement> ObserveLastOrDefault(Expression<Func<TElement, bool>> predicate)
    {
        using var call = OwedInterrupts.ThrowFree(query, "a make");
        return query.ObserveLastOrDefault(predicate);
    }

    public IObservableScalarQuery<TElement> ObserveMax()
    {
        using var call = OwedInterrupts.ThrowFree(query, "a make");
        return query.ObserveMax();
    }

    public IObservableScalarQuery<TElement> ObserveMax(IComparer<TElement> comparer)
    {
        using var call = OwedInterrupts.ThrowFree(query, "a make");
        return query.ObserveMax(comparer);
    }

    public IObservableScalarQuery<TResult> ObserveMax<TResult>(Expression<Func<TElement, TResult>> selector)
    {
        using var call = OwedInterrupts.ThrowFree(query, "a make");
        return query.ObserveMax<TResult>(selector);
    }

    public IObservableScalarQuery<TResult> ObserveMax<TResult>(Expression<Func<TElement, TResult>> selector, IComparer<TResult> comparer)
    {
        using var call = OwedInterrupts.ThrowFree(query, "a make");
        return query.ObserveMax<TResult>(selector, comparer);
    }

    public IObservableScalarQuery<TElement> ObserveMaxBy<TKey>(Expression<Func<TElement, TKey>> keySelector)
    {
        using var call = OwedInterrupts.ThrowFree(query, "a make");
        return query.ObserveMaxBy<TKey>(keySelector);
    }

    public IObservableScalarQuery<TElement> ObserveMaxBy<TKey>(Expression<Func<TElement, TKey>> keySelector, IComparer<TKey> comparer)
    {
        using var call = OwedInterrupts.ThrowFree(query, "a make");
        return query.ObserveMaxBy<TKey>(keySelector, comparer);
    }

    public IObservableScalarQuery<TElement> ObserveMin()
    {
        using var call = OwedInterrupts.ThrowFree(query, "a make");
        return query.ObserveMin();
    }

    public IObservableScalarQuery<TElement> ObserveMin(IComparer<TElement> comparer)
    {
        using var call = OwedInterrupts.ThrowFree(query, "a make");
        return query.ObserveMin(comparer);
    }

    public IObservableScalarQuery<TResult> ObserveMin<TResult>(Expression<Func<TElement, TResult>> selector)
    {
        using var call = OwedInterrupts.ThrowFree(query, "a make");
        return query.ObserveMin<TResult>(selector);
    }

    public IObservableScalarQuery<TResult> ObserveMin<TResult>(Expression<Func<TElement, TResult>> selector, IComparer<TResult> comparer)
    {
        using var call = OwedInterrupts.ThrowFree(query, "a make");
        return query.ObserveMin<TResult>(selector, comparer);
    }

    public IObservableScalarQuery<TElement> ObserveMinBy<TKey>(Expression<Func<TElement, TKey>> keySelector)
    {
        using var call = OwedInterrupts.ThrowFree(query, "a make");
        return query.ObserveMinBy<TKey>(keySelector);
    }

    public IObservableScalarQuery<TElement> ObserveMinBy<TKey>(Expression<Func<TElement, TKey>> keySelector, IComparer<TKey> comparer)
    {
        using var call = OwedInterrupts.ThrowFree(query, "a make");
        return query.ObserveMinBy<TKey>(keySelector, comparer);
    }

    public IObservableCollectionQuery<TResult> ObserveOfType<TResult>()
    {
        using var call = OwedInterrupts.ThrowFree(query, "a make");
        return query.ObserveOfType<TResult>();
    }

    public IObservableCollectionQuery<TElement> ObserveOrderBy(Expression<Func<TElement, IComparable>> selector)
    {
        using var call = OwedInterrupts.ThrowFree(query, "a make");
        return query.ObserveOrderBy(selector);
    }

    public IObservableCollectionQuery<TElement> ObserveOrderBy(Expression<Func<TElement, IComparable>> selector, bool isDescending)
    {
        using var call = OwedInterrupts.ThrowFree(query, "a make");
        return query.ObserveOrderBy(selector, isDescending);
    }

    public IObservableCollectionQuery<TElement> ObserveOrderBy(params (Expression<Func<TElement, IComparable>> selector, bool isDescending)[] selectorsAndDirections)
    {
        using var call = OwedInterrupts.ThrowFree(query, "a make");
        return query.ObserveOrderBy(selectorsAndDirections);
    }

    public IObservableCollectionQuery<TElement> ObservePrepend(TElement element)
    {
        using var call = OwedInterrupts.ThrowFree(query, "a make");
        return query.ObservePrepend(element);
    }

    public IObservableScalarQuery<(int Ahead, int Tied)> ObserveRank(TElement element, Expression<Func<TElement, IComparable>> selector, bool isDescending)
    {
        using var call = OwedInterrupts.ThrowFree(query, "a make");
        return query.ObserveRank(element, selector, isDescending);
    }

    public IObservableScalarQuery<(int Ahead, int Tied)> ObserveRank(TElement element, params (Expression<Func<TElement, IComparable>> selector, bool isDescending)[] selectorsAndDirections)
    {
        using var call = OwedInterrupts.ThrowFree(query, "a make");
        return query.ObserveRank(element, selectorsAndDirections);
    }

    public IObservableCollectionQuery<TResult> ObserveSelect<TResult>(Expression<Func<TElement, TResult>> selector)
    {
        using var call = OwedInterrupts.ThrowFree(query, "a make");
        return query.ObserveSelect<TResult>(selector);
    }

    public IObservableCollectionQuery<TResult> ObserveSelectMany<TResult>(Expression<Func<TElement, IEnumerable<TResult>>> selector)
    {
        using var call = OwedInterrupts.ThrowFree(query, "a make");
        return query.ObserveSelectMany<TResult>(selector);
    }

    public IObservableScalarQuery<TElement> ObserveSingle()
    {
        using var call = OwedInterrupts.ThrowFree(query, "a make");
        return query.ObserveSingle();
    }

    public IObservableScalarQuery<TElement> ObserveSingle(Expression<Func<TElement, bool>> predicate)
    {
        using var call = OwedInterrupts.ThrowFree(query, "a make");
        return query.ObserveSingle(predicate);
    }

    public IObservableScalarQuery<TElement> ObserveSingleOrDefault()
    {
        using var call = OwedInterrupts.ThrowFree(query, "a make");
        return query.ObserveSingleOrDefault();
    }

    public IObservableScalarQuery<TElement> ObserveSingleOrDefault(Expression<Func<TElement, bool>> predicate)
    {
        using var call = OwedInterrupts.ThrowFree(query, "a make");
        return query.ObserveSingleOrDefault(predicate);
    }

    public IObservableCollectionQuery<TElement> ObserveSkip(int count)
    {
        using var call = OwedInterrupts.ThrowFree(query, "a make");
        return query.ObserveSkip(count);
    }

    public IObservableCollectionQuery<TElement> ObserveSlice(Range range)
    {
        using var call = OwedInterrupts.ThrowFree(query, "a make");
        return query.ObserveSlice(range);
    }

    public IObservableScalarQuery<TElement> ObserveSum()
    {
        using var call = OwedInterrupts.ThrowFree(query, "a make");
        return query.ObserveSum();
    }

    public IObservableScalarQuery<TResult> ObserveSum<TResult>(Expression<Func<TElement, TResult>> selector)
    {
        using var call = OwedInterrupts.ThrowFree(query, "a make");
        return query.ObserveSum<TResult>(selector);
    }

    public IObservableCollectionQuery<TElement> ObserveTake(int count)
    {
        using var call = OwedInterrupts.ThrowFree(query, "a make");
        return query.ObserveTake(count);
    }

    public IObservableDictionaryQuery<TKey, TElement> ObserveToDictionary<TKey>(Expression<Func<TElement, TKey>> keySelector) where TKey : notnull
    {
        using var call = OwedInterrupts.ThrowFree(query, "a make");
        return query.ObserveToDictionary<TKey>(keySelector);
    }

    public IObservableDictionaryQuery<TKey, TElement> ObserveToDictionary<TKey>(Expression<Func<TElement, TKey>> keySelector, IEqualityComparer<TKey> equalityComparer) where TKey : notnull
    {
        using var call = OwedInterrupts.ThrowFree(query, "a make");
        return query.ObserveToDictionary<TKey>(keySelector, equalityComparer);
    }

    public IObservableDictionaryQuery<TKey, TValue> ObserveToDictionary<TKey, TValue>(Expression<Func<TElement, TKey>> keySelector, Expression<Func<TElement, TValue>> valueSelector) where TKey : notnull
    {
        using var call = OwedInterrupts.ThrowFree(query, "a make");
        return query.ObserveToDictionary<TKey, TValue>(keySelector, valueSelector);
    }

    public IObservableDictionaryQuery<TKey, TValue> ObserveToDictionary<TKey, TValue>(Expression<Func<TElement, TKey>> keySelector, Expression<Func<TElement, TValue>> valueSelector, IEqualityComparer<TKey> equalityComparer) where TKey : notnull
    {
        using var call = OwedInterrupts.ThrowFree(query, "a make");
        return query.ObserveToDictionary<TKey, TValue>(keySelector, valueSelector, equalityComparer);
    }

    public IObservableLookupQuery<TKey, TElement> ObserveToLookup<TKey>(Expression<Func<TElement, TKey>> keySelector) where TKey : notnull
    {
        using var call = OwedInterrupts.ThrowFree(query, "a make");
        return query.ObserveToLookup<TKey>(keySelector);
    }

    public IObservableLookupQuery<TKey, TElement> ObserveToLookup<TKey>(Expression<Func<TElement, TKey>> keySelector, IEqualityComparer<TKey> keyEqualityComparer) where TKey : notnull
    {
        using var call = OwedInterrupts.ThrowFree(query, "a make");
        return query.ObserveToLookup<TKey>(keySelector, keyEqualityComparer);
    }

    public IObservableCollectionQuery<TElement> ObserveUsingSynchronizationCallback(object context, CollectionSynchronizationCallback synchronizationCallback)
    {
        using var call = OwedInterrupts.ThrowFree(query, "a make");
        return query.ObserveUsingSynchronizationCallback(context, synchronizationCallback);
    }

    public IObservableCollectionQuery<TElement> ObserveUsingSynchronizationCallbackEventually(object context, CollectionSynchronizationCallback synchronizationCallback)
    {
        using var call = OwedInterrupts.ThrowFree(query, "a make");
        return query.ObserveUsingSynchronizationCallbackEventually(context, synchronizationCallback);
    }

    public IObservableCollectionQuery<TElement> ObserveUsingSynchronizationContext(SynchronizationContext synchronizationContext)
    {
        using var call = OwedInterrupts.ThrowFree(query, "a make");
        return query.ObserveUsingSynchronizationContext(synchronizationContext);
    }

    public IObservableCollectionQuery<TElement> ObserveUsingSynchronizationContextEventually(SynchronizationContext synchronizationContext)
    {
        using var call = OwedInterrupts.ThrowFree(query, "a make");
        return query.ObserveUsingSynchronizationContextEventually(synchronizationContext);
    }

    public IObservableCollectionQuery<TElement> ObserveUsingSyncRoot(object lockObject)
    {
        using var call = OwedInterrupts.ThrowFree(query, "a make");
        return query.ObserveUsingSyncRoot(lockObject);
    }

    public IObservableCollectionQuery<TElement> ObserveUsingSyncRootEventually(object lockObject)
    {
        using var call = OwedInterrupts.ThrowFree(query, "a make");
        return query.ObserveUsingSyncRootEventually(lockObject);
    }

    public IObservableCollectionQuery<TElement> ObserveWhere(Expression<Func<TElement, bool>> predicate)
    {
        using var call = OwedInterrupts.ThrowFree(query, "a make");
        return query.ObserveWhere(predicate);
    }

    public TElement this[int index]
    {
        get
        {
            using var call = OwedInterrupts.MayThrow(query, "a read");
            return call.Done(Read[index]);
        }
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

    public IReadOnlyList<TElement> GetRange(int index, int count)
    {
        using var call = OwedInterrupts.MayThrow(query, "a read");
        return call.Done(Read.GetRange(index, count));
    }

}
