namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// A query told to observe its elements itself which cannot warns its observer's logger once, naming itself and why
/// </summary>
[TestClass]
public class ElementObservationFallbackWarnings
{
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

    static IObservableCollectionQuery<WatchedMember> Ordering(IObservableCollectionQuery<WatchedMember> sourceQuery, int keyCount)
    {
        var keys = new (Expression<Func<WatchedMember, IComparable>> selector, bool isDescending)[keyCount];
        for (var i = 0; i < keyCount - 1; ++i)
            keys[i] = (member => member.Name!, false);
        keys[keyCount - 1] = (member => member.Rank, false);
        return sourceQuery.ObserveOrderBy(keys);
    }

    static (CollectionObserver Observer, RecordingLogger Logger) Observer(bool observesElementsDirectly, bool useDirectSubscription = true)
    {
        var logger = new RecordingLogger();
        return (new CollectionObserver(ExpressionObserverHelpers.Create(useDirectSubscription, new ExpressionObserverOptions { Logger = logger, ObservesElementsDirectly = observesElementsDirectly })), logger);
    }

    static IDisposable WatchedQuery(string kind, IObservableCollectionQuery<WatchedMember> sourceQuery, int keyCount = 1) =>
        kind switch
        {
            "where" => (IDisposable)sourceQuery.ObserveWhere(member => member.Rank > 3),
            "select" => (IDisposable)sourceQuery.ObserveSelect(member => member.Rank + 1),
            _ => (IDisposable)Ordering(sourceQuery, keyCount)
        };

    [TestMethod]
    [DataRow("where", "direct subscription is off", "Rank")]
    [DataRow("select", "direct subscription is off", "Rank")]
    [DataRow("order by", "direct subscription is off", "Rank")]
    [DataRow("order by", "33 keys", "Rank")]
    [DataRow("select", "value type", "+ 1")]
    [DataRow("order by", "value type", "number")]
    public void AQueryWhichCannotObserveItsElementsItselfWarnsOnce(string kind, string reason, string named)
    {
        var (observer, logger) = Observer(true, reason != "direct subscription is off");
        if (reason == "value type")
        {
            var numbers = new ObservableRangeCollection<int>(new[] { 3, 1, 2 });
            using var numberQuery = observer.ObserveReadOnlyList(numbers);
            using var built = kind == "select" ? (IDisposable)numberQuery.ObserveSelect(number => number + 1) : (IDisposable)numberQuery.ObserveOrderBy(number => (IComparable)number);
            using var builtAgain = kind == "select" ? (IDisposable)numberQuery.ObserveSelect(number => number + 1) : (IDisposable)numberQuery.ObserveOrderBy(number => (IComparable)number);
            numbers.Add(4);
            numbers[0] = 5;
        }
        else
        {
            var element = new WatchedMember("element", 5);
            var source = new ObservableRangeCollection<WatchedMember>(new[] { element, new WatchedMember("other", 1) });
            using var sourceQuery = observer.ObserveReadOnlyList(source);
            using var built = WatchedQuery(kind, sourceQuery, reason == "33 keys" ? 33 : 1);
            using var builtAgain = WatchedQuery(kind, sourceQuery, reason == "33 keys" ? 33 : 1);
            Assert.IsFalse(ElementObservation.IsObservedDirectly(element), "the query observed its elements itself, so this row does not try what it is for");
            element.Rank = 2;
            source.Add(new WatchedMember("arriving", 9));
        }
        var warnings = logger.Warnings;
        Assert.AreEqual(1, warnings.Count, $"the warnings were [{string.Join(" / ", warnings.Select(warning => warning.Message))}]");
        Assert.AreEqual("Epiforge_Extensions_Expressions_QueryNotObservingElementsDirectly", warnings[0].EventId.Name);
        StringAssert.Contains(warnings[0].Message, named, "the warning did not name the query");
    }

    [TestMethod]
    [DataRow("where")]
    [DataRow("select")]
    [DataRow("order by")]
    public void AQueryWhichObservesItsElementsItselfDoesNotWarn(string kind)
    {
        var (observer, logger) = Observer(true);
        var element = new WatchedMember("element", 5);
        var source = new ObservableRangeCollection<WatchedMember>(new[] { element, new WatchedMember("other", 1) });
        using var sourceQuery = observer.ObserveReadOnlyList(source);
        using var query = WatchedQuery(kind, sourceQuery, kind == "order by" ? 32 : 1);
        Assert.IsTrue(ElementObservation.IsObservedDirectly(element), "the query did not observe its elements itself, so this row does not try what it is for");
        element.Rank = 2;
        Assert.AreEqual(0, logger.Warnings.Count, $"the warnings were [{string.Join(" / ", logger.Warnings.Select(warning => warning.Message))}]");
    }

    [TestMethod]
    [DataRow("where", "direct subscription is off")]
    [DataRow("select", "direct subscription is off")]
    [DataRow("order by", "direct subscription is off")]
    [DataRow("order by", "33 keys")]
    [DataRow("select", "value type")]
    [DataRow("order by", "value type")]
    [DataRow("where", "nothing")]
    [DataRow("select", "nothing")]
    [DataRow("order by", "nothing")]
    public void AQueryNotToldToObserveItsElementsItselfDoesNotWarn(string kind, string reason)
    {
        var (observer, logger) = Observer(false, reason != "direct subscription is off");
        if (reason == "value type")
        {
            var numbers = new ObservableRangeCollection<int>(new[] { 3, 1, 2 });
            using var numberQuery = observer.ObserveReadOnlyList(numbers);
            using var built = kind == "select" ? (IDisposable)numberQuery.ObserveSelect(number => number + 1) : (IDisposable)numberQuery.ObserveOrderBy(number => (IComparable)number);
            numbers.Add(4);
        }
        else
        {
            var element = new WatchedMember("element", 5);
            var source = new ObservableRangeCollection<WatchedMember>(new[] { element, new WatchedMember("other", 1) });
            using var sourceQuery = observer.ObserveReadOnlyList(source);
            using var built = WatchedQuery(kind, sourceQuery, reason == "33 keys" ? 33 : 1);
            element.Rank = 2;
        }
        Assert.AreEqual(0, logger.Warnings.Count, $"the warnings were [{string.Join(" / ", logger.Warnings.Select(warning => warning.Message))}]");
    }

    sealed class ThrowingLogger :
        Microsoft.Extensions.Logging.ILogger
    {
        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull =>
            null;

        public bool IsEnabled(Microsoft.Extensions.Logging.LogLevel logLevel) =>
            true;

        public void Log<TState>(Microsoft.Extensions.Logging.LogLevel logLevel, Microsoft.Extensions.Logging.EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            throw new InvalidOperationException("the logger failed");
    }

    [TestMethod]
    [DataRow("where")]
    [DataRow("select")]
    [DataRow("order by")]
    public void AQueryWhichCannotObserveItsElementsItselfIsBuiltThoughItsLoggerThrows(string kind)
    {
        var observer = new CollectionObserver(ExpressionObserverHelpers.Create(false, new ExpressionObserverOptions { Logger = new ThrowingLogger(), ObservesElementsDirectly = true }));
        var element = new WatchedMember("element", 5);
        var source = new ObservableRangeCollection<WatchedMember>(new[] { element, new WatchedMember("other", 1) });
        using var sourceQuery = observer.ObserveReadOnlyList(source);
        using var query = WatchedQuery(kind, sourceQuery);
        element.Rank = 2;
        var held = kind switch
        {
            "where" => ((IObservableCollectionQuery<WatchedMember>)query).Count == 0,
            "select" => ((IObservableCollectionQuery<int>)query).SequenceEqual(new[] { 3, 2 }),
            _ => ((IObservableCollectionQuery<WatchedMember>)query).Select(member => member.Rank).SequenceEqual(new[] { 1, 2 })
        };
        Assert.IsTrue(held, "the query did not hold what its elements held, its logger having thrown");
    }

    [TestMethod]
    [DataRow("where")]
    [DataRow("select")]
    [DataRow("order by")]
    public void TwoThreadsBuildingTheSameQueryWhichCannotObserveItsElementsItselfWarnOnce(string kind)
    {
        var (observer, logger) = Observer(true, false);
        var element = new ElementChangeClaims.Claimed(5);
        var source = new ObservableRangeCollection<ElementChangeClaims.Claimed>(new[] { element, new ElementChangeClaims.Claimed(1) });
        using var sourceQuery = observer.ObserveReadOnlyList(source);
        IDisposable build() =>
            kind switch
            {
                "where" => (IDisposable)sourceQuery.ObserveWhere(claimed => claimed.Rank > 3),
                "select" => (IDisposable)sourceQuery.ObserveSelect(claimed => claimed.Rank + 1),
                _ => (IDisposable)sourceQuery.ObserveOrderBy(claimed => (IComparable)claimed.Rank)
            };
        element.ArmRank();
        var first = Task.Factory.StartNew(build, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
        Assert.IsTrue(element.ReadingRank.Wait(TimeSpan.FromSeconds(10)), "the first build never read the element, so this row does not try what it is for");
        using var second = build();
        element.ReleasedRank.Set();
        Assert.IsTrue(first.Wait(TimeSpan.FromSeconds(10)), "the first build never finished");
        first.Result.Dispose();
        var warnings = logger.Warnings;
        Assert.AreEqual(1, warnings.Count, $"the warnings were [{string.Join(" / ", warnings.Select(warning => warning.Message))}]");
    }

    public sealed class Made(int rank) :
        IDisposable
    {
        public int Rank =>
            rank;

        public void Dispose()
        {
        }
    }

    public sealed class Fielded(int rank) :
        INotifyPropertyChanged
    {
        public int Field = rank;

        public int Rank =>
            rank;

        public event PropertyChangedEventHandler? PropertyChanged;
    }

    /// <summary>
    /// Each reason a lambda cannot be evaluated by a query observing its elements itself, which no other row reaches, is named by the warning the query writes
    /// </summary>
    [TestMethod]
    [DataRow("where", "disposable made", "cannot be observed by subscribing directly")]
    [DataRow("where", "shared within an operand", "makes values which must be held, or shares a subexpression it does not always evaluate")]
    [DataRow("select", "element itself as a collection", "reads something other than members of its element")]
    [DataRow("where", "field", "reads a value nothing announces a change to through its element")]
    [DataRow("where", "value type", "its elements are of a value type")]
    public void AQueryWhichCannotObserveItsElementsItselfNamesWhy(string kind, string reason, string named)
    {
        var (observer, logger) = Observer(true);
        var gate = new WatchedMember("gate", 1);
        IDisposable? built = null;
        IDisposable? sourceQuery = null;
        try
        {
            switch (reason)
            {
                case "disposable made":
                    var madeSource = observer.ObserveReadOnlyList(new ObservableRangeCollection<WatchedMember>(new[] { new WatchedMember("element", 5) }));
                    sourceQuery = madeSource;
                    built = madeSource.ObserveWhere(member => new Made(member.Rank).Rank > 3);
                    break;
                case "shared within an operand":
                    var sharedSource = observer.ObserveReadOnlyList(new ObservableRangeCollection<WatchedMember>(new[] { new WatchedMember("element", 5) }));
                    sourceQuery = sharedSource;
                    built = sharedSource.ObserveWhere(member => member.Rank > 3 || gate.Rank > 0);
                    break;
                case "element itself as a collection":
                    var collectionSource = observer.ObserveReadOnlyList(new ObservableRangeCollection<ObservableRangeCollection<int>>(new[] { new ObservableRangeCollection<int>(new[] { 1 }) }));
                    sourceQuery = collectionSource;
                    built = collectionSource.ObserveSelect(collection => collection);
                    break;
                case "field":
                    var fieldSource = observer.ObserveReadOnlyList(new ObservableRangeCollection<Fielded>(new[] { new Fielded(5) }));
                    sourceQuery = fieldSource;
                    built = fieldSource.ObserveWhere(fielded => fielded.Rank > fielded.Field);
                    break;
                default:
                    var numberSource = observer.ObserveReadOnlyList(new ObservableRangeCollection<int>(new[] { 3, 1, 2 }));
                    sourceQuery = numberSource;
                    built = numberSource.ObserveWhere(number => number > gate.Rank);
                    break;
            }
        }
        finally
        {
            built?.Dispose();
            sourceQuery?.Dispose();
        }
        var warnings = logger.Warnings;
        Assert.AreEqual(1, warnings.Count, $"the warnings were [{string.Join(" / ", warnings.Select(warning => warning.Message))}]");
        StringAssert.Contains(warnings[0].Message, named, "the warning did not name the reason this row tries");
    }
}
