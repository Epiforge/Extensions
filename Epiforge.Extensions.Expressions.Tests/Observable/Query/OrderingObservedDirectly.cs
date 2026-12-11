namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// An ordering given changes of its elements, of what its keys reach and of what its keys share, compared between an ordering observing its elements itself and one building an observation of each key of each element
/// </summary>
[TestClass]
public class OrderingObservedDirectly
{
    /// <summary>
    /// A team people belong to, whose rank they are ordered by
    /// </summary>
    public sealed class Team(int rank) :
        INotifyPropertyChanged
    {
        int rank = rank;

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
    /// A person on a team, with a rank of their own, which can do something once as it is next read
    /// </summary>
    public sealed class Person(string label, int rank, Team? team) :
        INotifyPropertyChanged
    {
        Action? onRankRead;
        int rank = rank;
        Team? team = team;

        public string Label { get; } = label;

        public int Rank
        {
            get
            {
                if (Interlocked.Exchange(ref onRankRead, null) is { } reading)
                    reading();
                return rank;
            }
            set
            {
                rank = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Rank)));
            }
        }

        public Team? Team
        {
            get => team;
            set
            {
                team = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Team)));
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged;

        /// <summary>
        /// Has the next read of <see cref="Rank"/> do the specified thing before yielding the rank
        /// </summary>
        public void OnNextRankRead(Action reading) =>
            Volatile.Write(ref onRankRead, reading);

        public override string ToString() =>
            Label;
    }

    static readonly TimeSpan patience = TimeSpan.FromSeconds(10);
    const int rounds = 200;

    static void AssertAlike(Func<bool, string> announcements) =>
        Assert.AreEqual(announcements(false), announcements(true), "observing its elements itself, the ordering did not announce what one observing each key of each element announces, in its order");

    /// <summary>
    /// Asserts that an ordering observes its elements itself, or builds an observation of each key of each element, as a row asks
    /// </summary>
    internal static void AssertObserves(object ordering, bool observesElementsDirectly)
    {
        var built = ordering.GetType().GetField("query", BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(ordering) ?? ordering;
        Assert.AreEqual(observesElementsDirectly, built.GetType().GetField("keyListeners", BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(built) is not null, $"the ordering {(observesElementsDirectly ? "did not listen" : "listened")} to its elements where the row asks otherwise: {built.GetType().GetProperty("WhyElementsAreNotObservedDirectly", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)?.GetValue(built)}");
    }

    /// <summary>
    /// Describes what an ordering announced: the action, the indices, and the elements moved, by label
    /// </summary>
    static string Describe(NotifyCollectionChangedEventArgs e, Func<object?, string> label) =>
        $"{e.Action} {e.OldStartingIndex}>{e.NewStartingIndex} [{string.Join(",", (e.OldItems?.Cast<object?>() ?? []).Select(label))}]>[{string.Join(",", (e.NewItems?.Cast<object?>() ?? []).Select(label))}]";

    static Action<string, Dictionary<string, T>> Once<T>(string announcement, Action<Dictionary<string, T>> act)
    {
        var done = false;
        return (announced, byLabel) =>
        {
            if (!done && announced.Contains(announcement, StringComparison.Ordinal))
            {
                done = true;
                act(byLabel);
            }
        };
    }

    /// <summary>
    /// What an ordering of people by whether their team's rank and their own come to more than six announces, in order, as the first team's rank changes, followed by whether it holds a fault and what it holds
    /// </summary>
    static string TeamAnnouncements(bool observesElementsDirectly, Action<string, Dictionary<string, Person>> onAnnounced, Action<Dictionary<string, Person>>? before = null)
    {
        var first = new Team(2);
        var second = new Team(5);
        var byLabel = new Dictionary<string, Person>
        {
            ["p0"] = new("p0", 5, first),
            ["p1"] = new("p1", 5, first),
            ["p2"] = new("p2", 5, first),
            ["p3"] = new("p3", 5, first),
            ["p4"] = new("p4", 5, second)
        };
        var source = new ObservableRangeCollection<Person>(new[] { byLabel["p0"], byLabel["p1"], byLabel["p2"], byLabel["p3"], byLabel["p4"] });
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        using var query = sourceQuery.ObserveOrderBy(person => person.Team!.Rank + person.Rank > 6 ? 0 : 1);
        AssertObserves(query, observesElementsDirectly);
        var log = new List<string>();
        query.CollectionChanged += (_, e) =>
        {
            var announced = Describe(e, item => item is Person person ? person.Label : $"{item}");
            log.Add(announced);
            onAnnounced(announced, byLabel);
        };
        before?.Invoke(byLabel);
        first.Rank = 0;
        log.Add(query.OperationFault is null ? "no fault" : "fault");
        log.Add(string.Join(",", query.Select(person => person.Label)));
        return string.Join(" ", log);
    }

    [TestMethod]
    public void AnOrderingsTargetChangeWhereAHandlerChangesALaterReaderLeavingItsKeyAsTheChangeMadeIt() =>
        AssertAlike(direct => TeamAnnouncements(direct, Once<Person>("[p0]", byLabel => byLabel["p2"].Rank = 4)));

    [TestMethod]
    public void AnOrderingsTargetChangeWhereAHandlerMovesALaterReaderToAnotherTeam() =>
        AssertAlike(direct => TeamAnnouncements(direct, Once<Person>("[p0]", byLabel => byLabel["p2"].Team = byLabel["p4"].Team)));

    [TestMethod]
    public void AnOrderingsTargetChangeWhereAHandlerGivesAWaitingReaderAFault() =>
        AssertAlike(direct => TeamAnnouncements(direct, Once<Person>("[p0]", byLabel => byLabel["p2"].Team = null)));

    [TestMethod]
    public void AnOrderingsTargetChangeWhereAHandlerKeepsAWaitingReadersKeyAfterAll() =>
        AssertAlike(direct => TeamAnnouncements(direct, Once<Person>("[p0]", byLabel => byLabel["p2"].Rank = 10)));

    [TestMethod]
    public void AnOrderingsTargetChangeWhereAHandlerChangesAReaderTheChangeLeftAsItWas() =>
        AssertAlike(direct => TeamAnnouncements(direct, Once<Person>("[p0]", byLabel => byLabel["p4"].Rank = 0)));

    [TestMethod]
    public void AnOrderingsTargetChangeWhereAHandlerChangesAReaderWhoseTurnHasPassed() =>
        AssertAlike(direct => TeamAnnouncements(direct, Once<Person>("[p2]", byLabel => byLabel["p0"].Rank = 10)));

    [TestMethod]
    public void AnOrderingsTargetChangeWhereAGetterChangesAReaderItLeftAsItWas() =>
        AssertAlike(direct => TeamAnnouncements(direct, (_, _) => { }, byLabel => byLabel["p1"].OnNextRankRead(() => byLabel["p4"].Rank = 0)));

    [TestMethod]
    public void AnOrderingsTargetChangeWhereAGetterChangesALaterReader() =>
        AssertAlike(direct => TeamAnnouncements(direct, (_, _) => { }, byLabel => byLabel["p1"].OnNextRankRead(() => byLabel["p3"].Rank = 10)));

    /// <summary>
    /// What an ordering by an element's rank, and its partner's where its other value is set, announces as an element observed apart announces a change of its rank as it is read a number of times and then changes its rank, followed by whether it holds a fault and what it holds
    /// </summary>
    static string EchoingApartAnnouncements(bool observesElementsDirectly, int echoes, int changedRank)
    {
        var partner = new SharedChangeRuns.EchoingPartnered(0);
        var a = new SharedChangeRuns.EchoingPartnered(3) { Partner = partner };
        var y = new SharedChangeRuns.EchoingPartnered(5) { Partner = partner, Other = 1 };
        var b = new SharedChangeRuns.EchoingPartnered(7) { Partner = partner };
        var c = new SharedChangeRuns.EchoingPartnered(10) { Partner = partner };
        var labels = new Dictionary<SharedChangeRuns.EchoingPartnered, string> { [a] = "a", [y] = "y", [b] = "b", [c] = "c" };
        var source = new ObservableRangeCollection<SharedChangeRuns.EchoingPartnered>(new[] { a, y, b, c });
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        using var query = sourceQuery.ObserveOrderBy(element => element.Rank + (element.Other == 0 ? 0 : element.Partner!.Rank));
        AssertObserves(query, observesElementsDirectly);
        var log = new List<string>();
        query.CollectionChanged += (_, e) =>
            log.Add(Describe(e, item => item is SharedChangeRuns.EchoingPartnered element ? labels[element] : $"{item}"));
        y.Echo(echoes);
        y.Rank = changedRank;
        log.Add(query.OperationFault is null ? "no fault" : query.OperationFault.Message.Contains("never settled", StringComparison.Ordinal) ? "never settled" : "fault");
        log.Add(string.Join(",", query.Select(element => labels[element])));
        return string.Join(" ", log);
    }

    [TestMethod]
    [DataRow(0, 10)]
    [DataRow(3, 10)]
    [DataRow(3, 1)]
    [DataRow(1000, 10)]
    public void AnOrderingsChangeOfAKeyObservedApartWhichAnnouncesItselfIsAnnouncedAsAnOrderingObservingEachKeyAnnouncesIt(int echoes, int changedRank) =>
        AssertAlike(direct => EchoingApartAnnouncements(direct, echoes, changedRank));

    static IObservableCollectionQuery<ElementChangeClaims.Claimed> OrderedByPartner(IObservableCollectionQuery<ElementChangeClaims.Claimed> sourceQuery) =>
        sourceQuery.ObserveOrderBy(claimed => claimed.Rank - claimed.Partner!.Rank);

    static void AssertHolds(ObservableRangeCollection<ElementChangeClaims.Claimed> source, IObservableCollectionQuery<ElementChangeClaims.Claimed> query, string message)
    {
        var held = query.ToList();
        CollectionAssert.AreEquivalent(source.ToList(), held, message);
        CollectionAssert.AreEqual(source.Select(claimed => claimed.Rank - claimed.Partner!.Rank).OrderBy(key => key).ToList(), held.Select(claimed => claimed.Rank - claimed.Partner!.Rank).ToList(), message);
        Assert.IsNull(query.OperationFault, message);
    }

    static ElementChangeClaims.Claimed Partnered(int rank, ElementChangeClaims.Claimed partner) =>
        new(rank) { Partner = partner };

    static Task OnAnotherThread(Action action) =>
        Task.Factory.StartNew(action, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);

    /// <summary>
    /// Runs one step on another thread and one on this one, each beginning as the other does, and waits for both
    /// </summary>
    static void Together(Action there, Action here)
    {
        using var ready = new Barrier(2);
        var other = OnAnotherThread(() =>
        {
            if (ready.SignalAndWait(patience))
                there();
        });
        Assert.IsTrue(ready.SignalAndWait(patience), "the other thread never came to begin its step");
        here();
        Assert.IsTrue(other.Wait(patience), "the step on the other thread never finished");
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    [Timeout(30000)]
    public void AnOrderingsChangeOfWhatAKeyReachesRacingAChangeOfTheElementLosesNeither(bool observesElementsDirectly)
    {
        var partner = new ElementChangeClaims.Claimed(3);
        var element = Partnered(5, partner);
        var source = new ObservableRangeCollection<ElementChangeClaims.Claimed>(new[] { element, Partnered(4, partner), Partnered(7, partner) });
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        using var query = OrderedByPartner(sourceQuery);
        AssertObserves(query, observesElementsDirectly);
        for (var round = 0; round < rounds; ++round)
        {
            var partnerRank = partner.Rank == 3 ? 6 : 3;
            var rank = element.Rank == 5 ? 9 : 5;
            Together(() => partner.Rank = partnerRank, () => element.Rank = rank);
            AssertHolds(source, query, $"in round {round} the ordering does not hold what its source does, ordered, once what a key reaches and the element changed at once");
        }
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    [Timeout(30000)]
    public void AnOrderingsChangeOfWhatItsKeysShareRacingAChangeOfWhatAKeyReachesLeavesTheLaterReading(bool observesElementsDirectly)
    {
        var offset = new ElementChangeClaims.Claimed(0);
        var partner = new ElementChangeClaims.Claimed(3);
        var source = new ObservableRangeCollection<ElementChangeClaims.Claimed>(new[] { Partnered(5, partner), Partnered(4, partner), Partnered(7, new ElementChangeClaims.Claimed(0)), Partnered(6, partner) });
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        using var query = sourceQuery.ObserveOrderBy(claimed => claimed.Rank - claimed.Partner!.Rank + offset.Rank);
        AssertObserves(query, observesElementsDirectly);
        for (var round = 0; round < rounds; ++round)
        {
            var offsetRank = offset.Rank == 0 ? 1 : 0;
            var partnerRank = partner.Rank == 3 ? 6 : 3;
            Together(() => offset.Rank = offsetRank, () => partner.Rank = partnerRank);
            AssertHolds(source, query, $"in round {round} the ordering does not hold what its source does, ordered, once what its keys share and what a key reaches changed at once");
        }
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    [Timeout(30000)]
    public void AnOrderingsChangesOfWhatAKeyReachesOnTwoThreadsLeaveTheLaterReading(bool observesElementsDirectly)
    {
        var first = new ElementChangeClaims.Claimed(3);
        var second = new ElementChangeClaims.Claimed(3);
        var element = Partnered(5, first);
        var source = new ObservableRangeCollection<ElementChangeClaims.Claimed>(new[] { element, Partnered(4, second), Partnered(7, second) });
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        using var query = OrderedByPartner(sourceQuery);
        AssertObserves(query, observesElementsDirectly);
        for (var round = 0; round < rounds; ++round)
        {
            var firstRank = first.Rank == 3 ? 6 : 3;
            Together(() => first.Rank = firstRank, () => element.Partner = element.Partner == first ? second : first);
            AssertHolds(source, query, $"in round {round} the ordering does not hold what its source does, ordered, once what a key reaches changed on two threads");
        }
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    [Timeout(30000)]
    public void AnOrderingsChangeOfWhatAKeyReachesAsItsElementLeavesAndComesBackIsTaken(bool observesElementsDirectly)
    {
        var partner = new ElementChangeClaims.Claimed(3);
        var element = Partnered(5, partner);
        var source = new ObservableRangeCollection<ElementChangeClaims.Claimed>(new[] { element, Partnered(4, partner), Partnered(7, new ElementChangeClaims.Claimed(0)) });
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        using var query = OrderedByPartner(sourceQuery);
        AssertObserves(query, observesElementsDirectly);
        for (var round = 0; round < rounds; ++round)
        {
            var partnerRank = partner.Rank == 3 ? 6 : 3;
            Together(() => partner.Rank = partnerRank, () =>
            {
                source.Remove(element);
                source.Add(element);
            });
            AssertHolds(source, query, $"in round {round} the ordering does not hold what its source does, ordered, once an element left and came back as what its key reaches changed");
        }
    }

    /// <summary>
    /// Determines whether the listener of an ordering's first key takes a change of an element at once, with none of the ordering's locks, and the ordering keeps its entries where such a change finds them
    /// </summary>
    internal static bool TakesAtOnce(object ordering)
    {
        var built = ordering.GetType().GetField("query", BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(ordering) ?? ordering;
        var listener = ((Array)built.GetType().GetField("keyListeners", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(built)!).GetValue(0)!;
        if (!(bool)listener.GetType().GetProperty("TakesAtOnce", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(listener)!)
            return false;
        var table = built.GetType().GetField("atOnceEntries", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(built);
        return table is not null && (int)table.GetType().GetProperty("Count", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(table)! > 0;
    }

    [TestMethod]
    public void AnOrderingByOneKeyReadingOnlyItsElementTakesAChangeOfAnElementAtOnceAndOneBySeveralKeysDoesNot()
    {
        var source = new ObservableRangeCollection<SharedChangeRuns.Counted>(new[] { new SharedChangeRuns.Counted("a", 1) });
        using var sourceQuery = ElementObservation.Observer(true).ObserveReadOnlyList(source);
        using var byOne = sourceQuery.ObserveOrderBy(counted => counted.Rank);
        using var bySeveral = sourceQuery.ObserveOrderBy((counted => counted.Rank, false), (counted => counted.Label, false));
        AssertObserves(byOne, true);
        AssertObserves(bySeveral, true);
        Assert.IsTrue(TakesAtOnce(byOne), "an ordering by one key reading only members of its element did not take a change of an element at once");
        Assert.IsFalse(TakesAtOnce(bySeveral), "an ordering by several keys, whose claim word the keys share, took a change of an element at once");
    }

    /// <summary>
    /// What an ordering by ten divided by an element's rank less five announces as ranks change into a fault and out of it, followed by whether it holds a fault and what it holds
    /// </summary>
    static string FaultingAnnouncements(bool observesElementsDirectly)
    {
        var byLabel = new[] { "a", "b", "c" }.Select((label, i) => new SharedChangeRuns.Counted(label, 6 + i)).ToDictionary(counted => counted.Label);
        var source = new ObservableRangeCollection<SharedChangeRuns.Counted>(byLabel.Values);
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        using var query = sourceQuery.ObserveOrderBy(counted => 10 / (counted.Rank - 5));
        AssertObserves(query, observesElementsDirectly);
        var log = new List<string>();
        query.CollectionChanged += (_, e) =>
            log.Add(Describe(e, item => item is SharedChangeRuns.Counted counted ? counted.Label : $"{item}"));
        void Step(string label, int rank)
        {
            byLabel[label].Rank = rank;
            log.Add(query.OperationFault is null ? "no fault" : "fault");
            log.Add(string.Join(",", query.Select(counted => counted.Label)));
        }
        Step("a", 5);
        Step("a", 5);
        Step("b", 5);
        Step("a", 4);
        Step("b", 15);
        Step("a", 6);
        return string.Join(" ", log);
    }

    [TestMethod]
    public void AnOrderingsChangeOfAKeyIntoAFaultAndOutOfItIsAnnouncedAsAnOrderingObservingEachKeyAnnouncesIt() =>
        AssertAlike(FaultingAnnouncements);

    /// <summary>
    /// What an ordering by rank announces as an element announcing a change of its rank as it is read a number of times changes its rank, followed by whether it holds a fault and what it holds
    /// </summary>
    static string SelfAnnouncingAnnouncements(bool observesElementsDirectly, int echoes, int changedRank)
    {
        var a = new SelfAnnouncingElements.Echoing(3);
        var y = new SelfAnnouncingElements.Echoing(5);
        var b = new SelfAnnouncingElements.Echoing(7);
        var labels = new Dictionary<SelfAnnouncingElements.Echoing, string> { [a] = "a", [y] = "y", [b] = "b" };
        var source = new ObservableRangeCollection<SelfAnnouncingElements.Echoing>(new[] { a, y, b });
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        using var query = sourceQuery.ObserveOrderBy(echoing => echoing.Rank);
        AssertObserves(query, observesElementsDirectly);
        if (observesElementsDirectly)
            Assert.IsTrue(TakesAtOnce(query), "the ordering did not take a change of an element at once");
        var log = new List<string>();
        query.CollectionChanged += (_, e) =>
            log.Add(Describe(e, item => item is SelfAnnouncingElements.Echoing echoing ? labels[echoing] : $"{item}"));
        y.Echo(echoes);
        y.Rank = changedRank;
        log.Add(query.OperationFault is null ? "no fault" : query.OperationFault.Message.Contains("never settled", StringComparison.Ordinal) ? "never settled" : "fault");
        log.Add(string.Join(",", query.Select(echoing => labels[echoing])));
        y.Echo(0);
        y.Rank = 4;
        log.Add(query.OperationFault is null ? "no fault" : "fault");
        log.Add(string.Join(",", query.Select(echoing => labels[echoing])));
        return string.Join(" ", log);
    }

    [TestMethod]
    [DataRow(1, 5)]
    [DataRow(1, 10)]
    [DataRow(7, 5)]
    [DataRow(7, 10)]
    [DataRow(8, 5)]
    [DataRow(8, 10)]
    [DataRow(1000, 10)]
    public void AnOrderingsChangeOfAnElementAnnouncingItselfAsItIsReadIsAnnouncedAsAnOrderingObservingEachKeyAnnouncesIt(int echoes, int changedRank) =>
        AssertAlike(direct => SelfAnnouncingAnnouncements(direct, echoes, changedRank));

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void AnOrderingDisposedAsItReadsAKeyForAChangeAnnouncesNothingAfterAndThrowsNothing(bool observesElementsDirectly)
    {
        var a = new SharedChangeRuns.Counted("a", 3);
        var y = new SharedChangeRuns.Counted("y", 5);
        var source = new ObservableRangeCollection<SharedChangeRuns.Counted>(new[] { a, y });
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        var query = sourceQuery.ObserveOrderBy(counted => counted.Rank);
        AssertObserves(query, observesElementsDirectly);
        var announced = 0;
        query.CollectionChanged += (_, _) => ++announced;
        y.OnNextRankRead(query.Dispose);
        y.Rank = 1;
        Assert.AreEqual(0, announced, "the ordering announced a change after it was disposed");
        y.Rank = 2;
        Assert.AreEqual(0, announced, "the ordering announced a later change after it was disposed");
    }

    static void AssertHoldsByRank(ObservableRangeCollection<SharedChangeRuns.Counted> source, IObservableCollectionQuery<SharedChangeRuns.Counted> query, string message)
    {
        var held = query.ToList();
        CollectionAssert.AreEquivalent(source.ToList(), held, message);
        CollectionAssert.AreEqual(source.Select(counted => counted.Rank).OrderBy(rank => rank).ToList(), held.Select(counted => counted.Rank).ToList(), message);
        Assert.IsNull(query.OperationFault, message);
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    [Timeout(30000)]
    public void AnOrderingsChangeOfAnElementRacingAnotherOccurrenceOfItArrivingAndLeavingLosesNeither(bool observesElementsDirectly)
    {
        var element = new SharedChangeRuns.Counted("m", 5);
        var source = new ObservableRangeCollection<SharedChangeRuns.Counted>(new[] { new SharedChangeRuns.Counted("a", 4), element, new SharedChangeRuns.Counted("b", 7) });
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        using var query = sourceQuery.ObserveOrderBy(counted => counted.Rank);
        AssertObserves(query, observesElementsDirectly);
        for (var round = 0; round < rounds; ++round)
        {
            var rank = element.Rank == 5 ? 9 : 5;
            Together(() => element.Rank = rank, () =>
            {
                if (round % 2 == 0)
                    source.Add(element);
                else
                    source.RemoveAt(source.Count - 1);
            });
            AssertHoldsByRank(source, query, $"in round {round} the ordering does not hold what its source does, ordered, once an element changed as another occurrence of it arrived or left");
        }
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    [Timeout(30000)]
    public void AnOrderingsChangeOfAnElementRacingItsLeavingAndComingBackLosesNeither(bool observesElementsDirectly)
    {
        var element = new SharedChangeRuns.Counted("m", 5);
        var source = new ObservableRangeCollection<SharedChangeRuns.Counted>(new[] { new SharedChangeRuns.Counted("a", 4), element, new SharedChangeRuns.Counted("b", 7) });
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        using var query = sourceQuery.ObserveOrderBy(counted => counted.Rank);
        AssertObserves(query, observesElementsDirectly);
        for (var round = 0; round < rounds; ++round)
        {
            var rank = element.Rank == 5 ? 9 : 5;
            Together(() => element.Rank = rank, () =>
            {
                source.Remove(element);
                source.Insert(1, element);
            });
            AssertHoldsByRank(source, query, $"in round {round} the ordering does not hold what its source does, ordered, once an element changed as it left and came back");
        }
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    [Timeout(60000)]
    public void AnOrderingsChangesOfElementsOnSeveralThreadsLeaveItOrderedAsItsSource(bool observesElementsDirectly)
    {
        var elements = Enumerable.Range(0, 24).Select(i => new SharedChangeRuns.Counted($"e{i}", i % 5)).ToList();
        var source = new ObservableRangeCollection<SharedChangeRuns.Counted>(elements);
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        using var query = sourceQuery.ObserveOrderBy(counted => counted.Rank);
        AssertObserves(query, observesElementsDirectly);
        const int threads = 4;
        using var ready = new Barrier(threads);
        var changing = Enumerable.Range(0, threads).Select(thread => OnAnotherThread(() =>
        {
            if (!ready.SignalAndWait(patience))
                return;
            var random = new Random(thread);
            for (var i = 0; i < 2000; ++i)
                elements[random.Next(elements.Count)].Rank = random.Next(8);
        })).ToArray();
        Assert.IsTrue(Task.WaitAll(changing, TimeSpan.FromSeconds(45)), "the threads changing elements never finished");
        AssertHoldsByRank(source, query, "the ordering does not hold what its source does, ordered, once elements changed on several threads at once");
    }

    /// <summary>
    /// What an ordering by rank announces as elements change among others whose ranks they come to equal, or leave their ranks as they were, followed by what it holds
    /// </summary>
    static string TiedAnnouncements(bool observesElementsDirectly)
    {
        var byLabel = new[] { ("a", 1), ("b", 2), ("c", 2), ("d", 3), ("e", 2) }.Select(pair => new SharedChangeRuns.Counted(pair.Item1, pair.Item2)).ToDictionary(counted => counted.Label);
        var source = new ObservableRangeCollection<SharedChangeRuns.Counted>(byLabel.Values);
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        using var query = sourceQuery.ObserveOrderBy(counted => counted.Rank);
        AssertObserves(query, observesElementsDirectly);
        if (observesElementsDirectly)
            Assert.IsTrue(TakesAtOnce(query), "the ordering did not take a change of an element at once");
        var log = new List<string>();
        query.CollectionChanged += (_, e) =>
            log.Add(Describe(e, item => item is SharedChangeRuns.Counted counted ? counted.Label : $"{item}"));
        foreach (var (label, rank) in new[] { ("b", 3), ("c", 2), ("a", 2), ("d", 2), ("e", 2), ("c", 1), ("c", 2), ("b", 2), ("a", 3), ("a", 2) })
        {
            byLabel[label].Rank = rank;
            log.Add(string.Join(",", query.Select(counted => counted.Label)));
        }
        return string.Join(" ", log);
    }

    [TestMethod]
    public void AnOrderingsChangesAmongElementsWithEqualKeysAreAnnouncedAndTiedAsAnOrderingObservingEachKeyAnnouncesAndTiesThem() =>
        AssertAlike(TiedAnnouncements);

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    [Timeout(30000)]
    public void AnOrderingsChangeOfAnElementRacingAResetOfItsSourceLosesNeither(bool observesElementsDirectly)
    {
        var element = new SharedChangeRuns.Counted("m", 5);
        var others = new[] { new SharedChangeRuns.Counted("a", 4), new SharedChangeRuns.Counted("b", 7) };
        var source = new ObservableRangeCollection<SharedChangeRuns.Counted>(new[] { others[0], element, others[1] });
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        using var query = sourceQuery.ObserveOrderBy(counted => counted.Rank);
        AssertObserves(query, observesElementsDirectly);
        for (var round = 0; round < rounds; ++round)
        {
            var rank = element.Rank == 5 ? 9 : 5;
            Together(() => element.Rank = rank, () => source.Reset(round % 2 == 0 ? new[] { element, others[1], others[0] } : new[] { others[0], element, others[1] }));
            AssertHoldsByRank(source, query, $"in round {round} the ordering does not hold what its source does, ordered, once an element changed as its source was reset");
        }
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    [Timeout(30000)]
    public void AnOrderingDisposedOnAnotherThreadAsAnElementChangesThrowsNothing(bool observesElementsDirectly)
    {
        var element = new SharedChangeRuns.Counted("m", 5);
        var source = new ObservableRangeCollection<SharedChangeRuns.Counted>(new[] { new SharedChangeRuns.Counted("a", 4), element, new SharedChangeRuns.Counted("b", 7) });
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        for (var round = 0; round < rounds; ++round)
        {
            var query = sourceQuery.ObserveOrderBy(counted => counted.Rank);
            AssertObserves(query, observesElementsDirectly);
            var rank = element.Rank == 5 ? 9 : 5;
            Together(query.Dispose, () => element.Rank = rank);
        }
        using var after = sourceQuery.ObserveOrderBy(counted => counted.Rank);
        AssertHoldsByRank(source, after, "an ordering built after others were disposed as an element changed does not hold what its source does, ordered");
    }

    /// <summary>
    /// What an ordering of elements by their rank against a shared rank announces, in order, as the shared rank changes, followed by whether it holds a fault and what it holds
    /// </summary>
    static string SharedAnnouncements(bool observesElementsDirectly, bool dividing, int sharedRank, Action<string, Dictionary<string, SharedChangeRuns.Counted>> onAnnounced, Action<Dictionary<string, SharedChangeRuns.Counted>>? before = null, Action<Dictionary<string, SharedChangeRuns.Counted>, ElementChangeClaims.Claimed>? beforeWithShared = null)
    {
        var shared = new ElementChangeClaims.Claimed(0);
        var byLabel = new Dictionary<string, SharedChangeRuns.Counted>
        {
            ["a"] = new("a", 5),
            ["b"] = new("b", 5),
            ["c"] = new("c", 5),
            ["d"] = new("d", 5),
            ["e"] = new("e", 20)
        };
        var source = new ObservableRangeCollection<SharedChangeRuns.Counted>(byLabel.Values);
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        using var query = dividing ? sourceQuery.ObserveOrderBy(counted => 10 / (counted.Rank - shared.Rank)) : sourceQuery.ObserveOrderBy(counted => counted.Rank > shared.Rank ? 0 : 1);
        AssertObserves(query, observesElementsDirectly);
        var log = new List<string>();
        query.CollectionChanged += (_, e) =>
        {
            var announced = Describe(e, item => item is SharedChangeRuns.Counted counted ? counted.Label : $"{item}");
            log.Add(announced);
            onAnnounced(announced, byLabel);
        };
        before?.Invoke(byLabel);
        beforeWithShared?.Invoke(byLabel, shared);
        shared.Rank = sharedRank;
        log.Add(query.OperationFault is null ? "no fault" : "fault");
        log.Add(string.Join(",", query.Select(counted => counted.Label)));
        return string.Join(" ", log);
    }

    static Action<string, Dictionary<string, SharedChangeRuns.Counted>> OnAnnouncement(int number, Action<Dictionary<string, SharedChangeRuns.Counted>> act)
    {
        var seen = 0;
        return (_, byLabel) =>
        {
            if (++seen == number)
                act(byLabel);
        };
    }

    [TestMethod]
    public void AnOrderingsSharedChangeWhereAHandlerChangesALaterPlaceLeavingItsKeyAsTheChangeMadeItIsAnnouncedAndTiedAsAnOrderingObservingEachKeyAnnouncesAndTiesIt() =>
        AssertAlike(direct => SharedAnnouncements(direct, false, 6, OnAnnouncement(1, byLabel => byLabel["d"].Rank = 4)));

    [TestMethod]
    public void AnOrderingsSharedChangeWhereAHandlerKeepsALaterPlacesKeyAfterAll() =>
        AssertAlike(direct => SharedAnnouncements(direct, false, 6, OnAnnouncement(1, byLabel => byLabel["d"].Rank = 10)));

    [TestMethod]
    public void AnOrderingsSharedChangeWhereAHandlerGivesAWaitingPlaceAFault() =>
        AssertAlike(direct => SharedAnnouncements(direct, true, 4, OnAnnouncement(1, byLabel => byLabel["d"].Rank = 4)));

    [TestMethod]
    public void AnOrderingsSharedChangeWhereAHandlerChangesAPlaceWhoseTurnHasPassed() =>
        AssertAlike(direct => SharedAnnouncements(direct, false, 6, OnAnnouncement(3, byLabel => byLabel["a"].Rank = 10)));

    [TestMethod]
    public void AnOrderingsSharedChangeWhereAHandlerChangesAPlaceTheChangeLeftAsItWas() =>
        AssertAlike(direct => SharedAnnouncements(direct, false, 6, OnAnnouncement(1, byLabel => byLabel["e"].Rank = 1)));

    [TestMethod]
    public void AnOrderingsSharedChangeWhereAGetterChangesALaterPlaceTheChangeLeavesAsItWas() =>
        AssertAlike(direct => SharedAnnouncements(direct, false, 6, (_, _) => { }, byLabel => byLabel["b"].OnNextRankRead(() => byLabel["e"].Rank = 1)));

    [TestMethod]
    public void AnOrderingsSharedChangeWhereAGetterChangesALaterPlace() =>
        AssertAlike(direct => SharedAnnouncements(direct, false, 6, (_, _) => { }, byLabel => byLabel["b"].OnNextRankRead(() => byLabel["d"].Rank = 10)));

    [TestMethod]
    public void AnOrderingsSharedChangeWhereAHandlerChangesTwoLaterPlacesLeavingTheirKeysAsTheChangeMadeThem() =>
        AssertAlike(direct => SharedAnnouncements(direct, false, 6, OnAnnouncement(1, byLabel =>
        {
            byLabel["d"].Rank = 4;
            byLabel["b"].Rank = 3;
        })));

    [TestMethod]
    public void AnOrderingsSharedChangeWhereAHandlerGivesALaterPlaceAThirdKey() =>
        AssertAlike(direct => SharedAnnouncements(direct, true, 4, OnAnnouncement(1, byLabel => byLabel["c"].Rank = 2)));

    [TestMethod]
    public void AnOrderingsSharedChangeWhereAHandlerGivesALaterPlaceBackTheKeyItHad() =>
        AssertAlike(direct => SharedAnnouncements(direct, false, 6, OnAnnouncement(1, byLabel => byLabel["c"].Rank = 10)));

    [TestMethod]
    public void AnOrderingsSharedChangeWhereAGetterGivesAnEarlierPlaceItsChangeMovedBackTheKeyItHad() =>
        AssertAlike(direct => SharedAnnouncements(direct, false, 6, (_, _) => { }, byLabel => byLabel["c"].OnNextRankRead(() => byLabel["a"].Rank = 10)));

    /// <summary>
    /// What an ordering by the length of an element's label and then by its rank against a shared rank announces, in order, as the shared rank changes and a handler of the first announcement acts, followed by whether it holds a fault and what it holds
    /// </summary>
    static string SecondKeyAnnouncements(bool observesElementsDirectly, Action<Dictionary<string, SharedChangeRuns.Counted>, ObservableRangeCollection<SharedChangeRuns.Counted>> onFirst)
    {
        var shared = new ElementChangeClaims.Claimed(0);
        var byLabel = new[] { ("a", 5), ("b", 5), ("c", 5), ("d", 5), ("e", 20), ("f", 5) }.Select(pair => new SharedChangeRuns.Counted(pair.Item1, pair.Item2)).ToDictionary(counted => counted.Label);
        var source = new ObservableRangeCollection<SharedChangeRuns.Counted>(byLabel.Values.Take(5));
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        using var query = sourceQuery.ObserveOrderBy((counted => counted.Label.Length, false), (counted => counted.Rank > shared.Rank ? 0 : 1, false));
        AssertObserves(query, observesElementsDirectly);
        var log = new List<string>();
        var done = false;
        query.CollectionChanged += (_, e) =>
        {
            log.Add(Describe(e, item => item is SharedChangeRuns.Counted counted ? counted.Label : $"{item}"));
            if (!done)
            {
                done = true;
                onFirst(byLabel, source);
            }
        };
        shared.Rank = 6;
        log.Add(query.OperationFault is null ? "no fault" : "fault");
        log.Add(string.Join(",", query.Select(counted => counted.Label)));
        return string.Join(" ", log);
    }

    [TestMethod]
    public void AnOrderingsSharedChangeOfItsSecondKeyWhereAHandlerChangesALaterPlaceLeavingItsKeyAsTheChangeMadeIt() =>
        AssertAlike(direct => SecondKeyAnnouncements(direct, (byLabel, _) => byLabel["d"].Rank = 4));

    [TestMethod]
    public void AnOrderingsSharedChangeWhereAHandlerRemovesALaterPlace() =>
        AssertAlike(direct => SecondKeyAnnouncements(direct, (byLabel, source) => source.Remove(byLabel["c"])));

    [TestMethod]
    public void AnOrderingsSharedChangeWhereAHandlerAddsAnElement() =>
        AssertAlike(direct => SecondKeyAnnouncements(direct, (byLabel, source) => source.Add(byLabel["f"])));

    [TestMethod]
    public void AnOrderingsSharedChangeWhereAHandlerRemovesALaterPlaceAndAddsItBack() =>
        AssertAlike(direct => SecondKeyAnnouncements(direct, (byLabel, source) =>
        {
            source.Remove(byLabel["c"]);
            source.Add(byLabel["c"]);
        }));

    /// <summary>
    /// What an ordering by an element's rank where a shared value is set, and by nothing of it otherwise, announces as the shared value comes to be set and then as an element's rank changes, followed by what it holds
    /// </summary>
    static string OperandAnnouncements(bool observesElementsDirectly)
    {
        var shared = new ElementChangeClaims.Claimed(0);
        var byLabel = new[] { ("a", 5), ("b", 3), ("c", 7) }.Select(pair => new SharedChangeRuns.Counted(pair.Item1, pair.Item2)).ToDictionary(counted => counted.Label);
        var source = new ObservableRangeCollection<SharedChangeRuns.Counted>(byLabel.Values);
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        using var query = sourceQuery.ObserveOrderBy(counted => shared.Other > 0 ? counted.Rank : 0);
        AssertObserves(query, observesElementsDirectly);
        var log = new List<string>();
        query.CollectionChanged += (_, e) =>
            log.Add(Describe(e, item => item is SharedChangeRuns.Counted counted ? counted.Label : $"{item}"));
        shared.Other = 1;
        log.Add(string.Join(",", query.Select(counted => counted.Label)));
        byLabel["a"].Rank = 9;
        log.Add(string.Join(",", query.Select(counted => counted.Label)));
        byLabel["c"].Rank = 1;
        log.Add(string.Join(",", query.Select(counted => counted.Label)));
        return string.Join(" ", log);
    }

    [TestMethod]
    public void AnOrderingsChangeOfAMemberItsKeyCameToReadInAnOperandAsWhatItSharesChangedIsAnnouncedAsAnOrderingObservingEachKeyAnnouncesIt() =>
        AssertAlike(OperandAnnouncements);

    [TestMethod]
    public void AnOrderingsSharedChangeWhereAGetterChangesWhatItsKeySharesAgain() =>
        AssertAlike(direct => SharedAnnouncements(direct, false, 6, (_, _) => { }, beforeWithShared: (byLabel, shared) => byLabel["b"].OnNextRankRead(() => shared.Rank = 7)));

    /// <summary>
    /// An element whose rank is stored and announced with no fence between, as an ordinary property is
    /// </summary>
    public sealed class Plain(int rank) :
        INotifyPropertyChanged
    {
        int rank = rank;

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

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    [Timeout(60000)]
    public void AnOrderingsChangeOfAnElementStoredWithNoFenceRacingItsLeavingAndComingBackLosesNeither(bool observesElementsDirectly)
    {
        var element = new Plain(5);
        var source = new ObservableRangeCollection<Plain>(new[] { new Plain(4), element, new Plain(7) });
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        using var query = sourceQuery.ObserveOrderBy(plain => plain.Rank);
        AssertObserves(query, observesElementsDirectly);
        for (var round = 0; round < rounds * 5; ++round)
        {
            var rank = element.Rank == 5 ? 9 : 5;
            Together(() => element.Rank = rank, () =>
            {
                source.Remove(element);
                source.Add(element);
            });
            var held = query.ToList();
            CollectionAssert.AreEquivalent(source.ToList(), held, $"in round {round} the ordering does not hold what its source does");
            CollectionAssert.AreEqual(source.Select(plain => plain.Rank).OrderBy(r => r).ToList(), held.Select(plain => plain.Rank).ToList(), $"in round {round} the ordering does not hold its elements ordered by their ranks as they are, once an element stored with no fence changed as it left and came back");
        }
    }

    /// <summary>
    /// What an ordering of elements by their rank against a shared rank announces as the shared rank changes and a handler of the first announcement adds an element and changes the shared rank again, followed by what it holds
    /// </summary>
    static string AddedThenSharedAnnouncements(bool observesElementsDirectly)
    {
        var f = new SharedChangeRuns.Counted("f", 7);
        AddedOrArrived(observesElementsDirectly, (source, shared) =>
        {
            var done = false;
            return () =>
            {
                if (done)
                    return;
                done = true;
                source.Add(f);
                shared.Rank = 8;
            };
        }, null, out var announced);
        return announced;
    }

    /// <summary>
    /// What an ordering of elements by their rank against a shared rank announces as the shared rank changes, after a and c have left, while a getter read for b adds g and then h, both tied with the elements around them, and changes the shared rank again, followed by what it holds
    /// </summary>
    static string ArrivedWithinTheTakeAnnouncements(bool observesElementsDirectly)
    {
        AddedOrArrived(observesElementsDirectly, null, (source, shared, byLabel) =>
        {
            source.Remove(byLabel["a"]);
            source.Remove(byLabel["c"]);
            byLabel["b"].OnNextRankRead(() =>
            {
                source.Add(new SharedChangeRuns.Counted("g", 7));
                source.Add(new SharedChangeRuns.Counted("h", 7));
                shared.Rank = 8;
            });
        }, out var announced);
        return announced;
    }

    static void AddedOrArrived(bool observesElementsDirectly, Func<ObservableRangeCollection<SharedChangeRuns.Counted>, ElementChangeClaims.Claimed, Action>? onAnnounced, Action<ObservableRangeCollection<SharedChangeRuns.Counted>, ElementChangeClaims.Claimed, Dictionary<string, SharedChangeRuns.Counted>>? before, out string announced)
    {
        var shared = new ElementChangeClaims.Claimed(0);
        var byLabel = new[] { ("a", 5), ("b", 5), ("c", 5), ("d", 5), ("e", 20) }.Select(pair => new SharedChangeRuns.Counted(pair.Item1, pair.Item2)).ToDictionary(counted => counted.Label);
        var source = new ObservableRangeCollection<SharedChangeRuns.Counted>(byLabel.Values);
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        using var query = sourceQuery.ObserveOrderBy(counted => counted.Rank > shared.Rank ? 0 : 1);
        AssertObserves(query, observesElementsDirectly);
        before?.Invoke(source, shared, byLabel);
        var log = new List<string>();
        var act = onAnnounced?.Invoke(source, shared);
        query.CollectionChanged += (_, e) =>
        {
            log.Add(Describe(e, item => item is SharedChangeRuns.Counted counted ? counted.Label : $"{item}"));
            act?.Invoke();
        };
        shared.Rank = 6;
        log.Add(string.Join(",", query.Select(counted => counted.Label)));
        announced = string.Join(" ", log);
    }

    [TestMethod]
    [DataRow(false, "Move 0>4 [a]>[a] Add -1>4 []>[f] Move 0>3 [b]>[b] Move 0>2 [c]>[c] Move 0>1 [d]>[d] e,d,c,b,f,a")]
    [DataRow(true, "Move 0>4 [a]>[a] Add -1>4 []>[f] Move 0>4 [b]>[b] Move 0>3 [c]>[c] Move 0>2 [d]>[d] e,f,d,c,b,a")]
    public void AnOrderingsSharedChangeWhereAHandlerAddsAnElementAndChangesWhatTheKeySharesAgainIsOrderedByWhatTheTakeSeesAtItsTurnAsCodeOutsideTheQuerysOwnSequenceChangingStateInTheSamePropagationIs(bool observesElementsDirectly, string announced) =>
        Assert.AreEqual(announced, AddedThenSharedAnnouncements(observesElementsDirectly), "a handler's addition and change of what the key shares within a shared change was not ordered as the exception for code outside the query's own sequence orders it");

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void AnOrderingHoldsTheKeysItsElementsHaveOnceAGetterAddsElementsAndChangesWhatTheKeySharesAgainWithinASharedChange(bool observesElementsDirectly)
    {
        var shared = new ElementChangeClaims.Claimed(0);
        var byLabel = new[] { ("a", 5), ("b", 5), ("c", 5), ("d", 5), ("e", 20) }.Select(pair => new SharedChangeRuns.Counted(pair.Item1, pair.Item2)).ToDictionary(counted => counted.Label);
        var source = new ObservableRangeCollection<SharedChangeRuns.Counted>(byLabel.Values);
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        using var query = sourceQuery.ObserveOrderBy(counted => counted.Rank > shared.Rank ? 0 : 1);
        AssertObserves(query, observesElementsDirectly);
        source.Remove(byLabel["a"]);
        source.Remove(byLabel["c"]);
        byLabel["b"].OnNextRankRead(() =>
        {
            source.Add(new SharedChangeRuns.Counted("g", 7));
            source.Add(new SharedChangeRuns.Counted("h", 7));
            shared.Rank = 8;
        });
        shared.Rank = 6;
        var built = query.GetType().GetField("query", BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(query) ?? query;
        var entries = (IEnumerable)built.GetType().GetField("entries", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(built)!;
        var held = new List<string>();
        foreach (var pair in entries)
        {
            var entry = pair.GetType().GetProperty("Value")!.GetValue(pair)!;
            var firstKey = entry.GetType().GetField("FirstKey", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(entry)!;
            var comparable = firstKey.GetType().GetField("Comparable", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(firstKey);
            var element = (SharedChangeRuns.Counted)entry.GetType().GetField("Element", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(entry)!;
            held.Add($"{element.Label}:{comparable}");
        }
        held.Sort(StringComparer.Ordinal);
        Assert.AreEqual("b:1 d:1 e:0 g:1 h:1", string.Join(" ", held), "the ordering holds keys its elements do not have");
        CollectionAssert.AreEqual(query.Select(counted => counted.Rank > shared.Rank ? 0 : 1).OrderBy(key => key).ToList(), query.Select(counted => counted.Rank > shared.Rank ? 0 : 1).ToList(), "the ordering does not hold its elements in the order of their keys");
    }

    [TestMethod]
    [DataRow(false, "Add -1>3 []>[g] Add -1>4 []>[h] Move 3>4 [g]>[g] Move 0>2 [b]>[b] Move 0>1 [d]>[d] e,d,b,h,g")]
    [DataRow(true, "Add -1>3 []>[g] Add -1>4 []>[h] Move 0>4 [b]>[b] Move 0>3 [d]>[d] e,g,h,d,b")]
    public void AnOrderingsSharedChangeWhereAGetterAddsElementsAndChangesWhatTheKeySharesAgainIsOrderedByWhatTheTakeSeesAtItsTurnAsCodeOutsideTheQuerysOwnSequenceChangingStateInTheSamePropagationIs(bool observesElementsDirectly, string announced) =>
        Assert.AreEqual(announced, ArrivedWithinTheTakeAnnouncements(observesElementsDirectly), "a getter's additions and change of what the key shares within a shared change were not ordered as the exception for code outside the query's own sequence orders them");

    /// <summary>
    /// Replays every announcement of an ordering of elements by their rank against a shared rank into a plain list from its construction, through what <paramref name="before"/> does and the shared rank changing with a handler of each announcement doing what <paramref name="onAnnounced"/> gives, writes what was announced, and asserts the list holds what the ordering does
    /// </summary>
    static void AssertMirrored(bool observesElementsDirectly, string scenario, Func<ObservableRangeCollection<SharedChangeRuns.Counted>, ElementChangeClaims.Claimed, Action>? onAnnounced, Action<ObservableRangeCollection<SharedChangeRuns.Counted>, ElementChangeClaims.Claimed, Dictionary<string, SharedChangeRuns.Counted>>? before)
    {
        var shared = new ElementChangeClaims.Claimed(0);
        var byLabel = new[] { ("a", 5), ("b", 5), ("c", 5), ("d", 5), ("e", 20) }.Select(pair => new SharedChangeRuns.Counted(pair.Item1, pair.Item2)).ToDictionary(counted => counted.Label);
        var source = new ObservableRangeCollection<SharedChangeRuns.Counted>(byLabel.Values);
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        using var query = sourceQuery.ObserveOrderBy(counted => counted.Rank > shared.Rank ? 0 : 1);
        AssertObserves(query, observesElementsDirectly);
        var mirror = new AnnouncementMirror<SharedChangeRuns.Counted>(query, counted => counted.Label);
        var log = new List<string>();
        var act = onAnnounced?.Invoke(source, shared);
        query.CollectionChanged += (_, e) =>
        {
            mirror.Apply(e, query);
            log.Add(Describe(e, item => item is SharedChangeRuns.Counted counted ? counted.Label : $"{item}"));
            act?.Invoke();
        };
        before?.Invoke(source, shared, byLabel);
        shared.Rank = 6;
        var held = string.Join(",", query.Select(counted => counted.Label));
        var announced = string.Join(" ", log);
        Console.WriteLine($"{scenario}, {(observesElementsDirectly ? "observing elements directly" : "by an observation of each key")}: {announced} => held {held}, mirror {mirror.Held}");
        Assert.IsNull(mirror.Divergence, $"{scenario}: the announcements disagreed with what a mirror of them held: {mirror.Divergence}; announced {announced}");
        Assert.AreEqual(held, mirror.Held, $"{scenario}: a mirror of the announcements does not hold what the ordering does; announced {announced}");
        CollectionAssert.AreEqual(query.ToList(), mirror.Items, $"{scenario}: a mirror of the announcements does not hold the elements the ordering does");
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AMirrorOfAnOrderingsAnnouncementsHoldsWhatItDoesOnceAHandlerAddsAnElementAndChangesWhatTheKeySharesAgainWithinASharedChange(bool observesElementsDirectly) =>
        AssertMirrored(observesElementsDirectly, "a handler adds f and changes the shared rank again", (source, shared) =>
        {
            var f = new SharedChangeRuns.Counted("f", 7);
            var done = false;
            return () =>
            {
                if (done)
                    return;
                done = true;
                source.Add(f);
                shared.Rank = 8;
            };
        }, null);

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AMirrorOfAnOrderingsAnnouncementsHoldsWhatItDoesOnceAGetterAddsElementsAndChangesWhatTheKeySharesAgainWithinASharedChange(bool observesElementsDirectly) =>
        AssertMirrored(observesElementsDirectly, "a getter adds g and h and changes the shared rank again", null, (source, shared, byLabel) =>
        {
            source.Remove(byLabel["a"]);
            source.Remove(byLabel["c"]);
            byLabel["b"].OnNextRankRead(() =>
            {
                source.Add(new SharedChangeRuns.Counted("g", 7));
                source.Add(new SharedChangeRuns.Counted("h", 7));
                shared.Rank = 8;
            });
        });
}
