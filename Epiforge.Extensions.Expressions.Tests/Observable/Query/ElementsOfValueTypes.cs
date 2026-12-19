namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// A filter or a projection told to observe its elements itself does so for elements of a value type which announces nothing, each occurrence being a unit of its own, evaluated from its own copy and keeping its own reads of what nothing announces, with none of the element's own equality run
/// </summary>
[TestClass]
public class ElementsOfValueTypes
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
                Warnings.Enqueue(formatter(state, exception));
        }
    }

    /// <summary>
    /// How often the copies of a value which share the tally were read, compared and hashed
    /// </summary>
    public sealed class Tally
    {
        public int Comparisons { get; set; }

        public int Hashes { get; set; }

        public int Reads { get; set; }
    }

    /// <summary>
    /// A value equal to any other with its label, whatever the rest of it holds, which tallies what is asked of it
    /// </summary>
    public readonly struct Slot(string label, int number, OracleTarget node, Tally tally) :
        IEquatable<Slot>
    {
        public string Label { get; } = label;

        public OracleTarget Node { get; } = node;

        public int Number
        {
            get
            {
                ++tally.Reads;
                return number;
            }
        }

        public bool Equals(Slot other)
        {
            ++tally.Comparisons;
            return Label == other.Label;
        }

        public override bool Equals(object? obj) =>
            obj is Slot other && Equals(other);

        public override int GetHashCode()
        {
            ++tally.Hashes;
            return Label.GetHashCode();
        }
    }

    /// <summary>
    /// A value which is a collection announcing the changes of the one it wraps
    /// </summary>
    public readonly struct Wrapping(ObservableRangeCollection<int> inner) :
        INotifyCollectionChanged
    {
        public int Count =>
            inner.Count;

        public event NotifyCollectionChangedEventHandler? CollectionChanged
        {
            add => inner.CollectionChanged += value;
            remove => inner.CollectionChanged -= value;
        }
    }

    /// <summary>
    /// What a lambda captures whose value nothing announces
    /// </summary>
    sealed class Holder
    {
        public int Threshold;
    }

    static (CollectionObserver Observer, RecordingLogger Logger) Observer()
    {
        var logger = new RecordingLogger();
        return (new CollectionObserver(ExpressionObserverHelpers.Create(new ExpressionObserverOptions { Logger = logger, ObservesElementsDirectly = true })), logger);
    }

    static string Joined(IEnumerable items) =>
        string.Join(", ", items.Cast<object?>());

    /// <summary>
    /// Takes a query's announcements as a consumer keeping a copy of it does
    /// </summary>
    static List<T> Mirror<T>(IObservableCollectionQuery<T> query)
    {
        var mirror = query.ToList();
        query.CollectionChanged += (_, e) =>
        {
            if (e.Action == NotifyCollectionChangedAction.Reset)
            {
                mirror.Clear();
                mirror.AddRange(query);
                return;
            }
            if (e.OldItems is { } oldItems)
                mirror.RemoveRange(e.OldStartingIndex, oldItems.Count);
            if (e.NewItems is { } newItems)
                mirror.InsertRange(e.NewStartingIndex, newItems.Cast<T>());
        };
        return mirror;
    }

    static void AssertFollows<TElement, TResult>(string kind, Func<int, TElement> make, Expression<Func<TElement, TResult>> selector, Expression<Func<TElement, bool>> predicate)
    {
        var (observer, logger) = Observer();
        var source = new ObservableRangeCollection<TElement>(new[] { 3, 5, 3 }.Select(make));
        using var sourceQuery = observer.ObserveReadOnlyList(source);
        if (kind == "select")
            Play(sourceQuery.ObserveSelect(selector), elements => elements.Select(selector.Compile()));
        else
            Play(sourceQuery.ObserveWhere(predicate), elements => elements.Where(predicate.Compile()));
        Assert.AreEqual("", Joined(logger.Warnings), "the query warned");

        void Play<T>(IObservableCollectionQuery<T> query, Func<IEnumerable<TElement>, IEnumerable<T>> expected)
        {
            using (query)
            {
                ElementObservation.AssertObserves(query, true);
                var mirror = Mirror(query);
                Check("being built");
                source.Add(make(8));
                Check("an addition");
                source.Insert(0, make(3));
                Check("an insertion of an equal value");
                source.Move(0, 3);
                Check("a move");
                source[1] = make(9);
                Check("a replacement");
                source[1] = make(9);
                Check("a replacement by an equal value");
                source.RemoveAt(2);
                Check("a removal");
                source.AddRange([make(3), make(1), make(3)]);
                Check("an addition of several");
                source.Reset([make(1), make(7), make(7)]);
                Check("a reset");
                source.Clear();
                Check("being emptied");

                void Check(string after)
                {
                    Assert.AreEqual(Joined(expected(source)), Joined(query), $"the query does not hold what its source does after {after}");
                    Assert.AreEqual(Joined(query), Joined(mirror), $"the query's announcements do not come to what it holds after {after}");
                    Assert.IsNull(query.OperationFault, $"the query is faulted after {after}");
                }
            }
        }
    }

    /// <summary>
    /// A query of numbers, of dates and of numbers which may be absent holds and announces what LINQ makes of its source
    /// </summary>
    [TestMethod]
    [DataRow("select", "long")]
    [DataRow("where", "long")]
    [DataRow("select", "DateTimeOffset")]
    [DataRow("where", "DateTimeOffset")]
    [DataRow("select", "long?")]
    [DataRow("where", "long?")]
    public void AQueryOfValuesFollowsItsSource(string kind, string type)
    {
        switch (type)
        {
            case "long":
                AssertFollows(kind, number => (long)number, number => number * 2, number => number > 3);
                break;
            case "DateTimeOffset":
                AssertFollows(kind, number => new DateTimeOffset(2026, 1, number, 0, 0, 0, TimeSpan.Zero), date => date.Day, date => date.Day > 3);
                break;
            default:
                AssertFollows(kind, number => number == 3 ? null : (long?)number, number => number ?? -1, number => number == null || number > 5);
                break;
        }
    }

    /// <summary>
    /// A sum and an average of values, which are built over a projection of each value to itself, follow their source and warn of nothing
    /// </summary>
    [TestMethod]
    public void ASumAndAnAverageOfValuesObserveThemDirectly()
    {
        var (observer, logger) = Observer();
        var source = new ObservableRangeCollection<long>(new long[] { 3, 5, 3 });
        using var sourceQuery = observer.ObserveReadOnlyList(source);
        using var values = sourceQuery.ObserveSelect(value => value);
        ElementObservation.AssertObserves(values, true);
        using var sum = sourceQuery.ObserveSum();
        using var average = sourceQuery.ObserveAverage();
        void Check()
        {
            Assert.AreEqual(source.Sum(), sum.Evaluation.Result);
            Assert.AreEqual((long)source.Average(), average.Evaluation.Result);
            Assert.AreEqual(Joined(source), Joined(values));
        }
        Check();
        source.Add(9);
        Check();
        source[0] = 4;
        Check();
        source.RemoveAt(2);
        Check();
        source.Reset([1, 1]);
        Check();
        Assert.AreEqual("", Joined(logger.Warnings), "a query warned");
    }

    /// <summary>
    /// A query which follows a reference each value holds hears what it leads to for as long as an occurrence leads to it and no longer
    /// </summary>
    [TestMethod]
    [DataRow("select")]
    [DataRow("where")]
    public void AQueryFollowsWhatItsValuesReferTo(string kind)
    {
        var (observer, logger) = Observer();
        var tally = new Tally();
        var first = new OracleTarget("first", 5);
        var second = new OracleTarget("second", 1);
        var source = new ObservableRangeCollection<Slot>(new[] { new Slot("a", 0, first, tally), new Slot("b", 0, second, tally), new Slot("a", 0, first, tally) });
        using var sourceQuery = observer.ObserveReadOnlyList(source);
        using var select = kind == "select" ? sourceQuery.ObserveSelect(slot => slot.Node.Rank) : null;
        using var where = kind == "where" ? sourceQuery.ObserveWhere(slot => slot.Node.Rank > 3) : null;
        void Check() =>
            Assert.AreEqual(Joined(source.Select(slot => slot.Node.Rank).Where(rank => select is not null || rank > 3)), Joined(select ?? where!.Select(slot => slot.Node.Rank)));
        ElementObservation.AssertObserves((object?)select ?? where!, true);
        Check();
        first.Rank = 2;
        Check();
        second.Rank = 8;
        first.Rank = 9;
        Check();
        source[0] = new Slot("a", 0, first, tally);
        Check();
        first.Rank = 7;
        Check();
        source[0] = new Slot("a", 0, second, tally);
        Check();
        second.Rank = 4;
        first.Rank = 1;
        Check();
        Assert.AreNotEqual(0, first.Handlers, "the query does not hear what the last occurrence refers to");
        source.RemoveAt(2);
        Assert.AreEqual(0, first.Handlers, "the query still hears what no occurrence refers to");
        second.Rank = 6;
        Check();
        source.Reset([new Slot("c", 0, first, tally)]);
        Assert.AreEqual(0, second.Handlers, "the query still hears what the reset took away");
        first.Rank = 5;
        Check();
        select?.Dispose();
        where?.Dispose();
        Assert.AreEqual(0, first.Handlers + second.Handlers, "the query still hears what its values refer to once disposed of");
        Assert.AreEqual("", Joined(logger.Warnings), "the query warned");
    }

    /// <summary>
    /// Each occurrence of a value reads what nothing announces as it arrives and keeps what it read, so that one arriving after it moved reads it as it then is, beside an equal one keeping what it was
    /// </summary>
    [TestMethod]
    public void EachOccurrenceOfAValueKeepsItsOwnReadOfWhatNothingAnnounces()
    {
        var (observer, logger) = Observer();
        var holder = new Holder { Threshold = 10 };
        var source = new ObservableRangeCollection<int>(new[] { 15, 3 });
        using var sourceQuery = observer.ObserveReadOnlyList(source);
        using var select = sourceQuery.ObserveSelect(number => number + holder.Threshold);
        using var where = sourceQuery.ObserveWhere(number => number > holder.Threshold);
        ElementObservation.AssertObserves(select, true);
        ElementObservation.AssertObserves(where, true);
        holder.Threshold = 20;
        source.AddRange([15, 30]);
        Assert.AreEqual("25, 13, 35, 50", Joined(select));
        Assert.AreEqual("15, 30", Joined(where));
        source.RemoveAt(0);
        Assert.AreEqual("13, 35, 50", Joined(select));
        Assert.AreEqual("30", Joined(where));
        holder.Threshold = 1;
        source[0] = 3;
        Assert.AreEqual("4, 35, 50", Joined(select));
        Assert.AreEqual("3, 30", Joined(where));
        Assert.AreEqual("", Joined(logger.Warnings), "a query warned");
    }

    /// <summary>
    /// Every occurrence of a value is evaluated once as it arrives, and once for each change of what the lambda reads which announces and is nothing of the element's, which the values share, whatever their equality
    /// </summary>
    [TestMethod]
    [DataRow("select")]
    [DataRow("where")]
    public void EachOccurrenceOfAValueIsEvaluatedOnce(string kind)
    {
        var (observer, logger) = Observer();
        var gate = new OracleTarget("gate", 4);
        var tally = new Tally();
        var source = new ObservableRangeCollection<Slot>(new[] { new Slot("a", 3, gate, tally), new Slot("a", 3, gate, tally), new Slot("b", 5, gate, tally) });
        using var sourceQuery = observer.ObserveReadOnlyList(source);
        using (kind == "select" ? (IDisposable)sourceQuery.ObserveSelect(slot => slot.Number) : sourceQuery.ObserveWhere(slot => slot.Number > 3))
            Assert.AreEqual(3, tally.Reads, "the build did not evaluate each occurrence once");
        using var select = kind == "select" ? sourceQuery.ObserveSelect(slot => slot.Number - gate.Rank) : null;
        using var where = kind == "where" ? sourceQuery.ObserveWhere(slot => slot.Number > gate.Rank) : null;
        ElementObservation.AssertObserves((object?)select ?? where!, true);
        tally.Reads = 3;
        gate.Rank = 2;
        Assert.AreEqual(6, tally.Reads, "the change of what is shared did not evaluate each occurrence once");
        source.Add(new Slot("a", 1, gate, tally));
        Assert.AreEqual(7, tally.Reads, "the arrival did not evaluate the one occurrence");
        source.Move(0, 2);
        source.RemoveAt(0);
        Assert.AreEqual(7, tally.Reads, "a move or a removal evaluated an occurrence");
        gate.Rank = 0;
        Assert.AreEqual(10, tally.Reads, "the change after a removal did not evaluate each occurrence left once");
        Assert.AreEqual(3, select?.Count ?? where!.Count);
        Assert.AreEqual("", Joined(logger.Warnings), "the query warned");
    }

    /// <summary>
    /// A value replaced by an equal one is evaluated from the copy which arrived: a projection whose result is equal announces nothing, and a filter passes the replacement on, so that what it publishes is what its source holds
    /// </summary>
    [TestMethod]
    public void AReplacementByAnEqualValueIsEvaluatedFromTheCopyWhichArrived()
    {
        var (observer, _) = Observer();
        var node = new OracleTarget("node", 9);
        var tally = new Tally();
        var source = new ObservableRangeCollection<Slot>(new[] { new Slot("a", 5, node, tally), new Slot("b", 5, node, tally) });
        using var sourceQuery = observer.ObserveReadOnlyList(source);
        using var select = sourceQuery.ObserveSelect(slot => slot.Number + slot.Node.Rank);
        using var where = sourceQuery.ObserveWhere(slot => slot.Number < slot.Node.Rank);
        ElementObservation.AssertObserves(select, true);
        ElementObservation.AssertObserves(where, true);
        var announced = new List<string>();
        select.CollectionChanged += (_, e) => announced.Add($"select {e.Action}");
        where.CollectionChanged += (_, e) => announced.Add($"where {e.Action}");
        var reads = tally.Reads;
        source[1] = new Slot("b", 5, node, tally);
        Assert.AreEqual("where Replace", Joined(announced));
        Assert.AreEqual(reads + 2, tally.Reads, "the arriving copy was not evaluated once by each query");
        source[1] = new Slot("b", 6, node, tally);
        Assert.AreEqual("14, 15", Joined(select));
        Assert.AreEqual("5, 6", Joined(where.Select(slot => slot.Number)));
    }

    /// <summary>
    /// A projection of values which are replaced by others with equal results holds the same on either path, and announces only the results which differ where it observes its elements itself, where the ordinary path announces the whole replacement, as both do for elements of a class
    /// </summary>
    [TestMethod]
    [DataRow(false, "Replace 1: 5, 6 > 5, 7; Replace 0: 4 > 4")]
    [DataRow(true, "Replace 2: 6 > 7")]
    public void OnlyTheOrdinaryPathAnnouncesEqualResults(bool observesElementsDirectly, string expected)
    {
        var source = new ObservableRangeCollection<long>(new long[] { 3, 4, 5 });
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        using var query = sourceQuery.ObserveSelect(number => number + 1);
        ElementObservation.AssertObserves(query, observesElementsDirectly);
        var announced = new List<string>();
        query.CollectionChanged += (_, e) => announced.Add($"{e.Action} {e.NewStartingIndex}: {string.Join(", ", e.OldItems!.Cast<long>())} > {string.Join(", ", e.NewItems!.Cast<long>())}");
        source.ReplaceRange(1, 2, new long[] { 4, 6 });
        Assert.AreEqual("4, 5, 7", string.Join(", ", query));
        source[0] = 3;
        Assert.AreEqual("4, 5, 7", string.Join(", ", query));
        Assert.AreEqual(expected, string.Join("; ", announced));
    }

    /// <summary>
    /// Values which are equal while holding what a lambda tells apart are each evaluated from their own copy, as LINQ does, and none of their own equality or hashing runs through arrivals, departures, replacements, moves, resets, changes of what they refer to and disposal
    /// </summary>
    [TestMethod]
    public void NoneOfAValuesOwnEqualityRuns()
    {
        var (observer, _) = Observer();
        var node = new OracleTarget("node", 1);
        var other = new OracleTarget("other", 1);
        var tally = new Tally();
        Slot Make(string label, int number) =>
            new(label, number, node, tally);
        var source = new ObservableRangeCollection<Slot>(new[] { Make("a", 9), Make("a", 1), Make("b", 4) });
        using (var sourceQuery = observer.ObserveReadOnlyList(source))
        using (var select = sourceQuery.ObserveSelect(slot => slot.Number * slot.Node.Rank + other.Rank))
        using (var where = sourceQuery.ObserveWhere(slot => slot.Number * slot.Node.Rank > other.Rank + 2))
        {
            ElementObservation.AssertObserves(select, true);
            ElementObservation.AssertObserves(where, true);
            void Check()
            {
                Assert.AreEqual(Joined(source.Select(slot => slot.Number * slot.Node.Rank + other.Rank)), Joined(select));
                Assert.AreEqual(Joined(source.Where(slot => slot.Number * slot.Node.Rank > other.Rank + 2).Select(slot => slot.Number)), Joined(where.Select(slot => slot.Number)));
            }
            Check();
            source.Insert(1, Make("a", 7));
            Check();
            source[0] = Make("a", 2);
            Check();
            source.Move(0, 2);
            Check();
            node.Rank = 3;
            Check();
            other.Rank = 0;
            Check();
            source.RemoveAt(1);
            Check();
            source.Reset([Make("a", 1), Make("a", 5)]);
            Check();
        }
        Assert.AreEqual((0, 0), (tally.Comparisons, tally.Hashes), "a value was compared or hashed");
    }

    /// <summary>
    /// A value which is itself a collection the lambda watches is followed as its contents change
    /// </summary>
    [TestMethod]
    [DataRow("select")]
    [DataRow("where")]
    public void AValueWhichIsACollectionIsFollowed(string kind)
    {
        var (observer, logger) = Observer();
        var first = new ObservableRangeCollection<int>(new[] { 1 });
        var second = new ObservableRangeCollection<int>(new[] { 1, 2, 3 });
        var source = new ObservableRangeCollection<Wrapping>(new[] { new Wrapping(first), new Wrapping(second), new Wrapping(first) });
        using var sourceQuery = observer.ObserveReadOnlyList(source);
        using var select = kind == "select" ? sourceQuery.ObserveSelect(wrapping => wrapping.Count) : null;
        using var where = kind == "where" ? sourceQuery.ObserveWhere(wrapping => wrapping.Count > 2) : null;
        ElementObservation.AssertObserves((object?)select ?? where!, true);
        void Check() =>
            Assert.AreEqual(Joined(source.Select(wrapping => wrapping.Count).Where(count => select is not null || count > 2)), Joined(select ?? where!.Select(wrapping => wrapping.Count)));
        Check();
        first.AddRange([2, 3]);
        Check();
        second.RemoveAt(0);
        Check();
        source.RemoveAt(0);
        first.RemoveAt(0);
        Check();
        Assert.AreEqual("", Joined(logger.Warnings), "the query warned");
    }

    /// <summary>
    /// A handler of one query over a list of values, told of a change of the list, changes the list once more, which a list listened to by nothing but the library allows, so that a second query hears of the second change before the first: both show what the list holds, with nothing reported
    /// </summary>
    [TestMethod]
    [DataRow("select", "add")]
    [DataRow("select", "remove")]
    [DataRow("select", "replace")]
    [DataRow("where", "add")]
    [DataRow("where", "remove")]
    [DataRow("where", "replace")]
    public void QueriesOverAListOfValuesChangedWithinItsAnnouncementShowWhatItHolds(string kind, string change)
    {
        var (observer, _) = Observer();
        var reported = new ConcurrentQueue<Exception>();
        observer.UnhandledException += (_, e) =>
        {
            reported.Enqueue(e.Exception);
            e.Handled = true;
        };
        var list = new ObservableCollection<int>([1, 2, 3]);
        using var sourceQuery = observer.ObserveReadOnlyList(list);
        using var first = kind == "select" ? sourceQuery.ObserveSelect(number => number + 1) : sourceQuery.ObserveWhere(number => number != 2);
        using var second = kind == "select" ? sourceQuery.ObserveSelect(number => number + 2) : sourceQuery.ObserveWhere(number => 2 != number);
        var changed = false;
        first.CollectionChanged += (_, _) =>
        {
            if (changed)
                return;
            changed = true;
            if (change == "add")
                list.Add(5);
            else if (change == "remove")
                list.RemoveAt(0);
            else
                list[0] = 6;
        };
        list.Insert(0, 4);
        Assert.IsTrue(changed, "the handler did not change the list");
        Assert.AreEqual("", Joined(reported.Select(exception => exception.GetBaseException().Message)), "something was reported");
        Assert.AreEqual(Joined(kind == "select" ? list.Select(number => number + 1) : list.Where(number => number != 2)), Joined(first), "the first query does not show what the list holds");
        Assert.AreEqual(Joined(kind == "select" ? list.Select(number => number + 2) : list.Where(number => number != 2)), Joined(second), "the second query does not show what the list holds");
    }
}
