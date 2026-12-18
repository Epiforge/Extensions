namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// A query observing its elements itself lets go of what a unit holds inside a branch once the unit's evaluation reaches the branch and decides against it: a value made there is disposed of once the announcement of its replacement has been made, and made afresh once the branch is taken again, and a value nothing announces read there is read afresh; a branch an evaluation did not reach because something threw before it is kept
/// </summary>
[TestClass]
public class BranchesNoLongerTaken
{
    /// <summary>
    /// An element counting what the lambda made for it and disposed of, with a flag and a divisor which announce their changes and a field which does not
    /// </summary>
    public sealed class Item(string label, bool flag, int div) :
        INotifyPropertyChanged
    {
        int disposed;
        int div = div;
        bool flag = flag;
        int made;

        public int Field;

        public int Disposed =>
            disposed;

        public int Div
        {
            get => div;
            set
            {
                div = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Div)));
            }
        }

        public bool Flag
        {
            get => flag;
            set
            {
                flag = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Flag)));
            }
        }

        public string Label { get; } = label;

        public int Made =>
            made;

        public Action? OnTagDisposed { get; set; }

        public bool TagDisposalThrows { get; set; }

        public event PropertyChangedEventHandler? PropertyChanged;

        internal void Disposing() =>
            ++disposed;

        internal void Making() =>
            ++made;

        public override string ToString() =>
            Label;
    }

    /// <summary>
    /// What the lambda makes for an element, disposed of by the observation which made it
    /// </summary>
    public sealed class Tag :
        IDisposable
    {
        public Tag(Item item)
        {
            Item = item;
            item.Making();
        }

        public bool IsDisposed { get; private set; }

        public Item Item { get; }

        public string Label =>
            Item.Label;

        public void Dispose()
        {
            IsDisposed = true;
            Item.Disposing();
            Item.OnTagDisposed?.Invoke();
            if (Item.TagDisposalThrows)
                throw new InvalidOperationException($"disposing of the tag of {Item.Label} throws");
        }

        public override string ToString() =>
            $"tag of {Item.Label}";
    }

    /// <summary>
    /// What the lambda makes for an element in one of two ways, equal to and ordered as the other made for the same element, so that a result made the other way compares equal to the one published
    /// </summary>
    public sealed class Twin(Item item, int way) :
        IComparable,
        IDisposable,
        IEquatable<Twin>
    {
        readonly int made = Made(item);

        public bool IsDisposed { get; private set; }

        public Item Item { get; } = item;

        public int Way { get; } = way;

        static int Made(Item item)
        {
            item.Making();
            return item.Made;
        }

        public int CompareTo(object? obj) =>
            string.CompareOrdinal(Item.Label, (obj as Twin)?.Item.Label);

        public void Dispose()
        {
            IsDisposed = true;
            Item.Disposing();
        }

        public bool Equals(Twin? other) =>
            other is not null && ReferenceEquals(Item, other.Item);

        public override bool Equals(object? obj) =>
            Equals(obj as Twin);

        public override int GetHashCode() =>
            Item.GetHashCode();

        public override string ToString() =>
            $"twin {made} of {Item.Label}";
    }

    static IObservableCollectionQuery<Item> Source(IList<Item> items)
    {
        var options = new ExpressionObserverOptions { ObservesElementsDirectly = true };
        options.AddConstructedTypeDisposal(typeof(Tag), typeof(Item));
        options.AddConstructedTypeDisposal(typeof(Twin), typeof(Item), typeof(int));
        return new CollectionObserver(new ExpressionObserver(options)).ObserveReadOnlyList((IReadOnlyList<Item>)items);
    }

    static void AssertObservesDirectly(string kind, object query)
    {
        if (kind == "order by")
            OrderingObservedDirectly.AssertObserves(query, true);
        else
            ElementObservation.AssertObserves(query, true);
    }

    static void AssertCounts(Item item, int made, int disposed, string when)
    {
        Assert.AreEqual(made, item.Made, $"{item.Label} was made for {item.Made} times rather than {made} {when}");
        Assert.AreEqual(disposed, item.Disposed, $"{item.Label}'s made values were disposed of {item.Disposed} times rather than {disposed} {when}");
    }

    /// <summary>
    /// A value made inside a branch is made when a unit first takes the branch, disposed of once the unit's evaluation decides against it, and made afresh once the branch is taken again; the query holds what LINQ gives throughout
    /// </summary>
    [TestMethod]
    [DataRow("where")]
    [DataRow("select")]
    [DataRow("order by")]
    public void AValueMadeInABranchIsDisposedOfOnceTheBranchIsDecidedAgainstAndMadeAfreshWhenItIsTakenAgain(string kind)
    {
        var a = new Item("a", false, 1);
        var b = new Item("b", true, 1);
        var items = new ObservableRangeCollection<Item>([a, b]);
        using (var source = Source(items))
        {
            IDisposable query;
            Func<string> held;
            Func<string> expected;
            switch (kind)
            {
                case "where":
                    var filtered = source.ObserveWhere(item => item.Flag && new Tag(item).Label == item.Label);
                    (query, held, expected) = (filtered, () => string.Join(",", filtered.Select(one => one.Label)), () => string.Join(",", items.Where(one => one.Flag).Select(one => one.Label)));
                    break;
                case "select":
                    var projected = source.ObserveSelect(item => item.Flag ? new Tag(item).Label : "none");
                    (query, held, expected) = (projected, () => string.Join(",", projected), () => string.Join(",", items.Select(one => one.Flag ? one.Label : "none")));
                    break;
                default:
                    var ordered = source.ObserveOrderBy(item => (IComparable)(item.Flag ? new Tag(item).Label : "z"));
                    (query, held, expected) = (ordered, () => string.Join(",", ordered.Select(one => one.Label)), () => string.Join(",", items.OrderBy(one => one.Flag ? one.Label : "z").Select(one => one.Label)));
                    break;
            }
            using (query)
            {
                AssertObservesDirectly(kind, query);
                Assert.AreEqual(expected(), held(), "the query does not hold what LINQ gives as it is built");
                AssertCounts(a, 0, 0, "while its branch was never taken");
                AssertCounts(b, 1, 0, "once its branch was taken as it arrived");
                a.Flag = true;
                Assert.AreEqual(expected(), held(), "the query does not hold what LINQ gives once a unit took the branch");
                AssertCounts(a, 1, 0, "once it took the branch");
                a.Flag = false;
                Assert.AreEqual(expected(), held(), "the query does not hold what LINQ gives once a unit's evaluation decided against the branch");
                AssertCounts(a, 1, 1, "once its evaluation decided against the branch");
                a.Flag = true;
                Assert.AreEqual(expected(), held(), "the query does not hold what LINQ gives once a unit took the branch again");
                AssertCounts(a, 2, 1, "once it took the branch again");
            }
        }
        AssertCounts(a, 2, 2, "once the query was disposed of");
        AssertCounts(b, 1, 1, "once the query was disposed of");
    }

    /// <summary>
    /// A value made inside a branch which is itself what a projection publishes is disposed of once the announcement of its replacement has been made, so that every subscriber hears of the replacement with the value it held still live
    /// </summary>
    [TestMethod]
    public void AValueMadeInABranchAndPublishedIsDisposedOfOnceItsReplacementHasBeenAnnounced()
    {
        var a = new Item("a", true, 1);
        var items = new ObservableRangeCollection<Item>([a]);
        using var source = Source(items);
        using var projected = source.ObserveSelect(item => item.Flag ? new Tag(item) : null);
        ElementObservation.AssertObserves(projected, true);
        var first = projected[0];
        Assert.IsNotNull(first, "the projection did not publish the value made for a unit which took the branch");
        var heard = new List<string>();
        a.OnTagDisposed = () => heard.Add($"disposed while publishing {(projected[0] is null ? "null" : "a value")}");
        projected.CollectionChanged += (_, e) =>
        {
            foreach (Tag? old in e.OldItems ?? Array.Empty<Tag?>())
                heard.Add($"old {(old is null ? "null" : old.IsDisposed ? "disposed" : "live")}");
            heard.Add($"held {(projected[0] is null ? "null" : "a value")}");
        };
        a.Flag = false;
        Assert.AreEqual("old live, held null, disposed while publishing null", string.Join(", ", heard), "the replaced value was not disposed of once its replacement had been announced");
        AssertCounts(a, 1, 1, "once its evaluation decided against the branch");
        a.Flag = true;
        Assert.IsNotNull(projected[0], "the projection did not publish a value made afresh once the branch was taken again");
        Assert.AreNotSame(first, projected[0], "the projection published the value it disposed of rather than one made afresh");
        AssertCounts(a, 2, 1, "once it took the branch again");
    }

    /// <summary>
    /// A value made inside a branch for an element the source holds twice, which both its projections publish, is disposed of once neither publishes it and the last replacement has been announced, and each replacement is announced as its projection is changed
    /// </summary>
    [TestMethod]
    public void AValuePublishedForAnElementHeldTwiceIsDisposedOfOnceNeitherProjectionPublishesIt()
    {
        var a = new Item("a", true, 1);
        var items = new ObservableRangeCollection<Item>([a, a]);
        using var source = Source(items);
        using var projected = source.ObserveSelect(item => item.Flag ? new Tag(item) : null);
        ElementObservation.AssertObserves(projected, true);
        Assert.AreSame(projected[0], projected[1], "the projections of the element held twice do not publish one value");
        string Held() =>
            string.Join("/", projected.Select(tag => tag is null ? "null" : "a value"));
        var heard = new List<string>();
        a.OnTagDisposed = () => heard.Add($"disposed while publishing {Held()}");
        projected.CollectionChanged += (_, e) => heard.Add($"replaced at {e.NewStartingIndex}, holding {Held()}");
        a.Flag = false;
        Assert.AreEqual("replaced at 0, holding null/a value, replaced at 1, holding null/null, disposed while publishing null/null", string.Join(", ", heard), "the value was disposed of before the last replacement was announced, or a replacement was not announced as its projection changed");
        AssertCounts(a, 1, 1, "once its evaluation decided against the branch");
    }

    /// <summary>
    /// A branch an evaluation did not reach because something threw before it keeps what the unit made there, while one the evaluation reached and decided against lets it go even though the evaluation then threw
    /// </summary>
    [TestMethod]
    [DataRow("where")]
    [DataRow("select")]
    public void ABranchAFaultKeptAnEvaluationFromReachingIsKeptAndOneDecidedAgainstBeforeAFaultIsLetGo(string kind)
    {
        var before = new Item("before", true, 1);
        var after = new Item("after", true, 1);
        var items = new ObservableRangeCollection<Item>([before, after]);
        using (var source = Source(items))
        {
            IDisposable query = kind == "where"
                ? source.ObserveWhere(item => item.Label == "before" ? 10 / item.Div + (item.Flag ? new Tag(item).Label.Length : 0) > 0 : (item.Flag ? new Tag(item).Label.Length : 0) + 10 / item.Div > 0)
                : source.ObserveSelect(item => item.Label == "before" ? 10 / item.Div + (item.Flag ? new Tag(item).Label.Length : 0) : (item.Flag ? new Tag(item).Label.Length : 0) + 10 / item.Div);
            using (query)
            {
                ElementObservation.AssertObserves(query, true);
                AssertCounts(before, 1, 0, "once it took the branch as it arrived");
                AssertCounts(after, 1, 0, "once it took the branch as it arrived");
                before.Div = 0;
                AssertCounts(before, 1, 0, "once its evaluation threw before it reached the branch");
                before.Flag = false;
                AssertCounts(before, 1, 0, "once its evaluation, throwing before it reached the branch, would have decided against it");
                before.Div = 1;
                AssertCounts(before, 1, 1, "once its evaluation reached the branch and decided against it");
                after.Div = 0;
                AssertCounts(after, 1, 0, "once its evaluation took the branch and then threw");
                after.Flag = false;
                AssertCounts(after, 1, 1, "once its evaluation decided against the branch and then threw");
                after.Div = 1;
                after.Flag = true;
                AssertCounts(after, 2, 1, "once it took the branch again");
            }
        }
        AssertCounts(before, 1, 1, "once the query was disposed of");
        AssertCounts(after, 2, 2, "once the query was disposed of");
    }

    /// <summary>
    /// A value nothing announces read inside a branch is read afresh once a unit takes the branch again after its evaluation decided against it, rather than kept from the read before
    /// </summary>
    [TestMethod]
    [DataRow("where")]
    [DataRow("select")]
    [DataRow("order by")]
    public void AValueNothingAnnouncesReadInABranchIsReadAfreshOnceTheBranchIsTakenAgain(string kind)
    {
        var a = new Item("a", true, 1) { Field = 1 };
        var b = new Item("b", true, 1) { Field = 5 };
        var items = new ObservableRangeCollection<Item>([a, b]);
        using var source = Source(items);
        IDisposable query;
        Func<string> held;
        Func<string> expected;
        switch (kind)
        {
            case "where":
                var filtered = source.ObserveWhere(item => item.Flag ? item.Field > 1 : item.Div > 0);
                (query, held, expected) = (filtered, () => string.Join(",", filtered.Select(one => one.Label)), () => string.Join(",", items.Where(one => one.Flag ? one.Field > 1 : one.Div > 0).Select(one => one.Label)));
                break;
            case "select":
                var projected = source.ObserveSelect(item => item.Flag ? item.Field : -item.Div);
                (query, held, expected) = (projected, () => string.Join(",", projected), () => string.Join(",", items.Select(one => one.Flag ? one.Field : -one.Div)));
                break;
            default:
                var ordered = source.ObserveOrderBy(item => (IComparable)(item.Flag ? item.Field : -item.Div));
                (query, held, expected) = (ordered, () => string.Join(",", ordered.Select(one => one.Label)), () => string.Join(",", items.OrderBy(one => one.Flag ? one.Field : -one.Div).Select(one => one.Label)));
                break;
        }
        using (query)
        {
            AssertObservesDirectly(kind, query);
            Assert.AreEqual(expected(), held(), "the query does not hold what LINQ gives as it is built");
            a.Flag = false;
            Assert.AreEqual(expected(), held(), "the query does not hold what LINQ gives once a unit's evaluation decided against the branch");
            a.Field = 9;
            a.Flag = true;
            Assert.AreEqual(expected(), held(), "a unit taking the branch again kept what it read there before rather than reading it afresh");
        }
    }

    /// <summary>
    /// A value made inside a branch which the query still publishes, because the result the unit's evaluation made the other way compares equal to it and so was not committed, is not disposed of, though the evaluation decided against its branch; it is disposed of once nothing publishes it
    /// </summary>
    [TestMethod]
    [DataRow("select")]
    [DataRow("order by")]
    public void AValueStillPublishedBecauseTheNewResultIsEqualIsNotDisposedOf(string kind)
    {
        var a = new Item("a", true, 1);
        var b = new Item("b", true, 1);
        var items = new ObservableRangeCollection<Item>([a, b]);
        Func<Twin?> published;
        using (var source = Source(items))
        {
            IDisposable query;
            if (kind == "select")
            {
                var projected = source.ObserveSelect(item => item.Flag ? new Twin(item, 1) : new Twin(item, 2));
                (query, published) = (projected, () => projected[0]);
            }
            else
            {
                var ordered = source.ObserveOrderBy(item => (IComparable)(item.Flag ? new Twin(item, 1) : new Twin(item, 2)));
                (query, published) = (ordered, () => null);
            }
            using (query)
            {
                AssertObservesDirectly(kind, query);
                var first = kind == "select" ? published() : null;
                AssertCounts(a, 1, 0, "once its branch was taken as it arrived");
                a.Flag = false;
                AssertCounts(a, 2, 0, "once its evaluation decided against the branch whose value the query still publishes, the value made the other way being equal");
                if (first is not null)
                {
                    Assert.AreSame(first, published(), "the projection did not keep publishing the value it published, though the new one was equal");
                    Assert.IsFalse(first.IsDisposed, "the projection publishes a value it disposed of");
                }
                a.Flag = true;
                AssertCounts(a, 2, 1, "once it took the branch again, the value made the other way being published by nothing");
                if (first is not null)
                    Assert.IsFalse(first.IsDisposed, "the projection publishes a value it disposed of once the branch was taken again");
            }
        }
        AssertCounts(a, 2, 2, "once the query was disposed of");
    }

    /// <summary>
    /// A value let go of whose disposal throws is reported as a disposal which threw, with the value as the subject, and the change which let go of it is taken as it would have been, as is every change after it
    /// </summary>
    [TestMethod]
    [DataRow("where")]
    [DataRow("select")]
    public void AValueLetGoOfWhoseDisposalThrowsIsReportedAndTheChangeIsTaken(string kind)
    {
        var a = new Item("a", true, 1) { TagDisposalThrows = true };
        var b = new Item("b", true, 1);
        var items = new ObservableRangeCollection<Item>([a, b]);
        using var source = Source(items);
        IDisposable query;
        Func<string> held;
        Func<string> expected;
        if (kind == "where")
        {
            var filtered = source.ObserveWhere(item => item.Flag && new Tag(item).Label == item.Label);
            (query, held, expected) = (filtered, () => string.Join(",", filtered.Select(one => one.Label)), () => string.Join(",", items.Where(one => one.Flag).Select(one => one.Label)));
        }
        else
        {
            var projected = source.ObserveSelect(item => item.Flag ? new Tag(item).Label : "none");
            (query, held, expected) = (projected, () => string.Join(",", projected), () => string.Join(",", items.Select(one => one.Flag ? one.Label : "none")));
        }
        using (query)
        {
            ElementObservation.AssertObserves(query, true);
            using (var reported = UnhandledReports.Expect(report => report.Kind == ObserverFaultKind.ValueDisposal && report.Subject is Tag tag && ReferenceEquals(tag.Item, a)))
            {
                Exception? thrown = null;
                try
                {
                    a.Flag = false;
                }
                catch (Exception ex)
                {
                    thrown = ex;
                }
                Assert.IsNull(thrown, $"the change threw {thrown?.GetType().Name}: {thrown?.Message}");
                Assert.AreEqual(1, reported.Reports.Count, "the disposal which threw was not reported once, as a disposal, with the value as the subject");
            }
            Assert.AreEqual(expected(), held(), "the query does not hold what LINQ gives once a disposal it made threw");
            b.Flag = false;
            Assert.AreEqual(expected(), held(), "the query does not hold what LINQ gives for a change after the one whose disposal threw");
            AssertCounts(b, 1, 1, "once its evaluation decided against the branch after another's disposal threw");
            a.TagDisposalThrows = false;
        }
    }

    /// <summary>
    /// A value a unit kept, because the query still published it when the unit's evaluation decided against its branch, is disposed of exactly once at the end of its life, whether the element leaves, the source is reset without it, the query is disposed of, or the unit's next evaluation faults before it reaches the branch and the query is then disposed of
    /// </summary>
    [TestMethod]
    [DataRow("select", "leave")]
    [DataRow("select", "reset")]
    [DataRow("select", "dispose")]
    [DataRow("select", "fault")]
    [DataRow("order by", "leave")]
    [DataRow("order by", "reset")]
    [DataRow("order by", "dispose")]
    [DataRow("order by", "fault")]
    public void AValueKeptBecauseItWasStillPublishedIsDisposedOfExactlyOnceAtTheEndOfItsLife(string kind, string end)
    {
        var a = new Item("a", true, 1);
        var b = new Item("b", true, 1);
        var items = new ObservableRangeCollection<Item>([a, b]);
        var source = Source(items);
        IDisposable query = kind == "select"
            ? source.ObserveSelect(item => 10 / item.Div > 0 ? (item.Flag ? new Twin(item, 1) : new Twin(item, 2)) : null)
            : source.ObserveOrderBy(item => (IComparable?)(10 / item.Div > 0 ? (item.Flag ? new Twin(item, 1) : new Twin(item, 2)) : null)!);
        AssertObservesDirectly(kind, query);
        a.Flag = false;
        AssertCounts(a, 2, 0, "once its evaluation decided against the branch whose value the query still publishes");
        switch (end)
        {
            case "leave":
                items.Remove(a);
                AssertCounts(a, 2, 2, "once it left the source");
                break;
            case "reset":
                items.Reset([b]);
                AssertCounts(a, 2, 2, "once the source was reset without it");
                break;
            case "dispose":
                query.Dispose();
                AssertCounts(a, 2, 2, "once the query was disposed of");
                break;
            default:
                a.Div = 0;
                AssertCounts(a, 2, 0, "once its next evaluation faulted before it reached the branch");
                query.Dispose();
                AssertCounts(a, 2, 2, "once the query was disposed of after its evaluation faulted");
                break;
        }
        query.Dispose();
        source.Dispose();
        AssertCounts(a, 2, 2, "at the end, once everything was disposed of");
        Assert.AreEqual(b.Made, b.Disposed, $"b's values were made {b.Made} times and disposed of {b.Disposed} times, once everything was disposed of");
    }
}
