namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// An exception the consumer's housekeeping code keeps and throws again, as a cached one, is reported each time as what threw it that time, naming that object, whatever it was reported as, or thrown as, before
/// </summary>
[TestClass]
[DoNotParallelize]
public partial class ReportsOfAnExceptionThrownAgain
{
    public sealed class Refusing(Exception thrown) :
        INotifyCollectionChanged,
        INotifyPropertyChanged,
        IReadOnlyList<int>
    {
        public bool RefusesToAdd { get; set; }

        public int Count =>
            1;

        public bool Contains(int item) =>
            item == 1;

        public int this[int index] =>
            1;

        public IEnumerator<int> GetEnumerator()
        {
            yield return 1;
        }

        IEnumerator IEnumerable.GetEnumerator() =>
            GetEnumerator();

        void Add()
        {
            if (RefusesToAdd)
                throw thrown;
        }

        public event NotifyCollectionChangedEventHandler? CollectionChanged
        {
            add => Add();
            remove => throw thrown;
        }

        public event PropertyChangedEventHandler? PropertyChanged
        {
            add { }
            remove { }
        }
    }

    sealed class Comparer(Func<int, int, bool> equals) :
        IEqualityComparer<int>
    {
        public bool Equals(int x, int y) =>
            equals(x, y);

        public int GetHashCode(int obj) =>
            0;
    }

    public sealed class Holder(Refusing sequence)
    {
        public Refusing Sequence { get; } = sequence;
    }

    /// <summary>
    /// A query which is not one of the library's own, and which lets go of no handler of its properties' changes
    /// </summary>
    public sealed class Element(Exception thrown, int rank) :
        INotifyPropertyChanged
    {
        public int Rank { get; } = rank;

        public event PropertyChangedEventHandler? PropertyChanged
        {
            add { }
            remove => throw thrown;
        }
    }

    public sealed class Cell(int value) :
        INotifyPropertyChanged
    {
        int value = value;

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

    public sealed class Made(int value) :
        IDisposable
    {
        public static Action<Made>? Disposing { get; set; }

        public int Value { get; } = value;

        public void Dispose() =>
            Disposing?.Invoke(this);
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

    static (CollectionObserver Observer, List<(Exception Exception, ObserverFaultKind Kind, object? Subject)> Reports) Observer(bool observesElementsDirectly)
    {
        var options = new ExpressionObserverOptions { ObservesElementsDirectly = observesElementsDirectly };
        options.AddConstructedTypeDisposal(typeof(Made), typeof(int));
        var reports = new List<(Exception Exception, ObserverFaultKind Kind, object? Subject)>();
        var expressionObserver = new ExpressionObserver(options);
        expressionObserver.UnhandledException += (_, e) =>
        {
            reports.Add((e.Exception, e.Kind, e.Subject));
            e.Handled = true;
        };
        var observer = new CollectionObserver(expressionObserver);
        observer.UnhandledException += (_, e) =>
        {
            reports.Add((e.Exception, e.Kind, e.Subject));
            e.Handled = true;
        };
        return (observer, reports);
    }

    static void AssertReported(List<(Exception Exception, ObserverFaultKind Kind, object? Subject)> reports, Exception thrown, params (ObserverFaultKind Kind, object? Subject)[] expected)
    {
        Assert.IsTrue(reports.All(report => ReferenceEquals(report.Exception, thrown)), "something else was reported");
        CollectionAssert.AreEquivalent(expected, reports.Select(report => (report.Kind, report.Subject)).ToArray(), "a throw was not reported as what threw it, naming it");
    }

    [TestCleanup]
    public void Cleanup() =>
        Made.Disposing = null;

    [TestMethod]
    [DataRow("one change", true)]
    [DataRow("one change", false)]
    [DataRow("two changes", true)]
    [DataRow("two changes", false)]
    public void TwoMadeValuesWhichThrowItAreEachNamed(string changes, bool observesElementsDirectly)
    {
        var (observer, reports) = Observer(observesElementsDirectly);
        var thrown = new InvalidOperationException("kept and thrown again");
        Made.Disposing = _ => throw thrown;
        var cells = new ObservableRangeCollection<Cell>([new Cell(1), new Cell(2)]);
        using var sourceQuery = observer.ObserveReadOnlyList(cells);
        using var query = sourceQuery.ObserveSelect(cell => new Made(cell.Value));
        var made = query.ToArray();
        if (changes == "one change")
            Assert.IsNull(Caught(() => cells.RemoveRange(0, 2)));
        else
        {
            Assert.IsNull(Caught(() => cells.RemoveAt(0)));
            Assert.IsNull(Caught(() => cells.RemoveAt(0)));
        }
        AssertReported(reports, thrown, (ObserverFaultKind.ValueDisposal, made[0]), (ObserverFaultKind.ValueDisposal, made[1]));
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void TwoMadeValuesOfObservationsWhichThrowItAreEachNamed(bool useDirectSubscription)
    {
        var options = new ExpressionObserverOptions();
        options.AddConstructedTypeDisposal(typeof(Made), typeof(int));
        var observer = ExpressionObserverHelpers.Create(useDirectSubscription, options);
        var reports = new List<(Exception Exception, ObserverFaultKind Kind, object? Subject)>();
        observer.UnhandledException += (_, e) =>
        {
            reports.Add((e.Exception, e.Kind, e.Subject));
            e.Handled = true;
        };
        var thrown = new InvalidOperationException("kept and thrown again");
        Made.Disposing = _ => throw thrown;
        var first = observer.Observe(cell => new Made(cell.Value), new Cell(1));
        var second = observer.Observe(cell => new Made(cell.Value), new Cell(2));
        var made = new[] { first.Evaluation.Result, second.Evaluation.Result };
        Assert.IsNull(Caught(first.Dispose));
        Assert.IsNull(Caught(second.Dispose));
        AssertReported(reports, thrown, (ObserverFaultKind.ValueDisposal, made[0]), (ObserverFaultKind.ValueDisposal, made[1]));
    }

    [TestMethod]
    [DataRow("where", "one change", true)]
    [DataRow("where", "one change", false)]
    [DataRow("where", "two changes", true)]
    [DataRow("where", "two changes", false)]
    [DataRow("select", "one change", true)]
    [DataRow("select", "one change", false)]
    [DataRow("select", "two changes", true)]
    [DataRow("select", "two changes", false)]
    [DataRow("order by", "one change", true)]
    [DataRow("order by", "one change", false)]
    [DataRow("order by", "two changes", true)]
    [DataRow("order by", "two changes", false)]
    [DataRow("group by", "one change", false)]
    [DataRow("group by", "two changes", false)]
    [DataRow("where", "a disposal", true)]
    [DataRow("where", "a disposal", false)]
    [DataRow("select", "a disposal", true)]
    [DataRow("select", "a disposal", false)]
    [DataRow("order by", "a disposal", true)]
    [DataRow("order by", "a disposal", false)]
    [DataRow("group by", "a disposal", false)]
    public void ElementsWhoseAccessorsThrowItAreEachNamed(string kind, string changes, bool observesElementsDirectly)
    {
        var (observer, reports) = Observer(observesElementsDirectly);
        var thrown = new InvalidOperationException("kept and thrown again");
        var elements = new[] { new Element(thrown, 1), new Element(thrown, 2), new Element(thrown, 3) };
        var source = new ObservableRangeCollection<Element>(elements);
        using var sourceQuery = observer.ObserveReadOnlyList(source);
        using IDisposable query = kind switch
        {
            "where" => sourceQuery.ObserveWhere(element => element.Rank > 0),
            "select" => sourceQuery.ObserveSelect(element => element.Rank),
            "order by" => sourceQuery.ObserveOrderBy(element => element.Rank),
            _ => sourceQuery.ObserveGroupBy(element => element.Rank)
        };
        if (changes == "one change")
            Assert.IsNull(Caught(() => source.RemoveRange(0, 3)));
        else if (changes == "a disposal")
            Assert.IsNull(Caught(query.Dispose));
        else
            for (var i = 0; i < elements.Length; ++i)
                Assert.IsNull(Caught(() => source.RemoveAt(0)));
        AssertReported(reports, thrown, [.. elements.Select(element => (ObserverFaultKind.EventAccessor, (object?)element))]);
    }

    [TestMethod]
    [DataRow("removals")]
    [DataRow("a reset")]
    [DataRow("a disposal")]
    public void SequencesFlattenedWhoseAccessorsThrowItAreEachNamed(string changes)
    {
        var (observer, reports) = Observer(false);
        var thrown = new InvalidOperationException("kept and thrown again");
        var sequences = new[] { new Refusing(thrown), new Refusing(thrown) };
        var source = new ObservableRangeCollection<Holder>(sequences.Select(sequence => new Holder(sequence)));
        using var sourceQuery = observer.ObserveReadOnlyList(source);
        using var query = sourceQuery.ObserveSelectMany(holder => holder.Sequence);
        Assert.IsNull(Caught(changes switch
        {
            "removals" => () => source.RemoveRange(0, 2),
            "a reset" => () => source.Reset([]),
            _ => query.Dispose
        }));
        AssertReported(reports, thrown, [.. sequences.Select(sequence => (ObserverFaultKind.EventAccessor, (object?)sequence))]);
    }

    [TestMethod]
    public void SequencesFlattenedWhichRefuseAHandlerByItAreEachNamed()
    {
        var (observer, reports) = Observer(false);
        var thrown = new InvalidOperationException("kept and thrown again");
        var sequences = new[] { new Refusing(thrown) { RefusesToAdd = true }, new Refusing(thrown) { RefusesToAdd = true } };
        var source = new ObservableRangeCollection<Holder>();
        using var sourceQuery = observer.ObserveReadOnlyList(source);
        var query = sourceQuery.ObserveSelectMany(holder => holder.Sequence);
        Assert.IsNull(Caught(() => source.Add(new Holder(sequences[0]))));
        Assert.IsNull(Caught(() => source.Add(new Holder(sequences[1]))));
        AssertReported(reports, thrown, [.. sequences.Select(sequence => (ObserverFaultKind.EventAccessor, (object?)sequence))]);
        query.Dispose();
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void SourcesAndAMadeValueWhichThrowItAreEachNamed(bool thrownToTheConsumerFirst)
    {
        var (observer, reports) = Observer(false);
        var thrown = new InvalidOperationException("kept and thrown again");
        Made.Disposing = _ => throw thrown;
        var first = new Refusing(thrown) { RefusesToAdd = thrownToTheConsumerFirst };
        var second = new Refusing(thrown);
        if (thrownToTheConsumerFirst)
        {
            Assert.AreSame(thrown, Caught(() => observer.ObserveReadOnlyList(first)));
            reports.Clear();
        }
        else
            Assert.IsNull(Caught(observer.ObserveReadOnlyList(first).Dispose));
        Assert.IsNull(Caught(observer.ObserveReadOnlyList(second).Dispose));
        var cells = new ObservableRangeCollection<Cell>([new Cell(1)]);
        using var sourceQuery = observer.ObserveReadOnlyList(cells);
        using var query = sourceQuery.ObserveSelect(cell => new Made(cell.Value));
        var made = query[0];
        Assert.IsNull(Caught(() => cells.RemoveAt(0)));
        (ObserverFaultKind, object?)[] expected = [(ObserverFaultKind.EventAccessor, second), (ObserverFaultKind.ValueDisposal, made)];
        AssertReported(reports, thrown, thrownToTheConsumerFirst ? expected : [(ObserverFaultKind.EventAccessor, first), .. expected]);
    }

    [TestMethod]
    [DataRow("observation", true)]
    [DataRow("observation", false)]
    [DataRow("query", true)]
    [DataRow("query", false)]
    public void ConstantsWhoseAccessorsThrowItAreEachNamed(string kind, bool observesDirectly)
    {
        var (observer, reports) = Observer(observesDirectly);
        var expressionObserver = ExpressionObserverHelpers.Create(observesDirectly);
        expressionObserver.UnhandledException += (_, e) =>
        {
            reports.Add((e.Exception, e.Kind, e.Subject));
            e.Handled = true;
        };
        var thrown = new InvalidOperationException("kept and thrown again");
        var constants = new[] { new Refusing(thrown), new Refusing(thrown) };
        using var sourceQuery = observer.ObserveReadOnlyList(new ObservableRangeCollection<Cell>([new Cell(1)]));
        foreach (var constant in constants)
        {
            var parameter = Expression.Parameter(typeof(Cell), "cell");
            var lambda = Expression.Lambda<Func<Cell, bool>>(Expression.Call(Expression.Constant(constant), nameof(Refusing.Contains), null, Expression.Property(parameter, nameof(Cell.Value))), parameter);
            IDisposable observing = kind == "query" ? sourceQuery.ObserveSelect(lambda) : expressionObserver.Observe(lambda, new Cell(1));
            Assert.IsNull(Caught(observing.Dispose));
        }
        AssertReported(reports, thrown, [.. constants.Select(constant => (ObserverFaultKind.EventAccessor, (object?)constant))]);
    }

    /// <summary>
    /// What a comparer throws into a change is reported naming nothing, and is so where a source's accessor threw it to the consumer before
    /// </summary>
    [TestMethod]
    public void AComparerWhichThrowsWhatASourceThrewToTheConsumerIsNotReportedAsTheSource()
    {
        var (observer, reports) = Observer(false);
        var thrown = new InvalidOperationException("kept and thrown again");
        Assert.AreSame(thrown, Caught(() => observer.ObserveReadOnlyList(new Refusing(thrown) { RefusesToAdd = true })));
        var throws = false;
        var source = new ObservableRangeCollection<int>([1, 2]);
        using var sourceQuery = observer.ObserveReadOnlyList(source);
        using var query = sourceQuery.ObserveGroupBy(value => value, new Comparer((x, y) => throws ? throw thrown : x == y));
        throws = true;
        Assert.IsNull(Caught(() => source.Add(3)));
        throws = false;
        AssertReported(reports, thrown, (ObserverFaultKind.ConsumerComparison, null));
    }

    /// <summary>
    /// A made value whose disposal lets through what a source it reads threw is not what threw it, however often it does
    /// </summary>
    [TestMethod]
    public void TheCodeNearestToEachThrowIsNamedWhereItPassesTwoCalls()
    {
        var (observer, reports) = Observer(false);
        var thrown = new InvalidOperationException("kept and thrown again");
        var sources = new Dictionary<int, Refusing> { [1] = new(thrown) { RefusesToAdd = true }, [2] = new(thrown) { RefusesToAdd = true } };
        Made.Disposing = made => observer.ObserveReadOnlyList(sources[made.Value]);
        var cells = new ObservableRangeCollection<Cell>([new Cell(1), new Cell(2)]);
        using var sourceQuery = observer.ObserveReadOnlyList(cells);
        using var query = sourceQuery.ObserveSelect(cell => new Made(cell.Value));
        Assert.IsNull(Caught(() => cells.RemoveAt(0)));
        Assert.IsNull(Caught(() => cells.RemoveAt(0)));
        AssertReported(reports, thrown, (ObserverFaultKind.EventAccessor, sources[1]), (ObserverFaultKind.EventAccessor, sources[2]));
    }
}
