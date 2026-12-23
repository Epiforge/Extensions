namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// A query observing its elements itself takes a shared part its lambda reads only inside an operand not always evaluated when a unit first enters the operand, and follows the part's changes for the units which entered it
/// </summary>
/// <remarks>
/// The observer carries no optimizer, so a capture reaches the query as a read of the closure, and the part is a subexpression reading nothing of the element which can change
/// </remarks>
[TestClass]
public class SharedPartsOfTheListener
{
    public sealed class Gauge(string label) :
        INotifyPropertyChanged
    {
        bool flag;
        int rank = 1;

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

    public sealed class Probe :
        INotifyPropertyChanged
    {
        int rank = 1;
        int reads;

        public int Rank
        {
            get
            {
                Interlocked.Increment(ref reads);
                return rank;
            }
            set
            {
                rank = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Rank)));
            }
        }

        public int Reads =>
            Volatile.Read(ref reads);

        public event PropertyChangedEventHandler? PropertyChanged;
    }

    /// <summary>
    /// A shared part inside an operand is not built, and its getter not run, until a unit enters the operand; then a change of the part evaluates the units which entered it again
    /// </summary>
    [TestMethod]
    [DataRow("where")]
    [DataRow("select")]
    [DataRow("order by")]
    public void ASharedPartInsideAnOperandIsTakenWhenAUnitFirstEntersIt(string kind)
    {
        var probe = new Probe();
        var a = new Gauge("a");
        var b = new Gauge("b");
        var items = new ObservableRangeCollection<Gauge>([a, b]);
        using var source = new CollectionObserver(new ExpressionObserver(new ExpressionObserverOptions { ObservesElementsDirectly = true })).ObserveReadOnlyList(items);
        IDisposable query;
        Func<string> held;
        switch (kind)
        {
            case "where":
                var filtered = source.ObserveWhere(x => x.Flag && probe.Rank > 0);
                (query, held) = (filtered, () => string.Join(",", filtered.Select(x => x.Label)));
                break;
            case "select":
                var projected = source.ObserveSelect(x => x.Flag && probe.Rank > 0);
                (query, held) = (projected, () => string.Join(",", projected));
                break;
            default:
                var ordered = source.ObserveOrderBy(x => (IComparable)(x.Flag && probe.Rank > 0 ? x.Label : "zz" + x.Label));
                (query, held) = (ordered, () => string.Join(",", ordered.Select(x => x.Label)));
                break;
        }
        using (query)
        {
            if (kind == "order by")
                OrderingObservedDirectly.AssertObserves(query, true);
            else
                ElementObservation.AssertObserves(query, true);
            Assert.AreEqual(0, probe.Reads, "the shared part was read before any unit entered its operand");
            a.Flag = true;
            Assert.AreNotEqual(0, probe.Reads, "the shared part was not read once a unit entered its operand");
            string Expected() =>
                kind switch
                {
                    "where" => string.Join(",", items.Where(x => x.Flag && probe.Rank > 0).Select(x => x.Label)),
                    "select" => string.Join(",", items.Select(x => x.Flag && probe.Rank > 0)),
                    _ => string.Join(",", items.OrderBy(x => x.Flag && probe.Rank > 0 ? x.Label : "zz" + x.Label, StringComparer.Ordinal).Select(x => x.Label))
                };
            Assert.AreEqual(Expected(), held(), "the query does not hold what its units give once one entered the operand");
            probe.Rank = -1;
            Assert.AreEqual(Expected(), held(), "the query did not hear the shared part's change for the unit which entered its operand");
            probe.Rank = 1;
            Assert.AreEqual(Expected(), held(), "the query did not hear the shared part's second change");
        }
    }

    /// <summary>
    /// What a formula's parameters are read from, held in a field as a closure holds what it captured
    /// </summary>
    public sealed class Options
    {
        public ObservableDictionary<Guid, int> Values = new();
    }

    /// <summary>
    /// A parameter read, made as an application's formula engine makes it (an invocation of a lambda reading a dictionary which announces its changes, by a constant key), inside the branch of a condition, is taken when a unit first reaches the branch, and a change of the dictionary evaluates the units which reached it again
    /// </summary>
    [TestMethod]
    public void AParameterReadInsideABranchIsTakenWhenAUnitFirstReachesIt()
    {
        var id = Guid.NewGuid();
        var options = new Options();
        options.Values[id] = 3;
        var x = Expression.Parameter(typeof(Gauge), "x");
        var parameterId = Expression.Parameter(typeof(Guid), "parameterId");
        var read = Expression.Lambda<Func<Guid, int>>(Expression.Property(Expression.Field(Expression.Constant(options), nameof(Options.Values)), "Item", parameterId), parameterId);
        var lambda = Expression.Lambda<Func<Gauge, int>>(Expression.Condition(Expression.Property(x, nameof(Gauge.Flag)), Expression.Invoke(read, Expression.Constant(id)), Expression.Constant(0)), x);
        var a = new Gauge("a");
        var b = new Gauge("b");
        var items = new ObservableRangeCollection<Gauge>([a, b]);
        using var source = new CollectionObserver(new ExpressionObserver(new ExpressionObserverOptions { ObservesElementsDirectly = true })).ObserveReadOnlyList(items);
        using var query = source.ObserveSelect(lambda);
        ElementObservation.AssertObserves(query, true);
        Assert.AreEqual("0,0", string.Join(",", query));
        a.Flag = true;
        Assert.AreEqual("3,0", string.Join(",", query), "the unit which reached the branch did not read the parameter");
        options.Values[id] = 7;
        Assert.AreEqual("7,0", string.Join(",", query), "the query did not hear the parameter's change for the unit which reached the branch");
    }
}
