namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// The changes a change of an object elements reach, or a change of what a projection or an ordering shares, announces where a handler or a getter changes an element meanwhile, compared between a query observing its elements itself and one building an observation of each
/// </summary>
[TestClass]
public class ParityInventoryRows
{
    /// <summary>
    /// A team people belong to, whose rank they are filtered by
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

    static void AssertAlike(Func<bool, string> announcements) =>
        Assert.AreEqual(announcements(false), announcements(true), "observing its elements itself, the query did not announce what one observing each element announces, in its order");

    static void AssertAlike(string? announcedDirectly, Func<bool, string> announcements)
    {
        if (announcedDirectly is null)
        {
            AssertAlike(announcements);
            return;
        }
        announcements(false);
        Assert.AreEqual(announcedDirectly, announcements(true), "observing its elements itself, the query did not announce, in its order, what it announces taking each change at its turn");
    }

    static Action<string, Dictionary<string, T>> Once<T>(string announcement, Action<Dictionary<string, T>> act)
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
    /// What a filter of people by their team's rank and their own announces, in order, as the first team's rank changes, followed by whether it holds a fault and what it holds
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
        using var query = sourceQuery.ObserveWhere(person => person.Team!.Rank + person.Rank > 6);
        ElementObservation.AssertObserves(query, observesElementsDirectly);
        var log = new List<string>();
        query.CollectionChanged += (_, e) =>
        {
            if (e.OldItems is { } oldItems)
                foreach (Person person in oldItems)
                {
                    log.Add($"-{person.Label}");
                    onAnnounced($"-{person.Label}", byLabel);
                }
            if (e.NewItems is { } newItems)
                foreach (Person person in newItems)
                {
                    log.Add($"+{person.Label}");
                    onAnnounced($"+{person.Label}", byLabel);
                }
        };
        before?.Invoke(byLabel);
        byLabel["q"].Team = first;
        first.Rank = 0;
        log.Add(query.OperationFault is null ? "no fault" : "fault");
        log.Add(string.Join(",", query.Select(person => person.Label)));
        return string.Join(" ", log);
    }

    [TestMethod]
    public void ATargetChangeWhereAHandlerChangesALaterReaderLeavingItsResultAsTheChangeMadeIt() =>
        AssertAlike(direct => TeamAnnouncements(direct, Once<Person>("-p0", byLabel => byLabel["p2"].Rank = 4)));

    [TestMethod]
    public void ATargetChangeWhereAHandlerMovesALaterReaderToAnotherTeam() =>
        AssertAlike(direct => TeamAnnouncements(direct, Once<Person>("-p0", byLabel => byLabel["p2"].Team = byLabel["p4"].Team)));

    [TestMethod]
    public void ATargetChangeWhereAHandlerGivesAWaitingReaderAFault() =>
        AssertAlike("-p0 -p1 -p2 -p3 fault p4", direct => TeamAnnouncements(direct, Once<Person>("-p0", byLabel => byLabel["p2"].Team = null)));

    [TestMethod]
    public void ATargetChangeWhereAHandlerMakesAWaitingReaderStayInAfterAll() =>
        AssertAlike(direct => TeamAnnouncements(direct, Once<Person>("-p0", byLabel => byLabel["p2"].Rank = 10)));

    [TestMethod]
    public void ATargetChangeWhereAHandlerChangesAReaderTheChangeLeftAsItWas() =>
        AssertAlike("-p0 -p1 -p2 -p3 -p4 no fault ", direct => TeamAnnouncements(direct, Once<Person>("-p0", byLabel => byLabel["p4"].Rank = 0)));

    [TestMethod]
    public void ATargetChangeWhereAHandlerChangesAReaderWhoseTurnHasPassed() =>
        AssertAlike("-p0 -p1 -p2 -p3 +p0 no fault p0,p4", direct => TeamAnnouncements(direct, Once<Person>("-p2", byLabel => byLabel["p0"].Rank = 10)));

    [TestMethod]
    public void ATargetChangeWhereAGetterChangesAReaderItLeftAsItWas() =>
        AssertAlike("-p0 -p1 -p2 -p3 -p4 no fault ", direct => TeamAnnouncements(direct, (_, _) => { }, byLabel => byLabel["p1"].OnNextRankRead(() => byLabel["p4"].Rank = 0)));

    [TestMethod]
    public void ATargetChangeWhereAGetterChangesALaterReader() =>
        AssertAlike(direct => TeamAnnouncements(direct, (_, _) => { }, byLabel => byLabel["p1"].OnNextRankRead(() => byLabel["p3"].Rank = 10)));

    /// <summary>
    /// What a projection or an ordering of elements by their rank against a shared rank announces, in order, as the shared rank changes, followed by what it holds
    /// </summary>
    static string SharedAnnouncements(bool observesElementsDirectly, bool order, bool dividing, int sharedRank, Action<string, Dictionary<string, SharedChangeRuns.Counted>> onAnnounced, Action<Dictionary<string, SharedChangeRuns.Counted>>? before = null)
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
        IDisposable query;
        Func<Exception?> operationFault;
        if (order)
        {
            var ordering = dividing ? sourceQuery.ObserveOrderBy(counted => 10 / (counted.Rank - shared.Rank)) : sourceQuery.ObserveOrderBy(counted => counted.Rank > shared.Rank ? 0 : 1);
            var built = ordering.GetType().GetField("query", BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(ordering) ?? ordering;
            Assert.AreEqual(observesElementsDirectly, built.GetType().GetField("keyListeners", BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(built) is not null, "the ordering did not observe its elements as the row asks");
            query = ordering;
            operationFault = () => ordering.OperationFault;
        }
        else
        {
            var projection = dividing ? sourceQuery.ObserveSelect(counted => $"{counted.Label}:{10 / (counted.Rank - shared.Rank)}") : sourceQuery.ObserveSelect(counted => $"{counted.Label}:{(counted.Rank > shared.Rank ? 1 : 0)}");
            ElementObservation.AssertObserves(projection, observesElementsDirectly);
            query = projection;
            operationFault = () => projection.OperationFault;
        }
        string Describe(object? item) =>
            item is SharedChangeRuns.Counted counted ? counted.Label : $"{item}";
        var log = new List<string>();
        ((INotifyCollectionChanged)query).CollectionChanged += (_, e) =>
        {
            var announced = $"{e.Action} {e.OldStartingIndex}>{e.NewStartingIndex} [{string.Join(",", (e.OldItems?.Cast<object?>() ?? []).Select(Describe))}]>[{string.Join(",", (e.NewItems?.Cast<object?>() ?? []).Select(Describe))}]";
            log.Add(announced);
            onAnnounced(announced, byLabel);
        };
        before?.Invoke(byLabel);
        shared.Rank = sharedRank;
        log.Add(operationFault() is null ? "no fault" : "fault");
        log.Add(string.Join(",", ((IEnumerable)query).Cast<object?>().Select(Describe)));
        return string.Join(" ", log);
    }

    static Action<string, Dictionary<string, SharedChangeRuns.Counted>> OnFirst(Action<Dictionary<string, SharedChangeRuns.Counted>> act)
    {
        var done = false;
        return (_, byLabel) =>
        {
            if (!done)
            {
                done = true;
                act(byLabel);
            }
        };
    }

    static Action<string, Dictionary<string, SharedChangeRuns.Counted>> OnThird(Action<Dictionary<string, SharedChangeRuns.Counted>> act)
    {
        var seen = 0;
        return (_, byLabel) =>
        {
            if (++seen == 3)
                act(byLabel);
        };
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ASharedChangeWhereAHandlerChangesALaterPlaceLeavingItsResultAsTheChangeMadeIt(bool order) =>
        AssertAlike(direct => SharedAnnouncements(direct, order, false, 6, OnFirst(byLabel => byLabel["d"].Rank = 4)));

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ASharedChangeWhereAHandlerMakesALaterPlaceStayAfterAll(bool order) =>
        AssertAlike(direct => SharedAnnouncements(direct, order, false, 6, OnFirst(byLabel => byLabel["d"].Rank = 10)));

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ASharedChangeWhereAHandlerGivesAWaitingPlaceAFault(bool order) =>
        AssertAlike(order ? "Move 1>4 [a]>[a] Move 1>4 [b]>[b] Move 1>4 [c]>[c] Remove 1>-1 [d]>[] fault e,a,b,c" : "Replace 0>0 [a:2]>[a:10] Replace 1>1 [b:2]>[b:10] Replace 2>2 [c:2]>[c:10] Replace 3>3 [d:2]>[] fault a:10,b:10,c:10,,e:0", direct => SharedAnnouncements(direct, order, true, 4, OnFirst(byLabel => byLabel["d"].Rank = 4)));

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ASharedChangeWhereAHandlerChangesAPlaceWhoseTurnHasPassed(bool order) =>
        AssertAlike(order ? "Move 0>4 [a]>[a] Move 0>4 [b]>[b] Move 0>4 [c]>[c] Move 0>4 [d]>[d] no fault e,a,b,c,d" : "Replace 0>0 [a:1]>[a:0] Replace 1>1 [b:1]>[b:0] Replace 2>2 [c:1]>[c:0] Replace 3>3 [d:1]>[d:0] Replace 0>0 [a:0]>[a:1] no fault a:1,b:0,c:0,d:0,e:1", direct => SharedAnnouncements(direct, order, false, 6, OnThird(byLabel => byLabel["a"].Rank = 10)));

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ASharedChangeWhereAHandlerChangesAPlaceTheChangeLeftAsItWas(bool order) =>
        AssertAlike(order ? "Move 0>4 [a]>[a] Move 0>4 [b]>[b] Move 0>4 [c]>[c] Move 0>4 [d]>[d] Move 0>4 [e]>[e] no fault a,b,c,d,e" : "Replace 0>0 [a:1]>[a:0] Replace 1>1 [b:1]>[b:0] Replace 2>2 [c:1]>[c:0] Replace 3>3 [d:1]>[d:0] Replace 4>4 [e:1]>[e:0] no fault a:0,b:0,c:0,d:0,e:0", direct => SharedAnnouncements(direct, order, false, 6, OnFirst(byLabel => byLabel["e"].Rank = 1)));

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ASharedChangeWhereAGetterChangesAPlaceItLeftAsItWas(bool order) =>
        AssertAlike(order ? "Move 0>4 [a]>[a] Move 0>4 [b]>[b] Move 0>4 [c]>[c] Move 0>4 [d]>[d] Move 0>4 [e]>[e] no fault a,b,c,d,e" : "Replace 0>0 [a:1]>[a:0] Replace 1>1 [b:1]>[b:0] Replace 2>2 [c:1]>[c:0] Replace 3>3 [d:1]>[d:0] Replace 4>4 [e:1]>[e:0] no fault a:0,b:0,c:0,d:0,e:0", direct => SharedAnnouncements(direct, order, false, 6, (_, _) => { }, byLabel => byLabel["b"].OnNextRankRead(() => byLabel["e"].Rank = 1)));

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ASharedChangeWhereAGetterChangesALaterPlace(bool order) =>
        AssertAlike(direct => SharedAnnouncements(direct, order, false, 6, (_, _) => { }, byLabel => byLabel["b"].OnNextRankRead(() => byLabel["d"].Rank = 10)));
}
