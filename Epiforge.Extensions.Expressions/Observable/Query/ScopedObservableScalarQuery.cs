namespace Epiforge.Extensions.Expressions.Observable.Query;

sealed class ScopedObservableScalarQuery<TResult> :
    IObservableScalarQuery<TResult>,
    IObservableQueryDependent,
    IHandlerFaultReporter
{
    internal ScopedObservableScalarQuery(ObservableScalarQuery<TResult> query, bool releasesQuery = true)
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
    PropertyChangedEventHandler[]? propertyChanged;
    PropertyChangingEventHandler[]? propertyChanging;
    readonly ObservableScalarQuery<TResult> query;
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

    public (Exception? Fault, TResult Result) Evaluation
    {
        get
        {
            using var call = OwedInterrupts.MayThrow(query, "a read");
            return call.Done(Read.Evaluation);
        }
    }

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
        propertyChanged = null;
        propertyChanging = null;
        StopListeningWithAccess();
    }

    /// <summary>
    /// Has this wrapper told of its query's changes from here on, with its lock held, which it is for as long as any handler is subscribed to it
    /// </summary>
    void ListenWithAccess() =>
        querySubscription ??= query.SubscribeHandle(this);

    public IObservableScalarQuery<TTransform> ObserveTransform<TTransform>(Expression<Func<TResult, TTransform>> transform)
    {
        using var call = OwedInterrupts.ThrowFree(query, "a make");
        return query.ObserveTransform(transform);
    }

    void IHandlerFaultReporter.ReportHandlerFault(Exception exception, Delegate handler) =>
        query.ReportHandlerFault(exception, handler.Target, this);

    void IObservableQueryDependent.OnDependencyPropertyChanged(ObservableQuerySubscription subscription, PropertyChangedEventArgs e) =>
        EventHandlers.Raise(Volatile.Read(ref propertyChanged), this, e, this);

    void IObservableQueryDependent.OnDependencyPropertyChanging(ObservableQuerySubscription subscription, PropertyChangingEventArgs e) =>
        EventHandlers.Raise(Volatile.Read(ref propertyChanging), this, e, this);

    /// <summary>
    /// Has this wrapper told of its query's changes no longer, with its lock held, once no handler is subscribed to it
    /// </summary>
    void StopListeningWithAccess()
    {
        if (querySubscription is not { } subscription || propertyChanged is not null || propertyChanging is not null)
            return;
        query.UnsubscribeDependent(subscription);
        querySubscription = null;
    }

    /// <summary>
    /// Gets the query for a consumer's read of it, once what interrupts of threads kept its observer from doing is done
    /// </summary>
    ObservableScalarQuery<TResult> Read
    {
        get
        {
            query.BeginRead();
            return query;
        }
    }

    public override string ToString() =>
        query.ToString() ?? string.Empty;
}
