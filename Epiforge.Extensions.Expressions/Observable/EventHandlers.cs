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

    /// <summary>
    /// Raises an event kept as an array, calling every handler whatever one of them throws and having the specified reporter report each exception, so that nothing a handler throws leaves the raise
    /// </summary>
    internal static void Raise(EventHandler[]? handlers, object sender, EventArgs e, IHandlerFaultReporter reporter)
    {
        if (handlers is null)
            return;
        for (var i = 0; i < handlers.Length; ++i)
        {
            var handler = handlers[i];
            try
            {
                handler(sender, e);
            }
            catch (Exception ex)
            {
                reporter.ReportHandlerFault(ex, handler);
            }
        }
    }

    internal static void Raise<TEventArgs>(EventHandler<TEventArgs>[]? handlers, object sender, TEventArgs e, IHandlerFaultReporter reporter)
    {
        if (handlers is null)
            return;
        for (var i = 0; i < handlers.Length; ++i)
        {
            var handler = handlers[i];
            try
            {
                handler(sender, e);
            }
            catch (Exception ex)
            {
                reporter.ReportHandlerFault(ex, handler);
            }
        }
    }

    internal static void Raise(NotifyCollectionChangedEventHandler[]? handlers, object sender, NotifyCollectionChangedEventArgs e, IHandlerFaultReporter reporter)
    {
        if (handlers is null)
            return;
        for (var i = 0; i < handlers.Length; ++i)
        {
            var handler = handlers[i];
            try
            {
                handler(sender, e);
            }
            catch (Exception ex)
            {
                reporter.ReportHandlerFault(ex, handler);
            }
        }
    }

    internal static void Raise(PropertyChangedEventHandler[]? handlers, object sender, PropertyChangedEventArgs e, IHandlerFaultReporter reporter)
    {
        if (handlers is null)
            return;
        for (var i = 0; i < handlers.Length; ++i)
        {
            var handler = handlers[i];
            try
            {
                handler(sender, e);
            }
            catch (Exception ex)
            {
                reporter.ReportHandlerFault(ex, handler);
            }
        }
    }

    internal static void Raise(PropertyChangingEventHandler[]? handlers, object sender, PropertyChangingEventArgs e, IHandlerFaultReporter reporter)
    {
        if (handlers is null)
            return;
        for (var i = 0; i < handlers.Length; ++i)
        {
            var handler = handlers[i];
            try
            {
                handler(sender, e);
            }
            catch (Exception ex)
            {
                reporter.ReportHandlerFault(ex, handler);
            }
        }
    }

    /// <summary>
    /// Raises an event which keeps one handler as itself and more than one as an array, calling every handler whatever one of them throws and having the specified reporter report each exception
    /// </summary>
    internal static void RaiseLoneOrSeveral(object? handlers, object sender, PropertyChangedEventArgs e, IHandlerFaultReporter reporter)
    {
        if (handlers is null)
            return;
        if (handlers is PropertyChangedEventHandler lone)
        {
            try
            {
                lone(sender, e);
            }
            catch (Exception ex)
            {
                reporter.ReportHandlerFault(ex, lone);
            }
            return;
        }
        var several = (PropertyChangedEventHandler[])handlers;
        for (var i = 0; i < several.Length; ++i)
        {
            var handler = several[i];
            try
            {
                handler(sender, e);
            }
            catch (Exception ex)
            {
                reporter.ReportHandlerFault(ex, handler);
            }
        }
    }

    /// <summary>
    /// Raises an event which keeps one handler as itself and more than one as an array, calling every handler whatever one of them throws and having the specified reporter report each exception
    /// </summary>
    internal static void RaiseLoneOrSeveral(object? handlers, object sender, PropertyChangingEventArgs e, IHandlerFaultReporter reporter)
    {
        if (handlers is null)
            return;
        if (handlers is PropertyChangingEventHandler lone)
        {
            try
            {
                lone(sender, e);
            }
            catch (Exception ex)
            {
                reporter.ReportHandlerFault(ex, lone);
            }
            return;
        }
        var several = (PropertyChangingEventHandler[])handlers;
        for (var i = 0; i < several.Length; ++i)
        {
            var handler = several[i];
            try
            {
                handler(sender, e);
            }
            catch (Exception ex)
            {
                reporter.ReportHandlerFault(ex, handler);
            }
        }
    }

    /// <summary>
    /// Adds a handler to an event which keeps one handler as itself and more than one as an immutable array of two or more, so that an event with one handler, which is what a query's observation of an element has, keeps no array
    /// </summary>
    /// <remarks>
    /// What is kept is what an event kept as an array keeps, the elements of the invocation lists of the handlers added, in the order they were added: none as <c>null</c>, one as that element and more as an array of them
    /// </remarks>
    internal static void AddToLoneOrSeveral<THandler>(ref object? handlers, THandler? handler)
        where THandler : Delegate
    {
        if (handler is null)
            return;
        Delegate[]? added = null;
        var lone = LoneOf(handler, ref added);
        while (true)
        {
            var current = Volatile.Read(ref handlers);
            object replacement;
            if (current is null && lone is not null)
                replacement = lone;
            else
            {
                var addedLength = lone is not null ? 1 : (added ??= handler.GetInvocationList()).Length;
                if (addedLength == 0)
                    return;
                var several = current as THandler[];
                var length = current is null ? 0 : several?.Length ?? 1;
                if (length + addedLength == 1)
                    replacement = added![0];
                else
                {
                    var grown = new THandler[length + addedLength];
                    if (several is not null)
                        several.CopyTo(grown, 0);
                    else if (current is not null)
                        grown[0] = (THandler)current;
                    if (lone is not null)
                        grown[length] = lone;
                    else
                        for (var i = 0; i < addedLength; ++i)
                            grown[length + i] = (THandler)added![i];
                    replacement = grown;
                }
            }
            if (ReferenceEquals(Interlocked.CompareExchange(ref handlers, replacement, current), current))
                return;
        }
    }

    static int LastIndexOf<THandler>(THandler[] handlers, THandler lone)
        where THandler : Delegate
    {
        for (var start = handlers.Length - 1; start >= 0; --start)
            if (handlers[start].Equals(lone))
                return start;
        return -1;
    }

    /// <summary>
    /// Gets the only element of a handler's invocation list where it has exactly one, which is what an event kept as an array would keep of it, taking the list itself only where the runtime cannot yield its element without it
    /// </summary>
    static THandler? LoneOf<THandler>(THandler handler, ref Delegate[]? invocationList)
        where THandler : Delegate
    {
#if IS_NET_9_0_OR_GREATER
        if (handler.HasSingleTarget)
            foreach (var lone in Delegate.EnumerateInvocationList(handler))
                return lone;
        return null;
#else
        invocationList = handler.GetInvocationList();
        return invocationList.Length == 1 ? (THandler)invocationList[0] : null;
#endif
    }

    /// <summary>
    /// Removes a handler from an event which keeps one handler as itself and more than one as an immutable array of two or more, removing the last run of handlers equal to its invocation list, as removal from an event kept as an array does
    /// </summary>
    internal static void RemoveFromLoneOrSeveral<THandler>(ref object? handlers, THandler? handler)
        where THandler : Delegate
    {
        if (handler is null)
            return;
        Delegate[]? removed = null;
        var lone = LoneOf(handler, ref removed);
        while (true)
        {
            var current = Volatile.Read(ref handlers);
            if (current is null)
                return;
            object? replacement;
            if (current is THandler[] several)
            {
                var removedLength = lone is not null ? 1 : (removed ??= handler.GetInvocationList()).Length;
                if (removedLength == 0)
                    return;
                var start = lone is not null ? LastIndexOf(several, lone) : LastIndexOf(several, removed!);
                if (start < 0)
                    return;
                var remaining = several.Length - removedLength;
                if (remaining == 0)
                    replacement = null;
                else if (remaining == 1)
                    replacement = several[start == 0 ? several.Length - 1 : 0];
                else
                {
                    var shrunk = new THandler[remaining];
                    Array.Copy(several, 0, shrunk, 0, start);
                    Array.Copy(several, start + removedLength, shrunk, start, several.Length - start - removedLength);
                    replacement = shrunk;
                }
            }
            else
            {
                if (lone is not null)
                {
                    if (!current.Equals(lone))
                        return;
                }
                else if ((removed ??= handler.GetInvocationList()).Length != 1 || !current.Equals(removed[0]))
                    return;
                replacement = null;
            }
            if (ReferenceEquals(Interlocked.CompareExchange(ref handlers, replacement, current), current))
                return;
        }
    }
}
