namespace Epiforge.Extensions.Expressions.Observable
{
    /// <summary>
    /// Specifies whose code threw an exception the library caught and reported rather than let it reach whoever made a change
    /// </summary>
    public enum ObserverFaultKind
    {
        /// <summary>
        /// A handler of an event of a query or an observation; the handlers after it were still called
        /// </summary>
        ConsumerHandler = 0,

        /// <summary>
        /// The synchronization context or callback which a copy was to be told by; what it was to be told is kept until the next change
        /// </summary>
        ConsumerSynchronization = 1,

        /// <summary>
        /// The <c>add</c> or <c>remove</c> accessor of an event the library listens to
        /// </summary>
        EventAccessor = 2,

        /// <summary>
        /// Handlers which answered each change with another without end; the chain was ended, and the queries over what they changed may be out of date
        /// </summary>
        HandlerLoop = 3,

        /// <summary>
        /// A collection which could not be read; its query keeps what it had until the collection announces its next change
        /// </summary>
        OwnerOutOfStep = 4,

        /// <summary>
        /// The <see cref="IDisposable.Dispose"/> or <see cref="IAsyncDisposable.DisposeAsync"/> of an object an expression made
        /// </summary>
        ValueDisposal = 5
    }
}

namespace Epiforge.Extensions.Expressions.Observable.Query
{
    /// <summary>
    /// Represents an expression of a query which threw for an element
    /// </summary>
    /// <param name="element">The element</param>
    /// <param name="innerException">What the expression threw</param>
    public sealed class EvaluationFaultException(object? element, Exception innerException) :
        Exception("An expression of a query threw for an element", innerException)
    {
        /// <summary>
        /// Gets the element for which the expression threw
        /// </summary>
        public object? Element { get; } = element;
    }
}
