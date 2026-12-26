namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// The first and last pairs of a dictionary by the default comparer are refused as they are asked for where no two keys of the type could be compared; where the type permits a comparison and the keys held do not, the query faults until they do, as LINQ throws over the same pairs in the order of their keys
/// </summary>
[TestClass]
public class KeysWhichCannotBeCompared
{
    public sealed class Closed;

    public sealed class Holder(object key, bool isIn = true) :
        INotifyPropertyChanged
    {
        PropertyChangedEventHandler? propertyChanged;

        public bool IsIn
        {
            get
            {
                ++Reads;
                return isIn;
            }
            set
            {
                isIn = value;
                propertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsIn)));
            }
        }

        public object Key
        {
            get => key;
            set
            {
                key = value;
                propertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Key)));
            }
        }

        public int Reads { get; private set; }

        public int Subscriptions { get; private set; }

        public event PropertyChangedEventHandler? PropertyChanged
        {
            add
            {
                ++Subscriptions;
                propertyChanged += value;
            }
            remove => propertyChanged -= value;
        }
    }

    /// <summary>
    /// A key which can be told to throw as it is compared
    /// </summary>
    public sealed class Touchy(int rank) :
        IComparable
    {
        public Exception? Refusal { get; set; }

        public int CompareTo(object? obj) =>
            Refusal is not null ? throw Refusal : ((Touchy)obj!).Refusal is { } refusal ? throw refusal : Rank.CompareTo(((Touchy)obj).Rank);

        public int Rank { get; } = rank;
    }

    /// <summary>
    /// A value whose own equality throws
    /// </summary>
    public sealed class Unequal
    {
        public override bool Equals(object? obj) =>
            throw new InvalidOperationException("this value cannot be told from another");

        public override int GetHashCode() =>
            0;
    }

    static readonly string[] kinds = ["first", "first or default", "last", "last or default"];

    static (CollectionObserver Observer, List<(ObserverFaultKind Kind, Exception Exception)> Reports) Observer(bool observesElementsDirectly)
    {
        var reports = new List<(ObserverFaultKind Kind, Exception Exception)>();
        var observer = new CollectionObserver(new ExpressionObserver(new ExpressionObserverOptions { ObservesElementsDirectly = observesElementsDirectly }));
        observer.UnhandledException += (_, e) =>
        {
            reports.Add((e.Kind, e.Exception));
            e.Handled = true;
        };
        return (observer, reports);
    }

    static IObservableScalarQuery<KeyValuePair<TKey, TValue>> Observe<TKey, TValue>(IObservableDictionaryQuery<TKey, TValue> source, string kind)
        where TKey : notnull =>
        kind switch
        {
            "first" => source.ObserveFirst(),
            "first or default" => source.ObserveFirstOrDefault(),
            "last" => source.ObserveLast(),
            _ => source.ObserveLastOrDefault()
        };

    static IObservableScalarQuery<KeyValuePair<TKey, Holder>> ObserveThoseIn<TKey>(IObservableDictionaryQuery<TKey, Holder> source, string kind)
        where TKey : notnull =>
        kind switch
        {
            "first" => source.ObserveFirst((_, holder) => holder.IsIn),
            "first or default" => source.ObserveFirstOrDefault((_, holder) => holder.IsIn),
            "last" => source.ObserveLast((_, holder) => holder.IsIn),
            _ => source.ObserveLastOrDefault((_, holder) => holder.IsIn)
        };

    static string Shown((Exception? Fault, KeyValuePair<object, Holder> Result) evaluation) =>
        evaluation.Fault switch
        {
            null => $"{evaluation.Result.Key}",
            EvaluationFaultException { InnerException: ArgumentException } => "a fault",
            InvalidOperationException => "nothing",
            _ => $"{evaluation.Fault}"
        };

    static string Linq(IEnumerable<KeyValuePair<object, Holder>> pairs, string kind)
    {
        var ordered = pairs.OrderBy(pair => pair.Key);
        try
        {
            return $"{(kind switch { "first" => ordered.First(), "first or default" => ordered.FirstOrDefault(), "last" => ordered.Last(), _ => ordered.LastOrDefault() }).Key}";
        }
        catch (InvalidOperationException ex) when (ex.InnerException is null)
        {
            return "nothing";
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
        {
            return "a fault";
        }
    }

    [TestMethod]
    [DataRow(0, false)]
    [DataRow(1, false)]
    [DataRow(2, false)]
    [DataRow(2, true)]
    public void AKeyTypeWhichCanNeverBeComparedIsRefusedBeforeAnythingIsReadOrListenedTo(int count, bool observesElementsDirectly)
    {
        var holders = Enumerable.Range(0, count).Select(index => new Holder(index)).ToArray();
        var (observer, _) = Observer(observesElementsDirectly);
        using var query = observer.ObserveReadOnlyDictionary(new ObservableDictionary<Closed, Holder>(holders.ToDictionary(_ => new Closed())));
        var cached = query.CachedObservableQueries;
        foreach (var kind in kinds)
            foreach (var observe in new Func<IDisposable>[] { () => Observe(query, kind), () => ObserveThoseIn(query, kind) })
            {
                ArgumentException? refusal = null;
                try
                {
                    using var made = observe();
                }
                catch (ArgumentException ex)
                {
                    refusal = ex;
                }
                Assert.IsNotNull(refusal, $"{kind} was made");
                Assert.AreEqual(typeof(ArgumentException), refusal.GetType());
                StringAssert.Contains(refusal.Message, typeof(Closed).ToString());
            }
        Assert.AreEqual(cached, query.CachedObservableQueries);
        Assert.AreEqual(0, holders.Sum(holder => holder.Reads + holder.Subscriptions));
    }

    [TestMethod]
    public void WhatNeedsNoOrderOfKeysIsMadeWhateverTheirType()
    {
        var only = new Closed();
        var source = new ObservableDictionary<Closed, int> { [only] = 1 };
        var (observer, reports) = Observer(false);
        using var query = observer.ObserveReadOnlyDictionary(source);
        using var single = query.ObserveSingle();
        using var singleOrDefault = query.ObserveSingleOrDefault();
        using var singleOfThose = query.ObserveSingle((_, value) => value == 1);
        using var max = query.ObserveMax();
        using var first = query.ObserveFirst(Comparer<Closed>.Create((_, _) => 0));
        foreach (var made in new[] { single, singleOrDefault, singleOfThose, first })
            Assert.AreEqual((null, new KeyValuePair<Closed, int>(only, 1)), made.Evaluation);
        source.Add(new(), 2);
        Assert.IsInstanceOfType<InvalidOperationException>(single.Evaluation.Fault);
        Assert.AreEqual((null, new KeyValuePair<Closed, int>(only, 1)), singleOfThose.Evaluation);
        Assert.AreEqual((null, new KeyValuePair<Closed, int>(only, 1)), first.Evaluation);
        Assert.AreEqual((null, 2), max.Evaluation);
        Assert.AreEqual(0, reports.Count);
    }

    static IEnumerable<object[]> KindsAndChanges =>
        from kind in kinds
        from change in new[] { "removal", "removal of a range", "replacement of a range", "reset", "clearing", "a pair's own change" }
        from observesElementsDirectly in new[] { false, true }
        select new object[] { kind, change, observesElementsDirectly };

    [TestMethod]
    [DynamicData(nameof(KindsAndChanges))]
    public void KeysWhichCannotBeComparedFaultUntilOneOfThemLeaves(string kind, string change, bool observesElementsDirectly)
    {
        var (observer, reports) = Observer(observesElementsDirectly);
        var source = new ObservableDictionary<object, Holder>(new Dictionary<object, Holder> { [2] = new(2), ["a"] = new("a"), [1] = new(1) });
        using var sourceQuery = observer.ObserveReadOnlyDictionary(source);
        using var plain = Observe(sourceQuery, kind);
        using var those = ObserveThoseIn(sourceQuery, kind);
        void assertAsLinq(string expected)
        {
            Assert.AreEqual(Linq(source, kind), Shown(plain.Evaluation));
            Assert.AreEqual(Linq(source.Where(pair => pair.Value.IsIn), kind), Shown(those.Evaluation));
            Assert.AreEqual(expected, Shown(those.Evaluation));
        }
        assertAsLinq("a fault");
        source[2] = new(2);
        assertAsLinq("a fault");
        source.Add(3, new(3));
        assertAsLinq("a fault");
        switch (change)
        {
            case "removal":
                source.Remove("a");
                break;
            case "removal of a range":
                source.RemoveRange(["a", 2]);
                break;
            case "replacement of a range":
                source.ReplaceRange(["a"], [new KeyValuePair<object, Holder>(0, new(0))]);
                break;
            case "reset":
                source.Reset(new Dictionary<object, Holder> { [5] = new(5), [4] = new(4) });
                break;
            case "clearing":
                source.Clear();
                break;
            default:
                source["a"].IsIn = false;
                Assert.AreEqual(Linq(source.Where(pair => pair.Value.IsIn), kind), Shown(those.Evaluation));
                Assert.AreNotEqual("a fault", Shown(those.Evaluation));
                Assert.AreEqual("a fault", Shown(plain.Evaluation));
                source["a"].IsIn = true;
                assertAsLinq("a fault");
                source.Remove("a");
                break;
        }
        Assert.AreNotEqual("a fault", Shown(those.Evaluation));
        assertAsLinq(Shown(those.Evaluation));
        source.Add(9, new(9));
        assertAsLinq(Shown(those.Evaluation));
        source.Add("b", new("b"));
        assertAsLinq("a fault");
        source.Remove("b");
        assertAsLinq(Linq(source, kind));
        Assert.AreEqual(0, reports.Count, string.Join(", ", reports));
    }

    [TestMethod]
    [DataRow("first", false)]
    [DataRow("first", true)]
    [DataRow("last", false)]
    [DataRow("last", true)]
    public void AKeyAnElementChangesFaultsUntilItChangesAgain(string kind, bool observesElementsDirectly)
    {
        var (observer, reports) = Observer(observesElementsDirectly);
        var source = new ObservableRangeCollection<Holder>([new(1), new(2)]);
        using var sourceQuery = observer.ObserveReadOnlyList(source);
        using var pairs = sourceQuery.ObserveToDictionary(holder => holder.Key, holder => holder);
        using var query = Observe(pairs, kind);
        Assert.AreEqual(Linq(pairs, kind), Shown(query.Evaluation));
        source[0].Key = "a";
        Assert.AreEqual("a fault", Linq(pairs, kind));
        Assert.AreEqual("a fault", Shown(query.Evaluation));
        source[0].Key = 3;
        Assert.AreEqual(Linq(pairs, kind), Shown(query.Evaluation));
        Assert.AreEqual(0, reports.Count, string.Join(", ", reports));
    }

    [TestMethod]
    public void AFaultNamesTheKeyWhichCouldNotBeCompared()
    {
        var source = new ObservableDictionary<object, int> { [1] = 1 };
        using var sourceQuery = Observer(false).Observer.ObserveReadOnlyDictionary(source);
        using var query = sourceQuery.ObserveFirst();
        source.Add("a", 2);
        Assert.IsInstanceOfType<EvaluationFaultException>(query.Evaluation.Fault);
        Assert.AreEqual("a", ((EvaluationFaultException)query.Evaluation.Fault).Element);
    }

    [TestMethod]
    [DataRow("first")]
    [DataRow("first or default")]
    [DataRow("last")]
    [DataRow("last or default")]
    public void AKeyWhichThrowsAsItLeavesIsHeldNoMoreAndReportedOnce(string kind)
    {
        var (observer, reports) = Observer(false);
        var keys = new Touchy[] { new(1), new(2), new(3) };
        var source = new ObservableDictionary<Touchy, int>(keys.ToDictionary(key => key, key => key.Rank));
        using var sourceQuery = observer.ObserveReadOnlyDictionary(source);
        using var query = Observe(sourceQuery, kind);
        var isFirst = kind.StartsWith("first", StringComparison.Ordinal);
        var leaving = keys[isFirst ? 0 : 2];
        leaving.Refusal = new InvalidOperationException("this key refuses to be compared");
        source.Remove(leaving);
        Assert.AreEqual((null, new KeyValuePair<Touchy, int>(keys[1], 2)), query.Evaluation);
        Assert.AreEqual((ObserverFaultKind.ConsumerComparison, leaving.Refusal), reports.Single());
    }

    [TestMethod]
    public void AValueWhoseEqualityThrowsIsShown()
    {
        var (observer, reports) = Observer(false);
        var replacement = new Unequal();
        var source = new ObservableDictionary<int, Unequal> { [1] = new() };
        using var sourceQuery = observer.ObserveReadOnlyDictionary(source);
        using var query = sourceQuery.ObserveFirst();
        source[1] = replacement;
        Assert.IsNull(query.Evaluation.Fault);
        Assert.AreSame(replacement, query.Evaluation.Result.Value);
        Assert.AreEqual(0, reports.Count, string.Join(", ", reports));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void QueriesFaultWhereLinqThrowsAndNowhereElse(bool observesElementsDirectly)
    {
        for (var seed = 0; seed < 100; ++seed)
        {
            var random = new Random(seed);
            object MakeKey() =>
                random.Next(6) == 0 ? $"{(char)('a' + random.Next(3))}" : random.Next(8);
            KeyValuePair<object, Holder> Make(object key) =>
                new(key, new(key, random.Next(4) > 0));
            var (observer, reports) = Observer(observesElementsDirectly);
            var source = new ObservableDictionary<object, Holder>();
            using var sourceQuery = observer.ObserveReadOnlyDictionary(source);
            var queries = kinds.SelectMany(kind => new[] { (Kind: kind, IsPlain: true, Query: Observe(sourceQuery, kind)), (Kind: kind, IsPlain: false, Query: ObserveThoseIn(sourceQuery, kind)) }).ToArray();
            var told = queries.Select(query => Shown(query.Query.Evaluation)).ToArray();
            for (var i = 0; i < queries.Length; ++i)
            {
                var index = i;
                queries[i].Query.PropertyChanged += (_, _) => told[index] = Shown(queries[index].Query.Evaluation);
            }
            for (var step = 0; step < 50; ++step)
            {
                var held = source.Keys.ToList();
                var change = random.Next(8);
                switch (change)
                {
                    case 0 or 1 or 2:
                        var added = Make(MakeKey());
                        source[added.Key] = added.Value;
                        break;
                    case 3 when held.Count > 0:
                        source.Remove(held[random.Next(held.Count)]);
                        break;
                    case 4 when held.Count > 1:
                        source.RemoveRange(held.OrderBy(_ => random.Next()).Take(2).ToList());
                        break;
                    case 5 when held.Count > 0:
                        source[held[random.Next(held.Count)]].IsIn = random.Next(2) == 0;
                        break;
                    case 6 when held.Count > 0:
                        var replaced = held[random.Next(held.Count)];
                        source.ReplaceRange([replaced], [Make(MakeKey() is var key && held.Contains(key) ? replaced : key)]);
                        break;
                    case 7 when random.Next(4) == 0:
                        source.Reset(Enumerable.Range(0, random.Next(4)).Select(_ => MakeKey()).Distinct().ToDictionary(key => key, key => Make(key).Value));
                        break;
                    default:
                        source.AddRange(Enumerable.Range(0, 2).Select(_ => MakeKey()).Distinct().Where(key => !source.ContainsKey(key)).Select(Make).ToList());
                        break;
                }
                for (var i = 0; i < queries.Length; ++i)
                {
                    var (kind, isPlain, query) = queries[i];
                    var where = $"seed {seed}, step {step}, change {change}: {kind} of {string.Join(",", source.Select(pair => $"{pair.Key}{(pair.Value.IsIn ? "" : " out")}"))}, {(isPlain ? "all" : "those in")}";
                    Assert.AreEqual(Linq(isPlain ? source : source.Where(pair => pair.Value.IsIn), kind), Shown(query.Evaluation), where);
                    Assert.AreEqual(Shown(query.Evaluation), told[i], where);
                }
                Assert.AreEqual(0, reports.Count, string.Join(", ", reports));
            }
            foreach (var (_, _, query) in queries)
                query.Dispose();
        }
    }
}