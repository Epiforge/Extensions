namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// The fault of what a projection made names the element it was made of, found without reading the whole projection for each, and is made whatever the element's own code throws
/// </summary>
[TestClass]
public class FaultsNamingTheElementBehind
{
    /// <summary>
    /// A key which can be neither ordered nor hashed
    /// </summary>
    public readonly struct Unfit(int number) :
        IComparable
    {
        public int Number { get; } = number;

        public int CompareTo(object? obj) =>
            throw new InvalidOperationException("this key cannot be ordered");

        public override bool Equals(object? obj) =>
            obj is Unfit other && other.Number == Number;

        public override int GetHashCode() =>
            throw new InvalidOperationException("this key cannot be hashed");
    }

    /// <summary>
    /// A key whose hashing and ordering throw while it is armed, and whose text cannot be made then where it is mute
    /// </summary>
    public sealed class Touchy(int number, bool isMute = false) :
        IComparable
    {
        public bool Armed { get; set; }

        public int Number { get; } = number;

        public int CompareTo(object? obj) =>
            Armed || obj is Touchy { Armed: true } ? throw new InvalidOperationException("ordering threw") : Number.CompareTo(((Touchy)obj!).Number);

        public override bool Equals(object? obj) =>
            Armed || obj is Touchy { Armed: true } ? throw new InvalidOperationException("equality threw") : obj is Touchy other && other.Number == Number;

        public override int GetHashCode() =>
            Armed ? throw new InvalidOperationException("hashing threw") : Number;

        public override string ToString() =>
            Armed && isMute ? throw new InvalidOperationException("making text threw") : $"{Number}";
    }

    public sealed class Holder<TKey>(TKey key)
    {
        public TKey Key { get; } = key;
    }

    static CollectionObserver Observer(bool observesElementsDirectly, List<(ObserverFaultKind Kind, string Message)> reports)
    {
        var observer = new CollectionObserver(new ExpressionObserver(new ExpressionObserverOptions { ObservesElementsDirectly = observesElementsDirectly }));
        observer.UnhandledException += (_, e) =>
        {
            reports.Add((e.Kind, e.Exception.Message));
            e.Handled = true;
        };
        return observer;
    }

    static IReadOnlyList<object?> Faulted(Exception? fault) =>
        fault switch
        {
            null => [],
            AggregateException aggregate => [.. aggregate.InnerExceptions.SelectMany(Faulted)],
            _ => [((EvaluationFaultException)fault).Element]
        };

    static (IDisposable Query, Func<Exception?> Fault) Observe<T>(IObservableCollectionQuery<T> source, string kind)
    {
        if (kind == "distinct")
        {
            var distinct = source.ObserveDistinct();
            return (distinct, () => distinct.OperationFault);
        }
        var max = source.ObserveMax();
        return (max, () => max.Evaluation.Fault);
    }

    static (long Allocated, IReadOnlyList<object?> Faulted, Holder<Unfit>[] Holders) Build(int count, string kind, bool observesElementsDirectly)
    {
        var holders = Enumerable.Range(0, count).Select(number => new Holder<Unfit>(new(number))).ToArray();
        using var sourceQuery = Observer(observesElementsDirectly, []).ObserveReadOnlyList(new ObservableRangeCollection<Holder<Unfit>>(holders));
        using var keys = sourceQuery.ObserveSelect(holder => holder.Key);
        var before = GC.GetAllocatedBytesForCurrentThread();
        var (query, fault) = Observe(keys, kind);
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        using (query)
            return (allocated, Faulted(fault()), holders);
    }

    [TestMethod]
    [DataRow("distinct", false)]
    [DataRow("distinct", true)]
    [DataRow("max", false)]
    [DataRow("max", true)]
    public void NamingTheElementsOfManyFaultsGrowsInStepWithTheirNumber(string kind, bool observesElementsDirectly)
    {
        Build(100, kind, observesElementsDirectly);
        var (few, _, _) = Build(2000, kind, observesElementsDirectly);
        var (many, faulted, holders) = Build(8000, kind, observesElementsDirectly);
        var expected = holders.Skip(kind == "max" ? 1 : 0).ToArray();
        var wrong = Enumerable.Range(0, Math.Min(expected.Length, faulted.Count)).Where(i => !ReferenceEquals(expected[i], faulted[i])).ToArray();
        CollectionAssert.AreEqual(expected, faulted.ToArray(), $"{wrong.Length} wrong names, the first at {string.Join(", ", wrong.Take(20).Select(i => $"{i}: {(faulted[i] is Unfit unfit ? $"value {unfit.Number}" : faulted[i])}"))}");
        Assert.IsTrue(many < few * 6, $"{few} bytes for 2,000 elements became {many} for 8,000");
    }

    /// <summary>
    /// Where two elements share a key, the one named is the one which arrived with it, at the index it arrived at
    /// </summary>
    [TestMethod]
    [DataRow("distinct", false)]
    [DataRow("distinct", true)]
    [DataRow("max", false)]
    [DataRow("max", true)]
    public void TheElementNamedIsTheOneWhichArrived(string kind, bool observesElementsDirectly)
    {
        var reports = new List<(ObserverFaultKind, string)>();
        var touchy = new Touchy(3);
        var source = new ObservableRangeCollection<Holder<Touchy>>(Enumerable.Range(0, 100).Select(number => new Holder<Touchy>(new(number))).Prepend(new(touchy)));
        using var sourceQuery = Observer(observesElementsDirectly, reports).ObserveReadOnlyList(source);
        using var keys = sourceQuery.ObserveSelect(holder => holder.Key);
        var (query, fault) = Observe(keys, kind);
        using (query)
        {
            touchy.Armed = true;
            var arriving = new Holder<Touchy>(touchy);
            source.Insert(70, arriving);
            Assert.AreSame(arriving, Faulted(fault()).Single());
            source.RemoveAt(70);
            Assert.IsNull(fault());
            Assert.AreEqual(0, reports.Count, string.Join(", ", reports));
        }
    }

    [TestMethod]
    [DataRow("distinct")]
    [DataRow("max")]
    [DataRow("order by")]
    public void AnElementWhoseTextCannotBeMadeIsFaulted(string kind)
    {
        var reports = new List<(ObserverFaultKind, string)>();
        var source = new ObservableRangeCollection<Touchy>([new(1), new(2)]);
        using var sourceQuery = Observer(false, reports).ObserveReadOnlyList(source);
        IDisposable query;
        Func<Exception?> fault;
        if (kind == "order by")
        {
            var ordered = sourceQuery.ObserveOrderBy(element => element);
            (query, fault) = (ordered, () => ordered.OperationFault);
        }
        else
            (query, fault) = Observe(sourceQuery, kind);
        using (query)
        {
            var mute = new Touchy(3, true) { Armed = true };
            source.Add(mute);
            Assert.AreSame(mute, Faulted(fault()).Single());
            Assert.AreEqual(0, reports.Count, string.Join(", ", reports));
            source.RemoveAt(2);
            Assert.IsNull(fault());
        }
    }

    [TestMethod]
    public void AFaultIsDescribedByItsElementsTextAndByItsTypeWhereThatCannotBeMade()
    {
        var inner = new InvalidOperationException();
        Assert.AreEqual("Encountered exception while evaluating element: 3", new EvaluationFaultException(new Touchy(3), inner).Message);
        Assert.AreEqual("Encountered exception while evaluating element: ", new EvaluationFaultException(null, inner).Message);
        var mute = new Touchy(3, true) { Armed = true };
        var fault = new EvaluationFaultException(mute, inner);
        Assert.AreEqual($"Encountered exception while evaluating element: {typeof(Touchy)}, the text of which could not be made", fault.Message);
        Assert.AreSame(mute, fault.Element);
        Assert.AreSame(inner, fault.InnerException);
    }

    /// <summary>
    /// The value shown before throws as the one which takes its place is compared with it, which is no fault of that one's
    /// </summary>
    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void AMaximumTakingThePlaceOfOneWhoseEqualityThrowsIsShown(bool leaves)
    {
        var reports = new List<(ObserverFaultKind, string)>();
        var touchy = new Touchy(3);
        var source = new ObservableRangeCollection<Touchy>([new(1), touchy, new(2)]);
        using var sourceQuery = Observer(false, reports).ObserveReadOnlyList(source);
        using var max = sourceQuery.ObserveMax(Comparer<Touchy>.Create((x, y) => x.Number.CompareTo(y.Number)));
        var heard = new List<string>();
        max.PropertyChanged += (_, _) => heard.Add($"{max.Evaluation.Fault?.Message ?? $"{max.Evaluation.Result}"}");
        touchy.Armed = true;
        if (leaves)
            source.Reset([new(1), new(2)]);
        else
            source.Add(new(5));
        Assert.IsNull(max.Evaluation.Fault);
        Assert.AreEqual(leaves ? 2 : 5, max.Evaluation.Result.Number);
        Assert.IsTrue(heard.Count > 0 && heard.All(each => each == (leaves ? "2" : "5")), string.Join(", ", heard));
        Assert.AreEqual(0, reports.Count, string.Join(", ", reports));
    }

    [TestMethod]
    [DataRow("distinct")]
    [DataRow("max")]
    public void AnElementLeavingAsItsHashingThrowsIsReportedOnce(string kind)
    {
        var reports = new List<(ObserverFaultKind Kind, string)>();
        var touchy = new Touchy(3);
        var source = new ObservableRangeCollection<Touchy>([new(1), touchy, new(2)]);
        using var sourceQuery = Observer(false, reports).ObserveReadOnlyList(source);
        var (query, fault) = Observe(sourceQuery, kind);
        using (query)
        {
            touchy.Armed = true;
            source.RemoveAt(1);
            Assert.IsNull(fault());
            Assert.AreEqual(ObserverFaultKind.ConsumerComparison, reports.Single().Kind);
        }
    }
}