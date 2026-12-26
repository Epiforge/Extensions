namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

using static MadeValuesHeldOutOfSight;

public partial class EventualQueries
{
    static CollectionObserver Observer(ConcurrentQueue<Exception> reports)
    {
        var observer = CollectionObserverHelpers.Create();
        observer.UnhandledException += (_, e) =>
        {
            e.Handled = true;
            reports.Enqueue(e.Exception);
        };
        return observer;
    }

    /// <summary>
    /// A query disposed of while its source is being reset lets go of it and reports nothing
    /// </summary>
    [Soak]
    [DataRow("a lock")]
    [DataRow("a callback")]
    public void AQueryDisposedOfAsItsSourceIsResetReportsNothing(string kind)
    {
        var reports = new ConcurrentQueue<Exception>();
        var source = new ObservableRangeCollection<int>([1]);
        using var observed = Observer(reports).ObserveReadOnlyList(source);
        var isDone = false;
        var changing = Begun(() =>
        {
            for (var i = 0; !Volatile.Read(ref isDone); ++i)
                source.Reset([i]);
        });
        for (var play = 0; play < 2000; ++play)
        {
            var query = Eventually(observed, kind);
            Thread.SpinWait(play % 20 * 20);
            query.Dispose();
        }
        Volatile.Write(ref isDone, true);
        changing();
        Assert.AreEqual(0, reports.Count, $"{(reports.TryPeek(out var reported) ? reported : null)}");
    }
}
