namespace Epiforge.Extensions.Expressions.Observable;

/// <summary>
/// Provides data for a report of an exception which the library caught rather than let it leave a change, or which it made to report a condition; a report no handler marks as handled is thrown on the thread pool
/// </summary>
public abstract class ObserverUnhandledExceptionEventArgs :
    HandledEventArgs
{
    private protected ObserverUnhandledExceptionEventArgs(Exception exception, ObserverFaultKind kind, object? subject)
    {
        Exception = exception;
        Kind = kind;
        Subject = subject;
    }

    /// <summary>
    /// Gets the exception being reported
    /// </summary>
    public Exception Exception { get; }

    /// <summary>
    /// Gets whose code threw the exception, or which condition the library reported
    /// </summary>
    public ObserverFaultKind Kind { get; }

    /// <summary>
    /// Gets the object whose code threw the exception, or <see langword="null"/> where there is none or it is not known
    /// </summary>
    public object? Subject { get; }

    /// <summary>
    /// Raises this report on the event of the observer it is for
    /// </summary>
    internal abstract void RaiseOnObserver();
}
