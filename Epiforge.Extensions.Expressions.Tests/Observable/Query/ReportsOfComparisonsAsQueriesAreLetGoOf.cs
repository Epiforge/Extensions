namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// A query let go of, which its source keeps by something the consumer owns, reports what that thing's hashing or equality throws as the consumer's comparison and never as a defect of the library
/// </summary>
[TestClass]
public class ReportsOfComparisonsAsQueriesAreLetGoOf
{
    static bool armed;
    static readonly InvalidOperationException thrown = new("a hash code threw");

    public readonly struct Touchy(int value) :
        IComparable,
        IEquatable<Touchy>
    {
        public int Value { get; } = value;

        public int CompareTo(object? obj) =>
            obj is Touchy other ? Value.CompareTo(other.Value) : 1;

        public bool Equals(Touchy other) =>
            other.Value == Value;

        public override bool Equals(object? obj) =>
            obj is Touchy other && Equals(other);

        public override int GetHashCode() =>
            armed ? throw thrown : Value;
    }

    public sealed class Comparer :
        IComparer<Touchy>,
        IEqualityComparer<Touchy>
    {
        public int Compare(Touchy x, Touchy y) =>
            x.Value.CompareTo(y.Value);

        public bool Equals(Touchy x, Touchy y) =>
            x.Value == y.Value;

        public int GetHashCode(Touchy obj) =>
            obj.Value;

        public override bool Equals(object? obj) =>
            ReferenceEquals(this, obj);

        public override int GetHashCode() =>
            armed ? throw thrown : 0;
    }

    [TestCleanup]
    public void Cleanup() =>
        armed = false;

    [TestMethod]
    [DataRow("append")]
    [DataRow("prepend")]
    [DataRow("distinct")]
    [DataRow("max")]
    [DataRow("group by")]
    [DataRow("to lookup")]
    [DataRow("to dictionary")]
    [DataRow("rank")]
    public void AQueryKeptByWhatThrowsReportsItAsAComparisonAsItIsLetGoOf(string kind)
    {
        var kinds = new List<ObserverFaultKind>();
        var observer = new CollectionObserver(new ExpressionObserver());
        observer.UnhandledException += (_, e) =>
        {
            Assert.AreSame(thrown, e.Exception);
            kinds.Add(e.Kind);
            e.Handled = true;
        };
        var source = new ObservableRangeCollection<Touchy>([new(1), new(2)]);
        using var sourceQuery = observer.ObserveReadOnlyList(source);
        var comparer = new Comparer();
        IDisposable query = kind switch
        {
            "append" => sourceQuery.ObserveAppend(new(3)),
            "prepend" => sourceQuery.ObservePrepend(new(3)),
            "distinct" => sourceQuery.ObserveDistinct(comparer),
            "max" => sourceQuery.ObserveMax(comparer),
            "group by" => sourceQuery.ObserveGroupBy(touchy => touchy, comparer),
            "to lookup" => sourceQuery.ObserveToLookup(touchy => touchy, comparer),
            "to dictionary" => sourceQuery.ObserveToDictionary(touchy => touchy, comparer),
            _ => sourceQuery.ObserveRank(new(2), touchy => touchy.Value, false)
        };
        armed = true;
        query.Dispose();
        armed = false;
        Assert.AreNotEqual(0, kinds.Count, "nothing which threw ran, so this row does not try what it is for");
        Assert.IsTrue(kinds.All(reported => reported == ObserverFaultKind.ConsumerComparison), string.Join(", ", kinds));
    }
}