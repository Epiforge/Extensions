namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// A query observing its elements itself reads a captured value of a type which could hold a notifying collection as a pin of the base, which every unit arriving with that value shares and which is the reader of what the value announces
/// </summary>
/// <remarks>
/// The observer carries no optimizer, so a capture reaches the query as a read of the closure rather than as a constant
/// </remarks>
[TestClass]
public class BaseReaders
{
    public sealed class Ranked(string label, int rank) :
        INotifyPropertyChanged
    {
        int rank = rank;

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

    static IObservableCollectionQuery<Ranked> Source(ObservableRangeCollection<Ranked> items) =>
        new CollectionObserver(new ExpressionObserver(new ExpressionObserverOptions { ObservesElementsDirectly = true })).ObserveReadOnlyList(items);

    static void AssertObserves(string kind, object query)
    {
        if (kind == "order by")
            OrderingObservedDirectly.AssertObserves(query, true);
        else
            ElementObservation.AssertObserves(query, true);
    }

    /// <summary>
    /// Units whose arrivals a captured value of an interface type moved between each keep what they read, and a later change of a unit evaluates it with what it read rather than reading the value again (with a capture of a type which could hold a notifying collection)
    /// </summary>
    [TestMethod]
    [DataRow("where")]
    [DataRow("select")]
    [DataRow("order by")]
    public void UnitsWhoseArrivalsACapturedValueMovedBetweenEachKeepWhatTheyRead(string kind)
    {
        IComparable threshold = 5;
        var a = new Ranked("a", 3);
        var b = new Ranked("b", 7);
        var items = new ObservableRangeCollection<Ranked>([a, b]);
        using var source = Source(items);
        IDisposable query;
        Func<string> held;
        switch (kind)
        {
            case "where":
                var filtered = source.ObserveWhere(x => -x.Rank.CompareTo(threshold) < 0);
                (query, held) = (filtered, () => string.Join(",", filtered.Select(x => x.Label)));
                break;
            case "select":
                var projected = source.ObserveSelect(x => x.Label + ":" + -x.Rank.CompareTo(threshold));
                (query, held) = (projected, () => string.Join(",", projected));
                break;
            default:
                var ordered = source.ObserveOrderBy(x => (IComparable)(-x.Rank.CompareTo(threshold)));
                (query, held) = (ordered, () => string.Join(",", ordered.Select(x => x.Label)));
                break;
        }
        using (query)
        {
            AssertObserves(kind, query);
            threshold = 1;
            var c = new Ranked("c", 3);
            items.Add(c);
            a.Rank = 4;
            var expected = kind switch
            {
                "where" => "b,c",
                "select" => "a:1,b:-1,c:-1",
                _ => "b,c,a"
            };
            Assert.AreEqual(expected, held(), "a unit does not hold what it read of the captured value as it arrived");
        }
    }

    /// <summary>
    /// A change a captured collection announces, read through a capture of an interface type, evaluates every unit again, the base hearing it for every unit on it (design 9.2: a target reached through a pin of the base has the base as its reader)
    /// </summary>
    [TestMethod]
    [DataRow("where")]
    [DataRow("select")]
    [DataRow("order by")]
    public void AChangeACapturedCollectionAnnouncesEvaluatesEveryUnitAgain(string kind)
    {
        IList<int> watched = new ObservableCollection<int>([1, 2]);
        var a = new Ranked("a", 1);
        var b = new Ranked("b", 3);
        var items = new ObservableRangeCollection<Ranked>([a, b]);
        using var source = Source(items);
        IDisposable query;
        Func<string> held;
        switch (kind)
        {
            case "where":
                var filtered = source.ObserveWhere(x => x.Rank > watched.Count);
                (query, held) = (filtered, () => string.Join(",", filtered.Select(x => x.Label)));
                break;
            case "select":
                var projected = source.ObserveSelect(x => x.Rank - watched.Count);
                (query, held) = (projected, () => string.Join(",", projected));
                break;
            default:
                var ordered = source.ObserveOrderBy(x => (IComparable)(x.Rank - watched.Count));
                (query, held) = (ordered, () => string.Join(",", ordered.Select(x => x.Label)));
                break;
        }
        using (query)
        {
            AssertObserves(kind, query);
            string Expected() =>
                kind switch
                {
                    "where" => string.Join(",", items.Where(x => x.Rank > watched.Count).Select(x => x.Label)),
                    "select" => string.Join(",", items.Select(x => x.Rank - watched.Count)),
                    _ => string.Join(",", items.OrderBy(x => x.Rank - watched.Count).Select(x => x.Label))
                };
            Assert.AreEqual(Expected(), held(), "the query does not hold what its elements and the captured collection give as it is built");
            watched.Add(3);
            Assert.AreEqual(Expected(), held(), "the query did not hear the captured collection's change");
            watched.Clear();
            Assert.AreEqual(Expected(), held(), "the query did not hear the captured collection's second change");
        }
    }
}
