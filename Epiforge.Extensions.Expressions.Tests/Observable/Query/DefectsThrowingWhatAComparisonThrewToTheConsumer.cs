namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// What a comparer threw to the consumer as a query was built is the consumer's to take, so that a defect of the library which throws the same exception later is reported as one, and not as the comparison
/// </summary>
[TestClass]
[DoNotParallelize]
public class DefectsThrowingWhatAComparisonThrewToTheConsumer
{
    sealed class Throwing(Exception thrown) :
        IEqualityComparer<int>
    {
        public bool Equals(int x, int y) =>
            throw thrown;

        public int GetHashCode(int obj) =>
            throw thrown;
    }

    static readonly FieldInfo applying = typeof(CollectionObserver).Assembly.GetType("Epiforge.Extensions.Expressions.Observable.Query.ObservableQuerySeams")!.GetField("Applying", BindingFlags.Static | BindingFlags.NonPublic)!;

    [TestCleanup]
    public void Cleanup() =>
        applying.SetValue(null, null);

    [TestMethod]
    public void ADefectIsReportedAsOne()
    {
        var kinds = new List<ObserverFaultKind>();
        var observer = new CollectionObserver(new ExpressionObserver());
        observer.UnhandledException += (_, e) =>
        {
            kinds.Add(e.Kind);
            e.Handled = true;
        };
        var source = new ObservableRangeCollection<int>([1, 2]);
        using var sourceQuery = observer.ObserveReadOnlyList(source);
        var thrown = new InvalidOperationException("kept and thrown again");
        Assert.AreSame(thrown, Assert.ThrowsExactly<InvalidOperationException>(() => sourceQuery.ObserveGroupBy(value => value, new Throwing(thrown))));
        using var synchronized = sourceQuery.ObserveUsingSyncRoot(new object());
        applying.SetValue(null, (Action<object, object>)((_, _) => throw thrown));
        source.Add(3);
        CollectionAssert.AreEqual(new[] { ObserverFaultKind.LibraryDefect, ObserverFaultKind.OwnerOutOfStep }, kinds);
    }
}