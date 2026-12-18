namespace Epiforge.Extensions.Expressions.Observable.Query;

/// <summary>
/// Provides data for <see cref="CollectionObserver.UnhandledException"/>
/// </summary>
public sealed class CollectionObserverUnhandledExceptionEventArgs :
    ObserverUnhandledExceptionEventArgs
{
    internal CollectionObserverUnhandledExceptionEventArgs(CollectionObserver observer, Exception exception, ObserverFaultKind kind, object? subject, IObservableQuery? query, bool ownsQuery) :
        base(exception, kind, subject)
    {
        this.observer = observer;
        this.ownsQuery = ownsQuery;
        Query = query;
    }

    readonly CollectionObserver observer;
    readonly bool ownsQuery;

    /// <summary>
    /// Gets the query whose change the exception arose in, or <see langword="null"/> where the report arose in no query's change, as for a handler of <see cref="CollectionObserver.QueriesDeadlocked"/>
    /// </summary>
    /// <remarks>
    /// Where the report arose in the query's own work rather than in a handler of a reference the consumer holds, this is a reference the report made for the length of its raise: it is disposed of once every handler of the event has returned, and disposing of it, sooner or later, releases nothing any holder of the query has
    /// </remarks>
    public IObservableQuery? Query { get; }

    internal override void RaiseOnObserver()
    {
        try
        {
            observer.OnUnhandledException(this);
        }
        finally
        {
            if (ownsQuery)
                Query?.Dispose();
        }
    }
}
