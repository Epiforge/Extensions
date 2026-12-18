namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// A query observing its elements itself hears a captured collection whose contents its lambda reads inside an operand not always evaluated by one handler of its own, for the units on its base, and a change of the collection evaluates again only the units whose last evaluation entered the operand
/// </summary>
[TestClass]
public class OperandTargets
{
    /// <summary>
    /// An element counting how often its flag, read outside the operand, is read
    /// </summary>
    public sealed class Counted(string label, int rank, bool flag) :
        INotifyPropertyChanged
    {
        bool flag = flag;
        int flagReads;
        int rank = rank;

        public bool Flag
        {
            get
            {
                ++flagReads;
                return flag;
            }
            set
            {
                flag = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Flag)));
            }
        }

        public int FlagReads =>
            flagReads;

        public string Label { get; } = label;

        public int Rank
        {
            get => rank;
            set
            {
                rank = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Rank)));
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged;

        public override string ToString() =>
            Label;
    }

    /// <summary>
    /// A collection recording who listens to its contents
    /// </summary>
    public sealed class Watched(IEnumerable<int> items) :
        ObservableCollection<int>(items)
    {
        readonly List<object?> listeners = [];

        public IReadOnlyList<object?> Listeners =>
            listeners;

        public override event NotifyCollectionChangedEventHandler? CollectionChanged
        {
            add
            {
                base.CollectionChanged += value;
                listeners.Add(value?.Target);
            }
            remove
            {
                base.CollectionChanged -= value;
                listeners.Remove(value?.Target);
            }
        }
    }

    static string Describe(IReadOnlyList<object?> listeners) =>
        string.Join(", ", listeners.Select(listener => listener is null ? "a static method" : listener.GetType().DeclaringType?.Name ?? listener.GetType().Name));

    /// <summary>
    /// A captured collection read inside an operand which every unit entered as it arrived has one handler, the query's own, and none once the query is disposed of; its change evaluates again the units whose last evaluation entered the operand and not the others, and the query holds what LINQ gives throughout
    /// </summary>
    [TestMethod]
    [DataRow("where")]
    [DataRow("select")]
    [DataRow("order by")]
    public void ACapturedCollectionReadInsideAnOperandIsHeardOnceForTheUnitsWhichEnteredIt(string kind)
    {
        var watched = new Watched([2]);
        var a = new Counted("a", 1, true);
        var b = new Counted("b", 2, true);
        var c = new Counted("c", 3, true);
        var items = new ObservableRangeCollection<Counted>([a, b, c]);
        using (var source = ElementObservation.Observer(true).ObserveReadOnlyList(items))
        {
            Expression<Func<Counted, bool>> predicate = x => x.Flag && watched.Contains(x.Rank);
            var x = predicate.Parameters[0];
            IDisposable query;
            Func<string> held;
            Func<string> expected;
            switch (kind)
            {
                case "where":
                    var filtered = source.ObserveWhere(predicate);
                    (query, held, expected) = (filtered, () => string.Join(",", filtered.Select(one => one.Label)), () => string.Join(",", items.Where(one => one.Flag && watched.Contains(one.Rank)).Select(one => one.Label)));
                    ElementObservation.AssertObserves(filtered, true);
                    break;
                case "select":
                    var projected = source.ObserveSelect(predicate);
                    (query, held, expected) = (projected, () => string.Join(",", projected), () => string.Join(",", items.Select(one => one.Flag && watched.Contains(one.Rank))));
                    ElementObservation.AssertObserves(projected, true);
                    break;
                default:
                    var ordered = source.ObserveOrderBy(Expression.Lambda<Func<Counted, IComparable>>(Expression.Convert(Expression.Condition(predicate.Body, Expression.Property(x, nameof(Counted.Rank)), Expression.Negate(Expression.Property(x, nameof(Counted.Rank)))), typeof(IComparable)), x));
                    (query, held, expected) = (ordered, () => string.Join(",", ordered.Select(one => one.Label)), () => string.Join(",", items.OrderBy(one => one.Flag && watched.Contains(one.Rank) ? one.Rank : -one.Rank).Select(one => one.Label)));
                    OrderingObservedDirectly.AssertObserves(ordered, true);
                    break;
            }
            using (query)
            {
                Assert.AreEqual(expected(), held(), "the query does not hold what LINQ gives as it is built");
                Assert.AreEqual(1, watched.Listeners.Count, $"the collection does not have one handler once every unit entered the operand reading it: [{Describe(watched.Listeners)}]");
                Assert.IsTrue(Describe(watched.Listeners).StartsWith("ElementListener", StringComparison.Ordinal), $"the collection is not heard by the query itself: [{Describe(watched.Listeners)}]");
                b.Flag = false;
                Assert.AreEqual(expected(), held(), "the query does not hold what LINQ gives once a unit left the operand");
                var aReads = a.FlagReads;
                var bReads = b.FlagReads;
                watched.Add(1);
                Assert.AreNotEqual(aReads, a.FlagReads, "a unit which entered the operand was not evaluated again once the collection changed");
                Assert.AreEqual(bReads, b.FlagReads, "a unit which left the operand was evaluated again once the collection changed");
                Assert.AreEqual(expected(), held(), "the query does not hold what LINQ gives once the collection changed");
                b.Flag = true;
                Assert.AreEqual(1, watched.Listeners.Count, $"the collection does not have one handler once a unit entered the operand again: [{Describe(watched.Listeners)}]");
                bReads = b.FlagReads;
                watched.Remove(2);
                Assert.AreNotEqual(bReads, b.FlagReads, "a unit which entered the operand again was not evaluated again once the collection changed");
                Assert.AreEqual(expected(), held(), "the query does not hold what LINQ gives once the collection changed after a unit entered the operand again");
            }
        }
        Assert.AreEqual(0, watched.Listeners.Count, $"something kept a handler on the collection once the query was disposed of: [{Describe(watched.Listeners)}]");
    }
}
