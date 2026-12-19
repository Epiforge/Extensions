namespace Epiforge.Extensions.Expressions.Observable.Query;

/// <summary>
/// Represents the result of an observable query
/// </summary>
/// <remarks>
/// Each call which produces one of these returns a distinct instance, even when the query itself is shared; disposing it releases only that observation.
/// Where <see cref="Thread.Interrupt"/> ends the adding or removing of a handler of something observed, the observer does it again the next time it is used by a thread which no interrupt is owed, by reading a query as by anything else; so a handler an interrupted <see cref="IDisposable.Dispose"/> left stays on what was observed until then, and for as long as the observer is never used again. What an interrupt ended the reading of for a change is read again then as well, before the query is read, so that the read gives what the source does; one made in a handler of a query which raises its changes holding a lock, or as another thread is reading the same again, gives what the query held, and the next gives the rest. On a thread of the thread pool an interrupt the library meets is never left set on the thread, whose next wait could be the pool's own: the outermost call into the library gives it back, thrown out of a call which may throw (a read, a handler's removal) once the call reaches its end, and reported (<see cref="ObserverFaultKind.Interrupt"/>) from one which throws nothing (the making of a query, a handler's addition, a disposal), from a change of a source, which has others yet to tell of the change, or from one which ends by throwing another exception, which goes on in its place
/// </remarks>
public interface IObservableQuery :
    IDisposable,
    IDisposalStatus,
    INotifyDisposed,
    INotifyDisposing,
    INotifyPropertyChanged,
    INotifyPropertyChanging
{
    /// <summary>
    /// Gets the number of cached observable queries
    /// </summary>
    int CachedObservableQueries { get; }

    /// <summary>
    /// Gets the collection observer used to observe this collection
    /// </summary>
    ICollectionObserver CollectionObserver { get; }
}
