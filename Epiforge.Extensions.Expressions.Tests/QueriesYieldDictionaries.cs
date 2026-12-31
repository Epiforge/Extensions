namespace Epiforge.Extensions.Expressions.Tests;

[TestClass]
public class QueriesYieldDictionaries
{
    static Runner[] Runners(params int[] minutes) =>
        [.. minutes.Select((minutes, i) => new Runner($"runner {i}", minutes))];

    /// <summary>
    /// Keeps a copy of a dictionary from its announcements alone
    /// </summary>
    sealed class Copy<TKey, TValue>
        where TKey : notnull
    {
        public Copy(IObservableDictionaryQuery<TKey, TValue> query)
        {
            this.query = query;
            copy = new(query);
            ((INotifyDictionaryChanged<TKey, TValue>)query).DictionaryChanged += (_, e) =>
            {
                Told.Add($"{e.Action}{(e.OldItems.Count > 0 ? $" -{e.OldItems.Count}" : "")}{(e.NewItems.Count > 0 ? $" +{e.NewItems.Count}" : "")}");
                if (e.Action == NotifyDictionaryChangedAction.Reset)
                    copy = new(query);
                foreach (var (key, value) in e.OldItems)
                    Assert.IsTrue(copy.Remove(key, out var before) && Equals(before, value));
                foreach (var (key, value) in e.NewItems)
                    copy.Add(key, value);
                CollectionAssert.AreEquivalent(copy, query.ToList());
                Assert.IsTrue(copy.All(pair => query.TryGetValue(pair.Key, out var found) && Equals(found, pair.Value)), "who is there is found");
                Assert.IsFalse(e.OldItems.Any(pair => query.ContainsKey(pair.Key) != copy.ContainsKey(pair.Key)), "who left is not found");
            };
        }

        Dictionary<TKey, TValue> copy;
        readonly IObservableDictionaryQuery<TKey, TValue> query;

        public List<string> Told { get; } = [];

        public void AssertIs(IEnumerable<KeyValuePair<TKey, TValue>> expected, string after = "")
        {
            var pairs = expected.OrderBy(pair => $"{pair.Key}").ToList();
            CollectionAssert.AreEqual(pairs, query.OrderBy(pair => $"{pair.Key}").ToList(), after);
            CollectionAssert.AreEqual(pairs, copy.OrderBy(pair => $"{pair.Key}").ToList(), $"as told, {after}");
            foreach (var (key, value) in pairs)
                Assert.AreEqual((true, value), (query.TryGetValue(key, out var found), found), after);
            Assert.AreEqual(pairs.Count, query.Count, after);
        }
    }

    [TestMethod]
    public void WhichFollowTheAppsDictionary()
    {
        var race = new ObservableDictionary<string, Runner>(StringComparer.OrdinalIgnoreCase);
        race.AddRange(Runners(50, 70, 40).Select(runner => new KeyValuePair<string, Runner>(runner.Name!, runner)));
        var limit = new Runner("limit", 60);
        var observer = new CollectionObserver();
        var all = observer.ObserveReadOnlyDictionary(race);
        var fast = all.ObserveWhere((name, runner) => runner.Minutes < limit.Minutes && name != "slowpoke");
        var minutes = all.ObserveSelect((name, runner) => name.Length * 100 + runner.Minutes, (name, runner) => runner.Minutes + limit.Minutes);
        var values = all.ObserveToCollection();
        var sums = fast.ObserveToCollection((name, runner) => name.Length + runner.Minutes);
        var (first, orDefault) = (fast.ObserveValueFor("RUNNER 0"), fast.ObserveValueForOrDefault("runner 0"));
        var (allCopy, fastCopy, minutesCopy, sumsFollower) = (new Copy<string, Runner>(all), new Copy<string, Runner>(fast), new Copy<int, int>(minutes), new Follower<int>(sums));
        foreach (var (what, make) in new (string, Action)[]
        {
            ("nothing", () => { }),
            ("one joined", () => race.Add("late", new("late", 45))),
            ("one was replaced", () => race["LATE"] = new("later", 46)),
            ("several joined", () => race.AddRange(Runners(30, 80).Select(runner => new KeyValuePair<string, Runner>($"new {runner.Name}", runner)))),
            ("one left", () => race.Remove("Runner 0")),
            ("one changed", () => race["runner 1"].Minutes = 35),
            ("the limit changed", () => limit.Minutes = 42),
            ("several left", () => race.RemoveRange(["late", "runner 1", "new runner 0"])),
            ("one came back", () => race["runner 0"] = new("again", 20)),
            ("some were replaced by others", () => race.ReplaceRange(["runner 0", "runner 2"], Runners(21, 22).Select(runner => new KeyValuePair<string, Runner>($"other {runner.Name}", runner)))),
            ("all left", race.Clear),
            ("one joined none", () => race.Add("runner 0", new("alone", 10))),
            ("there were others", () => race.Reset(new Dictionary<string, Runner> { ["x"] = new("x", 1), ["slowpoke"] = new("y", 2) }))
        })
        {
            make();
            allCopy.AssertIs(race, what);
            fastCopy.AssertIs(race.Where(pair => pair.Value.Minutes < limit.Minutes && pair.Key != "slowpoke"), what);
            minutesCopy.AssertIs(race.Select(pair => new KeyValuePair<int, int>(pair.Key.Length * 100 + pair.Value.Minutes, pair.Value.Minutes + limit.Minutes)), what);
            CollectionAssert.AreEquivalent(race.Values.ToList(), values.ToList(), what);
            CollectionAssert.AreEqual(fast.Select(pair => pair.Key.Length + pair.Value.Minutes).ToList(), sums.ToList(), what);
            CollectionAssert.AreEqual(sums.ToList(), sumsFollower.Copy, what);
            var isThere = race.TryGetValue("runner 0", out var there) && there.Minutes < limit.Minutes;
            Assert.AreEqual((!isThere, isThere ? there : null), (first.Evaluation.Fault is KeyNotFoundException, first.Evaluation.Result), what);
            Assert.AreEqual((null, isThere ? there : null), (orDefault.Evaluation.Fault, orDefault.Evaluation.Result), what);
            foreach (var (name, runner) in race)
                Assert.AreEqual(runner.Minutes < limit.Minutes && name != "slowpoke", fast.ContainsKey(name), $"{name}, {what}");
            Assert.AreEqual((isThere, isThere), (fast.ContainsKey("Runner 0"), fast.Keys.Contains("runner 0")), what);
        }
        Assert.AreEqual("Add +1, Replace -1 +1, Add +2, Remove -1", string.Join(", ", allCopy.Told.Take(4)));
        Assert.ThrowsExactly<KeyNotFoundException>(() => fast["runner 0"]);
        var runners = race.Values.ToList();
        foreach (var query in new IDisposable[] { all, fast, minutes, values, sums, first, orDefault })
            query.Dispose();
        Assert.IsFalse(runners.Append(limit).Any(runner => runner.IsHeard));
        Assert.ThrowsExactly<ObjectDisposedException>(() => all.ObserveToCollection());
    }

    /// <summary>
    /// Whoever let go of a dictionary builds nothing over it any more, though somebody else still holds the same
    /// </summary>
    [TestMethod]
    public void OverWhichNothingIsBuiltOnceTheyAreDisposedOf()
    {
        var observer = new CollectionObserver();
        var all = observer.ObserveReadOnlyDictionary(new ObservableDictionary<string, int> { ["a"] = 1 });
        using var other = observer.ObserveReadOnlyDictionary(all);
        all.Dispose();
        foreach (var build in new Func<IDisposable>[]
        {
            () => all.ObserveSelect((name, _) => name, (_, number) => number),
            () => all.ObserveToCollection(),
            () => all.ObserveToCollection((name, _) => name),
            () => all.ObserveValueFor("a"),
            () => all.ObserveValueForOrDefault("a"),
            () => all.ObserveWhere((_, number) => number > 0),
            () => observer.ObserveReadOnlyDictionary(all)
        })
            Assert.ThrowsExactly<ObjectDisposedException>(() => build());
        Assert.AreEqual(1, other["a"]);
    }

    [TestMethod]
    public void WhichSayWhatThrewToWhoeverObservesThemToo()
    {
        var runners = new ObservableRangeCollection<Runner>(Runners(10, 20));
        runners[1].Name = null;
        var observer = new CollectionObserver();
        using var all = observer.ObserveReadOnlyList(runners);
        using var byName = all.ObserveToDictionary(runner => runner.Name!);
        using var again = observer.ObserveReadOnlyDictionary(byName);
        Assert.IsNotNull(again.OperationFault);
        Assert.AreSame(byName.OperationFault, again.OperationFault);
        runners[1].Name = "runner 1";
        Assert.AreEqual((null, 2), (again.OperationFault, again.Count));
    }

    [TestMethod]
    public void WhereTheFirstOfAKeyHasItAndTheOthersAreAFault()
    {
        var runners = new ObservableRangeCollection<Runner>(Runners(10, 20, 11, 30));
        var all = new CollectionObserver().ObserveReadOnlyList(runners);
        var byTens = all.ObserveToDictionary(runner => runner.Minutes / 10, runner => runner.Name);
        var copy = new Copy<int, string?>(byTens);
        int Faults() =>
            byTens.OperationFault switch { null => 0, AggregateException several => several.InnerExceptions.Count, _ => 1 };
        foreach (var (what, make) in new (string, Action)[]
        {
            ("nothing", () => { }),
            ("another gets the key", () => runners[1].Minutes = 12),
            ("the first gets another", () => runners[0].Minutes = 40),
            ("the first gets one which another has", () => runners[0].Minutes = 31),
            ("one gets another name", () => runners[1].Name = "renamed"),
            ("another moves before the first", () => runners.Move(3, 0)),
            ("the first leaves", () => runners.RemoveAt(0)),
            ("several join", () => runners.InsertRange(1, Runners(50, 12, 51))),
            ("one is replaced", () => runners[0] = new("new", 52)),
            ("there are others", () => runners.Reset(Runners(10, 11, 12, 20))),
            ("all but one leave", () => runners.RemoveRange(1, 3))
        })
        {
            make();
            copy.AssertIs(runners.GroupBy(runner => runner.Minutes / 10).Select(like => new KeyValuePair<int, string?>(like.Key, like.First().Name)), what);
            Assert.AreEqual(runners.Count - runners.Select(runner => runner.Minutes / 10).Distinct().Count(), Faults(), what);
        }
        Assert.IsNull(byTens.OperationFault);
    }

    [TestMethod]
    public void WhichLeaveOutWhatThrew()
    {
        var runners = new ObservableRangeCollection<Runner>(Runners(10, 20, 30));
        runners[1].Name = null;
        var all = new CollectionObserver().ObserveReadOnlyList(runners);
        var byName = all.ObserveToDictionary(runner => runner.Name!);
        var byLength = all.ObserveToDictionary(runner => runner.Name!.Length + runner.Minutes, runner => 600 / (runner.Minutes - 30));
        var (copy, lengthCopy) = (new Copy<string, Runner>(byName), new Copy<int, int>(byLength));
        copy.AssertIs([new("runner 0", runners[0]), new("runner 2", runners[2])]);
        lengthCopy.AssertIs([new(18, -30)]);
        Assert.IsInstanceOfType<ArgumentNullException>(((EvaluationFaultException)byName.OperationFault!).InnerException);
        CollectionAssert.AreEquivalent(new[] { typeof(NullReferenceException), typeof(DivideByZeroException) }, ((AggregateException)byLength.OperationFault!).InnerExceptions.Select(fault => fault.InnerException!.GetType()).ToArray());
        runners[1].Name = "";
        runners[2].Minutes = 0;
        copy.AssertIs([new("runner 0", runners[0]), new("runner 2", runners[2]), new("", runners[1])]);
        lengthCopy.AssertIs([new(18, -30), new(20, -60), new(8, -20)]);
        Assert.AreEqual((null, null), (byName.OperationFault, byLength.OperationFault));
        runners[2].Minutes = 30;
        runners[1].Name = null;
        copy.AssertIs([new("runner 0", runners[0]), new("runner 2", runners[2])]);
        lengthCopy.AssertIs([new(18, -30)]);
    }

    /// <summary>
    /// Whoever hears of a change may change the dictionary again, and the next to hear looks at a query which hasn't followed that yet
    /// </summary>
    [TestMethod]
    [DataRow("changes", "itself")]
    [DataRow("changes", "a filter")]
    [DataRow("changes", "a filter of a filter")]
    [DataRow("changes", "a filter of what a list yields")]
    [DataRow("leaves", "itself")]
    [DataRow("leaves", "a filter")]
    [DataRow("leaves", "a filter of a filter")]
    [DataRow("leaves", "a filter of what a list yields")]
    [DataRow("joins", "itself")]
    [DataRow("joins", "a filter")]
    [DataRow("joins", "a filter of a filter")]
    [DataRow("joins", "a filter of what a list yields")]
    [DataRow("all change", "itself")]
    [DataRow("all change", "a filter")]
    [DataRow("all change", "a filter of a filter")]
    [DataRow("all change", "a filter of what a list yields")]
    public void AndFindEveryKeyTheyListAndNoOther(string what, string which)
    {
        foreach (var isInside in new[] { true, false })
        {
            var observer = new CollectionObserver();
            var book = new ObservableDictionary<string, Runner> { ["a"] = new("a", 1), ["b"] = new("b", 2), ["c"] = new("c", 50) };
            var list = new ObservableRangeCollection<KeyValuePair<string, Runner>>(book);
            var isOfList = which == "a filter of what a list yields";
            var all = isOfList ? observer.ObserveReadOnlyList(list).ObserveToDictionary(pair => pair.Key, pair => pair.Value) : observer.ObserveReadOnlyDictionary(book);
            IObservableDictionaryQuery<string, Runner> Those() =>
                which switch
                {
                    "itself" => all,
                    "a filter of a filter" => all.ObserveWhere((_, runner) => runner.Minutes < 90).ObserveWhere((_, runner) => runner.Minutes < 9),
                    _ => all.ObserveWhere((_, runner) => runner.Minutes < 9)
                };
            var (first, those) = (Those(), Those());
            var faults = new List<string>();
            var looks = 0;
            void Look(object? sender, EventArgs e)
            {
                ++looks;
                foreach (var one in new[] { first, those })
                {
                    var listed = one.Keys.ToHashSet();
                    foreach (var key in new[] { "a", "b", "c", "d" })
                        if (listed.Contains(key) != one.ContainsKey(key) || listed.Contains(key) && !one.Contains(new(key, one[key])))
                            faults.Add($"{key}: listed {listed.Contains(key)}, found {one.ContainsKey(key)}");
                }
            }
            void Change()
            {
                switch (what)
                {
                    case "changes" when isOfList:
                        list[0] = new("a", new("a2", 3));
                        break;
                    case "changes":
                        book["a"] = new("a2", 3);
                        break;
                    case "leaves" when isOfList:
                        list.RemoveAt(0);
                        break;
                    case "leaves":
                        book.Remove("a");
                        break;
                    case "joins" when isOfList:
                        list.Add(new("d", new("d", 4)));
                        break;
                    case "joins":
                        book.Add("d", new("d", 4));
                        break;
                    case "all change" when isOfList:
                        list.Reset([new("d", new("d", 4)), new("c", new("c2", 60))]);
                        break;
                    default:
                        book.Reset(new Dictionary<string, Runner> { ["d"] = new("d", 4), ["c"] = new("c2", 60) });
                        break;
                }
            }
            var isChanged = false;
            if (isInside)
                (which == "itself" ? first : those).CollectionChanged += (_, _) =>
                {
                    if (isChanged)
                        return;
                    isChanged = true;
                    Change();
                };
            first.CollectionChanged += Look;
            those.CollectionChanged += Look;
            foreach (var one in new[] { first, those })
            {
                one.PropertyChanged += Look;
                one.PropertyChanging += Look;
            }
            if (isInside && isOfList)
                list[1] = new("b", new("b1", 2));
            else if (isInside)
                book["b"] = new("b1", 2);
            else
                Change();
            Look(null, EventArgs.Empty);
            Assert.AreEqual("", string.Join(", ", faults));
            Assert.IsTrue(looks > 1);
            CollectionAssert.AreEquivalent((isOfList ? list : book.AsEnumerable()).Where(pair => which == "itself" || pair.Value.Minutes < 9).ToList(), those.ToList());
        }
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void ByTheKeysOfTheAppsComparerToo(bool isOfList)
    {
        var observer = new CollectionObserver();
        var book = new ObservableDictionary<string, Runner>(StringComparer.OrdinalIgnoreCase) { ["a"] = new("a", 1), ["b"] = new("b", 2) };
        var list = new ObservableRangeCollection<Runner>(book.Values);
        IObservableDictionaryQuery<string, Runner> Those(int limit) =>
            (isOfList ? observer.ObserveReadOnlyList(list).ObserveToDictionary(runner => runner.Name!, runner => runner, StringComparer.OrdinalIgnoreCase) : observer.ObserveReadOnlyDictionary(book)).ObserveWhere((_, runner) => runner.Minutes < limit);
        var (first, second) = (Those(9), Those(8));
        var looks = new List<string>();
        void Look(object? sender, EventArgs e) =>
            looks.Add(string.Join(", ", new[] { first, second }.Select(those => $"{those.Keys.Contains("a")} {those.ContainsKey("A")}")));
        first.CollectionChanged += Look;
        second.CollectionChanged += Look;
        if (isOfList)
            list.RemoveAt(0);
        else
            book.Remove("A");
        CollectionAssert.AreEqual(new[] { "False False, True True", "False False, False False" }, looks);
    }

    [TestMethod]
    public void AndAValueEndsRightAndShowsNothingBesideAFault()
    {
        var runners = new ObservableRangeCollection<Runner>(Runners(10, 20, 30));
        var all = new CollectionObserver().ObserveReadOnlyList(runners);
        var byTens = all.ObserveToDictionary(runner => runner.Minutes / 10, EqualityComparer<int>.Default);
        var told = new List<int>();
        var one = byTens.ObserveValueForOrDefault(1);
        var count = byTens.ObserveToCollection().ObserveCount();
        var shown = all.ObserveWhere(runner => byTens.ContainsKey(runner.Minutes / 10 + 1)).ObserveCount();
        count.PropertyChanged += (_, _) => told.Add(count.Evaluation.Result);
        runners.Insert(0, new("new", 12));
        Assert.AreEqual((null, 0, 3), (one.Evaluation.Result, count.Evaluation.Result, shown.Evaluation.Result));
        runners[0].Minutes = 40;
        Assert.AreEqual(("runner 0", 4, 3), (one.Evaluation.Result?.Name, count.Evaluation.Result, shown.Evaluation.Result));
        runners.RemoveAt(1);
        Assert.AreEqual((null, 3, 2), (one.Evaluation.Result, count.Evaluation.Result, shown.Evaluation.Result));
        CollectionAssert.AreEqual(new[] { 0, 4, 3 }, told);
    }

    /// <summary>
    /// A dictionary which only says that it changed
    /// </summary>
    sealed class Terse :
        Dictionary<string, int>,
        INotifyCollectionChanged
    {
        public event NotifyCollectionChangedEventHandler? CollectionChanged;

        public bool IsHeard =>
            CollectionChanged is not null;

        public void Say() =>
            CollectionChanged?.Invoke(this, new(NotifyCollectionChangedAction.Reset));
    }

    [TestMethod]
    public void WhichAskAgainWhereTheDictionarySaysLittle()
    {
        var terse = new Terse { ["a"] = 1, ["b"] = 2 };
        var observer = new CollectionObserver();
        var all = observer.ObserveReadOnlyDictionary(terse);
        var again = observer.ObserveReadOnlyDictionary(all);
        var copy = new Copy<string, int>(again);
        all.Dispose();
        terse["c"] = 3;
        terse.Remove("a");
        copy.AssertIs([new("a", 1), new("b", 2)]);
        terse.Say();
        copy.AssertIs(terse);
        Assert.IsTrue(terse.IsHeard);
        again.Dispose();
        Assert.AreEqual((true, false), (again.IsDisposed, terse.IsHeard));
    }

    [TestMethod]
    public void EachOfWhichTellsOneChangeAsOne()
    {
        var race = new ObservableDictionary<string, int> { ["a"] = 1, ["b"] = 2, ["c"] = 3, ["d"] = 4 };
        var all = new CollectionObserver().ObserveReadOnlyDictionary(race);
        var copy = new Copy<string, int>(all);
        var sum = all.ObserveToCollection().ObserveSum();
        var (sums, counts) = (new List<int>(), new List<int>());
        sum.PropertyChanged += (_, _) => sums.Add(sum.Evaluation.Result);
        all.PropertyChanging += (_, e) => counts.Add(e.PropertyName == nameof(all.Count) ? all.Count : -1);
        race.ReplaceRange([new("a", 10), new("c", 30)]);
        race.RemoveRange(["b", "c"]);
        race.AddRange([new("e", 5), new("f", 6)]);
        copy.AssertIs(race);
        Assert.AreEqual("46, 14, 25", string.Join(", ", sums));
        Assert.AreEqual("4, 2", string.Join(", ", counts));
        Assert.AreEqual("Replace -1 +1, Replace -1 +1, Remove -2, Add +2", string.Join(", ", copy.Told));
    }

    [TestMethod]
    public void AndShowsAtEachStepWhatItHasTold()
    {
        var race = new ObservableDictionary<string, int> { ["a"] = 1, ["b"] = 2, ["c"] = 3, ["d"] = 4 };
        var observer = new CollectionObserver();
        var copy = new Copy<string, int>(observer.ObserveReadOnlyDictionary(race));
        race.RemoveRange(["a", "c", "d"]);
        copy.AssertIs(race);
        var runners = new ObservableRangeCollection<Runner>(Runners(10, 11, 20, 21, 12));
        var width = new Runner("width", 10);
        var all = observer.ObserveReadOnlyList(runners);
        var byTens = new Copy<int, Runner>(all.ObserveToDictionary(runner => runner.Minutes / width.Minutes));
        var lookup = all.ObserveToLookup(runner => runner.Minutes / width.Minutes);
        var isFound = true;
        lookup.CollectionChanged += (_, _) =>
        {
            var there = ((IReadOnlyList<IObservableGrouping<int, Runner>>)lookup).Select(grouping => grouping.Key).ToHashSet();
            isFound &= Enumerable.Range(0, 30).All(key => lookup.ContainsKey(key) == there.Contains(key));
        };
        runners.Move(0, 4);
        runners.Reset(Runners(10, 20, 11, 21, 12));
        runners.MoveRange(0, 3, 2);
        runners.RemoveRange(0, 3);
        runners.InsertRange(0, Runners(22, 13));
        width.Minutes = 3;
        width.Minutes = 11;
        runners.Reset(Runners(50, 10, 11, 12));
        byTens.AssertIs(runners.GroupBy(runner => runner.Minutes / 11).Select(like => new KeyValuePair<int, Runner>(like.Key, like.First())));
        Assert.IsTrue(isFound);
    }

    [TestMethod]
    public void AndSaysNothingOfPlacesNorTellsANewcomerOfWhatItCanSee()
    {
        var runners = new ObservableRangeCollection<Runner>(Runners(10, 20, 30));
        var byTens = new CollectionObserver().ObserveReadOnlyList(runners).ObserveToDictionary(runner => runner.Minutes / 10);
        var copy = new Copy<int, Runner>(byTens);
        var (late, collectionTold) = (new List<NotifyDictionaryChangedAction>(), 0);
        var isFirst = true;
        byTens.CollectionChanged += (_, _) =>
        {
            ++collectionTold;
            if (isFirst)
                ((INotifyDictionaryChanged<int, Runner>)byTens).DictionaryChanged += (_, e) => late.Add(e.Action);
            isFirst = false;
        };
        runners.Move(0, 2);
        Assert.AreEqual((0, 0), (copy.Told.Count, collectionTold));
        runners.Add(new("new", 40));
        Assert.AreEqual((1, 0), (copy.Told.Count, late.Count));
        runners.RemoveAt(0);
        Assert.AreEqual((2, "Remove"), (copy.Told.Count, string.Join(", ", late)));
    }

    [TestMethod]
    public void AlsoOfADefaultKeyAndValueWhichCouldNotBeHadBefore()
    {
        var runner = new Runner(null, 10);
        var pairs = new CollectionObserver().ObserveReadOnlyList(new[] { runner }).ObserveToDictionary(runner => runner.Name!.Length, runner => runner.Minutes - 10);
        var copy = new Copy<int, int>(pairs);
        copy.AssertIs([]);
        runner.Name = "";
        copy.AssertIs([new(0, 0)]);
        Assert.IsNull(pairs.OperationFault);
        runner.Name = null;
        copy.AssertIs([]);
        Assert.IsNotNull(pairs.OperationFault);
    }

    [TestMethod]
    public void WhereTheDictionarySaysWhichKeysAreTheSame()
    {
        var sorted = new ObservableSortedDictionary<string, int>(StringComparer.OrdinalIgnoreCase) { ["a"] = 1, ["b"] = 2 };
        var hashed = new ObservableDictionary<string, int>(StringComparer.OrdinalIgnoreCase) { ["a"] = 1, ["b"] = 2 };
        var observer = new CollectionObserver();
        foreach (var (what, all, change) in new (string, IObservableDictionaryQuery<string, int>, Action)[]
        {
            ("sorted", observer.ObserveReadOnlyDictionary(sorted), () => sorted["B"] = 3),
            ("hashed", observer.ObserveReadOnlyDictionary(hashed), () => hashed["B"] = 3),
            ("sorted, which announces nothing", observer.ObserveReadOnlyDictionary(new SortedDictionary<string, int>(StringComparer.OrdinalIgnoreCase) { ["a"] = 1, ["b"] = 3 }), () => { }),
            ("a sorted list, which announces nothing", observer.ObserveReadOnlyDictionary(new SortedList<string, int>(StringComparer.OrdinalIgnoreCase) { ["a"] = 1, ["b"] = 3 }), () => { }),
            ("concurrent", observer.ObserveReadOnlyDictionary(new ConcurrentDictionary<string, int>(StringComparer.OrdinalIgnoreCase) { ["a"] = 1, ["b"] = 3 }), () => { }),
            ("immutable", observer.ObserveReadOnlyDictionary(ImmutableDictionary.Create<string, int>(StringComparer.OrdinalIgnoreCase).Add("a", 1).Add("b", 3)), () => { }),
            ("being built", observer.ObserveReadOnlyDictionary(ImmutableDictionary.Create<string, int>(StringComparer.OrdinalIgnoreCase).Add("a", 1).Add("b", 3).ToBuilder()), () => { }),
            ("immutable and sorted", observer.ObserveReadOnlyDictionary(ImmutableSortedDictionary.Create<string, int>(StringComparer.OrdinalIgnoreCase).Add("a", 1).Add("b", 3)), () => { }),
            ("being built and sorted", observer.ObserveReadOnlyDictionary(ImmutableSortedDictionary.Create<string, int>(StringComparer.OrdinalIgnoreCase).Add("a", 1).Add("b", 3).ToBuilder()), () => { }),
#if NET8_0_OR_GREATER
            ("frozen", observer.ObserveReadOnlyDictionary(System.Collections.Frozen.FrozenDictionary.ToFrozenDictionary(new Dictionary<string, int> { ["a"] = 1, ["b"] = 3 }, StringComparer.OrdinalIgnoreCase)), () => { }),
#endif
            ("hashed, which announces nothing", observer.ObserveReadOnlyDictionary(new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase) { ["a"] = 1, ["b"] = 3 }), () => { })
        })
        {
            var value = all.ObserveValueForOrDefault("B");
            var told = new List<NotifyDictionaryChangedAction>();
            ((INotifyDictionaryChanged<string, int>)all).DictionaryChanged += (_, e) => told.Add(e.Action);
            change();
            Assert.AreEqual((3, 3, 1, true, 2), (value.Evaluation.Result, all["b"], all["A"], all.ContainsKey("B"), all.Count), what);
            Assert.IsTrue(told.All(action => action == NotifyDictionaryChangedAction.Replace), what);
        }
    }

    [TestMethod]
    public void ThroughChangesMadeWhileOneIsTold()
    {
        var race = new ObservableDictionary<string, int> { ["a"] = 1, ["b"] = 2 };
        var all = new CollectionObserver().ObserveReadOnlyDictionary(race);
        var isFirst = true;
        ((INotifyDictionaryChanged<string, int>)all).DictionaryChanged += (_, _) =>
        {
            if (!isFirst)
                return;
            isFirst = false;
            race["c"] = 4;
            race.Remove("a");
            race.Add("d", 5);
        };
        var copy = new Copy<string, int>(all);
        race.Add("c", 3);
        copy.AssertIs(race);
        Assert.AreEqual("Add +1, Replace -1 +1, Remove -1, Add +1", string.Join(", ", copy.Told));
    }

    static void AssertFollows<TDictionary>(TDictionary dictionary, Action change, params Expression<Func<TDictionary, int>>[] reads)
        where TDictionary : class
    {
        var observer = new ExpressionObserver();
        var queries = Race.Observe(new ObservableCollection<TDictionary> { dictionary });
        var observations = reads.Select(read => (Read: read, Alone: observer.Observe(read, dictionary), OfElement: queries.ObserveSelect(read))).ToArray();
        for (var i = 0; i < 3; ++i)
        {
            change();
            foreach (var (read, alone, ofElement) in observations)
            {
                var expected = read.Compile()(dictionary);
                Assert.AreEqual(expected, alone.Evaluation.Result, read.ToString());
                Assert.AreEqual(expected, ofElement[0], read.ToString());
            }
        }
    }

    [TestMethod]
    public void WhoseKeysAndValuesCanBeReadByThemselves()
    {
        var plain = new ObservableDictionary<string, int> { { "a", 1 } };
        var next = 0;
        void change()
        {
            plain.Add($"k{++next}", next);
            plain["a"] = next * 100;
        }
        AssertFollows<ObservableDictionary<string, int>>(plain, change, all => all.Values.Sum(), all => all.Keys.Count, all => all.Values.Count);
        AssertFollows<IReadOnlyDictionary<string, int>>(plain, change, all => all.Values.Sum(), all => all.Keys.Count());
        AssertFollows<IDictionary<string, int>>(plain, change, all => all.Values.Sum(), all => all.Keys.Count);
        var numbers = new ObservableCollection<int> { 1 };
        var query = new CollectionObserver().ObserveReadOnlyList(numbers).ObserveToDictionary(number => number);
        AssertFollows<IReadOnlyDictionary<int, int>>(query, () => numbers.Add(++next), all => all.Values.Sum(), all => all.Keys.Sum());
    }
}
