namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// A query observing its elements itself hears an element which is itself a collection its lambda watches through a contents handler of its own on the element, rather than by an observation of the element, from the element's arrival until it leaves
/// </summary>
[TestClass]
public class ElementsWhichAreCollections
{
    /// <summary>
    /// An element which is itself a collection, with an announced rank, recording who listens to its contents and able to refuse the next such handler
    /// </summary>
    public sealed class Bag :
        ObservableRangeCollection<int>
    {
        readonly List<object?> contentsListeners = [];
        int rank;

        public Bag(string label, int rank, IEnumerable<int> items) :
            base(items)
        {
            Label = label;
            this.rank = rank;
        }

        /// <summary>
        /// Gets the targets of the handlers on the bag's contents
        /// </summary>
        public IReadOnlyList<object?> ContentsListeners =>
            contentsListeners;

        public string Label { get; }

        public int Rank
        {
            get => rank;
            set
            {
                rank = value;
                OnPropertyChanged(new PropertyChangedEventArgs(nameof(Rank)));
            }
        }

        /// <summary>
        /// Gets what the bag threw as it refused a handler on its contents
        /// </summary>
        public List<QueryConstructionPastThrows.FragileAdditionException> Refusals { get; } = [];

        /// <summary>
        /// Gets or sets whether the bag refuses the next handler added to its contents
        /// </summary>
        public bool RefusesNextContentsHandler { get; set; }

        public override event NotifyCollectionChangedEventHandler? CollectionChanged
        {
            add
            {
                if (RefusesNextContentsHandler)
                {
                    RefusesNextContentsHandler = false;
                    var refusal = new QueryConstructionPastThrows.FragileAdditionException();
                    Refusals.Add(refusal);
                    throw refusal;
                }
                base.CollectionChanged += value;
                contentsListeners.Add(value?.Target);
            }
            remove
            {
                base.CollectionChanged -= value;
                contentsListeners.Remove(value?.Target);
            }
        }

        public override string ToString() =>
            Label;
    }

    static Exception? Caught(Action action)
    {
        try
        {
            action();
            return null;
        }
        catch (Exception ex)
        {
            return ex;
        }
    }

    static (IDisposable Query, Func<string> Held, Func<string> Expected) Build(string kind, IObservableCollectionQuery<Bag> source, IReadOnlyList<Bag> bags) =>
        kind switch
        {
            "where" => From(source.ObserveWhere(x => x.Count + x.Rank > 3), query => string.Join(",", query.Select(x => x.Label)), () => string.Join(",", bags.Where(x => x.Count + x.Rank > 3).Select(x => x.Label))),
            "select" => From(source.ObserveSelect(x => x.Sum() + x.Rank), query => string.Join(",", query), () => string.Join(",", bags.Select(x => x.Sum() + x.Rank))),
            _ => From(source.ObserveOrderBy(x => (IComparable)(x.Count * 10 + x.Rank)), query => string.Join(",", query.Select(x => x.Label)), () => string.Join(",", bags.OrderBy(x => x.Count * 10 + x.Rank).Select(x => x.Label)))
        };

    static (IDisposable Query, Func<string> Held, Func<string> Expected) From<TQuery>(TQuery query, Func<TQuery, string> held, Func<string> expected)
        where TQuery : IDisposable =>
        (query, () => held(query), expected);

    static string Describe(IReadOnlyList<object?> listeners) =>
        string.Join(", ", listeners.Select(listener => listener?.GetType().Name ?? "a static method"));

    /// <summary>
    /// Each element which is itself a collection the lambda watches has one handler on its contents, the query's own, while it is in the query and none once it leaves or the query is disposed of, and the query holds what LINQ gives as the elements' contents and ranks change
    /// </summary>
    [TestMethod]
    [DataRow("where")]
    [DataRow("select")]
    [DataRow("order by")]
    public void AnElementWhichIsItselfACollectionIsHeardThroughAContentsHandlerOfTheQuerysOwn(string kind)
    {
        var a = new Bag("a", 0, [1, 2]);
        var b = new Bag("b", 1, [1, 2, 3]);
        var bags = new ObservableRangeCollection<Bag>([a, b]);
        using (var source = ElementObservation.Observer(true).ObserveReadOnlyList(bags))
        {
            var (query, held, expected) = Build(kind, source, bags);
            using (query)
            {
                Assert.AreEqual(expected(), held(), "the query does not hold what LINQ gives as it is built");
                foreach (var bag in bags)
                {
                    Assert.AreEqual(1, bag.ContentsListeners.Count, $"{bag} does not have one handler on its contents; it has [{Describe(bag.ContentsListeners)}]");
                    Assert.IsTrue(bag.ContentsListeners[0]?.GetType().Name.StartsWith("ElementListener", StringComparison.Ordinal) == true, $"{bag}'s contents are not heard by the query itself, but by [{Describe(bag.ContentsListeners)}]");
                }
                a.Add(5);
                Assert.AreEqual(expected(), held(), "the query does not hold what LINQ gives once an element's contents grew");
                b.RemoveAt(0);
                Assert.AreEqual(expected(), held(), "the query does not hold what LINQ gives once an element's contents shrank");
                a.Rank = 3;
                Assert.AreEqual(expected(), held(), "the query does not hold what LINQ gives once an element's rank changed");
                bags.Remove(a);
                Assert.AreEqual(expected(), held(), "the query does not hold what LINQ gives once an element left");
                Assert.AreEqual(0, a.ContentsListeners.Count, $"the element which left kept a handler on its contents: [{Describe(a.ContentsListeners)}]");
                a.Add(9);
                Assert.AreEqual(expected(), held(), "the query does not hold what LINQ gives once the contents of an element which left changed");
            }
        }
        Assert.AreEqual(0, b.ContentsListeners.Count, $"something kept a handler on an element's contents once the query was disposed of: [{Describe(b.ContentsListeners)}]");
    }

    /// <summary>
    /// An element which refuses the handler on its contents as it arrives has its refusal reported once, keeps no handler of the query's on its contents, and is listened to once it arrives again, the query then holding what LINQ gives as its contents change
    /// </summary>
    [TestMethod]
    [DataRow("where")]
    [DataRow("select")]
    [DataRow("order by")]
    public void AnElementWhichRefusesItsContentsHandlerIsListenedToOnceItArrivesAgain(string kind)
    {
        var bags = new ObservableRangeCollection<Bag>([new Bag("a", 0, [1, 2])]);
        var refusing = new Bag("r", 1, [1, 2, 3]) { RefusesNextContentsHandler = true };
        using var source = ElementObservation.Observer(true).ObserveReadOnlyList(bags);
        var (query, held, expected) = Build(kind, source, bags);
        using (query)
        {
            using (var reported = UnhandledReports.Expect(report => report.Kind == ObserverFaultKind.EventAccessor && report.Subject is Bag bag && bag.Refusals.Contains(report.Exception)))
            {
                var thrown = Caught(() => bags.Add(refusing));
                Assert.IsNull(thrown, $"the arrival threw {thrown?.GetType().Name}: {thrown?.Message}");
                Assert.AreEqual(1, refusing.Refusals.Count, "the element did not refuse its contents handler once, so this row does not try what it is for");
                CollectionAssert.AreEqual(refusing.Refusals.Cast<Exception>().ToList(), reported.Reports.Select(report => report.Exception).ToList(), "the refusal was not reported once, as what the element's accessor threw, with the element as the subject");
            }
            Assert.AreEqual(expected(), held(), "the query does not hold what LINQ gives once an element refused its contents handler");
            Assert.AreEqual(0, refusing.ContentsListeners.Count, $"the element which refused its contents handler holds one: [{Describe(refusing.ContentsListeners)}]");
            bags.Add(refusing);
            Assert.AreEqual(1, refusing.ContentsListeners.Count, $"the element which arrived again does not have one handler on its contents: [{Describe(refusing.ContentsListeners)}]");
            refusing.Add(7);
            Assert.AreEqual(expected(), held(), "the query does not hold what LINQ gives once the contents of the element which arrived again changed");
        }
        Assert.AreEqual(0, refusing.ContentsListeners.Count, $"something kept a handler on an element's contents once the query was disposed of: [{Describe(refusing.ContentsListeners)}]");
    }

}
