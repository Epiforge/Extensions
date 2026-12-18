namespace Epiforge.Extensions.Expressions.Observable.Query;

/// <summary>
/// Where a test may act as a query lets go of what it holds for an occurrence of an element, which nothing but a test sets
/// </summary>
static class ElementObservationSeams
{
    /// <summary>
    /// Done by a thread which changes what a query keeps of the observations it holds, with the query, between its reading of that and its writing of it
    /// </summary>
    internal static Action<object>? Changing = null;
}

/// <summary>
/// What an occurrence of an element holds where a query shares one observation of the element among its occurrences and another occurrence holds the observation itself: the observation's evaluation, announced to the occurrence's handlers as the observation announces it, after the handlers of the occurrences which arrived before it, so that each occurrence takes the change and publishes for itself
/// </summary>
/// <remarks>
/// Letting go of it lets go of the occurrence's share of the observation, which is disposed of with the last share
/// </remarks>
sealed class ElementObservationView<TArgument, TResult> :
    IObservableExpression<TArgument, TResult>,
    IHandlerFaultReporter,
    IHeldForOccurrence
{
    internal ElementObservationView(ObservableQuery owner, ObservableQuery.SharedElementObservation share, IObservableExpression<TArgument, TResult> shared)
    {
        this.owner = owner;
        this.share = share;
        this.shared = shared;
        shared.PropertyChanging += SharedPropertyChanging;
        shared.PropertyChanged += SharedPropertyChanged;
    }

    readonly ObservableQuery owner;
    readonly ObservableQuery.SharedElementObservation share;
    readonly IObservableExpression<TArgument, TResult> shared;
    EventHandler[]? disposedHandlers;
    EventHandler[]? disposingHandlers;
    int disposed;
    /// <summary>
    /// The handlers of <see cref="PropertyChanged"/>: nothing, one handler held as itself, or an array of two or more
    /// </summary>
    object? propertyChanged;
    /// <summary>
    /// The handlers of <see cref="PropertyChanging"/>, kept as those of <see cref="PropertyChanged"/> are
    /// </summary>
    object? propertyChanging;

    public TArgument Argument =>
        shared.Argument;

    public IReadOnlyList<object?> Arguments =>
        shared.Arguments;

    public (Exception? Fault, TResult Result) Evaluation =>
        shared.Evaluation;

    public bool IsDisposed =>
        Volatile.Read(ref disposed) != 0;

    public IExpressionObserver Observer =>
        shared.Observer;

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

    public event PropertyChangedEventHandler? PropertyChanged
    {
        add => EventHandlers.AddToLoneOrSeveral(ref propertyChanged, value);
        remove => EventHandlers.RemoveFromLoneOrSeveral(ref propertyChanged, value);
    }

    public event PropertyChangingEventHandler? PropertyChanging
    {
        add => EventHandlers.AddToLoneOrSeveral(ref propertyChanging, value);
        remove => EventHandlers.RemoveFromLoneOrSeveral(ref propertyChanging, value);
    }

    /// <summary>
    /// Lets go of the occurrence's share of the observation, with the owning query's lock held, disposing of the observation where this was its last share
    /// </summary>
    public void Dispose() =>
        LetGo(out _)?.Dispose();

    /// <summary>
    /// Lets go of the occurrence's share of the observation, yielding the observation where this was its last share
    /// </summary>
    public IDisposable? LetGo(out Exception? thrown)
    {
        thrown = null;
        if (Interlocked.Exchange(ref disposed, 1) != 0)
            return null;
        var e = EventArgs.Empty;
        EventHandlers.Raise(Volatile.Read(ref disposingHandlers), this, e, this);
        shared.PropertyChanging -= SharedPropertyChanging;
        shared.PropertyChanged -= SharedPropertyChanged;
        var isLast = owner.LetsGoOf(share);
        EventHandlers.Raise(Volatile.Read(ref disposedHandlers), this, e, this);
        return isLast ? shared : null;
    }

    /// <summary>
    /// Has the shared observation report what a handler of this occurrence threw, as it reports what its own handlers throw, and otherwise lets it leave the announcement, as the observation's own handler would
    /// </summary>
    void IHandlerFaultReporter.ReportHandlerFault(Exception exception, Delegate handler)
    {
        if (shared is IHandlerFaultReporter reporter)
            reporter.ReportHandlerFault(exception, handler);
        else
            ExceptionDispatchInfo.Throw(exception);
    }

    void SharedPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (!IsDisposed)
            EventHandlers.RaiseLoneOrSeveral(Volatile.Read(ref propertyChanged), this, e, this);
    }

    void SharedPropertyChanging(object? sender, PropertyChangingEventArgs e)
    {
        if (!IsDisposed)
            EventHandlers.RaiseLoneOrSeveral(Volatile.Read(ref propertyChanging), this, e, this);
    }

    public override string? ToString() =>
        shared.ToString();
}
