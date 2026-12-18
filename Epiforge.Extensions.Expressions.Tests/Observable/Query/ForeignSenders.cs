namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// An element which announces its changes with another object as the sender, as a proxy does which hands its handlers to the object it wraps, is held by a query observing its elements itself as by one building an observation of each, and such a query warns its observer's logger once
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

    [TestMethod]
    [DataRow("where", false)]
    [DataRow("where", true)]
    [DataRow("select", false)]
    [DataRow("select", true)]
    [DataRow("order by", false)]
    [DataRow("order by", true)]
    public void AnElementAnnouncingWithAnotherSenderIsHeld(string kind, bool observesElementsDirectly)
    {
        var (observer, _) = Observer(observesElementsDirectly);
        var proxies = Source();
        var source = new ObservableRangeCollection<Proxy>(proxies);
        using var sourceQuery = observer.ObserveReadOnlyList(source);
        using var query = Query(kind, sourceQuery);
        var held = (System.Collections.IEnumerable)query;
        AssertHeld(kind, source, held, "as built");
        proxies[1].Inner.Rank = 9;
        AssertHeld(kind, source, held, "after b changed");
        proxies[0].Inner.Rank = 0;
        AssertHeld(kind, source, held, "after a changed");
        proxies[3].Inner.Rank = 6;
        AssertHeld(kind, source, held, "after d changed");
        source.Add(new Proxy("f", 3));
        source[5].Inner.Rank = 8;
        AssertHeld(kind, source, held, "after f arrived and changed");
    }

    [TestMethod]
    [DataRow("where")]
    [DataRow("select")]
    [DataRow("order by")]
    public void AQueryObservingItsElementsItselfWarnsOnceOfAnotherSender(string kind)
    {
        var (observer, logger) = Observer(true);
        var proxies = Source();
        var source = new ObservableRangeCollection<Proxy>(proxies);
        using var sourceQuery = observer.ObserveReadOnlyList(source);
        using var query = Query(kind, sourceQuery);
        Assert.AreEqual(0, logger.Warnings.Count, $"the query warned as it was built: [{string.Join(" / ", logger.Warnings.Select(warning => warning.Message))}]");
        proxies[1].Inner.Rank = 9;
        proxies[2].Inner.Rank = 0;
        proxies[1].Inner.Rank = 3;
        var warnings = logger.Warnings;
        Assert.AreEqual(1, warnings.Count, $"the warnings were [{string.Join(" / ", warnings.Select(warning => warning.Message))}]");
        Assert.AreEqual("Epiforge_Extensions_Expressions_ElementChangeAnnouncedByAnotherSender", warnings[0].EventId.Name);
        StringAssert.Contains(warnings[0].Message, "Rank", "the warning did not name the query");
    }

    [TestMethod]
    [DataRow("where")]
    [DataRow("select")]
    [DataRow("order by")]
    public void AQueryBuildingAnObservationOfEachElementDoesNotWarnOfAnotherSender(string kind)
    {
        var (observer, logger) = Observer(false);
        var proxies = Source();
        var source = new ObservableRangeCollection<Proxy>(proxies);
        using var sourceQuery = observer.ObserveReadOnlyList(source);
        using var query = Query(kind, sourceQuery);
        proxies[1].Inner.Rank = 9;
        proxies[2].Inner.Rank = 0;
        Assert.AreEqual(0, logger.Warnings.Count, $"the warnings were [{string.Join(" / ", logger.Warnings.Select(warning => warning.Message))}]");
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
