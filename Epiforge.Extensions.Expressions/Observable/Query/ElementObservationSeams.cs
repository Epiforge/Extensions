namespace Epiforge.Extensions.Expressions.Observable.Query;

/// <summary>
/// Where a test may act as a query lets go of what it holds for an occurrence of an element, which nothing but a test sets
/// </summary>
static class ElementObservationSeams
{
    /// <summary>
    /// Done by a thread which changes what a query keeps for an occurrence whose observation could not be built, with the query, before its writing of it
    /// </summary>
    internal static Action<object>? Changing = null;
}
