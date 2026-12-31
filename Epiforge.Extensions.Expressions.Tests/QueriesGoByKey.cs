namespace Epiforge.Extensions.Expressions.Tests;

[TestClass]
public class QueriesGoByKey
{
    static ObservableRangeCollection<Runner> Runners(params int[] minutes) =>
        [.. minutes.Select((minutes, i) => new Runner($"runner {i}", minutes))];

    /// <summary>
    /// Yields an observer and what handlers of its queries threw
    /// </summary>
    static (CollectionObserver, List<string>) Gathering()
    {
        var thrown = new List<string>();
        var observer = new CollectionObserver();
        observer.UnhandledException += (_, e) =>
        {
            e.Handled = true;
            thrown.Add(e.Exception.Message);
        };
        return (observer, thrown);
    }

    static string Show(IEnumerable<IGrouping<int, Runner>> groupings) =>
        string.Join("; ", groupings.Select(grouping => $"{grouping.Key}: {string.Join(", ", grouping)}"));

    static string Show(IEnumerable<IObservableGrouping<int, Runner>> groupings) =>
        string.Join("; ", groupings.Select(grouping => $"{grouping.Key}: {string.Join(", ", grouping)}"));

    /// <summary>
    /// Keeps a copy of a list of groupings and of each grouping from what they announce
    /// </summary>
    sealed class Copies
    {
        public Copies(IObservableCollectionQuery<IObservableGrouping<int, Runner>> query)
        {
            this.query = query;
            groupings = new(query);
            foreach (var grouping in query)
                members.Add(grouping, new(grouping));
            query.CollectionChanged += (_, _) =>
            {
                foreach (var grouping in query)
                    if (!members.ContainsKey(grouping))
                        members.Add(grouping, new(grouping));
            };
        }

        readonly Follower<IObservableGrouping<int, Runner>> groupings;
        readonly Dictionary<IObservableGrouping<int, Runner>, Follower<Runner>> members = new(ReferenceEqualityComparer.Instance);
        readonly IObservableCollectionQuery<IObservableGrouping<int, Runner>> query;

        public void AssertAre(IEnumerable<IGrouping<int, Runner>> expected, string after = "")
        {
            Assert.AreEqual(Show(expected), Show(query), after);
            CollectionAssert.AreEqual(query.ToList(), groupings.Copy, after);
            Assert.AreEqual(query.Count, groupings.Copy.Count, after);
            foreach (var (grouping, follower) in members)
                CollectionAssert.AreEqual(grouping.ToList(), follower.Copy, $"who followed {grouping.Key}, {after}");
        }
    }

    static readonly (string What, Action<ObservableRangeCollection<Runner>> Make)[] edits =
    [
        ("one joins its like", runners => runners.Add(new("new", 21))),
        ("one joins with a new key", runners => runners.Insert(2, new("new", 70))),
        ("the first of its key joins before", runners => runners.Insert(0, new("new", 39))),
        ("the first of its key leaves", runners => runners.RemoveAt(0)),
        ("the only one of its key leaves", runners => runners.RemoveAt(4)),
        ("several join", runners => runners.InsertRange(3, Runners(31, 80, 11, 81, 90))),
        ("several leave", runners => runners.RemoveRange(1, 4)),
        ("one is replaced by its like", runners => runners[4] = new("new", 45)),
        ("one is replaced by another", runners => runners[0] = new("new", 45)),
        ("the first moves behind its like", runners => runners.Move(0, 3)),
        ("one moves before its like", runners => runners.Move(5, 1)),
        ("the first moves to the end", runners => runners.Move(0, 6)),
        ("several move", runners => runners.MoveRange(1, 4, 3)),
        ("one gets the key of another", runners => runners[0].Minutes = 31),
        ("one gets a new key", runners => runners[1].Minutes = 75),
        ("the only one gets another key", runners => runners[4].Minutes = 12),
        ("the only one gets a new key", runners => runners[4].Minutes = 77),
        ("one keeps its key", runners => runners[2].Minutes = 13),
        ("there are others", runners => runners.Reset(Runners(33, 11, 34, 88))),
        ("there are none", runners => runners.Clear())
    ];

    [TestMethod]
    public void AsLinqGroupsThemAfterEveryChange()
    {
        foreach (var (what, make) in edits)
        {
            var runners = Runners(10, 20, 11, 30, 40, 21, 31);
            var all = new CollectionObserver().ObserveReadOnlyList(runners);
            var tens = all.ObserveSelect(runner => runner.Minutes / 10);
            var (groups, lookup, distinct) = (all.ObserveGroupBy(runner => runner.Minutes / 10), all.ObserveToLookup(runner => runner.Minutes / 10), tens.ObserveDistinct());
            var (copies, lookupCopies, follower) = (new Copies(groups), new Copies(lookup), new Follower<int>(distinct));
            var counts = groups.Select(grouping => grouping.ObserveCount()).ToArray();
            void AssertAreRight(string after)
            {
                var expected = runners.GroupBy(runner => runner.Minutes / 10).ToList();
                copies.AssertAre(expected, after);
                lookupCopies.AssertAre(expected, after);
                CollectionAssert.AreEqual(runners.Select(runner => runner.Minutes / 10).Distinct().ToList(), distinct.ToList(), after);
                CollectionAssert.AreEqual(distinct.ToList(), follower.Copy, after);
                foreach (var grouping in expected)
                    Assert.AreEqual(grouping.Count(), lookup[grouping.Key].Count, after);
            }
            AssertAreRight("at first");
            make(runners);
            AssertAreRight(what);
            foreach (var (another, makeAnother) in edits)
                if (runners.Count >= 7)
                {
                    makeAnother(runners);
                    AssertAreRight($"{what}, then {another}");
                }
            foreach (var query in new IDisposable[] { groups, lookup, distinct, tens })
                query.Dispose();
            foreach (var count in counts)
                count.Dispose();
            Assert.IsFalse(runners.Any(runner => runner.IsHeard), what);
        }
    }

    [TestMethod]
    public void AndTellOfNothingWhichStaysAsItWas()
    {
        var runners = Runners(10, 20, 11, 30, 21);
        var all = new CollectionObserver().ObserveReadOnlyList(runners);
        var (groups, distinct) = (all.ObserveGroupBy(runner => runner.Minutes / 10), all.ObserveSelect(runner => runner.Minutes / 10).ObserveDistinct());
        var told = new List<string>();
        groups.CollectionChanged += (_, e) => told.Add($"groups {e.Action}");
        distinct.CollectionChanged += (_, e) => told.Add($"distinct {e.Action}");
        foreach (var grouping in groups)
            grouping.CollectionChanged += (_, e) => told.Add($"{grouping.Key} {e.Action} {e.OldStartingIndex} {e.NewStartingIndex}");
        runners.Add(new("new", 12));
        runners[2].Minutes = 13;
        runners.Move(2, 5);
        runners[4].Minutes = 32;
        Assert.AreEqual("1 Add -1 2, 1 Move 1 2, 1 Remove 1 -1, 3 Add -1 1", string.Join(", ", told.Where(one => !one.StartsWith("distinct"))));
        Assert.AreEqual(0, told.Count(one => one.StartsWith("distinct")));
        told.Clear();
        runners.Move(0, 1);
        Assert.AreEqual("distinct Move, groups Move", string.Join(", ", told.OrderBy(one => one, StringComparer.Ordinal).Select(one => one.StartsWith("distinct") ? "distinct Move" : one).Distinct()));
    }

    [TestMethod]
    public void WhereTheGroupingOfAKeyStaysTheSameInALookup()
    {
        var runners = Runners(10, 20);
        var all = new CollectionObserver().ObserveReadOnlyList(runners);
        var lookup = all.ObserveToLookup(runner => runner.Minutes / 10);
        var (third, never) = (lookup[3], lookup[9]);
        var sum = third.ObserveSum(runner => runner.Minutes);
        Assert.AreSame(third, lookup[3]);
        Assert.AreEqual((0, 2, false), (third.Count, lookup.Count, lookup.ContainsKey(3)));
        runners.Add(new("new", 35));
        Assert.AreSame(third, lookup[3]);
        Assert.AreEqual((1, 35, true), (third.Count, sum.Evaluation.Result, lookup.TryGetValue(3, out var found) && found == third));
        runners[2].Minutes = 15;
        Assert.AreEqual((0, 0, false), (third.Count, sum.Evaluation.Result, lookup.ContainsKey(3)));
        third.Dispose();
        runners[0].Minutes = 38;
        Assert.AreEqual((38, false), (sum.Evaluation.Result, third.IsDisposed));
        Assert.AreSame(third, lookup[3]);
        lookup.Dispose();
        all.Dispose();
        runners.Add(new("newer", 31));
        Assert.AreEqual((69, false), (sum.Evaluation.Result, third.IsDisposed));
        Assert.IsFalse(never.IsDisposed);
        sum.Dispose();
        Assert.IsTrue(third.IsDisposed && never.IsDisposed);
        Assert.IsFalse(runners.Any(runner => runner.IsHeard));
    }

    [TestMethod]
    public void WhereAGroupingEndsWithItsLastElement()
    {
        var runners = Runners(10, 20);
        var groups = new CollectionObserver().ObserveReadOnlyList(runners).ObserveGroupBy(runner => runner.Minutes / 10);
        var first = groups[0];
        runners[0].Minutes = 25;
        Assert.IsTrue(first.IsDisposed);
        runners[0].Minutes = 11;
        Assert.AreNotSame(first, groups[0]);
        var second = groups[1];
        runners[1] = new("new", 22);
        Assert.AreSame(second, groups[1]);
        runners.Reset(Runners(23, 24));
        Assert.AreSame(second, groups[0]);
        Assert.AreEqual((2, false), (second.Count, second.IsDisposed));
    }

    [TestMethod]
    public void AndAValueOverAllGroupingsIsToldOfAChangeOnce()
    {
        var runners = Runners(10, 20, 11, 30);
        var all = new CollectionObserver().ObserveReadOnlyList(runners);
        var groups = all.ObserveGroupBy(runner => runner.Minutes / 10);
        var lookup = all.ObserveToLookup(runner => runner.Minutes / 10);
        var (one, two) = (lookup[1], lookup[2]);
        var told = new List<string>();
        void Note<T>(string what, IObservableScalarQuery<T> value) =>
            value.PropertyChanged += (_, _) => told.Add($"{what} {value.Evaluation.Result}");
        Note("joined", groups.ObserveSelectMany(grouping => grouping).ObserveCount());
        Note("both", one.ObserveConcat(two).ObserveCount());
        Note("counted", groups.ObserveSelect(grouping => grouping.Count).ObserveSum());
        Note("large", groups.ObserveWhere(grouping => grouping.Count > 1).ObserveCount());
        Note("distinct", all.ObserveSelect(runner => runner.Minutes / 10).ObserveDistinct().ObserveSum());
        runners[0].Minutes = 21;
        Assert.AreEqual("", string.Join(", ", told.Where(one => !one.StartsWith("large"))));
        Assert.IsTrue(told.All(one => one == "large 1"), string.Join(", ", told));
        told.Clear();
        runners[2].Minutes = 22;
        Assert.AreEqual("distinct 5", string.Join(", ", told));
        told.Clear();
        runners.RemoveAt(0);
        Assert.AreEqual("both 2, counted 3, joined 3", string.Join(", ", told.OrderBy(one => one, StringComparer.Ordinal)));
    }

    [TestMethod]
    public void AndSoAreThoseWhichReadSeveralGroupings()
    {
        var runners = Runners(10, 20, 11, 30, 25);
        var width = new Runner("width", 10);
        var observer = new CollectionObserver();
        var all = observer.ObserveReadOnlyList(runners);
        var groups = all.ObserveGroupBy(runner => runner.Minutes / width.Minutes);
        var lookup = all.ObserveToLookup(runner => runner.Minutes / width.Minutes);
        var (one, two) = (lookup[1], lookup[2]);
        var told = new List<string>();
        void Note<T>(string what, IObservableScalarQuery<T> value) =>
            value.PropertyChanged += (_, _) => told.Add($"{what} {value.Evaluation.Result}");
        void Hear<T>(string what, IObservableExpression<T> expression) =>
            expression.PropertyChanged += (_, _) => told.Add($"{what} {expression.Evaluation.Result}");
        Note("joined", groups.ObserveSelectMany(grouping => grouping).ObserveCount());
        var others = one.ObserveConcat(all.ObserveWhere(runner => runner.Minutes >= 20)).ObserveCount();
        Note("distinct", all.ObserveSelect(runner => runner.Minutes / 10).ObserveDistinct().ObserveCount());
        Hear("both", new ExpressionObserver().Observe(() => one.Count + two.Count));
        Hear("either", new ExpressionObserver().Observe(() => lookup.ContainsKey(4) || lookup.ContainsKey(5)));
        runners[0].Minutes = 21;
        runners[2] = new("new", 22);
        runners[0].Minutes = 12;
        runners.Move(0, 4);
        Assert.AreEqual("distinct 2, distinct 3", string.Join(", ", told));
        Assert.AreEqual(5, others.Evaluation.Result);
        told.Clear();
        width.Minutes = 6;
        Assert.AreEqual("both 1, either True", string.Join(", ", told.OrderBy(one => one)));
        Assert.AreEqual(4, others.Evaluation.Result);
        told.Clear();
        runners.RemoveRange(1, 3);
        runners.AddRange(Runners(24, 25));
        told.Clear();
        runners.First(runner => runner.Minutes == 24).Minutes = 31;
        runners.Where(runner => runner.Minutes == 25).ToList().ForEach(runner => runner.Minutes = 31);
        Assert.AreEqual("", string.Join(", ", told.Where(one => one.StartsWith("either"))));
        Assert.AreEqual((false, true), (lookup.ContainsKey(4), lookup.ContainsKey(5)));
        runners.Where(runner => runner.Minutes == 31).ToList().ForEach(runner => runner.Minutes = 6);
        Assert.AreEqual("either False", string.Join(", ", told.Where(one => one.StartsWith("either"))));
    }

    [TestMethod]
    public void AlsoOneMadeWhileTheChangeIsTold()
    {
        var runners = Runners(10, 11, 20, 21);
        var all = new CollectionObserver().ObserveReadOnlyList(runners);
        var lookup = all.ObserveToLookup(runner => runner.Minutes / 10);
        var first = all.ObserveGroupBy(runner => runner.Minutes / 10).ObserveFirst();
        var told = new List<string>();
        IObservableScalarQuery<int>? count = null, both = null;
        lookup[1].CollectionChanged += (_, _) =>
        {
            if (both is not null)
                return;
            both = lookup[2].ObserveConcat(lookup[3]).ObserveCount();
            both.PropertyChanged += (_, _) => told.Add($"both {both.Evaluation.Result}");
        };
        first.PropertyChanged += (_, _) =>
        {
            if (count is not null)
                return;
            count = first.ObserveTransform(grouping => grouping.Count);
            count.PropertyChanged += (_, _) => told.Add($"count {count.Evaluation.Result}");
        };
        runners[0].Minutes = 22;
        Assert.AreEqual((3, 3), (both!.Evaluation.Result, count!.Evaluation.Result));
        told.Clear();
        runners[0].Minutes = 32;
        Assert.AreEqual((3, 1), (both.Evaluation.Result, count.Evaluation.Result));
        Assert.AreEqual("count 1", told[^1]);
        runners.Reset(Runners(40, 41));
        Assert.AreEqual((0, 2), (both.Evaluation.Result, count.Evaluation.Result));
        Assert.AreEqual(("both 0", "count 2"), (told.Last(one => one.StartsWith("both")), told.Last(one => one.StartsWith("count"))));
    }

    [TestMethod]
    public void AndTheirNumberOfElementsOnlyWhereItChanges()
    {
        var runners = Runners(10, 20, 11, 21);
        var lookup = new CollectionObserver().ObserveReadOnlyList(runners).ObserveToLookup(runner => runner.Minutes / 10);
        var told = new List<string>();
        foreach (var key in new[] { 1, 2 })
            lookup[key].PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == "Count")
                    told.Add($"{key}: {lookup[key].Count}");
            };
        runners[0] = new("new", 12);
        runners.ReplaceRange(0, 2, Runners(13, 23));
        runners.MoveRange(0, 2, 2);
        Assert.AreEqual("", string.Join(", ", told));
        runners.RemoveRange(0, 2);
        Assert.AreEqual("1: 1, 2: 1", string.Join(", ", told));
    }

    /// <summary>
    /// Whatever is made over one grouping by a handler of another starts with the change under way and doesn't hear of it, or starts without it and does
    /// </summary>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AndNothingMadeMeanwhileMissesOrDoublesAnything(bool isLookup)
    {
        foreach (var (what, make) in edits)
            for (var pair = 0; pair < 25; ++pair)
            {
                var (from, to) = (pair / 5 + 1, pair % 5 + 1);
                var runners = Runners(10, 20, 11, 21, 40, 22, 12, 30, 31);
                var (observer, thrown) = Gathering();
                var all = observer.ObserveReadOnlyList(runners);
                var lookup = all.ObserveToLookup(runner => runner.Minutes / 10);
                var groupings = all.ObserveGroupBy(runner => runner.Minutes / 10);
                IObservableGrouping<int, Runner>? Of(int key) =>
                    isLookup ? lookup[key] : groupings.FirstOrDefault(grouping => grouping.Key == key);
                if (Of(from) is not { } first || Of(to) is not { } second)
                    continue;
                IObservableCollectionQuery<Runner>? those = null, ranked = null, joined = null;
                IObservableScalarQuery<int>? count = null, sum = null;
                List<Follower<Runner>> copies = [];
                first.CollectionChanged += (_, _) =>
                {
                    if (those is not null)
                        return;
                    those = second.ObserveWhere(runner => runner.Name != "");
                    ranked = second.ObserveOrderBy(runner => runner.Minutes % 2);
                    joined = second.ObserveConcat(first);
                    count = second.ObserveCount();
                    sum = second.ObserveSum(runner => runner.Minutes);
                    copies = [new(second), new(those), new(ranked), new(joined)];
                };
                make(runners);
                if (those is null)
                    continue;
                Check($"{what}, {to} in {from}");
                if (runners.Count == 0 || !isLookup)
                    continue;
                runners[0].Minutes = to * 10 + 5;
                runners.Insert(0, new("last", to * 10 + 1));
                Check($"{what}, {to} in {from}, and more");

                void Check(string after)
                {
                    Assert.AreEqual("", string.Join("; ", thrown), after);
                    Assert.AreEqual(Show(second), Show(those!), after);
                    Assert.AreEqual(Show(second.OrderBy(runner => runner.Minutes % 2)), Show(ranked!), after);
                    Assert.AreEqual(Show(second.Concat(first)), Show(joined!), after);
                    Assert.AreEqual((second.Count, second.Sum(runner => runner.Minutes)), (count!.Evaluation.Result, sum!.Evaluation.Result), after);
                    foreach (var (copy, query) in copies.Zip([second, those!, ranked!, joined!]))
                        Assert.AreEqual(Show(query), Show(copy.Copy), after);
                }
            }

        static string Show(IEnumerable<Runner> those) =>
            string.Join(", ", those);
    }

    /// <summary>
    /// What is made of two groupings always shows what it has told of, also between the one's turn and the other's
    /// </summary>
    [TestMethod]
    public void AndWhatIsMadeOfTwoShowsNoneBeforeItsTurn()
    {
        foreach (var (what, make) in edits)
        {
            var runners = Runners(10, 20, 11, 21, 40, 22, 12, 30, 31);
            var (observer, thrown) = Gathering();
            var lookup = observer.ObserveReadOnlyList(runners).ObserveToLookup(runner => runner.Minutes / 10);
            IObservableCollectionQuery<Runner>[] made = [lookup[2].ObserveConcat(lookup[1]), lookup[1].ObserveConcat(lookup[2]).ObserveOrderBy(runner => runner.Minutes % 2), lookup[2].ObserveOrderBy(runner => runner.Minutes % 2)];
            var copies = Array.ConvertAll(made, query => new Follower<Runner>(query));
            var looks = 0;
            foreach (var query in made)
                query.CollectionChanged += (_, _) => Look();
            foreach (var key in new[] { 1, 2 })
                lookup[key].CollectionChanged += (_, _) =>
                {
                    if (looks == 0 && lookup[2].Count > 1)
                        lookup[2][^1].Minutes ^= 1;
                    Look();
                };
            make(runners);
            Look();
            Assert.AreEqual("", string.Join("; ", thrown), what);
            Assert.AreEqual(string.Join(", ", lookup[2].Concat(lookup[1])), string.Join(", ", made[0]), what);
            Assert.AreEqual(string.Join(", ", lookup[2].OrderBy(runner => runner.Minutes % 2)), string.Join(", ", made[2]), what);

            void Look()
            {
                ++looks;
                for (var i = 0; i < made.Length; ++i)
                    CollectionAssert.AreEqual(made[i].ToList(), copies[i].Copy, $"{what}, {i}");
                Assert.AreEqual(made[0].Count, made[0].ToList().Count, what);
            }
        }
    }

    [TestMethod]
    public void AndAValueOverOneWhichEndsInTheMiddleOfAChangeIsToldOnce()
    {
        var runners = Runners(10, 11, 20, 21);
        var groups = new CollectionObserver().ObserveReadOnlyList(runners).ObserveTake(3).ObserveGroupBy(runner => runner.Minutes / 10);
        var ending = groups[1];
        var twenties = ending.ObserveSum(runner => runner.Minutes);
        var read = new ExpressionObserver().Observe(() => ending.Count);
        var isAny = twenties.ObserveTransform(sum => sum > 0);
        var told = new List<string>();
        twenties.PropertyChanged += (_, _) => told.Add($"{twenties.Evaluation.Result}");
        isAny.PropertyChanged += (_, _) => told.Add($"{isAny.Evaluation.Result}");
        runners.Insert(0, new("new", 12));
        Assert.AreEqual("0, False", string.Join(", ", told.OrderBy(one => one)));
        Assert.AreEqual((0, false, 0), (twenties.Evaluation.Result, isAny.Evaluation.Result, read.Evaluation.Result));
        Assert.AreEqual(1, groups.Count);
    }

    [TestMethod]
    public void AlsoWhereWhoeverIsToldEndsAGrouping()
    {
        foreach (var ending in new[] { 1, 2, 3, 4 })
        {
            var runners = Runners(10, 11, 20, 21, 30, 40);
            var all = new CollectionObserver().ObserveReadOnlyList(runners);
            var groups = all.ObserveConcat(all).ObserveGroupBy(runner => runner.Minutes / 10);
            var counts = groups.ToArray().ToDictionary(grouping => grouping.Key, grouping => grouping.ObserveSum(runner => runner.Minutes));
            var isFirst = true;
            foreach (var count in counts.Values)
                count.PropertyChanged += (_, _) =>
                {
                    if (!isFirst)
                        return;
                    isFirst = false;
                    runners.RemoveAll(runner => runner.Minutes / 10 == ending);
                };
            runners[0].Minutes = 22;
            for (var i = 1; i <= 3; ++i)
                runners.Add(new("new", 35));
            foreach (var (key, count) in counts.Where(pair => pair.Key != ending))
                Assert.AreEqual(runners.Where(runner => runner.Minutes / 10 == key).Sum(runner => runner.Minutes) * 2, count.Evaluation.Result, $"{key}, {ending} ended");
        }
    }

    [TestMethod]
    public void SoWhatALambdaReadsOfThemIsNeverHalfChanged()
    {
        var runners = Runners(10, 20, 11, 30);
        var lookup = new CollectionObserver().ObserveReadOnlyList(runners).ObserveToLookup(runner => runner.Minutes / 10);
        var observer = new ExpressionObserver();
        var told = new List<string>();
        void Note<T>(string what, IObservableExpression<T> expression) =>
            expression.PropertyChanged += (_, _) => told.Add($"{what} {expression.Evaluation.Result}");
        Note("both", observer.Observe(() => lookup[1].Count + lookup[2].Count));
        var width = new Runner("width", 10);
        var another = new CollectionObserver().ObserveReadOnlyList(runners).ObserveToLookup(runner => runner.Minutes / width.Minutes);
        var (one, two) = (another[1], another[2]);
        Note("both of them", observer.Observe(() => one.Count + two.Count));
        Note("all", observer.Observe(() => lookup.Count));
        Note("known", observer.Observe(() => lookup.ContainsKey(3) || lookup.ContainsKey(5)));
        runners[0].Minutes = 22;
        runners[3].Minutes = 50;
        Assert.AreEqual("", string.Join(", ", told));
        runners[3].Minutes = 25;
        Assert.AreEqual("all 2, both 4, both of them 4, known False", string.Join(", ", told.OrderBy(one => one)));
        told.Clear();
        width.Minutes = 7;
        Assert.AreEqual("both of them 2", string.Join(", ", told));
    }

    [TestMethod]
    public void AlsoOfOneItReadsForTheFirstTimeMeanwhile()
    {
        var runners = Runners(10, 20, 11, 30);
        var lookup = new CollectionObserver().ObserveReadOnlyList(runners).ObserveToLookup(runner => runner.Minutes / 10);
        IObservableExpression<int>? late = null;
        lookup[1].CollectionChanged += (_, _) => late ??= new ExpressionObserver().Observe(() => lookup[2].Count * 10);
        runners[0].Minutes = 22;
        Assert.AreEqual(20, late!.Evaluation.Result);
        runners[2].Minutes = 23;
        Assert.AreEqual(30, late.Evaluation.Result);
    }

    [TestMethod]
    public void AndWhereAnotherTakesTheFirstOnesPlaceTheirNumberStays()
    {
        var runners = Runners(10, 20, 10, 20);
        var distinct = new CollectionObserver().ObserveReadOnlyList(runners).ObserveSelect(runner => runner.Minutes).ObserveDistinct();
        var count = distinct.ObserveCount();
        var told = 0;
        count.PropertyChanged += (_, _) => ++told;
        runners.Move(0, 3);
        runners.RemoveAt(0);
        runners.Insert(0, new("new", 20));
        CollectionAssert.AreEqual(new[] { 20, 10 }, distinct.ToList());
        Assert.AreEqual((2, 0), (count.Evaluation.Result, told));
    }

    [TestMethod]
    public void AlsoWhereSeveralGetOtherKeysAtOnce()
    {
        var width = new Runner("width", 10);
        var lookup = new CollectionObserver().ObserveReadOnlyList(Runners(10, 20, 11, 30, 25)).ObserveToLookup(runner => runner.Minutes / width.Minutes);
        var count = lookup[1].ObserveCount();
        var told = new List<int>();
        count.PropertyChanged += (_, _) => told.Add(count.Evaluation.Result);
        width.Minutes = 20;
        Assert.AreEqual("3", string.Join(", ", told));
    }

    [TestMethod]
    public void AndNoneWaitsForeverForAGroupingWhichEndsWhileItsReaderTells()
    {
        var runners = Runners(10, 30, 11, 31);
        var limit = new Runner("limit", 0);
        var totals = new CollectionObserver().ObserveReadOnlyList(runners).ObserveWhere(runner => runner.Minutes >= limit.Minutes).ObserveGroupBy(runner => runner.Minutes / 10).ObserveSelect(grouping => grouping[0].Minutes * grouping.Count);
        var total = totals.ObserveSum();
        var told = new List<int>();
        total.PropertyChanged += (_, _) => told.Add(total.Evaluation.Result);
        totals.CollectionChanged += (_, _) => limit.Minutes = runners[1].Minutes == 32 ? 20 : 0;
        runners[1].Minutes = 32;
        runners[1].Minutes = 33;
        runners[0].Minutes = 40;
        Assert.AreEqual((117, 117), (total.Evaluation.Result, told[^1]));
    }

    [TestMethod]
    public void AndNoneWaitsForeverForAGroupingWhichEnded()
    {
        var runners = Runners(10, 20);
        var all = new CollectionObserver().ObserveReadOnlyList(runners);
        var twice = all.ObserveConcat(all).ObserveCount();
        var groups = all.ObserveConcat(all).ObserveGroupBy(runner => runner.Minutes / 10);
        var count = groups[0].ObserveCount();
        var both = groups.ObserveSelectMany(grouping => grouping).ObserveConcat(all).ObserveCount();
        runners.RemoveAt(0);
        Assert.AreEqual((2, 0, 3), (twice.Evaluation.Result, count.Evaluation.Result, both.Evaluation.Result));
    }

    [TestMethod]
    public void AndAKeyWhichIsLeftAndTakenAgainAtOnceKeepsItsGrouping()
    {
        var runners = Runners(20, 10);
        var shift = new Runner("shift", 0);
        var groups = new CollectionObserver().ObserveReadOnlyList(runners).ObserveGroupBy(runner => (runner.Minutes + shift.Minutes) / 10);
        var two = groups[0];
        shift.Minutes = 10;
        Assert.AreEqual("3: runner 0 20; 2: runner 1 10", Show(groups));
        Assert.AreSame(two, groups[1]);
        Assert.IsFalse(two.IsDisposed);
        runners.Add(new("new", 11));
        Assert.AreEqual(2, two.Count);
        Assert.AreEqual(2, groups.Count);
    }

    [TestMethod]
    public void AndShowWhatThereWasToWhoeverHearsBeforeAChange()
    {
        var runners = Runners(10, 20, 11);
        var all = new CollectionObserver().ObserveReadOnlyList(runners);
        var groups = all.ObserveGroupBy(runner => runner.Minutes / 10);
        var distinct = all.ObserveSelect(runner => runner.Minutes / 10).ObserveDistinct();
        var seen = new List<string>();
        void Note<T>(string what, IObservableCollectionQuery<T> query) =>
            query.PropertyChanging += (_, e) => seen.Add($"{what} {query.Count}");
        string Seen()
        {
            var all = string.Join(", ", seen.OrderBy(one => one));
            seen.Clear();
            return all;
        }
        Note("groups", groups);
        Note("distinct", distinct);
        Note("one", groups[0]);
        runners.Add(new("new", 30));
        Assert.AreEqual("distinct 2, groups 2", Seen());
        runners.Add(new("new", 12));
        Assert.AreEqual("one 2", Seen());
        runners[2].Minutes = 13;
        Assert.AreEqual("", Seen());
        runners.RemoveAt(0);
        Assert.AreEqual("distinct 2, distinct 3, one 3", Seen());
        runners.Reset(Runners(14, 15));
        Assert.AreEqual("distinct 3, groups 3", Seen());
    }

    [TestMethod]
    public void AndAValueMadeOfAnotherValueEndsRight()
    {
        var runners = Runners(10, 20, 21);
        var first = new CollectionObserver().ObserveReadOnlyList(runners).ObserveGroupBy(runner => runner.Minutes / 10).ObserveFirst();
        var count = first.ObserveTransform(grouping => grouping.Count);
        var isLarge = count.ObserveTransform(count => count > 1);
        var told = new List<string>();
        count.PropertyChanged += (_, _) => told.Add($"{count.Evaluation.Result}");
        isLarge.PropertyChanged += (_, _) => told.Add($"{isLarge.Evaluation.Result}");
        foreach (var (change, expected, isExpectedLarge) in new (Action, int, bool)[]
        {
            (() => runners[0].Minutes = 22, 3, true),
            (() => runners.Reset(Runners(30, 40, 41, 23)), 1, false),
            (() => runners[0].Minutes = 42, 3, true),
            (() => runners.Insert(0, new("new", 43)), 4, true)
        })
        {
            change();
            Assert.AreEqual((expected, isExpectedLarge), (count.Evaluation.Result, isLarge.Evaluation.Result));
            Assert.AreEqual($"{expected}", told.Last(one => char.IsDigit(one[0])));
            Assert.AreEqual($"{isExpectedLarge}", told.Last(one => !char.IsDigit(one[0])));
        }
    }

    [TestMethod]
    public void WhichLambdasRead()
    {
        var runners = Runners(10, 20, 11, 30);
        var all = new CollectionObserver().ObserveReadOnlyList(runners);
        var lookup = all.ObserveToLookup(runner => runner.Minutes / 10);
        var paired = all.ObserveWhere(runner => lookup[runner.Minutes / 10].Count > 1);
        var totals = all.ObserveGroupBy(runner => runner.Minutes / 10).ObserveSelect(grouping => grouping.ObserveSum(runner => runner.Minutes).Evaluation.Result);
        var several = all.ObserveWhere(runner => lookup.Count > 1);
        var known = all.ObserveWhere(runner => lookup.ContainsKey(runner.Minutes / 10 - 1));
        var (follower, totalsFollower, knownFollower) = (new Follower<Runner>(paired), new Follower<int>(totals), new Follower<Runner>(known));
        foreach (var make in new Action[] { () => { }, () => runners[0].Minutes = 25, () => runners.Add(new("new", 39)), () => runners.RemoveAt(1), () => runners[0].Minutes = 12, () => runners.Clear(), () => runners.AddRange(Runners(50, 51, 40)) })
        {
            make();
            CollectionAssert.AreEqual(runners.Where(runner => runners.Count(other => other.Minutes / 10 == runner.Minutes / 10) > 1).ToList(), follower.Copy);
            CollectionAssert.AreEqual(runners.GroupBy(runner => runner.Minutes / 10).Select(grouping => grouping.Sum(runner => runner.Minutes)).ToList(), totalsFollower.Copy);
            CollectionAssert.AreEqual(runners.Where(runner => runners.Any(other => other.Minutes / 10 == runner.Minutes / 10 - 1)).ToList(), knownFollower.Copy);
            CollectionAssert.AreEqual(runners.Where(runner => runners.Any(other => other.Minutes / 10 != runner.Minutes / 10)).ToList(), several.ToList());
        }
    }

    [TestMethod]
    public void WhichMayDependOnWhatWasCaptured()
    {
        var runners = Runners(10, 20, 11, 30, 40, 21, 31);
        var width = new Runner("width", 10);
        var all = new CollectionObserver().ObserveReadOnlyList(runners);
        var groups = all.ObserveGroupBy(runner => runner.Minutes / width.Minutes);
        var copies = new Copies(groups);
        var faults = 0;
        groups.PropertyChanged += (_, e) => faults += e.PropertyName == nameof(groups.OperationFault) ? 1 : 0;
        foreach (var minutes in new[] { 20, 1, 7, 100 })
        {
            width.Minutes = minutes;
            copies.AssertAre(runners.GroupBy(runner => runner.Minutes / minutes), $"{minutes}");
        }
        width.Minutes = 0;
        copies.AssertAre([]);
        Assert.AreEqual(7, ((AggregateException)groups.OperationFault!).InnerExceptions.Count);
        width.Minutes = 10;
        copies.AssertAre(runners.GroupBy(runner => runner.Minutes / 10));
        Assert.AreEqual((null, 2), (groups.OperationFault, faults));
    }

    [TestMethod]
    public void AndEachGroupingShowsWhichElementsHaveNoKey()
    {
        var runners = Runners(10, 20);
        runners[1].Name = null;
        var lookup = new CollectionObserver().ObserveReadOnlyList(runners).ObserveToLookup(runner => runner.Name!.Length);
        var (eight, nine, ninety) = (lookup[8], lookup[9], lookup[90]);
        var sum = nine.ObserveSum(runner => runner.Minutes);
        Assert.IsInstanceOfType<NullReferenceException>(((EvaluationFaultException)lookup.OperationFault!).InnerException);
        Assert.AreEqual((lookup.OperationFault, lookup.OperationFault, lookup.OperationFault), (eight.OperationFault, nine.OperationFault, sum.Evaluation.Fault));
        runners[1].Name = "runner 10";
        Assert.AreEqual((null, null, null, 20), (lookup.OperationFault, eight.OperationFault, sum.Evaluation.Fault, sum.Evaluation.Result));
        Assert.IsNull(ninety.OperationFault);
        runners[0].Name = null;
        Assert.AreSame(lookup.OperationFault, ninety.OperationFault);
        Assert.AreEqual((lookup.OperationFault, lookup.OperationFault, 0), (eight.OperationFault, sum.Evaluation.Fault, eight.Count));
        Assert.IsNotNull(eight.OperationFault);
    }

    sealed class Loose(string? refused = null) :
        IEqualityComparer<string?>
    {
        public string? Refused { get; set; } = refused;

        public bool Equals(string? x, string? y) =>
            StringComparer.OrdinalIgnoreCase.Equals(x!.ToString(), y!.ToString());

        public int GetHashCode(string? key) =>
            key == Refused ? throw new FormatException(key) : StringComparer.OrdinalIgnoreCase.GetHashCode(key!);
    }

    [TestMethod]
    public void ComparedAsTheAppSaysAndNullIsAKeyToo()
    {
        var runners = Runners(1, 2, 3, 4, 5);
        foreach (var (runner, name) in runners.Zip(["a", null, "A", "b", null]))
            runner.Name = name;
        var all = new CollectionObserver().ObserveReadOnlyList(runners);
        var comparer = new Loose();
        var groups = all.ObserveGroupBy(runner => runner.Name, comparer);
        var lookup = all.ObserveToLookup(runner => runner.Name!, comparer!);
        var distinct = all.ObserveSelect(runner => runner.Name).ObserveDistinct(comparer);
        string Shown() =>
            $"{string.Join("; ", groups.Select(grouping => $"{grouping.Key ?? "null"}: {string.Join(", ", grouping.Select(runner => runner.Minutes))}"))} | {string.Join(", ", distinct.Select(name => name ?? "null"))}";
        Assert.AreEqual("a: 1, 3; null: 2, 5; b: 4 | a, null, b", Shown());
        Assert.AreEqual((2, 2, 1), (lookup["A"].Count, lookup[null!].Count, lookup["B"].Count));
        Assert.AreEqual(3, all.ObserveGroupBy(runner => runner.Name).Count - 1);
        comparer.Refused = "c";
        runners[0].Name = "c";
        Assert.AreEqual("null: 2, 5; a: 3; b: 4 | null, A, b", Shown());
        Assert.IsInstanceOfType<FormatException>(((EvaluationFaultException)groups.OperationFault!).InnerException);
        runners[0].Name = "B";
        Assert.AreEqual("b: 1, 4; null: 2, 5; a: 3 | B, null, A", Shown());
        Assert.IsNull(groups.OperationFault);
        Assert.IsNull(distinct.OperationFault);
    }

    [TestMethod]
    public void AndALookupTellsOfItsKeysAsADictionaryDoes()
    {
        var runners = Runners(10, 20, 11);
        var lookup = new CollectionObserver().ObserveReadOnlyList(runners).ObserveToLookup(runner => runner.Minutes / 10);
        var told = new List<string>();
        ((INotifyDictionaryChanged<int, IObservableGrouping<int, Runner>>)lookup).DictionaryChanged += (_, e) => told.Add($"{e.Action} {string.Join(" ", e.OldItems.Concat(e.NewItems).Select(pair => pair.Value.Key == pair.Key ? pair.Key : -1))}");
        ((INotifyDictionaryChanged)lookup).DictionaryChanged += (_, e) => told.Add($"{e.Action} {string.Join(" ", e.OldItems.Concat(e.NewItems).Select(pair => pair.Key))}");
        runners.InsertRange(1, Runners(30, 12, 40));
        runners.Move(0, 3);
        runners.RemoveRange(2, 1);
        runners.AddRange(Runners(50, 60));
        runners.RemoveRange(5, 2);
        runners.Clear();
        Assert.AreEqual("Add 3 4, Remove 4, Add 5 6, Remove 5 6, Reset ", string.Join(", ", told.Where((_, i) => i % 2 == 0)));
        CollectionAssert.AreEqual(told.Where((_, i) => i % 2 == 0).ToList(), told.Where((_, i) => i % 2 == 1).ToList());
        runners.AddRange(Runners(10, 20, 11));
        var those = new List<int>();
        foreach (var grouping in lookup)
            those.Add(grouping.Key);
        CollectionAssert.AreEqual(new[] { 1, 2 }, those);
        var dictionary = (IReadOnlyDictionary<int, IObservableGrouping<int, Runner>>)lookup;
        Assert.AreEqual("1 2, 1 2, 2 1, 2", $"{string.Join(" ", dictionary.Keys)}, {string.Join(" ", dictionary.Select(pair => pair.Value.Key))}, {string.Join(" ", lookup.GetRange([2, 1]).Select(pair => pair.Value.Key))}, {dictionary.Count}");
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AndAGroupingIsWholeForWhoeverHoldsAHandleOfTheirOwn(bool isLookup)
    {
        var runners = new ObservableCollection<Runner> { new("a", 1) };
        var observer = new CollectionObserver();
        var all = observer.ObserveReadOnlyList(runners);
        var lanes = all.ObserveSelect(runner => new Lane(runner));
        IObservableQuery groups;
        IReadOnlyList<Lane> group;
        if (isLookup)
        {
            var lookup = lanes.ObserveToLookup(lane => 0);
            (groups, group) = (lookup, lookup[0]);
        }
        else
        {
            var grouped = lanes.ObserveGroupBy(lane => 0);
            (groups, group) = (grouped, grouped[0]);
        }
        var screen = observer.ObserveReadOnlyList(group);
        var other = observer.ObserveReadOnlyList(group);
        lanes.Dispose();
        groups.Dispose();
        other.Dispose();
        Assert.IsFalse(screen[0].IsDisposed);
        var follower = new Follower<Lane>(screen);
        runners.Add(new("b", 2));
        Assert.AreEqual(2, screen.Count);
        CollectionAssert.AreEqual(screen.ToArray(), follower.Copy);
        var lane = screen[1];
        screen.Dispose();
        Assert.IsTrue(lane.IsDisposed);
        Assert.AreEqual(1, observer.QueriesHeld);
    }

    sealed class Lane(Runner runner) :
        IDisposable
    {
        public bool IsDisposed { get; private set; }

        public Runner Runner { get; } = runner;

        public void Dispose() =>
            IsDisposed = true;
    }
}
