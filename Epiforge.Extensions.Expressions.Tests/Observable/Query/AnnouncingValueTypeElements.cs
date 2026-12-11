namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// A filter of elements of a value type which announces the changes of what it wraps follows them whether the query is told to observe its elements itself or not, since a query observing its elements itself listens to none of a value type and so falls back to an observation of each, saying why
/// </summary>
[TestClass]
public class AnnouncingValueTypeElements
{
    /// <summary>
    /// An element of a value type announcing the changes of the element it wraps, so that every copy of it announces as one
    /// </summary>
    public readonly struct Wrapping(QueryConstructionPastThrows.Fragile inner) :
        INotifyPropertyChanged
    {
        public QueryConstructionPastThrows.Fragile Inner { get; } = inner;

        public int Rank =>
            Inner.Rank;

        public event PropertyChangedEventHandler? PropertyChanged
        {
            add => Inner.PropertyChanged += value;
            remove => Inner.PropertyChanged -= value;
        }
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

    /// <summary>
    /// A filter of elements of a value type which announces the changes of what it wraps takes an element in and out as its changes move it, as LINQ makes of the source
    /// </summary>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AFilterOfAnnouncingElementsOfAValueTypeFollowsThem(bool observesElementsDirectly)
    {
        var first = new QueryConstructionPastThrows.Fragile(5);
        var second = new QueryConstructionPastThrows.Fragile(1);
        var source = new ObservableRangeCollection<Wrapping>(new[] { new Wrapping(first), new Wrapping(second) });
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        using var query = sourceQuery.ObserveWhere(wrapping => wrapping.Rank > 3);
        List<int> Held() =>
            [.. query.Select(wrapping => wrapping.Rank)];
        List<int> Expected() =>
            [.. source.Where(wrapping => wrapping.Rank > 3).Select(wrapping => wrapping.Rank)];
        CollectionAssert.AreEqual(Expected(), Held(), "the filter does not hold what its source does as it is built");
        second.Rank = 9;
        CollectionAssert.AreEqual(Expected(), Held(), "the filter did not take in an element whose change moved it in");
        first.Rank = 0;
        CollectionAssert.AreEqual(Expected(), Held(), "the filter did not take out an element whose change moved it out");
    }

    /// <summary>
    /// A filter told to observe its elements itself whose elements are of a value type which announces its changes builds an observation of each instead, and warns once that it does, naming itself
    /// </summary>
    [TestMethod]
    public void AFilterOfAnnouncingElementsOfAValueTypeToldToObserveThemItselfWarnsOnce()
    {
        var logger = new RecordingLogger();
        var observer = new CollectionObserver(ExpressionObserverHelpers.Create(new ExpressionObserverOptions { Logger = logger, ObservesElementsDirectly = true }));
        var first = new QueryConstructionPastThrows.Fragile(5);
        var source = new ObservableRangeCollection<Wrapping>(new[] { new Wrapping(first), new Wrapping(new QueryConstructionPastThrows.Fragile(1)) });
        using var sourceQuery = observer.ObserveReadOnlyList(source);
        using var built = sourceQuery.ObserveWhere(wrapping => wrapping.Rank > 3);
        using var builtAgain = sourceQuery.ObserveWhere(wrapping => wrapping.Rank > 3);
        ElementObservation.AssertObserves(built, false);
        first.Rank = 2;
        var warnings = logger.Warnings;
        Assert.AreEqual(1, warnings.Count, $"the warnings were [{string.Join(" / ", warnings.Select(warning => warning.Message))}]");
        Assert.AreEqual("Epiforge_Extensions_Expressions_QueryNotObservingElementsDirectly", warnings[0].EventId.Name);
        StringAssert.Contains(warnings[0].Message, "Rank > 3", "the warning did not name the query");
    }
}
