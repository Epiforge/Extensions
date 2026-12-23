namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// The first and last pairs of a dictionary by a comparer which ties keys the dictionary tells apart, tied pairs being in the order they joined the query
/// </summary>
[TestClass]
public class DictionaryKeysTiedByAComparer
{
    sealed class ByLength :
        IComparer<string>
    {
        public int Compare(string? x, string? y) =>
            x!.Length.CompareTo(y!.Length);
    }

    static readonly string[] kinds = ["first", "first or default", "last", "last or default"];

    static IObservableScalarQuery<KeyValuePair<string, int>> Observe(IObservableDictionaryQuery<string, int> pairs, string kind, IComparer<string> comparer) =>
        kind switch
        {
            "first" => pairs.ObserveFirst(comparer),
            "first or default" => pairs.ObserveFirstOrDefault(comparer),
            "last" => pairs.ObserveLast(comparer),
            _ => pairs.ObserveLastOrDefault(comparer)
        };

    static KeyValuePair<string, int> Pair(string key, int value) =>
        new(key, value);

    [TestMethod]
    [DataRow("first", "b", 1)]
    [DataRow("first or default", "b", 1)]
    [DataRow("last", "B", 2)]
    [DataRow("last or default", "B", 2)]
    public void AQueryBuildsOverTiedKeys(string kind, string key, int value)
    {
        var source = new ObservableDictionary<string, int> { ["b"] = 1, ["B"] = 2 };
        using var sourceQuery = CollectionObserverHelpers.Create().ObserveReadOnlyDictionary(source);
        using var query = Observe(sourceQuery, kind, StringComparer.OrdinalIgnoreCase);
        Assert.AreEqual((null, Pair(key, value)), query.Evaluation);
    }

    [TestMethod]
    [DataRow("first")]
    [DataRow("first or default")]
    [DataRow("last")]
    [DataRow("last or default")]
    public void AQueryFollowsTheSurvivorOfATie(string kind)
    {
        foreach (var leaving in new[] { "b", "B" })
        {
            var source = new ObservableDictionary<string, int> { ["b"] = 1 };
            using var sourceQuery = CollectionObserverHelpers.Create().ObserveReadOnlyDictionary(source);
            using var query = Observe(sourceQuery, kind, StringComparer.OrdinalIgnoreCase);
            source.Add("B", 2);
            source.Remove(leaving);
            Assert.AreEqual((null, source.Single()), query.Evaluation, $"{leaving} left");
        }
    }

    [TestMethod]
    public void TiedPairsAreInTheOrderTheyJoined()
    {
        var source = new ObservableDictionary<string, int> { ["one"] = 1 };
        using var sourceQuery = CollectionObserverHelpers.Create().ObserveReadOnlyDictionary(source);
        using var first = sourceQuery.ObserveFirst(new ByLength());
        using var last = sourceQuery.ObserveLast(new ByLength());
        void assertEnds(string firstKey, string lastKey)
        {
            Assert.AreEqual((null, Pair(firstKey, source[firstKey])), first.Evaluation);
            Assert.AreEqual((null, Pair(lastKey, source[lastKey])), last.Evaluation);
        }
        source.Add("two", 2);
        source.Add("six", 6);
        source.Add("ten", 10);
        assertEnds("one", "ten");
        source["one"] = 11;
        source["six"] = 66;
        assertEnds("one", "ten");
        source.Remove("six");
        source.Remove("one");
        assertEnds("two", "ten");
        source.Add("one", 1);
        assertEnds("two", "one");
        source["one"] = 111;
        source["two"] = 22;
        assertEnds("two", "one");
        source.Remove("one");
        assertEnds("two", "ten");
        source.Add("ab", 5);
        source.Add("four", 4);
        assertEnds("ab", "four");
        source.RemoveRange(["ab", "four", "two"]);
        assertEnds("ten", "ten");
        source.Clear();
        Assert.IsNotNull(first.Evaluation.Fault);
        Assert.IsNotNull(last.Evaluation.Fault);
        source.Reset(new Dictionary<string, int> { ["abc"] = 1, ["def"] = 2 });
        assertEnds("abc", "def");
    }

    [TestMethod]
    public void AJoiningTieIsNotAnnouncedWhereTheAnswerStays()
    {
        var source = new ObservableDictionary<string, int> { ["b"] = 1 };
        using var sourceQuery = CollectionObserverHelpers.Create().ObserveReadOnlyDictionary(source);
        using var first = sourceQuery.ObserveFirst(StringComparer.OrdinalIgnoreCase);
        using var last = sourceQuery.ObserveLast(StringComparer.OrdinalIgnoreCase);
        var ofFirst = 0;
        var ofLast = 0;
        ((INotifyPropertyChanged)first).PropertyChanged += (_, _) => ++ofFirst;
        ((INotifyPropertyChanged)last).PropertyChanged += (_, _) => ++ofLast;
        source.Add("B", 2);
        Assert.AreEqual((0, 1), (ofFirst, ofLast));
        source["b"] = 3;
        Assert.AreEqual((1, 1), (ofFirst, ofLast));
        source.Remove("B");
        Assert.AreEqual((1, 2), (ofFirst, ofLast));
    }

    /// <summary>
    /// A dictionary whose own comparer takes two spellings for one key keeps the one it was first given, whichever a change names, though the ordering tells them apart
    /// </summary>
    [TestMethod]
    [DataRow("first")]
    [DataRow("first or default")]
    [DataRow("last")]
    [DataRow("last or default")]
    public void KeysAreToldApartByTheDictionary(string kind)
    {
        var source = new ObservableDictionary<string, int>(StringComparer.OrdinalIgnoreCase) { ["alpha"] = 1, ["BETA"] = 2 };
        using var sourceQuery = CollectionObserverHelpers.Create().ObserveReadOnlyDictionary(source);
        using var query = Observe(sourceQuery, kind, StringComparer.Ordinal);
        var isFirst = kind.StartsWith("first");
        void assertInStep()
        {
            var ordered = sourceQuery.OrderBy(pair => pair.Key, StringComparer.Ordinal).ToList();
            Assert.AreEqual((null, isFirst ? ordered[0] : ordered[^1]), query.Evaluation);
        }
        assertInStep();
        source["ALPHA"] = 3;
        assertInStep();
        source["beta"] = 4;
        assertInStep();
        source.Remove("Alpha");
        assertInStep();
        source.Add("GAMMA", 5);
        source.RemoveRange(["Beta"]);
        assertInStep();
        source.ReplaceRange([new("gamma", 6), new("Gamma", 7)]);
        assertInStep();
    }

    /// <summary>
    /// A key exchanged for another spelling of it is the new one from then on, and joins anew
    /// </summary>
    [TestMethod]
    [DataRow("first", true)]
    [DataRow("first", false)]
    [DataRow("first or default", true)]
    [DataRow("first or default", false)]
    [DataRow("last", true)]
    [DataRow("last", false)]
    [DataRow("last or default", true)]
    [DataRow("last or default", false)]
    public void AKeyExchangedForAnotherSpellingIsTheNewOne(string kind, bool isToldApartByTheOrdering)
    {
        var source = new ObservableDictionary<string, int>(StringComparer.OrdinalIgnoreCase) { ["a"] = 1, ["c"] = 3 };
        using var sourceQuery = CollectionObserverHelpers.Create().ObserveReadOnlyDictionary(source);
        IComparer<string> comparer = isToldApartByTheOrdering ? StringComparer.Ordinal : StringComparer.OrdinalIgnoreCase;
        using var query = Observe(sourceQuery, kind, comparer);
        void assertInStep()
        {
            var ordered = source.OrderBy(pair => pair.Key, comparer).ToList();
            Assert.AreEqual((null, kind.StartsWith("first") ? ordered[0] : ordered[^1]), query.Evaluation);
        }
        assertInStep();
        source.ReplaceRange(["c"], [new("C", 9)]);
        assertInStep();
        source.ReplaceRange(["a"], [new("A", 7)]);
        assertInStep();
        source.ReplaceRange(["C"], [new("c", 5)]);
        assertInStep();
        source.Remove("a");
        source.Add("a", 2);
        assertInStep();
    }

    /// <summary>
    /// Threads write one entry in different spellings at once, after which each answer is a pair the dictionary holds, whichever spelling of its key it has
    /// </summary>
    [TestMethod]
    public void WritersOfOneEntryInDifferentSpellingsLeaveAnswersTheDictionaryHolds()
    {
        string[] spellings = ["beta", "BETA", "Beta", "bETA"];
        const int writes = 500;
        for (var round = 0; round < 20; ++round)
        {
            var source = new ObservableConcurrentDictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            source["beta"] = -1;
            if (round % 2 is 1)
                source["Z"] = -2;
            using var sourceQuery = CollectionObserverHelpers.Create().ObserveReadOnlyDictionary(source);
            var queries = kinds.Select(kind => (Kind: kind, Query: Observe(sourceQuery, kind, StringComparer.Ordinal))).ToList();
            var thrown = new ConcurrentQueue<Exception>();
            using var start = new Barrier(spellings.Length);
            var writers = Enumerable.Range(0, spellings.Length).Select(writer => new Thread(() =>
            {
                try
                {
                    start.SignalAndWait();
                    for (var write = 0; write < writes; ++write)
                        source[spellings[(writer + write) % spellings.Length]] = writer * writes + write;
                }
                catch (Exception ex)
                {
                    thrown.Enqueue(ex);
                }
            })).ToList();
            writers.ForEach(writer => writer.Start());
            writers.ForEach(writer => writer.Join());
            Assert.IsTrue(thrown.IsEmpty, string.Join(Environment.NewLine, thrown));
            foreach (var (kind, query) in queries)
            {
                var (fault, (key, value)) = query.Evaluation;
                Assert.IsNull(fault, $"round {round}, {kind}");
                Assert.IsTrue(source.TryGetValue(key, out var held), $"round {round}, {kind} yields {key}");
                Assert.AreEqual(held, value, $"round {round}, {kind} yields {key}");
                query.Dispose();
            }
        }
    }

    /// <summary>
    /// The oracle keeps the keys in the order they joined, and orders them stably by the comparer
    /// </summary>
    [TestMethod]
    [DataRow(false, false)]
    [DataRow(false, true)]
    [DataRow(true, false)]
    [DataRow(true, true)]
    public void RandomChangesAgreeWithTheDictionary(bool ignoresCase, bool isFiltered)
    {
        string[] names = ["a", "A", "b", "B", "c", "C", "aa", "AA", "aA", "bb", "BB", "ccc", "CCC", "dDd"];
        IComparer<string>[] comparers = [StringComparer.OrdinalIgnoreCase, StringComparer.Ordinal, new ByLength(), Comparer<string>.Create((_, _) => 0)];
        var equality = ignoresCase ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
        for (var seed = 0; seed < 25; ++seed)
        {
            var random = new Random(seed);
            var source = new ObservableDictionary<string, int>(equality);
            foreach (var name in names)
                if (random.Next(2) is 0)
                    source.TryAdd(name, random.Next(10));
            var observer = CollectionObserverHelpers.Create();
            using (var sourceQuery = observer.ObserveReadOnlyDictionary(source))
            using (var filter = sourceQuery.ObserveWhere((_, value) => value > 2))
            {
                var pairs = isFiltered ? filter : sourceQuery;
                var queries = comparers.SelectMany(comparer => kinds.Select(kind => (comparer, kind, query: Observe(pairs, kind, comparer)))).ToList();
                var joined = pairs.Select(pair => pair.Key).ToList();
                void changed(object? sender, NotifyDictionaryChangedEventArgs<string, int> e)
                {
                    if (e.Action is NotifyDictionaryChangedAction.Reset)
                        joined = [..pairs.Select(pair => pair.Key)];
                    else if (e.Action is NotifyDictionaryChangedAction.Remove)
                        joined.RemoveAll(key => e.OldItems.Any(pair => equality.Equals(pair.Key, key)));
                    else if (e.Action is NotifyDictionaryChangedAction.Add)
                        joined.AddRange(e.NewItems.Select(pair => pair.Key));
                    else
                        foreach (var ((oldKey, _), (newKey, _)) in e.OldItems.Zip(e.NewItems))
                            if (oldKey != newKey)
                            {
                                joined.RemoveAll(key => equality.Equals(key, oldKey));
                                joined.Add(newKey);
                            }
                }
                ((INotifyDictionaryChanged<string, int>)pairs).DictionaryChanged += changed;
                for (var step = 0; step < 80; ++step)
                {
                    string name() =>
                        names[random.Next(names.Length)];
                    var operation = random.Next(8);
                    switch (operation)
                    {
                        case 0:
                        case 1:
                            source[name()] = random.Next(10);
                            break;
                        case 2:
                            source.TryAdd(name(), random.Next(10));
                            break;
                        case 3:
                        case 4:
                            source.Remove(name());
                            break;
                        case 5:
                            source.RemoveRange([name(), name()]);
                            break;
                        case 6:
                            var removing = new[] { name(), name() }.Distinct(equality).ToArray();
                            source.ReplaceRange(removing, new[] { name(), name(), name() }.Distinct(equality).Where(key => removing.Contains(key, equality) || !source.ContainsKey(key)).Select(key => Pair(key, random.Next(10))).ToList());
                            break;
                        default:
                            if (random.Next(5) is 0)
                                source.Reset(names.Where(_ => random.Next(3) is 0).Distinct(equality).ToDictionary(key => key, _ => random.Next(10)));
                            else
                                source.ReplaceRange(source.Where(_ => random.Next(2) is 0).Select(pair => Pair(pair.Key, random.Next(10))).ToList());
                            break;
                    }
                    Assert.AreEqual(pairs.Count, joined.Count);
                    foreach (var (comparer, kind, query) in queries)
                    {
                        var context = $"seed {seed}, step {step}, operation {operation}, {kind} by comparer {Array.IndexOf(comparers, comparer)}";
                        var (fault, result) = query.Evaluation;
                        if (joined.Count is 0)
                        {
                            Assert.AreEqual(kind.EndsWith("default"), fault is null, context);
                            Assert.AreEqual(default, result, context);
                            continue;
                        }
                        var ordered = joined.OrderBy(key => key, comparer);
                        var expected = kind.StartsWith("first") ? ordered.First() : ordered.Last();
                        Assert.IsNull(fault, context);
                        Assert.AreEqual(Pair(expected, pairs[expected]), result, context);
                        Assert.IsTrue(pairs.TryGetValue(result.Key, out var held) && held == result.Value, $"{context}: the dictionary does not hold the pair");
                    }
                }
                ((INotifyDictionaryChanged<string, int>)pairs).DictionaryChanged -= changed;
                foreach (var (_, _, query) in queries)
                    query.Dispose();
            }
            Assert.AreEqual(0, observer.CachedObservableQueries);
        }
    }
}
