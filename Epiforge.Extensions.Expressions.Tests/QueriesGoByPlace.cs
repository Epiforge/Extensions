namespace Epiforge.Extensions.Expressions.Tests;

[TestClass]
public class QueriesGoByPlace
{
    static ObservableRangeCollection<int> Numbers(int count) =>
        new(Enumerable.Range(0, count));

    [TestMethod]
    [DataRow(3, null, DisplayName = "take 3")]
    [DataRow(-2, null, DisplayName = "take all but 2")]
    [DataRow(null, 2, DisplayName = "skip 2")]
    [DataRow(null, -3, DisplayName = "skip all but 3")]
    [DataRow(null, null, DisplayName = "a slice without either end")]
    public void AsSlicesDo(int? take, int? skip)
    {
        var numbers = Numbers(6);
        var all = Race.Observe(numbers);
        var slice = take is { } taken ? all.ObserveTake(taken) : skip is { } skipped ? all.ObserveSkip(skipped) : all.ObserveSlice(1..^1);
        var follower = new Follower<int>(slice);
        slice.CollectionChanged += (_, _) => Assert.IsTrue(take is not 3 || slice.Count <= 3, "no more than it may show");
        var edits = 0;
        void AssertIsRight()
        {
            var expected = take is { } taken ? taken < 0 ? numbers.SkipLast(-taken) : numbers.Take(taken) : skip is { } skipped ? skipped < 0 ? numbers.TakeLast(-skipped) : numbers.Skip(skipped) : numbers.Skip(1).SkipLast(1);
            CollectionAssert.AreEqual(expected.ToList(), slice.ToList(), $"edit {edits}");
            CollectionAssert.AreEqual(slice.ToList(), follower.Copy, $"who followed, edit {edits}");
        }
        Assert.AreEqual(0, all.ObserveSlice(4..2).Count);
        foreach (var edit in (Action[])
        [
            () => numbers.Insert(0, 10),
            () => numbers.Insert(3, 11),
            () => numbers.Add(12),
            () => numbers.Move(0, 8),
            () => numbers.Move(8, 0),
            () => numbers.Move(1, 3),
            () => numbers.Move(7, 2),
            () => numbers.Move(2, 6),
            () => numbers.MoveRange(1, 4, 3),
            () => numbers.MoveRange(5, 0, 2),
            () => numbers.InsertRange(2, [20, 21, 22, 23]),
            () => numbers.ReplaceRange(1, 3, [30, 31]),
            () => numbers[1] = 40,
            () => numbers[^2] = 41,
            () => numbers.RemoveRange(0, 5),
            () => numbers.RemoveAt(numbers.Count - 1),
            () => numbers.RemoveRange(0, numbers.Count - 1),
            () => numbers.RemoveAt(0),
            () => numbers.AddRange([50, 51, 52, 53, 54])
        ])
        {
            ++edits;
            edit();
            AssertIsRight();
        }
        Assert.AreEqual(0, follower.Resets);
        numbers.Reset([60, 61, 62, 63, 64, 65, 66]);
        AssertIsRight();
    }

    [TestMethod]
    public void AndTellOnlyOfWhatTheyShow()
    {
        var numbers = Numbers(100);
        var told = new List<string>();
        Race.Observe(numbers).ObserveSlice(10..13).CollectionChanged += (_, e) => told.Add($"{e.Action} {string.Join(' ', (e.OldItems ?? Array.Empty<int>()).Cast<int>())}>{string.Join(' ', (e.NewItems ?? Array.Empty<int>()).Cast<int>())}");
        numbers.Add(100);
        numbers.Move(20, 90);
        numbers.Move(5, 2);
        numbers.RemoveAt(50);
        Assert.AreEqual(0, told.Count);
        numbers.Move(10, 12);
        numbers.Insert(0, -1);
        Assert.AreEqual("Move 10>10, Remove 10>, Add >9", string.Join(", ", told));
    }

    [TestMethod]
    public void SoThatEqualsKeepTheirOrderInAnOrderingAbove()
    {
        var race = new Race(50, 70, 40);
        var ranked = race.All.ObserveConcat(race.All).ObserveSkip(1).ObserveOrderBy(runner => runner.Minutes / 100);
        race.Runners.Move(2, 0);
        CollectionAssert.AreEqual(race.Runners.Concat(race.Runners).Skip(1).ToList(), ranked.ToList());
    }

    [TestMethod]
    public void ThoughOneOfTheirListsIsAhead()
    {
        var (one, other) = (new ObservableCollection<int> { 1, 2 }, new ObservableCollection<int> { 10, 11, 12 });
        var both = Race.Observe(one).ObserveConcat(Race.Observe(other));
        both.ObserveWhere(number => number > 0).CollectionChanged += (_, _) =>
        {
            if (other.Count == 3)
                other.RemoveAt(0);
        };
        var three = both.ObserveTake(3);
        var follower = new Follower<int>(three);
        one.RemoveAt(0);
        Assert.AreEqual("2, 11, 12", string.Join(", ", three));
        CollectionAssert.AreEqual(three.ToList(), follower.Copy);
    }

    [TestMethod]
    public void ThoughOneOfTwoPlacesOfAnElementComesAndGoesMeanwhile()
    {
        var race = new Race(50, 70);
        var ranked = race.All.ObserveConcat(race.All).ObserveSkip(1).ObserveOrderBy(runner => runner.Minutes / 100);
        var follower = new Follower<Runner>(ranked);
        var isDone = false;
        ranked.CollectionChanged += (_, _) =>
        {
            if (isDone)
                return;
            isDone = true;
            race.Runners.Insert(0, new("twice", 60));
            race.Runners.Insert(0, new("passing", 60));
            race.Runners.RemoveAt(0);
        };
        race.Runners[0].Minutes = 150;
        Assert.IsTrue(isDone);
        CollectionAssert.AreEqual(race.Runners.Concat(race.Runners).Skip(1).OrderBy(runner => runner.Minutes / 100).ToList(), ranked.ToList());
        CollectionAssert.AreEqual(ranked.ToList(), follower.Copy);
    }

    [TestMethod]
    public void AsElementsWithAnotherBeforeOrBehindThemDo()
    {
        var numbers = Numbers(2);
        var all = Race.Observe(numbers);
        var (before, behind) = (all.ObservePrepend(-1), all.ObserveAppend(9));
        var followers = new[] { new Follower<int>(before), new Follower<int>(behind) };
        numbers.Add(2);
        numbers.RemoveAt(0);
        Assert.AreEqual("-1, 1, 2 | 1, 2, 9", $"{string.Join(", ", before)} | {string.Join(", ", behind)}");
        CollectionAssert.AreEqual(before.ToList(), followers[0].Copy);
        CollectionAssert.AreEqual(behind.ToList(), followers[1].Copy);
    }

    [TestMethod]
    public void WhenEachChangeIsToldByItself()
    {
        var numbers = Numbers(8);
        var each = Race.Observe(numbers).ObserveIndividualChanges();
        var follower = new Follower<int>(each);
        each.CollectionChanged += (_, e) => Assert.IsTrue(e.OldItems is null or { Count: 1 } && e.NewItems is null or { Count: 1 }, $"{e.OldItems?.Count} {e.NewItems?.Count}");
        foreach (var edit in (Action[])
        [
            () => numbers.InsertRange(2, [20, 21, 22]),
            () => numbers.MoveRange(1, 5, 3),
            () => numbers.MoveRange(6, 2, 4),
            () => numbers.MoveRange(2, 3, 4),
            () => numbers.ReplaceRange(1, 4, [30, 31]),
            () => numbers.ReplaceRange(1, 2, [40, 41, 42]),
            () => numbers.RemoveRange(3, 4)
        ])
        {
            edit();
            CollectionAssert.AreEqual(numbers.ToList(), each.ToList());
            CollectionAssert.AreEqual(numbers.ToList(), follower.Copy);
        }
        Assert.AreEqual(0, follower.Resets);
    }

    [TestMethod]
    public void WhereOneElementIsWanted()
    {
        var numbers = Numbers(0);
        var all = Race.Observe(numbers);
        var wanted = new (string Name, IObservableScalarQuery<int> Query)[]
        {
            ("first", all.ObserveFirst()),
            ("first odd", all.ObserveFirst(number => number % 2 == 1)),
            ("first or none", all.ObserveFirstOrDefault()),
            ("first odd or none", all.ObserveFirstOrDefault(number => number % 2 == 1)),
            ("last", all.ObserveLast()),
            ("last odd", all.ObserveLast(number => number % 2 == 1)),
            ("last or none", all.ObserveLastOrDefault()),
            ("last odd or none", all.ObserveLastOrDefault(number => number % 2 == 1)),
            ("single", all.ObserveSingle()),
            ("single odd", all.ObserveSingle(number => number % 2 == 1)),
            ("single or none", all.ObserveSingleOrDefault()),
            ("single odd or none", all.ObserveSingleOrDefault(number => number % 2 == 1)),
            ("second", all.ObserveElementAt(1)),
            ("last but one", all.ObserveElementAt(-2)),
            ("second or none", all.ObserveElementAtOrDefault(1)),
            ("last but one or none", all.ObserveElementAtOrDefault(-2)),
            ("middle", all.ObserveElementAt(count => count / 2))
        };
        string Now() =>
            string.Join(", ", wanted.Select(one => one.Query.Evaluation is var (fault, result) && fault is null ? $"{result}" : $"{(result == 0 ? "" : result)}!"));
        Assert.AreEqual("!, !, 0, 0, !, !, 0, 0, !, !, 0, 0, !, !, 0, 0, !", Now());
        numbers.Add(7);
        Assert.AreEqual("7, 7, 7, 7, 7, 7, 7, 7, 7, 7, 7, 7, !, !, 0, 0, 7", Now());
        numbers.Insert(0, 4);
        Assert.AreEqual("4, 7, 4, 7, 7, 7, 7, 7, !, 7, !, 7, 7, 4, 7, 4, 7", Now());
        numbers.Add(9);
        Assert.AreEqual("4, 7, 4, 7, 9, 9, 9, 9, !, !, !, !, 7, 7, 7, 7, 7", Now());
        numbers.Move(2, 0);
        Assert.AreEqual("9, 9, 9, 9, 7, 7, 7, 7, !, !, !, !, 4, 4, 4, 4, 4", Now());
        numbers.Reset([]);
        Assert.AreEqual("!, !, 0, 0, !, !, 0, 0, !, !, 0, 0, !, !, 0, 0, !", Now());
    }

    [TestMethod]
    public void AndTellOfAnotherElementAlone()
    {
        var numbers = Numbers(5);
        var all = Race.Observe(numbers);
        var (first, single) = (all.ObserveFirst(), all.ObserveSingle());
        var told = 0;
        first.PropertyChanged += (_, _) => ++told;
        single.PropertyChanged += (_, _) => ++told;
        numbers.Add(5);
        numbers.Move(1, 3);
        numbers.RemoveAt(2);
        Assert.AreEqual(0, told, "the same first, and still several");
        numbers.RemoveAt(0);
        Assert.AreEqual(1, told);
    }

    [TestMethod]
    public void AndAValueMadeBetweenTwoStepsIsOfWhatStandsThere()
    {
        var numbers = new ObservableCollection<int> { 10, 20, 30, 40 };
        var three = new CollectionObserver().ObserveReadOnlyList(numbers).ObserveTake(3);
        var values = new List<(IObservableScalarQuery<int> Value, Func<int> Expected)>();
        var atFirst = new List<((Exception? Fault, int Result) Found, int Expected)>();
        three.CollectionChanged += (_, _) =>
        {
            values.Add((three.ObserveSum(), () => three.Sum()));
            values.Add((three.ObserveCount(), () => three.Count));
            values.Add((three.ObserveLast(), () => three.Last()));
            values.Add((three.ObserveSum().ObserveTransform(sum => sum * 2), () => three.Sum() * 2));
            atFirst.AddRange(values.TakeLast(4).Select(one => (one.Value.Evaluation, one.Expected())));
        };
        numbers.Insert(0, 5);
        Assert.HasCount(8, atFirst);
        foreach (var (found, expected) in atFirst)
            Assert.AreEqual((null, expected), found);
        foreach (var (value, expected) in values)
            Assert.AreEqual((null, expected()), value.Evaluation);
    }
}
