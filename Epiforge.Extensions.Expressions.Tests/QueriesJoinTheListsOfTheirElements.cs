namespace Epiforge.Extensions.Expressions.Tests;

[TestClass]
public class QueriesJoinTheListsOfTheirElements
{
    static ObservableRangeCollection<Runner> List(string of, params int[] minutes) =>
        [.. minutes.Select((minutes, i) => new Runner($"{of}{i}", minutes))];

    static void AssertFollow(ObservableRangeCollection<Team> teams, IObservableCollectionQuery<Runner> query, Follower<Runner> follower, string after = "")
    {
        var expected = teams.SelectMany(team => team.Runners ?? []).ToList();
        CollectionAssert.AreEqual(expected, query.ToList(), after);
        CollectionAssert.AreEqual(expected, follower.Copy, after);
    }

    [TestMethod]
    [DataRow("an element joins a list", 1)]
    [DataRow("several join a list", 1)]
    [DataRow("several leave a list", 1)]
    [DataRow("an element of a list is replaced", 1)]
    [DataRow("an element of a list moves", 1)]
    [DataRow("a list gets others, but keeps its first and last", 1)]
    [DataRow("a list is emptied", 1)]
    [DataRow("an empty list is filled", 1)]
    [DataRow("another list takes the place of one", 1)]
    [DataRow("a list is gone", 1)]
    [DataRow("lists join", 1)]
    [DataRow("an empty list joins", 0)]
    [DataRow("lists leave", 1)]
    [DataRow("a list is replaced", 1)]
    [DataRow("a list moves behind the others", 1)]
    [DataRow("a list moves before the others", 1)]
    [DataRow("an empty list moves", 0)]
    [DataRow("there are other lists", 1)]
    public void AsEveryChangeLeavesThem(string what, int told)
    {
        var lists = new[] { List("a", 10, 20, 30), List("b"), List("c", 40, 50, 60, 70), List("d", 80) };
        var teams = new ObservableRangeCollection<Team>(lists.Select(list => new Team(list)));
        var query = new CollectionObserver().ObserveReadOnlyList(teams).ObserveSelectMany(team => team.Runners!);
        var follower = new Follower<Runner>(query);
        AssertFollow(teams, query, follower);
        var times = 0;
        query.CollectionChanged += (_, _) => ++times;
        var (before, foretold) = (query.Count, default(int?));
        query.PropertyChanging += (_, e) => foretold = e.PropertyName == "Count" ? query.Count : foretold;
        switch (what)
        {
            case "an element joins a list":
                lists[2].Insert(1, new("new", 1));
                break;
            case "several join a list":
                lists[0].AddRange(List("n", 1, 2));
                break;
            case "several leave a list":
                lists[2].RemoveRange(0, 3);
                break;
            case "an element of a list is replaced":
                lists[2][0] = new("new", 1);
                break;
            case "an element of a list moves":
                lists[2].Move(0, 3);
                break;
            case "a list gets others, but keeps its first and last":
                lists[2].Reset([lists[2][0], new("new", 1), lists[2][3]]);
                Assert.AreEqual((0, 1), (follower.Resets, follower.Joined));
                break;
            case "a list is emptied":
                lists[0].Clear();
                break;
            case "an empty list is filled":
                lists[1].AddRange(List("n", 1, 2));
                break;
            case "another list takes the place of one":
                teams[2].Runners = List("n", 1, 2);
                break;
            case "a list is gone":
                teams[0].Runners = null;
                break;
            case "lists join":
                teams.InsertRange(1, [new(List("n", 1, 2)), new(), new(List("m", 3))]);
                break;
            case "an empty list joins":
                teams.Insert(0, new(List("n")));
                break;
            case "lists leave":
                teams.RemoveRange(1, 2);
                break;
            case "a list is replaced":
                teams[2] = new(List("n", 1, 2));
                break;
            case "a list moves behind the others":
                teams.Move(0, 3);
                break;
            case "a list moves before the others":
                teams.Move(2, 0);
                break;
            case "an empty list moves":
                teams.Move(1, 3);
                break;
            default:
                teams.Reset([new(List("n", 1, 2)), new(lists[0])]);
                break;
        }
        Assert.AreEqual(told, times);
        Assert.AreEqual(query.Count == before ? null : before, foretold);
        AssertFollow(teams, query, follower);
        lists[0].Insert(0, new("first", 5));
        lists[2].Add(new("last", 5));
        lists[1].Add(new("between", 5));
        AssertFollow(teams, query, follower, "afterward");
        teams.Move(0, teams.Count - 1);
        teams.RemoveAt(0);
        AssertFollow(teams, query, follower, "at last");
    }

    [TestMethod]
    public void WhoeverHasTheSameOne()
    {
        var shared = List("s", 50, 10);
        var teams = new ObservableRangeCollection<Team>([new(shared), new(List("a", 30)), new(shared)]);
        var query = new CollectionObserver().ObserveReadOnlyList(teams).ObserveSelectMany(team => team.Runners!);
        var follower = new Follower<Runner>(query);
        var ordered = query.ObserveOrderBy(runner => runner.Minutes);
        var orderFollower = new Follower<Runner>(ordered);
        var count = query.ObserveCount();
        var counted = new List<int>();
        count.PropertyChanged += (_, _) => counted.Add(count.Evaluation.Result);
        void AssertAreRight()
        {
            AssertFollow(teams, query, follower);
            CollectionAssert.AreEqual(teams.SelectMany(team => team.Runners ?? []).OrderBy(runner => runner.Minutes).ToList(), ordered.ToList());
            CollectionAssert.AreEqual(ordered.ToList(), orderFollower.Copy);
            Assert.AreEqual((query.Count, query.Count), (counted[^1], count.Evaluation.Result));
        }
        shared.Insert(1, new("new", 20));
        AssertAreRight();
        shared[0].Minutes = 5;
        AssertAreRight();
        shared.Move(0, 2);
        AssertAreRight();
        teams.Move(2, 0);
        teams[0].Runners = null;
        AssertAreRight();
        shared.RemoveAt(0);
        AssertAreRight();
        Assert.AreEqual(3, counted[^1]);
    }

    [TestMethod]
    public void AndReadThoseAgainWhichAnnounceNothing()
    {
        var race = new Race(10, 20, 30);
        var limit = new Runner("limit", 25);
        var query = race.All.ObserveSelectMany(runner => new[] { runner, runner.Minutes > limit.Minutes ? runner.Friend! : runner });
        var follower = new Follower<Runner>(query);
        var (a, b) = (new Runner("a", 1), new Runner("b", 2));
        var first = query.ObserveFirstOrDefault(runner => runner.Friend == null);
        void AssertAreRight(int resets = 0)
        {
            var expected = race.Runners.SelectMany(runner => new[] { runner, runner.Minutes > limit.Minutes ? runner.Friend! : runner }).ToList();
            CollectionAssert.AreEqual(expected, query.ToList());
            CollectionAssert.AreEqual(expected, follower.Copy);
            Assert.AreEqual(resets, follower.Resets);
        }
        var events = new List<NotifyCollectionChangedEventArgs>();
        query.CollectionChanged += (_, e) => events.Add(e);
        race.Runners[2].Friend = a;
        AssertAreRight();
        Assert.AreEqual((5, 1), (events.Single().NewStartingIndex, events.Single().NewItems!.Count));
        var changes = 0;
        var sum = query.ObserveSum(runner => runner == null ? 0 : runner.Minutes);
        sum.PropertyChanged += (_, _) => ++changes;
        (race.Runners[0].Friend, race.Runners[1].Friend) = (a, b);
        AssertAreRight();
        Assert.AreEqual(0, changes);
        limit.Minutes = 5;
        AssertAreRight();
        Assert.AreEqual(1, changes);
        Assert.AreEqual(10 + 1 + 20 + 2 + 30 + 1, sum.Evaluation.Result);
        a.Minutes = 4;
        Assert.AreEqual(10 + 4 + 20 + 2 + 30 + 4, sum.Evaluation.Result);
    }

    sealed class Announcer(List<Runner> runners) :
        IEnumerable<Runner>,
        INotifyCollectionChanged
    {
        public event NotifyCollectionChangedEventHandler? CollectionChanged;

        public bool IsHeard =>
            CollectionChanged is not null;

        public void Announce(NotifyCollectionChangedEventArgs e) =>
            CollectionChanged?.Invoke(this, e);

        public IEnumerator<Runner> GetEnumerator() =>
            runners.GetEnumerator();

        IEnumerator IEnumerable.GetEnumerator() =>
            GetEnumerator();
    }

    [TestMethod]
    public void ThoughAnAnnouncerIsNoListAndDoesNotSayWhere()
    {
        var runners = new List<Runner> { new("a", 1), new("b", 2) };
        var announcer = new Announcer(runners);
        var teams = new ObservableRangeCollection<Team>([new(List("x", 5)), new(announcer), new(List("y", 6))]);
        var query = new CollectionObserver().ObserveReadOnlyList(teams).ObserveSelectMany(team => team.Runners!);
        var follower = new Follower<Runner>(query);
        runners.Add(new("c", 3));
        announcer.Announce(new(NotifyCollectionChangedAction.Add, runners[2]));
        AssertFollow(teams, query, follower);
        runners.Insert(0, new("d", 4));
        announcer.Announce(new(NotifyCollectionChangedAction.Add, runners[0], 0));
        AssertFollow(teams, query, follower);
        Assert.AreEqual(0, follower.Resets);
        teams.RemoveAt(1);
        Assert.IsFalse(announcer.IsHeard);
    }

    [TestMethod]
    public void WithoutThoseWhichCannotBeHad()
    {
        var teams = new ObservableRangeCollection<Team>([new(List("a", 10)), new(List("b", 20, 30))]);
        var observer = new CollectionObserver();
        var exception = new InvalidOperationException("no runners");
        var query = observer.ObserveReadOnlyList(teams).ObserveSelectMany(team => team.Runners!);
        var follower = new Follower<Runner>(query);
        teams[0].Asked = () => throw exception;
        teams[0].Runners = List("c", 40);
        Assert.AreEqual(exception, ((EvaluationFaultException)query.OperationFault!).InnerException);
        Assert.AreEqual(teams[0], ((EvaluationFaultException)query.OperationFault!).Element);
        CollectionAssert.AreEqual(teams[1].Runners!.ToList(), query.ToList());
        CollectionAssert.AreEqual(query.ToList(), follower.Copy);
        teams[0].Asked = null;
        teams[0].Runners = List("d", 50);
        Assert.IsNull(query.OperationFault);
        AssertFollow(teams, query, follower);
        static IEnumerable<Runner> Broken()
        {
            yield return new("lost", 0);
            throw new InvalidOperationException("no more");
        }
        teams[0].Runners = Broken();
        Assert.AreEqual("no more", ((EvaluationFaultException)query.OperationFault!).InnerException!.Message);
        CollectionAssert.AreEqual(teams[1].Runners!.ToList(), query.ToList());
        teams.RemoveAt(0);
        Assert.IsNull(query.OperationFault);
    }

    [TestMethod]
    public void AndShowWhatIsWrongWithAQueryAmongThem()
    {
        var runners = List("a", 10, 20);
        runners[1].Friend = runners[0];
        var observer = new CollectionObserver();
        var friends = observer.ObserveReadOnlyList(runners).ObserveWhere(runner => runner.Friend!.Minutes > 0);
        var limit = new Runner("limit", 1);
        var teams = new ObservableRangeCollection<Team>([new(friends), new(List("b", 30))]);
        var query = observer.ObserveReadOnlyList(teams).ObserveSelectMany(team => limit.Minutes > 0 ? team.Runners! : null!);
        var fault = friends.OperationFault;
        Assert.IsNotNull(fault);
        Assert.AreSame(fault, query.OperationFault);
        var asked = 0;
        limit.Asked = () => ++asked;
        limit.Minutes = 2;
        Assert.AreNotEqual(0, asked);
        Assert.AreSame(fault, query.OperationFault);
        runners[0].Friend = runners[1];
        Assert.IsNull(query.OperationFault);
        runners[0].Friend = null;
        Assert.AreSame(friends.OperationFault, query.OperationFault);
        teams[0].Runners = null;
        Assert.IsNull(query.OperationFault);
        runners[1].Friend = null;
        Assert.IsNull(query.OperationFault);
    }

    [TestMethod]
    public void WhichTheyMakeThemselvesAndLetGoOf()
    {
        var (a, b) = (List("a", 10, 70), List("b", 20, 80));
        var teams = new ObservableRangeCollection<Team>([new(a), new(b)]);
        var observer = new CollectionObserver();
        var limit = new Runner("limit", 60);
        var query = observer.ObserveReadOnlyList(teams).ObserveSelectMany(team => observer.ObserveReadOnlyList((IReadOnlyList<Runner>)team.Runners!).ObserveWhere(runner => runner.Minutes < limit.Minutes));
        var follower = new Follower<Runner>(query);
        void AssertAreRight()
        {
            CollectionAssert.AreEqual(teams.SelectMany(team => team.Runners!).Where(runner => runner.Minutes < limit.Minutes).ToList(), query.ToList());
            CollectionAssert.AreEqual(query.ToList(), follower.Copy);
        }
        AssertAreRight();
        a[1].Minutes = 40;
        AssertAreRight();
        limit.Minutes = 90;
        AssertAreRight();
        var (gone, team) = (b[0], teams[1]);
        teams[1].Runners = List("c", 50, 95);
        AssertAreRight();
        Assert.IsFalse(gone.IsHeard);
        teams.RemoveAt(1);
        AssertAreRight();
        Assert.IsFalse(team.IsHeard);
        query.Dispose();
        Assert.IsFalse(teams[0].IsHeard || a[0].IsHeard || limit.IsHeard);
    }

    [NotByTheGraph("The graph reads as often as it needs to, which is not as often")]
    [TestMethod]
    public void ThoughTheyChangeWhileAChangeIsToldOrRead()
    {
        var lists = new[] { List("a", 10, 20), List("b", 30, 40), List("c", 50) };
        var teams = new ObservableRangeCollection<Team>(lists.Select(list => new Team(list)));
        var query = new CollectionObserver().ObserveReadOnlyList(teams).ObserveSelectMany(team => team.Runners!);
        var changes = new Queue<Action>([
            () => lists[1].Reset([new("d", 1), new("e", 2)]),
            () => lists[1].Add(new("f", 3)),
            () => teams.Move(1, 0),
            () => lists[1].RemoveAt(0),
            () => teams[2].Runners = lists[1],
            () => lists[1].Insert(0, new("g", 4)),
            () => teams.RemoveAt(0),
            () => lists[1].Clear(),
            () => teams.Add(new(lists[0])),
            () => lists[0].Move(0, 1)
        ]);
        query.CollectionChanged += (_, _) =>
        {
            for (var i = 0; i < 2; ++i)
                if (changes.TryDequeue(out var change))
                    change();
        };
        var follower = new Follower<Runner>(query);
        lists[0].Add(new("first", 5));
        while (changes.TryDequeue(out var change))
            change();
        AssertFollow(teams, query, follower);
        var asks = 0;
        teams[^1].Asked = () =>
        {
            if (++asks == 1)
                lists[0].Add(new("asked", 6));
        };
        teams[^1].Runners = List("h", 7, 8);
        AssertFollow(teams, query, follower);
        asks = 0;
        teams.Reset([new(lists[0]), teams[^1]]);
        Assert.AreNotEqual(0, asks);
        AssertFollow(teams, query, follower);
    }

    [TestMethod]
    public void ThoughOneGetsOthersAndThenMoreMeanwhile()
    {
        var (a, b) = (List("a", 10), List("b", 20, 30));
        var teams = new ObservableRangeCollection<Team>([new(a), new(b)]);
        var query = new CollectionObserver().ObserveReadOnlyList(teams).ObserveSelectMany(team => team.Runners!);
        var isFirst = true;
        query.CollectionChanged += (_, _) =>
        {
            if (!isFirst)
                return;
            isFirst = false;
            b.Reset(List("c", 40, 50));
            b.Add(new("d", 60));
            a.Add(new("e", 70));
        };
        var follower = new Follower<Runner>(query);
        a.Insert(0, new("f", 80));
        AssertFollow(teams, query, follower);
    }

    [NotByTheGraph("The graph goes on hearing a branch which it has taken once")]
    [TestMethod]
    public void ButNotThoseWhichTheyLeft()
    {
        var limit = new Runner("limit", 1);
        var announcer = new Announcer([new("a", 1)]);
        var teams = new ObservableRangeCollection<Team>([new(announcer), new(new Announcer([]))]);
        var observer = new CollectionObserver();
        var query = observer.ObserveReadOnlyList(teams).ObserveSelectMany(team => limit.Minutes > 0 ? team.Runners! : null!);
        Assert.IsTrue(announcer.IsHeard);
        limit.Minutes = 0;
        Assert.IsFalse(announcer.IsHeard);
        limit.Minutes = 1;
        var runners = List("b", 10);
        runners[0].Friend = runners[0];
        teams[0].Runners = observer.ObserveReadOnlyList(runners).ObserveWhere(runner => runner.Friend!.Minutes > 0);
        query.CollectionChanged += (_, _) => runners[0].Friend = null;
        teams[0].Runners = List("c", 20);
        Assert.IsNull(query.OperationFault);
    }

    [TestMethod]
    public void AndAValueEndsRightWhichReadsThemByTwoPaths()
    {
        var list = List("a", 50, 70);
        var teams = new ObservableRangeCollection<Team>([new(list), new(List("b", 40, 80))]);
        var query = new CollectionObserver().ObserveReadOnlyList(teams).ObserveSelectMany(team => team.Runners!);
        var (fast, slow) = (query.ObserveWhere(runner => runner.Minutes < 60), query.ObserveWhere(runner => runner.Minutes >= 60));
        var both = new ExpressionObserver().Observe(() => fast.Count + slow.Count);
        var told = new List<int>();
        both.PropertyChanged += (_, _) => told.Add(both.Evaluation.Result);
        foreach (var (change, expected) in new (Action, int)[]
        {
            (() => list.AddRange(List("c", 30, 90)), 6),
            (() => list[0].Minutes = 75, 6),
            (() => list.Reset(List("d", 30, 90, 35)), 5),
            (() => teams[0].Runners = List("e", 30, 90), 4),
            (() => teams.RemoveAt(0), 2)
        })
        {
            change();
            Assert.AreEqual((expected, expected), (told[^1], both.Evaluation.Result));
        }
    }

    [TestMethod]
    public void AndTellAValueOfThemOnce()
    {
        var limit = new Runner("limit", 1);
        var (a, b) = (List("a", 10, 20), List("b", 30));
        var observer = new CollectionObserver();
        var teams = new ObservableRangeCollection<Team>([new(observer.ObserveReadOnlyList(a).ObserveIndividualChanges()), new(b), new(List("c", 40))]);
        var query = observer.ObserveReadOnlyList(teams).ObserveSelectMany(team => limit.Minutes > 0 ? team.Runners! : null!);
        var sum = query.ObserveSum(runner => runner.Minutes);
        var told = new List<int>();
        sum.PropertyChanged += (_, _) => told.Add(sum.Evaluation.Result);
        limit.Minutes = 0;
        limit.Minutes = 1;
        a.AddRange(List("d", 1, 2, 3));
        teams[0].Runners = b;
        CollectionAssert.AreEqual(new[] { 0, 100, 106, 100 }, told);
        b.Add(new("e", 5));
        Assert.AreEqual((110, 110), (told[^1], sum.Evaluation.Result));
        b[0].Minutes = 31;
        Assert.AreEqual((112, 112), (told[^1], sum.Evaluation.Result));
        told.Clear();
        teams[1].Runners = null;
        a.AddRange(List("f", 1, 2, 3));
        CollectionAssert.AreEqual(new[] { 76 }, told);
        var isLeft = false;
        teams[1].Runners = observer.ObserveReadOnlyList(a).ObserveIndividualChanges();
        query.CollectionChanged += (_, _) =>
        {
            if (!isLeft)
                teams[1].Runners = null;
            isLeft = true;
        };
        told.Clear();
        a.RemoveRange(0, 2);
        Assert.AreEqual(76, sum.Evaluation.Result);
        b[0].Minutes = 41;
        Assert.AreEqual(86, sum.Evaluation.Result);
    }
}
