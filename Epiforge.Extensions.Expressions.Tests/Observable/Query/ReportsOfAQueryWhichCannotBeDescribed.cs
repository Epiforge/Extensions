namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

[TestClass]
[DoNotParallelize]
public class ReportsOfAQueryWhichCannotBeDescribed
{
    public sealed class Cell :
        INotifyPropertyChanged
    {
        int value;

        public bool RefusesToBeDescribed { get; init; }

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

        public override string ToString() =>
            RefusesToBeDescribed ? throw new InvalidOperationException("the cell refuses to be described") : $"cell {value}";
    }

    static readonly FieldInfo outOfStepSeam = typeof(ExpressionObserverOptions).Assembly.GetType("Epiforge.Extensions.Expressions.Observable.Query.ObservableQuerySeams")!.GetField("OutOfStep", BindingFlags.Static | BindingFlags.NonPublic)!;

    [TestCleanup]
    public void Cleanup() =>
        outOfStepSeam.SetValue(null, null);

    static Exception? Caught(Action action)
    {
        try
        {
            action();
            return null;
        }
        catch (Exception ex)
        {
            return ex;
        }
    }

    static IEnumerable<Exception> Flattened(Exception? fault) =>
        fault switch
        {
            null => [],
            AggregateException aggregate => aggregate.InnerExceptions.SelectMany(Flattened),
            _ => [fault]
        };

    /// <summary>
    /// An owner out of step over a source whose description runs an appended element's <see cref="object.ToString"/>, which throws, shows that it is out of step, reports it, lets nothing out of the change and is put right at its source's next change (R2-5)
    /// </summary>
    [TestMethod]
    [DataRow("where")]
    [DataRow("select")]
    [DataRow("order by")]
    public void AnOwnerOutOfStepWhichCannotBeDescribedShowsItAndLetsNothingOutOfTheChange(string kind)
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
        using var appended = sourceQuery.ObserveAppend(new Cell { Value = 9, RefusesToBeDescribed = true });
        IObservableCollectionQuery<int> query = kind switch
        {
            "where" => appended.ObserveWhere(cell => cell.Value > 0).ObserveSelect(cell => cell.Value),
            "select" => appended.ObserveSelect(cell => cell.Value),
            _ => appended.ObserveOrderBy(cell => cell.Value).ObserveSelect(cell => cell.Value)
        };
        using (query)
        {
            var asked = 0;
            outOfStepSeam.SetValue(null, (Func<object, bool>)(_ => ++asked == 1));
            var thrown = Caught(() => cells.Add(new Cell { Value = 3 }));
            Assert.IsNull(thrown, $"the change threw {thrown}");
            Assert.AreEqual(1, reports.Count, string.Join("; ", reports.Select(report => $"{report.Kind}: {report.Exception.Message}")));
            Assert.AreEqual(ObserverFaultKind.OwnerOutOfStep, reports[0].Kind);
            CollectionAssert.AreEqual(new[] { 1, 2, 9 }, query.ToArray());
            Assert.IsTrue(Flattened(query.OperationFault).Any(fault => fault is InvalidOperationException), $"the query showed {query.OperationFault}");
            Assert.IsNull(Caught(() => cells.Add(new Cell { Value = 4 })));
            CollectionAssert.AreEqual(new[] { 1, 2, 3, 4, 9 }, query.ToArray());
            Assert.IsNull(query.OperationFault);
            Assert.AreEqual(1, reports.Count);
        }
    }

    /// <summary>
    /// A chain of handlers' changes in a query over a source whose description runs an appended element's <see cref="object.ToString"/>, which throws, is reported at the bound and at each doubling, takes every change of the chain and lets nothing out of the change which began it (R2-5)
    /// </summary>
    [TestMethod]
    [DataRow("where")]
    [DataRow("select")]
    [DataRow("order by")]
    public void AChainOfHandlersChangesInAQueryWhichCannotBeDescribedIsReportedAndGoesOn(string kind)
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
        using var appended = sourceQuery.ObserveAppend(new Cell { Value = 7, RefusesToBeDescribed = true });
        INotifyCollectionChanged query = kind switch
        {
            "where" => appended.ObserveWhere(cell => cell.Value % 2 == 0),
            "select" => appended.ObserveSelect(cell => cell.Value),
            _ => appended.ObserveOrderBy(cell => cell.Value)
        };
        var changes = 0;
        query.CollectionChanged += (_, _) =>
        {
            if (changes++ < generations)
                moving.Value = kind == "order by" ? 10 - moving.Value : moving.Value + 1;
        };
        var thrown = Caught(() => moving.Value = kind == "order by" ? 10 : 1);
        ((IDisposable)query).Dispose();
        Assert.IsNull(thrown, $"the change threw {thrown}");
        Assert.AreEqual(generations + 1, changes);
        Assert.AreEqual(2, reports.Count, string.Join("; ", reports.Select(report => $"{report.Kind}: {report.Exception.Message}")));
        Assert.IsTrue(reports.All(report => report.Kind == ObserverFaultKind.HandlerLoop && report.Exception is InvalidOperationException));
    }
}
