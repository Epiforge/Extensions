namespace Epiforge.Extensions.Expressions.Observable.Query;

/// <summary>
/// What a consumer is handed to read a query and listen to it through
/// </summary>
interface IObservableQueryHandle
{
    /// <summary>
    /// Gets the query this hands the consumer
    /// </summary>
    ObservableQuery Query { get; }
}
