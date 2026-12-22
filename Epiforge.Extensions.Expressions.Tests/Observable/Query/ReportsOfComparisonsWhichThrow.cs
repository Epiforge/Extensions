namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// What a consumer's comparer, or the equality, hashing or ordering of what a query keeps, throws as the query compares is reported as the consumer's comparison and never as a defect of the library or the throw of a handler
/// </summary>
[TestClass]
public class ReportsOfComparisonsWhichThrow
{
    /// <summary>
    /// A value whose equality, hashing and ordering throw while it is armed, keeping each throw
    /// </summary>
    public sealed class Touchy(int value) :
        IComparable
    {
        public bool Armed { get; set; }

        public List<Exception> Thrown { get; } = [];

        public int Value { get; } = value;

        InvalidOperationException Throw(string what)
        {
            var exception = new InvalidOperationException($"{Value}'s {what} threw");
            Thrown.Add(exception);
            return exception;
        }

        public int CompareTo(object? obj) =>
            Armed ? throw Throw(nameof(CompareTo)) : obj is Touchy { Armed: true } other ? throw other.Throw(nameof(CompareTo)) : Value.CompareTo((obj as Touchy)?.Value ?? 0);

        public override bool Equals(object? obj) =>
            Armed ? throw Throw(nameof(Equals)) : obj is Touchy { Armed: true } armed ? throw armed.Throw(nameof(Equals)) : obj is Touchy other && other.Value == Value;

        public override int GetHashCode() =>
            Armed ? throw Throw(nameof(GetHashCode)) : Value;
    }

    /// <summary>
    /// An element announcing the changes of its key
    /// </summary>
    public sealed class Holder(Touchy key) :
        INotifyPropertyChanged
    {
        Touchy key = key;

        public Touchy Key
        {
            get => key;
            set
            {
                key = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Key)));
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged;
    }

    static (CollectionObserver Observer, List<(ObserverFaultKind Kind, object? Subject, Exception Exception)> Reports) Observer(bool observesElementsDirectly)
    {
        var reports = new List<(ObserverFaultKind, object?, Exception)>();
        var expressionObserver = new ExpressionObserver(new ExpressionObserverOptions { ObservesElementsDirectly = observesElementsDirectly });
        expressionObserver.UnhandledException += (_, e) =>
        {
            reports.Add((e.Kind, e.Subject, e.Exception));
            e.Handled = true;
        };
        var observer = new CollectionObserver(expressionObserver);
        observer.UnhandledException += (_, e) =>
        {
            reports.Add((e.Kind, e.Subject, e.Exception));
            e.Handled = true;
        };
        return (observer, reports);
    }

    static void AssertReportedAsComparisons(List<(ObserverFaultKind Kind, object? Subject, Exception Exception)> reports, Touchy touchy)
    {
        Assert.AreNotEqual(0, touchy.Thrown.Count, "nothing compared the value, so this row does not try what it is for");
        Assert.AreNotEqual(0, reports.Count, "what the comparison threw was not reported");
        foreach (var (kind, subject, exception) in reports)
        {
            Assert.AreEqual(ObserverFaultKind.ConsumerComparison, kind);
            Assert.IsNull(subject);
            Assert.IsTrue(touchy.Thrown.Any(thrown => ReferenceEquals(thrown, exception)));
        }
    }

    /// <summary>
    /// A distinct query or a maximum whose source loses an element whose comparison throws reports it as the comparison
    /// </summary>
    [TestMethod]
    [DataRow("distinct")]
    [DataRow("max")]
    public void AnElementLeavingWhoseComparisonThrowsIsReportedAsAComparison(string kind)
    {
        var (observer, reports) = Observer(false);
        var touchy = new Touchy(3);
        var source = new ObservableRangeCollection<Touchy>([new Touchy(1), new Touchy(2), touchy]);
        using var sourceQuery = observer.ObserveReadOnlyList(source);
        using IDisposable query = kind == "distinct" ? sourceQuery.ObserveDistinct() : sourceQuery.ObserveMax();
        touchy.Armed = true;
        source.RemoveAt(2);
        touchy.Armed = false;
        AssertReportedAsComparisons(reports, touchy);
    }

    /// <summary>
    /// A dictionary made of a source reports what a key's hashing or equality throws as the comparison, whether an element arrives with the key, leaves with it or changes away from it
    /// </summary>
    [TestMethod]
    [DataRow("arriving", false)]
    [DataRow("leaving", false)]
    [DataRow("changed from", false)]
    [DataRow("reset", false)]
    [DataRow("arriving", true)]
    [DataRow("leaving", true)]
    [DataRow("changed from", true)]
    [DataRow("reset", true)]
    public void AKeyOfADictionaryWhoseComparisonThrowsIsReportedAsAComparison(string change, bool observesElementsDirectly)
    {
        var (observer, reports) = Observer(observesElementsDirectly);
        var touchy = new Touchy(3);
        var arriving = new Holder(touchy);
        var changing = new Holder(change is "changed from" or "leaving" or "reset" ? touchy : new Touchy(2));
        var source = new ObservableRangeCollection<Holder>([new Holder(new Touchy(1)), changing]);
        using var sourceQuery = observer.ObserveReadOnlyList(source);
        using var query = sourceQuery.ObserveToDictionary(holder => holder.Key);
        touchy.Armed = true;
        switch (change)
        {
            case "arriving":
                source.Add(arriving);
                break;
            case "leaving":
                source.RemoveAt(1);
                break;
            case "changed from":
                changing.Key = new Touchy(4);
                break;
            default:
                source.Reset([new Holder(new Touchy(1)), changing]);
                break;
        }
        touchy.Armed = false;
        AssertReportedAsComparisons(reports, touchy);
    }
}