namespace Epiforge.Extensions.Expressions.Observable;

/// <summary>
/// Provides data for a report of an exception which the library caught rather than let it reach whoever made a change; a report no handler marks as handled is thrown on the thread pool
/// </summary>
/// <param name="exception">The exception being reported</param>
/// <param name="kind">Whose code threw it</param>
/// <param name="subject">The object whose code threw it, if it is known</param>
public sealed class ObserverUnhandledExceptionEventArgs(Exception exception, ObserverFaultKind kind, object? subject) :
    HandledEventArgs
{
    /// <summary>
    /// Gets the exception being reported
    /// </summary>
    public Exception Exception { get; } = exception;

    /// <summary>
    /// Gets whose code threw the exception
    /// </summary>
    public ObserverFaultKind Kind { get; } = kind;

    /// <summary>
    /// Gets the object whose code threw the exception, or <c>null</c> if it is not known
    /// </summary>
    public object? Subject { get; } = subject;
}
