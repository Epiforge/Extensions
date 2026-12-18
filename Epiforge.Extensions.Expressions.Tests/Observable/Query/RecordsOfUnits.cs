namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// A query given a lambda which makes a value for each element, which another occurrence of the element would make again, observes its elements itself, and no element is given what was made for another, and every value made is disposed of exactly once
/// </summary>
[TestClass]
[DoNotParallelize]
public class RecordsOfUnits
{
    /// <summary>
    /// An element counting what the lambda made for it and disposed of, whose rank, while armed, announces itself as it is read or runs an action
    /// </summary>
    public sealed class Item(string label, int rank) :
        INotifyPropertyChanged
    {
        int disposed;
        int made;
        int rank = rank;

        public Action? OnNextRankRead { get; set; }

        public bool AnnouncesOnNextRead { get; set; }

        public int Disposed =>
            Volatile.Read(ref disposed);

        public string Label { get; } = label;

        public int Made =>
            Volatile.Read(ref made);

        public int Rank
        {
            get
            {
                if (OnNextRankRead is { } action)
                {
                    OnNextRankRead = null;
                    action();
                }
                if (AnnouncesOnNextRead)
                {
                    AnnouncesOnNextRead = false;
                    PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Rank)));
                }
                return rank;
            }
            set
            {
                rank = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Rank)));
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged;

        internal void Disposing() =>
            Interlocked.Increment(ref disposed);

        internal void Making() =>
            Interlocked.Increment(ref made);

        public override string ToString() =>
            Label;
    }

    /// <summary>
    /// What the lambda makes for an element, held for the unit and disposed of with it
    /// </summary>
    public sealed class Tag :
        IDisposable
    {
        public Tag(Item item)
        {
            Item = item;
            item.Making();
        }

        public Item Item { get; }

        public string Label =>
            Item.Label;

        public void Dispose() =>
            Item.Disposing();
    }

    static CollectionObserver Observer()
    {
        var options = new ExpressionObserverOptions { ObservesElementsDirectly = true };
        options.AddConstructedTypeDisposal(typeof(Tag), typeof(Item));
        return new(ExpressionObserverHelpers.Create(options));
    }

    static void AssertObservesItself(string kind, object query)
    {
        if (kind == "order by")
            OrderingObservedDirectly.AssertObserves(query, true);
        else
            ElementObservation.AssertObserves(query, true);
    }

    static void AssertEachMadeValueDisposedOnce(IEnumerable<Item> items, string when)
    {
        foreach (var item in items)
            Assert.AreEqual(item.Made, item.Disposed, $"{item.Label}: {item.Made} made, {item.Disposed} disposed of {when}");
    }

    /// <summary>
    /// Two elements of a lambda which makes a value for each are each given their own, however their evaluations interleave
    /// </summary>
    [TestMethod]
    [DataRow("where")]
    [DataRow("select")]
    [DataRow("order by")]
    public void NoUnitIsGivenWhatTheLambdaMadeForAnother(string kind)
    {
        var items = new ObservableRangeCollection<Item>([new Item("a", 1), new Item("b", 2), new Item("c", 3)]);
        using var source = Observer().ObserveReadOnlyList(items);
        IDisposable query;
        Func<string> held;
        Func<string> expected;
        switch (kind)
        {
            case "where":
                var filtered = source.ObserveWhere(item => new Tag(item).Label == item.Label && item.Rank > 2);
                (query, held, expected) = (filtered, () => string.Join(",", filtered.Select(item => item.Label)), () => string.Join(",", items.Where(item => item.Rank > 2).Select(item => item.Label)));
                break;
            case "select":
                var projected = source.ObserveSelect(item => new Tag(item).Label + ":" + item.Rank);
                (query, held, expected) = (projected, () => string.Join(",", projected), () => string.Join(",", items.Select(item => $"{item.Label}:{item.Rank}")));
                break;
            default:
                var ordered = source.ObserveOrderBy(item => new Tag(item).Label + ":" + item.Rank);
                (query, held, expected) = (ordered, () => string.Join(",", ordered.Select(item => item.Label)), () => string.Join(",", items.OrderBy(item => $"{item.Label}:{item.Rank}", StringComparer.Ordinal).Select(item => item.Label)));
                break;
        }
        using (query)
        {
            AssertObservesItself(kind, query);
            Assert.AreEqual(expected(), held(), "the query does not hold what its elements' own values give as it is built");
            foreach (var (label, rank) in new[] { ("b", 5), ("a", 4), ("c", 1), ("b", 0), ("a", 3) })
            {
                items.First(item => item.Label == label).Rank = rank;
                Assert.AreEqual(expected(), held(), $"the query does not hold what its elements' own values give once {label}'s rank is {rank}");
            }
            foreach (var item in items)
                Assert.AreEqual(1, item.Made, $"{item.Label} had {item.Made} values made for it");
        }
        AssertEachMadeValueDisposedOnce(items, "once the query was let go of");
    }

    /// <summary>
    /// Every value the lambda makes for an element is disposed of exactly once: when its element leaves, at a reset, at the query's disposal, and where a getter disposes of the query during an arrival
    /// </summary>
    [TestMethod]
    public void EveryValueMadeForAUnitIsDisposedOfExactlyOnce()
    {
        var a = new Item("a", 1);
        var b = new Item("b", 2);
        var c = new Item("c", 3);
        var items = new ObservableRangeCollection<Item>([a, b, c]);
        var all = new List<Item> { a, b, c };
        using (var source = Observer().ObserveReadOnlyList(items))
        using (var query = source.ObserveSelect(item => new Tag(item).Label + ":" + item.Rank))
        {
            ElementObservation.AssertObserves(query, true);
            items.Remove(b);
            Assert.AreEqual(1, b.Disposed, "the value made for an element which left was not disposed of once");
            var d = new Item("d", 4);
            all.Add(d);
            items.ReplaceAll([a, d]);
            Assert.AreEqual(1, c.Disposed, "the value made for an element a reset took away was not disposed of once");
            Assert.IsTrue(a.Disposed <= a.Made && d.Disposed <= d.Made, "a value was disposed of more often than it was made");
        }
        AssertEachMadeValueDisposedOnce(all, "once the query was let go of");
        var e = new Item("e", 5);
        var f = new Item("f", 6);
        var arriving = new ObservableRangeCollection<Item>([e]);
        var source2 = Observer().ObserveReadOnlyList(arriving);
        var query2 = source2.ObserveSelect(item => new Tag(item).Label + ":" + item.Rank);
        ElementObservation.AssertObserves(query2, true);
        f.OnNextRankRead = query2.Dispose;
        arriving.Add(f);
        source2.Dispose();
        AssertEachMadeValueDisposedOnce([e, f], "once a getter let go of the query during an arrival");
    }

    /// <summary>
    /// A value the lambda makes only once an evaluation enters its operand is made then, and disposed of when its element leaves
    /// </summary>
    [TestMethod]
    public void AValueMadeOnceAnEvaluationEntersItsOperandIsDisposedOfWhenItsElementLeaves()
    {
        var a = new Item("a", 1);
        var b = new Item("b", 1);
        var items = new ObservableRangeCollection<Item>([a, b]);
        using (var source = Observer().ObserveReadOnlyList(items))
        using (var query = source.ObserveSelect(item => item.Rank > 2 ? new Tag(item).Label : "low"))
        {
            ElementObservation.AssertObserves(query, true);
            Assert.AreEqual(0, b.Made, "the lambda made a value before an evaluation reached its operand, so this row does not try what it is for");
            b.Rank = 3;
            Assert.AreEqual(1, b.Made, "the evaluation which entered the operand did not make the value, so this row does not try what it is for");
            items.Remove(b);
            Assert.AreEqual(1, b.Disposed, "the value made once an evaluation entered its operand was not disposed of when its element left");
        }
        AssertEachMadeValueDisposedOnce([a, b], "once the query was let go of");
    }

    /// <summary>
    /// An element evaluated twice in one change finds in the second evaluation what the first made, and the lambda makes nothing again
    /// </summary>
    [TestMethod]
    public void ASecondEvaluationInOneTakeFindsWhatTheFirstMade()
    {
        var a = new Item("a", 1);
        var b = new Item("b", 1);
        var items = new ObservableRangeCollection<Item>([a, b]);
        using (var source = Observer().ObserveReadOnlyList(items))
        using (var query = source.ObserveSelect(item => item.Rank > 2 ? new Tag(item).Label : "low"))
        {
            ElementObservation.AssertObserves(query, true);
            b.AnnouncesOnNextRead = true;
            b.Rank = 3;
            Assert.IsFalse(b.AnnouncesOnNextRead, "b's evaluation did not announce b as it read it, so this row does not try what it is for");
            Assert.AreEqual("low,b", string.Join(",", query), "the query does not hold what its elements give");
            Assert.AreEqual(1, b.Made, $"the lambda made {b.Made} values for b across the evaluations of one take");
        }
        AssertEachMadeValueDisposedOnce([a, b], "once the query was let go of");
    }
}
