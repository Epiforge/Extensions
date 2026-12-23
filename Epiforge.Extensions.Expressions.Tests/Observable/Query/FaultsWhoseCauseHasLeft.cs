namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// An element faulted because it could not be compared with another is faulted no longer once that other has left, been replaced, moved or changed, so that a query faults where LINQ throws over the same elements and nowhere else
/// </summary>
[TestClass]
public class FaultsWhoseCauseHasLeft
{
    public interface IItem
    {
        int Family { get; }

        int Rank { get; }
    }

    /// <summary>
    /// An element which can be compared only with those of its own family
    /// </summary>
    public class Item(int family, int rank) :
        IItem,
        IComparable
    {
        public int Family { get; } = family;

        public int Rank { get; } = rank;

        public int CompareTo(object? obj) =>
            Rank.CompareTo(OfFamily(Family, obj).Rank);

        public override bool Equals(object? obj) =>
            obj is IItem other && other.Family == Family && other.Rank == Rank;

        public override int GetHashCode() =>
            HashCode.Combine(Family, Rank);

        public override string ToString() =>
            $"{Family}:{Rank}";
    }

    /// <summary>
    /// An element whose equal instances a query keeps apart
    /// </summary>
    public sealed class DisposableItem(int family, int rank) :
        Item(family, rank),
        IDisposable
    {
        public void Dispose()
        {
        }
    }

    public readonly struct ItemStructure(int family, int rank) :
        IItem,
        IComparable
    {
        public int Family { get; } = family;

        public int Rank { get; } = rank;

        public int CompareTo(object? obj) =>
            Rank.CompareTo(OfFamily(Family, obj).Rank);

        public override bool Equals(object? obj) =>
            obj is IItem other && other.Family == Family && other.Rank == Rank;

        public override int GetHashCode() =>
            HashCode.Combine(Family, Rank);

        public override string ToString() =>
            $"{Family}:{Rank}";
    }

    /// <summary>
    /// An element which may refuse to be asked about another while the other does not, so that whether two can be compared depends on which comes first
    /// </summary>
    public sealed class OneSided(bool refuses, int rank) :
        IComparable
    {
        public int Rank { get; } = rank;

        public int CompareTo(object? obj) =>
            Rank.CompareTo(Asked(obj).Rank);

        OneSided Asked(object? obj) =>
            refuses ? throw new InvalidOperationException("this element refuses to be compared") : (OneSided)obj!;

        public override string ToString() =>
            $"{Rank}";
    }

    /// <summary>
    /// Compares elements as they compare themselves, and so throws between those which cannot be compared, all having one hash code so that it is asked
    /// </summary>
    sealed class Equality<T> :
        IEqualityComparer<T>
    {
        public bool Equals(T? x, T? y) =>
            ((IComparable)x!).CompareTo(y) == 0;

        public int GetHashCode([DisallowNull] T obj) =>
            0;
    }

    public sealed class Holder<T>(T key) :
        INotifyPropertyChanged
    {
        T key = key;

        public T Key
        {
            get => key;
            set
            {
                key = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Key)));
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged;
    }

    static IItem OfFamily(int family, object? obj) =>
        obj is IItem item && item.Family == family ? item : throw new InvalidOperationException("elements of two families cannot be compared");

    static CollectionObserver Observer(bool observesElementsDirectly)
    {
        var observer = new CollectionObserver(new ExpressionObserver(new ExpressionObserverOptions { ObservesElementsDirectly = observesElementsDirectly }));
        observer.UnhandledException += (_, e) =>
        {
            Assert.AreEqual(ObserverFaultKind.ConsumerComparison, e.Kind, $"{e.Exception}");
            e.Handled = true;
        };
        return observer;
    }

    static string Shown(Exception? fault, Func<string> value) =>
        fault switch
        {
            null => value(),
            InvalidOperationException => "nothing",
            _ => "a fault"
        };

    static (IDisposable Query, Func<string> Shown) Observe<T>(IObservableCollectionQuery<Holder<T>> source, string kind)
        where T : notnull
    {
        if (kind == "distinct")
        {
            var keys = source.ObserveSelect(holder => holder.Key);
            var distinct = keys.ObserveDistinct(new Equality<T>());
            distinct.Disposed += (_, _) => keys.Dispose();
            return (distinct, () => Shown(distinct.OperationFault, () => string.Join(",", distinct.Select(key => $"{key}").OrderBy(key => key, StringComparer.Ordinal))));
        }
        if (kind is "max by" or "min by")
        {
            var by = kind == "max by" ? source.ObserveMaxBy(holder => holder.Key) : source.ObserveMinBy(holder => holder.Key);
            return (by, () => Shown(by.Evaluation.Fault, () => $"{by.Evaluation.Result!.Key}"));
        }
        var extreme = kind == "max" ? source.ObserveMax(holder => holder.Key) : source.ObserveMin(holder => holder.Key);
        return (extreme, () => Shown(extreme.Evaluation.Fault, () => $"{extreme.Evaluation.Result}"));
    }

    static string Linq<T>(IReadOnlyCollection<T> keys, string kind)
    {
        if (keys.Count == 0)
            return kind == "distinct" ? "" : "nothing";
        try
        {
            return kind switch
            {
                "distinct" => string.Join(",", keys.Distinct(new Equality<T>()).Select(key => $"{key}").OrderBy(key => key, StringComparer.Ordinal)),
                "max" or "max by" => $"{keys.Max()}",
                _ => $"{keys.Min()}"
            };
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
        {
            return "a fault";
        }
    }

    static IEnumerable<object[]> KindsAndChanges =>
        from kind in new[] { "distinct", "max", "min", "max by", "min by" }
        from change in new[] { "removal", "removal of a range", "replacement", "reset", "an element's own change" }
        from observesElementsDirectly in new[] { false, true }
        select new object[] { kind, change, observesElementsDirectly };

    [TestMethod]
    [DynamicData(nameof(KindsAndChanges))]
    public void AFaultEndsWithWhatItsElementCouldNotBeComparedWith(string kind, string change, bool observesElementsDirectly)
    {
        var source = new ObservableRangeCollection<Holder<Item>>([new(new(1, 5)), new(new(2, 1)), new(new(2, 2))]);
        using var sourceQuery = Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        var (query, shown) = Observe(sourceQuery, kind);
        using (query)
        {
            Assert.AreEqual("a fault", shown());
            switch (change)
            {
                case "removal":
                    source.RemoveAt(0);
                    break;
                case "removal of a range":
                    source.RemoveRange(0, 2);
                    break;
                case "replacement":
                    source[0] = new(new(2, 3));
                    break;
                case "reset":
                    source.Reset([source[1], source[2]]);
                    break;
                default:
                    source[0].Key = new(2, 3);
                    break;
            }
            var expected = Linq(source.Select(holder => holder.Key).ToList(), kind);
            Assert.AreNotEqual("a fault", expected);
            Assert.AreEqual(expected, shown());
            source.Add(new(new(1, 9)));
            Assert.AreEqual("a fault", shown());
            source.RemoveAt(source.Count - 1);
            Assert.AreEqual(expected, shown());
        }
    }

    [TestMethod]
    [DataRow("distinct", false)]
    [DataRow("distinct", true)]
    [DataRow("max", false)]
    [DataRow("max", true)]
    [DataRow("min", false)]
    [DataRow("min", true)]
    [DataRow("max by", false)]
    [DataRow("max by", true)]
    [DataRow("min by", false)]
    [DataRow("min by", true)]
    public void AFaultEndsAsAMoveHasItsElementComparedTheOtherWay(string kind, bool observesElementsDirectly)
    {
        Holder<OneSided>[] elements = [new(new(false, 1)), new(new(true, 2))];
        if (Linq(elements.Select(holder => holder.Key).ToList(), kind) != "a fault")
            Array.Reverse(elements);
        var source = new ObservableRangeCollection<Holder<OneSided>>(elements);
        using var sourceQuery = Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        var (query, shown) = Observe(sourceQuery, kind);
        using (query)
        {
            Assert.AreEqual("a fault", shown());
            source.Move(0, 1);
            var expected = Linq(source.Select(holder => holder.Key).ToList(), kind);
            Assert.AreNotEqual("a fault", expected);
            Assert.AreEqual(expected, shown());
        }
    }

    [TestMethod]
    [DataRow("removal")]
    [DataRow("replacement")]
    [DataRow("reset")]
    [DataRow("an element's own change")]
    public void AFaultOfADictionarysExtremeEndsWithItsCause(string change)
    {
        var holders = new Holder<object>[] { new("a"), new(1), new(2) };
        var source = new ObservableDictionary<int, Holder<object>>(holders.Select((holder, index) => (holder, index)).ToDictionary(pair => pair.index, pair => pair.holder));
        using var sourceQuery = Observer(false).ObserveReadOnlyDictionary(source);
        using var values = sourceQuery.ObserveSelect((key, _) => key, (_, holder) => holder.Key);
        using var max = values.ObserveMax();
        using var min = values.ObserveMin();
        using var maxOfASelector = sourceQuery.ObserveMax((_, holder) => holder.Key);
        using var minOfASelector = sourceQuery.ObserveMin((_, holder) => holder.Key);
        IObservableScalarQuery<object>[] queries = [max, min, maxOfASelector, minOfASelector];
        Assert.IsTrue(queries.All(query => query.Evaluation.Fault is not null));
        switch (change)
        {
            case "removal":
                source.Remove(0);
                break;
            case "replacement":
                source[0] = new(3);
                break;
            case "reset":
                source.Reset(new Dictionary<int, Holder<object>> { [1] = holders[1], [2] = holders[2] });
                break;
            default:
                holders[0].Key = 3;
                break;
        }
        var keys = source.Values.Select(holder => holder.Key).ToList();
        foreach (var query in queries)
        {
            Assert.IsNull(query.Evaluation.Fault);
            Assert.AreEqual(query == max || query == maxOfASelector ? keys.Max() : keys.Min(), query.Evaluation.Result);
        }
    }

    [TestMethod]
    public void AFaultOfAnExtremeOfObjectsEndsWithItsCause()
    {
        var source = new ObservableRangeCollection<object>(["a", 1, 2]);
        using var sourceQuery = Observer(false).ObserveReadOnlyList(source);
        using var max = sourceQuery.ObserveMax();
        using var min = sourceQuery.ObserveMin();
        Assert.IsNotNull(max.Evaluation.Fault);
        Assert.IsNotNull(min.Evaluation.Fault);
        source.RemoveAt(0);
        Assert.IsNull(max.Evaluation.Fault);
        Assert.AreEqual(source.Max(), max.Evaluation.Result);
        Assert.IsNull(min.Evaluation.Fault);
        Assert.AreEqual(source.Min(), min.Evaluation.Result);
    }

    [TestMethod]
    [DataRow("class", false)]
    [DataRow("class", true)]
    [DataRow("disposable", false)]
    [DataRow("disposable", true)]
    [DataRow("structure", false)]
    [DataRow("structure", true)]
    public void QueriesFaultWhereLinqThrowsAndNowhereElse(string kind, bool observesElementsDirectly)
    {
        for (var seed = 0; seed < 60; ++seed)
            switch (kind)
            {
                case "class":
                    Play(seed, observesElementsDirectly, static (family, rank) => new Item(family, rank));
                    break;
                case "disposable":
                    Play(seed, observesElementsDirectly, static (family, rank) => new DisposableItem(family, rank));
                    break;
                default:
                    Play(seed, observesElementsDirectly, static (family, rank) => new ItemStructure(family, rank));
                    break;
            }
    }

    static void Play<T>(int seed, bool observesElementsDirectly, Func<int, int, T> make)
        where T : IItem
    {
        var random = new Random(seed);
        T MakeKey() =>
            make(random.Next(5) == 0 ? 2 : 1, random.Next(4));
        Holder<T> Make() =>
            new(MakeKey());
        var source = new ObservableRangeCollection<Holder<T>>([Make(), Make()]);
        using var sourceQuery = Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        var queries = new[] { "distinct", "max", "min", "max by", "min by" }.Select(query => (Name: query, Observed: Observe(sourceQuery, query))).ToArray();
        for (var step = 0; step < 50; ++step)
        {
            var change = random.Next(8);
            switch (change)
            {
                case 0 or 1:
                    source.Insert(random.Next(source.Count + 1), Make());
                    break;
                case 2 or 3 when source.Count > 0:
                    source.RemoveAt(random.Next(source.Count));
                    break;
                case 4 when source.Count > 1:
                    source.RemoveRange(random.Next(source.Count - 1), 2);
                    break;
                case 5 when source.Count > 0:
                    source[random.Next(source.Count)] = Make();
                    break;
                case 6 when source.Count > 0:
                    source.Move(random.Next(source.Count), random.Next(source.Count));
                    break;
                case 7 when source.Count > 0:
                    source[random.Next(source.Count)].Key = MakeKey();
                    break;
                default:
                    source.AddRange([Make(), Make()]);
                    break;
            }
            var keys = source.Select(holder => holder.Key).ToList();
            foreach (var (name, (_, shown)) in queries)
                Assert.AreEqual(Linq(keys, name), shown(), $"seed {seed}, step {step}, change {change}: {name} of {string.Join(",", keys)}");
        }
        foreach (var (_, (query, _)) in queries)
            query.Dispose();
    }
}