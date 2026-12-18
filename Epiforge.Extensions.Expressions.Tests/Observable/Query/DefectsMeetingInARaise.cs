namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

[TestClass]
[DoNotParallelize]
public class DefectsMeetingInARaise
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

    public sealed class InjectedDefect(string step) :
        Exception($"a defect injected as the raise's {step} step began");

    static readonly FieldInfo raisingSeam = typeof(ExpressionObserverOptions).Assembly.GetType("Epiforge.Extensions.Expressions.Observable.Query.ObservableQuerySeams")!.GetField("Raising", BindingFlags.Static | BindingFlags.NonPublic)!;

    [TestCleanup]
    public void Cleanup() =>
        raisingSeam.SetValue(null, null);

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

    /// <summary>
    /// Two defects met in one raise of a query's change are each reported once on the collection observer, and the change which caused the raise throws nothing (R2-4, group A: the query-report route)
    /// </summary>
    [TestMethod]
    [DataRow("where")]
    [DataRow("select")]
    [DataRow("order by")]
    public void TwoDefectsMetInOneRaiseAreEachReported(string kind)
    {
        var collectionObserver = ElementObservation.Observer(true);
        var reports = new List<CollectionObserverUnhandledExceptionEventArgs>();
        collectionObserver.UnhandledException += (_, e) =>
        {
            reports.Add(e);
            e.Handled = true;
        };
        var cells = new ObservableRangeCollection<Cell>([new Cell { Value = 1 }]);
        using var sourceQuery = collectionObserver.ObserveReadOnlyList(cells);
        using var query = kind switch
        {
            "where" => (IDisposable)sourceQuery.ObserveWhere(cell => cell.Value > 0),
            "select" => sourceQuery.ObserveSelect(cell => cell.Value),
            _ => sourceQuery.ObserveOrderBy(cell => cell.Value)
        };
        var injected = new List<InjectedDefect>();
        var target = typeof(ExpressionObserverOptions).Assembly.GetType(kind switch
        {
            "where" => "Epiforge.Extensions.Expressions.Observable.Query.ObservableCollectionElementWhereQuery`1",
            "select" => "Epiforge.Extensions.Expressions.Observable.Query.ObservableCollectionElementSelectQuery`2",
            _ => "Epiforge.Extensions.Expressions.Observable.Query.ObservableCollectionOrderByQuery`1"
        }, true)!;
        raisingSeam.SetValue(null, (Action<object, string>)((raising, step) =>
        {
            if (raising.GetType().GetGenericTypeDefinition() != target || step == "count")
                return;
            var defect = new InjectedDefect(step);
            injected.Add(defect);
            throw defect;
        }));
        var thrown = Caught(() => cells.Add(new Cell { Value = 2 }));
        raisingSeam.SetValue(null, null);
        Assert.IsNull(thrown, $"the change threw {thrown}");
        Assert.AreEqual(2, injected.Count, "the raise did not run both steps, so this row does not try what it is for");
        foreach (var defect in injected)
            Assert.AreEqual(1, reports.Count(report => ReferenceEquals(report.Exception, defect)), $"{defect.Message} was reported {reports.Count(report => ReferenceEquals(report.Exception, defect))} times; the reports were {string.Join(" | ", reports.Select(report => $"{report.Kind}: {report.Exception.Message}"))}");
    }
}
