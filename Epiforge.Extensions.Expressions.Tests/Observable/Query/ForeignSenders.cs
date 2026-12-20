namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// An element which announces its changes with another object as the sender, as a proxy does which hands its handlers to the object it wraps, is not heard by a query observing its elements itself, as it is by one building an observation of each; an element which left a query but refused to let go of it changes nothing the query holds
/// </summary>
[TestClass]
public class ForeignSenders
{
    public sealed class Inner :
        INotifyPropertyChanged
    {
        int rank;

        public int Rank
        {
            get => rank;
            set
            {
                rank = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Rank)));
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged;
    }

    public sealed class Proxy(string name, int rank) :
        INotifyPropertyChanged
    {
        public Inner Inner { get; } = new() { Rank = rank };

        public string Name { get; } = name;

        public int Rank =>
            Inner.Rank;

        public event PropertyChangedEventHandler? PropertyChanged
        {
            add => Inner.PropertyChanged += value;
            remove => Inner.PropertyChanged -= value;
        }

        public override string ToString() =>
            Name;
    }

    public sealed class Refusing(string name, int rank) :
        INotifyPropertyChanged
    {
        PropertyChangedEventHandler? handlers;
        int rank = rank;
        readonly List<InvalidOperationException> refusals = [];

        public string Name { get; } = name;

        /// <summary>
        /// Gets what the element threw each time it refused to take or let go of a handler, in order
        /// </summary>
        public IReadOnlyList<InvalidOperationException> Refusals
        {
            get
            {
                lock (refusals)
                    return [.. refusals];
            }
        }

        public int Rank
        {
            get => rank;
            set
            {
                rank = value;
                handlers?.Invoke(this, new PropertyChangedEventArgs(nameof(Rank)));
            }
        }

        public bool RefusesRemoval { get; set; }

        public bool RefusesSecondHandler { get; set; }

        public event PropertyChangedEventHandler? PropertyChanged
        {
            add
            {
                if (RefusesSecondHandler && handlers is not null)
                    throw Refuse($"{Name} refuses a second handler");
                handlers += value;
            }
            remove
            {
                if (RefusesRemoval)
                    throw Refuse($"{Name} refuses to let go of a handler");
                handlers -= value;
            }
        }

        InvalidOperationException Refuse(string message)
        {
            var refusal = new InvalidOperationException(message);
            lock (refusals)
                refusals.Add(refusal);
            return refusal;
        }

        public override string ToString() =>
            Name;
    }

    sealed class RecordingLogger :
        Microsoft.Extensions.Logging.ILogger
    {
        public ConcurrentQueue<(Microsoft.Extensions.Logging.LogLevel Level, Microsoft.Extensions.Logging.EventId EventId, string Message)> Entries { get; } = new();

        public IReadOnlyList<(Microsoft.Extensions.Logging.LogLevel Level, Microsoft.Extensions.Logging.EventId EventId, string Message)> Warnings =>
            [.. Entries.Where(entry => entry.Level >= Microsoft.Extensions.Logging.LogLevel.Warning)];

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull =>
            null;

        public bool IsEnabled(Microsoft.Extensions.Logging.LogLevel logLevel) =>
            true;

        public void Log<TState>(Microsoft.Extensions.Logging.LogLevel logLevel, Microsoft.Extensions.Logging.EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            Entries.Enqueue((logLevel, eventId, formatter(state, exception)));
    }

    static void AssertHeld(string kind, IReadOnlyList<Proxy> source, System.Collections.IEnumerable query, string when)
    {
        var expected = kind switch
        {
            "where" => source.Where(proxy => proxy.Rank > 3).Cast<object>().ToList(),
            "select" => source.Select(proxy => (object)(proxy.Rank + 1)).ToList(),
            _ => source.OrderBy(proxy => proxy.Rank).ThenByDescending(proxy => proxy.Rank % 2).Cast<object>().ToList()
        };
        var actual = query.Cast<object>().ToList();
        CollectionAssert.AreEqual(expected, actual, $"{when}: expected [{string.Join(", ", expected)}], held [{string.Join(", ", actual)}]");
    }

    /// <summary>
    /// Declares that the row expects every refusal by <paramref name="refusing"/> to be reported as what an event accessor threw, with the element as its subject
    /// </summary>
    static UnhandledReports.Expectation ExpectRefusals(Refusing refusing) =>
        UnhandledReports.Expect(report => report.Kind == ObserverFaultKind.EventAccessor && ReferenceEquals(report.Subject, refusing) && refusing.Refusals.Contains(report.Exception));

    static (CollectionObserver Observer, RecordingLogger Logger) Observer(bool observesElementsDirectly)
    {
        var logger = new RecordingLogger();
        return (new CollectionObserver(ExpressionObserverHelpers.Create(true, new ExpressionObserverOptions { Logger = logger, ObservesElementsDirectly = observesElementsDirectly })), logger);
    }

    static IDisposable Query(string kind, IObservableCollectionQuery<Proxy> sourceQuery) =>
        kind switch
        {
            "where" => (IDisposable)sourceQuery.ObserveWhere(proxy => proxy.Rank > 3),
            "select" => (IDisposable)sourceQuery.ObserveSelect(proxy => proxy.Rank + 1),
            _ => (IDisposable)sourceQuery.ObserveOrderBy((proxy => proxy.Rank, false), (proxy => proxy.Rank % 2, true))
        };

    static List<Proxy> Source() =>
        [new("a", 5), new("b", 1), new("c", 7), new("d", 2), new("e", 4)];

    /// <summary>
    /// A change announced with another object as the sender is held by a query building an observation of each element, and is ignored by one observing its elements itself, which holds what it held before
    /// </summary>
    [TestMethod]
    [DataRow("where", false)]
    [DataRow("where", true)]
    [DataRow("select", false)]
    [DataRow("select", true)]
    [DataRow("order by", false)]
    [DataRow("order by", true)]
    public void AnElementAnnouncingWithAnotherSenderIsHeldOnlyWhereAnObservationOfEachIsBuilt(string kind, bool observesElementsDirectly)
    {
        var (observer, _) = Observer(observesElementsDirectly);
        var proxies = Source();
        var source = new ObservableRangeCollection<Proxy>(proxies);
        using var sourceQuery = observer.ObserveReadOnlyList(source);
        using var query = Query(kind, sourceQuery);
        var held = (System.Collections.IEnumerable)query;
        void change(Proxy proxy, int rank, string when)
        {
            var before = held.Cast<object>().ToList();
            proxy.Inner.Rank = rank;
            if (observesElementsDirectly)
                CollectionAssert.AreEqual(before, held.Cast<object>().ToList(), $"{when}: held [{string.Join(", ", before)}], and now holds [{string.Join(", ", held.Cast<object>())}]");
            else
                AssertHeld(kind, source, held, when);
        }
        AssertHeld(kind, source, held, "as built");
        change(proxies[1], 9, "after b changed");
        change(proxies[0], 0, "after a changed");
        change(proxies[3], 6, "after d changed");
        source.Add(new Proxy("f", 3));
        change(source[5], 8, "after f arrived and changed");
    }

    [TestMethod]
    [DataRow("where", "removal")]
    [DataRow("select", "removal")]
    [DataRow("order by", "removal")]
    [DataRow("where", "clear")]
    [DataRow("select", "clear")]
    [DataRow("order by", "clear")]
    public void AnElementWhichLeftStillHeardBecauseItRefusedToLetGoIsNotTakenForAnotherSender(string kind, string departure)
    {
        var (observer, logger) = Observer(true);
        var refusing = new Refusing("refusing", 5);
        var source = new ObservableRangeCollection<Refusing>([refusing, new("other", 7), new("third", 1)]);
        using var sourceQuery = observer.ObserveReadOnlyList(source);
        using var query = kind switch
        {
            "where" => (IDisposable)sourceQuery.ObserveWhere(element => element.Rank > 3),
            "select" => (IDisposable)sourceQuery.ObserveSelect(element => element.Rank + 1),
            _ => (IDisposable)sourceQuery.ObserveOrderBy((element => element.Rank, false), (element => element.Rank % 2, true))
        };
        refusing.RefusesRemoval = true;
        using var reported = ExpectRefusals(refusing);
        try
        {
            if (departure == "removal")
                source.RemoveAt(0);
            else
                source.Clear();
        }
        catch (InvalidOperationException)
        {
        }
        var held = ((IEnumerable)query).Cast<object>().ToList();
        refusing.Rank = 9;
        refusing.Rank = 2;
        Assert.AreEqual(0, logger.Warnings.Count, $"the warnings were [{string.Join(" / ", logger.Warnings.Select(warning => warning.Message))}]");
        CollectionAssert.AreEqual(held, ((IEnumerable)query).Cast<object>().ToList(), "a change of an element which had left changed what the query holds");
    }

    [TestMethod]
    public void AnElementAnOrderingHeardByOneKeyAloneIsNotTakenForAnotherSenderOnceItLeaves()
    {
        var (observer, logger) = Observer(true);
        var source = new ObservableRangeCollection<Refusing>([new("other", 7), new("third", 1)]);
        using var sourceQuery = observer.ObserveReadOnlyList(source);
        using var query = sourceQuery.ObserveOrderBy((element => element.Rank, false), (element => element.Rank % 2, true));
        var refusing = new Refusing("refusing", 5) { RefusesRemoval = true, RefusesSecondHandler = true };
        using var reported = ExpectRefusals(refusing);
        try
        {
            source.Add(refusing);
        }
        catch (InvalidOperationException)
        {
        }
        try
        {
            source.Remove(refusing);
        }
        catch (InvalidOperationException)
        {
        }
        var held = query.ToList();
        refusing.Rank = 9;
        Assert.AreEqual(0, logger.Warnings.Count, $"the warnings were [{string.Join(" / ", logger.Warnings.Select(warning => warning.Message))}]");
        CollectionAssert.AreEqual(held, query.ToList(), "a change of an element which had left changed what the query holds");
    }
}
