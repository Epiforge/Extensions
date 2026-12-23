namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// A handler of a distinct query changes the source while the query takes a range of the source's one element at a time: the query and every copy kept of what it announces end with what the source holds
/// </summary>
[TestClass]
public class ADistinctQuerysHandlerChangesTheSource
{
    class Item(string name) :
        IEquatable<Item>
    {
        public string Name { get; } = name;

        public bool Equals(Item? other) =>
            other?.Name == Name;

        public override bool Equals(object? obj) =>
            Equals(obj as Item);

        public override int GetHashCode() =>
            Name.GetHashCode();

        public override string ToString() =>
            Name;
    }

    sealed class DisposableItem(string name) :
        Item(name),
        IDisposable
    {
        public void Dispose()
        {
        }
    }

    /// <summary>
    /// Keeps a list of what a query announces, and says what that was
    /// </summary>
    sealed class Listener
    {
        internal Listener(IObservableCollectionQuery<Item> query)
        {
            this.query = query;
            Copy = [.. query];
            query.CollectionChanged += Hear;
        }

        readonly IObservableCollectionQuery<Item> query;

        internal readonly List<Item> Copy;
        internal readonly List<string> Heard = [];

        void Hear(object? sender, NotifyCollectionChangedEventArgs e)
        {
            Heard.Add(e.Action switch
            {
                NotifyCollectionChangedAction.Add => $"+{Said(e.NewItems!.Cast<Item>())}@{e.NewStartingIndex}",
                NotifyCollectionChangedAction.Remove => $"-{Said(e.OldItems!.Cast<Item>())}@{e.OldStartingIndex}",
                NotifyCollectionChangedAction.Replace => $"{Said(e.OldItems!.Cast<Item>())}>{Said(e.NewItems!.Cast<Item>())}@{e.NewStartingIndex}",
                _ => "reset"
            });
            if (e.Action is NotifyCollectionChangedAction.Reset)
            {
                Copy.Clear();
                Copy.AddRange(query);
                return;
            }
            if (e.OldItems is { } oldItems)
                Copy.RemoveRange(e.Action is NotifyCollectionChangedAction.Replace ? e.NewStartingIndex : e.OldStartingIndex, oldItems.Count);
            if (e.NewItems is { } newItems)
                Copy.InsertRange(e.NewStartingIndex, newItems.Cast<Item>());
        }
    }

    static readonly string[] changes = ["reset", "add", "add a range", "remove", "remove an element to come", "replace", "move", "clear", "reset and add", "add and remove and add"];
    static readonly string[] ranges = ["add", "remove", "replace"];

    static IEnumerable<object[]> Plays =>
        from range in ranges
        from change in changes
        from isOverAFilter in new[] { false, true }
        from isBefore in new[] { false, true }
        from isDirect in new[] { false, true }
        from isDisposable in new[] { false, true }
        select new object[] { range, change, isOverAFilter, isBefore, isDirect, isDisposable };

    static Item MakeOne(string name, bool isDisposable) =>
        isDisposable ? new DisposableItem(name) : new Item(name);

    static Item[] Make(string names, bool isDisposable) =>
        [.. names.Select(name => MakeOne(name.ToString(), isDisposable))];

    static string Said(IEnumerable<Item> items) =>
        string.Concat(items);

    static IObservableCollectionQuery<Item> Over(ObservableRangeCollection<Item> list, bool isOverAFilter, bool isDirect)
    {
        var source = ElementObservation.Observer(isDirect).ObserveReadOnlyList(list);
        return isOverAFilter ? source.ObserveWhere(item => item.Name != "z") : source;
    }

    static void ChangeRange(ObservableRangeCollection<Item> list, string range, bool isDisposable)
    {
        switch (range)
        {
            case "add":
                list.InsertRange(1, Make("xbyxz", isDisposable));
                break;
            case "remove":
                list.RemoveRange(1, 4);
                break;
            case "replace":
                list.ReplaceRange(1, 4, Make("xzay", isDisposable));
                break;
        }
    }

    static void Change(ObservableRangeCollection<Item> list, string change, bool isDisposable)
    {
        switch (change)
        {
            case "reset":
                list.Reset(Make("acxxq", isDisposable));
                break;
            case "add":
                list.Add(MakeOne("y", isDisposable));
                break;
            case "add a range":
                list.InsertRange(0, Make("yqb", isDisposable));
                break;
            case "remove":
                list.RemoveAt(0);
                break;
            case "remove an element to come":
                if ((list.FirstOrDefault(item => item.Name == "y") ?? list.LastOrDefault(item => item.Name == "c")) is { } toCome)
                    list.Remove(toCome);
                break;
            case "replace":
                list[list.Count - 1] = MakeOne("p", isDisposable);
                break;
            case "move":
                list.Move(0, list.Count - 1);
                break;
            case "clear":
                list.Clear();
                break;
            case "reset and add":
                Change(list, "reset", isDisposable);
                Change(list, "add a range", isDisposable);
                break;
            case "add and remove and add":
                Change(list, "add a range", isDisposable);
                Change(list, "remove", isDisposable);
                Change(list, "add", isDisposable);
                break;
        }
    }

    static void AssertRight(ObservableRangeCollection<Item> list, bool isOverAFilter, IObservableCollectionQuery<Item> distinct, string play, params Listener[] listeners)
    {
        var held = list.Where(item => !isOverAFilter || item.Name != "z").ToList();
        Assert.AreEqual(Said(held.Distinct().OrderBy(item => item.Name)), Said(distinct.OrderBy(item => item.Name)), $"{play}: what the query holds");
        Assert.AreEqual(distinct.Count, distinct.Count(), $"{play}: the count");
        foreach (var item in distinct.OfType<DisposableItem>())
            Assert.IsTrue(held.Any(other => ReferenceEquals(other, item)), $"{play}: {item} is an instance the source does not hold");
        foreach (var listener in listeners)
        {
            Assert.AreEqual(Said(distinct), Said(listener.Copy), $"{play}: a copy kept from {string.Join(" ", listener.Heard)}");
            Assert.IsTrue(listener.Copy.SequenceEqual(distinct, ReferenceEqualityComparer.Instance), $"{play}: a copy holds another instance");
        }
        Assert.IsNull(distinct.OperationFault, play);
    }

    /// <summary>
    /// The handler makes a change on hearing of each of the range's elements in turn, or several on hearing of the first, while others are left to take
    /// </summary>
    [TestMethod]
    [DynamicData(nameof(Plays))]
    public void ItEndsWithWhatTheSourceHolds(string range, string change, bool isOverAFilter, bool isBefore, bool isObservingDirectly, bool isDisposable)
    {
        for (var at = 1; at <= (change.Contains(" and ") ? 1 : 6); ++at)
        {
            var list = new ObservableRangeCollection<Item>(Make("abcadbz", isDisposable));
            using var source = Over(list, isOverAFilter, isObservingDirectly);
            using var distinct = source.ObserveDistinct();
            var heard = 0;
            void handle(object? sender, NotifyCollectionChangedEventArgs e)
            {
                if (++heard == at)
                    Change(list, change, isDisposable);
            }
            if (isBefore)
                distinct.CollectionChanged += handle;
            var listener = new Listener(distinct);
            if (!isBefore)
                distinct.CollectionChanged += handle;
            ChangeRange(list, range, isDisposable);
            AssertRight(list, isOverAFilter, distinct, $"at {at}", listener);
            distinct.CollectionChanged -= handle;
            list.Add(MakeOne("m", isDisposable));
            list.RemoveAt(0);
            AssertRight(list, isOverAFilter, distinct, $"at {at}, changed again", listener);
        }
    }

    /// <summary>
    /// Ranges and changes at random, the handler making one change during most of them, though none on hearing of a reset or that everything left at once, each of which is one announcement and no range taken an element at a time
    /// </summary>
    [TestMethod]
    [DataRow(false, false, false)]
    [DataRow(false, false, true)]
    [DataRow(false, true, false)]
    [DataRow(false, true, true)]
    [DataRow(true, false, false)]
    [DataRow(true, false, true)]
    [DataRow(true, true, false)]
    [DataRow(true, true, true)]
    public void ItEndsWithWhatTheSourceHoldsAtRandom(bool isOverAFilter, bool isObservingDirectly, bool isDisposable)
    {
        for (var seed = 0; seed < 400; ++seed)
        {
            var random = new Random(seed);
            Item[] named(int count) =>
                Make(string.Concat(Enumerable.Range(0, count).Select(_ => "abcdefz"[random.Next(7)])), isDisposable);
            Item[] some(int most) =>
                named(random.Next(most + 1));
            var list = new ObservableRangeCollection<Item>(some(8));
            using var source = Over(list, isOverAFilter, isObservingDirectly);
            using var distinct = source.ObserveDistinct();
            void change()
            {
                var index = random.Next(list.Count + 1);
                var count = random.Next(list.Count - index + 1);
                switch (random.Next(7))
                {
                    case 0:
                        list.Reset(some(6));
                        break;
                    case 1:
                        if (count > 0)
                            list.RemoveRange(index, count);
                        break;
                    case 2:
                        if (count > 0)
                            list.ReplaceRange(index, count, named(count));
                        break;
                    case 3:
                        if (count > 0)
                            list.Move(index, random.Next(list.Count));
                        break;
                    case 4:
                        if (count > 0)
                            list[index] = MakeOne("abcdefz"[random.Next(7)].ToString(), isDisposable);
                        break;
                    default:
                        if (some(5) is { Length: > 0 } added)
                            list.InsertRange(index, added);
                        break;
                }
            }
            var left = 0;
            var listener = seed % 2 == 0 ? null : new Listener(distinct);
            distinct.CollectionChanged += (_, e) =>
            {
                if (left > 0 && e.Action is not NotifyCollectionChangedAction.Reset && random.Next(3) == 0 && list.Any(item => !isOverAFilter || item.Name != "z"))
                {
                    --left;
                    change();
                }
            };
            listener ??= new Listener(distinct);
            for (var made = 0; made < 12; ++made)
            {
                left = 1;
                change();
                AssertRight(list, isOverAFilter, distinct, $"seed {seed}, change {made}", listener);
            }
        }
    }

    /// <summary>
    /// A range is announced element by element where no handler changes the source, or where one does only as it hears of the range's last element
    /// </summary>
    [TestMethod]
    [DataRow("add", 0, "+x@4 +y@5")]
    [DataRow("remove", 0, "a>a@0 -c@1 -a@0")]
    [DataRow("replace", 0, "b>b@1 -c@2 +x@3 +y@4")]
    [DataRow("one", 0, "+y@4")]
    [DataRow("one", 1, "+y@4 +k@5")]
    [DataRow("one of one", 2, "-a@0 +y@3 +k@4")]
    public void ARangeIsAnnouncedAsEver(string range, int at, string expected)
    {
        var list = new ObservableRangeCollection<Item>(Make(range == "remove" ? "acabd" : range == "one of one" ? "abcd" : "abcadb", false));
        using var source = Over(list, false, false);
        using var distinct = source.ObserveDistinct();
        var heard = 0;
        distinct.CollectionChanged += (_, _) =>
        {
            if (++heard == at)
                list.Add(new Item("k"));
        };
        var listener = new Listener(distinct);
        switch (range)
        {
            case "add":
                list.InsertRange(1, Make("xbyx", false));
                break;
            case "remove":
                list.RemoveRange(0, 3);
                break;
            case "replace":
                list.ReplaceRange(1, 3, Make("xay", false).Prepend(new Item("b")));
                break;
            case "one":
                list.Add(new Item("y"));
                break;
            case "one of one":
                list[0] = new Item("y");
                break;
        }
        Assert.AreEqual(expected, string.Join(" ", listener.Heard));
        AssertRight(list, false, distinct, range, listener);
    }

    /// <summary>
    /// An element whose equality throws, met partway through a range, leaves the query as it left it before, and the changes after it are taken as ever
    /// </summary>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AnEqualityWhichThrowsPartwayLeavesTheNextChangeAsItIs(bool isHandlerThere)
    {
        var list = new ObservableRangeCollection<Item>(Make("ab", false));
        var observer = ElementObservation.Observer(false);
        observer.UnhandledException += (_, e) => e.Handled = true;
        using var source = observer.ObserveReadOnlyList(list);
        using var distinct = source.ObserveDistinct(new ThrowingComparer());
        if (isHandlerThere)
            distinct.CollectionChanged += (_, _) => { };
        var listener = new Listener(distinct);
        try
        {
            list.AddRange(Make("c!d", false));
        }
        catch (InvalidOperationException)
        {
        }
        list.Add(new Item("e"));
        Assert.AreEqual("+c@2", listener.Heard[0]);
        Assert.IsTrue(listener.Heard[^1].StartsWith("+e@", StringComparison.Ordinal), string.Join(" ", listener.Heard));
        Assert.IsFalse(listener.Heard.Contains("reset"), string.Join(" ", listener.Heard));
        Assert.AreEqual(Said(distinct), Said(listener.Copy));
    }

    sealed class ThrowingComparer :
        IEqualityComparer<Item>
    {
        public bool Equals(Item? x, Item? y) =>
            x?.Name == y?.Name;

        public int GetHashCode(Item obj) =>
            obj.Name == "!" ? throw new InvalidOperationException("this element cannot be compared") : obj.Name.GetHashCode();
    }
}
