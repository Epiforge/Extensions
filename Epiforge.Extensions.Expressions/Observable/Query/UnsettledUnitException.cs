namespace Epiforge.Extensions.Expressions.Observable.Query;

/// <summary>
/// Represents a unit of a query which a defect of the library left with no answer, shown in the query's operation fault until the unit is evaluated again with one
/// </summary>
public sealed class UnsettledUnitException :
    Exception
{
    internal UnsettledUnitException(object? element, Exception innerException) :
        base($"A defect of the library left the evaluation of this element with no answer: {TraceLogging.Described(element)}", innerException) =>
        Element = element;

    /// <summary>
    /// Gets the element whose unit has no answer
    /// </summary>
    public object? Element { get; }

    /// <summary>
    /// Gets or sets the object the query owns which names the unit, by which the query finds this again without comparing elements
    /// </summary>
    internal object? Occurrence { get; set; }
}
