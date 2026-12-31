namespace Epiforge.Extensions.Expressions.Tests;

[TestClass]
public class QueriesYieldOneValue
{
    static IObservableCollectionQuery<T> Of<T>(params T[] elements) =>
        Race.Observe(new ObservableRangeCollection<T>(elements));

    [TestMethod]
    public void OfAllTheirElements()
    {
        var race = new Race([.. Enumerable.Range(0, 40).Select(i => i * 37 % 90)]);
        var all = race.All;
        var values = new (string Name, IObservableScalarQuery<int> Query, Func<IEnumerable<Runner>, int> Expected)[]
        {
            ("count", all.ObserveCount(), runners => runners.Count()),
            ("fast", all.ObserveCount(runner => runner.Minutes < 60), runners => runners.Count(runner => runner.Minutes < 60)),
            ("average", all.ObserveAverage(runner => runner.Minutes), runners => (int)runners.Average(runner => runner.Minutes)),
            ("greatest", all.ObserveMax(runner => runner.Minutes), runners => runners.Max(runner => runner.Minutes)),
            ("least", all.ObserveMin(runner => runner.Minutes), runners => runners.Min(runner => runner.Minutes)),
            ("least of concat", all.ObserveConcat(all).ObserveMin(runner => -runner.Minutes), runners => runners.Min(runner => -runner.Minutes)),
            ("folded", all.ObserveSelect(runner => runner.Minutes).ObserveAggregate(() => 7, (hash, minutes) => hash * 31 + minutes, hash => hash / 2), runners => runners.Aggregate(7, (hash, runner) => hash * 31 + runner.Minutes, hash => hash / 2))
        };
        var slowest = all.ObserveMaxBy(runner => runner.Minutes);
        var fastest = all.ObserveMinBy(runner => runner.Minutes);
        var conditions = new (IObservableScalarQuery<bool> Query, Func<IEnumerable<Runner>, bool> Expected)[]
        {
            (all.ObserveAny(), runners => runners.Any()),
            (all.ObserveAny(runner => runner.Minutes > 85), runners => runners.Any(runner => runner.Minutes > 85)),
            (all.ObserveAll(runner => runner.Minutes < 88), runners => runners.All(runner => runner.Minutes < 88))
        };
        void AssertAreRight(string after)
        {
            foreach (var (name, query, expected) in values)
                Assert.AreEqual((null, expected(race.Runners)), query.Evaluation, $"{name}, {after}");
            foreach (var (query, expected) in conditions)
                Assert.AreEqual((null, expected(race.Runners)), query.Evaluation, after);
            Assert.AreEqual(race.Runners.Max(runner => runner.Minutes), slowest.Evaluation.Result.Minutes, after);
            Assert.AreEqual(race.Runners.Min(runner => runner.Minutes), fastest.Evaluation.Result.Minutes, after);
        }
        for (var i = 0; i < 120; ++i)
        {
            race.Runners[i * 7 % race.Runners.Count].Minutes = i * 53 % 90;
            AssertAreRight($"change {i}");
            if (i % 3 == 0)
                race.Runners.RemoveAt(i * 11 % race.Runners.Count);
            else if (i % 3 == 1)
                race.Runners.InsertRange(i % race.Runners.Count, [new("late", i * 29 % 90), new("late", i * 31 % 90)]);
            else if (i % 2 == 0)
                race.Runners.Remove(slowest.Evaluation.Result);
            else
                race.Runners.Move(0, 5);
            AssertAreRight($"edit {i}");
        }
        race.Runners.Reset([new("one", 44)]);
        AssertAreRight("reset");
    }

    [TestMethod]
    public void OrAFaultWhereThereIsNone()
    {
        var numbers = new ObservableRangeCollection<int>();
        var all = Race.Observe(numbers);
        var values = new[] { all.ObserveAverage(), all.ObserveMax(), all.ObserveMin(), all.ObserveMaxBy(number => -number), all.ObserveMinBy(number => -number) };
        string Now() =>
            string.Join(", ", values.Select(value => value.Evaluation is (null, var result) ? $"{result}" : "!"));
        Assert.AreEqual("!, !, !, !, !", Now());
        numbers.AddRange([3, 8]);
        Assert.AreEqual("5, 8, 3, 3, 8", Now());
        numbers.Clear();
        Assert.AreEqual("!, !, !, !, !", Now());
        Assert.AreEqual((null, 0), all.ObserveCount().Evaluation);
        Assert.AreEqual((null, 14), all.ObserveAggregate(() => 7, (sum, number) => sum + number, sum => sum * 2).Evaluation);
        Assert.IsTrue(all.ObserveAll(number => number > 5).Evaluation.Result);
        var share = all.ObserveAll(number => 100 / number > 5);
        numbers.Add(0);
        Assert.IsInstanceOfType<EvaluationFaultException>(share.Evaluation.Fault);
        Assert.IsFalse(share.Evaluation.Result);
        numbers.RemoveAt(0);
        Assert.AreEqual((null, true), share.Evaluation);
    }

    [TestMethod]
    public void PassingOverNulls()
    {
        var numbers = new ObservableRangeCollection<int?>([null, 4, null, 9]);
        var all = Race.Observe(numbers);
        var values = new[] { all.ObserveAverage(), all.ObserveMax(), all.ObserveMin(), all.ObserveMin(Comparer<int?>.Create((x, y) => y!.Value - x!.Value)) };
        string Now() =>
            string.Join(", ", values.Select(value => value.Evaluation is (null, var result) ? result?.ToString() ?? "null" : "!"));
        Assert.AreEqual("6, 9, 4, 9", Now());
        numbers.Add(null);
        numbers.Remove(9);
        Assert.AreEqual("4, 4, 4, 4", Now());
        numbers[1] = null;
        Assert.AreEqual("null, null, null, null", Now());
        numbers.Clear();
        Assert.AreEqual("null, null, null, null", Now(), "as in LINQ, where nothing but nulls and nothing at all are alike");
        var runners = new ObservableRangeCollection<Runner>([new(null, 1), new(null, 2)]);
        var (first, last) = (Race.Observe(runners).ObserveMinBy(runner => runner.Name), Race.Observe(runners).ObserveMaxBy(runner => runner.Name));
        runners.Move(1, 0);
        Assert.AreEqual((2, 2), (first.Evaluation.Result.Minutes, last.Evaluation.Result.Minutes));
        runners.Clear();
        Assert.AreEqual((default((Exception?, Runner)), default((Exception?, Runner))), (first.Evaluation, last.Evaluation));
    }

    [TestMethod]
    public void AnAverageOfWhatTheirSumIsTooLargeFor()
    {
        Assert.AreEqual(int.MaxValue, Of(int.MaxValue, int.MaxValue).ObserveAverage().Evaluation.Result);
        Assert.AreEqual(1.5m, Of(1m, 2m).ObserveAverage().Evaluation.Result);
        Assert.AreEqual(1.5, Of(1, 2).ObserveAverage(number => (double)number).Evaluation.Result);
        Assert.AreEqual(TimeSpan.FromHours(1.5), Of(TimeSpan.FromHours(1), TimeSpan.FromHours(2)).ObserveAverage().Evaluation.Result);
    }

    [TestMethod]
    public void WhichComesBackOnceAllCanBeCompared()
    {
        var things = new ObservableRangeCollection<object>([3, 5, 4]);
        var greatest = Race.Observe(things).ObserveMax();
        things.Add("five");
        Assert.IsNotNull(greatest.Evaluation.Fault);
        Assert.IsNull(greatest.Evaluation.Result);
        things.Add(7);
        things.Remove("five");
        Assert.AreEqual((null, 7), greatest.Evaluation);
        Assert.ThrowsExactly<ArgumentException>(() => Of(this).ObserveSelect(_ => new Uncomparable()).ObserveMin());
    }

    [TestMethod]
    public void AndTellOnlyWhereItIsAnother()
    {
        var race = new Race(50, 70, 40);
        var told = 0;
        foreach (var query in new[] { race.All.ObserveMax(runner => runner.Minutes), race.All.ObserveCount(), race.All.ObserveCount(runner => runner.Minutes < 60) })
            query.PropertyChanged += (_, _) => ++told;
        race.Runners[0].Minutes = 55;
        race.Runners[2] = new("another", 41);
        race.Runners.Move(0, 2);
        Assert.AreEqual(0, told);
        race.Runners.Add(new("slow", 90));
        Assert.AreEqual(2, told);
    }

    /// <summary>
    /// One change of a list may take several steps of a query over it, between which that holds what the list never did
    /// </summary>
    [TestMethod]
    public void AndNeverTellWhatTheirListNeverHeld()
    {
        var race = new Race(50, 70, 40, 80);
        var all = race.All;
        var limit = new Runner("limit", 45);
        var expressions = new ExpressionObserver();
        var first3 = all.ObserveTake(3);
        var counts = new (string Of, IObservableScalarQuery<int> Count, Func<Runner[], int> Expected)[]
        {
            ("the first 3", first3.ObserveCount(), runners => Math.Min(3, runners.Length)),
            ("those of the first 3 which are slow", first3.ObserveWhere(runner => runner.Minutes >= 60).ObserveCount(), runners => runners.Take(3).Count(runner => runner.Minutes >= 60)),
            ("the first 3 and all", first3.ObserveConcat(all.ObserveIndividualChanges()).ObserveOrderBy(runner => runner.Minutes).ObserveCount(), runners => Math.Min(3, runners.Length) + runners.Length),
            ("each by itself", all.ObserveIndividualChanges().ObserveSum(runner => 1), runners => runners.Length),
            ("in order", all.ObserveOrderBy(runner => runner.Minutes).ObserveCount(), runners => runners.Length),
            ("the fastest of all in order", all.ObserveOrderBy(runner => runner.Minutes).ObserveFirst().ObserveTransform(runner => runner.Minutes), runners => runners.Min(runner => runner.Minutes)),
            ("above the limit", all.ObserveWhere(runner => runner.Minutes > limit.Minutes).ObserveCount(), runners => runners.Count(runner => runner.Minutes > limit.Minutes)),
            ("beyond the limit", all.ObserveSelect(runner => runner.Minutes > limit.Minutes ? 1 : 0).ObserveSum(), runners => runners.Count(runner => runner.Minutes > limit.Minutes))
        };
        var told = new List<string>();
        foreach (var (of, count, _) in counts)
            count.PropertyChanged += (_, _) => told.Add($"{of} {count.Evaluation.Result}");
        using var read = expressions.Observe(() => first3.Count);
        using var enumerated = expressions.Observe(() => first3.ToArray().Length);
        read.PropertyChanged += (_, _) => told.Add($"read {read.Evaluation.Result}");
        enumerated.PropertyChanged += (_, _) => told.Add($"enumerated {enumerated.Evaluation.Result}");
        var fewer = expressions.ConditionAsync(() => first3.Count < 3);
        void AssertTellsOnce(Action change, string what)
        {
            var before = counts.Select(count => count.Expected([.. race.Runners])).ToArray();
            told.Clear();
            change();
            var expected = counts.Select((count, i) => (count.Of, Before: before[i], Now: count.Expected([.. race.Runners]))).Where(count => count.Before != count.Now).Select(count => $"{count.Of} {count.Now}");
            Assert.AreEqual(string.Join(", ", expected.OrderBy(one => one)), string.Join(", ", told.OrderBy(one => one)), what);
        }
        AssertTellsOnce(() => race.Runners.Insert(0, new("a", 60)), "one before the edge");
        AssertTellsOnce(() => race.Runners.InsertRange(1, [new("b", 30), new("c", 90), new("d", 55)]), "several");
        AssertTellsOnce(() => race.Runners.Move(0, 6), "one over the edge");
        AssertTellsOnce(() => race.Runners[2] = new("e", 20), "one for another");
        AssertTellsOnce(() => race.Runners.ReplaceRange(1, 3, [new("f", 35), new("g", 95)]), "two for three");
        AssertTellsOnce(() => race.Runners.RemoveRange(0, 2), "some leave");
        race.Runners.Reset([new("h", 50), new("i", 90), new("j", 55), new("k", 10), new("l", 60)]);
        AssertTellsOnce(() => limit.Minutes = 65, "what is captured changes for several which aren't neighbors");
        AssertTellsOnce(() => race.Runners[1].Minutes = 10, "one goes elsewhere");
        Assert.IsFalse(fewer.IsCompleted, "there were always more than 3");
        Assert.AreEqual((3, 3), (read.Evaluation.Result, enumerated.Evaluation.Result));
        race.Runners.RemoveAt(0);
        race.Runners.RemoveRange(0, 2);
        Assert.IsTrue(fewer.IsCompletedSuccessfully);
        Assert.AreEqual((2, 2), (read.Evaluation.Result, enumerated.Evaluation.Result));
    }

    [TestMethod]
    [DataRow("a list joined with itself")]
    [DataRow("a query joined with itself")]
    [DataRow("a query joined with one below it")]
    [DataRow("two queries of a list, joined")]
    [DataRow("two queries of a joined list, joined")]
    [DataRow("two queries of what a lambda yields, joined")]
    [DataRow("two queries of what several lists have, joined")]
    [DataRow("a list judged by its own average")]
    [DataRow("a list judged by its own average, which came later")]
    [DataRow("a lambda over two queries")]
    [DataRow("a lambda over two queries of what it is given")]
    [DataRow("a lambda over a query of what it is given and another")]
    [DataRow("a lambda over another query and one of what it is given")]
    [DataRow("a lambda over a query and a value")]
    [DataRow("a lambda over a query and a value of what it is given")]
    [DataRow("a lambda over a query and a lambda over another")]
    [DataRow("a lambda over a lambda")]
    public void AndEndRightThoughAChangeComesByTwoPaths(string which)
    {
        var race = new Race(10, 50, 70, 90);
        var limit = new Runner("limit", 50);
        var observer = new ExpressionObserver();
        var joined = race.All.CollectionObserver.ObserveReadOnlyList(new List<Runner> { new("alone", 65) }).ObserveConcat(race.All);
        var (fast, slow) = (joined.ObserveWhere(runner => runner.Minutes < 60), race.All.ObserveWhere(runner => runner.Minutes >= 60));
        var average = race.All.ObserveAverage(runner => (double)runner.Minutes);
        IObservableScalarQuery<double>? later = null;
        var under = race.All.ObserveWhere(runner => limit.Minutes < 60 ? runner.Minutes < limit.Minutes : runner.Minutes < later!.Evaluation.Result);
        IObservableExpression<int> Both() =>
            observer.Observe(() => fast.Count + slow.Count);
        IEnumerable<int> Minutes() =>
            race.Runners.Select(runner => runner.Minutes);
        var told = new List<int>();
        Func<int> read;
        Func<int> expect;
        Func<int> Follow<TValue>(TValue value, Func<TValue, int> read)
            where TValue : INotifyPropertyChanged
        {
            value.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == "Evaluation")
                    told.Add(read(value));
            };
            return () => read(value);
        }
        Func<int> Sum(IObservableCollectionQuery<Runner> runners) =>
            Follow(runners.ObserveSum(runner => runner.Minutes), sum => sum.Evaluation.Result);
        Func<int> Read(IObservableExpression<int> lambda) =>
            Follow(lambda, one => one.Evaluation.Result);
        var number = 0;
        var wrong = new List<string>();
        void Try(string what, Action change)
        {
            told.Clear();
            change();
            if (told.Count > 0 && told[^1] != expect() || read() != expect())
                wrong.Add($"{what}: told {string.Join(", ", told)}, is {read()}, should be {expect()}");
        }
        switch (which)
        {
            case "a list joined with itself":
                (read, expect) = (Sum(race.All.ObserveConcat(race.All)), () => Minutes().Sum() * 2);
                break;
            case "a query joined with itself":
                var judged = race.All.ObserveWhere(runner => runner.Minutes < limit.Minutes);
                (read, expect) = (Sum(judged.ObserveConcat(judged)), () => Minutes().Where(one => one < limit.Minutes).Sum() * 2);
                break;
            case "a query joined with one below it":
                (read, expect) = (Sum(slow.ObserveSkip(1).ObserveConcat(slow)), () => Minutes().Where(one => one >= 60).Sum() + Minutes().Where(one => one >= 60).Skip(1).Sum());
                break;
            case "two queries of a list, joined":
                (read, expect) = (Sum(race.All.ObserveWhere(runner => runner.Minutes < 60).ObserveConcat(slow)), () => Minutes().Sum());
                break;
            case "two queries of a joined list, joined":
                (read, expect) = (Sum(slow.ObserveConcat(fast)), () => Minutes().Sum());
                break;
            case "two queries of what a lambda yields, joined":
                var friend = new Runner("friend", 40);
                var those = race.All.ObserveSelect(runner => runner.Minutes == 45 ? friend : runner);
                (read, expect) = (Sum(those.ObserveWhere(runner => runner.Minutes < 60).ObserveConcat(those.ObserveWhere(runner => runner.Minutes >= 60))), () => Minutes().Sum(one => one == 45 ? friend.Minutes : one));
                race.Runners.Insert(0, new("replaced", 44));
                race.Runners[0].Minutes = 45;
                Try("one which only the lambda gets to", () => friend.Minutes = 90);
                race.Runners.RemoveAt(0);
                break;
            case "two queries of what several lists have, joined":
                var each = race.All.ObserveSelectMany(runner => new[] { runner });
                (read, expect) = (Sum(each.ObserveWhere(runner => runner.Minutes < 60).ObserveConcat(each.ObserveWhere(runner => runner.Minutes >= 60))), () => Minutes().Sum());
                break;
            case "a list judged by its own average":
                (read, expect) = (Sum(race.All.ObserveWhere(runner => runner.Minutes < average.Evaluation.Result)), () => Minutes().Where(one => one < Minutes().Average()).Sum());
                break;
            case "a list judged by its own average, which came later":
                later = race.All.ObserveAverage(runner => (double)runner.Minutes);
                (read, expect) = (Sum(under), () => Minutes().Where(one => one < (limit.Minutes < 60 ? limit.Minutes : Minutes().Average())).Sum());
                limit.Minutes = 60;
                break;
            case "a lambda over two queries":
                (read, expect) = (Read(Both()), () => race.Runners.Count);
                break;
            case "a lambda over two queries of what it is given":
                (read, expect) = (Read(observer.Observe(given => given.Item1.Count + given.Item2.Count, Tuple.Create(fast, slow))), () => race.Runners.Count);
                break;
            case "a lambda over a query of what it is given and another":
                (read, expect) = (Read(observer.Observe(given => given.Item1.Count + slow.Count, Tuple.Create(fast))), () => race.Runners.Count);
                break;
            case "a lambda over another query and one of what it is given":
                (read, expect) = (Read(observer.Observe(given => slow.Count + given.Item1.Count, Tuple.Create(fast))), () => race.Runners.Count);
                break;
            case "a lambda over a query and a value of what it is given":
                (read, expect) = (Read(observer.Observe(given => given.Item1.Count * 1000 + given.Item2.Evaluation.Result, Tuple.Create(slow, race.All.ObserveSum(runner => runner.Minutes)))), () => Minutes().Count(one => one >= 60) * 1000 + Minutes().Sum());
                break;
            case "a lambda over a query and a lambda over another":
                var first = observer.Observe(() => fast.Count);
                (read, expect) = (Read(observer.Observe(() => slow.Count + first.Evaluation.Result)), () => race.Runners.Count);
                break;
            case "a lambda over a query and a value":
                var sum = race.All.ObserveSum(runner => runner.Minutes);
                (read, expect) = (Read(observer.Observe(() => slow.Count * 1000 + sum.Evaluation.Result)), () => Minutes().Count(one => one >= 60) * 1000 + Minutes().Sum());
                break;
            default:
                var both = Both();
                (read, expect) = (Read(observer.Observe(() => fast.Count * 100 + both.Evaluation.Result)), () => Minutes().Count(one => one < 60) * 100 + race.Runners.Count);
                break;
        }
        void TryAll()
        {
            Try("one more", () => race.Runners.Insert(0, new($"{++number}", 40)));
            Try("the one which joined", () => race.Runners[0].Minutes = 95);
            Try("the one which joined, back", () => race.Runners[0].Minutes = 20);
            Try("several more", () => race.Runners.AddRange([new("a", 40), new("b", 20), new("c", 80)]));
            Try("one of several", () => race.Runners[^1].Minutes = 30);
            Try("one of those there before", () => race.Runners[1].Minutes = 75);
            Try("what is captured", () => limit.Minutes += 15);
            Try("one which leaves", () => race.Runners.RemoveAt(1));
        }
        TryAll();
        Try("a reset", () => race.Runners.Reset(Enumerable.Range(0, 600).Select(i => new Runner($"r{i}", 30 + i % 60))));
        Try("one of the first after a reset", () => race.Runners[0].Minutes = 89);
        Try("one of the last after a reset", () => race.Runners[^1].Minutes = 31);
        for (var i = 0; i < 300; ++i)
            race.Runners.Insert(300, new($"i{i}", 45));
        for (var at = 0; at < race.Runners.Count; at += 50)
            Try($"number {at} once there are many", () => race.Runners[at].Minutes = race.Runners[at].Minutes < 60 ? 85 : 35);
        Try("none", race.Runners.Clear);
        Try("many at once", () => race.Runners.AddRange(Enumerable.Range(0, 900).Select(i => new Runner($"m{i}", 30 + i % 60))));
        for (var at = 10; at < race.Runners.Count; at += 100)
            Try($"number {at} of many at once", () => race.Runners[at].Minutes = race.Runners[at].Minutes < 60 ? 85 : 35);
        Try("none again", race.Runners.Clear);
        TryAll();
        Assert.AreEqual("", string.Join("\n", wrong));
    }

    [TestMethod]
    public void AndByTwoPathsThoughAnElementChangesWhileItsListDoes()
    {
        var race = new Race(10, 50);
        var twice = race.All.ObserveConcat(race.All);
        var (count, sum) = (twice.ObserveCount(), twice.ObserveSum(runner => runner.Minutes));
        race.All.CollectionChanged += (_, _) => race.Runners[0].Minutes = 20;
        race.Runners.Add(new("a", 40));
        Assert.AreEqual((6, 220), (count.Evaluation.Result, sum.Evaluation.Result));
        race.Runners[1].Minutes = 60;
        Assert.AreEqual(240, sum.Evaluation.Result);
    }

    [TestMethod]
    public void AndByTwoPathsThoughAHandlerOfEitherChangesAnElement()
    {
        var race = new Race(30, 40, 50, 60, 70, 80);
        var average = race.All.ObserveAverage(runner => (double)runner.Minutes);
        var under = race.All.ObserveWhere(runner => runner.Minutes < average.Evaluation.Result);
        var sum = under.ObserveSum(runner => runner.Minutes);
        var were = new List<int>();
        void Change(int which, int minutes)
        {
            var all = race.Runners.Select((runner, i) => i == which ? minutes : runner.Minutes).ToArray();
            were.Add(all.Where(one => one < all.Average()).Sum());
            race.Runners[which].Minutes = minutes;
        }
        var changes = new Queue<(int, int)>([(1, 95), (2, 20), (3, 25)]);
        void ChangeNext()
        {
            if (changes.TryDequeue(out var change))
                Change(change.Item1, change.Item2);
        }
        average.PropertyChanged += (_, _) => ChangeNext();
        under.CollectionChanged += (_, _) => ChangeNext();
        Change(0, 90);
        Assert.AreEqual(0, changes.Count);
        Assert.AreEqual(were[^1], sum.Evaluation.Result);
    }

    [TestMethod]
    public void AndByTwoPathsThoughAHandlerChangesAnElementWhileOneOfThemTells()
    {
        var race = new Race(30, 40, 50, 60, 70, 80);
        var more = new Runner("more", 0);
        var average = race.All.ObserveAverage(runner => (double)runner.Minutes + more.Minutes);
        var under = race.All.ObserveWhere(runner => runner.Minutes < average.Evaluation.Result);
        var sum = under.ObserveSum(runner => runner.Minutes);
        var told = new List<int>();
        sum.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == "Evaluation")
                told.Add(sum.Evaluation.Result);
        };
        under.CollectionChanged += (_, _) => race.Runners[5].Minutes = 20;
        more.Minutes = 10;
        Assert.AreEqual((140, 140), (told[^1], sum.Evaluation.Result));
    }

    [TestMethod]
    public void AndDoNotWaitForWhoIsDisposedOfMeanwhile()
    {
        var race = new Race(10, 50, 70);
        var (fast, slow) = (race.All.ObserveWhere(runner => runner.Minutes < 60), race.All.ObserveWhere(runner => runner.Minutes >= 60));
        var limit = new Runner("limit", 0);
        var both = new ExpressionObserver().Observe(() => limit.Minutes > 0 ? 0 : fast.Count + slow.Count);
        slow.CollectionChanged += (_, _) =>
        {
            limit.Minutes = 1;
            fast.Dispose();
            slow.Dispose();
        };
        race.Runners.AddRange([new("a", 40), new("b", 80)]);
        limit.Minutes = 2;
        Assert.AreEqual(0, both.Evaluation.Result);
    }

    [TestMethod]
    [DataRow("a slice")]
    [DataRow("an ordering")]
    [DataRow("single changes")]
    public void AndNeitherWhereNothingElseReadsTheList(string of)
    {
        var race = new Race(10, 20, 30, 40, 50);
        var query = of switch
        {
            "a slice" => race.All.ObserveTake(3),
            "an ordering" => race.All.ObserveOrderBy(runner => runner.Minutes),
            _ => race.All.ObserveIndividualChanges()
        };
        var sum = query.ObserveSum(runner => runner.Minutes);
        var told = new List<int>();
        sum.PropertyChanged += (_, _) => told.Add(sum.Evaluation.Result);
        race.Runners.Insert(0, new("a", 5));
        race.Runners.InsertRange(1, [new("b", 1), new("c", 60)]);
        race.Runners.RemoveRange(0, 3);
        race.Runners[1] = new("d", 90);
        CollectionAssert.AreEqual(of == "a slice" ? new[] { 35, 66, 60, 130 } : [155, 216, 150, 220], told);
    }

    [TestMethod]
    public void AndNeitherIfTheyAreMadeMeanwhile()
    {
        var race = new Race(50);
        var single = race.All.ObserveIndividualChanges();
        var (isMade, told) = (false, new List<string>());
        void Follow(string name, IObservableScalarQuery<int> count) =>
            count.PropertyChanged += (_, _) => told.Add($"{name} {count.Evaluation.Result}");
        single.CollectionChanged += (_, _) =>
        {
            if (isMade)
                return;
            isMade = true;
            Follow("single", single.ObserveCount());
            Follow("concat", single.ObserveConcat(race.Fast).ObserveCount());
        };
        race.Runners.AddRange([new("a", 80), new("b", 80), new("c", 80)]);
        Assert.AreEqual("concat 5, single 4", string.Join(", ", told.OrderBy(one => one)));
        told.Clear();
        race.Runners.RemoveRange(1, 2);
        Assert.AreEqual("concat 3, single 2", string.Join(", ", told.OrderBy(one => one)));
    }

    [TestMethod]
    public void AndNeitherIfTheirListIsChangedMeanwhile()
    {
        var race = new Race(50);
        var single = race.All.ObserveIndividualChanges();
        var (slow, others) = (single.ObserveWhere(runner => runner.Minutes >= 60), new ObservableCollection<Runner>());
        var both = race.All.CollectionObserver.ObserveReadOnlyList(others).ObserveConcat(single);
        var told = new List<string>();
        foreach (var (name, query) in new[] { ("slow", slow), ("both", both) })
        {
            var count = query.ObserveCount();
            count.PropertyChanged += (_, _) => told.Add($"{name} {count.Evaluation.Result}");
            var isFirst = true;
            query.CollectionChanged += (_, _) =>
            {
                if (isFirst)
                    race.Runners.AddRange([new("a", 80), new("b", 80), new("c", 80)]);
                isFirst = false;
            };
            told.Clear();
            if (query == slow)
                race.Runners[0].Minutes = 70;
            else
                others.Add(new("other", 40));
            Assert.AreEqual(query == slow ? "slow 1, slow 4" : "both 5, both 8, slow 7", string.Join(", ", told.OrderBy(one => one)));
        }
    }

    sealed class Uncomparable;

    [TestMethod]
    [DataRow("dispose, then replace")]
    [DataRow("replace, then dispose")]
    [DataRow("dispose")]
    public void WhichWaitsForNothingPastTheEndOfAChange(string how)
    {
        var runners = new ObservableRangeCollection<Runner>([new("a", 1), new("b", 2), new("c", 3), new("d", 4), new("e", 5)]);
        var all = new CollectionObserver().ObserveReadOnlyList(runners);
        var other = all.ObserveWhere(runner => runner.Minutes > 0);
        var first = all.ObserveTake(3);
        var team = new Team(first);
        var teams = new CollectionObserver().ObserveReadOnlyList(new[] { team });
        var both = new ExpressionObserver().Observe(() => ((IObservableCollectionQuery<Runner>)team.Runners!).Count + other.Count);
        var sum = teams.ObserveSum(team => ((IObservableCollectionQuery<Runner>)team.Runners!).Count + other.Count);
        var filtered = teams.ObserveWhere(team => ((IObservableCollectionQuery<Runner>)team.Runners!).Count + other.Count > 9).ObserveCount();
        var isFirst = true;
        first.CollectionChanged += (_, _) =>
        {
            if (!isFirst)
                return;
            isFirst = false;
            if (how.StartsWith("dispose"))
                first.Dispose();
            if (how.Contains("replace"))
                team.Runners = all.ObserveTake(4);
            first.Dispose();
        };
        runners.Insert(0, new("late", 9));
        if (how == "dispose")
            team.Runners = all.ObserveTake(4);
        Assert.AreEqual((10, 10, 1), (both.Evaluation.Result, sum.Evaluation.Result, filtered.Evaluation.Result));
        runners.Add(new("later", 9));
        Assert.AreEqual((11, 11, 1), (both.Evaluation.Result, sum.Evaluation.Result, filtered.Evaluation.Result));
        runners.RemoveRange(0, 5);
        Assert.AreEqual((4, 4, 0), (both.Evaluation.Result, sum.Evaluation.Result, filtered.Evaluation.Result));
    }

    [TestMethod]
    public void NorPastTheEndOfOneWhichACapturedValueMakes()
    {
        var limit = new Runner("limit", 2);
        var slow = new CollectionObserver().ObserveReadOnlyList(new Runner[] { new("a", 1), new("b", 2), new("c", 3), new("d", 4), new("e", 5) }).ObserveWhere(runner => runner.Minutes > limit.Minutes);
        var first = slow.ObserveTake(2);
        var team = new Team(first);
        var both = new ExpressionObserver().Observe(() => ((IObservableCollectionQuery<Runner>)team.Runners!).Count + slow.Count);
        first.CollectionChanged += (_, _) =>
        {
            if (team.Runners != first)
                return;
            first.Dispose();
            team.Runners = slow.ObserveTake(3);
        };
        Assert.AreEqual(5, both.Evaluation.Result);
        limit.Minutes = 1;
        Assert.AreEqual(7, both.Evaluation.Result);
    }

    [TestMethod]
    [DataRow("a list and a filter of it")]
    [DataRow("a filter of a list and the list")]
    [DataRow("two filters of one list")]
    [DataRow("joined with one of its own lists")]
    [DataRow("one of its own lists, read by an expression too")]
    [DataRow("an expression reads the list which is joined later")]
    [DataRow("the list of its elements is joined as well")]
    [DataRow("elements which read a query, which is read too")]
    [DataRow("an element and an expression which read one query")]
    [DataRow("a filter made once the list was joined")]
    [DataRow("an element which reads a query only later")]
    [DataRow("a captured element which reads a query only later")]
    [DataRow("a list joined in a list joined later")]
    public void WhichEndsRightThoughAPathToItCameLater(string way)
    {
        var runners = new ObservableRangeCollection<Runner>([new("a", 1), new("b", 2), new("c", 3)]);
        var observer = new CollectionObserver();
        var expressions = new ExpressionObserver();
        var all = observer.ObserveReadOnlyList(runners);
        var ran = all.ObserveWhere(runner => runner.Minutes > 0);
        var slow = all.ObserveWhere(runner => runner.Minutes > -1);
        var first = new Team(runners);
        var second = new Team();
        var teams = observer.ObserveReadOnlyList(new[] { first, second });
        IObservableCollectionQuery<Runner> Joined() => teams.ObserveSelectMany(team => team.Runners!);
        INotifyPropertyChanged count;
        switch (way)
        {
            case "a list and a filter of it":
                second.Runners = ran;
                count = Joined().ObserveCount();
                break;
            case "a filter of a list and the list":
                (first.Runners, second.Runners) = (ran, runners);
                count = Joined().ObserveCount();
                break;
            case "two filters of one list":
                (first.Runners, second.Runners) = (ran, slow);
                count = Joined().ObserveCount();
                break;
            case "joined with one of its own lists":
                first.Runners = ran;
                count = Joined().ObserveConcat(ran).ObserveCount();
                break;
            case "one of its own lists, read by an expression too":
                first.Runners = ran;
                var joined = Joined();
                count = expressions.Observe(() => joined.Count + ran.Count);
                break;
            case "an expression reads the list which is joined later":
                first.Runners = null;
                var later = Joined();
                count = expressions.Observe(() => later.Count + ran.Count);
                first.Runners = ran;
                break;
            case "the list of its elements is joined as well":
                count = all.ObserveSelectMany(runner => runner.Name == "a" ? ran : null!).ObserveConcat(all).ObserveCount();
                break;
            case "elements which read a query, which is read too":
                first.Runners = second.Runners = ran;
                var read = teams.ObserveSum(team => team == second ? 0 : ((IObservableCollectionQuery<Runner>)team.Runners!).Count);
                var counted = ran.ObserveCount();
                count = expressions.Observe(() => read.Evaluation.Result + counted.Evaluation.Result);
                break;
            case "an element and an expression which read one query":
                slow.Dispose();
                first.Runners = ran;
                var one = teams.ObserveSum(team => team == second ? 0 : ((IObservableCollectionQuery<Runner>)team.Runners!).Count);
                var other = expressions.Observe(() => ran.Count * 1);
                count = expressions.Observe(() => one.Evaluation.Result + other.Evaluation.Result);
                break;
            case "a filter made once the list was joined":
                ran.Dispose();
                slow.Dispose();
                var before = Joined();
                count = before.ObserveConcat(all.ObserveWhere(runner => runner.Minutes > -2)).ObserveCount();
                break;
            case "an element which reads a query only later":
                (first.Runners, second.Runners) = (null, null);
                var sum = teams.ObserveSum(team => team.Runners == null ? 0 : ((IObservableCollectionQuery<Runner>)team.Runners).Count);
                count = expressions.Observe(() => sum.Evaluation.Result + ran.Count);
                first.Runners = ran;
                break;
            case "a captured element which reads a query only later":
                first.Runners = null;
                var captured = expressions.Observe(() => first.Runners == null ? 0 : ((IObservableCollectionQuery<Runner>)first.Runners).Count);
                count = expressions.Observe(() => captured.Evaluation.Result + ran.Count);
                first.Runners = ran;
                break;
            default:
                first.Runners = null;
                var inner = Joined();
                var outer = observer.ObserveReadOnlyList(new[] { new Team(inner), new Team(ran) }).ObserveSelectMany(team => team.Runners!);
                count = outer.ObserveCount();
                first.Runners = slow;
                break;
        }
        var told = new List<int>();
        int Now() =>
            count is IObservableScalarQuery<int> query ? query.Evaluation.Result : ((IObservableExpression<int>)count).Evaluation.Result;
        count.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == "Evaluation")
                told.Add(Now());
        };
        void AssertEndsAt(int expected, Action change)
        {
            told.Clear();
            change();
            Assert.AreEqual((expected, expected), (told[^1], Now()));
        }
        Assert.AreEqual(6, Now());
        AssertEndsAt(8, () => runners.Add(new("late", 4)));
        if (way == "the list of its elements is joined as well")
            return;
        AssertEndsAt(4, () => runners.RemoveRange(0, 2));
        AssertEndsAt(6, () => runners.Insert(1, new("later", 5)));
    }

    [TestMethod]
    public void AndSoDoesOneWhichAnElementReachesByAPathWhichCameLater()
    {
        var runner = new Runner("a", 10);
        var all = new CollectionObserver().ObserveReadOnlyList(new[] { runner });
        var ran = all.ObserveWhere(runner => runner.Minutes > 0);
        var joined = all.CollectionObserver.ObserveReadOnlyList(new[] { new Team(ran.ObserveWhere(runner => runner.Minutes < 50)) }).ObserveSelectMany(team => team.Runners!);
        var count = joined.ObserveConcat(ran.ObserveWhere(runner => runner.Minutes < 60)).ObserveCount();
        var told = new List<int>();
        count.PropertyChanged += (_, _) => told.Add(count.Evaluation.Result);
        foreach (var (minutes, expected) in new[] { (70, 0), (20, 2), (55, 1) })
        {
            runner.Minutes = minutes;
            Assert.AreEqual((expected, expected), (told[^1], count.Evaluation.Result));
        }
    }
}
