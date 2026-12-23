namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// Elements of a value type holding a part the library made, which are equal but hold another instance of it, are told apart by a query over them, so that as one leaves, is replaced or is made again, the query goes on with the one its source holds rather than with one whose part is disposed of
/// </summary>
[TestClass]
public class MadePartsOfValueTypeElements
{
    public sealed class Item(string name) :
        PropertyChangeNotifier
    {
        int tick;

        public string Name =>
            name;

        /// <summary>
        /// Read only so that what is made is made again equal
        /// </summary>
        public int Tick
        {
            get => tick;
            set => SetBackedProperty(ref tick, in value);
        }

        public List<Part> Made { get; } = [];
    }

    /// <summary>
    /// A value made for an item, equal to every other, which counts how often it is compared or hashed once disposed of
    /// </summary>
    public sealed class Part :
        IDisposable,
        IEquatable<Part>
    {
        public Part(Item item, int tick)
        {
            _ = tick;
            Item = item;
            item.Made.Add(this);
        }

        public int Disposals { get; private set; }

        public Item Item { get; }

        public int Rank =>
            1;

        public int Touches { get; private set; }

        public void Dispose() =>
            ++Disposals;

        public bool Equals(Part? other)
        {
            Touch();
            other?.Touch();
            return other is not null;
        }

        public override bool Equals(object? obj) =>
            Equals(obj as Part);

        public override int GetHashCode()
        {
            Touch();
            return 1;
        }

        void Touch()
        {
            if (Disposals != 0)
                ++Touches;
        }
    }

    public readonly record struct Wrapped(Part Part, int Number);

    /// <summary>
    /// A structure which can be disposed of itself, making its part as it is made
    /// </summary>
    public readonly record struct Owning :
        IDisposable
    {
        public Owning(Item item, int tick) =>
            Part = new(item, tick);

        public Part Part { get; }

        public void Dispose() =>
            Part.Dispose();
    }

    static CollectionObserver Observer(string mode) =>
        new(new ExpressionObserver(new ExpressionObserverOptions { ObservesElementsDirectly = mode == "direct", UseObservationAcceleration = mode != "graph" }));

    static (IDisposable Query, Func<IEnumerable<T>> Shown) Query<T>(IObservableCollectionQuery<T> made, string kind, Expression<Func<T, int>> rank, Expression<Func<T, IComparable>> order)
    {
        switch (kind)
        {
            case "ordering":
                var ordering = made.ObserveOrderBy(order);
                return (ordering, () => ordering);
            case "dictionary":
                var dictionary = made.ObserveToDictionary(rank);
                return (dictionary, () => dictionary.Values);
            case "grouping":
                var grouping = made.ObserveGroupBy(rank);
                return (grouping, () => grouping.SelectMany(group => group));
            case "lookup":
                IObservableCollectionQuery<IObservableGrouping<int, T>> lookup = made.ObserveToLookup(rank);
                return (lookup, () => lookup.SelectMany(group => group));
            case "filter":
                var filterRank = rank.Parameters[0];
                var filter = made.ObserveWhere(Expression.Lambda<Func<T, bool>>(Expression.Equal(rank.Body, Expression.Constant(1)), filterRank));
                return (filter, () => filter);
            default:
                var projection = made.ObserveSelect(Expression.Lambda<Func<T, T>>(rank.Parameters[0], rank.Parameters[0]));
                return (projection, () => projection);
        }
    }

    static void Play<T>(string mode, string kind, string change, Expression<Func<Item, T>> selector, Expression<Func<T, int>> rank, Expression<Func<T, IComparable>> order, Func<T, Part> part)
    {
        var (a, b, c) = (new Item("a"), new Item("b"), new Item("c"));
        var items = new ObservableRangeCollection<Item>([a, b]);
        using (var source = Observer(mode).ObserveReadOnlyList(items))
        using (var made = source.ObserveSelect(selector))
        {
            var (query, shown) = Query(made, kind, rank, order);
            using (query)
            {
                void AssertInStep(string at)
                {
                    var parts = shown().Select(part).ToList();
                    Assert.AreEqual(string.Empty, string.Join(", ", parts.Where(each => each.Disposals != 0).Select(each => each.Item.Name)), $"a disposed part is shown {at}");
                    var held = made.Select(part).ToList();
                    if (kind == "dictionary")
                        Assert.AreSame(held.FirstOrDefault(), parts.FirstOrDefault(), $"the dictionary doesn't hold its source's first element {at}");
                    else
                        CollectionAssert.AreEquivalent(held, parts, $"the query doesn't hold the elements its source does {at}");
                    Assert.AreEqual(0, new[] { a, b, c }.Sum(item => item.Made.Sum(each => each.Touches)), $"a disposed part was compared or hashed {at}");
                }
                AssertInStep("as the query is built");
                switch (change)
                {
                    case "the first leaves":
                        items.Remove(a);
                        break;
                    case "the last leaves":
                        items.Remove(b);
                        break;
                    case "one is replaced":
                        items[0] = c;
                        break;
                    case "one is made again":
                        ++a.Tick;
                        ++b.Tick;
                        break;
                    case "they move":
                        items.Move(0, 1);
                        items.Remove(b);
                        break;
                    default:
                        items.Reset([c, b]);
                        break;
                }
                AssertInStep("once the change is made");
                items.Add(c);
                AssertInStep("once another arrives");
                items.RemoveAt(0);
                AssertInStep("once another leaves");
                items.Clear();
                AssertInStep("once all have left");
            }
        }
        Assert.AreEqual(string.Empty, string.Join(", ", new[] { a, b, c }.SelectMany(item => item.Made).Where(each => each.Disposals != 1).Select(each => $"{each.Item.Name} disposed of {each.Disposals} time(s)")), "a part made was not disposed of exactly once");
    }

    public static IEnumerable<object[]> Changes =>
        from mode in new[] { "graph", "apart", "direct" }
        from kind in new[] { "ordering", "dictionary", "grouping", "lookup", "filter", "projection" }
        from change in new[] { "the first leaves", "the last leaves", "one is replaced", "one is made again", "they move", "they are reset" }
        select new object[] { mode, kind, change };

    [TestMethod]
    [DynamicData(nameof(Changes))]
    public void AQueryGoesOnWithTheTuplesItsSourceHolds(string mode, string kind, string change) =>
        Play(mode, kind, change, item => ValueTuple.Create(new Part(item, item.Tick), 0), element => element.Item1.Rank, element => element.Item1.Rank, element => element.Item1);

    [TestMethod]
    [DynamicData(nameof(Changes))]
    public void AQueryGoesOnWithTheStructuresItsSourceHolds(string mode, string kind, string change) =>
        Play(mode, kind, change, item => new Wrapped(new Part(item, item.Tick), 0), element => element.Part.Rank, element => element.Part.Rank, element => element.Part);

    [TestMethod]
    [DynamicData(nameof(Changes))]
    public void AQueryGoesOnWithTheDisposableStructuresItsSourceHolds(string mode, string kind, string change) =>
        Play(mode, kind, change, item => new Owning(item, item.Tick), element => element.Part.Rank, element => element.Part.Rank, element => element.Part);

    /// <summary>
    /// A name equal to another made of the same text, of a type which could be derived from as one which can be disposed of
    /// </summary>
    public class Name(string text)
    {
        public override bool Equals(object? obj) =>
            obj is Name other && other.GetHashCode() == GetHashCode();

        public override int GetHashCode() =>
            text.Length;
    }

    /// <summary>
    /// A collection of the consumer's which names the element it removes by an equal one is followed still
    /// </summary>
    [TestMethod]
    [DataRow("grouping")]
    [DataRow("lookup")]
    public void AnElementNamedByAnEqualOneLeaves(string kind)
    {
        var naming = new NamingByAnEqualOne([(new("one"), 1), (new("two"), 2), (new("three"), 1)]);
        using var source = Observer("apart").ObserveReadOnlyList(naming);
        var (query, shown) = Query(source, kind, element => element.Item2, element => element.Item2);
        using (query)
        {
            naming.RemoveFirst(new("six"));
            Assert.AreEqual(2, shown().Count());
            Assert.IsTrue(shown().All(element => naming.Contains(element)));
            naming.RemoveFirst(new("ten"));
            Assert.AreEqual(1, shown().Count());
        }
    }

    /// <summary>
    /// An element is ranked by an equal one a consumer names it by, though what the two hold differs
    /// </summary>
    [TestMethod]
    [DataRow("graph")]
    [DataRow("apart")]
    [DataRow("direct")]
    public void AnElementNamedByAnEqualOneIsRanked(string mode)
    {
        var held = new ObservableRangeCollection<(Name, int)>([(new("one"), 1), (new("two"), 2), (new("three"), 3)]);
        using var source = Observer(mode).ObserveReadOnlyList(held);
        using var rank = source.ObserveRank((new Name("six"), 2), element => element.Item2, false);
        Assert.IsNull(rank.Evaluation.Fault);
        Assert.AreEqual((1, 1), rank.Evaluation.Result);
        held.Insert(0, (new("four"), 0));
        Assert.AreEqual((2, 1), rank.Evaluation.Result);
    }

    /// <summary>
    /// An object equal to another of the same number, which can't be disposed of, of a type which could be derived from as one which can
    /// </summary>
    public record Plain(int Number);

    static int keysRead;

    static int CountedKey(int key)
    {
        ++keysRead;
        return key;
    }

    /// <summary>
    /// Equal elements which hold different objects, none of which can be disposed of, are one element, whose key is read once however many times it occurs
    /// </summary>
    [TestMethod]
    [DoNotParallelize]
    [DynamicData(nameof(OrdinaryQueries))]
    public void EqualElementsHoldingNothingDisposableAreOneElement(string mode, string kind, string shape)
    {
        void PlayOver<T>(Func<int, T> element, Expression<Func<T, int>> rank, Expression<Func<T, IComparable>> order)
        {
            var elements = new ObservableRangeCollection<T>(Enumerable.Range(0, 20).Select(number => element(number % 2)));
            using var source = Observer(mode).ObserveReadOnlyList(elements);
            keysRead = 0;
            var (query, shown) = Query(source, kind, rank, order);
            using (query)
            {
                Assert.AreEqual(2, keysRead, "a key was read for each occurrence");
                elements[0] = element(1);
                elements.RemoveAt(2);
                Assert.AreEqual(2, keysRead, "a key was read again");
                CollectionAssert.AreEquivalent(elements, shown().ToList());
            }
        }
        switch (shape)
        {
            case "tuple":
                PlayOver(number => (new Plain(number), number), element => CountedKey(element.Item2), element => CountedKey(element.Item2));
                break;
            case "tuple in a tuple":
                PlayOver(number => ((object)Tuple.Create(new Plain(number)), number), element => CountedKey(element.Item2), element => CountedKey(element.Item2));
                break;
            default:
                PlayOver(number => new KeyValuePair<int, Plain>(number, new(number)), element => CountedKey(element.Key), element => CountedKey(element.Key));
                break;
        }
    }

    public static IEnumerable<object[]> OrdinaryQueries =>
        from mode in new[] { "graph", "apart", "direct" }
        from kind in new[] { "ordering", "grouping", "lookup" }
        from shape in new[] { "tuple", "tuple in a tuple", "structure" }
        select new object[] { mode, kind, shape };

    /// <summary>
    /// Equal elements which hold different objects the consumer made, each of which can be disposed of, inside a tuple which is an object, are told apart
    /// </summary>
    [TestMethod]
    [DataRow("graph")]
    [DataRow("apart")]
    [DataRow("direct")]
    public void ElementsHoldingWhatAnInnerTupleHoldsAreToldApart(string mode)
    {
        var item = new Item("a");
        var elements = new ObservableRangeCollection<(object, int)>([(Tuple.Create(new Part(item, 0)), 1), (Tuple.Create(new Part(item, 1)), 1)]);
        using var source = Observer(mode).ObserveReadOnlyList(elements);
        using var ordering = source.ObserveOrderBy(element => element.Item2);
        using var grouping = source.ObserveGroupBy(element => element.Item2);
        elements.RemoveAt(0);
        Assert.AreSame(elements[0].Item1, ordering.Single().Item1);
        Assert.AreSame(elements[0].Item1, grouping.Single().Single().Item1);
    }

    sealed class NamingByAnEqualOne(IEnumerable<(Name, int)> elements) :
        IReadOnlyList<(Name, int)>,
        INotifyCollectionChanged
    {
        readonly List<(Name, int)> held = [.. elements];

        public (Name, int) this[int index] =>
            held[index];

        public int Count =>
            held.Count;

        public event NotifyCollectionChangedEventHandler? CollectionChanged;

        public IEnumerator<(Name, int)> GetEnumerator() =>
            held.GetEnumerator();

        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() =>
            GetEnumerator();

        public void RemoveFirst(Name name)
        {
            var number = held[0].Item2;
            held.RemoveAt(0);
            CollectionChanged?.Invoke(this, new(NotifyCollectionChangedAction.Remove, (name, number), 0));
        }
    }
}
