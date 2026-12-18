namespace Epiforge.Extensions.Expressions.Observable;

/// <summary>
/// What reports an exception a handler of one of its events threw, which the raise caught rather than let it leave the change
/// </summary>
interface IHandlerFaultReporter
{
    /// <summary>
    /// Reports the specified exception, which the specified handler threw
    /// </summary>
    void ReportHandlerFault(Exception exception, Delegate handler);
}
