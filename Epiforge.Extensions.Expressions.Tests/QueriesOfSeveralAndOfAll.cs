namespace Epiforge.Extensions.Expressions.Tests;

[TestClass]
public class QueriesOfSeveralAndOfAll
{
    [TestMethod]
    [DataRow("a handler of the concat")]
    [DataRow("a handler of its first query")]
    [DataRow("nobody's handler")]
    public void AConcatWhichWasDisposedOfShowsWhatItsQueriesHold(string by)
    {
        var (some, others) = (new ObservableRangeCollection<int> { 1, 2 }, new ObservableRangeCollection<int> { 7, 8 });
        var (first, second) = (Race.Observe(some), Race.Observe(others));
        void dispose(IObservableCollectionQuery<int> concat)
        {
            others.Insert(0, 6);
            others.Insert(0, 5);
            concat.Dispose();
        }
        IObservableCollectionQuery<int>? both = null;
        var isDisposing = by == "a handler of its first query";
        first.CollectionChanged += (_, _) =>
        {
            if (!isDisposing)
                return;
            isDisposing = false;
            dispose(both!);
        };
        both = first.ObserveConcat(second);
        using var stays = second.ObserveConcat(first);
        if (by == "a handler of the concat")
            both.CollectionChanged += (_, _) => dispose(both);
        if (by == "nobody's handler")
            dispose(both);
        some.Add(3);
        Assert.AreEqual("1, 2, 3, 5, 6, 7, 8", string.Join(", ", both));
        some.RemoveAt(0);
        others.RemoveAt(3);
        others.RemoveAt(0);
        Assert.AreEqual("2, 3, 6, 7", string.Join(", ", both));
        Assert.AreEqual(4, both.Count);
        Assert.AreEqual(7, both[3]);
        Assert.AreEqual("6, 7, 2, 3", string.Join(", ", stays));
    }

    [TestMethod]
    public void AConcatFollowsBothOfItsQueries()
    {
        var race = new Race(50, 70, 40, 65);
        var both = race.Ranked.ObserveConcat(race.All);
        var twice = race.Fast.ObserveConcat(race.Fast);
        var quick = both.ObserveWhere(runner => runner.Minutes < 45);
        var followers = new[] { new Follower<Runner>(both), new Follower<Runner>(twice), new Follower<Runner>(quick) };
        foreach (var edit in new Action[]
        {
            () => race.Runners.Insert(1, new("late", 44)),
            () => race.Runners[0].Minutes = 30,
            () => race.Runners.MoveRange(0, 2, 2),
            () => race.Runners.ReplaceRange(1, 2, [new("new", 41), new("newer", 90), new("newest", 20)]),
            () => race.Runners.RemoveAt(0),
            () => race.Runners.Reset([new("one", 42), new("two", 71)]),
            () => race.Runners.Add(new("three", 33))
        })
        {
            edit();
            CollectionAssert.AreEqual(race.Ranked.Concat(race.Runners).ToList(), both.ToList());
            CollectionAssert.AreEqual(race.Fast.Concat(race.Fast).ToList(), twice.ToList());
            CollectionAssert.AreEqual(both.Where(runner => runner.Minutes < 45).ToList(), quick.ToList());
            CollectionAssert.AreEqual(both.ToList(), followers[0].Copy);
            CollectionAssert.AreEqual(twice.ToList(), followers[1].Copy);
            CollectionAssert.AreEqual(quick.ToList(), followers[2].Copy);
        }
        race.AssertIsRight();
    }

    [TestMethod]
    public void AQueryBuiltWhileItsSourceTellsMissesNothingAndTakesNothingTwice()
    {
        var race = new Race(50, 70, 40);
        var both = race.Fast.ObserveConcat(race.All);
        IObservableCollectionQuery<Runner>? built = null;
        IObservableCollectionQuery<Runner>? builtOverBoth = null;
        both.CollectionChanged += (_, _) => builtOverBoth ??= both.ObserveWhere(runner => runner.Minutes < 60);
        race.Fast.PropertyChanged += (_, _) => built ??= race.All.ObserveConcat(race.Fast).ObserveWhere(runner => runner.Minutes < 60);
        race.Runners.Add(new("late", 45));
        race.Runners[1].Minutes = 35;
        CollectionAssert.AreEqual(race.Fast.Concat(race.Fast).ToList(), built!.ToList());
        CollectionAssert.AreEqual(built!.ToList(), builtOverBoth!.ToList());
        race.AssertIsRight();
    }

    [TestMethod]
    public void AConcatShowsWhatItToldWhileWhatIsBelowIsAhead()
    {
        foreach (var make in new Func<Race, IObservableCollectionQuery<Runner>>[]
        {
            race => race.All,
            race => race.All.ObserveWhere(runner => runner.Minutes >= 60),
            race => race.All.ObserveOrderBy(runner => runner.Name!),
            race => race.All.ObserveConcat(race.All)
        })
        {
            var race = new Race(50, 70, 40, 80);
            var below = make(race);
            var both = race.Fast.ObserveConcat(below);
            var follower = new Follower<Runner>(both);
            var hasEdited = false;
            both.CollectionChanged += (_, _) =>
            {
                if (hasEdited)
                    return;
                hasEdited = true;
                race.Runners[3].Minutes = 45;
                race.Runners.RemoveAt(0);
                race.Runners.Reset([new("one", 42), new("two", 71)]);
                race.Runners.AddRange([new("three", 90), new("four", 30)]);
            };
            void AssertIsAsTold()
            {
                CollectionAssert.AreEqual(follower.Copy, both.ToList());
                CollectionAssert.AreEqual(follower.Copy, Enumerable.Range(0, both.Count).Select(i => both[i]).ToList());
            }
            both.CollectionChanged += (_, _) => AssertIsAsTold();
            both.PropertyChanging += (_, _) => AssertIsAsTold();
            race.Runners[2].Minutes = 65;
            CollectionAssert.AreEqual(race.Fast.Concat(below).ToList(), both.ToList());
            CollectionAssert.AreEqual(both.ToList(), follower.Copy);
            race.AssertIsRight();
        }
    }

    [TestMethod]
    public void AConcatShowsTheFaultsOfBothOfItsQueries()
    {
        var race = new Race(50, 70, 40);
        var none = new Runner("none", 0);
        var first = race.All.ObserveWhere(runner => 100 / runner.Minutes > 0);
        var second = race.All.ObserveOrderBy(runner => 100 / (runner.Minutes - 70));
        var both = first.ObserveConcat(second);
        Assert.IsNotNull(both.OperationFault);
        race.Runners.Add(none);
        Assert.AreEqual(2, ((AggregateException)both.OperationFault).InnerExceptions.Count);
        race.Runners.Remove(none);
        race.Runners[1].Minutes = 71;
        Assert.IsNull(both.OperationFault);
    }

    [TestMethod]
    public void ASumFollowsItsElements()
    {
        var race = new Race(50, 70, 40);
        var sum = race.Fast.ObserveSum(runner => runner.Minutes);
        var seen = new List<int>();
        sum.PropertyChanged += (_, _) =>
        {
            seen.Add(sum.Evaluation.Result);
            Assert.AreEqual(sum.Evaluation.Fault is null ? race.Fast.Sum(runner => runner.Minutes) : 0, sum.Evaluation.Result);
        };
        race.Runners[0].Minutes = 55;
        race.Runners[1].Minutes = 20;
        race.Runners.Move(0, 2);
        race.Runners.RemoveAt(0);
        Assert.AreEqual("95, 115, 95", string.Join(", ", seen));
        race.Runners[0].Asked = () => throw new InvalidOperationException("no");
        race.Runners[0].Minutes = 10;
        Assert.AreEqual("no", sum.Evaluation.Fault!.GetBaseException().Message);
        race.Runners[0].Asked = null;
        race.Runners[0].Minutes = 11;
        Assert.AreEqual((null, 66), sum.Evaluation);
        race.Runners.Clear();
        Assert.AreEqual((null, 0), sum.Evaluation);
        race.Runners.AddRange([new("a", 10), new("b", 20), new("c", 30), new("d", 40)]);
        race.Runners.RemoveAt(0);
        race.Runners.RemoveAt(2);
        Assert.AreEqual((null, 50), sum.Evaluation);
        race.AssertIsRight();
    }

    [TestMethod]
    public void ASumComesBackFromWhereItCannotBeMade()
    {
        var prices = new ObservableCollection<decimal> { decimal.MaxValue, 1 };
        var heights = new ObservableCollection<double> { 1, 2 };
        var counts = new ObservableCollection<int?> { 1, null, 2 };
        var price = Race.Observe(prices).ObserveSum();
        var height = Race.Observe(heights).ObserveSum();
        var count = Race.Observe(counts).ObserveSum();
        Assert.IsInstanceOfType<OverflowException>(price.Evaluation.Fault);
        prices[0] = 5;
        Assert.AreEqual((null, 6m), price.Evaluation);
        heights.Add(double.PositiveInfinity);
        heights.RemoveAt(2);
        Assert.AreEqual((null, 3d), height.Evaluation);
        counts.RemoveAt(0);
        Assert.AreEqual((null, 2), count.Evaluation);
        var large = new ObservableCollection<int> { int.MaxValue, 1 };
        var largest = new ObservableCollection<long> { long.MaxValue, 1 };
        var narrow = new ObservableCollection<float> { 16777216f, 1f, 1f };
        var tenths = new ObservableCollection<double> { 0.1, 0.2, 0.3 };
        var (sum, longest, single, tenth) = (Race.Observe(large).ObserveSum(), Race.Observe(largest).ObserveSum(), Race.Observe(narrow).ObserveSum(), Race.Observe(tenths).ObserveSum(value => value));
        Assert.IsInstanceOfType<OverflowException>(sum.Evaluation.Fault);
        Assert.IsInstanceOfType<OverflowException>(longest.Evaluation.Fault);
        large.Add(-1);
        largest[1] = 0;
        Assert.AreEqual((null, int.MaxValue), sum.Evaluation);
        Assert.AreEqual((null, long.MaxValue), longest.Evaluation);
        Assert.AreEqual((null, narrow.Sum()), single.Evaluation);
        while (tenths.Count > 0)
            tenths.RemoveAt(0);
        Assert.AreEqual((null, 0d), tenth.Evaluation);
    }

    [TestMethod]
    public void WhatCannotBeMadeLeavesNothingBehind()
    {
        var names = new ObservableCollection<string>();
        var all = Race.Observe(names);
        Assert.ThrowsExactly<InvalidOperationException>(() => all.ObserveSum());
        names.Add("a");
        Assert.ThrowsExactly<InvalidOperationException>(() => all.ObserveSum(name => name + "b"));
        names.Add("b");
        CollectionAssert.AreEqual(names, all.ToList());
        var loads = new ObservableCollection<Load> { new(60), new(70) };
        var load = Race.Observe(loads).ObserveSum();
        Assert.IsInstanceOfType<ArgumentException>(load.Evaluation.Fault);
        loads.RemoveAt(0);
        Assert.AreEqual((null, new Load(70)), load.Evaluation);
        loads[0] = new(13);
        Assert.IsNotNull(load.Evaluation.Fault, "their own equality throws");
    }

    [TestMethod]
    public void AsAnAverageInWhichSomeCountForMore()
    {
        var runners = new ObservableRangeCollection<Runner>([new("a", 10) { TimesAsked = 1 }, new("b", 20) { TimesAsked = 3 }]);
        var sum = Race.Observe(runners).ObserveSum(runner => new Weighted((decimal)runner.Minutes * runner.TimesAsked, runner.TimesAsked));
        var average = sum.ObserveTransform(sum => sum.Total / sum.Weight);
        Assert.AreEqual(17.5m, average.Evaluation.Result);
        runners[0].TimesAsked = 7;
        Assert.AreEqual(13m, average.Evaluation.Result);
        runners.Clear();
        Assert.IsInstanceOfType<DivideByZeroException>(average.Evaluation.Fault);
        runners.Add(new("c", 30) { TimesAsked = 2 });
        Assert.AreEqual((null, 30m), average.Evaluation);
    }

    readonly record struct Weighted(decimal Total, decimal Weight)
    {
        public static Weighted operator +(Weighted x, Weighted y) =>
            new(x.Total + y.Total, x.Weight + y.Weight);

        public static Weighted operator -(Weighted x, Weighted y) =>
            new(x.Total - y.Total, x.Weight - y.Weight);
    }

    readonly struct Load(int weight) :
        IEquatable<Load>
    {
        readonly int weight = weight;

        public static Load operator +(Load x, Load y) =>
            x.weight + y.weight is var sum && sum <= 100 ? new(sum) : throw new ArgumentException("too much");

        public static Load operator -(Load x, Load y) =>
            new(x.weight - y.weight);

        public bool Equals(Load other) =>
            weight != 13 && other.weight != 13 ? weight == other.weight : throw new NotSupportedException();

        public override bool Equals(object? obj) =>
            obj is Load other && Equals(other);

        public override int GetHashCode() =>
            weight;
    }
}
