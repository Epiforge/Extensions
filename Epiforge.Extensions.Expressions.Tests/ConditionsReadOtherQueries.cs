namespace Epiforge.Extensions.Expressions.Tests;

[TestClass]
public class ConditionsReadOtherQueries
{
    [TestMethod]
    public void WhichTheyMakeThemselves()
    {
        var teams = new ObservableCollection<Team> { new("A", 50, 60), new("B", 40, 30) };
        var all = Race.Observe(teams);
        var observer = all.CollectionObserver;
        var slow = all.ObserveWhere(team => observer.ObserveReadOnlyList(team.Members).ObserveSum(runner => runner.Minutes).Evaluation.Result > 100);
        var follower = new Follower<Team>(slow);
        string Names() => string.Join(", ", slow.Select(team => team.Name));
        Assert.AreEqual("A", Names());
        teams[1].Members[0].Minutes = 90;
        Assert.AreEqual("A, B", Names());
        var before = teams[0].Members;
        teams[0].Members = [new("only", 20)];
        Assert.AreEqual("B", Names());
        Assert.IsFalse(before.Any(runner => runner.IsHeard));
        teams[0].Members.Add(new("late", 99));
        Assert.AreEqual("A, B", Names());
        CollectionAssert.AreEqual(slow.ToList(), follower.Copy);
        slow.Dispose();
        Assert.IsFalse(teams.SelectMany(team => team.Members).Any(runner => runner.IsHeard));
    }

    static string Names(IEnumerable<IObservableGrouping<int, Runner>> groupings) =>
        string.Join(", ", groupings.Select(grouping => grouping.Key));

    [NotByTheGraph("A dictionary doesn't announce that its order changed")]
    [TestMethod]
    public void WhateverTheyReadOfThem()
    {
        var runners = new ObservableCollection<Runner> { new("a", 1), new("b", 2) };
        var all = Race.Observe(runners);
        var byName = all.ObserveToDictionary(runner => runner.Name!, runner => runner.Minutes);
        var byMinutes = all.ObserveToLookup(runner => runner.Minutes);
        IReadOnlyDictionary<string, int> read = byName;
        IDictionary<string, int> dictionary = byName;
        var last = all.ObserveLastOrDefault();
        var observer = new ExpressionObserver();
        var expressions = new (Expression<Func<object?>> Read, Func<object?> Now)[]
        {
            (() => byName.Values.Sum(), () => byName.Values.Sum()),
            (() => byName.Keys.Contains("c"), () => byName.Keys.Contains("c")),
            (() => byName.Count, () => byName.Count),
            (() => byName.ContainsKey("c"), () => byName.ContainsKey("c")),
            (() => byName["a"], () => byName["a"]),
            (() => byName.Last().Key, () => byName.Last().Key),
            (() => byName.GetRange(new[] { "a" })[0].Value, () => byName.GetRange(new[] { "a" })[0].Value),
            (() => read.Values.Sum(), () => read.Values.Sum()),
            (() => read.Keys.Last(), () => read.Keys.Last()),
            (() => dictionary.Values.Sum(), () => dictionary.Values.Sum()),
            (() => dictionary.Keys.Last(), () => dictionary.Keys.Last()),
            (() => byMinutes.Keys.Contains(10), () => byMinutes.Keys.Contains(10)),
            (() => byMinutes.Values.Count(), () => byMinutes.Values.Count()),
            (() => byMinutes.Values.First().Key, () => byMinutes.Values.First().Key),
            (() => byMinutes.Count, () => byMinutes.Count),
            (() => byMinutes.ContainsKey(10), () => byMinutes.ContainsKey(10)),
            (() => byMinutes[2].Count, () => byMinutes[2].Count),
            (() => Names(byMinutes), () => Names(byMinutes)),
            (() => all.Count, () => all.Count),
            (() => all[0].Name, () => all[0].Name),
            (() => all.Last(), () => all.Last()),
            (() => last.Evaluation.Result, () => last.Evaluation.Result)
        };
        var observed = expressions.Select(one => observer.Observe(one.Read)).ToArray();
        void Check(string when)
        {
            for (var i = 0; i < observed.Length; ++i)
                Assert.AreEqual(expressions[i].Now(), observed[i].Evaluation.Result, $"{expressions[i].Read} {when}");
        }
        runners.Add(new("c", 10));
        Check("after one was added");
        runners.Move(2, 0);
        Check("after a move");
        runners[2].Minutes = 7;
        Check("after a key changed");
        runners.Add(new("d", 7));
        Check("after another was added");
        runners.RemoveAt(0);
        Check("after one was removed");
        foreach (var one in observed)
            one.Dispose();
    }

    [TestMethod]
    public void WhichTheyMakeByWhateverTypeTheObserverHas()
    {
        var teams = new ObservableCollection<Team> { new("A", 50) };
        var all = Race.Observe(teams);
        var observer = (CollectionObserver)all.CollectionObserver;
        var slow = all.ObserveWhere(team => observer.ObserveReadOnlyList(team.Members).ObserveSum(runner => runner.Minutes).Evaluation.Result > 100);
        var members = new Members { new("only", 101) };
        teams[0].Members = members;
        Assert.AreEqual(1, slow.Count);
        teams[0].Members[0].Minutes = 102;
        slow.Dispose();
        Assert.IsFalse(teams[0].Members[0].IsHeard);
        Assert.AreEqual(0, members.Handlers);
    }

    sealed class Members :
        ObservableCollection<Runner>
    {
        public int Handlers { get; private set; }

        public override event NotifyCollectionChangedEventHandler? CollectionChanged
        {
            add
            {
                base.CollectionChanged += value;
                ++Handlers;
            }
            remove
            {
                base.CollectionChanged -= value;
                --Handlers;
            }
        }
    }

    [NotByTheGraph("The graph reads as often as it needs to, which is not as often")]
    [TestMethod]
    public void OfTheVeryListTheyAreOver()
    {
        var runners = new ObservableCollection<Runner> { new("a", 5) };
        var all = Race.Observe(runners);
        var observer = all.CollectionObserver;
        var asked = 0;
        var small = all.ObserveWhere(runner => runner.Minutes * 2 < observer.ObserveReadOnlyList(runners).ObserveSum(other => other.Minutes).Evaluation.Result);
        all.CollectionChanged += (_, _) =>
        {
            if (runners.Count < 3)
                runners.Add(new("more", 1));
        };
        runners.Add(new("b", 6));
        Assert.AreEqual("a 5, more 1", string.Join(", ", small));
        runners[0].Asked = () => ++asked;
        runners.Add(new("nothing", 0));
        Assert.AreEqual("a 5, more 1, nothing 0", string.Join(", ", small));
        Assert.AreEqual(0, asked);
        runners.Add(new("something", 1));
        Assert.AreNotEqual(0, asked);
    }

    [TestMethod]
    public void WhichStayTheSameUntilWhatTheyWereMadeFromChanges()
    {
        var teams = new ObservableCollection<Team> { new("A", 50), new("B", 40) };
        var made = new List<Counted>();
        Counted.Made = made;
        var named = Race.Observe(teams).ObserveWhere(team => team.Name != "" && Counted.Of(team.Members).Count > 0);
        Assert.AreEqual(2, made.Count);
        teams[0].Name = "C";
        Assert.AreEqual(2, made.Count);
        teams[0].Members = [new("new", 1)];
        Assert.AreEqual("1, 0, 0", string.Join(", ", made.Select(one => one.TimesDisposed)));
        teams[1].Name = "";
        Assert.AreEqual("1, 0, 0", string.Join(", ", made.Select(one => one.TimesDisposed)));
        teams[0].Members.Clear();
        Assert.IsFalse(named.Any());
        teams[0].Members.Add(new("newer", 2));
        Assert.AreSame(teams[0], named.Single());
        Assert.AreEqual("1, 0, 1, 1, 0", string.Join(", ", made.Select(one => one.TimesDisposed)));
        var counted = Race.Observe(teams).ObserveWhere(team => new Counted(team.Members.ToList()).Count > 1);
        var listed = Race.Observe(teams).ObserveWhere(team => new List<Runner>(team.Members.ToList()).Count > 1);
        teams[0].Members.Add(new("newest", 3));
        Assert.AreSame(teams[0], counted.Single());
        Assert.AreSame(teams[0], listed.Single());
        named.Dispose();
        Assert.IsTrue(made.All(one => one.TimesDisposed == 1));
    }

    [TestMethod]
    [DataRow("a change")]
    [DataRow("before a change")]
    [DataRow("a fault")]
    public void WhichAreNotDisposedOfWhileAHandlerRuns(string hears)
    {
        var teams = new ObservableCollection<Team> { new("A", 50), new("B", 40) };
        var made = new List<Counted>();
        Counted.Made = made;
        var all = Race.Observe(teams);
        var large = all.ObserveWhere(team => Counted.Of(team.Members).Count > 0);
        var named = all.ObserveWhere(team => 1 / team.Name.Length > 0);
        var disposedOf = new List<int>();
        void ReplaceMembers()
        {
            teams[0].Members = [new("new", 1)];
            disposedOf.Add(made.Sum(one => one.TimesDisposed));
        }
        void Note() =>
            disposedOf.Add(made.Sum(one => one.TimesDisposed));
        foreach (var handler in new[] { ReplaceMembers, Note })
            if (hears == "a change")
                named.CollectionChanged += (_, _) => handler();
            else if (hears == "a fault")
                named.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(named.OperationFault)) handler(); };
            else
                named.PropertyChanging += (_, e) => { if (e.PropertyName == nameof(named.Count)) handler(); };
        teams[1].Name = "";
        Assert.AreEqual("0, 0", string.Join(", ", disposedOf));
        Assert.AreEqual("1, 0, 0", string.Join(", ", made.Select(one => one.TimesDisposed)));
    }

    sealed class Counted(int count) :
        IDisposable
    {
        public Counted(IEnumerable<Runner> runners) :
            this(runners.Count())
        {
        }

        public static List<Counted> Made { get; set; } = [];

        public int Count { get; } = count;

        public int TimesDisposed { get; private set; }

        public void Dispose() =>
            ++TimesDisposed;

        [return: DisposeWhenDiscarded]
        public static Counted Of(ObservableCollection<Runner> members)
        {
            Made.Add(new(members.Count));
            return Made[^1];
        }
    }

    sealed class Team(string name, params int[] minutes) :
        INotifyPropertyChanged
    {
        ObservableCollection<Runner> members = [.. minutes.Select(minutes => new Runner($"of {name}", minutes))];
        string name = name;

        public event PropertyChangedEventHandler? PropertyChanged;

        public ObservableCollection<Runner> Members
        {
            get => members;
            set
            {
                members = value;
                PropertyChanged?.Invoke(this, new(nameof(Members)));
            }
        }

        public string Name
        {
            get => name;
            set
            {
                name = value;
                PropertyChanged?.Invoke(this, new(nameof(Name)));
            }
        }
    }
}
