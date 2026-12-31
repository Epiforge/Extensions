namespace Epiforge.Extensions.Expressions.Observable.Query;

/// <summary>
/// A copy which a callback of the app's has a thread of the pool make the changes to, or whichever thread it pleases, in the execution context of nobody, since a lock held by whoever made the change or the copy isn't held there
/// </summary>
sealed class CopyByCallback<T>(Query<T> over, object context, CollectionSynchronizationCallback callback) :
    Copy<T>(over, context)
{
    /// <summary>
    /// What the consumer holds, which is what the callback is told of
    /// </summary>
    internal Handle<T>? Handle { get; set; }

    protected override void Ask() =>
        ThreadPool.UnsafeQueueUserWorkItem(static copy => copy.Call(), this, false);

    void Call()
    {
        try
        {
            callback(Handle!, context, CatchUp, true);
        }
        catch (Exception ex)
        {
            NoteAnswered();
            Refused(ex);
            return;
        }
        NoteAnswered();
    }

    protected override void Refused(Exception exception) =>
        Observer.Report(exception, ObserverFaultKind.ConsumerSynchronization, callback.Target);
}
