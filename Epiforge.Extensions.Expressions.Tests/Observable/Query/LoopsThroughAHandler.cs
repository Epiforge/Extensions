namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

[TestClass]
public class LoopsThroughAHandler
{
    public sealed class Cell :
        INotifyPropertyChanged
    {
        int value;

        public int Value
        {
            get => value;
            set
            {
                this.value = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Value)));
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged;
    }

    [TestMethod]
    [DataRow("where")]
    [DataRow("select")]
    [DataRow("order by")]
    public void AChainOfHandlersChangesPastTheBoundIsReportedAtTheBoundAndAtEachDoublingAndGoesOn(string kind)
    {
        const int generations = 2100;
        var collectionObserver = ElementObservation.Observer(true);
        var reports = new List<CollectionObserverUnhandledExceptionEventArgs>();
        collectionObserver.UnhandledException += (_, e) =>
        {
            reports.Add(e);
            e.Handled = true;
        };
        var moving = new Cell { Value = 0 };
        var cells = new ObservableRangeCollection<Cell>([moving, new Cell { Value = 5 }]);
        using var sourceQuery = collectionObserver.ObserveReadOnlyList(cells);
        INotifyCollectionChanged query = kind switch
        {
            "where" => sourceQuery.ObserveWhere(cell => cell.Value % 2 == 0),
            "select" => sourceQuery.ObserveSelect(cell => cell.Value),
            _ => sourceQuery.ObserveOrderBy(cell => cell.Value)
        };
        var changes = 0;
        query.CollectionChanged += (_, _) =>
        {
            if (changes++ < generations)
                moving.Value = kind == "order by" ? 10 - moving.Value : moving.Value + 1;
        };
        moving.Value = kind == "order by" ? 10 : 1;
        ((IDisposable)query).Dispose();
        Assert.AreEqual(generations + 1, changes);
        Assert.AreEqual(2, reports.Count, string.Join("; ", reports.Select(report => report.Exception.Message)));
        Assert.IsTrue(reports.All(report => report.Kind == ObserverFaultKind.HandlerLoop && report.Exception is InvalidOperationException));
    }

    static int LocksHeldByThisThread() =>
        (int)typeof(ExpressionObserver).Assembly.GetType("Epiforge.Extensions.Expressions.Observable.ObserverReports", true)!.GetField("locksHeld", BindingFlags.NonPublic | BindingFlags.Static)!.GetValue(null)!;

    /// <summary>
    /// A chain of handlers' changes begun by a change an ordinary query delivers to a query, holding its own change lock as it does, is reported once the thread holds no lock of the library, so that no handler of the report runs under one (R2-1)
    /// </summary>
    [TestMethod]
    [DataRow("where")]
    [DataRow("select")]
    [DataRow("order by")]
    public void AChainOfHandlersChangesBegunByAnOrdinaryQuerysDeliveryIsReportedHoldingNoLock(string kind)
    {
        const int generations = 2100;
        var collectionObserver = ElementObservation.Observer(true);
        var reports = new List<CollectionObserverUnhandledExceptionEventArgs>();
        var locksHeldAtReports = new List<int>();
        collectionObserver.UnhandledException += (_, e) =>
        {
            reports.Add(e);
            locksHeldAtReports.Add(LocksHeldByThisThread());
            e.Handled = true;
        };
        var moving = new Cell { Value = 0 };
        var cells = new ObservableRangeCollection<Cell>([new Cell { Value = 5 }]);
        using var sourceQuery = collectionObserver.ObserveReadOnlyList(cells);
        using var distinct = sourceQuery.ObserveDistinct();
        INotifyCollectionChanged query = kind switch
        {
            "where" => distinct.ObserveWhere(cell => cell.Value % 2 == 0),
            "select" => distinct.ObserveSelect(cell => cell.Value),
            _ => distinct.ObserveOrderBy(cell => cell.Value)
        };
        var changes = 0;
        query.CollectionChanged += (_, _) =>
        {
            if (changes++ < generations)
                moving.Value = kind == "order by" ? 10 - moving.Value : moving.Value + 1;
        };
        cells.Add(moving);
        ((IDisposable)query).Dispose();
        Assert.IsTrue(changes > generations, $"the chain stopped after {changes} changes");
        Assert.AreNotEqual(0, reports.Count, "the chain was never reported");
        Assert.IsTrue(reports.All(report => report.Kind == ObserverFaultKind.HandlerLoop), string.Join("; ", reports.Select(report => $"{report.Kind}: {report.Exception.Message}")));
        CollectionAssert.AreEqual(new int[reports.Count], locksHeldAtReports.ToArray(), $"locks held as each report was raised: {string.Join(",", locksHeldAtReports)}");
    }
}
