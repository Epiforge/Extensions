namespace Epiforge.Extensions.Expressions.Observable.Query;

/// <summary>
/// A copy which a synchronization context makes the changes to
/// </summary>
sealed class CopyOnContext<T>(Query<T> over, SynchronizationContext context) :
    Copy<T>(over, context)
{
    protected override void Ask() =>
        context.Post(static copy => ((CopyOnContext<T>)copy!).CatchUp(), this);

    protected override void Refused(Exception exception) =>
        Observer.Report(exception, ObserverFaultKind.ConsumerSynchronization, context);
}
