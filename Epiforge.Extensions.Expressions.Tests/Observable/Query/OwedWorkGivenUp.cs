namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// Work owed which an interrupt ends each time it is done again is given up, and the report of giving it up says what is left undone
/// </summary>
[TestClass]
public class OwedWorkGivenUp
{
    /// <summary>
    /// A collection which has the thread taking a handler off it interrupted each time, before it does
    /// </summary>
    sealed class Interrupting(IEnumerable<int> items) :
        ObservableRangeCollection<int>(items)
    {
        public override event NotifyCollectionChangedEventHandler? CollectionChanged
        {
            add => base.CollectionChanged += value;
            remove
            {
                Thread.CurrentThread.Interrupt();
                Thread.Sleep(Timeout.Infinite);
                base.CollectionChanged -= value;
            }
        }
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ADisposalGivenUpIsReportedAsLeavingAHandlerForGood(bool observesElementsDirectly)
    {
        var reports = new ConcurrentQueue<(ObserverFaultKind Kind, string Message)>();
        var observer = ElementObservation.Observer(observesElementsDirectly);
        observer.UnhandledException += (_, e) =>
        {
            e.Handled = true;
            reports.Enqueue((e.Kind, e.Exception.Message));
        };
        using var other = observer.ObserveReadOnlyList(new ObservableRangeCollection<int>([1]));
        var source = new Interrupting([1, 2]);
        var query = observer.ObserveReadOnlyList(source);
        InterruptedPlays.OnAThread(query.Dispose);
        for (var use = 0; use < 80 && reports.IsEmpty; ++use)
            InterruptedPlays.OnAThread(() => _ = other.Count);
        Assert.AreEqual(1, reports.Count, string.Join(Environment.NewLine, reports));
        var (kind, message) = reports.Single();
        Assert.AreEqual(ObserverFaultKind.LibraryDefect, kind);
        StringAssert.Contains(message, "for good", "the report does not say that what a disposal lets go of may be held for good");
    }
}
