namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// A query observing its elements itself decides whether an arriving unit joins the base without running the consumer's code, and never evaluates an arrival with what another arrival under way has read
/// </summary>
/// <remarks>
/// Joining a base is the listener's own business, so a pin is the same by reference, or by the default equality of a primitive or an enum only; and an arrival made within another arrival's evaluation is observed apart. The observer carries no optimizer, so a capture reaches the query as a read of the closure
/// </remarks>
[TestClass]
public class FirstReachBase
{
    public sealed class Ranked(string label, int rank) :
        INotifyPropertyChanged
    {
        int rank = rank;

        public string Label { get; } = label;

        public Action? OnNextRankRead { get; set; }

        public int Rank
        {
            get
            {
                if (OnNextRankRead is { } action)
                {
                    OnNextRankRead = null;
                    action();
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

        public override string ToString() =>
            Label;
    }

    /// <summary>
    /// A value of a value type whose equality counts the times it is asked
    /// </summary>
    public readonly struct Weight(int value, StrongBox<int> asked) :
        IEquatable<Weight>
    {
        public int Value { get; } = value;

        public static int ValueOf(Weight weight) =>
            weight.Value;

        public bool Equals(Weight other)
        {
            ++asked.Value;
            return other.Value == Value;
        }

        public override bool Equals(object? obj) =>
            obj is Weight other && Equals(other);

        public override int GetHashCode() =>
            Value;
    }

    static IObservableCollectionQuery<Ranked> Source(ObservableRangeCollection<Ranked> items) =>
        new CollectionObserver(new ExpressionObserver(new ExpressionObserverOptions { ObservesElementsDirectly = true })).ObserveReadOnlyList(items);

    /// <summary>
    /// An arriving unit which pinned a value of a struct is not told to join the base by the struct's own equality, which the query's meaning does not need, and the query holds what each unit read
    /// </summary>
    [TestMethod]
    public void AnArrivalJoinsTheBaseWithoutRunningAPinnedStructsEquality()
    {
        var asked = new StrongBox<int>();
        var weight = new Weight(5, asked);
        var items = new ObservableRangeCollection<Ranked>([new Ranked("a", 7)]);
        using var source = Source(items);
        using var query = source.ObserveWhere(x => x.Rank > Weight.ValueOf(weight));
        ElementObservation.AssertObserves(query, true);
        var asking = asked.Value;
        items.Add(new Ranked("b", 6));
        Assert.AreEqual(asking, asked.Value, "deciding whether the arrival joins the base ran the struct's equality");
        Assert.AreEqual("a,b", string.Join(",", query.Select(x => x.Label)), "the query does not hold what its units read");
    }

    /// <summary>
    /// An arrival made within the evaluation of another arrival, after a captured value moved, keeps what it read of the value rather than being evaluated afterwards with what the base holds
    /// </summary>
    [TestMethod]
    [DataRow("where")]
    [DataRow("select")]
    [DataRow("order by")]
    public void AnArrivalWithinAnotherArrivalKeepsWhatItRead(string kind)
    {
        var threshold = 5;
        var a = new Ranked("a", 7);
        var items = new ObservableRangeCollection<Ranked>([a]);
        using var source = Source(items);
        IDisposable query;
        Func<string> held;
        switch (kind)
        {
            case "where":
                var filtered = source.ObserveWhere(x => x.Rank > threshold);
                (query, held) = (filtered, () => string.Join(",", filtered.Select(x => x.Label)));
                break;
            case "select":
                var projected = source.ObserveSelect(x => x.Label + ":" + (x.Rank > threshold));
                (query, held) = (projected, () => string.Join(",", projected));
                break;
            default:
                var ordered = source.ObserveOrderBy(x => (IComparable)(x.Rank > threshold ? x.Rank : -1 - x.Rank));
                (query, held) = (ordered, () => string.Join(",", ordered.Select(x => x.Label)));
                break;
        }
        using (query)
        {
            if (kind == "order by")
                OrderingObservedDirectly.AssertObserves(query, true);
            else
                ElementObservation.AssertObserves(query, true);
            threshold = 1;
            var c = new Ranked("c", 0);
            var b = new Ranked("b", 0) { OnNextRankRead = () => items.Add(c) };
            items.Add(b);
            c.Rank = 3;
            var expected = kind switch
            {
                "where" => "a,c",
                "select" => "a:True,b:False,c:True",
                _ => "b,c,a"
            };
            Assert.AreEqual(expected, held(), "the arrival made within another arrival's evaluation does not hold what it read of the captured value");
        }
    }
}
