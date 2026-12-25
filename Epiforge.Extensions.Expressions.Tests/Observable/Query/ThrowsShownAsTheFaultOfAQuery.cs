namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// What a consumer's code throws as a query reads, transforms or totals is the fault the query shows, never thrown to whoever makes the query or changes its source, and gone once nothing throws; and a report whose handler marks it as handled and then throws is one nothing handled
/// </summary>
[TestClass]
[DoNotParallelize]
public class ThrowsShownAsTheFaultOfAQuery
{
    sealed class ThrownException :
        Exception
    {
    }

    sealed class ThrowingDictionary :
        IReadOnlyDictionary<int, int>
    {
        public int this[int key] => throw new ThrownException();

        public IEnumerable<int> Keys => throw new ThrownException();

        public IEnumerable<int> Values => throw new ThrownException();

        public int Count => 1;

        public bool ContainsKey(int key) =>
            true;

        public IEnumerator<KeyValuePair<int, int>> GetEnumerator() =>
            throw new ThrownException();

        public bool TryGetValue(int key, out int value) =>
            throw new ThrownException();

        IEnumerator IEnumerable.GetEnumerator() =>
            GetEnumerator();
    }

    sealed class ThrowingList :
        IReadOnlyList<int>
    {
        public int this[int index] => throw new ThrownException();

        public int Count => 1;

        public IEnumerator<int> GetEnumerator() =>
            throw new ThrownException();

        IEnumerator IEnumerable.GetEnumerator() =>
            GetEnumerator();
    }

    sealed class Refusing :
        INotifyPropertyChanged
    {
        PropertyChangedEventHandler? handlers;

        public int Value { get; } = 1;

        public event PropertyChangedEventHandler? PropertyChanged
        {
            add => handlers += value;
            remove
            {
                handlers -= value;
                throw new ThrownException();
            }
        }
    }

    sealed class RefusingAtFirst(int refusals) :
        INotifyPropertyChanged
    {
        PropertyChangedEventHandler? handlers;
        int refusals = refusals;
        int value = 1;

        public int Negated =>
            -value;

        public int Refused { get; private set; }

        public int Squared =>
            value * value;

        public int Value
        {
            get => value;
            set
            {
                this.value = value;
                handlers?.Invoke(this, new(null));
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged
        {
            add
            {
                if (--refusals >= 0)
                {
                    ++Refused;
                    throw new ThrownException();
                }
                handlers += value;
            }
            remove => handlers -= value;
        }
    }

    sealed class Link :
        INotifyPropertyChanged
    {
        PropertyChangedEventHandler? handlers;
        Link? next;
        int value;

        public int Heard =>
            handlers?.GetInvocationList().Length ?? 0;

        public Link? Next
        {
            get => next;
            set
            {
                next = value;
                handlers?.Invoke(this, new(nameof(Next)));
            }
        }

        public int Value
        {
            get => value;
            set
            {
                this.value = value;
                handlers?.Invoke(this, new(nameof(Value)));
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged
        {
            add => handlers += value;
            remove => handlers -= value;
        }
    }

    sealed class Rank(int value) :
        IComparable
    {
        public static bool IsThrowing { get; set; }

        public int Value { get; } = value;

        public int CompareTo(object? obj) =>
            IsThrowing ? throw new ThrownException() : Value.CompareTo(((Rank)obj!).Value);
    }

    sealed class ThrowingAsItIsAsked :
        Microsoft.Extensions.Logging.ILogger
    {
        public int Asked { get; private set; }

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull =>
            null;

        public bool IsEnabled(Microsoft.Extensions.Logging.LogLevel logLevel)
        {
            ++Asked;
            throw new ThrownException();
        }

        public void Log<TState>(Microsoft.Extensions.Logging.LogLevel logLevel, Microsoft.Extensions.Logging.EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
        }
    }

    /// <summary>
    /// An element whose rank throws the same exception each time it is read while there is one to throw
    /// </summary>
    sealed class Throwing(int rank) :
        INotifyPropertyChanged
    {
        int rank = rank;

        public int Rank
        {
            get
            {
                ++Reads;
                return Thrown is { } thrown ? throw thrown : rank;
            }
            set
            {
                rank = value;
                PropertyChanged?.Invoke(this, new(nameof(Rank)));
            }
        }

        public int Reads { get; private set; }

        public ThrownException? Thrown { get; set; }

        public ThrowingValue Value =>
            new(this);

        public event PropertyChangedEventHandler? PropertyChanged;
    }

    /// <summary>
    /// A value through which an element's rank is read
    /// </summary>
    readonly struct ThrowingValue(Throwing throwing) :
        INotifyPropertyChanged
    {
        public int Rank =>
            throwing.Rank;

        public event PropertyChangedEventHandler? PropertyChanged
        {
            add => throwing.PropertyChanged += value;
            remove => throwing.PropertyChanged -= value;
        }
    }

    static bool isPinnedThrowing;

    public static int Pinned =>
        isPinnedThrowing ? throw new ThrownException() : 5;

    static int Checked(int value) =>
        value < 0 ? throw new ThrownException() : value;

    static void ShowsItsFaultUntilRight(IObservableScalarQuery<int> query, Action wrong, Action right, int expected)
    {
        Assert.IsNull(query.Evaluation.Fault);
        for (var time = 0; time < 2; ++time)
        {
            wrong();
            Assert.IsInstanceOfType<ThrownException>(query.Evaluation.Fault);
            right();
            Assert.IsNull(query.Evaluation.Fault);
            Assert.AreEqual(expected, query.Evaluation.Result);
        }
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void ATransformWhichThrowsIsTheFaultOfItsQuery(bool isWrongAsItIsMade)
    {
        var source = new ObservableCollection<int>([isWrongAsItIsMade ? -1 : 1]);
        var collections = new CollectionObserver();
        using var elements = collections.ObserveReadOnlyList(source);
        using var first = elements.ObserveFirst();
        using var transformed = first.ObserveTransform(value => Checked(value) * 2);
        if (isWrongAsItIsMade)
        {
            Assert.IsInstanceOfType<ThrownException>(transformed.Evaluation.Fault);
            source[0] = 1;
        }
        ShowsItsFaultUntilRight(transformed, () => source[0] = -1, () => source[0] = 3, 6);
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void AnAccumulatorWhichThrowsIsTheFaultOfItsQuery(bool isWrongAsItIsMade)
    {
        var source = new ObservableCollection<int>([isWrongAsItIsMade ? -1 : 1, 2]);
        var collections = new CollectionObserver();
        using var elements = collections.ObserveReadOnlyList(source);
        using var aggregate = elements.ObserveAggregate(static () => 0, static (total, value) => total + Checked(value), static total => total);
        if (isWrongAsItIsMade)
        {
            Assert.IsInstanceOfType<ThrownException>(aggregate.Evaluation.Fault);
            source[0] = 1;
        }
        ShowsItsFaultUntilRight(aggregate, () => source[0] = -1, () => source[0] = 3, 5);
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void AnAccumulatorOfADictionaryWhichThrowsIsTheFaultOfItsQuery(bool isWrongAsItIsMade)
    {
        var source = new ObservableDictionary<int, int> { [0] = isWrongAsItIsMade ? -1 : 1, [1] = 2 };
        var collections = new CollectionObserver();
        using var pairs = collections.ObserveReadOnlyDictionary(source);
        using var aggregate = pairs.ObserveAggregate(static () => 0, static (total, _, value) => total + Checked(value), static total => total);
        if (isWrongAsItIsMade)
        {
            Assert.IsInstanceOfType<ThrownException>(aggregate.Evaluation.Fault);
            source[0] = 1;
        }
        ShowsItsFaultUntilRight(aggregate, () => source[0] = -1, () => source[0] = 3, 5);
    }

    [TestMethod]
    public void ADictionaryWhichThrowsAsItIsReadIsTheFaultOfItsAggregate()
    {
        var collections = new CollectionObserver();
        using var pairs = collections.ObserveReadOnlyDictionary(new ThrowingDictionary());
        using var aggregate = pairs.ObserveAggregate(static () => 0, static (total, _, value) => total + value, static total => total);
        Assert.IsInstanceOfType<ThrownException>(aggregate.Evaluation.Fault);
    }

    [TestMethod]
    public void AListWhichThrowsAsItIsReadIsTheFaultOfItsElement()
    {
        var collections = new CollectionObserver();
        using var elements = collections.ObserveReadOnlyList(new ThrowingList());
        using var element = elements.ObserveElementAt(0);
        Assert.IsInstanceOfType<ThrownException>(element.Evaluation.Fault);
    }

    [TestMethod]
    public void ASumAChangeTakesPastItsRangeIsItsFaultUntilItIsWithinItAgain()
    {
        var source = new ObservableCollection<decimal>([decimal.MaxValue]);
        var collections = new CollectionObserver();
        using var elements = collections.ObserveReadOnlyList(source);
        using var sum = elements.ObserveSum();
        source.Add(decimal.MaxValue);
        Assert.IsInstanceOfType<OverflowException>(sum.Evaluation.Fault);
        source.RemoveAt(1);
        Assert.IsNull(sum.Evaluation.Fault);
        Assert.AreEqual(decimal.MaxValue, sum.Evaluation.Result);
    }

    [TestMethod]
    public void AReportMarkedAsHandledByAHandlerWhichThenThrowsIsNotHandled()
    {
        using var expected = UnhandledReports.Expect(static report => report.Exception is ThrownException);
        var observer = new ExpressionObserver();
        var collections = new CollectionObserver(observer);
        void hear(object? sender, ObserverUnhandledExceptionEventArgs e)
        {
            e.Handled = true;
            throw new InvalidOperationException("a handler of a report");
        }
        observer.UnhandledException += hear;
        collections.UnhandledException += hear;
        var source = new ObservableCollection<Refusing>([new()]);
        using var elements = collections.ObserveReadOnlyList(source);
        using var query = elements.ObserveSelect(element => element.Value);
        source.RemoveAt(0);
        Assert.AreEqual(1, expected.Reports.Count);
        Assert.IsFalse(expected.Reports[0].Handled);
    }

    [TestMethod]
    public void AReadASharedPartPinsWhichThrowsIsTheFaultOfWhatReadsThePartForItsLife()
    {
        var observer = new ExpressionObserver();
        var shared = new TestPerson("Alice");
        var first = new TestPerson("Bob");
        isPinnedThrowing = true;
        try
        {
            using var faulted = observer.Observe(person => person.Name!.Length + (shared.Name!.Length + Pinned), first);
            Assert.IsInstanceOfType<ThrownException>(faulted.Evaluation.Fault);
            first.Name = "Robert";
            Assert.IsInstanceOfType<ThrownException>(faulted.Evaluation.Fault);
            isPinnedThrowing = false;
            first.Name = "Rob";
            shared.Name = "Al";
            Assert.IsInstanceOfType<ThrownException>(faulted.Evaluation.Fault);
            first.Name = "Robert";
        }
        finally
        {
            isPinnedThrowing = false;
        }
        using var right = observer.Observe(person => person.Name!.Length + (shared.Name!.Length + Pinned), first);
        Assert.IsNull(right.Evaluation.Fault);
        Assert.AreEqual(13, right.Evaluation.Result);
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void ASourceWhichRefusesTwoObservationsIsHeardByBothOnceItTakesAThird(bool isAccelerated)
    {
        var observer = new ExpressionObserver(new ExpressionObserverOptions { UseObservationAcceleration = isAccelerated });
        var reported = 0;
        observer.UnhandledException += (_, e) =>
        {
            Assert.AreEqual(ObserverFaultKind.EventAccessor, e.Kind);
            Interlocked.Increment(ref reported);
            e.Handled = true;
        };
        var source = new RefusingAtFirst(2);
        using var first = observer.Observe(each => each.Value + 1, source);
        using var second = observer.Observe(each => each.Negated, source);
        Assert.AreEqual(2, source.Refused);
        Assert.AreEqual(2, reported);
        using var third = observer.Observe(each => each.Squared, source);
        source.Value = 10;
        Assert.AreEqual("11, -10, 100", $"{first.Evaluation.Result}, {second.Evaluation.Result}, {third.Evaluation.Result}");
        Assert.AreEqual(2, reported);
    }

    [TestMethod]
    public void ACallbackWhichRefusesTheDeliveryOfAFaultIsAskedForItWithTheNextChange()
    {
        var collections = new CollectionObserver();
        var reported = 0;
        collections.UnhandledException += (_, e) =>
        {
            Assert.AreEqual(ObserverFaultKind.ConsumerSynchronization, e.Kind);
            Interlocked.Increment(ref reported);
            e.Handled = true;
        };
        var isRefusing = false;
        var source = new ObservableCollection<TestPerson>([new("John")]);
        using var people = collections.ObserveReadOnlyList(source);
        using var filtered = people.ObserveWhere(person => person.Name!.Length == 4);
        using var synchronized = filtered.ObserveUsingSynchronizationCallback(new object(), (_, _, act, _) =>
        {
            if (isRefusing)
            {
                isRefusing = false;
                throw new ThrownException();
            }
            act();
        });
        isRefusing = true;
        source.Add(new());
        Assert.IsNotNull(filtered.OperationFault);
        Assert.AreEqual(1, reported);
        Assert.IsNull(synchronized.OperationFault);
        source.Add(new("Jane"));
        Assert.IsNotNull(synchronized.OperationFault);
        Assert.AreEqual(1, reported);
    }

    [TestMethod]
    public void KeysWhichThrowAsAListIsReadAgainAreAFaultUntilItIsReadOnceMore()
    {
        var collections = new CollectionObserver();
        var source = new ObservableRangeCollection<Rank>([new(3), new(1), new(2)]);
        using var elements = collections.ObserveReadOnlyList(source);
        using var ordered = elements.ObserveOrderBy(rank => rank);
        Assert.AreEqual("1, 2, 3", string.Join(", ", ordered.Select(rank => rank.Value)));
        var kept = source.ToArray();
        Rank.IsThrowing = true;
        try
        {
            source.Reset(kept);
            Assert.IsNotNull(ordered.OperationFault);
        }
        finally
        {
            Rank.IsThrowing = false;
        }
        source.Reset(kept);
        Assert.IsNull(ordered.OperationFault);
        Assert.AreEqual("1, 2, 3", string.Join(", ", ordered.Select(rank => rank.Value)));
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void ALoggerWhichThrowsAsItIsAskedWhetherItIsEnabledFaultsNothing(bool isAccelerated)
    {
        var logger = new ThrowingAsItIsAsked();
        var collections = new CollectionObserver(new ExpressionObserver(new ExpressionObserverOptions { Logger = logger, UseObservationAcceleration = isAccelerated }));
        var source = new ObservableCollection<TestPerson>([new("John")]);
        using var people = collections.ObserveReadOnlyList(source);
        using var lengths = people.ObserveSelect(person => person.Name!.Length);
        source.Add(new("Bridget"));
        source[0].Name = "Al";
        Assert.AreNotEqual(0, logger.Asked);
        Assert.IsNull(lengths.OperationFault);
        CollectionAssert.AreEqual(new[] { 2, 7 }, lengths.ToArray());
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void WhatAnOperandAfterOneWhichThrowsReadsIsHeardWhileItThrows(bool isAccelerated)
    {
        var observer = new ExpressionObserver(new ExpressionObserverOptions { UseObservationAcceleration = isAccelerated });
        var first = new Link { Value = -1, Next = new() { Value = 1 } };
        using var observation = observer.Observe(link => Checked(link.Value) + link.Next!.Value, first);
        Assert.IsInstanceOfType<ThrownException>(observation.Evaluation.Fault);
        var next = new Link { Value = 2 };
        first.Next = next;
        Assert.AreEqual(1, next.Heard);
        first.Value = 5;
        Assert.AreEqual(7, observation.Evaluation.Result);
        first.Value = -1;
        Assert.IsInstanceOfType<ThrownException>(observation.Evaluation.Fault);
        var another = new Link { Value = 3 };
        first.Next = another;
        Assert.AreEqual("0, 1", $"{next.Heard}, {another.Heard}");
        first.Value = 5;
        Assert.AreEqual(8, observation.Evaluation.Result);
    }

    static IEnumerable<object[]> Reads =>
        from kind in new[] { "Where, arriving", "Where", "Select, arriving", "Select", "OrderBy, arriving", "OrderBy", "an observation", "an observation through a value" }
        from way in new[] { "accelerated", "directly", "on the graph" }
        select new object[] { kind, way };

    /// <summary>
    /// What a getter throws each time it is read is itself the fault of what reads it, which reads it no more as the fault is read or another element changes, and is gone once the getter throws no longer
    /// </summary>
    [TestMethod]
    [DynamicData(nameof(Reads))]
    public void WhatAGetterThrowsEveryTimeIsShownWithoutReadingItAgain(string kind, string way)
    {
        var collections = new CollectionObserver(new ExpressionObserver(new ExpressionObserverOptions { ObservesElementsDirectly = way == "directly", UseObservationAcceleration = way != "on the graph" }));
        var throwing = new Throwing(5);
        var other = new Throwing(6);
        var arrives = kind.EndsWith("arriving", StringComparison.Ordinal);
        var source = new ObservableCollection<Throwing>(arrives ? [other] : [throwing, other]);
        using var elements = collections.ObserveReadOnlyList(source);
        Func<Exception?> fault;
        IDisposable made;
        switch (kind.Split(',')[0])
        {
            case "Where":
                var filtered = elements.ObserveWhere(element => element.Rank > 0);
                (made, fault) = (filtered, () => filtered.OperationFault);
                break;
            case "Select":
                var ranks = elements.ObserveSelect(element => element.Rank);
                (made, fault) = (ranks, () => ranks.OperationFault);
                break;
            case "OrderBy":
                var ordered = elements.ObserveOrderBy(element => element.Rank);
                (made, fault) = (ordered, () => ordered.OperationFault);
                break;
            default:
                var observation = kind == "an observation" ? collections.ExpressionObserver.Observe(element => element.Rank, throwing) : collections.ExpressionObserver.Observe(element => element.Value.Rank, throwing);
                (made, fault) = (observation, () => observation.Evaluation.Fault);
                break;
        }
        using var disposedOf = made;
        Exception? shown()
        {
            var each = fault();
            while (each is { InnerException: { } inner })
                each = inner;
            return each;
        }
        throwing.Thrown = new();
        if (arrives)
            source.Add(throwing);
        else
            throwing.Rank = 7;
        var reads = throwing.Reads;
        Assert.AreSame(throwing.Thrown, shown());
        Assert.AreSame(throwing.Thrown, shown());
        other.Rank = 8;
        Assert.AreSame(throwing.Thrown, shown());
        Assert.AreEqual(reads, throwing.Reads);
        throwing.Thrown = null;
        throwing.Rank = 9;
        Assert.IsNull(fault());
    }
}
