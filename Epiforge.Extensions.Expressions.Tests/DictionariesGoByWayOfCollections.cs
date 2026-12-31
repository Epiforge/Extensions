namespace Epiforge.Extensions.Expressions.Tests;

[TestClass]
public class DictionariesGoByWayOfCollections
{
    static readonly IComparer<int> backwards = Comparer<int>.Create((x, y) => y.CompareTo(x));

    static readonly (string Name, Func<IObservableDictionaryQuery<int, int>, IDisposable> Observe, Func<IReadOnlyDictionary<int, int>, object?> Really)[] all =
    [
        ("aggregate", d => d.ObserveAggregate(() => 1, (all, key, value) => all + key * value, all => $"{all}"), d => $"{1 + d.Sum(pair => pair.Key * pair.Value)}"),
        ("all", d => d.ObserveAll((key, value) => value > key), d => d.All(pair => pair.Value > pair.Key)),
        ("any", d => d.ObserveAny(), d => d.Any()),
        ("any which", d => d.ObserveAny((key, value) => value > key), d => d.Any(pair => pair.Value > pair.Key)),
        ("average", d => d.ObserveAverage(), d => d.Sum(pair => pair.Value) / Of(d.Count)),
        ("average of", d => d.ObserveAverage((key, value) => (double)key + value), d => d.Average(pair => (double)pair.Key + pair.Value)),
        ("count", d => d.ObserveCount(), d => d.Count),
        ("count which", d => d.ObserveCount((key, value) => value > key), d => d.Count(pair => pair.Value > pair.Key)),
        ("first", d => d.ObserveFirst(), d => d.MinBy(pair => pair.Key)),
        ("first which", d => d.ObserveFirst((key, value) => value > key), d => d.Where(pair => pair.Value > pair.Key).MinBy(pair => pair.Key)),
        ("first by", d => d.ObserveFirst(backwards), d => d.MaxBy(pair => pair.Key)),
        ("first which by", d => d.ObserveFirst((key, value) => value > key, backwards), d => d.Where(pair => pair.Value > pair.Key).MaxBy(pair => pair.Key)),
        ("first or default", d => d.ObserveFirstOrDefault(), d => d.OrderBy(pair => pair.Key).FirstOrDefault()),
        ("first or default which", d => d.ObserveFirstOrDefault((key, value) => value > key), d => d.OrderBy(pair => pair.Key).FirstOrDefault(pair => pair.Value > pair.Key)),
        ("first or default by", d => d.ObserveFirstOrDefault(backwards), d => d.OrderBy(pair => pair.Key).LastOrDefault()),
        ("first or default which by", d => d.ObserveFirstOrDefault((key, value) => value > key, backwards), d => d.OrderBy(pair => pair.Key).LastOrDefault(pair => pair.Value > pair.Key)),
        ("last", d => d.ObserveLast(), d => d.MaxBy(pair => pair.Key)),
        ("last which", d => d.ObserveLast((key, value) => value > key), d => d.Where(pair => pair.Value > pair.Key).MaxBy(pair => pair.Key)),
        ("last by", d => d.ObserveLast(backwards), d => d.MinBy(pair => pair.Key)),
        ("last which by", d => d.ObserveLast((key, value) => value > key, backwards), d => d.Where(pair => pair.Value > pair.Key).MinBy(pair => pair.Key)),
        ("last or default", d => d.ObserveLastOrDefault(), d => d.OrderBy(pair => pair.Key).LastOrDefault()),
        ("last or default which", d => d.ObserveLastOrDefault((key, value) => value > key), d => d.OrderBy(pair => pair.Key).LastOrDefault(pair => pair.Value > pair.Key)),
        ("last or default by", d => d.ObserveLastOrDefault(backwards), d => d.OrderBy(pair => pair.Key).FirstOrDefault()),
        ("last or default which by", d => d.ObserveLastOrDefault((key, value) => value > key, backwards), d => d.OrderBy(pair => pair.Key).FirstOrDefault(pair => pair.Value > pair.Key)),
        ("max", d => d.ObserveMax(), d => d.Max(pair => pair.Value)),
        ("max of", d => d.ObserveMax((key, value) => key - value), d => d.Max(pair => pair.Key - pair.Value)),
        ("min", d => d.ObserveMin(), d => d.Min(pair => pair.Value)),
        ("min of", d => d.ObserveMin((key, value) => key - value), d => d.Min(pair => pair.Key - pair.Value)),
        ("single", d => d.ObserveSingle(), d => d.Single()),
        ("single which", d => d.ObserveSingle((key, value) => value > key), d => d.Single(pair => pair.Value > pair.Key)),
        ("single or default", d => d.ObserveSingleOrDefault(), d => d.SingleOrDefault()),
        ("single or default which", d => d.ObserveSingleOrDefault((key, value) => value > key), d => d.SingleOrDefault(pair => pair.Value > pair.Key)),
        ("sum", d => d.ObserveSum(), d => d.Sum(pair => pair.Value)),
        ("sum of", d => d.ObserveSum((key, value) => key * value), d => d.Sum(pair => pair.Key * pair.Value)),
        ("cast", d => d.ObserveCast<IComparable>(), d => Told(d)),
        ("of type", d => d.ObserveSelect((key, value) => key, (key, value) => value > key ? (object)value : "none").ObserveOfType<int>(), d => Told(d.Where(pair => pair.Value > pair.Key))),
        ("elsewhere", d => d.ObserveUsingSynchronizationContextEventually(new AtOnce()), d => Told(d))
    ];

    static IEnumerable<object[]> All =>
        all.Select(static one => new object[] { one.Name });

    static object? Now(IDisposable query) =>
        query.GetType().GetProperty("Evaluation") is { } evaluation && evaluation.GetValue(query) is ITuple both ? both[0] is null ? both[1] : "at fault" : Told((IEnumerable)query);

    static int Of(int count) =>
        count > 0 ? count : throw new InvalidOperationException();

    static object? Really(Func<object?> really)
    {
        try
        {
            return really();
        }
        catch (InvalidOperationException)
        {
            return "at fault";
        }
    }

    static string Told(IEnumerable pairs) =>
        string.Join(' ', pairs.Cast<object>().Select(static pair => $"{pair}").OrderBy(static told => told, StringComparer.Ordinal));

    [TestMethod]
    [DynamicData(nameof(All))]
    public void EachYieldsWhatLinqDoes(string name)
    {
        var (_, observe, really) = all.Single(one => one.Name == name);
        var random = new Random(1);
        var dictionary = new ObservableDictionary<int, int>();
        using var pairs = new CollectionObserver().ObserveReadOnlyDictionary(dictionary);
        using var query = observe(pairs);
        for (var i = 0; i < 300; ++i)
        {
            var (key, value) = (random.Next(1, i % 50 < 25 ? 9 : 3), random.Next(1, 9));
            if (random.Next(2) == 0)
                dictionary.Remove(key);
            else
                dictionary[key] = value;
            var expected = Really(() => really(dictionary));
            if (expected is KeyValuePair<int, int> { Key: 0 } && !name.Contains("default"))
                expected = "at fault";
            Assert.AreEqual(expected, Now(query), $"{name} after {i} changes: {Told(dictionary)}");
        }
    }

    [TestMethod]
    [DynamicData(nameof(All))]
    public void TwoWhoAskEachLetGoOfTheirOwnAndNothingStays(string name)
    {
        var (_, observe, really) = all.Single(one => one.Name == name);
        var dictionary = new ObservableDictionary<int, int> { [1] = 2 };
        var observer = new CollectionObserver();
        var pairs = observer.ObserveReadOnlyDictionary(dictionary);
        var held = observer.QueriesHeld;
        var (one, other) = (observe(pairs), observe(pairs));
        one.Dispose();
        one.Dispose();
        dictionary[1] = 3;
        Assert.AreEqual(really(dictionary), Now(other));
        other.Dispose();
        Assert.AreEqual(name == "of type" ? held + 2 : held, observer.QueriesHeld);
    }

    static int asked;

    static bool Asked(int key, int value)
    {
        ++asked;
        return value > key;
    }

    static readonly IComparer<int> asking = Comparer<int>.Create((x, y) =>
    {
        ++asked;
        return x.CompareTo(y);
    });

    static readonly Func<IObservableDictionaryQuery<int, int>, IDisposable>[] shared =
    [
        d => d.ObserveAll((key, value) => Asked(key, value)),
        d => d.ObserveAny((key, value) => Asked(key, value)),
        d => d.ObserveCount((key, value) => Asked(key, value)),
        d => d.ObserveFirst(asking),
        d => d.ObserveFirst((key, value) => Asked(key, value), asking),
        d => d.ObserveFirstOrDefault(asking),
        d => d.ObserveFirstOrDefault((key, value) => Asked(key, value), asking),
        d => d.ObserveLast(asking),
        d => d.ObserveLast((key, value) => Asked(key, value), asking),
        d => d.ObserveLastOrDefault(asking),
        d => d.ObserveLastOrDefault((key, value) => Asked(key, value), asking),
        d => d.ObserveSingle((key, value) => Asked(key, value)),
        d => d.ObserveSingleOrDefault((key, value) => Asked(key, value)),
        d => d.ObserveWhere((key, value) => Asked(key, value))
    ];

    [TestMethod]
    public void WhatEqualOnesGoByIsShared()
    {
        foreach (var observe in shared)
        {
            using var pairs = new CollectionObserver().ObserveReadOnlyDictionary(new ObservableDictionary<int, int> { [1] = 2, [2] = 1, [3] = 4 });
            asked = 0;
            using var one = observe(pairs);
            Assert.AreNotEqual(0, asked);
            asked = 0;
            using var other = observe(pairs);
            Assert.AreEqual(0, asked, $"{Array.IndexOf(shared, observe)}");
        }
    }

    [TestMethod]
    public void ALambdaMayMakeThem()
    {
        var dictionary = new ObservableDictionary<int, int> { [1] = 2 };
        var observer = new CollectionObserver();
        var pairs = observer.ObserveReadOnlyDictionary(dictionary);
        var runners = new ObservableCollection<Runner> { new("one", 1), new("two", 2) };
        var those = observer.ObserveReadOnlyList(runners);
        var held = observer.QueriesHeld;
        var counts = those.ObserveSelect(runner => runner.Minutes > 1 ? pairs.ObserveCount((key, value) => value > runner.Minutes).Evaluation.Result : pairs.ObserveFirst(backwards).Evaluation.Result.Value);
        CollectionAssert.AreEqual(new[] { 2, 0 }, counts.ToArray());
        dictionary[4] = 5;
        CollectionAssert.AreEqual(new[] { 5, 1 }, counts.ToArray());
        runners[0].Minutes = 4;
        CollectionAssert.AreEqual(new[] { 1, 1 }, counts.ToArray());
        counts.Dispose();
        Assert.AreEqual(held, observer.QueriesHeld);
    }

    [TestMethod]
    public void TheKeysOwnOrderAndComparerStay()
    {
        var observer = new CollectionObserver();
        using var sorted = observer.ObserveReadOnlyDictionary(new SortedDictionary<int, int>(backwards) { [1] = 1, [3] = 3 });
        using var first = sorted.ObserveFirst();
        using var last = sorted.ObserveLast((key, value) => value < 9);
        Assert.AreEqual((3, 1), (first.Evaluation.Result.Key, last.Evaluation.Result.Key));
        using var cube = observer.ObserveReadOnlyDictionary(new SortedDictionary<int, int>(Comparer<int>.Create((x, y) => (y % 10).CompareTo(x % 10))) { [1] = 1, [13] = 3 });
        var held = observer.QueriesHeld;
        foreach (var made in new[] { cube.ObserveOfType<int>(), cube.ObserveCast<int>(), cube.ObserveWhere((key, value) => value > 0), cube.ObserveUsingSynchronizationContextEventually(new AtOnce()) })
            using (made)
            {
                using var highest = made.ObserveFirst();
                Assert.AreEqual((13, 3, 1, false), (highest.Evaluation.Result.Key, made[3], made[21], made.ContainsKey(2)));
            }
        Assert.AreEqual(held, observer.QueriesHeld);
        using var words = observer.ObserveReadOnlyDictionary(new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase) { ["One"] = 1 });
        using var cast = words.ObserveCast<object>();
        using var elsewhere = words.ObserveUsingSynchronizationContextEventually(new AtOnce());
        Assert.AreEqual((1, 1), (cast["ONE"], elsewhere["one"]));
    }

    [TestMethod]
    public void WhatCannotBeMadeLeavesNothing()
    {
        var observer = new CollectionObserver();
        using var pairs = observer.ObserveReadOnlyDictionary(new Dictionary<Wordless, string> { [new()] = "one" });
        var held = observer.QueriesHeld;
        Assert.ThrowsException<ArgumentException>(() => pairs.ObserveFirst());
        Assert.ThrowsException<ArgumentNullException>(() => pairs.ObserveLast((IComparer<Wordless>)null!));
        Assert.ThrowsException<ArgumentNullException>(() => pairs.ObserveAny(null!));
        Assert.ThrowsException<ArgumentNullException>(() => pairs.ObserveAggregate<int, int>(() => 0, null!, all => all));
        Assert.ThrowsException<ArgumentNullException>(() => pairs.ObserveUsingSynchronizationContextEventually(null!));
        Assert.AreEqual(held, observer.QueriesHeld);
    }

    [TestMethod]
    public void NobodySeesHalfADictionaryElsewhere()
    {
        var dictionary = new ObservableDictionary<int, int>();
        var later = new Later();
        using var pairs = new CollectionObserver().ObserveReadOnlyDictionary(dictionary);
        using var elsewhere = pairs.ObserveUsingSynchronizationContextEventually(later);
        var told = new List<string>();
        ((INotifyDictionaryChanged<int, int>)elsewhere).DictionaryChanged += (_, e) => told.Add($"{e.Action} {elsewhere.Count}");
        dictionary.AddRange(new Dictionary<int, int> { [1] = 1, [2] = 2, [3] = 3 });
        Assert.AreEqual(0, elsewhere.Count);
        later.Run();
        dictionary[2] = 9;
        later.Run();
        dictionary.Remove(1);
        later.Run();
        CollectionAssert.AreEqual(new[] { "Add 3", "Replace 3", "Remove 2" }, told, string.Join(", ", told));
    }

    sealed class AtOnce :
        SynchronizationContext
    {
        public override void Post(SendOrPostCallback d, object? state) =>
            d(state);
    }

    sealed class Wordless;
}
