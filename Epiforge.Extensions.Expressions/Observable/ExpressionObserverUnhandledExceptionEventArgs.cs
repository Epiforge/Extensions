namespace Epiforge.Extensions.Expressions.Observable;

/// <summary>
/// Provides data for <see cref="ExpressionObserver.UnhandledException"/>
/// </summary>
public sealed class ExpressionObserverUnhandledExceptionEventArgs :
    ObserverUnhandledExceptionEventArgs
{
    internal ExpressionObserverUnhandledExceptionEventArgs(ExpressionObserver observer, Exception exception, ObserverFaultKind kind, object? subject, IObservableExpression observation) :
        base(exception, kind, subject)
    {
        this.observer = observer;
        Observation = observation;
    }

    readonly ExpressionObserver observer;

    /// <summary>
    /// Gets the observation whose change the exception arose in: where the work was shared by several, the first of those handed out, in the order they came to depend on it, which is the consumer's own and is never disposed of by the library
    /// </summary>
    public IObservableExpression Observation { get; }

    internal override void RaiseOnObserver() =>
        observer.OnUnhandledException(this);
}
