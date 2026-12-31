namespace Epiforge.Extensions.Expressions.Observable.Query;

/// <summary>
/// The one source an observer has for a list, whatever type its elements are taken for
/// </summary>
interface ISource
{
    /// <summary>
    /// Yields a query of the same elements as another type, which the caller lets go of once done with it, or null if the list may have others for that type
    /// </summary>
    Query<TElement>? As<TElement>();
}
