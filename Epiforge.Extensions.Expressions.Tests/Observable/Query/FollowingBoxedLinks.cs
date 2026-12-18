namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// A query following what its elements lead to, where an element leads to a value of a value type boxed afresh at each read: the link is the same while the new value equals the one followed, so the handler on it is kept, and the value's equality throwing faults that element and reaches no registry or teardown
/// </summary>
/// <remarks>
/// A resolved link that holds a boxed value type is the same link when the new value is equal by <see cref="object.Equals(object?)"/>; comparing it is consumer code the link's meaning needs, so it is guarded, and it never runs as the link is let go of
/// </remarks>
[TestClass]
public class FollowingBoxedLinks
{
    /// <summary>
    /// What the boxed links of one element lead to: a rank that announces, the handlers added to it and removed from it, and whether the links' equality throws
    /// </summary>
    public sealed class Inner(int rank) :
        INotifyPropertyChanged
    {
        int adds;
        PropertyChangedEventHandler? handlers;
        int rank = rank;
        int removes;

        public int Adds =>
            Volatile.Read(ref adds);

        public bool EqualityThrows { get; set; }

        public int Rank
        {
            get => rank;
            set
            {
                rank = value;
                handlers?.Invoke(this, new PropertyChangedEventArgs(nameof(Rank)));
            }
        }

        public int Removes =>
            Volatile.Read(ref removes);

        public event PropertyChangedEventHandler? PropertyChanged
        {
            add
            {
                Interlocked.Increment(ref adds);
                handlers += value;
            }
            remove
            {
                Interlocked.Increment(ref removes);
                handlers -= value;
            }
        }
    }

    public interface IRanked
    {
        int Rank { get; }
    }

    /// <summary>
    /// A link of a value type, made afresh at each read, equal to another over the same inner object, whose handlers are its inner object's
    /// </summary>
    public readonly struct Ranked(Inner inner) :
        IRanked,
        INotifyPropertyChanged,
        IEquatable<Ranked>
    {
        public Inner Inner { get; } = inner;

        public int Rank =>
            Inner.Rank;

        public event PropertyChangedEventHandler? PropertyChanged
        {
            add => Inner.PropertyChanged += value;
            remove => Inner.PropertyChanged -= value;
        }

        public bool Equals(Ranked other) =>
            Inner.EqualityThrows ? throw new InvalidOperationException("the link's equality throws") : ReferenceEquals(Inner, other.Inner);

        public override bool Equals(object? obj) =>
            obj is Ranked other && Equals(other);

        public override int GetHashCode() =>
            RuntimeHelpers.GetHashCode(Inner);
    }

    /// <summary>
    /// An element whose link is boxed afresh each time it is read
    /// </summary>
    public sealed class Item(string label, Inner inner) :
        INotifyPropertyChanged
    {
        public Inner Inner { get; } = inner;

        public string Label { get; } = label;

        public IRanked Link =>
            new Ranked(Inner);

        public event PropertyChangedEventHandler? PropertyChanged
        {
            add { }
            remove { }
        }

        public override string ToString() =>
            Label;
    }

    static (IDisposable Query, Func<string> Held, Func<Exception?> OperationFault) Build(string kind, IObservableCollectionQuery<Item> source)
    {
        switch (kind)
        {
            case "where":
                var filtered = source.ObserveWhere(item => item.Link.Rank > 3);
                return (filtered, () => string.Join(",", filtered.Select(item => item.Label)), () => filtered.OperationFault);
            case "select":
                var projected = source.ObserveSelect(item => item.Link.Rank);
                return (projected, () => string.Join(",", projected), () => projected.OperationFault);
            default:
                var ordered = source.ObserveOrderBy(item => item.Link.Rank);
                return (ordered, () => string.Join(",", ordered.Select(item => item.Label)), () => ordered.OperationFault);
        }
    }

    static string Expected(string kind, IEnumerable<Item> items) =>
        kind switch
        {
            "where" => string.Join(",", items.Where(item => item.Inner.Rank > 3).Select(item => item.Label)),
            "select" => string.Join(",", items.Select(item => item.Inner.Rank)),
            _ => string.Join(",", items.OrderBy(item => item.Inner.Rank).Select(item => item.Label))
        };

    /// <summary>
    /// A query following a link of a value type boxed afresh at each read keeps the one handler it added to what the link leads to while the link stays equal, however often the element is evaluated again, and holds what its elements lead to
    /// </summary>
    [TestMethod]
    [DataRow("where")]
    [DataRow("select")]
    [DataRow("order by")]
    public void AFollowedLinkBoxedAfreshIsTheSameLinkWhileItsValueIsEqual(string kind)
    {
        var inner = new Inner(2);
        var items = new ObservableRangeCollection<Item>([new Item("a", inner), new Item("b", new Inner(5))]);
        using var source = ElementObservation.Observer(true).ObserveReadOnlyList(items);
        var (query, held, _) = Build(kind, source);
        using (query)
        {
            Assert.AreEqual(Expected(kind, items), held(), "the query does not hold what its elements lead to as it is built");
            var addsBefore = inner.Adds;
            Assert.AreNotEqual(0, addsBefore, "nothing listened to what the link leads to, so this row does not try what it is for");
            for (var rank = 3; rank <= 8; ++rank)
            {
                if (rank == 5 && kind == "order by")
                    continue;
                inner.Rank = rank;
                Assert.AreEqual(Expected(kind, items), held(), $"the query does not follow the link once its rank is {rank}");
            }
            Assert.AreEqual(addsBefore, inner.Adds, $"the query added {inner.Adds - addsBefore} more handlers to what an equal link leads to, and removed {inner.Removes}");
        }
        Assert.AreEqual(inner.Adds, inner.Removes, "a handler was left on what the link led to once the query was let go of");
    }

    /// <summary>
    /// A query following a link of a value type whose equality throws as the element is evaluated again faults that element, throwing nothing into the change and reporting nothing, and lets go of the link without asking its equality
    /// </summary>
    [TestMethod]
    [DataRow("where")]
    [DataRow("select")]
    [DataRow("order by")]
    public void AFollowedLinkWhoseEqualityThrowsFaultsItsElementAndIsLetGoOfByReference(string kind)
    {
        var inner = new Inner(2);
        var items = new ObservableRangeCollection<Item>([new Item("a", inner), new Item("b", new Inner(5))]);
        using var source = ElementObservation.Observer(true).ObserveReadOnlyList(items);
        var (query, _, operationFault) = Build(kind, source);
        try
        {
            inner.EqualityThrows = true;
            Exception? thrown = null;
            try
            {
                inner.Rank = 4;
            }
            catch (Exception ex)
            {
                thrown = ex;
            }
            Assert.IsNull(thrown, $"the change threw {thrown?.GetType().Name}: {thrown?.Message}");
            Assert.IsTrue(operationFault() is EvaluationFaultException { Element: Item { Label: "a" }, InnerException: InvalidOperationException }, $"the query did not fault the element whose link's equality threw: {operationFault()}");
            Exception? letGo = null;
            try
            {
                query.Dispose();
            }
            catch (Exception ex)
            {
                letGo = ex;
            }
            Assert.IsNull(letGo, $"letting go of the query threw {letGo?.GetType().Name}: {letGo?.Message}");
            Assert.AreEqual(inner.Adds, inner.Removes, "a handler was left on what the link led to once the query was let go of");
        }
        finally
        {
            inner.EqualityThrows = false;
            query.Dispose();
        }
    }
}
