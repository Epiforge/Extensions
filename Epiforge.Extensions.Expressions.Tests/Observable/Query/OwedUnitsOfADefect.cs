namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

[TestClass]
[DoNotParallelize]
public class OwedUnitsOfADefect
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

    sealed class Defects
    {
        readonly HashSet<object> armed = new(ReferenceEqualityComparer.Instance);

        public readonly Dictionary<object, Exception> Latest = new(ReferenceEqualityComparer.Instance);

        public int Thrown;

        public void Arm(object element) =>
            armed.Add(element);

        public void Disarm(object element) =>
            armed.Remove(element);

        public void Evaluating(object? element)
        {
            if (element is null || !armed.Contains(element))
                return;
            var defect = new InvalidOperationException($"an injected defect, the {++Thrown}th");
            Latest[element] = defect;
            throw defect;
        }
    }

    static readonly FieldInfo evaluatingSeam = typeof(ExpressionObserverOptions).Assembly.GetType("Epiforge.Extensions.Expressions.Observable.Query.ElementListenerSeams")!.GetField("Evaluating", BindingFlags.Static | BindingFlags.NonPublic)!;

    [TestCleanup]
    public void Cleanup() =>
        evaluatingSeam.SetValue(null, null);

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

    static UnsettledUnitException? OwedOf(Exception? fault, Cell cell)
    {
        var owed = Flattened(fault).OfType<UnsettledUnitException>().Where(entry => ReferenceEquals(entry.Element, cell)).ToList();
        Assert.IsTrue(owed.Count <= 1);
        return owed.SingleOrDefault();
    }

    static bool IsFaultOf(Exception? fault, Cell cell) =>
        Flattened(fault).OfType<EvaluationFaultException>().Any(entry => ReferenceEquals(entry.Element, cell));

    static (IObservableCollectionQuery<Cell> Source, IDisposable Query, Func<int[]> Values, Func<Exception?> Fault) Build(string kind, CollectionObserver collectionObserver, ObservableRangeCollection<Cell> cells)
    {
        var sourceQuery = collectionObserver.ObserveReadOnlyList(cells);
        switch (kind)
        {
            case "where":
                {
                    var where = sourceQuery.ObserveWhere(cell => cell.Value > 0);
                    return (sourceQuery, where, () => [.. where.Select(cell => cell.Value)], () => where.OperationFault);
                }
            case "select":
                {
                    var select = sourceQuery.ObserveSelect(cell => cell.Value * 10);
                    return (sourceQuery, select, () => [.. select], () => select.OperationFault);
                }
            default:
                {
                    var orderBy = sourceQuery.ObserveOrderBy(cell => cell.Value);
                    return (sourceQuery, orderBy, () => [.. orderBy.Select(cell => cell.Value)], () => orderBy.OperationFault);
                }
        }
    }

    [TestMethod]
    [DataRow("where", "change")]
    [DataRow("where", "arrival")]
    [DataRow("select", "change")]
    [DataRow("select", "arrival")]
    [DataRow("order by", "change")]
    [DataRow("order by", "arrival")]
    public void AUnitADefectLeavesWithNoAnswerIsOwedAndEvaluatedAgainAtTheNextChange(string kind, string when)
    {
        var collectionObserver = ElementObservation.Observer(true);
        var reports = new List<CollectionObserverUnhandledExceptionEventArgs>();
        collectionObserver.UnhandledException += (_, e) =>
        {
            reports.Add(e);
            e.Handled = true;
        };
        var defects = new Defects();
        evaluatingSeam.SetValue(null, (Action<object?>)defects.Evaluating);
        var other = new Cell { Value = 1 };
        var owed = new Cell { Value = 2 };
        var cells = new ObservableRangeCollection<Cell>([other, owed, new Cell { Value = 3 }]);
        if (when == "arrival")
            cells.Remove(owed);
        var (sourceQuery, query, values, fault) = Build(kind, collectionObserver, cells);
        using (sourceQuery)
        using (query)
        {
            var before = values();
            defects.Arm(owed);
            if (when == "change")
                owed.Value = 9;
            else
            {
                owed.Value = 4;
                cells.Add(owed);
            }
            Assert.AreEqual(1, defects.Thrown);
            var expectedWhileOwed = when == "change" ? kind == "select" ? before : before.Select(value => value == 2 ? 9 : value).ToArray() : kind == "select" ? [.. before, 0] : before;
            CollectionAssert.AreEqual(expectedWhileOwed, values());
            Assert.IsNotNull(OwedOf(fault(), owed));
            Assert.IsFalse(IsFaultOf(fault(), owed));
            Assert.AreEqual(1, reports.Count);
            Assert.AreEqual(ObserverFaultKind.LibraryDefect, reports[0].Kind);
            Assert.AreSame(defects.Latest[owed], reports[0].Exception.InnerException);
            defects.Disarm(owed);
            other.Value = 5;
            Assert.IsNull(OwedOf(fault(), owed));
            var expected = kind switch
            {
                "where" => cells.Where(cell => cell.Value > 0).Select(cell => cell.Value).ToArray(),
                "select" => cells.Select(cell => cell.Value * 10).ToArray(),
                _ => cells.Select(cell => cell.Value).OrderBy(value => value).ToArray()
            };
            CollectionAssert.AreEqual(expected, values());
            Assert.AreEqual(1, reports.Count);
        }
    }

    [TestMethod]
    [DataRow("where")]
    [DataRow("select")]
    [DataRow("order by")]
    public void ADefectStandingThroughManyTakesIsReportedOnceForEachTakeWhichAddsOwedUnits(string kind)
    {
        var collectionObserver = ElementObservation.Observer(true);
        var reports = new List<CollectionObserverUnhandledExceptionEventArgs>();
        collectionObserver.UnhandledException += (_, e) =>
        {
            reports.Add(e);
            e.Handled = true;
        };
        var defects = new Defects();
        evaluatingSeam.SetValue(null, (Action<object?>)defects.Evaluating);
        var other = new Cell { Value = 1 };
        var first = new Cell { Value = 2 };
        var second = new Cell { Value = 3 };
        var cells = new ObservableRangeCollection<Cell>([other, first, second]);
        var (sourceQuery, query, _, fault) = Build(kind, collectionObserver, cells);
        using (sourceQuery)
        using (query)
        {
            defects.Arm(first);
            first.Value = 7;
            for (var take = 1; take <= 20; ++take)
            {
                if (take == 10)
                {
                    defects.Arm(second);
                    second.Value = 8;
                }
                else
                    other.Value = take + 10;
            }
            Assert.AreEqual(2, reports.Count);
            Assert.AreSame(defects.Latest[first], OwedOf(fault(), first)!.InnerException);
            Assert.AreSame(defects.Latest[second], OwedOf(fault(), second)!.InnerException);
            Assert.IsTrue(defects.Thrown > 20);
        }
    }

    [TestMethod]
    [DataRow("where")]
    [DataRow("select")]
    [DataRow("order by")]
    public void AUnitADefectLeavesWithNoAnswerAtTheBuildIsReportedWithTheBuild(string kind)
    {
        var collectionObserver = ElementObservation.Observer(true);
        var reports = new List<CollectionObserverUnhandledExceptionEventArgs>();
        collectionObserver.UnhandledException += (_, e) =>
        {
            reports.Add(e);
            e.Handled = true;
        };
        var defects = new Defects();
        evaluatingSeam.SetValue(null, (Action<object?>)defects.Evaluating);
        var owed = new Cell { Value = 2 };
        defects.Arm(owed);
        var cells = new ObservableRangeCollection<Cell>([new Cell { Value = 1 }, owed]);
        var (sourceQuery, query, _, fault) = Build(kind, collectionObserver, cells);
        using (sourceQuery)
        using (query)
        {
            Assert.IsNotNull(OwedOf(fault(), owed));
            Assert.AreEqual(1, reports.Count);
            Assert.AreEqual(ObserverFaultKind.LibraryDefect, reports[0].Kind);
            Assert.AreSame(defects.Latest[owed], reports[0].Exception.InnerException);
        }
    }

    static readonly FieldInfo deliveringSeam = typeof(ExpressionObserverOptions).Assembly.GetType("Epiforge.Extensions.Expressions.Observable.Query.ObservableQuerySeams")!.GetField("Delivering", BindingFlags.Static | BindingFlags.NonPublic)!;

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void EveryQueryADefectStopsAsAChangeIsDeliveredIsReportedAndTheRestAreDelivered(bool observesElementsDirectly)
    {
        var collectionObserver = ElementObservation.Observer(observesElementsDirectly);
        var reports = new List<CollectionObserverUnhandledExceptionEventArgs>();
        collectionObserver.UnhandledException += (_, e) =>
        {
            reports.Add(e);
            e.Handled = true;
        };
        var cells = new ObservableRangeCollection<Cell>([new Cell { Value = 1 }]);
        using var sourceQuery = collectionObserver.ObserveReadOnlyList(cells);
        using var first = sourceQuery.ObserveWhere(cell => cell.Value > 0);
        using var second = sourceQuery.ObserveWhere(cell => cell.Value > 1);
        using var third = sourceQuery.ObserveWhere(cell => cell.Value > 2);
        var defects = new List<Exception>();
        var delivered = 0;
        try
        {
            deliveringSeam.SetValue(null, (Action<object>)(dependent =>
            {
                ++delivered;
                if (delivered > 2)
                    return;
                var defect = new InvalidOperationException($"an injected defect, the {delivered}th");
                defects.Add(defect);
                throw defect;
            }));
            Assert.IsNull(Caught(() => cells.Add(new Cell { Value = 5 })));
        }
        finally
        {
            deliveringSeam.SetValue(null, null);
        }
        Assert.AreEqual(2, defects.Count);
        CollectionAssert.AreEquivalent(defects, reports.Select(report => report.Exception).ToArray());
        Assert.AreEqual(1, third.Count);
    }
}
