namespace Epiforge.Extensions.Expressions.Observable;

/// <summary>
/// Keeps an event's handlers as an immutable array, replaced whole as a handler is added or removed, so that raising the event allocates nothing and calls every handler whatever one of them throws, the first exception being thrown once every handler has been called
/// </summary>
/// <remarks>
/// A handler added or removed is taken as its invocation list, as a multicast delegate's addition and removal take it, so that removing a handler removes the last run of handlers equal to its invocation list; no handlers are held as <c>null</c>, so that whether an event has a handler is a test for <c>null</c>
/// </remarks>
static class EventHandlers
{
    internal static void Add<THandler>(ref THandler[]? handlers, THandler? handler)
        where THandler : Delegate
    {
        if (handler is null)
            return;
        var added = handler.GetInvocationList();
        while (true)
        {
            var current = Volatile.Read(ref handlers);
            var length = current?.Length ?? 0;
            var replacement = new THandler[length + added.Length];
            current?.CopyTo(replacement, 0);
            for (var i = 0; i < added.Length; ++i)
                replacement[length + i] = (THandler)added[i];
            if (ReferenceEquals(Interlocked.CompareExchange(ref handlers, replacement, current), current))
                return;
        }
    }

    static int LastIndexOf<THandler>(THandler[] handlers, Delegate[] run)
        where THandler : Delegate
    {
        for (var start = handlers.Length - run.Length; start >= 0; --start)
        {
            var matches = true;
            for (var i = 0; i < run.Length && matches; ++i)
                matches = handlers[start + i].Equals(run[i]);
            if (matches)
                return start;
        }
        return -1;
    }

    internal static void Remove<THandler>(ref THandler[]? handlers, THandler? handler)
        where THandler : Delegate
    {
        if (handler is null)
            return;
        var removed = handler.GetInvocationList();
        while (true)
        {
            var current = Volatile.Read(ref handlers);
            if (current is null || LastIndexOf(current, removed) is var start && start < 0)
                return;
            THandler[]? replacement = null;
            if (current.Length > removed.Length)
            {
                replacement = new THandler[current.Length - removed.Length];
                Array.Copy(current, 0, replacement, 0, start);
                Array.Copy(current, start + removed.Length, replacement, start, current.Length - start - removed.Length);
            }
            if (ReferenceEquals(Interlocked.CompareExchange(ref handlers, replacement, current), current))
                return;
        }
    }

    internal static void Raise(EventHandler[]? handlers, object sender, EventArgs e)
    {
        if (handlers is null)
            return;
        if (handlers.Length == 1)
        {
            handlers[0](sender, e);
            return;
        }
        ExceptionDispatchInfo? thrown = null;
        for (var i = 0; i < handlers.Length; ++i)
            try
            {
                handlers[i](sender, e);
            }
            catch (Exception ex)
            {
                thrown ??= ExceptionDispatchInfo.Capture(ex);
            }
        thrown?.Throw();
    }

    internal static void Raise<TEventArgs>(EventHandler<TEventArgs>[]? handlers, object sender, TEventArgs e)
    {
        if (handlers is null)
            return;
        if (handlers.Length == 1)
        {
            handlers[0](sender, e);
            return;
        }
        ExceptionDispatchInfo? thrown = null;
        for (var i = 0; i < handlers.Length; ++i)
            try
            {
                handlers[i](sender, e);
            }
            catch (Exception ex)
            {
                thrown ??= ExceptionDispatchInfo.Capture(ex);
            }
        thrown?.Throw();
    }

    internal static void Raise(NotifyCollectionChangedEventHandler[]? handlers, object sender, NotifyCollectionChangedEventArgs e)
    {
        if (handlers is null)
            return;
        if (handlers.Length == 1)
        {
            handlers[0](sender, e);
            return;
        }
        ExceptionDispatchInfo? thrown = null;
        for (var i = 0; i < handlers.Length; ++i)
            try
            {
                handlers[i](sender, e);
            }
            catch (Exception ex)
            {
                thrown ??= ExceptionDispatchInfo.Capture(ex);
            }
        thrown?.Throw();
    }

    internal static void Raise(PropertyChangedEventHandler[]? handlers, object sender, PropertyChangedEventArgs e)
    {
        if (handlers is null)
            return;
        if (handlers.Length == 1)
        {
            handlers[0](sender, e);
            return;
        }
        ExceptionDispatchInfo? thrown = null;
        for (var i = 0; i < handlers.Length; ++i)
            try
            {
                handlers[i](sender, e);
            }
            catch (Exception ex)
            {
                thrown ??= ExceptionDispatchInfo.Capture(ex);
            }
        thrown?.Throw();
    }

    internal static void Raise(PropertyChangingEventHandler[]? handlers, object sender, PropertyChangingEventArgs e)
    {
        if (handlers is null)
            return;
        if (handlers.Length == 1)
        {
            handlers[0](sender, e);
            return;
        }
        ExceptionDispatchInfo? thrown = null;
        for (var i = 0; i < handlers.Length; ++i)
            try
            {
                handlers[i](sender, e);
            }
            catch (Exception ex)
            {
                thrown ??= ExceptionDispatchInfo.Capture(ex);
            }
        thrown?.Throw();
    }
}
