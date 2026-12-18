namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

[TestClass]
[DoNotParallelize]
public class ReportsOfHousekeepingWhichThrows
{
    public sealed class Refusing :
        INotifyPropertyChanged
    {
        public Refusing(int value, int refusals)
        {
            Value = value;
            this.refusals = refusals;
        }

        PropertyChangedEventHandler? handlers;
        int refusals;

        public int Value { get; }

        public event PropertyChangedEventHandler? PropertyChanged
        {
            add
            {
                if (refusals > 0)
                {
                    --refusals;
                    throw new InvalidOperationException("the element refuses a handler");
                }
                handlers += value;
            }
            remove => handlers -= value;
        }
    }

    public sealed class Departing(int value) :
        INotifyPropertyChanged
    {
        PropertyChangedEventHandler? handlers;

        public int Value { get; } = value;

        public event PropertyChangedEventHandler? PropertyChanged
        {
            add => handlers += value;
            remove => throw new InvalidOperationException("the element refuses to let go of a handler");
        }
    }

    public sealed class Made :
        IDisposable
    {
        public Made(int value) =>
            Value = value;

        public static readonly ConcurrentBag<int> Disposals = [];

        public int Value { get; }

        public void Dispose()
        {
            Disposals.Add(Value);
            if (Value < 0)
                throw new InvalidOperationException($"the made value {Value} threw as it was disposed of");
        }
    }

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

    static readonly FieldInfo unhandledSeam = typeof(ExpressionObserverOptions).Assembly.GetType("Epiforge.Extensions.Expressions.Observable.ObserverReportSeams")!.GetField("Unhandled", BindingFlags.Static | BindingFlags.NonPublic)!;

    [TestCleanup]
    public void Cleanup() =>
        UnhandledReports.Restore();

    [TestMethod]
    [DataRow("where", true)]
    [DataRow("where", false)]
    [DataRow("select", true)]
    [DataRow("select", false)]
    [DataRow("order by", true)]
    [DataRow("order by", false)]
    public void AnElementWhoseAddThrowsAsItArrivesIsHeldAndReported(string kind, bool observesElementsDirectly)
    {
        var collectionObserver = ElementObservation.Observer(observesElementsDirectly);
        var reports = new List<ObserverUnhandledExceptionEventArgs>();
        collectionObserver.UnhandledException += (_, e) =>
        {
            reports.Add(e);
            e.Handled = true;
        };
        ((ExpressionObserver)collectionObserver.ExpressionObserver).UnhandledException += (_, e) =>
        {
            reports.Add(e);
            e.Handled = true;
        };
        var elements = new ObservableRangeCollection<Refusing>([new Refusing(1, 0)]);
        using var sourceQuery = collectionObserver.ObserveReadOnlyList(elements);
        using var query = kind switch
        {
            "where" => sourceQuery.ObserveWhere(element => element.Value > 0).ObserveSelect(element => element.Value),
            "select" => sourceQuery.ObserveSelect(element => element.Value),
            _ => sourceQuery.ObserveOrderBy(element => element.Value).ObserveSelect(element => element.Value)
        };
        var refusing = new Refusing(2, 1);
        Assert.IsNull(Caught(() => elements.Add(refusing)));
        CollectionAssert.AreEqual(new[] { 1, 2 }, query.ToArray());
        Assert.AreEqual(1, reports.Count);
        Assert.AreEqual(ObserverFaultKind.EventAccessor, reports[0].Kind);
        Assert.AreSame(refusing, reports[0].Subject);
        Assert.IsInstanceOfType<InvalidOperationException>(reports[0].Exception);
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void TwoDisposalsWhichThrowInOneTakeAreEachReportedAndTheRestDisposed(bool observesElementsDirectly)
    {
        var options = new ExpressionObserverOptions { ObservesElementsDirectly = observesElementsDirectly };
        options.AddConstructedTypeDisposal(typeof(Made), typeof(int));
        var collectionObserver = new CollectionObserver(new ExpressionObserver(options));
        var reports = new List<CollectionObserverUnhandledExceptionEventArgs>();
        collectionObserver.UnhandledException += (_, e) =>
        {
            reports.Add(e);
            e.Handled = true;
        };
        Made.Disposals.Clear();
        var cells = new ObservableRangeCollection<Cell>([new Cell { Value = 1 }, new Cell { Value = -2 }, new Cell { Value = 3 }, new Cell { Value = -4 }, new Cell { Value = 5 }]);
        using var sourceQuery = collectionObserver.ObserveReadOnlyList(cells);
        using var query = sourceQuery.ObserveSelect(cell => new Made(cell.Value));
        Assert.IsNull(Caught(() => cells.RemoveRange(0, 5)));
        Assert.AreEqual(0, query.Count);
        CollectionAssert.AreEquivalent(new[] { 1, -2, 3, -4, 5 }, Made.Disposals.ToArray());
        Assert.AreEqual(2, reports.Count);
        Assert.IsTrue(reports.All(report => report.Kind == ObserverFaultKind.ValueDisposal));
        CollectionAssert.AreEquivalent(new[] { -2, -4 }, reports.Select(report => ((Made)report.Subject!).Value).ToArray());
    }

    public sealed class Unremovable :
        INotifyPropertyChanged
    {
        PropertyChangedEventHandler? handlers;
        int value;

        public int Value
        {
            get => value;
            set
            {
                this.value = value;
                handlers?.Invoke(this, new PropertyChangedEventArgs(nameof(Value)));
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged
        {
            add => handlers += value;
            remove => throw new InvalidOperationException("the element refuses to let a handler go");
        }
    }

    [TestMethod]
    [DataRow("where")]
    [DataRow("select")]
    [DataRow("order by")]
    public void AReleaseTakenAfterTheCallWhichAskedForItHasReturnedReportsWhatItThrows(string kind)
    {
        var collectionObserver = ElementObservation.Observer(true);
        var reports = new List<CollectionObserverUnhandledExceptionEventArgs>();
        collectionObserver.UnhandledException += (_, e) =>
        {
            reports.Add(e);
            e.Handled = true;
        };
        var element = new Unremovable { Value = 1 };
        var other = new Unremovable { Value = 5 };
        var elements = new ObservableRangeCollection<Unremovable>([element, other]);
        using var sourceQuery = collectionObserver.ObserveReadOnlyList(elements);
        IDisposable query = kind switch
        {
            "where" => sourceQuery.ObserveWhere(e => e.Value > 0),
            "select" => sourceQuery.ObserveSelect(e => e.Value),
            _ => sourceQuery.ObserveOrderBy(e => e.Value)
        };
        Exception? disposeThrew = null;
        ((INotifyCollectionChanged)query).CollectionChanged += (_, _) => disposeThrew = Caught(query.Dispose);
        Assert.IsNull(Caught(() => element.Value = kind == "where" ? -1 : 9));
        Assert.IsNull(disposeThrew);
        Assert.IsTrue(reports.All(report => report.Kind == ObserverFaultKind.EventAccessor));
        CollectionAssert.AreEquivalent(new[] { element, other }, reports.Select(report => report.Subject).ToArray());
    }

    public sealed class Parent :
        INotifyPropertyChanged
    {
        public Parent(Refusing child) =>
            Child = child;

        public Refusing Child { get; }

        public event PropertyChangedEventHandler? PropertyChanged
        {
            add { }
            remove { }
        }
    }

    [TestMethod]
    [DataRow(true, "arrival")]
    [DataRow(false, "arrival")]
    [DataRow(true, "build")]
    [DataRow(false, "build")]
    public void AnObjectBeyondTheElementWhoseAddThrowsIsReportedAndTheUnitIsNotFaulted(bool observesElementsDirectly, string when)
    {
        var collectionObserver = ElementObservation.Observer(observesElementsDirectly);
        var reports = new List<ObserverUnhandledExceptionEventArgs>();
        collectionObserver.UnhandledException += (_, e) =>
        {
            reports.Add(e);
            e.Handled = true;
        };
        ((ExpressionObserver)collectionObserver.ExpressionObserver).UnhandledException += (_, e) =>
        {
            reports.Add(e);
            e.Handled = true;
        };
        var refusing = new Refusing(7, 1);
        var parent = new Parent(refusing);
        var parents = new ObservableRangeCollection<Parent>(when == "build" ? [parent] : []);
        using var sourceQuery = collectionObserver.ObserveReadOnlyList(parents);
        using var query = sourceQuery.ObserveSelect(p => p.Child.Value);
        if (when == "arrival")
            Assert.IsNull(Caught(() => parents.Add(parent)));
        CollectionAssert.AreEqual(new[] { 7 }, query.ToArray());
        Assert.IsNull(query.OperationFault);
        Assert.AreEqual(1, reports.Count);
        Assert.AreEqual(ObserverFaultKind.EventAccessor, reports[0].Kind);
        Assert.AreSame(refusing, reports[0].Subject);
    }

    [TestMethod]
    [DataRow(true, "change")]
    [DataRow(false, "change")]
    [DataRow(true, "dispose")]
    [DataRow(false, "dispose")]
    public void AMadeValueOfAnObservationWhoseDisposalThrowsIsReported(bool useDirectSubscription, string when)
    {
        var options = new ExpressionObserverOptions();
        options.AddConstructedTypeDisposal(typeof(Made), typeof(int));
        var observer = ExpressionObserverHelpers.Create(useDirectSubscription, options);
        var reports = new List<ExpressionObserverUnhandledExceptionEventArgs>();
        observer.UnhandledException += (_, e) =>
        {
            reports.Add(e);
            e.Handled = true;
        };
        Made.Disposals.Clear();
        var cell = new Cell { Value = -1 };
        var observation = observer.Observe(c => new Made(c.Value), cell);
        try
        {
            if (when == "change")
            {
                Assert.IsNull(Caught(() => cell.Value = 2));
                Assert.AreEqual(2, observation.Evaluation.Result!.Value);
            }
            else
                Assert.IsNull(Caught(observation.Dispose));
            CollectionAssert.Contains(Made.Disposals.ToArray(), -1);
            Assert.AreEqual(1, reports.Count);
            Assert.AreEqual(ObserverFaultKind.ValueDisposal, reports[0].Kind);
            Assert.AreEqual(-1, ((Made)reports[0].Subject!).Value);
            Assert.AreSame(observation, reports[0].Observation);
        }
        finally
        {
            Caught(observation.Dispose);
        }
    }

    /// <summary>
    /// A query building an observation of each element, whose lambda reads an element and the collection it indexes, given an element which refuses its handler as its observation attaches, reports the refusal and is disposed of without fault, the refused element leaving no place in what its observation attached
    /// </summary>
    [TestMethod]
    [DataRow("where")]
    [DataRow("select")]
    [DataRow("order by")]
    public void AQueryWhoseElementRefusedAnAttachmentOfItsObservationIsDisposedOfWithoutFault(string kind)
    {
        var expressionObserver = new ExpressionObserver(new ExpressionObserverOptions { ObservesElementsDirectly = false });
        var collectionObserver = new CollectionObserver(expressionObserver);
        var reports = new List<Exception>();
        collectionObserver.UnhandledException += (_, e) =>
        {
            reports.Add(e.Exception);
            e.Handled = true;
        };
        expressionObserver.UnhandledException += (_, e) =>
        {
            reports.Add(e.Exception);
            e.Handled = true;
        };
        var values = new ObservableRangeCollection<int>([10, 20, 30]);
        var source = new ObservableRangeCollection<QueryConstructionPastThrows.Fragile>([new QueryConstructionPastThrows.Fragile(0)]);
        using var sourceQuery = collectionObserver.ObserveReadOnlyList(source);
        IDisposable query = kind switch
        {
            "where" => sourceQuery.ObserveWhere(fragile => values[fragile.Rank] > 5),
            "select" => sourceQuery.ObserveSelect(fragile => values[fragile.Rank]),
            _ => sourceQuery.ObserveOrderBy(fragile => (IComparable)values[fragile.Rank])
        };
        var refusing = new QueryConstructionPastThrows.Fragile(1);
        refusing.ThrowOnNextAdd();
        Assert.IsNull(Caught(() => source.Add(refusing)), "the arrival threw what the element's accessor threw");
        Assert.AreEqual(1, reports.Count, string.Join(" | ", reports.Select(report => report.Message)));
        var thrown = Caught(query.Dispose);
        Assert.IsNull(thrown, $"disposing of the query threw {thrown}");
        Assert.AreEqual(1, reports.Count, string.Join(" | ", reports.Select(report => report.Message)));
    }

    /// <summary>
    /// Disposing of a query whose element refuses to let go of its handler returns, whatever the query, and the refusal is reported once on the collection observer, naming the query (R2-7)
    /// </summary>
    [TestMethod]
    [DataRow("where", true)]
    [DataRow("where", false)]
    [DataRow("select", true)]
    [DataRow("select", false)]
    [DataRow("order by", true)]
    [DataRow("order by", false)]
    public void DisposingOfAQueryWhoseElementRefusesToLetGoReturnsAndReportsTheRefusal(string kind, bool observesElementsDirectly)
    {
        var collectionObserver = ElementObservation.Observer(observesElementsDirectly);
        var reports = new List<CollectionObserverUnhandledExceptionEventArgs>();
        collectionObserver.UnhandledException += (_, e) =>
        {
            reports.Add(e);
            e.Handled = true;
        };
        var source = new ObservableRangeCollection<Departing>([new Departing(1)]);
        using var sourceQuery = collectionObserver.ObserveReadOnlyList(source);
        IDisposable query = kind switch
        {
            "where" => sourceQuery.ObserveWhere(departing => departing.Value > 0),
            "select" => sourceQuery.ObserveSelect(departing => departing.Value),
            _ => sourceQuery.ObserveOrderBy(departing => departing.Value)
        };
        var thrown = Caught(query.Dispose);
        Assert.IsNull(thrown, $"disposing of the query threw {thrown}");
        Assert.AreEqual(1, reports.Count, string.Join(" | ", reports.Select(report => report.Exception.Message)));
        Assert.AreEqual(ObserverFaultKind.EventAccessor, reports[0].Kind);
        Assert.AreSame(source[0], reports[0].Subject);
    }

    static readonly FieldInfo notifyingSeam = typeof(ExpressionObserverOptions).Assembly.GetType("Epiforge.Extensions.Expressions.Observable.ObservationSeams")!.GetField("Notifying", BindingFlags.Static | BindingFlags.NonPublic)!;

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void ADefectAnObservationMeetsAsItIsToldOfAChangeIsReportedAndTheOthersAreTold(bool useDirectSubscription)
    {
        var observer = ExpressionObserverHelpers.Create(useDirectSubscription);
        var reports = new List<ExpressionObserverUnhandledExceptionEventArgs>();
        observer.UnhandledException += (_, e) =>
        {
            reports.Add(e);
            e.Handled = true;
        };
        var cell = new Cell { Value = 1 };
        using var first = observer.Observe(c => c.Value + 1, cell);
        using var second = observer.Observe(c => c.Value * 2, cell);
        var defect = new InvalidOperationException("an injected defect");
        var thrown = 0;
        try
        {
            notifyingSeam.SetValue(null, (Action<object>)(_ =>
            {
                if (thrown++ == 0)
                    throw defect;
            }));
            Assert.IsNull(Caught(() => cell.Value = 5));
        }
        finally
        {
            notifyingSeam.SetValue(null, null);
        }
        if (useDirectSubscription)
            Assert.AreEqual(10, second.Evaluation.Result);
        Assert.AreEqual(1, reports.Count);
        Assert.AreSame(defect, reports[0].Exception);
        Assert.AreEqual(ObserverFaultKind.LibraryDefect, reports[0].Kind);
        cell.Value = 6;
        Assert.AreEqual(7, first.Evaluation.Result);
        Assert.AreEqual(12, second.Evaluation.Result);
    }

    [TestMethod]
    [DataRow("where")]
    [DataRow("select")]
    [DataRow("order by")]
    public void AQueryAReportHandsOverIsTheReportsOwnAndDisposedOfOnceItsHandlersHaveReturned(string kind)
    {
        var collectionObserver = ElementObservation.Observer(true);
        IObservableQuery? reported = null;
        var heardAfter = 0;
        collectionObserver.UnhandledException += (_, e) =>
        {
            e.Handled = true;
            if (reported is not null)
                return;
            reported = e.Query!;
            ((INotifyPropertyChanged)e.Query!).PropertyChanged += (_, _) => ++heardAfter;
            e.Query!.Dispose();
        };
        var elements = new ObservableRangeCollection<Refusing>([new Refusing(1, 0)]);
        using var sourceQuery = collectionObserver.ObserveReadOnlyList(elements);
        IDisposable Build() =>
            kind switch
            {
                "where" => sourceQuery.ObserveWhere(element => element.Value > 0),
                "select" => sourceQuery.ObserveSelect(element => element.Value),
                _ => sourceQuery.ObserveOrderBy(element => element.Value)
            };
        int CountOf(IDisposable query) =>
            ((IEnumerable)query).Cast<object>().Count();
        using var holder = Build();
        var otherHolder = Build();
        elements.Add(new Refusing(2, 1));
        Assert.IsNotNull(reported);
        Assert.IsTrue(reported.IsDisposed);
        elements.Add(new Refusing(3, 0));
        Assert.AreEqual(0, heardAfter);
        Assert.AreEqual(3, CountOf(holder));
        otherHolder.Dispose();
        elements.Add(new Refusing(4, 0));
        Assert.AreEqual(4, CountOf(holder));
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void AnObservationAReportNamesWhichAHandlerDisposesOfCostsNoOtherHolderAnything(bool useDirectSubscription)
    {
        var options = new ExpressionObserverOptions();
        options.AddConstructedTypeDisposal(typeof(Made), typeof(int));
        var observer = ExpressionObserverHelpers.Create(useDirectSubscription, options);
        var disposedByHandler = 0;
        observer.UnhandledException += (_, e) =>
        {
            e.Handled = true;
            e.Observation.Dispose();
            ++disposedByHandler;
        };
        var cell = new Cell { Value = -1 };
        var first = observer.Observe(c => new Made(c.Value), cell);
        using var second = observer.Observe(c => new Made(c.Value), cell);
        Assert.IsNull(Caught(() => cell.Value = 2));
        Assert.AreEqual(1, disposedByHandler);
        Assert.IsTrue(first.IsDisposed);
        cell.Value = 3;
        Assert.AreEqual(3, second.Evaluation.Result!.Value);
    }

    /// <summary>
    /// A consumer's own observation, given an object which refuses its handler as the observation is built, holds the object's value without fault, and the refusal is reported once on its expression observer, naming the refusing object and the observation
    /// </summary>
    [TestMethod]
    [DataRow(false, "one argument")]
    [DataRow(false, "two arguments")]
    [DataRow(true, "two arguments")]
    [DataRow(true, "one argument")]
    public void AConsumersObservationWhoseObjectRefusesItsHandlerAsItIsBuiltIsNotFaultedAndTheRefusalIsReported(bool useDirectSubscription, string arguments)
    {
        var observer = ExpressionObserverHelpers.Create(useDirectSubscription);
        var reports = new List<ExpressionObserverUnhandledExceptionEventArgs>();
        observer.UnhandledException += (_, e) =>
        {
            reports.Add(e);
            e.Handled = true;
        };
        var refusing = new Refusing(7, 1);
        IObservableExpression<int>? observation = null;
        var thrown = Caught(() => observation = arguments == "one argument" ? observer.Observe(r => r.Value, refusing) : observer.Observe((r, offset) => r.Value + offset, refusing, 0));
        Assert.IsNull(thrown, $"building the observation threw {thrown}");
        using (observation)
        {
            Assert.IsNull(observation!.Evaluation.Fault, $"the observation was faulted with {observation.Evaluation.Fault}");
            Assert.AreEqual(7, observation.Evaluation.Result);
            Assert.AreEqual(1, reports.Count);
            Assert.AreEqual(ObserverFaultKind.EventAccessor, reports[0].Kind);
            Assert.AreSame(refusing, reports[0].Subject);
            Assert.AreSame(observation, reports[0].Observation);
        }
    }

    public sealed class ObservingInItsGetter(ExpressionObserver observer, Refusing refusing) :
        INotifyPropertyChanged
    {
        public IObservableExpression<int>? Observation { get; private set; }

        public int Observed
        {
            get
            {
                Observation ??= observer.Observe(r => r.Value, refusing);
                return Observation.Evaluation.Result;
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged
        {
            add { }
            remove { }
        }
    }

    /// <summary>
    /// An observation consumer code builds while a query builds the observation of its element is the consumer's own: a refusal met building it is reported on the consumer's expression observer naming it, and the query reports nothing
    /// </summary>
    [TestMethod]
    [DataRow(true, true)]
    [DataRow(true, false)]
    [DataRow(false, true)]
    [DataRow(false, false)]
    public void AnObservationConsumerCodeBuildsAsAQueryBuildsTheObservationOfItsElementIsTheConsumersOwn(bool observesElementsDirectly, bool useDirectSubscription)
    {
        var collectionObserver = ElementObservation.Observer(observesElementsDirectly);
        var queryReports = new List<ObserverUnhandledExceptionEventArgs>();
        collectionObserver.UnhandledException += (_, e) =>
        {
            queryReports.Add(e);
            e.Handled = true;
        };
        ((ExpressionObserver)collectionObserver.ExpressionObserver).UnhandledException += (_, e) =>
        {
            queryReports.Add(e);
            e.Handled = true;
        };
        var consumersObserver = ExpressionObserverHelpers.Create(useDirectSubscription);
        var consumersReports = new List<ExpressionObserverUnhandledExceptionEventArgs>();
        consumersObserver.UnhandledException += (_, e) =>
        {
            consumersReports.Add(e);
            e.Handled = true;
        };
        var refusing = new Refusing(7, 1);
        var element = new ObservingInItsGetter(consumersObserver, refusing);
        var source = new ObservableRangeCollection<ObservingInItsGetter>([element]);
        using var sourceQuery = collectionObserver.ObserveReadOnlyList(source);
        using var query = sourceQuery.ObserveSelect(observing => observing.Observed);
        using (element.Observation)
        {
            CollectionAssert.AreEqual(new[] { 7 }, query.ToArray());
            Assert.IsNull(query.OperationFault);
            Assert.AreEqual(0, queryReports.Count, string.Join(" | ", queryReports.Select(report => $"{report.Kind} of {report.Subject}: {report.Exception.Message}")));
            Assert.AreEqual(1, consumersReports.Count);
            Assert.AreEqual(ObserverFaultKind.EventAccessor, consumersReports[0].Kind);
            Assert.AreSame(refusing, consumersReports[0].Subject);
            Assert.AreSame(element.Observation, consumersReports[0].Observation);
        }
    }

    public sealed class DepartingWith(int value, Departing other) :
        INotifyPropertyChanged
    {
        public Departing Other { get; } = other;

        public int Value { get; } = value;

        public event PropertyChangedEventHandler? PropertyChanged
        {
            add { }
            remove => throw new InvalidOperationException("the object refuses to let go of a handler");
        }
    }

    /// <summary>
    /// Disposing of a consumer's own observation whose objects each refuse to let go of its handler returns, and each refusal is reported once on its expression observer, naming the refusing object and the observation (R2-4, R2-7)
    /// </summary>
    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void DisposingOfAConsumersObservationWhoseObjectsEachRefuseToLetGoReturnsAndReportsEachRefusal(bool useDirectSubscription)
    {
        var observer = ExpressionObserverHelpers.Create(useDirectSubscription);
        var reports = new List<ExpressionObserverUnhandledExceptionEventArgs>();
        observer.UnhandledException += (_, e) =>
        {
            reports.Add(e);
            e.Handled = true;
        };
        var other = new Departing(2);
        var departing = new DepartingWith(1, other);
        var observation = observer.Observe(d => d.Value + d.Other.Value, departing);
        Assert.AreEqual(3, observation.Evaluation.Result);
        Assert.AreEqual(0, reports.Count);
        var thrown = Caught(observation.Dispose);
        Assert.IsNull(thrown, $"disposing of the observation threw {thrown}");
        Assert.AreEqual(2, reports.Count, string.Join(" | ", reports.Select(report => $"{report.Kind} of {report.Subject}: {report.Exception.Message}")));
        Assert.IsTrue(reports.All(report => report.Kind == ObserverFaultKind.EventAccessor && ReferenceEquals(report.Observation, observation)));
        CollectionAssert.AreEquivalent(new object[] { departing, other }, reports.Select(report => report.Subject).ToArray());
    }

    public sealed class Lingering :
        INotifyPropertyChanged
    {
        PropertyChangedEventHandler? handlers;
        int value;

        public ManualResetEventSlim? Entered { get; set; }

        public ManualResetEventSlim? Leave { get; set; }

        public int Value
        {
            get
            {
                if (Entered is { } entered)
                {
                    Entered = null;
                    entered.Set();
                    Leave!.Wait(TimeSpan.FromSeconds(30));
                }
                return value;
            }
            set
            {
                this.value = value;
                handlers?.Invoke(this, new PropertyChangedEventArgs(nameof(Value)));
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged
        {
            add => handlers += value;
            remove => throw new InvalidOperationException("the object refuses to let go of a handler");
        }
    }

    /// <summary>
    /// A consumer's observation disposed of while another thread evaluates it is torn down by that thread once it has evaluated, and what tearing down throws there is reported on the observation's expression observer naming it, never thrown into that thread's change (R2-4)
    /// </summary>
    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void AConsumersObservationTornDownByTheThreadEvaluatingItReportsWhatTearingDownThrows(bool useDirectSubscription)
    {
        var observer = ExpressionObserverHelpers.Create(useDirectSubscription);
        var reports = new List<ExpressionObserverUnhandledExceptionEventArgs>();
        observer.UnhandledException += (_, e) =>
        {
            lock (reports)
                reports.Add(e);
            e.Handled = true;
        };
        var lingering = new Lingering();
        var observation = observer.Observe(l => l.Value + 1, lingering);
        Assert.AreEqual(1, observation.Evaluation.Result);
        using var entered = new ManualResetEventSlim();
        using var leave = new ManualResetEventSlim();
        lingering.Entered = entered;
        lingering.Leave = leave;
        var changing = Task.Run(() => Caught(() => lingering.Value = 2));
        Assert.IsTrue(entered.Wait(TimeSpan.FromSeconds(30)), "the other thread never began evaluating");
        var disposing = Caught(observation.Dispose);
        leave.Set();
        Assert.IsTrue(changing.Wait(TimeSpan.FromSeconds(30)), "the other thread never finished its change");
        Assert.IsNull(disposing, $"disposing of the observation threw {disposing}");
        Assert.IsNull(changing.Result, $"the change on the other thread threw {changing.Result}");
        lock (reports)
        {
            Assert.AreEqual(1, reports.Count, string.Join(" | ", reports.Select(report => $"{report.Kind} of {report.Subject}: {report.Exception.Message}")));
            Assert.AreEqual(ObserverFaultKind.EventAccessor, reports[0].Kind);
            Assert.AreSame(lingering, reports[0].Subject);
            Assert.AreSame(observation, reports[0].Observation);
        }
    }

    public sealed class Clinging(params int[] items) :
        Collection<int>(items),
        INotifyCollectionChanged
    {
        NotifyCollectionChangedEventHandler? handlers;

        public event NotifyCollectionChangedEventHandler? CollectionChanged
        {
            add => handlers += value;
            remove => throw new InvalidOperationException("the collection refuses to let go of a handler");
        }
    }

    public sealed class Owning(Clinging inner)
    {
        public Clinging Inner { get; } = inner;
    }

    /// <summary>
    /// Disposing of a flattening whose inner collections each refuse to let go of its handler returns, and each refusal is reported once on the collection observer, naming the collection (R2-4, group C)
    /// </summary>
    [TestMethod]
    public void DisposingOfAFlatteningWhoseInnerCollectionsEachRefuseToLetGoReportsEachRefusal()
    {
        var collectionObserver = ElementObservation.Observer(true);
        var reports = new List<CollectionObserverUnhandledExceptionEventArgs>();
        collectionObserver.UnhandledException += (_, e) =>
        {
            reports.Add(e);
            e.Handled = true;
        };
        var first = new Clinging(1, 2);
        var second = new Clinging(3);
        var owners = new ObservableRangeCollection<Owning>([new Owning(first), new Owning(second)]);
        using var sourceQuery = collectionObserver.ObserveReadOnlyList(owners);
        var query = sourceQuery.ObserveSelectMany(owning => owning.Inner);
        CollectionAssert.AreEqual(new[] { 1, 2, 3 }, query.ToArray());
        var thrown = Caught(query.Dispose);
        Assert.IsNull(thrown, $"disposing of the query threw {thrown}");
        Assert.AreEqual(2, reports.Count, string.Join(" | ", reports.Select(report => $"{report.Kind} of {report.Subject}: {report.Exception.Message}")));
        Assert.IsTrue(reports.All(report => report.Kind == ObserverFaultKind.EventAccessor), string.Join(" | ", reports.Select(report => report.Kind)));
        CollectionAssert.AreEquivalent(new object[] { first, second }, reports.Select(report => report.Subject).ToArray());
    }

    public static class SharedReads
    {
        public static Departing A = new(10);

        public static Departing B = new(20);
    }

    /// <summary>
    /// Disposing of a query whose lambda reads two parts shared across its elements, each over an object which refuses to let go of its handler, returns, and each refusal is reported once on the collection observer, naming the object (R2-4, group C)
    /// </summary>
    [TestMethod]
    [DataRow("where")]
    [DataRow("select")]
    [DataRow("order by")]
    public void DisposingOfAQueryWhoseSharedPartsEachRefuseToLetGoReportsEachRefusal(string kind)
    {
        var collectionObserver = ElementObservation.Observer(true);
        var reports = new List<ObserverUnhandledExceptionEventArgs>();
        collectionObserver.UnhandledException += (_, e) =>
        {
            reports.Add(e);
            e.Handled = true;
        };
        ((ExpressionObserver)collectionObserver.ExpressionObserver).UnhandledException += (_, e) =>
        {
            reports.Add(e);
            e.Handled = true;
        };
        SharedReads.A = new Departing(10);
        SharedReads.B = new Departing(20);
        var a = SharedReads.A;
        var b = SharedReads.B;
        var cells = new ObservableRangeCollection<Departing>([new Departing(1), new Departing(2)]);
        using var sourceQuery = collectionObserver.ObserveReadOnlyList(cells);
        IDisposable query = kind switch
        {
            "where" => sourceQuery.ObserveWhere(cell => cell.Value + SharedReads.A.Value + SharedReads.B.Value > 0),
            "select" => sourceQuery.ObserveSelect(cell => cell.Value + SharedReads.A.Value + SharedReads.B.Value),
            _ => sourceQuery.ObserveOrderBy(cell => cell.Value + SharedReads.A.Value + SharedReads.B.Value)
        };
        reports.Clear();
        var thrown = Caught(query.Dispose);
        Assert.IsNull(thrown, $"disposing of the query threw {thrown}");
        var shared = reports.Where(report => ReferenceEquals(report.Subject, a) || ReferenceEquals(report.Subject, b)).ToList();
        Assert.AreEqual(2, shared.Count, string.Join(" | ", reports.Select(report => $"{report.Kind} of {report.Subject}: {report.Exception.Message}")));
        Assert.IsTrue(shared.All(report => report.Kind == ObserverFaultKind.EventAccessor));
        CollectionAssert.AreEquivalent(new object[] { a, b }, shared.Select(report => report.Subject).ToArray());
    }
}
