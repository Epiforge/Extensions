namespace Epiforge.Extensions.Expressions.Observable.Query;

/// <summary>
/// Represents the result of a scalar observable query
/// </summary>
/// <typeparam name="TResult">The type of the result</typeparam>
/// <remarks>
/// A result which one change reaches by several paths may tell a state in between; the last one told is right.
/// </remarks>
public interface IObservableScalarQuery<TResult> :
    IObservableQuery
{
    /// <summary>
    /// Gets the outcome of aggregating the query
    /// </summary>
    /// <remarks>
    /// While there is a fault, the result is the default of its type. One element for which an expression throws is enough for that, also in a query below this one. So look at the fault before you use the result, also in a lambda expression which reads it.
    /// </remarks>
    (Exception? Fault, TResult Result) Evaluation { get; }

    /// <summary>
    /// Continuously applies a transform function to the result of the query
    /// </summary>
    /// <typeparam name="TTransform">The type returned by the transform function</typeparam>
    /// <param name="transform">The transform function</param>
    /// <returns>The transformation of the result of the query</returns>
    /// <remarks>
    /// The function is applied again when the result of the query changes, or something the function reads of it. While the query has a fault it isn't applied, and the transformation has the same fault.
    /// </remarks>
    [return: DisposeWhenDiscarded]
    IObservableScalarQuery<TTransform> ObserveTransform<TTransform>(Expression<Func<TResult, TTransform>> transform);
}
