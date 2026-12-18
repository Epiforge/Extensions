namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

[TestClass]
[DoNotParallelize]
public class ReportsOfWhatHandlersThrow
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

    public sealed class HandlerException :
        Exception
    {
        public HandlerException() :
            base("a handler throws")
        {
        }
    }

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

    static IObservableCollectionQuery<int> Query(string kind, IObservableCollectionQuery<Cell> sourceQuery) =>
        kind switch
        {
            "where" => sourceQuery.ObserveWhere(cell => cell.Value > 0).ObserveSelect(cell => cell.Value),
            "select" => sourceQuery.ObserveSelect(cell => cell.Value),
            _ => sourceQuery.ObserveOrderBy(cell => cell.Value).ObserveSelect(cell => cell.Value)
        };

    static int[] Expected(string kind, IEnumerable<Cell> cells) =>
        kind switch
        {
            "where" => cells.Where(cell => cell.Value > 0).Select(cell => cell.Value).ToArray(),
            "select" => cells.Select(cell => cell.Value).ToArray(),
            _ => cells.Select(cell => cell.Value).OrderBy(value => value).ToArray()
        };

    static readonly FieldInfo unhandledSeam = typeof(ExpressionObserverOptions).Assembly.GetType("Epiforge.Extensions.Expressions.Observable.ObserverReportSeams")!.GetField("Unhandled", BindingFlags.Static | BindingFlags.NonPublic)!;

    static void SeeUnhandled(Action<Exception>? seen) =>
        unhandledSeam.SetValue(null, seen);

    [TestCleanup]
    public void Cleanup() =>
        UnhandledReports.Restore();

    [TestMethod]
    [DataRow("where", "element", true, true)]
    [DataRow("where", "element", false, true)]
    [DataRow("where", "source", true, true)]
    [DataRow("where", "source", false, true)]
    [DataRow("select", "element", true, true)]
    [DataRow("select", "element", false, true)]
    [DataRow("select", "source", true, true)]
    [DataRow("select", "source", false, true)]
    [DataRow("order by", "element", true, true)]
    [DataRow("order by", "element", false, true)]
    [DataRow("order by", "source", true, true)]
    [DataRow("order by", "source", false, true)]
    [DataRow("where", "element", true, false)]
    [DataRow("where", "element", false, false)]
    [DataRow("select", "source", true, false)]
    [DataRow("order by", "element", true, false)]
    public void AHandlerOfAQueryWhichThrowsIsReportedAndTheChangeReturns(string kind, string change, bool observesElementsDirectly, bool handled)
    {
        var collectionObserver = ElementObservation.Observer(observesElementsDirectly);
        var reports = new List<CollectionObserverUnhandledExceptionEventArgs>();
        collectionObserver.UnhandledException += (sender, e) =>
        {
            Assert.AreSame(collectionObserver, sender);
            reports.Add(e);
            e.Handled = handled;
        };
        var rethrown = new List<(Exception Exception, bool OnPool)>();
        using var rethrownSeen = new ManualResetEventSlim();
        SeeUnhandled(exception =>
        {
            lock (rethrown)
                rethrown.Add((exception, Thread.CurrentThread.IsThreadPoolThread));
            rethrownSeen.Set();
        });
        var cells = new ObservableRangeCollection<Cell>([new Cell { Value = 2 }, new Cell { Value = 5 }]);
        using var sourceQuery = collectionObserver.ObserveReadOnlyList(cells);
        using var query = Query(kind, sourceQuery);
        var thrown = new HandlerException();
        using var expected = UnhandledReports.Expect(report => !handled && report.Exception == thrown && report.Kind == ObserverFaultKind.ConsumerHandler);
        var later = 0;
        query.CollectionChanged += (_, _) => throw thrown;
        query.CollectionChanged += (_, _) => ++later;
        var raised = Caught(() =>
        {
            if (change == "element")
                cells[0].Value = 9;
            else
                cells.Add(new Cell { Value = 7 });
        });
        Assert.IsNull(raised);
        CollectionAssert.AreEqual(Expected(kind, cells), query.ToArray());
        Assert.IsTrue(later > 0);
        Assert.AreEqual(later, reports.Count);
        foreach (var report in reports)
        {
            Assert.AreSame(thrown, report.Exception);
            Assert.AreEqual(ObserverFaultKind.ConsumerHandler, report.Kind);
            Assert.AreSame(query, report.Query);
        }
        Assert.AreEqual(handled ? 0 : reports.Count, expected.Reports.Count);
        if (handled)
        {
            Assert.IsFalse(rethrownSeen.Wait(TimeSpan.FromMilliseconds(500)));
            return;
        }
        Assert.IsTrue(rethrownSeen.Wait(TimeSpan.FromSeconds(10)));
        lock (rethrown)
        {
            Assert.AreSame(thrown, rethrown[0].Exception);
            Assert.IsTrue(rethrown[0].OnPool);
        }
    }

    [TestMethod]
    [DataRow("where", true)]
    [DataRow("where", false)]
    [DataRow("select", true)]
    [DataRow("select", false)]
    [DataRow("order by", true)]
    [DataRow("order by", false)]
    public void AHandlerOfTheConsumersOnAnElementIsCalledPastAQueryHandlerWhichThrows(string kind, bool observesElementsDirectly)
    {
        var collectionObserver = ElementObservation.Observer(observesElementsDirectly);
        collectionObserver.UnhandledException += (_, e) => e.Handled = true;
        var cells = new ObservableRangeCollection<Cell>([new Cell { Value = 2 }, new Cell { Value = 5 }]);
        using var sourceQuery = collectionObserver.ObserveReadOnlyList(cells);
        using var query = Query(kind, sourceQuery);
        query.CollectionChanged += (_, _) => throw new HandlerException();
        var heard = 0;
        cells[0].PropertyChanged += (_, _) => ++heard;
        Caught(() => cells[0].Value = 9);
        Assert.AreEqual(1, heard);
        CollectionAssert.AreEqual(Expected(kind, cells), query.ToArray());
    }

    [TestMethod]
    [DataRow(true, true)]
    [DataRow(false, true)]
    [DataRow(true, false)]
    [DataRow(false, false)]
    public void AHandlerOfAnObservationWhichThrowsIsReportedAndTheChangeReturns(bool useDirectSubscription, bool handled)
    {
        var observer = ExpressionObserverHelpers.Create(useDirectSubscription);
        var reports = new List<ExpressionObserverUnhandledExceptionEventArgs>();
        observer.UnhandledException += (sender, e) =>
        {
            Assert.AreSame(observer, sender);
            reports.Add(e);
            e.Handled = handled;
        };
        Exception? rethrown = null;
        var onPool = false;
        using var rethrownSeen = new ManualResetEventSlim();
        SeeUnhandled(exception =>
        {
            rethrown = exception;
            onPool = Thread.CurrentThread.IsThreadPoolThread;
            rethrownSeen.Set();
        });
        var cell = new Cell { Value = 2 };
        using var observation = observer.Observe(c => c.Value * 10, cell);
        var thrown = new HandlerException();
        using var expected = UnhandledReports.Expect(report => !handled && report.Exception == thrown && report.Kind == ObserverFaultKind.ConsumerHandler);
        var later = 0;
        observation.PropertyChanged += (_, _) => throw thrown;
        observation.PropertyChanged += (_, _) => ++later;
        Assert.IsNull(Caught(() => cell.Value = 3));
        Assert.AreEqual((null, 30), observation.Evaluation);
        Assert.AreEqual(1, later);
        Assert.AreEqual(1, reports.Count);
        Assert.AreSame(thrown, reports[0].Exception);
        Assert.AreEqual(ObserverFaultKind.ConsumerHandler, reports[0].Kind);
        Assert.AreSame(observation, reports[0].Observation);
        Assert.AreEqual(handled ? 0 : 1, expected.Reports.Count);
        if (handled)
        {
            Assert.IsFalse(rethrownSeen.Wait(TimeSpan.FromMilliseconds(500)));
            return;
        }
        Assert.IsTrue(rethrownSeen.Wait(TimeSpan.FromSeconds(10)));
        Assert.AreSame(thrown, rethrown);
        Assert.IsTrue(onPool);
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void AReportOfAnObservationGivesItsArgumentsObserverAndEvaluationWithoutItsTypeArgument(bool useDirectSubscription)
    {
        var observer = ExpressionObserverHelpers.Create(useDirectSubscription);
        IReadOnlyList<object?>? arguments = null;
        IExpressionObserver? reportedObserver = null;
        (Exception? Fault, object? Result) evaluation = default;
        observer.UnhandledException += (_, e) =>
        {
            arguments = e.Observation.Arguments;
            reportedObserver = e.Observation.Observer;
            evaluation = e.Observation.Evaluation;
            e.Handled = true;
        };
        var cell = new Cell { Value = 2 };
        using var observation = observer.Observe(c => c.Value * 10, cell);
        observation.PropertyChanged += (_, _) => throw new HandlerException();
        cell.Value = 4;
        CollectionAssert.AreEqual(observation.Arguments.ToArray(), arguments!.ToArray());
        Assert.AreSame(observation.Observer, reportedObserver);
        Assert.AreEqual((null, (object?)40), evaluation);
    }

    [TestMethod]
    [DataRow("query", true)]
    [DataRow("query", false)]
    [DataRow("observation", true)]
    [DataRow("observation", false)]
    public void AHandlerOfDisposingOrDisposedWhichThrowsIsReportedAndTheDisposalReturns(string kind, bool useDirectSubscription)
    {
        var expressionObserver = ExpressionObserverHelpers.Create(useDirectSubscription);
        var collectionObserver = new CollectionObserver(expressionObserver);
        var reports = new List<ObserverUnhandledExceptionEventArgs>();
        expressionObserver.UnhandledException += (_, e) =>
        {
            reports.Add(e);
            e.Handled = true;
        };
        collectionObserver.UnhandledException += (_, e) =>
        {
            reports.Add(e);
            e.Handled = true;
        };
        var cell = new Cell { Value = 2 };
        var cells = new ObservableRangeCollection<Cell>([cell]);
        using var sourceQuery = collectionObserver.ObserveReadOnlyList(cells);
        IDisposable disposed;
        INotifyDisposing disposing;
        INotifyDisposed hasDisposed;
        if (kind == "query")
        {
            var query = sourceQuery.ObserveSelect(c => c.Value);
            (disposed, disposing, hasDisposed) = (query, query, query);
        }
        else
        {
            var observation = expressionObserver.Observe(c => c.Value * 10, cell);
            (disposed, disposing, hasDisposed) = (observation, observation, observation);
        }
        var thrown = new HandlerException();
        var later = 0;
        disposing.Disposing += (_, _) => throw thrown;
        hasDisposed.Disposed += (_, _) => throw thrown;
        hasDisposed.Disposed += (_, _) => ++later;
        Assert.IsNull(Caught(disposed.Dispose));
        Assert.AreEqual(1, later);
        Assert.AreEqual(2, reports.Count);
        Assert.IsTrue(reports.All(report => ReferenceEquals(report.Exception, thrown) && report.Kind == ObserverFaultKind.ConsumerHandler));
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void AReportIsRaisedWithNoLockOfTheLibraryHeld(bool observesElementsDirectly)
    {
        var collectionObserver = ElementObservation.Observer(observesElementsDirectly);
        var cells = new ObservableCollection<Cell>([new Cell { Value = 2 }]);
        using var sourceQuery = collectionObserver.ObserveList<Cell>(cells);
        var built = new List<bool>();
        collectionObserver.UnhandledException += (_, e) =>
        {
            var other = Task.Run(() =>
            {
                using var elsewhere = sourceQuery.ObserveSelect(cell => cell.Value + 1000);
                return elsewhere.Count;
            });
            built.Add(other.Wait(TimeSpan.FromSeconds(5)));
            e.Handled = true;
        };
        using var query = sourceQuery.ObserveSelect(cell => cell.Value);
        query.CollectionChanged += (_, _) => throw new HandlerException();
        cells.Add(new Cell { Value = 3 });
        Assert.AreEqual(1, built.Count);
        Assert.IsTrue(built[0], "another thread could not build a query over the source while the report was raised");
    }
}
