namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// An element removed from the source by a handler of its own announcement which runs before the query's, so that the query hears the announcement after the element has left
/// </summary>
[TestClass]
public class RemovalWithinAnAnnouncement
{
    sealed class RecordingLogger :
        Microsoft.Extensions.Logging.ILogger
    {
        public ConcurrentQueue<string> Warnings { get; } = new();

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull =>
            null;

        public bool IsEnabled(Microsoft.Extensions.Logging.LogLevel logLevel) =>
            true;

        public void Log<TState>(Microsoft.Extensions.Logging.LogLevel logLevel, Microsoft.Extensions.Logging.EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (logLevel >= Microsoft.Extensions.Logging.LogLevel.Warning)
                Warnings.Enqueue(eventId.Name ?? formatter(state, exception));
        }
    }

    /// <summary>
    /// An element counting the reads of its rank
    /// </summary>
    public sealed class Counted(string label, int rank) :
        INotifyPropertyChanged
    {
        int rank = rank;

        public static int Reads;

        public string Label { get; } = label;

        public int Rank
        {
            get
            {
                Interlocked.Increment(ref Reads);
                return rank;
            }
            set
            {
                rank = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Rank)));
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged;

        public override string ToString() =>
            Label;
    }

    /// <summary>
    /// Characterizes an element a handler of its own announcement removes before the query hears it: observing elements directly, the query takes the announcement for one by another sender, warning once and reading every element it still holds again, where one building an observation of each does neither; either way it holds what LINQ makes of the source
    /// </summary>
    [TestMethod]
    [DataRow("where", false)]
    [DataRow("where", true)]
    [DataRow("select", false)]
    [DataRow("select", true)]
    [DataRow("order by", false)]
    [DataRow("order by", true)]
    public void AnElementRemovedByAHandlerBeforeTheQueryHearsItsAnnouncementIsTakenForAnotherSenderOnlyObservingElementsDirectly(string kind, bool observesElementsDirectly)
    {
        var logger = new RecordingLogger();
        var observer = new CollectionObserver(ExpressionObserverHelpers.Create(new ExpressionObserverOptions { Logger = logger, ObservesElementsDirectly = observesElementsDirectly }));
        var leaving = new Counted("leaving", 5);
        var others = Enumerable.Range(0, 8).Select(i => new Counted($"o{i}", i)).ToList();
        var source = new ObservableRangeCollection<Counted>([leaving, .. others]);
        leaving.PropertyChanged += (_, _) => source.Remove(leaving);
        using var sourceQuery = observer.ObserveReadOnlyList(source);
        IDisposable query;
        Func<string> held;
        Func<string> expected;
        switch (kind)
        {
            case "where":
                var filtered = sourceQuery.ObserveWhere(element => element.Rank > 3);
                query = filtered;
                held = () => string.Join(",", filtered.Select(element => element.Label));
                expected = () => string.Join(",", source.Where(element => element.Rank > 3).Select(element => element.Label));
                break;
            case "select":
                var projected = sourceQuery.ObserveSelect(element => element.Rank + 1);
                query = projected;
                held = () => string.Join(",", projected);
                expected = () => string.Join(",", source.Select(element => element.Rank + 1));
                break;
            default:
                var ordered = sourceQuery.ObserveOrderBy(element => element.Rank);
                query = ordered;
                held = () => string.Join(",", ordered.Select(element => element.Label));
                expected = () => string.Join(",", source.OrderBy(element => element.Rank).Select(element => element.Label));
                break;
        }
        using (query)
        {
            Counted.Reads = 0;
            leaving.Rank = 9;
            var reads = Counted.Reads;
            var warnings = string.Join(" / ", logger.Warnings);
            var holds = held();
            Console.WriteLine($"{kind}, {(observesElementsDirectly ? "observing elements directly" : "by an observation of each")}: warnings [{warnings}], ranks read after the change {reads}, holds {holds}");
            Assert.AreEqual(expected(), holds, "the query does not hold what LINQ makes of the source once an element left within its own announcement");
            Assert.AreEqual(observesElementsDirectly ? "Epiforge_Extensions_Expressions_ElementChangeAnnouncedByAnotherSender" : string.Empty, warnings, "the query did not warn as characterized of an element which left within its own announcement");
            Assert.AreEqual(observesElementsDirectly ? others.Count : 0, reads, "the query did not read the elements it still holds again as characterized for an element which left within its own announcement");
        }
    }
}