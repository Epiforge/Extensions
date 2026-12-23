namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// A query observing its elements itself follows what its elements' links lead to: each target it reads through a link has the units reading it as its readers, one handler for each role and event while it has a reader and none once it has none, a unit moving between targets as its links move, and a target which changes as a unit first joins it read again
/// </summary>
[TestClass]
public class Following
{
    /// <summary>
    /// What players link to: a rank which announces, counting the handlers added to it and able to change itself as the next is added
    /// </summary>
    public sealed class Team(string label, int rank) :
        INotifyPropertyChanged
    {
        PropertyChangedEventHandler? handlers;
        int rank = rank;

        /// <summary>
        /// Gets how many handlers are on the team
        /// </summary>
        public int Handlers { get; private set; }

        public string Label { get; } = label;

        /// <summary>
        /// Gets or sets what the team does as the next handler is added to it, before adding it
        /// </summary>
        public Action? OnNextAdd { get; set; }

        public int Rank
        {
            get => rank;
            set
            {
                rank = value;
                handlers?.Invoke(this, new PropertyChangedEventArgs(nameof(Rank)));
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged
        {
            add
            {
                if (OnNextAdd is { } act)
                {
                    OnNextAdd = null;
                    act();
                }
                handlers += value;
                ++Handlers;
            }
            remove
            {
                handlers -= value;
                --Handlers;
            }
        }

        public override string ToString() =>
            Label;
    }

    /// <summary>
    /// An element linking to a team, and to a partner which may be another element of the same query
    /// </summary>
    public sealed class Player(string label, int rank, Team? team) :
        INotifyPropertyChanged
    {
        PropertyChangedEventHandler? handlers;
        Player? partner;
        int rank = rank;
        Team? team = team;

        /// <summary>
        /// Gets how many handlers are on the player
        /// </summary>
        public int Handlers { get; private set; }

        public string Label { get; } = label;

        public Player? Partner
        {
            get => partner;
            set
            {
                partner = value;
                handlers?.Invoke(this, new PropertyChangedEventArgs(nameof(Partner)));
            }
        }

        public int Rank
        {
            get => rank;
            set
            {
                rank = value;
                handlers?.Invoke(this, new PropertyChangedEventArgs(nameof(Rank)));
            }
        }

        public Team? Team
        {
            get => team;
            set
            {
                team = value;
                handlers?.Invoke(this, new PropertyChangedEventArgs(nameof(Team)));
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged
        {
            add
            {
                handlers += value;
                ++Handlers;
            }
            remove
            {
                handlers -= value;
                --Handlers;
            }
        }

        public override string ToString() =>
            Label;
    }

    /// <summary>
    /// An element whose link leads to a team made afresh at each read, so that its links move at every evaluation
    /// </summary>
    public sealed class Restless(string label) :
        INotifyPropertyChanged
    {
        int reads;

        public string Label { get; } = label;

        public Team Team =>
            new("fresh", ++reads);

        public event PropertyChangedEventHandler? PropertyChanged;

        /// <summary>
        /// Announces that the link changed
        /// </summary>
        public void Nudge() =>
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Team)));

        public override string ToString() =>
            Label;
    }

    static (IDisposable Query, Func<string> Held, Func<string> Expected) Build(string kind, IObservableCollectionQuery<Player> source, IReadOnlyList<Player> players) =>
        kind switch
        {
            "where" => From(source.ObserveWhere(x => x.Team != null && x.Team.Rank > 2), query => string.Join(",", query.Select(x => x.Label)), () => string.Join(",", players.Where(x => x.Team != null && x.Team.Rank > 2).Select(x => x.Label))),
            "select" => From(source.ObserveSelect(x => x.Team == null ? -1 : x.Team.Rank * 10 + x.Rank), query => string.Join(",", query), () => string.Join(",", players.Select(x => x.Team == null ? -1 : x.Team.Rank * 10 + x.Rank))),
            _ => From(source.ObserveOrderBy(x => (IComparable)(x.Team == null ? -1 : x.Team.Rank * 10 + x.Rank)), query => string.Join(",", query.Select(x => x.Label)), () => string.Join(",", players.OrderBy(x => x.Team == null ? -1 : x.Team.Rank * 10 + x.Rank).Select(x => x.Label)))
        };

    static (IDisposable Query, Func<string> Held, Func<string> Expected) From<TQuery>(TQuery query, Func<TQuery, string> held, Func<string> expected)
        where TQuery : IDisposable =>
        (query, () => held(query), expected);

    /// <summary>
    /// Many units reading one team through their links hold what LINQ gives as the team's rank changes, as a unit moves to another team, as a unit's team goes, and as a unit leaves, the team holding one handler while any unit reads it and none once none does
    /// </summary>
    [TestMethod]
    [DataRow("where")]
    [DataRow("select")]
    [DataRow("order by")]
    public void UnitsReadingOneTargetFollowItAsItAndTheirLinksChange(string kind)
    {
        var first = new Team("first", 1);
        var second = new Team("second", 4);
        var players = new ObservableRangeCollection<Player>([new Player("a", 1, first), new Player("b", 2, first), new Player("c", 3, first), new Player("d", 4, second)]);
        using (var source = ElementObservation.Observer(true).ObserveReadOnlyList(players))
        {
            var (query, held, expected) = Build(kind, source, players);
            using (query)
            {
                Assert.AreEqual(expected(), held(), "the query does not hold what LINQ gives as it is built");
                Assert.AreEqual(1, first.Handlers, "the team three units read through their links does not have one handler");
                first.Rank = 5;
                Assert.AreEqual(expected(), held(), "the query does not hold what LINQ gives once the team's rank changed");
                players[0].Team = second;
                Assert.AreEqual(expected(), held(), "the query does not hold what LINQ gives once a unit moved to another team");
                Assert.AreEqual(1, first.Handlers, "the team left by one of its readers does not have one handler");
                Assert.AreEqual(1, second.Handlers, "the team a unit moved to does not have one handler");
                second.Rank = 0;
                Assert.AreEqual(expected(), held(), "the query does not hold what LINQ gives once the team a unit moved to changed");
                players[1].Team = null;
                Assert.AreEqual(expected(), held(), "the query does not hold what LINQ gives once a unit's team went");
                players.RemoveAt(2);
                Assert.AreEqual(expected(), held(), "the query does not hold what LINQ gives once a unit left");
                Assert.AreEqual(0, first.Handlers, "a team no unit reads any longer kept a handler");
                first.Rank = 7;
                Assert.AreEqual(expected(), held(), "the query does not hold what LINQ gives once a team nothing reads changed");
            }
        }
        Assert.AreEqual(0, second.Handlers, "something kept a handler on a team once the query was disposed of");
    }

    /// <summary>
    /// A unit which first reads a team that changes between that read and the handler's being added to it holds what the team holds once the handler is on, the unit being evaluated again
    /// </summary>
    [TestMethod]
    [DataRow("where")]
    [DataRow("select")]
    [DataRow("order by")]
    public void AUnitJoiningATargetWhichChangesBeforeItsHandlerIsOnHoldsWhatTheTargetHolds(string kind)
    {
        var team = new Team("team", 1);
        var players = new ObservableRangeCollection<Player>([new Player("a", 1, new Team("other", 3))]);
        using var source = ElementObservation.Observer(true).ObserveReadOnlyList(players);
        var (query, held, expected) = Build(kind, source, players);
        using (query)
        {
            team.OnNextAdd = () => team.Rank = 9;
            players.Add(new Player("b", 2, team));
            Assert.IsNull(team.OnNextAdd, "no handler was added to the team, so this row does not try what it is for");
            Assert.AreEqual(expected(), held(), "the unit does not hold what the team holds once the handler is on");
        }
    }

    /// <summary>
    /// A unit whose link leads somewhere new at every evaluation is not held as faulted, holding what one of its evaluations read, rather than being evaluated without end
    /// </summary>
    [TestMethod]
    [Timeout(60000)]
    [DataRow("where")]
    [DataRow("select")]
    public void AUnitWhoseLinkMovesAtEveryEvaluationIsNotHeldAsFaulted(string kind)
    {
        var restless = new Restless("r");
        var elements = new ObservableRangeCollection<Restless>([restless]);
        using var source = ElementObservation.Observer(true).ObserveReadOnlyList(elements);
        using var query = kind == "where" ? (IObservableQuery)source.ObserveWhere(x => x.Team.Rank > 0) : source.ObserveSelect(x => x.Team.Rank);
        Exception? fault() =>
            query is IObservableCollectionQuery<Restless> filtered ? filtered.OperationFault : ((IObservableCollectionQuery<int>)query).OperationFault;
        restless.Nudge();
        Assert.IsFalse(Faults(fault()).Any(f => ReferenceEquals(f.Element, restless)), $"the unit whose link moves at every evaluation is held as faulted; the fault is {fault()?.ToString() ?? "none"}");
        Assert.IsTrue(query is IObservableCollectionQuery<int> projected ? projected[0] > 0 && projected[0] < restless.Team.Rank : ((IObservableCollectionQuery<Restless>)query).Contains(restless), "the query does not hold what an evaluation of the unit read");
    }

    static IEnumerable<EvaluationFaultException> Faults(Exception? fault) =>
        fault switch
        {
            EvaluationFaultException one => [one],
            AggregateException several => several.InnerExceptions.OfType<EvaluationFaultException>(),
            _ => []
        };

    /// <summary>
    /// An element which is also what another element of the query links to is heard in both roles, whichever role the query met it in first: a change of it evaluates its own unit and the unit reading it
    /// </summary>
    [TestMethod]
    [DataRow("where", true)]
    [DataRow("where", false)]
    [DataRow("select", true)]
    [DataRow("select", false)]
    public void AnElementWhichIsAlsoATargetIsHeardInBothRoles(string kind, bool targetFirst)
    {
        var b = new Player("b", 2, null);
        var a = new Player("a", 1, null) { Partner = b };
        var players = new ObservableRangeCollection<Player>(targetFirst ? [a, b] : [b, a]);
        using var source = ElementObservation.Observer(true).ObserveReadOnlyList(players);
        Func<string> held;
        Func<string> expected;
        IDisposable query;
        if (kind == "where")
        {
            var filtered = source.ObserveWhere(x => x.Rank + (x.Partner == null ? 0 : x.Partner.Rank) > 4);
            (query, held, expected) = (filtered, () => string.Join(",", filtered.Select(x => x.Label)), () => string.Join(",", players.Where(x => x.Rank + (x.Partner == null ? 0 : x.Partner.Rank) > 4).Select(x => x.Label)));
        }
        else
        {
            var projected = source.ObserveSelect(x => x.Rank + (x.Partner == null ? 0 : x.Partner.Rank));
            (query, held, expected) = (projected, () => string.Join(",", projected), () => string.Join(",", players.Select(x => x.Rank + (x.Partner == null ? 0 : x.Partner.Rank))));
        }
        using (query)
        {
            Assert.AreEqual(expected(), held(), "the query does not hold what LINQ gives as it is built");
            b.Rank = 7;
            Assert.AreEqual(expected(), held(), "a change of the element which is also a target did not reach both units");
            Assert.AreEqual(2, b.Handlers, "the element which is also a target does not have one handler for each role");
            players.Remove(a);
            Assert.AreEqual(1, b.Handlers, "the element no unit reads as a target any longer kept its target role's handler");
        }
        Assert.AreEqual(0, b.Handlers, "something kept a handler on the element once the query was disposed of");
    }

    /// <summary>
    /// A team read by two units through their links has one handler while either reads it, keeps it as the first leaves, loses it as the last leaves, has one again as a unit reads it anew, and none once the query is disposed of
    /// </summary>
    [TestMethod]
    [DataRow("where")]
    [DataRow("select")]
    [DataRow("order by")]
    public void ATargetHasOneHandlerWhileItHasAReaderAndNoneAfter(string kind)
    {
        var team = new Team("team", 3);
        var players = new ObservableRangeCollection<Player>([new Player("a", 1, team), new Player("b", 2, team)]);
        using (var source = ElementObservation.Observer(true).ObserveReadOnlyList(players))
        {
            var (query, held, expected) = Build(kind, source, players);
            using (query)
            {
                Assert.AreEqual(1, team.Handlers, "the team two units read does not have one handler");
                players.RemoveAt(0);
                Assert.AreEqual(1, team.Handlers, "the team kept by one reader does not have one handler");
                players.RemoveAt(0);
                Assert.AreEqual(0, team.Handlers, "the team no unit reads kept a handler");
                players.Add(new Player("c", 3, team));
                Assert.AreEqual(1, team.Handlers, "the team read anew does not have one handler");
                Assert.AreEqual(expected(), held(), "the query does not hold what LINQ gives");
            }
        }
        Assert.AreEqual(0, team.Handlers, "something kept a handler on the team once the query was disposed of");
    }
}
