namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// An element which leaves a query while a change it announced is still on its way to that query costs the query no evaluation of the elements it keeps, as does a change announced by an object which is not one of the elements, which the query ignores
/// </summary>
[TestClass]
public class DeparturesWithinAnAnnouncement
{
    static readonly TimeSpan patience = TimeSpan.FromSeconds(30);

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
    /// An element which counts the reads of its rank, and which can announce a change with another object as the sender
    /// </summary>
    public sealed class Counted(string label, int rank) :
        INotifyPropertyChanged
    {
        int rank = rank;
        int reads;

        public string Label { get; } = label;

        public int Rank
        {
            get
            {
                Interlocked.Increment(ref reads);
                return rank;
            }
            set
            {
                rank = value;
                Announce(this);
            }
        }

        public int TakeReads() =>
            Interlocked.Exchange(ref reads, 0);

        public int Handlers =>
            PropertyChanged?.GetInvocationList().Length ?? 0;

        public event PropertyChangedEventHandler? PropertyChanged;

        public void Announce(object? sender) =>
            PropertyChanged?.Invoke(sender, new PropertyChangedEventArgs(nameof(Rank)));

        /// <summary>
        /// Changes the rank, announcing it with another object as the sender
        /// </summary>
        public void ChangeAs(object? sender, int newRank)
        {
            rank = newRank;
            Announce(sender);
        }

        public override string ToString() =>
            Label;
    }

    sealed class Scene :
        IDisposable
    {
        public Scene(string kind, bool observesElementsDirectly, int occurrences = 1, Action<Scene>? beforeTheQuery = null, string over = "a filter", int otherCount = 20)
        {
            this.kind = kind;
            this.over = over;
            Others = [.. Enumerable.Range(0, otherCount).Select(i => new Counted($"o{i}", 100 + 2 * i))];
            observer = new CollectionObserver(ExpressionObserverHelpers.Create(new ExpressionObserverOptions { Logger = logger, ObservesElementsDirectly = observesElementsDirectly }));
            Source = new(Enumerable.Repeat(Leaving, occurrences).Concat(Others));
            sourceQuery = observer.ObserveReadOnlyList(Source);
            IObservableCollectionQuery<Counted> stand(IObservableCollectionQuery<Counted> query)
            {
                under.Add(query);
                return query;
            }
            IObservableCollectionQuery<Counted> group(IObservableCollectionQuery<Counted> query)
            {
                var groups = query.ObserveGroupBy(element => element.Rank % 2);
                under.Add(groups);
                return groups.Single(group => group.Key == 0);
            }
            Under = over switch
            {
                "a group" => group(sourceQuery),
                "a group of a filter" => group(stand(sourceQuery.ObserveWhere(element => element.Rank < 1000000))),
                "a slice of a filter" => stand(stand(sourceQuery.ObserveWhere(element => element.Rank % 2 == 0)).ObserveTake(otherCount + occurrences)),
                "an ordering of a filter" => stand(stand(sourceQuery.ObserveWhere(element => element.Rank % 2 == 0)).ObserveOrderBy(element => element.Rank)),
                "the source itself" => sourceQuery,
                _ => stand(sourceQuery.ObserveWhere(element => element.Rank % 2 == 0))
            };
            beforeTheQuery?.Invoke(this);
            switch (kind)
            {
                case "order by":
                    var ordered = Under.ObserveOrderBy(element => element.Rank);
                    query = ordered;
                    held = () => string.Join(",", ordered);
                    break;
                case "order by two keys":
                    var orderedTwice = Under.ObserveOrderBy((element => element.Rank / 2, false), (element => element.Rank, true));
                    query = orderedTwice;
                    held = () => string.Join(",", orderedTwice);
                    break;
                case "select":
                    var projected = Under.ObserveSelect(element => element.Rank + 1);
                    query = projected;
                    held = () => string.Join(",", projected);
                    break;
                case "where":
                    var filtered = Under.ObserveWhere(element => element.Rank >= 0);
                    query = filtered;
                    held = () => string.Join(",", filtered);
                    break;
                default:
                    var sum = Under.ObserveSum(element => element.Rank);
                    query = sum;
                    held = () => $"{sum.Evaluation.Result}";
                    break;
            }
            AssertHeld("as built");
            TakeReadsOfOthers();
        }

        readonly Func<string> held;
        readonly string kind;
        readonly RecordingLogger logger = new();
        readonly CollectionObserver observer;
        readonly string over;
        readonly IDisposable query;
        readonly IObservableCollectionQuery<Counted> sourceQuery;
        readonly List<IDisposable> under = [];

        public Counted Leaving { get; } = new("leaving", 10);

        public Counted[] Others { get; }

        public ObservableRangeCollection<Counted> Source { get; }

        public IObservableCollectionQuery<Counted> Under { get; }

        public IEnumerable<string> Warnings =>
            logger.Warnings;

        public void AssertHeld(string when)
        {
            var kept = Source.Where(element => element.Rank % 2 == 0).ToList();
            var expected = kind switch
            {
                "order by" or "order by two keys" => string.Join(",", kept.OrderBy(element => element.Rank)),
                "select" => string.Join(",", kept.Select(element => element.Rank + 1)),
                "where" => string.Join(",", kept),
                _ => $"{kept.Sum(element => element.Rank)}"
            };
            var actual = held();
            if (over != "a filter" && kind is "select" or "where")
            {
                expected = string.Join(",", expected.Split(',').OrderBy(part => part, StringComparer.Ordinal));
                actual = string.Join(",", actual.Split(',').OrderBy(part => part, StringComparer.Ordinal));
            }
            Assert.AreEqual(expected, actual, $"{when}, the query does not hold what LINQ makes of the source");
        }

        public void AssertNoOtherWasRead(string when)
        {
            Assert.AreEqual(string.Empty, string.Join(" / ", Warnings), $"{when}, the query warned");
            Assert.AreEqual(0, TakeReadsOfOthers(), $"{when}, elements which did not change were read");
            AssertHeld(when);
            TakeReadsOfOthers();
        }

        public void Dispose()
        {
            query.Dispose();
            for (var i = under.Count - 1; i >= 0; --i)
                under[i].Dispose();
            sourceQuery.Dispose();
        }

        public int TakeReadsOfOthers() =>
            Others.Sum(other => other.TakeReads());
    }

    [TestMethod]
    [DataRow("order by", false)]
    [DataRow("order by", true)]
    [DataRow("select", false)]
    [DataRow("select", true)]
    [DataRow("where", false)]
    [DataRow("where", true)]
    [DataRow("sum", false)]
    [DataRow("sum", true)]
    [DataRow("order by two keys", false)]
    [DataRow("order by two keys", true)]
    public void AnElementLeavingAFilterHasNoOtherElementRead(string kind, bool observesElementsDirectly)
    {
        using var scene = new Scene(kind, observesElementsDirectly);
        for (var i = 0; i < 4; ++i)
        {
            scene.Leaving.Rank = 11;
            scene.AssertNoOtherWasRead($"after the element left, time {i}");
            scene.Leaving.Rank = 12;
            scene.AssertNoOtherWasRead($"after the element came back, time {i}");
        }
    }

    [TestMethod]
    [DataRow("order by", "a group", false)]
    [DataRow("order by", "a group", true)]
    [DataRow("select", "a group", false)]
    [DataRow("select", "a group", true)]
    [DataRow("where", "a group", false)]
    [DataRow("where", "a group", true)]
    [DataRow("sum", "a group", false)]
    [DataRow("sum", "a group", true)]
    [DataRow("order by", "a group of a filter", false)]
    [DataRow("order by", "a group of a filter", true)]
    [DataRow("select", "a group of a filter", false)]
    [DataRow("select", "a group of a filter", true)]
    [DataRow("where", "a group of a filter", false)]
    [DataRow("where", "a group of a filter", true)]
    [DataRow("sum", "a group of a filter", false)]
    [DataRow("sum", "a group of a filter", true)]
    [DataRow("order by", "a slice of a filter", false)]
    [DataRow("order by", "a slice of a filter", true)]
    [DataRow("select", "a slice of a filter", false)]
    [DataRow("select", "a slice of a filter", true)]
    [DataRow("where", "a slice of a filter", false)]
    [DataRow("where", "a slice of a filter", true)]
    [DataRow("sum", "a slice of a filter", false)]
    [DataRow("sum", "a slice of a filter", true)]
    [DataRow("order by", "an ordering of a filter", false)]
    [DataRow("order by", "an ordering of a filter", true)]
    [DataRow("select", "an ordering of a filter", false)]
    [DataRow("select", "an ordering of a filter", true)]
    [DataRow("where", "an ordering of a filter", false)]
    [DataRow("where", "an ordering of a filter", true)]
    [DataRow("sum", "an ordering of a filter", false)]
    [DataRow("sum", "an ordering of a filter", true)]
    public void AnElementLeavingWhatTheQueryStandsOnHasNoOtherElementRead(string kind, string over, bool observesElementsDirectly)
    {
        using var scene = new Scene(kind, observesElementsDirectly, over: over);
        scene.Leaving.Rank = 11;
        scene.AssertNoOtherWasRead($"after the element left {over}");
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AnElementMovingBetweenGroupsHasNoOtherElementRead(bool observesElementsDirectly)
    {
        var logger = new RecordingLogger();
        var observer = new CollectionObserver(ExpressionObserverHelpers.Create(new ExpressionObserverOptions { Logger = logger, ObservesElementsDirectly = observesElementsDirectly }));
        var elements = Enumerable.Range(0, 40).Select(i => new Counted($"e{i}", i)).ToList();
        using var sourceQuery = observer.ObserveReadOnlyList(new ObservableRangeCollection<Counted>(elements));
        using var filtered = sourceQuery.ObserveWhere(element => element.Rank >= 0);
        using var groups = filtered.ObserveGroupBy(element => element.Rank % 2);
        var orderings = groups.OrderBy(group => group.Key).Select(group => group.ObserveOrderBy(element => element.Rank)).ToList();
        for (var i = 0; i < 6; ++i)
        {
            foreach (var element in elements)
                element.TakeReads();
            elements[5].Rank ^= 1;
            Assert.AreEqual(0, elements.Where(element => element != elements[5]).Sum(element => element.TakeReads()), $"move {i} had elements which did not move read");
            for (var key = 0; key < 2; ++key)
                CollectionAssert.AreEqual(elements.Where(element => element.Rank % 2 == key).OrderBy(element => element.Rank).Select(element => element.Rank).ToList(), orderings[key].Select(element => element.Rank).ToList(), $"after move {i}, the ordering of group {key} does not hold what LINQ makes");
        }
        Assert.AreEqual(0, logger.Warnings.Count, "a query warned");
        foreach (var ordering in orderings)
            ordering.Dispose();
    }

    /// <summary>
    /// Two hundred of ten thousand elements leave one after another, and the reads grow with those which leave and not with those which stay
    /// </summary>
    [TestMethod]
    [DataRow("order by", "a filter")]
    [DataRow("select", "a filter")]
    [DataRow("where", "a filter")]
    [DataRow("sum", "a filter")]
    [DataRow("order by", "a group of a filter")]
    public void ManyElementsLeavingInTurnHaveNoElementWhichStaysRead(string kind, string over)
    {
        using var scene = new Scene(kind, true, over: over, otherCount: 10000);
        var leaving = scene.Others.Where((_, i) => i % 50 == 0).ToList();
        Assert.AreEqual(200, leaving.Count);
        foreach (var element in leaving)
            ++element.Rank;
        var reads = leaving.Sum(element => element.TakeReads());
        Console.WriteLine($"{kind} over {over}: the 200 which left were read {reads} times");
        Assert.IsTrue(reads <= 200 * 10, $"the 200 which left were read {reads} times");
        scene.AssertNoOtherWasRead("after two hundred left");
    }

    [TestMethod]
    [DataRow("order by", false)]
    [DataRow("order by", true)]
    [DataRow("select", false)]
    [DataRow("select", true)]
    [DataRow("where", false)]
    [DataRow("where", true)]
    [DataRow("sum", false)]
    [DataRow("sum", true)]
    [DataRow("order by two keys", false)]
    [DataRow("order by two keys", true)]
    public void AnElementHeldTwiceLeavingAFilterHasNoOtherElementRead(string kind, bool observesElementsDirectly)
    {
        using var scene = new Scene(kind, observesElementsDirectly, occurrences: 2);
        scene.Leaving.Rank = 11;
        scene.AssertNoOtherWasRead("after both occurrences left");
    }

    [TestMethod]
    [DataRow("order by", false)]
    [DataRow("order by", true)]
    [DataRow("select", false)]
    [DataRow("select", true)]
    [DataRow("where", false)]
    [DataRow("where", true)]
    [DataRow("sum", false)]
    [DataRow("sum", true)]
    [DataRow("order by two keys", false)]
    [DataRow("order by two keys", true)]
    public void AnElementLeavingAndComingBackWithinItsAnnouncementHasNoOtherElementRead(string kind, bool observesElementsDirectly)
    {
        using var scene = new Scene(kind, observesElementsDirectly, beforeTheQuery: scene => scene.Leaving.PropertyChanged += (_, _) =>
        {
            scene.Source.Remove(scene.Leaving);
            scene.Source.Insert(0, scene.Leaving);
        });
        scene.Leaving.Rank = 14;
        scene.AssertNoOtherWasRead("after the element left and came back");
    }

    [TestMethod]
    [DataRow("order by", false)]
    [DataRow("order by", true)]
    [DataRow("select", false)]
    [DataRow("select", true)]
    [DataRow("where", false)]
    [DataRow("where", true)]
    [DataRow("sum", false)]
    [DataRow("sum", true)]
    [DataRow("order by two keys", false)]
    [DataRow("order by two keys", true)]
    public void AnElementAHandlerRemovesWithinItsAnnouncementHasNoOtherElementRead(string kind, bool observesElementsDirectly)
    {
        using var scene = new Scene(kind, observesElementsDirectly, beforeTheQuery: scene => scene.Leaving.PropertyChanged += (_, _) => scene.Source.Remove(scene.Leaving));
        scene.Leaving.Rank = 14;
        scene.AssertNoOtherWasRead("after the handler removed the element");
    }

    /// <summary>
    /// One thread's announcement is held between the filter and the query over it while another thread has a second element leave, so that each element's change reaches the query after both have left
    /// </summary>
    [TestMethod]
    [Timeout(120000)]
    [DataRow("order by", false)]
    [DataRow("order by", true)]
    [DataRow("select", false)]
    [DataRow("select", true)]
    [DataRow("where", false)]
    [DataRow("where", true)]
    [DataRow("sum", false)]
    [DataRow("sum", true)]
    [DataRow("order by two keys", false)]
    [DataRow("order by two keys", true)]
    public void ElementsLeavingAFilterOnTwoThreadsAtOnceHaveNoOtherElementRead(string kind, bool observesElementsDirectly)
    {
        using var isHeld = new ManualResetEventSlim();
        using var mayGoOn = new ManualResetEventSlim();
        using var scene = new Scene(kind, observesElementsDirectly, beforeTheQuery: scene => scene.Leaving.PropertyChanged += (_, _) =>
        {
            isHeld.Set();
            if (!mayGoOn.Wait(patience))
                throw new TimeoutException("the other thread's element did not leave");
        });
        var changing = Task.Run(() => scene.Leaving.Rank = 11);
        Assert.IsTrue(isHeld.Wait(patience), "the first element's announcement did not reach the handler");
        scene.Others[0].Rank = 101;
        mayGoOn.Set();
        Assert.IsTrue(changing.Wait(patience), "the first element's announcement did not end");
        scene.Others[0].TakeReads();
        scene.AssertNoOtherWasRead("after both elements left");
    }

    /// <summary>
    /// The element's announcement is held before the filter hears it while another thread takes the element out of the source and puts it back, so that what hears it is what the element let go of, and the element is held again
    /// </summary>
    [TestMethod]
    [Timeout(120000)]
    [DataRow("order by", false)]
    [DataRow("order by", true)]
    [DataRow("select", false)]
    [DataRow("select", true)]
    [DataRow("where", false)]
    [DataRow("where", true)]
    [DataRow("sum", false)]
    [DataRow("sum", true)]
    [DataRow("order by two keys", false)]
    [DataRow("order by two keys", true)]
    public void AChangeStillOnItsWayAsItsElementLeavesAndComesBackOnAnotherThreadIsHeld(string kind, bool observesElementsDirectly)
    {
        using var isHeld = new ManualResetEventSlim();
        using var mayGoOn = new ManualResetEventSlim();
        using var scene = new Scene(kind, observesElementsDirectly);
        var held = false;
        PropertyChangedEventHandler hold = (_, _) =>
        {
            if (held)
                return;
            held = true;
            isHeld.Set();
            if (!mayGoOn.Wait(patience))
                throw new TimeoutException("the other thread did not finish");
        };
        scene.Source.Remove(scene.Leaving);
        scene.Leaving.PropertyChanged += hold;
        scene.Source.Insert(0, scene.Leaving);
        scene.TakeReadsOfOthers();
        var changing = Task.Run(() => scene.Leaving.Rank = 14);
        Assert.IsTrue(isHeld.Wait(patience), "the announcement did not reach the handler");
        scene.Source.Remove(scene.Leaving);
        scene.Source.Insert(0, scene.Leaving);
        mayGoOn.Set();
        Assert.IsTrue(changing.Wait(patience), "the announcement did not end");
        scene.AssertNoOtherWasRead("after the element came back");
        scene.Leaving.Rank = 18;
        scene.AssertNoOtherWasRead("after the element changed again");
    }

    [TestMethod]
    [DataRow("order by", false)]
    [DataRow("order by", true)]
    [DataRow("select", false)]
    [DataRow("select", true)]
    [DataRow("where", false)]
    [DataRow("where", true)]
    [DataRow("sum", false)]
    [DataRow("sum", true)]
    [DataRow("order by two keys", false)]
    [DataRow("order by two keys", true)]
    public void AnElementAResetBringsBackIsStillHeardAndThenLeavesWithNoOtherRead(string kind, bool observesElementsDirectly)
    {
        using var scene = new Scene(kind, observesElementsDirectly);
        for (var i = 0; i < 3; ++i)
        {
            scene.Source.Reset(scene.Source.ToList());
            scene.AssertHeld($"after reset {i}");
            scene.TakeReadsOfOthers();
            scene.Leaving.Rank = 14 + 2 * i;
            scene.AssertNoOtherWasRead($"after a change following reset {i}");
        }
        scene.Leaving.Rank = 11;
        scene.AssertNoOtherWasRead("after the element left");
        scene.Source.Remove(scene.Leaving);
        scene.Leaving.Rank = 12;
        scene.AssertNoOtherWasRead("after the element changed outside the source");
        Assert.AreEqual(0, scene.Leaving.Handlers, "a handler was left on an element which left");
    }

    /// <summary>
    /// An element is to name itself as the sender of a change or to name none, so that an object which is not one of the elements is one which left or is not heard at all
    /// </summary>
    [TestMethod]
    [DataRow("order by")]
    [DataRow("select")]
    [DataRow("where")]
    [DataRow("sum")]
    [DataRow("order by two keys")]
    public void AChangeAnnouncedByAnObjectWhichIsNotOneOfTheElementsIsIgnored(string kind)
    {
        using var scene = new Scene(kind, true, over: "the source itself");
        scene.Others[3].Announce(new object());
        scene.AssertNoOtherWasRead("after a change announced by an object of another type");
        scene.Others[3].Announce(new Counted("never held", 2));
        scene.AssertNoOtherWasRead("after a change announced by an object never held");
        scene.Source.Remove(scene.Leaving);
        scene.TakeReadsOfOthers();
        scene.Others[3].Announce(scene.Leaving);
        scene.Leaving.Rank = 14;
        scene.AssertNoOtherWasRead("after a change announced by an element which left");
        scene.Others[3].Rank = 200;
        Assert.IsTrue(scene.Others[3].TakeReads() > 0, "a change the element announced itself was not heard");
        scene.AssertNoOtherWasRead("after the element announced a change itself");
    }

    [TestMethod]
    [DataRow("order by")]
    [DataRow("select")]
    [DataRow("where")]
    [DataRow("sum")]
    [DataRow("order by two keys")]
    public void AChangeAnnouncedByNoObjectHasEveryElementRead(string kind)
    {
        using var scene = new Scene(kind, true, over: "the source itself");
        scene.Others[3].ChangeAs(null, 200);
        Assert.IsTrue(scene.Others.All(other => other.TakeReads() > 0), "a change announced by no object did not have every element read");
        scene.AssertHeld("after a change announced by no object");
        Assert.AreEqual(string.Empty, string.Join(" / ", scene.Warnings), "the query warned of a change announced by no object");
    }

    public interface IRanked :
        INotifyPropertyChanged
    {
        int Rank { get; }

        int Weight { get; }
    }

    public sealed class Inner(int rank) :
        IRanked
    {
        int rank = rank;

        public int Weight
        {
            get
            {
                ++WeightReads;
                return 0;
            }
        }

        public int WeightReads { get; set; }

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

    /// <summary>
    /// Elements change on one thread while another takes them out of the source and puts them back, each change crossing the filter's condition or not, and once both threads are done every query holds what LINQ makes of the source
    /// </summary>
    [TestMethod]
    [Timeout(300000)]
    [DataRow(false)]
    [DataRow(true)]
    public void ElementsLeavingAndComingBackAsTheyChangeOnAnotherThreadLoseNoChange(bool observesElementsDirectly)
    {
        for (var seed = 0; seed < 60; ++seed)
        {
            var inners = Enumerable.Range(0, 12).Select(i => new Inner(i)).ToList();
            var source = new ObservableRangeCollection<IRanked>(inners);
            var observer = new CollectionObserver(ExpressionObserverHelpers.Create(new ExpressionObserverOptions { ObservesElementsDirectly = observesElementsDirectly }));
            using var sourceQuery = observer.ObserveReadOnlyList(source);
            using var filtered = sourceQuery.ObserveWhere(element => element.Rank % 2 == 0);
            using var ordered = filtered.ObserveOrderBy(element => element.Rank);
            using var projected = filtered.ObserveSelect(element => element.Rank * 10);
            using var filteredAgain = filtered.ObserveWhere(element => element.Rank % 3 != 0);
            using var start = new Barrier(2);
            var changing = Task.Run(() =>
            {
                var random = new Random(seed);
                start.SignalAndWait(patience);
                for (var i = 0; i < 100 << seed % 6; ++i)
                    inners[random.Next(inners.Count)].Rank = random.Next(100);
            });
            var moving = Task.Run(() =>
            {
                var random = new Random(seed + 1000);
                start.SignalAndWait(patience);
                for (var i = 0; i < 200; ++i)
                {
                    var index = random.Next(source.Count);
                    var element = source[index];
                    source.RemoveAt(index);
                    source.Insert(random.Next(source.Count + 1), element);
                }
            });
            Assert.IsTrue(Task.WaitAll([changing, moving], patience), $"with seed {seed}, the threads did not finish");
            var kept = source.Where(element => element.Rank % 2 == 0).ToList();
            CollectionAssert.AreEqual(kept, filtered.ToList(), $"with seed {seed}, the filter does not hold what LINQ makes of the source");
            CollectionAssert.AreEqual(kept.Select(element => element.Rank).OrderBy(rank => rank).ToList(), ordered.Select(element => element.Rank).ToList(), $"with seed {seed}, the ordering does not hold what LINQ makes of the source");
            CollectionAssert.AreEqual(kept.Select(element => element.Rank * 10).ToList(), projected.ToList(), $"with seed {seed}, the projection does not hold what LINQ makes of the source");
            CollectionAssert.AreEqual(kept.Where(element => element.Rank % 3 != 0).ToList(), filteredAgain.ToList(), $"with seed {seed}, the second filter does not hold what LINQ makes of the source");
        }
    }
}