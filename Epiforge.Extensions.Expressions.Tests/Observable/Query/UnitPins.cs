namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// A query observing its elements itself pins, for each unit, a value nothing announces which is the unit's own: a field of the element, read when an evaluation of the unit first reaches it and kept in the unit's record, and a captured value inside an operand not always evaluated, read when an evaluation of the unit first enters it
/// </summary>
/// <remarks>
/// The observer carries no optimizer, so a capture reaches the query as a read of the closure
/// </remarks>
[TestClass]
public class UnitPins
{
    static IObservableCollectionQuery<PinsReadOnFirstReach.Gauge> Source(ObservableRangeCollection<PinsReadOnFirstReach.Gauge> gauges) =>
        new CollectionObserver(new ExpressionObserver(new ExpressionObserverOptions { ObservesElementsDirectly = true })).ObserveReadOnlyList(gauges);

    static (IDisposable Query, Func<string> Held) Build(string kind, IObservableCollectionQuery<PinsReadOnFirstReach.Gauge> source, Expression<Func<PinsReadOnFirstReach.Gauge, bool>> predicate, Dictionary<PinsReadOnFirstReach.Gauge, string> labels)
    {
        switch (kind)
        {
            case "where":
                var filtered = source.ObserveWhere(predicate);
                return (filtered, () => string.Join(",", filtered.Select(gauge => labels[gauge])));
            case "select":
                var projected = source.ObserveSelect(predicate);
                return (projected, () => string.Join(",", projected));
            default:
                var ordered = source.ObserveOrderBy(Expression.Lambda<Func<PinsReadOnFirstReach.Gauge, IComparable>>(Expression.Convert(predicate.Body, typeof(IComparable)), predicate.Parameters));
                return (ordered, () => string.Join(",", ordered.Select(gauge => labels[gauge])));
        }
    }

    static void AssertObserves(string kind, object query)
    {
        if (kind == "order by")
            OrderingObservedDirectly.AssertObserves(query, true);
        else
            ElementObservation.AssertObserves(query, true);
    }

    static string Expected(string kind) =>
        kind switch
        {
            "where" => "b",
            "select" => "False,True",
            _ => "a,b"
        };

    public sealed class SettledGauge(string label, int threshold) :
        INotifyPropertyChanged
    {
        bool flag;
        int rank;

        public readonly int Threshold = threshold;

        public bool Flag
        {
            get => flag;
            set
            {
                flag = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Flag)));
            }
        }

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
            label;
    }

    /// <summary>
    /// A field of the element set only as it was constructed, behind a condition, is held for each unit once an evaluation of that unit reaches it, each unit holding its own element's, and the query observes its elements itself
    /// </summary>
    [TestMethod]
    [DataRow("where")]
    [DataRow("select")]
    [DataRow("order by")]
    public void ASettledFieldOfTheElementIsHeldForEachUnitOnceItsEvaluationReachesIt(string kind)
    {
        var a = new SettledGauge("a", 0) { Rank = 3 };
        var b = new SettledGauge("b", 5) { Rank = 3, Flag = true };
        var gauges = new ObservableRangeCollection<SettledGauge>([a, b]);
        using var source = new CollectionObserver(new ExpressionObserver(new ExpressionObserverOptions { ObservesElementsDirectly = true })).ObserveReadOnlyList(gauges);
        IDisposable query;
        Func<string> held;
        switch (kind)
        {
            case "where":
                var filtered = source.ObserveWhere(gauge => gauge.Flag && gauge.Rank > gauge.Threshold);
                (query, held) = (filtered, () => string.Join(",", filtered));
                break;
            case "select":
                var projected = source.ObserveSelect(gauge => gauge.Flag && gauge.Rank > gauge.Threshold ? gauge.Rank : 0);
                (query, held) = (projected, () => string.Join(",", projected));
                break;
            default:
                var ordered = source.ObserveOrderBy(gauge => (IComparable)(gauge.Flag && gauge.Rank > gauge.Threshold ? gauge.Rank : 0));
                (query, held) = (ordered, () => string.Join(",", ordered));
                break;
        }
        using (query)
        {
            AssertObserves(kind, query);
            a.Flag = true;
            b.Rank = 6;
            Assert.AreEqual(kind switch { "where" => "a,b", "select" => "3,6", _ => "a,b" }, held(), "a unit does not hold what its own element's field gives once its evaluation reached it");
            b.Rank = 4;
            Assert.AreEqual(kind switch { "where" => "a", "select" => "3,0", _ => "b,a" }, held(), "a unit did not evaluate its element's change with the field it held");
        }
    }

    /// <summary>
    /// A captured value inside an operand not always evaluated is read for a unit when an evaluation of that unit first enters the operand, so a unit which entered it before the value moved keeps what it read, and one which first enters it after reads the new value
    /// </summary>
    [TestMethod]
    [DataRow("where")]
    [DataRow("select")]
    [DataRow("order by")]
    public void ACapturedValueInsideAnOperandIsPinnedForEachUnitWhenItsEvaluationFirstEntersIt(string kind)
    {
        var limit = 0;
        var a = new PinsReadOnFirstReach.Gauge { Rank = 3 };
        var b = new PinsReadOnFirstReach.Gauge { Rank = 3, Flag = true };
        var labels = new Dictionary<PinsReadOnFirstReach.Gauge, string> { [a] = "a", [b] = "b" };
        var gauges = new ObservableRangeCollection<PinsReadOnFirstReach.Gauge>([a, b]);
        using var source = Source(gauges);
        var (query, held) = Build(kind, source, gauge => gauge.Flag && gauge.Rank > limit, labels);
        using (query)
        {
            AssertObserves(kind, query);
            limit = 5;
            a.Flag = true;
            b.Rank = 4;
            Assert.AreEqual(Expected(kind), held(), "a unit does not hold what it read of the captured value when its evaluation first entered the operand");
        }
    }
}
