namespace Epiforge.Extensions.Components;

/// <summary>
/// Provides an overridable mechanism for releasing unmanaged resources asynchronously or synchronously, without property change notification and without a finalizer
/// </summary>
/// <remarks>
/// Because this class declares no finalizer, disposal will not occur if consumers neglect it; hold unmanaged resources in a <see cref="SafeHandle"/> or derive from <see cref="Disposable"/> instead
/// </remarks>
public abstract class PlainDisposable :
    IAsyncDisposable,
    IDisposable,
    INotifyDisposalOverridden,
    IDisposalStatus,
    INotifyDisposed,
    INotifyDisposing
{
    int disposalClaim;
    EventHandler[]? disposedHandlers;
    EventHandler[]? disposingHandlers;

    /// <summary>
    /// Gets whether this object has been disposed
    /// </summary>
    public bool IsDisposed { get; private set; }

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
        if (Interlocked.CompareExchange(ref disposalClaim, 1, 0) != 0)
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
        bool disposed;
        try
        {
            disposed = DisposeCore();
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
            try
            {
                IsDisposed = true;
                Interlocked.MemoryBarrier();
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
        }
        else
        {
            Interlocked.Exchange(ref disposalClaim, 0);
            try
            {
                DisposalOverridden?.Invoke(this, e);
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
    /// <returns>true if this object was disposed; false to override disposal</returns>
    protected abstract bool DisposeCore();

    /// <summary>
    /// Performs application-defined tasks associated with freeing, releasing, or resetting unmanaged resources
    /// </summary>
    public async ValueTask DisposeAsync()
    {
        if (Interlocked.CompareExchange(ref disposalClaim, 1, 0) != 0)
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
            try
            {
                IsDisposed = true;
                Interlocked.MemoryBarrier();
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
        }
        else
        {
            Interlocked.Exchange(ref disposalClaim, 0);
            try
            {
                DisposalOverridden?.Invoke(this, e);
            }
            catch (Exception ex)
            {
                thrown ??= ExceptionDispatchInfo.Capture(ex);
            }
        }
        thrown?.Throw();
    }

    /// <summary>
    /// Frees, releases, or resets resources
    /// </summary>
    /// <returns>true if this object was disposed; false to override disposal</returns>
    protected abstract ValueTask<bool> DisposeAsyncCore();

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
        ObjectDisposedException.ThrowIf(IsDisposed, this);
#else
        if (IsDisposed)
            throw new ObjectDisposedException(GetType().Name);
#endif
    }
}
