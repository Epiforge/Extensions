namespace Epiforge.Extensions.Expressions.Observable;

/// <summary>
/// Specifies whose code threw an exception the library caught and reported rather than let it leave a change, or which condition the library reported as an exception it made
/// </summary>
/// <remarks>
/// <see cref="ExpressionObserver.UnhandledException"/> reports <see cref="ConsumerHandler"/>, <see cref="ValueDisposal"/>, <see cref="EventAccessor"/> and <see cref="LibraryDefect"/>. <see cref="Query.CollectionObserver.UnhandledException"/> reports every kind
/// </remarks>
public enum ObserverFaultKind
{
    /// <summary>
    /// A handler of an event of an observation or a query, which was called and threw; the handlers after it were still called. Consumer code is code the library called and does not own, whether the consumer's own or a dependency's; the kind names where the library's boundary was crossed, not who wrote the code
    /// </summary>
    ConsumerHandler,

    /// <summary>
    /// The <see cref="IDisposable.Dispose"/> of a value the library made and let go of, whether replaced or no longer needed, which threw; the values after it were still disposed of
    /// </summary>
    ValueDisposal,

    /// <summary>
    /// The <c>add</c> or <c>remove</c> accessor of an event the library subscribes to or unsubscribes from, which threw; the change it served went on
    /// </summary>
    EventAccessor,

    /// <summary>
    /// A defect of the library; where it ended an evaluation with no answer, the unit it was evaluating is shown in the query's operation fault as an <see cref="Query.UnsettledUnitException"/> until it is evaluated again with one, and where it ended a synchronizing query's delivery, the query shows itself out of step with its source, as <see cref="OwnerOutOfStep"/> is reported, until its next change is delivered as a copy of its source
    /// </summary>
    LibraryDefect,

    /// <summary>
    /// A query which found what it holds out of step with its source, which it shows in its operation fault until a copy of its source puts it right
    /// </summary>
    OwnerOutOfStep,

    /// <summary>
    /// A chain of changes, each made by a handler of the change before it, which passed the library's bound on generations; the chain goes on, and is reported again each time the count of generations doubles
    /// </summary>
    HandlerLoop,

    /// <summary>
    /// The synchronization context or callback a synchronizing query was given, which threw as the query delivered to it; what it was delivering waits for the query's next delivery. Consumer code is code the library called and does not own, whether the consumer's own or a dependency's; the kind names where the library's boundary was crossed, not who wrote the code
    /// </summary>
    ConsumerSynchronization,

    /// <summary>
    /// An interrupt of a thread of the pool, which the library met where it could neither throw it out of the call it met it in, as one which throws nothing, or a change of a source which has others yet to tell of it, nor set it again on the thread, whose next wait could be the pool's own and end the process; the exception reported names the call, and holds the interrupt as its inner exception
    /// </summary>
    Interrupt,

    /// <summary>
    /// A comparer the library was given, or the <see cref="object.Equals(object)"/>, <see cref="object.GetHashCode"/> or <see cref="IComparable.CompareTo(object)"/> of a value it compared or kept by, which threw where no fault of a query shows it, or as a dictionary query kept on a synchronization context applied a change, which that query also shows as its fault until its next change; the exception reported names no subject, since the library can't tell whether the comparer or one of the values threw it. Consumer code is code the library called and does not own, whether the consumer's own or a dependency's; the kind names where the library's boundary was crossed, not who wrote the code
    /// </summary>
    ConsumerComparison
}
