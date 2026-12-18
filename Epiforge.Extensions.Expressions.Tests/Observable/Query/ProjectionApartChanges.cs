namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// A projection whose selector reaches beyond its element, so that each element is observed apart, given changes of what it reaches, of its elements and of its source, on one thread or several, whether it observes its elements itself or builds an observation of each
/// </summary>
[TestClass]
public class ProjectionApartChanges
{
    /// <summary>
    /// A team people belong to, whose rank their projection reads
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
    }

    static readonly TimeSpan patience = TimeSpan.FromSeconds(10);
    const int rounds = 200;

    static void AssertHolds(ObservableRangeCollection<ElementChangeClaims.Claimed> source, IObservableCollectionQuery<int> query, string message)
    {
        CollectionAssert.AreEqual(source.Select(claimed => claimed.Rank - claimed.Partner!.Rank).ToList(), query.ToList(), message);
        Assert.IsNull(query.OperationFault, message);
    }

    static IObservableCollectionQuery<int> Projected(IObservableCollectionQuery<ElementChangeClaims.Claimed> sourceQuery) =>
        sourceQuery.ObserveSelect(claimed => claimed.Rank - claimed.Partner!.Rank);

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
    public void AChangeOfWhatAnElementReachesIsProjected(bool observesElementsDirectly)
    {
        var shared = new ElementChangeClaims.Claimed(3);
        var source = new ObservableRangeCollection<ElementChangeClaims.Claimed>(new[] { Partnered(5, shared), Partnered(2, shared), Partnered(7, new ElementChangeClaims.Claimed(0)) });
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        using var query = Projected(sourceQuery);
        ElementObservation.AssertObserves(query, observesElementsDirectly);
        shared.Rank = 6;
        AssertHolds(source, query, "the projection did not take a change of what its elements reach");
        shared.Rank = 1;
        AssertHolds(source, query, "the projection did not take a second change of what its elements reach");
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void AFaultAChangeOfWhatAnElementReachesEndsIsCleared(bool observesElementsDirectly)
    {
        var element = new ElementChangeClaims.Claimed(5);
        var source = new ObservableRangeCollection<ElementChangeClaims.Claimed>(new[] { element, Partnered(1, new ElementChangeClaims.Claimed(0)) });
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        using var query = Projected(sourceQuery);
        ElementObservation.AssertObserves(query, observesElementsDirectly);
        Assert.IsNotNull(query.OperationFault, "the projection held no fault for an element whose partner it could not read");
        element.Partner = new ElementChangeClaims.Claimed(9);
        AssertHolds(source, query, "the projection kept a fault a change of what the element reaches ended");
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void AFaultAChangeOfWhatAnElementReachesBeginsIsHeldAndReplacesTheResult(bool observesElementsDirectly)
    {
        var partner = new ElementChangeClaims.Claimed(3);
        var element = Partnered(5, partner);
        var source = new ObservableRangeCollection<ElementChangeClaims.Claimed>(new[] { element, Partnered(1, new ElementChangeClaims.Claimed(0)) });
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        using var query = Projected(sourceQuery);
        ElementObservation.AssertObserves(query, observesElementsDirectly);
        var log = new List<string>();
        query.CollectionChanged += (_, e) =>
            log.Add($"{e.Action} {e.OldStartingIndex}>{e.NewStartingIndex} [{string.Join(",", e.OldItems?.Cast<int>() ?? [])}]>[{string.Join(",", e.NewItems?.Cast<int>() ?? [])}]");
        element.Partner = null;
        Assert.IsNotNull(query.OperationFault, "the projection held no fault for an element whose partner it could no longer read");
        Assert.AreEqual("Replace 0>0 [2]>[0]", string.Join(" ", log), "the projection did not replace the result of an element it came to fault for with its type's default");
        element.Partner = partner;
        AssertHolds(source, query, "the projection kept a fault a change of what the element reaches ended");
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void AChangeOfWhatOneElementReachesDoesNotWaitForAnotherThreadEvaluatingForAnother(bool observesElementsDirectly)
    {
        var heldPartner = new ElementChangeClaims.Claimed(3);
        var changingPartner = new ElementChangeClaims.Claimed(3);
        var source = new ObservableRangeCollection<ElementChangeClaims.Claimed>(new[] { Partnered(5, heldPartner), Partnered(5, changingPartner) });
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        using var query = Projected(sourceQuery);
        ElementObservation.AssertObserves(query, observesElementsDirectly);
        heldPartner.ArmRank();
        var holding = OnAnotherThread(() => heldPartner.Rank = 6);
        Assert.IsTrue(heldPartner.ReadingRank.Wait(patience), "the change of what one element reaches was never evaluated");
        try
        {
            Assert.IsTrue(OnAnotherThread(() => changingPartner.Rank = 8).Wait(TimeSpan.FromSeconds(5)), "a change of what one element reaches waited for another thread evaluating for another element");
        }
        finally
        {
            heldPartner.ReleasedRank.Set();
            Assert.IsTrue(holding.Wait(patience), "the held change never finished");
        }
        AssertHolds(source, query, "the projection does not hold what its source does once both changes were taken");
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    [Timeout(30000)]
    public void AChangeOfWhatAnElementReachesRacingAChangeOfTheElementLosesNeither(bool observesElementsDirectly)
    {
        var partner = new ElementChangeClaims.Claimed(3);
        var element = Partnered(5, partner);
        var source = new ObservableRangeCollection<ElementChangeClaims.Claimed>(new[] { element, Partnered(7, partner) });
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        using var query = Projected(sourceQuery);
        ElementObservation.AssertObserves(query, observesElementsDirectly);
        for (var round = 0; round < rounds; ++round)
        {
            var partnerRank = partner.Rank == 3 ? 6 : 3;
            var rank = element.Rank == 5 ? 4 : 5;
            Together(() => partner.Rank = partnerRank, () => element.Rank = rank);
            AssertHolds(source, query, $"in round {round} the projection does not hold what its source does once what an element reaches and the element changed at once");
        }
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    [Timeout(30000)]
    public void ChangesOfWhatAnElementReachesOnTwoThreadsLeaveTheLaterReading(bool observesElementsDirectly)
    {
        var first = new ElementChangeClaims.Claimed(3);
        var second = new ElementChangeClaims.Claimed(3);
        var element = Partnered(5, first);
        var source = new ObservableRangeCollection<ElementChangeClaims.Claimed>(new[] { element, Partnered(7, second) });
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        using var query = Projected(sourceQuery);
        ElementObservation.AssertObserves(query, observesElementsDirectly);
        for (var round = 0; round < rounds; ++round)
        {
            var firstRank = first.Rank == 3 ? 6 : 3;
            Together(() => first.Rank = firstRank, () => element.Partner = element.Partner == first ? second : first);
            AssertHolds(source, query, $"in round {round} the projection does not hold what its source does once what an element reaches changed on two threads");
        }
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    [Timeout(30000)]
    public void AChangeOfWhatAnElementReachesAsItsPlaceLeavesAndComesBackIsTaken(bool observesElementsDirectly)
    {
        var partner = new ElementChangeClaims.Claimed(3);
        var element = Partnered(5, partner);
        var source = new ObservableRangeCollection<ElementChangeClaims.Claimed>(new[] { element, Partnered(7, new ElementChangeClaims.Claimed(0)) });
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        using var query = Projected(sourceQuery);
        ElementObservation.AssertObserves(query, observesElementsDirectly);
        for (var round = 0; round < rounds; ++round)
        {
            var partnerRank = partner.Rank == 3 ? 6 : 3;
            Together(() => partner.Rank = partnerRank, () =>
            {
                source.Remove(element);
                source.Add(element);
            });
            AssertHolds(source, query, $"in round {round} the projection does not hold what its source does once an element left and came back as what it reaches changed");
        }
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    [Timeout(60000)]
    public void AChangeOfWhatElementsReachRacingAChangeOfWhatTheSelectorSharesLosesNeither(bool observesElementsDirectly)
    {
        var shared = new ElementChangeClaims.Claimed(0);
        var partner = new ElementChangeClaims.Claimed(3);
        var source = new ObservableRangeCollection<ElementChangeClaims.Claimed>(Enumerable.Range(0, 64).Select(i => Partnered(i, partner)));
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        using var query = sourceQuery.ObserveSelect(claimed => claimed.Rank - claimed.Partner!.Rank + shared.Rank);
        ElementObservation.AssertObserves(query, observesElementsDirectly);
        for (var round = 0; round < rounds * 5; ++round)
        {
            var sharedRank = shared.Rank == 0 ? 100 : 0;
            var partnerRank = partner.Rank == 3 ? 6 : 3;
            Together(() => shared.Rank = sharedRank, () => partner.Rank = partnerRank);
            CollectionAssert.AreEqual(source.Select(claimed => claimed.Rank - claimed.Partner!.Rank + shared.Rank).ToList(), query.ToList(), $"in round {round} the projection does not hold what its source does once what its elements reach and what its selector shares changed at once");
            Assert.IsNull(query.OperationFault, $"in round {round} the projection holds a fault");
        }
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    [Timeout(60000)]
    public void AChangeOfWhatElementsReachAndBackRacingAChangeOfWhatTheSelectorSharesEndsAsTheSourceIs(bool observesElementsDirectly)
    {
        var shared = new ElementChangeClaims.Claimed(0);
        var partner = new ElementChangeClaims.Claimed(3);
        var source = new ObservableRangeCollection<ElementChangeClaims.Claimed>(Enumerable.Range(0, 64).Select(i => Partnered(i, partner)));
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        using var query = sourceQuery.ObserveSelect(claimed => claimed.Rank - claimed.Partner!.Rank + shared.Rank);
        ElementObservation.AssertObserves(query, observesElementsDirectly);
        for (var round = 0; round < rounds * 5; ++round)
        {
            var sharedRank = shared.Rank == 0 ? 100 : 0;
            Together(() => shared.Rank = sharedRank, () =>
            {
                for (var i = 0; i < 8; ++i)
                {
                    partner.Rank = 6;
                    partner.Rank = 3;
                }
            });
            CollectionAssert.AreEqual(source.Select(claimed => claimed.Rank - claimed.Partner!.Rank + shared.Rank).ToList(), query.ToList(), $"in round {round} the projection does not hold what its source does once what its elements reach changed and changed back as what its selector shares changed");
            Assert.IsNull(query.OperationFault, $"in round {round} the projection holds a fault");
        }
    }

    static void AssertAlike(Func<bool, string> announcements) =>
        Assert.AreEqual(announcements(false), announcements(true), "observing its elements itself, the projection did not announce what one observing each element announces, in its order");

    static void AssertAlike(string? announcedDirectly, Func<bool, string> announcements)
    {
        if (announcedDirectly is null)
        {
            AssertAlike(announcements);
            return;
        }
        announcements(false);
        Assert.AreEqual(announcedDirectly, announcements(true), "observing its elements itself, the projection did not announce, in its order, what it announces taking each change at its turn");
    }

    static Action<string, Dictionary<string, Person>> Once(string announcement, Action<Dictionary<string, Person>> act)
    {
        var done = false;
        return (announced, byLabel) =>
        {
            if (!done && announced == announcement)
            {
                done = true;
                act(byLabel);
            }
        };
    }

    /// <summary>
    /// What a projection of people to whether their team's rank and their own pass a bar announces, in order, as the first team's rank changes, followed by whether it holds a fault and what it holds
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
        byLabel["q"] = new("q", 0, second);
        var source = new ObservableRangeCollection<Person>(new[] { byLabel["p0"], byLabel["p1"], byLabel["p2"], byLabel["p3"], byLabel["p4"] });
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        using var query = sourceQuery.ObserveSelect(person => $"{person.Label}:{(person.Team!.Rank + person.Rank > 6 ? 1 : 0)}");
        ElementObservation.AssertObserves(query, observesElementsDirectly);
        var log = new List<string>();
        query.CollectionChanged += (_, e) =>
        {
            var announced = $"{e.Action} {e.OldStartingIndex}>{e.NewStartingIndex} [{string.Join(",", e.OldItems?.Cast<string?>() ?? [])}]>[{string.Join(",", e.NewItems?.Cast<string?>() ?? [])}]";
            log.Add(announced);
            onAnnounced(announced, byLabel);
        };
        before?.Invoke(byLabel);
        byLabel["q"].Team = first;
        first.Rank = 0;
        log.Add(query.OperationFault is null ? "no fault" : "fault");
        log.Add(string.Join(",", query.Select(result => result ?? "none")));
        return string.Join(" ", log);
    }

    [TestMethod]
    public void ATargetChangeWhereAHandlerChangesALaterReaderLeavingItsResultAsTheChangeMadeItIsProjectedAlike() =>
        AssertAlike(direct => TeamAnnouncements(direct, Once("Replace 0>0 [p0:1]>[p0:0]", byLabel => byLabel["p2"].Rank = 4)));

    [TestMethod]
    public void ATargetChangeWhereAHandlerMovesALaterReaderToAnotherTeamIsProjectedAlike() =>
        AssertAlike(direct => TeamAnnouncements(direct, Once("Replace 0>0 [p0:1]>[p0:0]", byLabel => byLabel["p2"].Team = byLabel["p4"].Team)));

    [TestMethod]
    public void ATargetChangeWhereAHandlerGivesAWaitingReaderAFaultIsProjectedAlike() =>
        AssertAlike("Replace 0>0 [p0:1]>[p0:0] Replace 1>1 [p1:1]>[p1:0] Replace 2>2 [p2:1]>[] Replace 3>3 [p3:1]>[p3:0] fault p0:0,p1:0,none,p3:0,p4:1", direct => TeamAnnouncements(direct, Once("Replace 0>0 [p0:1]>[p0:0]", byLabel => byLabel["p2"].Team = null)));

    [TestMethod]
    public void ATargetChangeWhereAHandlerMakesAWaitingReaderKeepItsResultAfterAllIsProjectedAlike() =>
        AssertAlike(direct => TeamAnnouncements(direct, Once("Replace 0>0 [p0:1]>[p0:0]", byLabel => byLabel["p2"].Rank = 10)));

    [TestMethod]
    public void ATargetChangeWhereAHandlerChangesAReaderTheChangeLeftAsItWasIsProjectedAlike() =>
        AssertAlike("Replace 0>0 [p0:1]>[p0:0] Replace 1>1 [p1:1]>[p1:0] Replace 2>2 [p2:1]>[p2:0] Replace 3>3 [p3:1]>[p3:0] Replace 4>4 [p4:1]>[p4:0] no fault p0:0,p1:0,p2:0,p3:0,p4:0", direct => TeamAnnouncements(direct, Once("Replace 0>0 [p0:1]>[p0:0]", byLabel => byLabel["p4"].Rank = 0)));

    [TestMethod]
    public void ATargetChangeWhereAHandlerChangesAReaderWhoseTurnHasPassedIsProjectedAlike() =>
        AssertAlike("Replace 0>0 [p0:1]>[p0:0] Replace 1>1 [p1:1]>[p1:0] Replace 2>2 [p2:1]>[p2:0] Replace 3>3 [p3:1]>[p3:0] Replace 0>0 [p0:0]>[p0:1] no fault p0:1,p1:0,p2:0,p3:0,p4:1", direct => TeamAnnouncements(direct, Once("Replace 2>2 [p2:1]>[p2:0]", byLabel => byLabel["p0"].Rank = 10)));

    [TestMethod]
    public void ATargetChangeWhereAGetterChangesAReaderItLeftAsItWasIsProjectedAlike() =>
        AssertAlike("Replace 0>0 [p0:1]>[p0:0] Replace 1>1 [p1:1]>[p1:0] Replace 2>2 [p2:1]>[p2:0] Replace 3>3 [p3:1]>[p3:0] Replace 4>4 [p4:1]>[p4:0] no fault p0:0,p1:0,p2:0,p3:0,p4:0", direct => TeamAnnouncements(direct, (_, _) => { }, byLabel => byLabel["p1"].OnNextRankRead(() => byLabel["p4"].Rank = 0)));

    [TestMethod]
    public void ATargetChangeWhereAGetterChangesALaterReaderIsProjectedAlike() =>
        AssertAlike(direct => TeamAnnouncements(direct, (_, _) => { }, byLabel => byLabel["p1"].OnNextRankRead(() => byLabel["p3"].Rank = 10)));
}
