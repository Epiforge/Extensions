namespace Epiforge.Extensions.Components;

/// <summary>
/// Provides an overridable mechanism for releasing unmanaged resources asynchronously or synchronously
/// </summary>
public abstract class Disposable :
    PropertyChangeNotifier,
    IAsyncDisposable,
    IDisposable,
    INotifyDisposalOverridden,
    IDisposalStatus,
    INotifyDisposed,
    INotifyDisposing
{
    /// <summary>
    /// Finalizes this object
    /// </summary>
    [ExcludeFromCodeCoverage]
    ~Disposable()
    {
        if (loggerSetStackTrace is null)
            Logger.Guarded()?.LogWarning(EventIds.Epiforge_Extensions_Components_FinalizerCalled, "Finalizer called: did you forget to dispose an object? (set logging minimum level to Trace to see the stack trace for when the Logger was set)");
        else
            Logger.Guarded()?.LogWarning(EventIds.Epiforge_Extensions_Components_FinalizerCalled, "Finalizer called: did you forget to dispose an object? (stack trace for when the Logger was set: {LoggerSetStackTrace})", loggerSetStackTrace);
        Dispose(false);
        isDisposed = true;
    }

    int disposalClaim;
    EventHandler[]? disposedHandlers;
    EventHandler[]? disposingHandlers;
    bool isDisposed;
    string? loggerSetStackTrace;

    /// <summary>
    /// Gets whether this object has been disposed
    /// </summary>
	public bool IsDisposed
    {
        get => Volatile.Read(ref isDisposed);
    }

    /// <summary>
    /// Occurs when this object's disposal has been overridden
    /// </summary>
    public event EventHandler? DisposalOverridden;

    /// <summary>
    /// Occurs when this object has been disposed; a handler is called though one subscribed before it throws, and the first exception is thrown once every handler has been called
    /// </summary>
    public event EventHandler? Disposed
    {
        add => EventHandlers.Add(ref disposedHandlers, value);
        remove => EventHandlers.Remove(ref disposedHandlers, value);
    }

    /// <summary>
    /// Occurs when this object is being disposed; a handler is called though one subscribed before it throws, and the first exception is thrown once every handler has been called
    /// </summary>
    public event EventHandler? Disposing
    {
        add => EventHandlers.Add(ref disposingHandlers, value);
        remove => EventHandlers.Remove(ref disposingHandlers, value);
    }

    /// <summary>
    /// Performs application-defined tasks associated with freeing, releasing, or resetting unmanaged resources
    /// </summary>
    public void Dispose()
    {
        Logger.WhenTracing()?.LogTrace(EventIds.Epiforge_Extensions_Components_DisposeCalled, "Dispose called");
        if (Interlocked.CompareExchange(ref disposalClaim, 1, 0) != 0)
            return;
        var e = EventArgs.Empty;
        ExceptionDispatchInfo? thrown = null;
        try
        {
            OnDisposing(e);
        }
        catch (Exception ex)
        {
            thrown = ExceptionDispatchInfo.Capture(ex);
        }
        bool disposed;
        try
        {
            disposed = Dispose(true);
        }
        catch (Exception ex)
        {
            Interlocked.Exchange(ref disposalClaim, 0);
            thrown ??= ExceptionDispatchInfo.Capture(ex);
            thrown.Throw();
            throw;
        }
        if (disposed)
        {
            GC.SuppressFinalize(this);
            MarkDisposed(ref thrown);
            try
            {
                OnDisposed(e);
            }
            catch (Exception ex)
            {
                thrown ??= ExceptionDispatchInfo.Capture(ex);
            }
        }
        else
        {
            Interlocked.Exchange(ref disposalClaim, 0);
            try
            {
                OnDisposalOverridden(e);
            }
            catch (Exception ex)
            {
                thrown ??= ExceptionDispatchInfo.Capture(ex);
            }
        }
        thrown?.Throw();
    }

    /// <summary>
    /// Frees, releases, or resets unmanaged resources
    /// </summary>
    /// <param name="disposing">false if invoked by the finalizer because the object is being garbage collected; otherwise, true</param>
    /// <returns>true if this object was disposed; false to override disposal</returns>
    protected abstract bool Dispose(bool disposing);

    /// <summary>
    /// Performs application-defined tasks associated with freeing, releasing, or resetting unmanaged resources
    /// </summary>
    public async ValueTask DisposeAsync()
    {
        Logger.WhenTracing()?.LogTrace(EventIds.Epiforge_Extensions_Components_DisposeCalled, "DisposeAsync called");
        if (Interlocked.CompareExchange(ref disposalClaim, 1, 0) != 0)
            return;
        var e = EventArgs.Empty;
        ExceptionDispatchInfo? thrown = null;
        try
        {
            OnDisposing(e);
        }
        catch (Exception ex)
        {
            thrown = ExceptionDispatchInfo.Capture(ex);
        }
        bool disposed;
        try
        {
            disposed = await DisposeAsyncCore().ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            Interlocked.Exchange(ref disposalClaim, 0);
            thrown ??= ExceptionDispatchInfo.Capture(ex);
            thrown.Throw();
            throw;
        }
        if (disposed)
        {
            GC.SuppressFinalize(this);
            MarkDisposed(ref thrown);
            try
            {
                OnDisposed(e);
            }
            catch (Exception ex)
            {
                thrown ??= ExceptionDispatchInfo.Capture(ex);
            }
        }
        else
        {
            Interlocked.Exchange(ref disposalClaim, 0);
            try
            {
                OnDisposalOverridden(e);
            }
            catch (Exception ex)
            {
                thrown ??= ExceptionDispatchInfo.Capture(ex);
            }
        }
        thrown?.Throw();
    }

    /// <summary>
    /// Frees, releases, or resets resources; unless overridden, this is done synchronously by way of <see cref="Dispose(bool)"/>
    /// </summary>
    /// <returns>true if this object was disposed; false to override disposal</returns>
    protected virtual ValueTask<bool> DisposeAsyncCore() =>
        new(Dispose(true));

    /// <inheritdoc/>
    protected override void LoggerSet()
    {
        if (Logger.WhenTracing() is not null)
            loggerSetStackTrace = Environment.StackTrace;
    }

    /// <summary>
    /// Marks this object disposed, going past what a handler of the property's changing or changed throws, so that the object is marked disposed whatever its handlers do; the first exception is kept in the place specified
    /// </summary>
    void MarkDisposed(ref ExceptionDispatchInfo? thrown)
    {
        Logger.WhenTracing()?.LogTrace(EventIds.Epiforge_Extensions_Components_SetBackingFieldTriggered, "{PropertyName} property is changing from {OldValue} to {NewValue}", nameof(IsDisposed), false, true);
        try
        {
            OnPropertyChanging(IsDisposedPropertyChanging);
        }
        catch (Exception ex)
        {
            thrown ??= ExceptionDispatchInfo.Capture(ex);
        }
        Volatile.Write(ref isDisposed, true);
        Interlocked.MemoryBarrier();
        try
        {
            OnPropertyChanged(IsDisposedPropertyChanged);
        }
        catch (Exception ex)
        {
            thrown ??= ExceptionDispatchInfo.Capture(ex);
        }
    }

    void OnDisposalOverridden(EventArgs e)
    {
        Logger.WhenTracing()?.LogTrace(EventIds.Epiforge_Extensions_Components_RaisingDisposalOverridden, "Raising DisposalOverridden event");
        DisposalOverridden?.Invoke(this, e);
        Logger.WhenTracing()?.LogTrace(EventIds.Epiforge_Extensions_Components_RaisedDisposalOverridden, "Raised DisposalOverridden event");
    }

    void OnDisposed(EventArgs e)
    {
        Logger.WhenTracing()?.LogTrace(EventIds.Epiforge_Extensions_Components_RaisingDisposed, "Raising Disposed event");
        EventHandlers.Raise(Volatile.Read(ref disposedHandlers), this, e);
        Logger.WhenTracing()?.LogTrace(EventIds.Epiforge_Extensions_Components_RaisedDisposed, "Raised Disposed event");
    }

    void OnDisposing(EventArgs e)
    {
        Logger.WhenTracing()?.LogTrace(EventIds.Epiforge_Extensions_Components_RaisingDisposing, "Raising Disposing event");
        EventHandlers.Raise(Volatile.Read(ref disposingHandlers), this, e);
        Logger.WhenTracing()?.LogTrace(EventIds.Epiforge_Extensions_Components_RaisedDisposing, "Raised Disposing event");
    }

    /// <summary>
    /// Ensure the object has not been disposed
    /// </summary>
    /// <exception cref="ObjectDisposedException">The object has already been disposed</exception>
#if IS_NET_7_0_OR_GREATER
    [SuppressMessage("Style", "IDE0022: Use expression body for method")]
#endif
    protected void ThrowIfDisposed()
    {
#if IS_NET_7_0_OR_GREATER
        ObjectDisposedException.ThrowIf(isDisposed, this);
#else
        if (isDisposed)
            throw new ObjectDisposedException(GetType().Name);
#endif
    }

    internal static readonly PropertyChangedEventArgs IsDisposedPropertyChanged = new(nameof(IsDisposed));
    internal static readonly PropertyChangingEventArgs IsDisposedPropertyChanging = new(nameof(IsDisposed));
}
