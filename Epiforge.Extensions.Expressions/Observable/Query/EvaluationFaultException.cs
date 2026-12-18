namespace Epiforge.Extensions.Expressions.Observable.Query;

/// <summary>
/// Wraps an exception which occurred while evaluating an element
/// </summary>
[Serializable]
public sealed class EvaluationFaultException :
    Exception
{
    /// <summary>
    /// Initializes a new instance of <see cref="EvaluationFaultException"/>
    /// </summary>
    /// <param name="element">The element for which the exception during evaluation occurred</param>
    /// <param name="innerException">The exception that occurred</param>
    public EvaluationFaultException(object? element, Exception innerException) :
        base($"Encountered exception while evaluating element: {element}", innerException) =>
        Element = element;

    /// <summary>
    /// Initializes a new instance of <see cref="EvaluationFaultException"/> naming the occurrence whose evaluation faulted by an object the query owns, by which the query finds it again without comparing elements
    /// </summary>
    internal EvaluationFaultException(object? element, Exception innerException, object occurrence) :
        this(element, innerException) =>
        this.occurrence = occurrence;

    [NonSerialized]
    object? occurrence;

    /// <summary>
    /// Gets or sets the object the query owns which names the occurrence whose evaluation faulted, where the query named one; it is set anew as the query hands the occurrence to another object
    /// </summary>
    internal object? Occurrence
    {
        get => occurrence;
        set => occurrence = value;
    }

    /// <summary>
    /// Gets the element for which the exception during evaluation occurred
    /// </summary>
    public object? Element { get; }
}
