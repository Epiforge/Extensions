namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// An element held as faulted because its evaluation never settled, whose changes waited while it was evaluated, is evaluated for those changes when they are taken, and its fault ends there if that evaluation settles
/// </summary>
/// <remarks>
/// The limit bounds a line of descent, and not a unit; a change that waited is taken for every unit that heeds it when it is taken, whether or not the unit was evaluated while it waited
/// </remarks>
[TestClass]
public class FaultEndsAtAChangeThatWaited
{
    sealed class RecordingLogger :
        Microsoft.Extensions.Logging.ILogger
    {
        readonly ConcurrentQueue<string> neverSettled = new();

        public int NeverSettled =>
            neverSettled.Count;

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull =>
            null;

        public bool IsEnabled(Microsoft.Extensions.Logging.LogLevel logLevel) =>
            true;

        public void Log<TState>(Microsoft.Extensions.Logging.LogLevel logLevel, Microsoft.Extensions.Logging.EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (eventId.Name == "Epiforge_Extensions_Expressions_EvaluationNeverSettled")
                neverSettled.Enqueue(formatter(state, exception));
        }
    }

    static bool NamesNeverSettling(Exception? fault)
    {
        for (var current = fault; current is not null; current = current.InnerException)
            if (current.Message.Contains("never settled", StringComparison.Ordinal))
                return true;
        return false;
    }

    [TestMethod]
    [DataRow("where")]
    [DataRow("select")]
    public void AnElementHeldAsNeverSettledIsEvaluatedForItsChangesThatWaitedAndItsFaultEnds(string kind)
    {
        var shared = new ElementChangeClaims.Claimed(0);
        var byLabel = new Dictionary<string, SharedChangeRuns.EchoingPartnered>();
        foreach (var label in new[] { "a", "b", "y", "c" })
            byLabel[label] = new SharedChangeRuns.EchoingPartnered(5);
        var y = byLabel["y"];
        var source = new ObservableRangeCollection<SharedChangeRuns.EchoingPartnered>([byLabel["a"], byLabel["b"], y, byLabel["c"]]);
        var logger = new RecordingLogger();
        using var sourceQuery = new CollectionObserver(ExpressionObserverHelpers.Create(true, new ExpressionObserverOptions { Logger = logger, ObservesElementsDirectly = true })).ObserveReadOnlyList(source);
        var heldNeverSettled = false;
        void firstsLeaving()
        {
            y.Echo(12);
            y.Other = 1;
        }
        void secondsLeaving() =>
            y.Rank = 10;
        if (kind == "select")
        {
            using var projection = sourceQuery.ObserveSelect(element => element.Rank + element.Other - shared.Rank);
            ElementObservation.AssertObserves(projection, true);
            var steps = 0;
            projection.CollectionChanged += (_, e) =>
            {
                if (e.Action == NotifyCollectionChangedAction.Replace && e.NewStartingIndex == 0 && steps == 0)
                {
                    steps = 1;
                    firstsLeaving();
                }
                else if (e.Action == NotifyCollectionChangedAction.Replace && e.NewStartingIndex == 1 && steps == 1)
                {
                    steps = 2;
                    secondsLeaving();
                }
            };
            ((INotifyPropertyChanged)projection).PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(projection.OperationFault) && NamesNeverSettling(projection.OperationFault))
                    heldNeverSettled = true;
            };
            shared.Rank = 6;
            Assert.AreEqual(2, steps, "the handlers did not run");
            Assert.IsNull(projection.OperationFault, $"the projection rests with a fault: {projection.OperationFault}");
            Assert.AreEqual("-1,-1,5,-1", string.Join(",", projection), "the projection does not hold what its elements give");
        }
        else
        {
            using var filter = sourceQuery.ObserveWhere(element => element.Rank + element.Other > shared.Rank);
            ElementObservation.AssertObserves(filter, true);
            filter.CollectionChanged += (_, e) =>
            {
                if (e.OldItems is { } oldItems)
                    foreach (SharedChangeRuns.EchoingPartnered element in oldItems)
                        if (ReferenceEquals(element, byLabel["a"]))
                            firstsLeaving();
                        else if (ReferenceEquals(element, byLabel["b"]))
                            secondsLeaving();
            };
            ((INotifyPropertyChanged)filter).PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(filter.OperationFault) && NamesNeverSettling(filter.OperationFault))
                    heldNeverSettled = true;
            };
            shared.Rank = 6;
            Assert.IsNull(filter.OperationFault, $"the filter rests with a fault: {filter.OperationFault}");
            Assert.IsTrue(filter.SequenceEqual([y]), "the filter does not hold the element whose fault should have ended");
        }
        Assert.IsTrue(heldNeverSettled, "the element was never held as faulted, so the row does not try the path it is for");
        Assert.AreEqual(1, logger.NeverSettled, "the element's evaluation that never settled was not warned of exactly once");
    }
}
