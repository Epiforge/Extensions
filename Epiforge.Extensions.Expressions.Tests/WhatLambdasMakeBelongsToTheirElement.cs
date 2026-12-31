namespace Epiforge.Extensions.Expressions.Tests;

[TestClass]
public class WhatLambdasMakeBelongsToTheirElement
{
    sealed class Medal :
        INotifyPropertyChanged,
        IDisposable
    {
        public Medal(string? kind = null, List<Medal>? made = null)
        {
            this.kind = kind;
            made?.Add(this);
        }

        string? kind;

        public event PropertyChangedEventHandler? PropertyChanged;

        public bool IsDisposed { get; private set; }

        public string? Kind
        {
            get => kind;
            set
            {
                kind = value;
                PropertyChanged?.Invoke(this, new(nameof(Kind)));
            }
        }

        public void Dispose() =>
            IsDisposed = true;
    }

    sealed class Row(Runner runner, Medal medal) :
        IDisposable
    {
        public Medal Medal =>
            medal;

        public Runner Runner =>
            runner;

        public void Dispose() =>
            medal.Dispose();
    }

    [NotByTheGraph("The graph has equal parts share one node, and so one object made")]
    [TestMethod]
    public void AndToNoOther()
    {
        var runners = new ObservableCollection<Runner> { new("a", 1), new("b", 2) };
        var rows = Race.Observe(runners).ObserveSelect(runner => new Row(runner, new Medal(null, null)));
        var (first, second) = (rows[0], rows[1]);
        Assert.AreNotSame(first.Medal, second.Medal);
        runners.RemoveAt(0);
        Assert.IsTrue(first.Medal.IsDisposed);
        Assert.IsFalse(second.Medal.IsDisposed);
        rows.Dispose();
        Assert.IsTrue(second.Medal.IsDisposed);
    }

    [NotByTheGraph("The graph has equal parts share one node, and so one object made")]
    [TestMethod]
    public void ForAsLongAsItIsShown()
    {
        var kind = "gold";
        var runners = new ObservableCollection<Runner> { new("a", 1) };
        var medals = Race.Observe(runners).ObserveSelect(runner => new KeyValuePair<Runner, Medal>(runner, new Medal(kind, null)));
        var first = medals[0].Value;
        kind = "silver";
        runners.Add(new("b", 2));
        Assert.IsFalse(first.IsDisposed);
        Assert.AreEqual("gold, silver", string.Join(", ", medals.Select(medal => medal.Value.Kind)));
        runners[0].Minutes = 5;
        runners.RemoveAt(1);
        Assert.IsFalse(first.IsDisposed);
        medals.Dispose();
        Assert.IsTrue(first.IsDisposed);
    }

    sealed class Badge :
        INotifyPropertyChanged
    {
        internal Badge(List<Badge> made) =>
            made.Add(this);

        int number;

        public event PropertyChangedEventHandler? PropertyChanged;

        public int Number
        {
            get => number;
            set
            {
                number = value;
                PropertyChanged?.Invoke(this, new(nameof(Number)));
            }
        }
    }

    [NotByTheGraph("The graph has equal parts share one node, and so one object made")]
    [TestMethod]
    public void AndIsFollowedForIt()
    {
        var runners = new ObservableCollection<Runner> { new("a", 1), new("b", 2) };
        var medals = new List<Medal>();
        var kinds = Race.Observe(runners).ObserveSelect(runner => new Medal("tin", medals).Kind);
        Assert.AreEqual(2, medals.Count);
        medals[0].Kind = "gold";
        Assert.AreEqual("gold, tin", string.Join(", ", kinds));
        medals[1].Kind = "silver";
        Assert.AreEqual("gold, silver", string.Join(", ", kinds));
        kinds.Dispose();
        Assert.IsTrue(medals.All(medal => medal.IsDisposed));
    }

    [NotByTheGraph("The graph has equal parts share one node, and so one object made")]
    [TestMethod]
    public void AndIsHeardThoughItIsOnlyMadeForAMoment()
    {
        var runners = new ObservableCollection<Runner> { new("a", 1), new("b", 2) };
        var badges = new List<Badge>();
        var numbers = Race.Observe(runners).ObserveSelect(runner => new Badge(badges).Number);
        var made = badges.Count;
        badges[0].Number = 5;
        Assert.AreEqual(made + 1, badges.Count);
        badges[1].Number = 5;
        Assert.AreEqual(made + 2, badges.Count);
        numbers.Dispose();
    }

    [NotByTheGraph("The graph has equal parts share one node, and so one object made")]
    [TestMethod]
    public void ButAQueryNobodyCanSeeIsNotKept()
    {
        var limit = 5;
        var runners = new ObservableCollection<Runner> { new("a", 1), new("b", 2) };
        var all = Race.Observe(runners);
        var counts = all.ObserveSelect(runner => all.ObserveTake(limit).Count);
        var held = all.CollectionObserver.QueriesHeld;
        limit = 1;
        runners.Add(new("c", 3));
        Assert.AreEqual(1, counts[2]);
        Assert.AreEqual(held, all.CollectionObserver.QueriesHeld);
        counts.Dispose();
        var minutes = all.ObserveSelect(runner => all.ObserveTake(limit).ObserveFirst().Evaluation.Result!.Minutes);
        held = all.CollectionObserver.QueriesHeld;
        limit = 2;
        runners.Add(new("d", 4));
        Assert.AreEqual(1, minutes[3]);
        Assert.AreEqual(held, all.CollectionObserver.QueriesHeld);
    }

    [NotByTheGraph("The graph reads what announces nothing again only as something beside it changes")]
    [TestMethod]
    public void OrOneWhichEachElementHasExchanged()
    {
        var limit = 5;
        var runners = new ObservableCollection<Runner> { new("a", 1), new("b", 2) };
        var all = Race.Observe(new ObservableCollection<Runner> { new("t", 1), new("u", 1) });
        var firsts = Race.Observe(runners).ObserveSelect(runner => new KeyValuePair<int, IObservableCollectionQuery<Runner>>(runner.Minutes, all.ObserveTake(limit)));
        var before = firsts[0].Value;
        limit = 1;
        runners[0].Minutes = 3;
        Assert.IsFalse(before.IsDisposed);
        runners[1].Minutes = 4;
        Assert.IsTrue(before.IsDisposed);
        Assert.AreSame(firsts[0].Value, firsts[1].Value);
    }

    [NotByTheGraph("The graph has equal parts share one node, and so one object made")]
    [TestMethod]
    public void ThoughAQueryMadeForAllIsSharedUntilNobodyShowsIt()
    {
        var limit = 5;
        var runners = new ObservableCollection<Runner> { new("a", 1), new("b", 2) };
        var teams = new ObservableCollection<Runner> { new("t", 1), new("u", 1) };
        var all = Race.Observe(runners);
        var observer = all.CollectionObserver;
        var firsts = Race.Observe(teams).ObserveSelect(team => all.ObserveTake(limit));
        var before = firsts[0];
        Assert.AreSame(before, firsts[1]);
        var held = observer.QueriesHeld;
        limit = 1;
        teams.Add(new("v", 1));
        Assert.AreSame(before, firsts[0]);
        var follower = new Follower<Runner>(before);
        runners.Add(new("c", 3));
        Assert.AreEqual(3, before.Count);
        CollectionAssert.AreEqual(runners, follower.Copy);
        Assert.AreEqual(1, firsts[2].Count);
        Assert.AreEqual(held + 1, observer.QueriesHeld);
        teams.RemoveAt(0);
        Assert.IsFalse(before.IsDisposed);
        teams.RemoveAt(0);
        Assert.IsTrue(before.IsDisposed);
        Assert.AreEqual(held, observer.QueriesHeld);
        var last = firsts[0];
        firsts.Dispose();
        Assert.IsTrue(last.IsDisposed);
        Assert.AreEqual(1, observer.QueriesHeld);
    }

    [NotByTheGraph("The graph has equal parts share one node, and so one object made")]
    [TestMethod]
    public void AsLongAsAQueryMadeForAllIsWhatItCameFrom()
    {
        var limit = 5;
        var runners = new ObservableCollection<Runner> { new("a", 1), new("b", 1) };
        var teams = new ObservableCollection<Runner> { new("t", 1) };
        var all = Race.Observe(runners);
        var groups = Race.Observe(teams).ObserveSelect(team => all.ObserveTake(limit).ObserveGroupBy(runner => runner.Minutes).ObserveFirst().Evaluation.Result);
        var before = groups[0];
        limit = 1;
        teams.Add(new("u", 1));
        runners.Add(new("c", 1));
        Assert.AreEqual(3, before.Count);
        Assert.AreEqual(1, groups[1].Count);
    }

    readonly record struct Frame(Medal Medal);

    static Frame Framed(Medal medal) =>
        new(medal);

    [TestMethod]
    public void EvenIfAStructCarriesWhatItMade()
    {
        var made = new List<Medal>();
        var limit = 5;
        var runners = new ObservableCollection<Runner> { new("a", 1), new("b", 1) };
        var all = Race.Observe(runners);
        var frames = all.ObserveSelect(runner => all.ObserveTake(limit).ObserveSelect(one => Framed(new Medal(one.Name, made))).ObserveFirst().Evaluation.Result);
        var before = frames[0];
        limit = 1;
        var count = made.Count;
        runners.Add(new("c", 1));
        Assert.AreNotEqual(count, made.Count);
        Assert.AreSame(before.Medal, frames[0].Medal);
        Assert.IsFalse(before.Medal.IsDisposed);
        frames.Dispose();
        Assert.IsTrue(made.All(medal => medal.IsDisposed));
    }

    interface IHolder
    {
        Medal Medal { [return: DisposeWhenDiscarded] get; }
    }

    sealed class Holder(List<Medal> made) :
        IHolder,
        INotifyPropertyChanged
    {
        Holder? itself;
        int rank;

        public event PropertyChangedEventHandler? PropertyChanged;

        public Medal this[int index] { [return: DisposeWhenDiscarded] get => new($"{index}", made); }

        public Medal Medal { [return: DisposeWhenDiscarded] get => new("tin", made); }

        public static Medal Common { [return: DisposeWhenDiscarded] get => new("common", []); }

        internal bool IsHeard =>
            PropertyChanged is not null;

        public Holder Itself
        {
            get => itself ?? this;
            set
            {
                itself = value;
                Announce(nameof(Itself));
            }
        }

        public Medal Plain =>
            new("plain", made);

        public int Rank
        {
            get => rank;
            set
            {
                rank = value;
                Announce(nameof(Rank));
            }
        }

        public Medal Ribbon { [return: DisposeWhenDiscarded] get => new("ribbon", made); }

        internal void Announce(string? name, object? sender = null) =>
            PropertyChanged?.Invoke(sender ?? this, new(name));
    }

    [TestMethod]
    [DataRow("getter")]
    [DataRow("getter of an interface")]
    [DataRow("getter further on")]
    [DataRow("getter of a captured one")]
    [DataRow("indexer")]
    public void WhereAGetterMakesItToo(string what)
    {
        var made = new List<Medal>();
        var holder = new Holder(made);
        var holders = new ObservableCollection<Holder> { holder };
        var medals = Race.Observe(holders).ObserveSelect(what switch
        {
            "getter" => one => one.Medal,
            "getter of an interface" => one => ((IHolder)one).Medal,
            "getter further on" => one => new KeyValuePair<Holder, int>(one, 1).Key.Medal,
            "getter of a captured one" => one => holder.Medal,
            _ => (Expression<Func<Holder, Medal>>)(one => one[3])
        });
        var before = medals[0];
        var isDisposedWhenTold = false;
        medals.CollectionChanged += (_, _) => isDisposedWhenTold |= before.IsDisposed;
        holder.Announce(what == "indexer" ? "Item[]" : nameof(Holder.Medal));
        Assert.AreNotSame(before, medals[0]);
        Assert.IsFalse(isDisposedWhenTold);
        Assert.IsTrue(before.IsDisposed);
        Assert.IsFalse(medals[0].IsDisposed);
        medals.Dispose();
        Assert.IsTrue(made.All(medal => medal.IsDisposed));
    }

    [TestMethod]
    [DataRow("getter")]
    [DataRow("getter of an interface")]
    [DataRow("getter further on")]
    [DataRow("getter of a captured one")]
    [DataRow("indexer")]
    [DataRow("indexer further on")]
    [DataRow("static getter")]
    public void WhichAGetterIsAskedForOnlyOnceItSaysSo(string what)
    {
        var made = new List<Medal>();
        var holder = new Holder(made);
        var other = new Holder([]);
        var holders = new ObservableCollection<Holder> { holder };
        var shown = Race.Observe(holders).ObserveSelect(what switch
        {
            "getter" => one => new KeyValuePair<Medal, int>(one.Medal, one.Rank),
            "getter of an interface" => one => new KeyValuePair<Medal, int>(((IHolder)one).Medal, one.Rank),
            "getter further on" => one => new KeyValuePair<Medal, int>(one.Itself.Medal, one.Itself.Rank + one.Rank - one.Rank),
            "getter of a captured one" => one => new KeyValuePair<Medal, int>(holder.Medal, one.Rank),
            "indexer" => one => new KeyValuePair<Medal, int>(one[3], one.Rank),
            "indexer further on" => one => new KeyValuePair<Medal, int>(one.Itself[3], one.Rank),
            _ => (Expression<Func<Holder, KeyValuePair<Medal, int>>>)(one => new KeyValuePair<Medal, int>(Holder.Common, one.Rank))
        });
        var before = shown[0].Key;
        holder.Rank = 1;
        holder.Rank = 2;
        other.Announce(nameof(Holder.Medal));
        holder.Announce(nameof(Holder.Plain));
        Assert.AreEqual(2, shown[0].Value);
        Assert.AreSame(before, shown[0].Key);
        Assert.IsFalse(before.IsDisposed);
        if (what == "static getter")
            return;
        foreach (var name in new[] { what.StartsWith("indexer", StringComparison.Ordinal) ? "Item[]" : nameof(Holder.Medal), null })
        {
            before = shown[0].Key;
            holder.Announce(name);
            Assert.AreNotSame(before, shown[0].Key);
            Assert.IsTrue(before.IsDisposed);
            Assert.IsFalse(shown[0].Key.IsDisposed);
            before = shown[0].Key;
            ++holder.Rank;
            Assert.AreSame(before, shown[0].Key);
        }
        holders.Clear();
        Assert.IsTrue(made.All(medal => medal.IsDisposed));
        shown.Dispose();
        Assert.IsFalse(holder.IsHeard);
    }

    [TestMethod]
    public void AndWhichOfTwoGettersSaidSo()
    {
        var made = new List<Medal>();
        var (one, other) = (new Holder(made), new Holder(made));
        var pairs = Race.Observe(new ObservableCollection<(Holder One, Holder Other)> { (one, other) }).ObserveSelect(two => new KeyValuePair<Medal, Medal>(two.One.Medal, two.Other.Medal));
        var before = pairs[0];
        other.Announce(nameof(Holder.Medal));
        Assert.AreSame(before.Key, pairs[0].Key);
        Assert.AreNotSame(before.Value, pairs[0].Value);
        Assert.AreEqual(3, made.Count);
        before = pairs[0];
        one.Announce(nameof(Holder.Medal), new object());
        Assert.AreNotSame(before.Key, pairs[0].Key);
        var second = Race.Observe(new ObservableCollection<Holder> { one }).ObserveSelect(both => new KeyValuePair<Medal, Medal>(both.Medal, both.Ribbon));
        before = second[0];
        one.Announce(nameof(Holder.Ribbon));
        Assert.AreSame(before.Key, second[0].Key);
        Assert.AreNotSame(before.Value, second[0].Value);
    }

    sealed class Wall :
        ObservableCollection<int>
    {
        internal readonly List<Medal> Made = [];

        public Medal Banner { [return: DisposeWhenDiscarded] get => new("banner", Made); }

        [IndexerName("Item")]
        public Medal this[string name] { [return: DisposeWhenDiscarded] get => new($"{name} {Count}", Made); }
    }

    [TestMethod]
    public void OrChangesWhatItsIndexerLooksInto()
    {
        var wall = new Wall();
        var medals = Race.Observe(new ObservableCollection<Wall> { wall }).ObserveSelect(one => new KeyValuePair<Medal, Medal>(one.Banner, one["gold"]));
        var before = medals[0];
        wall.Add(1);
        Assert.AreSame(before.Key, medals[0].Key);
        Assert.AreNotSame(before.Value, medals[0].Value);
        Assert.IsTrue(before.Value.IsDisposed);
        Assert.IsFalse(before.Key.IsDisposed);
    }

    sealed class Podium(IObservableCollectionQuery<Runner> all)
    {
        public IObservableCollectionQuery<Runner> this[int places] { [return: DisposeWhenDiscarded] get => all.ObserveTake(places); }
    }

    [TestMethod]
    public void AndAQueryForItsArgumentsIsOfTheirElement()
    {
        var all = Race.Observe(new ObservableCollection<Runner> { new("a", 1), new("b", 2) });
        var podium = new Podium(all);
        var shown = all.ObserveSelect(runner => new KeyValuePair<string?, IObservableCollectionQuery<Runner>>(runner.Name, podium[runner.Minutes]));
        var before = shown[0];
        all[0].Name = "c";
        Assert.AreEqual("c", shown[0].Key);
        Assert.AreSame(before.Value, shown[0].Value);
        Assert.AreEqual("1, 2", string.Join(", ", shown.Select(one => one.Value.Count)));
    }

    [TestMethod]
    public void AndIsAskedAgainOfAnotherObjectOrWithAnotherArgument()
    {
        var made = new List<Medal>();
        var holder = new Holder(made);
        var medals = Race.Observe(new ObservableCollection<Holder> { holder }).ObserveSelect(one => new KeyValuePair<Medal, Medal>(one.Itself.Medal, one[one.Rank]));
        var before = medals[0];
        holder.Rank = 1;
        Assert.AreSame(before.Key, medals[0].Key);
        Assert.AreNotSame(before.Value, medals[0].Value);
        Assert.IsTrue(before.Value.IsDisposed);
        before = medals[0];
        holder.Itself = new(made);
        Assert.AreNotSame(before.Key, medals[0].Key);
        Assert.AreSame(before.Value, medals[0].Value);
        Assert.IsTrue(before.Key.IsDisposed);
        medals.Dispose();
        Assert.IsTrue(made.All(medal => medal.IsDisposed));
    }

    [TestMethod]
    public void ButNotWhatAGetterMerelyShows()
    {
        var made = new List<Medal>();
        var holder = new Holder(made);
        var medals = Race.Observe(new ObservableCollection<Holder> { holder }).ObserveSelect(one => one.Plain);
        holder.Announce(nameof(Holder.Plain));
        medals.Dispose();
        Assert.AreEqual(2, made.Count);
        Assert.IsFalse(made.Any(medal => medal.IsDisposed));
    }

    [NotByTheGraph("The graph has equal parts share one node, and so one object made")]
    [TestMethod]
    public void AndWhatIsMadeForAllGoesWithTheLastOfThem()
    {
        var made = new List<Medal>();
        var runners = new ObservableCollection<Runner> { new("a", 1), new("b", 2) };
        var teams = new ObservableCollection<Runner> { new("t", 1), new("u", 1) };
        var all = Race.Observe(runners);
        var observed = Race.Observe(teams);
        var observer = all.CollectionObserver;
        var held = observer.QueriesHeld;
        var medals = observed.ObserveSelect(team => all.ObserveSelect(runner => new Medal(runner.Name, made)));
        var counts = observed.ObserveSelect(team => all.ObserveSelect(runner => new Medal(runner.Name, made)).ObserveCount().Evaluation.Result);
        Assert.HasCount(4, made);
        teams.RemoveAt(0);
        Assert.IsTrue(made.TrueForAll(medal => !medal.IsDisposed));
        teams.RemoveAt(0);
        Assert.IsTrue(made.TrueForAll(medal => medal.IsDisposed));
        Assert.AreEqual(held, observer.QueriesHeld);
        runners.Add(new("c", 3));
        Assert.HasCount(4, made);
        teams.Add(new("v", 1));
        Assert.HasCount(10, made);
        Assert.AreEqual(3, medals[0].Count);
        Assert.AreEqual(3, counts[0]);
    }

    [TestMethod]
    public void OrOnceAllWhoShowedItHaveLeft()
    {
        var made = new List<Medal>();
        var runners = new ObservableCollection<Runner> { new("a", 1), new("b", 2) };
        var teams = new ObservableCollection<Runner> { new("t", 1), new("u", 1) };
        var all = Race.Observe(runners);
        var medals = Race.Observe(teams).ObserveSelect(team => team.Minutes > 0 ? all.ObserveSelect(runner => new Medal(runner.Name, made)) : null);
        var before = medals[1]!;
        teams[0].Minutes = 0;
        Assert.IsFalse(before.IsDisposed);
        teams[1].Minutes = 0;
        runners.Add(new("c", 3));
        teams[1].Minutes = 1;
        before = medals[1]!;
        Assert.AreEqual(3, before.Count);
        Assert.HasCount(3, made);
        teams.RemoveAt(0);
        Assert.IsFalse(before.IsDisposed);
        teams.RemoveAt(0);
        Assert.IsTrue(before.IsDisposed);
        Assert.IsTrue(made.TrueForAll(medal => medal.IsDisposed));
        runners.Add(new("d", 4));
        Assert.HasCount(3, made);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AlsoWhereItGoesFromOneGroupToAnother(bool isLookup)
    {
        var made = new List<Wrapper<int>>();
        var runners = new ObservableCollection<Runner> { new("a", 1), new("a", 2), new("b", 3), new("b", 4) };
        var all = new CollectionObserver().ObserveReadOnlyList(runners);
        var groups = isLookup ? null : all.ObserveGroupBy(runner => runner.Name);
        var lookup = isLookup ? all.ObserveToLookup(runner => runner.Name) : null;
        var bibs = new[] { "a", "b" }.Select(name => (groups?.Single(group => group.Key == name) ?? lookup![name]).ObserveSelect(runner => Noted(made, runner.Minutes))).ToArray();
        void assertBelong()
        {
            Assert.AreEqual(runners.Count, bibs.Sum(those => those.Count));
            CollectionAssert.AreEquivalent(bibs.SelectMany(those => those).ToArray(), made.Where(bib => !bib.IsDisposed).ToArray());
        }
        runners[1].Name = "b";
        assertBelong();
        Assert.HasCount(5, made);
        runners[1].Name = "a";
        assertBelong();
        runners[3].Minutes = 5;
        assertBelong();
        runners.RemoveAt(1);
        assertBelong();
    }

    [return: DisposeWhenDiscarded]
    static Wrapper<int> Noted(List<Wrapper<int>> made, int value)
    {
        var bib = new Wrapper<int>(value);
        made.Add(bib);
        return bib;
    }
}
