namespace Epiforge.Extensions.Expressions.Observable.Query;

sealed class ScopedObservableScalarQuery<TResult> :
    IObservableScalarQuery<TResult>,
    IObservableQueryDependent
{
    internal ScopedObservableScalarQuery(ObservableScalarQuery<TResult> query)
    {
        ArgumentNullException.ThrowIfNull(query);
        this.query = query;
    }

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

    public (Exception? Fault, TResult Result) Evaluation =>
        query.Evaluation;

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
        propertyChanged = null;
        propertyChanging = null;
        StopListeningWithAccess();
    }

    /// <summary>
    /// Has this wrapper told of its query's changes from here on, with its lock held, which it is for as long as any handler is subscribed to it
    /// </summary>
    void ListenWithAccess() =>
        querySubscription ??= query.SubscribeHandle(this);

    public IObservableScalarQuery<TTransform> ObserveTransform<TTransform>(Expression<Func<TResult, TTransform>> transform) =>
        query.ObserveTransform(transform);

    void IObservableQueryDependent.OnDependencyPropertyChanged(ObservableQuerySubscription subscription, PropertyChangedEventArgs e) =>
        EventHandlers.Raise(Volatile.Read(ref propertyChanged), this, e);

    void IObservableQueryDependent.OnDependencyPropertyChanging(ObservableQuerySubscription subscription, PropertyChangingEventArgs e) =>
        EventHandlers.Raise(Volatile.Read(ref propertyChanging), this, e);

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

    public override string ToString() =>
        query.ToString() ?? string.Empty;
}
