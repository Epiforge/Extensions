namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

[TestClass]
[DoNotParallelize]
public class OwnersOutOfStep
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

    static readonly FieldInfo outOfStepSeam = typeof(ExpressionObserverOptions).Assembly.GetType("Epiforge.Extensions.Expressions.Observable.Query.ObservableQuerySeams")!.GetField("OutOfStep", BindingFlags.Static | BindingFlags.NonPublic)!;

    [TestCleanup]
    public void Cleanup() =>
        outOfStepSeam.SetValue(null, null);

    static IEnumerable<Exception> Flattened(Exception? fault) =>
        fault switch
        {
            null => [],
            AggregateException aggregate => aggregate.InnerExceptions.SelectMany(Flattened),
            _ => [fault]
        };

    [TestMethod]
    [DataRow("where")]
    [DataRow("select")]
    [DataRow("order by")]
    public void AnOwnerOutOfStepReportsAndShowsItAndIsPutRightAtItsSourcesNextChange(string kind)
    {
        var collectionObserver = ElementObservation.Observer(true);
        var reports = new List<CollectionObserverUnhandledExceptionEventArgs>();
        collectionObserver.UnhandledException += (_, e) =>
        {
            reports.Add(e);
            e.Handled = true;
        };
        var cells = new ObservableRangeCollection<Cell>([new Cell { Value = 1 }, new Cell { Value = 2 }]);
        using var sourceQuery = collectionObserver.ObserveReadOnlyList(cells);
        IObservableCollectionQuery<int> query = kind switch
        {
            "where" => sourceQuery.ObserveWhere(cell => cell.Value > 0).ObserveSelect(cell => cell.Value),
            "select" => sourceQuery.ObserveSelect(cell => cell.Value),
            _ => sourceQuery.ObserveOrderBy(cell => cell.Value).ObserveSelect(cell => cell.Value)
        };
        using (query)
        {
            var asked = 0;
            outOfStepSeam.SetValue(null, (Func<object, bool>)(_ => ++asked == 1));
            cells.Add(new Cell { Value = 3 });
            Assert.AreEqual(1, reports.Count);
            Assert.AreEqual(ObserverFaultKind.OwnerOutOfStep, reports[0].Kind);
            Assert.IsInstanceOfType<InvalidOperationException>(reports[0].Exception);
            CollectionAssert.AreEqual(new[] { 1, 2 }, query.ToArray());
            Assert.IsTrue(Flattened(query.OperationFault).Any(fault => fault is InvalidOperationException));
            cells.Add(new Cell { Value = 4 });
            CollectionAssert.AreEqual(new[] { 1, 2, 3, 4 }, query.ToArray());
            Assert.IsNull(query.OperationFault);
            Assert.AreEqual(1, reports.Count);
        }
    }
}
