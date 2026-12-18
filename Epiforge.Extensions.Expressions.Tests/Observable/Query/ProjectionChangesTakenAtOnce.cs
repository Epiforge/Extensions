namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// A projection whose selector reads nothing but members of its element, so that a change of an element occurring once may be taken at once on the thread which made it, given elements arriving again, leaving, faulting and changing on several threads, whether it observes its elements itself or builds an observation of each
/// </summary>
[TestClass]
public class ProjectionChangesTakenAtOnce
{
    static readonly TimeSpan patience = TimeSpan.FromSeconds(10);
    const int rounds = 200;

    static IObservableCollectionQuery<int> Projected(IObservableCollectionQuery<ElementChangeClaims.Claimed> sourceQuery, string kind) =>
        kind switch
        {
            "thread" => sourceQuery.ObserveSelect(claimed => 10 / (claimed.Rank - 5)),
            _ => sourceQuery.ObserveSelect(claimed => claimed.Other == 0 ? 10 / (claimed.Rank - 5) : claimed.Other)
        };

    static List<int?> Expected(IEnumerable<ElementChangeClaims.Claimed> source, string kind) =>
        source.Select(claimed =>
        {
            try
            {
                return kind == "thread" || claimed.Other == 0 ? 10 / (claimed.Rank - 5) : claimed.Other;
            }
            catch (DivideByZeroException)
            {
                return (int?)null;
            }
        }).ToList();

    static void AssertHolds(IList<ElementChangeClaims.Claimed> source, IObservableCollectionQuery<int> query, string kind, string message)
    {
        var expected = Expected(source, kind);
        CollectionAssert.AreEqual(expected.Select(result => result ?? 0).ToList(), query.ToList(), message);
        Assert.AreEqual(expected.Any(result => result is null), query.OperationFault is not null, $"{message}: the fault was {query.OperationFault?.ToString() ?? "none"}");
    }

    static Task OnAnotherThread(Action action) =>
        Task.Factory.StartNew(action, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);

    [TestMethod]
    [DataRow("thread", true)]
    [DataRow("thread", false)]
    [DataRow("marks", true)]
    [DataRow("marks", false)]
    public void AChangeOfAnElementWhichArrivedAgainIsProjectedForEveryOccurrence(string kind, bool observesElementsDirectly)
    {
        var a = new ElementChangeClaims.Claimed(6);
        var m = new ElementChangeClaims.Claimed(7);
        var source = new ObservableRangeCollection<ElementChangeClaims.Claimed>(new[] { a, m });
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        using var query = Projected(sourceQuery, kind);
        ElementObservation.AssertObserves(query, observesElementsDirectly);
        source.Add(m);
        m.Rank = 15;
        AssertHolds(source, query, kind, "the projection did not take a change of an element which arrived again for every occurrence");
        source.RemoveAt(1);
        m.Rank = 7;
        AssertHolds(source, query, kind, "the projection did not take a change of an element left with one occurrence again");
        source.AddRange(new[] { m, m });
        m.Rank = 6;
        AssertHolds(source, query, kind, "the projection did not take a change of an element which arrived twice in one batch for every occurrence");
        source.RemoveAt(1);
        source.RemoveAt(1);
        source.Remove(m);
        source.Add(m);
        m.Rank = 15;
        AssertHolds(source, query, kind, "the projection did not take a change of an element which left and arrived again");
    }

    [TestMethod]
    [DataRow("thread", true)]
    [DataRow("thread", false)]
    [DataRow("marks", true)]
    [DataRow("marks", false)]
    public void AChangeOfAFaultedElementToAResultEqualToItsTypesDefaultClearsTheFault(string kind, bool observesElementsDirectly)
    {
        var m = new ElementChangeClaims.Claimed(5);
        var source = new ObservableRangeCollection<ElementChangeClaims.Claimed>(new[] { new ElementChangeClaims.Claimed(7), m });
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        using var query = Projected(sourceQuery, kind);
        ElementObservation.AssertObserves(query, observesElementsDirectly);
        AssertHolds(source, query, kind, "the projection did not hold the fault of an element arriving faulted");
        m.Rank = 20;
        AssertHolds(source, query, kind, "the projection kept the fault of an element whose change made its result its type's default");
        m.Rank = 5;
        AssertHolds(source, query, kind, "the projection did not hold the fault of an element whose change faulted it again");
        m.Rank = 25;
        AssertHolds(source, query, kind, "the projection kept the fault of an element once more");
    }

    [TestMethod]
    [DataRow("thread")]
    [DataRow("marks")]
    public void AChangeOfAnElementBeingEvaluatedAsAnotherOccurrenceArrivesIsProjectedForBoth(string kind)
    {
        var m = new ElementChangeClaims.Claimed(7);
        var source = new ObservableRangeCollection<ElementChangeClaims.Claimed>(new[] { new ElementChangeClaims.Claimed(6), m });
        using var sourceQuery = ElementObservation.Observer(true).ObserveReadOnlyList(source);
        using var query = Projected(sourceQuery, kind);
        ElementObservation.AssertObserves(query, true);
        m.ArmRank();
        var setting = OnAnotherThread(() => m.Rank = 15);
        Assert.IsTrue(m.ReadingRank.Wait(patience), "the change of the element was never evaluated");
        try
        {
            source.Add(m);
        }
        finally
        {
            m.ReleasedRank.Set();
            Assert.IsTrue(setting.Wait(patience), "the change of the element never finished");
        }
        AssertHolds(source, query, kind, "the projection did not hold what its source does once an element arrived again as a change of it was evaluated");
        m.Rank = 7;
        AssertHolds(source, query, kind, "the projection did not take a change of the element for both occurrences afterward");
    }

    [TestMethod]
    [DataRow("thread", false)]
    [DataRow("thread", true)]
    [DataRow("marks", false)]
    [DataRow("marks", true)]
    public void AChangeOfAnElementBeingEvaluatedAsItLeavesIsNotTaken(string kind, bool arrivesAgain)
    {
        var m = new ElementChangeClaims.Claimed(7);
        var source = new ObservableRangeCollection<ElementChangeClaims.Claimed>(new[] { new ElementChangeClaims.Claimed(6), m });
        using var sourceQuery = ElementObservation.Observer(true).ObserveReadOnlyList(source);
        using var query = Projected(sourceQuery, kind);
        ElementObservation.AssertObserves(query, true);
        var announced = new List<NotifyCollectionChangedAction>();
        query.CollectionChanged += (_, e) => announced.Add(e.Action);
        m.ArmRank();
        var setting = OnAnotherThread(() => m.Rank = 15);
        Assert.IsTrue(m.ReadingRank.Wait(patience), "the change of the element was never evaluated");
        try
        {
            source.Remove(m);
            if (arrivesAgain)
                source.Add(m);
        }
        finally
        {
            m.ReleasedRank.Set();
            Assert.IsTrue(setting.Wait(patience), "the change of the element never finished");
        }
        Assert.AreEqual(1, announced.Count(action => action == NotifyCollectionChangedAction.Replace), "the projection did not announce once the change it was evaluating of an element which left meanwhile");
        Assert.IsTrue(announced.IndexOf(NotifyCollectionChangedAction.Replace) < announced.IndexOf(NotifyCollectionChangedAction.Remove), "the projection announced the element's leaving before the change it was evaluating as the element left");
        AssertHolds(source, query, kind, "the projection did not hold what its source does once an element left as a change of it was evaluated");
        m.Rank = 7;
        AssertHolds(source, query, kind, "the projection did not take a change of the element afterward");
    }

    [TestMethod]
    [DataRow("thread", true)]
    [DataRow("thread", false)]
    [DataRow("marks", true)]
    [DataRow("marks", false)]
    public void AChangeOfAMemberWithinAnOperandTheLastEvaluationDidNotEnterIsAnnouncedAsAProjectionObservingEachElementAnnouncesIt(string kind, bool observesElementsDirectly)
    {
        var m = new ElementChangeClaims.Claimed(7, 3);
        var source = new ObservableRangeCollection<ElementChangeClaims.Claimed>(new[] { new ElementChangeClaims.Claimed(6), m });
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        using var query = Projected(sourceQuery, kind);
        ElementObservation.AssertObserves(query, observesElementsDirectly);
        var log = new List<string>();
        query.CollectionChanged += (_, e) =>
            log.Add($"{e.Action} {e.OldStartingIndex}>{e.NewStartingIndex} [{string.Join(",", e.OldItems?.Cast<int>() ?? [])}]>[{string.Join(",", e.NewItems?.Cast<int>() ?? [])}]");
        m.Rank = 15;
        m.Other = 0;
        m.Rank = 7;
        m.Other = 4;
        m.Rank = 5;
        m.Other = 0;
        log.Add(query.OperationFault is null ? "no fault" : "fault");
        log.Add(string.Join(",", query));
        Assert.AreEqual(kind == "thread" ? "Replace 1>1 [5]>[1] Replace 1>1 [1]>[5] Replace 1>1 [5]>[0] fault 10,0" : "Replace 1>1 [3]>[1] Replace 1>1 [1]>[5] Replace 1>1 [5]>[4] Replace 1>1 [4]>[0] fault 10,0", string.Join(" ", log), "the projection did not announce the changes of an element a projection observing each element announces");
    }

    [TestMethod]
    [DataRow("thread", true)]
    [DataRow("thread", false)]
    [DataRow("marks", true)]
    [DataRow("marks", false)]
    public void NullElementsArrivingInABatchBesideOthersAreProjectedAsTheSourceIs(string kind, bool observesElementsDirectly)
    {
        var a = new SharedChangeRuns.Counted("a", 1);
        var b = new SharedChangeRuns.Counted("b", 2);
        var source = new ObservableRangeCollection<SharedChangeRuns.Counted?>(new[] { a, null });
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        Expression<Func<SharedChangeRuns.Counted?, int>> selector = kind == "thread" ? counted => counted!.Rank * 10 : counted => counted == null ? -1 : counted.Rank * 10;
        using var query = sourceQuery.ObserveSelect(selector);
        ElementObservation.AssertObserves(query, observesElementsDirectly);
        source.AddRange(new[] { b, null });
        a.Rank = 3;
        b.Rank = 4;
        var expected = source.Select(counted => counted is null ? (kind == "thread" ? 0 : -1) : counted.Rank * 10).ToList();
        CollectionAssert.AreEqual(expected, query.ToList(), "the projection does not hold what its source does once null elements arrived beside others");
        Assert.AreEqual(kind == "thread", query.OperationFault is not null, $"the projection's fault was {query.OperationFault?.ToString() ?? "none"}");
    }

    [TestMethod]
    public void AChangeOfAnElementAGetterAddedAgainAsItArrivedIsProjectedAsAProjectionObservingEachElementProjectsIt()
    {
        static string Projected(bool observesElementsDirectly)
        {
            var a = new SharedChangeRuns.Counted("a", 1);
            var x = new SharedChangeRuns.Counted("x", 2);
            var source = new ObservableRangeCollection<SharedChangeRuns.Counted>(new[] { a });
            using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
            using var query = sourceQuery.ObserveSelect(counted => counted.Rank * 10);
            ElementObservation.AssertObserves(query, observesElementsDirectly);
            x.OnNextRankRead(() => source.Add(x));
            source.Add(x);
            var log = new List<string> { string.Join(",", query) };
            x.Rank = 7;
            log.Add(string.Join(",", query));
            x.Rank = 8;
            log.Add(string.Join(",", query));
            return string.Join(" ", log);
        }
        Assert.AreEqual(Projected(false), Projected(true), "observing its elements itself, the projection did not hold what one observing each element holds once a getter added an arriving element again and the element changed");
    }

    [TestMethod]
    [DataRow("thread", true)]
    [DataRow("thread", false)]
    [DataRow("marks", true)]
    [DataRow("marks", false)]
    [Timeout(60000)]
    public void ChangesOfElementsOnSeveralThreadsAsTheyArriveAndLeaveEndAsTheSourceIs(string kind, bool observesElementsDirectly)
    {
        var elements = Enumerable.Range(0, 8).Select(i => new ElementChangeClaims.Claimed(6 + i)).ToArray();
        var source = new ObservableRangeCollection<ElementChangeClaims.Claimed>(elements);
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        using var query = Projected(sourceQuery, kind);
        ElementObservation.AssertObserves(query, observesElementsDirectly);
        for (var round = 0; round < rounds; ++round)
        {
            using var ready = new Barrier(4);
            var changers = Enumerable.Range(0, 3).Select(thread => OnAnotherThread(() =>
            {
                if (!ready.SignalAndWait(patience))
                    return;
                for (var i = 0; i < 20; ++i)
                {
                    var element = elements[(thread * 3 + i) % elements.Length];
                    element.Rank = element.Rank == 5 ? 9 + thread : (i + thread) % 4 == 0 ? 5 : 6 + i % 7;
                    if (kind == "marks" && i % 5 == 0)
                        element.Other = element.Other == 0 ? 2 : 0;
                }
            })).ToArray();
            Assert.IsTrue(ready.SignalAndWait(patience), "the changing threads never came to begin");
            var arriving = elements[round % elements.Length];
            source.Add(arriving);
            source.RemoveAt(source.Count - 1);
            source.Insert(0, arriving);
            source.RemoveAt(0);
            Assert.IsTrue(Task.WaitAll(changers, patience), "the changing threads never finished");
            AssertHolds(source, query, kind, $"in round {round} the projection does not hold what its source does once its elements changed on several threads as one arrived and left");
        }
    }
}
