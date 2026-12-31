namespace Epiforge.Extensions.Expressions.Tests;

[TestClass]
public class OrderingsDecideBetweenElements
{
    /// <summary>
    /// Those who hear the list first ask before the lists put together have told of anything, and those who hear them last in the middle of it
    /// </summary>
    [NotByTheGraph("In a handler which is told of a change, a query the graph builds may still show what was before")]
    [DataRow(false, 0, 2)]
    [DataRow(false, 2, 0)]
    [DataRow(true, 0, 2)]
    [DataRow(true, 2, 0)]
    [TestMethod]
    public void AsTheListBelowStillShowsThem(bool isTwiceThere, int from, int to)
    {
        var runners = new ObservableCollection<Runner> { new("Ada", 50), new("Bo", 50), new("Cy", 50) };
        var all = Race.Observe(runners);
        using var first = all.ObserveSelect(runner => runner.Name);
        using var more = all.ObserveAppend(new("Di", 50));
        using var both = isTwiceThere ? more.ObserveConcat(all) : more.ObserveAppend(new("Ed", 50));
        using var last = both.ObserveSelect(runner => runner.Name);
        var made = new List<IObservableCollectionQuery<Runner>>();
        var seen = new List<string>();
        first.CollectionChanged += (_, _) => Ask();
        last.CollectionChanged += (_, _) => Ask();
        runners.Move(from, to);
        Assert.HasCount(isTwiceThere ? 3 : 2, seen);
        foreach (var pair in seen.Select(one => one.Split(" and not ")))
            Assert.AreEqual(pair[1], pair[0]);
        foreach (var ordered in made)
            CollectionAssert.AreEqual(both.ToList(), ordered.ToList());

        void Ask()
        {
            made.Add(both.ObserveOrderBy(runner => runner.Minutes));
            seen.Add($"{string.Join(", ", made[^1])} and not {string.Join(", ", both)}");
        }
    }

    [TestMethod]
    public void ByTheSecondKeyWhereTheFirstIsEqual()
    {
        var runners = new ObservableCollection<Runner> { new("Cy", 50), new("Ada", 50), new("Bo", 40) };
        var ranked = Race.Observe(runners).ObserveOrderBy((runner => runner.Minutes, true), (runner => runner.Name!, false));
        Assert.AreEqual("Ada 50, Cy 50, Bo 40", string.Join(", ", ranked));
        runners[2].Minutes = 50;
        Assert.AreEqual("Ada 50, Bo 50, Cy 50", string.Join(", ", ranked));
    }

    [TestMethod]
    public void ByWhoCameFirstWhereKeysAreEqual()
    {
        var runners = new ObservableRangeCollection<Runner> { new("Cy", 50), new("Ada", 50) };
        var ranked = Race.Observe(runners).ObserveOrderBy(runner => runner.Minutes);
        var follower = new Follower<Runner>(ranked);
        void AssertIsRight()
        {
            CollectionAssert.AreEqual(runners.OrderBy(runner => runner.Minutes).ToList(), ranked.ToList());
            CollectionAssert.AreEqual(ranked.ToList(), follower.Copy);
        }
        runners.Insert(0, new("Bo", 50));
        Assert.AreEqual("Bo 50, Cy 50, Ada 50", string.Join(", ", ranked));
        runners.Move(0, 1);
        Assert.AreEqual("Cy 50, Bo 50, Ada 50", string.Join(", ", ranked));
        runners[1].Minutes = 40;
        runners[1].Minutes = 50;
        AssertIsRight();
        runners.InsertRange(1, [new("Di", 60), new("Ed", 50), new("Flo", 60), new("Gil", 50)]);
        AssertIsRight();
        runners[0].Minutes = 60;
        AssertIsRight();
        runners.MoveRange(1, 3, 3);
        AssertIsRight();
        runners.Add(runners[1]);
        runners.Insert(3, runners[1]);
        AssertIsRight();
        runners[1].Minutes = 40;
        runners[1].Minutes = 60;
        AssertIsRight();
        runners.RemoveAt(1);
        AssertIsRight();
    }

    [TestMethod]
    [DataRow(65, 45)]
    [DataRow(41, 51, 61, 41, 51, 61, 41, 51, 61, 41, 51, 61)]
    public void ByWhoCameFirstThoughOneIsThereTwice(params int[] all)
    {
        var race = new Race(all);
        IEnumerable<Runner> Twice() => race.Runners.Concat(race.Runners.Where(runner => runner.Minutes < 60)).Concat(race.Runners.Where(runner => runner.Minutes > 70));
        var twice = race.All.ObserveConcat(race.Fast).ObserveConcat(race.All.ObserveWhere(runner => runner.Minutes > 70));
        var ranked = twice.ObserveConcat(twice).ObserveOrderBy(runner => runner.Minutes / 20);
        var told = new List<bool>();
        foreach (var queries in new[] { 2, -2 })
        {
            var below = Below(race, queries, false, () => { });
            var asTold = below.ObserveOrderBy(runner => runner.Minutes / 20);
            asTold.CollectionChanged += (_, _) => told.Add(below.OrderBy(runner => runner.Minutes / 20).SequenceEqual(asTold));
        }
        race.Runners.RemoveAt(0);
        race.Runners.Insert(1, new("new", 45));
        Assert.AreEqual("True", string.Join(", ", told.Distinct()));
        foreach (var runner in race.Runners.Reverse())
            foreach (var minutes in new[] { 65, 55, 45, 75, 50 })
            {
                runner.Minutes = minutes;
                CollectionAssert.AreEqual(Twice().Concat(Twice()).OrderBy(one => one.Minutes / 20).ToList(), ranked.ToList());
            }
    }

    [TestMethod]
    [DataRow(1)]
    [DataRow(2)]
    [DataRow(4)]
    [DataRow(-2)]
    public void ByWhoCameFirstThoughTheListIsChangedMeanwhile(int queries)
    {
        foreach (var first in edits)
            foreach (var second in edits)
            {
                var race = new Race(50, 50, 70, 50, 70, 50, 50);
                var below = Below(race, queries, false, () => { });
                var ranked = below.ObserveOrderBy(runner => runner.Minutes / 20);
                var follower = new Follower<Runner>(ranked);
                var isFirst = true;
                ranked.CollectionChanged += (_, _) =>
                {
                    if (!isFirst)
                        return;
                    isFirst = false;
                    first(race.Runners);
                    second(race.Runners);
                };
                race.Runners[6].Minutes = 30;
                CollectionAssert.AreEqual(Expected(race, queries), ranked.ToList());
                CollectionAssert.AreEqual(ranked.ToList(), follower.Copy);
                second(race.Runners);
                CollectionAssert.AreEqual(Expected(race, queries), ranked.ToList());
            }
    }

    [TestMethod]
    [DataRow(1, false)]
    [DataRow(2, false)]
    [DataRow(2, true)]
    [DataRow(4, false)]
    [DataRow(4, true)]
    [DataRow(-2, true)]
    public void ByWhoCameFirstThoughSomebodyElseHearsOfItBefore(int queries, bool isOfSome)
    {
        foreach (var edit in edits)
            foreach (var inside in edits.Concat(Enumerable.Range(0, 6).Select(i => new Action<ObservableRangeCollection<Runner>>(runners => runners[i].Minutes = runners[i].Minutes == 70 ? 50 : 70))))
            {
                var race = new Race(50, 50, 70, 50, 70, 50, 50, 70, 50, 50, 50);
                IObservableCollectionQuery<Runner>? below = null, late = null, ranked = null;
                below = Below(race, queries, isOfSome, () =>
                {
                    if (late is not null || ranked is null)
                        return;
                    late = below!.ObserveOrderBy(runner => runner.Minutes / 20);
                    inside(race.Runners);
                });
                ranked = below.ObserveOrderBy(runner => runner.Minutes / 20);
                for (var time = 0; time < 2; ++time)
                {
                    edit(race.Runners);
                    CollectionAssert.AreEqual(Expected(race, queries), ranked.ToList());
                    CollectionAssert.AreEqual(ranked.ToList(), late?.ToList() ?? ranked.ToList());
                }
            }
    }

    [TestMethod]
    public void ByWhoCameFirstThoughAKeyIsLentBeforeARemovalIsHeardOf()
    {
        for (var place = 0; place < 7; ++place)
            for (var i = 0; i < 6; ++i)
            {
                var race = new Race(50, 50, 50, 50, 50, 50, 50);
                var ranked = race.All.ObserveOrderBy(runner => runner.Minutes);
                var told = new List<string?>();
                ranked.PropertyChanged += (_, e) => told.Add(e.PropertyName);
                var isFirst = true;
                race.Fast.CollectionChanged += (_, _) =>
                {
                    if (!isFirst)
                        return;
                    isFirst = false;
                    race.Runners[i].Minutes = 70;
                    race.Runners[i].Minutes = 50;
                };
                race.Runners.RemoveAt(place);
                CollectionAssert.AreEqual(race.Runners, ranked.ToList(), $"{place} removed, {i} changed");
                CollectionAssert.DoesNotContain(told, nameof(ranked.OperationFault), $"{place} removed, {i} changed");
            }
    }

    static readonly Action<ObservableRangeCollection<Runner>>[] edits =
    [
        runners => runners.Move(0, 4),
        runners => runners.Move(4, 0),
        runners => runners.MoveRange(0, 2, 3),
        runners => runners.MoveRange(3, 0, 2),
        runners => runners.Insert(3, new("new", 50)),
        runners => runners.RemoveAt(0),
        runners => runners.RemoveAt(3),
        runners => runners.Reset([.. runners.Reverse().Skip(1)]),
        runners => runners[1].Minutes = 75,
        runners => runners[2].Minutes = 45
    ];

    /// <summary>
    /// Makes a list, a list with itself, four queries in a row, or a filter over a list with itself; and has somebody hear of its changes before it does, either of the list or of some of those in a row
    /// </summary>
    static IObservableCollectionQuery<Runner> Below(Race race, int queries, bool isOfSome, Action heardBefore)
    {
        if (!isOfSome)
            race.Fast.CollectionChanged += (_, _) => heardBefore();
        if (queries == 1)
            return race.All;
        IObservableCollectionQuery<Runner> Slow() => race.All.ObserveWhere(runner => runner.Minutes > 65);
        var some = queries == 4 ? race.All.ObserveConcat(race.Fast).ObserveConcat(Slow()) : race.All;
        if (isOfSome)
            some.ObserveOrderBy(runner => runner.Name!).CollectionChanged += (_, _) => heardBefore();
        var row = some.ObserveConcat(queries == 4 ? Slow() : some);
        return queries < 0 ? row.ObserveWhere(runner => runner.Minutes < 72) : row;
    }

    static List<Runner> Expected(Race race, int queries)
    {
        IEnumerable<Runner> all = race.Runners;
        var slow = all.Where(runner => runner.Minutes > 65);
        var below = queries switch
        {
            1 => all,
            4 => all.Concat(all.Where(runner => runner.Minutes < 60)).Concat(slow).Concat(slow),
            _ => all.Concat(all).Where(runner => queries > 0 || runner.Minutes < 72)
        };
        return [.. below.OrderBy(runner => runner.Minutes / 20)];
    }

    [TestMethod]
    public void ByWhichOneItIsThoughTheyCallThemselvesEqual()
    {
        var first = new Ticket(1, "first");
        var second = new Ticket(1, "second");
        var tickets = new ObservableCollection<Ticket> { first, second };
        var ordered = Race.Observe(tickets).ObserveOrderBy(ticket => ticket.Number);
        tickets.RemoveAt(1);
        Assert.AreSame(first, ordered.Single());
    }

    [TestMethod]
    public void WhichTheFilterBelowStillLetsThrough()
    {
        var runners = new ObservableCollection<Runner> { new("Christopher", 50), new("Bo", 40) };
        var asked = 0;
        var named = Race.Observe(runners).ObserveWhere(runner => runner.Name != null);
        var ranked = named.ObserveOrderBy(runner => runner.Name!.Length);
        ranked.PropertyChanged += (_, e) => asked += e.PropertyName == nameof(ranked.OperationFault) ? 1 : 0;
        runners[0].Name = null;
        Assert.AreEqual("Bo 40", string.Join(", ", ranked));
        Assert.AreEqual(0, asked);
    }

    sealed class Ticket(int number, string holder)
    {
        public string Holder { get; } = holder;

        public int Number { get; } = number;

        public override bool Equals(object? obj) =>
            obj is Ticket other && other.Number == Number;

        public override int GetHashCode() =>
            Number;
    }

    [TestMethod]
    public void AKeyWhichIsNullIsLessThanAnyOther()
    {
        var some = new CollectionObserver().ObserveReadOnlyList(new ObservableCollection<Runner> { new("b", 1), new(null, 2), new("a", 3) });
        CollectionAssert.AreEqual(new[] { null, "a", "b" }, some.ObserveOrderBy(one => one.Name!).Select(one => one.Name).ToArray());
        CollectionAssert.AreEqual(new[] { "b", "a", null }, some.ObserveOrderBy(one => one.Name!, true).Select(one => one.Name).ToArray());
    }

    /// <summary>
    /// A comparison of one's own often takes the other for something, since LINQ never gives it nothing
    /// </summary>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AndIsNeverComparedByTheOther(bool haveSeveral)
    {
        var some = new CollectionObserver().ObserveReadOnlyList(new ObservableCollection<Edition> { new(2), new(null), new(1) });
        var ordered = haveSeveral ? some.ObserveOrderBy((one => one.Number!, false), (one => one.Year!, false)) : some.ObserveOrderBy(one => one.Number!);
        CollectionAssert.AreEqual(new int?[] { null, 1, 2 }, ordered.Select(one => one.Year).ToArray());
        Assert.IsNull(ordered.OperationFault);
    }

    public sealed class Edition(int? year)
    {
        public Number? Number { get; } = year is { } known ? new(known) : null;

        public int? Year =>
            year;
    }

    public sealed class Number(int number) :
        IComparable
    {
        readonly int number = number;

        public int CompareTo(object? other) =>
            number.CompareTo(((Number)other!).number);
    }
}
