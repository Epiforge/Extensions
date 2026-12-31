namespace Epiforge.Extensions.Expressions.Observable.Query;

/// <summary>
/// What a consumer holds of a query, whatever it yields: one for each request
/// </summary>
abstract class Hold<T>(Query<T> query) :
    IMade,
    IObservableQuery,
    ISteps
{
    PropertyChangedEventHandler? newPropertyChanged;
    PropertyChangedEventHandler? propertyChanged;
    Rare? rare;

    public event EventHandler? Disposed
    {
        add
        {
            lock (this)
                Uncommon.Disposed += value;
        }
        remove
        {
            lock (this)
                Uncommon.Disposed -= value;
        }
    }

    public event EventHandler? Disposing
    {
        add
        {
            lock (this)
                Uncommon.Disposing += value;
        }
        remove
        {
            lock (this)
                Uncommon.Disposing -= value;
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged
    {
        add => Add(ref propertyChanged, ref newPropertyChanged, value);
        remove => Remove(ref propertyChanged, ref newPropertyChanged, value);
    }

    public event PropertyChangingEventHandler? PropertyChanging
    {
        add
        {
            lock (this)
                Uncommon.PropertyChanging += value;
            Query.NoteChangingHeard();
        }
        remove
        {
            lock (this)
                Uncommon.PropertyChanging -= value;
        }
    }

    event EventHandler? ISteps.Reordered
    {
        add
        {
            Query.NoteFollowed();
            lock (this)
                Uncommon.Reordered += value;
        }
        remove
        {
            lock (this)
                Uncommon.Reordered -= value;
        }
    }

    public ICollectionObserver CollectionObserver =>
        Query.Observer;

    bool ISteps.AreBeingTaken =>
        Query.Steps > 0;

    CollectionObserver ISteps.Observer =>
        Query.Observer;

    public bool IsDiscarded { get; private set; }

    public bool IsDisposed { get; private set; }

    /// <summary>
    /// Whether somebody requested this, unlike a group, which ends with the query it is of
    /// </summary>
    internal bool IsHandedOut { get; set; }

    internal virtual bool IsHeard =>
        propertyChanged is not null || rare is { PropertyChanging: not null } or { Reordered: not null };

    internal Query<T> Query { get; } = query;

    Rare Uncommon =>
        rare ?? Interlocked.CompareExchange(ref rare, new(), null) ?? rare;

    /// <summary>
    /// Adds a handler, or sets it aside while a change is told, which whoever adds it can see already
    /// </summary>
    protected void Add<THandler>(ref THandler? handlers, ref THandler? newcomers, THandler? handler)
        where THandler : Delegate
    {
        Query.NoteFollowed();
        lock (this)
            if (Query.IsTelling)
            {
                Query.NoteNewcomer();
                newcomers = (THandler?)Delegate.Combine(newcomers, handler);
            }
            else
                handlers = (THandler?)Delegate.Combine(handlers, handler);
    }

    /// <summary>
    /// Adds those of the engine's own who hear this
    /// </summary>
    internal virtual void AddFollowersTo(Followers followers)
    {
        followers.AddOf(propertyChanged);
        followers.AddOf(newPropertyChanged);
        followers.AddOf(rare?.Reordered);
    }

    int? IMade.Discard()
    {
        IsDiscarded = true;
        if (Query is ICopy copy)
        {
            copy.Part();
            return copy.Left = Query.Observer.NumberLeft();
        }
        Dispose();
        return null;
    }

    public virtual void Dispose()
    {
        lock (this)
        {
            if (IsDisposed)
                return;
            IsDisposed = true;
        }
        Raise(rare?.Disposing);
        Query.Return(this);
        if (IsHandedOut)
            Query.Observer.CountHeld(-1);
        Raise(rare?.Disposed);
    }

    /// <summary>
    /// Has a source of an observer's hold the query by a handle like this one, unless a lambda no longer needs it
    /// </summary>
    protected IDisposable? Lend(Func<Hold<T>> make) =>
        IsDiscarded ? null : IsDisposed ? throw new ObjectDisposedException(nameof(IObservableQuery)) : Query.Lend(make());

    void Raise(EventHandler? handlers)
    {
        if (handlers is not null)
            Query.Observer.Call(handlers, this, EventArgs.Empty, static (handler, sender, e) => handler(sender, e));
    }

    protected void Raise(PropertyChangedEventArgs e)
    {
        if (!IsDisposed && propertyChanged is { } handlers)
            Query.Observer.Call(handlers, this, e, static (handler, sender, e) => handler(sender, e));
    }

    protected void Raise(PropertyChangingEventArgs e)
    {
        if (!IsDisposed && rare?.PropertyChanging is { } handlers)
            Query.Observer.Call(handlers, this, e, static (handler, sender, e) => handler(sender, e));
    }

    protected void Remove<THandler>(ref THandler? handlers, ref THandler? newcomers, THandler? handler)
        where THandler : Delegate
    {
        lock (this)
        {
            var left = (THandler?)Delegate.Remove(newcomers, handler);
            if (left == newcomers)
                handlers = (THandler?)Delegate.Remove(handlers, handler);
            newcomers = left;
        }
    }

    protected void RaiseReordered() =>
        Raise(rare?.Reordered);

    void ISteps.WhenTaken(Action act)
    {
        (Uncommon.WaitingForSteps ??= []).Add(act);
    }

    /// <summary>
    /// Has those read this again who waited for the last step of a change
    /// </summary>
    internal void StepsAreTaken()
    {
        if (rare?.WaitingForSteps is not { } those)
            return;
        rare.WaitingForSteps = null;
        foreach (var act in those)
            act();
    }

    internal abstract void Tell(in Change<T> change, bool isCountChanged);

    internal abstract void TellChanging();

    internal virtual void TellFaultChanged()
    {
    }

    internal virtual void TellFaultChanging()
    {
    }

    /// <summary>
    /// Puts the handlers which were set aside with the others
    /// </summary>
    internal virtual void WelcomeNewcomers()
    {
        propertyChanged += newPropertyChanged;
        newPropertyChanged = null;
    }

    /// <summary>
    /// What few consumers use, made when one does
    /// </summary>
    sealed class Rare
    {
        internal EventHandler? Disposed;
        internal EventHandler? Disposing;
        internal PropertyChangingEventHandler? PropertyChanging;
        internal EventHandler? Reordered;
        internal HashSet<Action>? WaitingForSteps;
    }
}
