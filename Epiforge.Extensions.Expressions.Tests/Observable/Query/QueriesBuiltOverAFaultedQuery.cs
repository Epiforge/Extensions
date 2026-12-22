namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// A query built over a query which has a fault already reports that fault from the start, as it would had the fault come after it was built, and stops reporting it as the query it is built over does
/// </summary>
[TestClass]
public class QueriesBuiltOverAFaultedQuery
{
    sealed class ImmediateSynchronizationContext :
        SynchronizationContext
    {
        public override void Post(SendOrPostCallback d, object? state) =>
            d(state);

        public override void Send(SendOrPostCallback d, object? state) =>
            d(state);
    }

    sealed class Keyed(string tag, int key) :
        PropertyChangeNotifier
    {
        int key = key;

        public int Key
        {
            get => key;
            set => SetBackedProperty(ref key, in value);
        }

        public string Tag { get; } = tag;
    }

    static readonly TimeSpan patience = TimeSpan.FromSeconds(30);

    static (IDisposable Query, Func<Exception?> Fault) Of<TElement>(IObservableCollectionQuery<TElement> query) =>
        (query, () => query.OperationFault);

    static (IDisposable Query, Func<Exception?> Fault) Of<TKey, TValue>(IObservableDictionaryQuery<TKey, TValue> query)
        where TKey : notnull =>
        (query, () => query.OperationFault);

    static (IDisposable Query, Func<Exception?> Fault) Of<TResult>(IObservableScalarQuery<TResult> query) =>
        (query, () => query.Evaluation.Fault);

    static IReadOnlyList<Exception> ExceptionsOf(Exception? fault) =>
        fault switch
        {
            null => [],
            AggregateException aggregate => [.. aggregate.InnerExceptions],
            _ => [fault]
        };

    static void AssertTheFaultIsReportedFromTheStart(Func<(IDisposable Query, Func<Exception?> Fault)> build, Keyed outsider)
    {
        var (query, fault) = build();
        using (query)
        {
            Assert.IsNotNull(fault(), "the query did not report the fault its source had when it was built");
            outsider.Key = 3;
            Assert.IsTrue(SpinWait.SpinUntil(() => fault() is null, patience), $"the query still reported the fault after it cleared: {fault()}");
            outsider.Key = 1;
            Assert.IsTrue(SpinWait.SpinUntil(() => fault() is not null, patience), "the query did not report the fault when it came again");
        }
    }

    [TestMethod]
    [DataRow("filter")]
    [DataRow("projection")]
    [DataRow("flattening")]
    [DataRow("ordering")]
    [DataRow("grouping")]
    [DataRow("lookup")]
    [DataRow("dictionary")]
    [DataRow("cast")]
    [DataRow("type filter")]
    [DataRow("distinct")]
    [DataRow("skip")]
    [DataRow("take")]
    [DataRow("slice")]
    [DataRow("append")]
    [DataRow("prepend")]
    [DataRow("concatenation, first")]
    [DataRow("concatenation, second")]
    [DataRow("individual changes")]
    [DataRow("sync root")]
    [DataRow("sync root, eventually")]
    [DataRow("synchronization callback")]
    [DataRow("synchronization callback, eventually")]
    [DataRow("synchronization context")]
    [DataRow("synchronization context, eventually")]
    [DataRow("aggregate")]
    [DataRow("all")]
    [DataRow("any")]
    [DataRow("any matching")]
    [DataRow("average")]
    [DataRow("count")]
    [DataRow("count matching")]
    [DataRow("element at")]
    [DataRow("element at or default")]
    [DataRow("element at a position computed from the count")]
    [DataRow("first")]
    [DataRow("last")]
    [DataRow("single")]
    [DataRow("single or default")]
    [DataRow("maximum")]
    [DataRow("minimum")]
    [DataRow("element of the maximum key")]
    [DataRow("rank")]
    [DataRow("sum")]
    public void AQueryBuiltOverAFaultedCollectionQueryReportsTheFault(string kind)
    {
        var member = new Keyed("member", 2);
        var outsider = new Keyed("outsider", 1);
        var observer = CollectionObserverHelpers.Create();
        using (var sourceQuery = observer.ObserveReadOnlyList(new ObservableRangeCollection<Keyed>([member, outsider])))
        {
            using var other = observer.ObserveReadOnlyList(new ObservableRangeCollection<Keyed>([new Keyed("other", 4)]));
            using var filter = sourceQuery.ObserveWhere(element => 10 / (element.Key - 1) > 6);
            Assert.IsNotNull(filter.OperationFault);
            AssertTheFaultIsReportedFromTheStart(() => kind switch
            {
                "filter" => Of(filter.ObserveWhere(element => element.Key >= 0)),
                "projection" => Of(filter.ObserveSelect(element => element.Key)),
                "flattening" => Of(filter.ObserveSelectMany(element => new[] { element.Key })),
                "ordering" => Of(filter.ObserveOrderBy(element => element.Key)),
                "grouping" => Of(filter.ObserveGroupBy(element => element.Key % 2)),
                "lookup" => Of(filter.ObserveToLookup(element => element.Key % 2)),
                "dictionary" => Of(filter.ObserveToDictionary(element => element.Tag)),
                "cast" => Of(filter.ObserveCast<object>()),
                "type filter" => Of(filter.ObserveOfType<Keyed>()),
                "distinct" => Of(filter.ObserveDistinct()),
                "skip" => Of(filter.ObserveSkip(0)),
                "take" => Of(filter.ObserveTake(10)),
                "slice" => Of(filter.ObserveSlice(0..10)),
                "append" => Of(filter.ObserveAppend(new Keyed("appended", 9))),
                "prepend" => Of(filter.ObservePrepend(new Keyed("prepended", 9))),
                "concatenation, first" => Of(filter.ObserveConcat(other)),
                "concatenation, second" => Of(other.ObserveConcat(filter)),
                "individual changes" => Of(filter.ObserveIndividualChanges()),
                "sync root" => Of(filter.ObserveUsingSyncRoot(new object())),
                "sync root, eventually" => Of(filter.ObserveUsingSyncRootEventually(new object())),
                "synchronization callback" => Of(filter.ObserveUsingSynchronizationCallback(new object(), (collection, context, accessMethod, writeAccess) => accessMethod())),
                "synchronization callback, eventually" => Of(filter.ObserveUsingSynchronizationCallbackEventually(new object(), (collection, context, accessMethod, writeAccess) => accessMethod())),
                "synchronization context" => Of(filter.ObserveUsingSynchronizationContext(new ImmediateSynchronizationContext())),
                "synchronization context, eventually" => Of(filter.ObserveUsingSynchronizationContextEventually(new ImmediateSynchronizationContext())),
                "aggregate" => Of(filter.ObserveAggregate(() => 0, (sum, element) => sum + 1, sum => sum)),
                "all" => Of(filter.ObserveAll(element => element.Key >= 0)),
                "any" => Of(filter.ObserveAny()),
                "any matching" => Of(filter.ObserveAny(element => element.Key >= 0)),
                "average" => Of(filter.ObserveAverage(element => element.Key)),
                "count" => Of(filter.ObserveCount()),
                "count matching" => Of(filter.ObserveCount(element => element.Key >= 0)),
                "element at" => Of(filter.ObserveElementAt(0)),
                "element at or default" => Of(filter.ObserveElementAtOrDefault(0)),
                "element at a position computed from the count" => Of(filter.ObserveElementAt(count => count - 1)),
                "first" => Of(filter.ObserveFirst()),
                "last" => Of(filter.ObserveLast()),
                "single" => Of(filter.ObserveSingle()),
                "single or default" => Of(filter.ObserveSingleOrDefault()),
                "maximum" => Of(filter.ObserveMax(element => element.Key)),
                "minimum" => Of(filter.ObserveMin(element => element.Key)),
                "element of the maximum key" => Of(filter.ObserveMaxBy(element => element.Key)),
                "rank" => Of(filter.ObserveRank(member, element => element.Key, false)),
                "sum" => Of(filter.ObserveSum(element => element.Key)),
                _ => throw new ArgumentOutOfRangeException(nameof(kind))
            }, outsider);
            Assert.AreEqual(0, filter.CachedObservableQueries);
        }
        Assert.AreEqual(0, observer.CachedObservableQueries);
        Assert.AreEqual(0, observer.ExpressionObserver.CachedObservableExpressions);
    }

    [TestMethod]
    [DataRow("filter")]
    [DataRow("projection")]
    [DataRow("collection")]
    [DataRow("cast")]
    [DataRow("type filter")]
    [DataRow("concurrently")]
    [DataRow("synchronization context")]
    [DataRow("synchronization context, eventually")]
    [DataRow("aggregate")]
    [DataRow("all")]
    [DataRow("any")]
    [DataRow("any matching")]
    [DataRow("average")]
    [DataRow("count")]
    [DataRow("count matching")]
    [DataRow("first by a comparer")]
    [DataRow("last by a comparer")]
    [DataRow("single")]
    [DataRow("single or default")]
    [DataRow("maximum")]
    [DataRow("minimum")]
    [DataRow("sum")]
    [DataRow("value for")]
    [DataRow("value for or default")]
    public void AQueryBuiltOverAFaultedDictionaryQueryReportsTheFault(string kind)
    {
        var member = new Keyed("member", 2);
        var outsider = new Keyed("outsider", 1);
        var observer = CollectionObserverHelpers.Create();
        using (var sourceQuery = observer.ObserveReadOnlyDictionary(new ObservableDictionary<string, Keyed>(new Dictionary<string, Keyed> { ["member"] = member, ["outsider"] = outsider })))
        {
            using var filter = sourceQuery.ObserveWhere((key, value) => 10 / (value.Key - 1) > 6);
            Assert.IsNotNull(filter.OperationFault);
            AssertTheFaultIsReportedFromTheStart(() => kind switch
            {
                "filter" => Of(filter.ObserveWhere((key, value) => value.Key >= 0)),
                "projection" => Of(filter.ObserveSelect((key, value) => key, (key, value) => value.Key)),
                "collection" => Of(filter.ObserveToCollection((key, value) => value.Key)),
                "cast" => Of(filter.ObserveCast<object>()),
                "type filter" => Of(filter.ObserveOfType<Keyed>()),
                "concurrently" => Of(filter.ObserveConcurrently()),
                "synchronization context" => Of(filter.ObserveUsingSynchronizationContext(new ImmediateSynchronizationContext())),
                "synchronization context, eventually" => Of(filter.ObserveUsingSynchronizationContextEventually(new ImmediateSynchronizationContext())),
                "aggregate" => Of(filter.ObserveAggregate(() => 0, (sum, key, value) => sum + 1, sum => sum)),
                "all" => Of(filter.ObserveAll((key, value) => value.Key >= 0)),
                "any" => Of(filter.ObserveAny()),
                "any matching" => Of(filter.ObserveAny((key, value) => value.Key >= 0)),
                "average" => Of(filter.ObserveAverage((key, value) => value.Key)),
                "count" => Of(filter.ObserveCount()),
                "count matching" => Of(filter.ObserveCount((key, value) => value.Key >= 0)),
                "first by a comparer" => Of(filter.ObserveFirst(Comparer<string>.Default)),
                "last by a comparer" => Of(filter.ObserveLast(Comparer<string>.Default)),
                "single" => Of(filter.ObserveSingle()),
                "single or default" => Of(filter.ObserveSingleOrDefault()),
                "maximum" => Of(filter.ObserveMax((key, value) => value.Key)),
                "minimum" => Of(filter.ObserveMin((key, value) => value.Key)),
                "sum" => Of(filter.ObserveSum((key, value) => value.Key)),
                "value for" => Of(filter.ObserveValueFor("member")),
                "value for or default" => Of(filter.ObserveValueForOrDefault("member")),
                _ => throw new ArgumentOutOfRangeException(nameof(kind))
            }, outsider);
            Assert.AreEqual(0, filter.CachedObservableQueries);
        }
        Assert.AreEqual(0, observer.CachedObservableQueries);
        Assert.AreEqual(0, observer.ExpressionObserver.CachedObservableExpressions);
    }

    [TestMethod]
    [DataRow("append")]
    [DataRow("prepend")]
    [DataRow("concatenation, first")]
    [DataRow("concatenation, second")]
    [DataRow("concatenation, both")]
    public void AQueryBuiltAfterTheFaultsReportsWhatOneBuiltBeforeThemDoes(string kind)
    {
        var elements = new[] { new Keyed("one", 2), new Keyed("two", 3), new Keyed("three", 4) };
        var observer = CollectionObserverHelpers.Create();
        using var sourceQuery = observer.ObserveReadOnlyList(new ObservableRangeCollection<Keyed>(elements));
        using var filter = sourceQuery.ObserveWhere(element => 10 / (element.Key - 1) > 0);
        using var alike = sourceQuery.ObserveWhere(element => 20 / (element.Key - 1) > 0);
        using var others = observer.ObserveReadOnlyList(new ObservableRangeCollection<Keyed>([new Keyed("other", 5)]));
        using var stillOthers = observer.ObserveReadOnlyList(new ObservableRangeCollection<Keyed>([new Keyed("other", 5)]));
        IObservableCollectionQuery<Keyed> Build(bool isBefore) =>
            kind switch
            {
                "append" => filter.ObserveAppend(new Keyed("appended", 9)),
                "prepend" => filter.ObservePrepend(new Keyed("prepended", 9)),
                "concatenation, first" => filter.ObserveConcat(isBefore ? others : stillOthers),
                "concatenation, second" => (isBefore ? others : stillOthers).ObserveConcat(filter),
                "concatenation, both" => isBefore ? filter.ObserveConcat(alike) : filter.ObserveIndividualChanges().ObserveConcat(alike),
                _ => throw new ArgumentOutOfRangeException(nameof(kind))
            };
        using var before = Build(true);
        elements[0].Key = 1;
        elements[2].Key = 1;
        using var after = Build(false);
        var expected = ExceptionsOf(before.OperationFault);
        Assert.AreEqual(kind == "concatenation, both" ? 4 : 2, expected.Count);
        var actual = ExceptionsOf(after.OperationFault);
        Assert.IsTrue(expected.SequenceEqual(actual, ReferenceEqualityComparer.Instance), $"built before the faults, the query reported {before.OperationFault}, and built after them, {after.OperationFault}");
        var announced = new List<Exception?>();
        after.PropertyChanged += (sender, e) =>
        {
            if (e.PropertyName == nameof(IObservableCollectionQuery<Keyed>.OperationFault))
                announced.Add(after.OperationFault);
        };
        elements[0].Key = 2;
        elements[2].Key = 4;
        Assert.IsNull(before.OperationFault);
        Assert.IsNull(after.OperationFault, "the query still reported a fault after both cleared");
        Assert.AreNotEqual(0, announced.Count, "the query cleared its fault without announcing it");
        Assert.IsNull(announced[^1], "the query did not announce its fault as cleared");
    }

    [TestMethod]
    public void ATransformationBuiltOverAFaultedScalarQueryReportsTheFault()
    {
        var member = new Keyed("member", 2);
        var outsider = new Keyed("outsider", 1);
        var observer = CollectionObserverHelpers.Create();
        using var sourceQuery = observer.ObserveReadOnlyList(new ObservableRangeCollection<Keyed>([member, outsider]));
        using var filter = sourceQuery.ObserveWhere(element => 10 / (element.Key - 1) > 6);
        using var count = filter.ObserveCount();
        Assert.IsNotNull(count.Evaluation.Fault);
        AssertTheFaultIsReportedFromTheStart(() => Of(count.ObserveTransform(held => held + 1)), outsider);
    }

    [TestMethod]
    public void ANestOfViewsBuiltOverAFaultedQueryReportsTheFault()
    {
        var member = new Keyed("member", 2);
        var outsider = new Keyed("outsider", 1);
        var observer = CollectionObserverHelpers.Create();
        using var sourceQuery = observer.ObserveReadOnlyList(new ObservableRangeCollection<Keyed>([member, outsider]));
        using var other = observer.ObserveReadOnlyList(new ObservableRangeCollection<Keyed>([new Keyed("other", 4)]));
        using var filter = sourceQuery.ObserveWhere(element => 10 / (element.Key - 1) > 6);
        using var concatenation = other.ObserveConcat(filter);
        using var appending = concatenation.ObserveAppend(new Keyed("appended", 9));
        using var prepending = appending.ObservePrepend(new Keyed("prepended", 9));
        using var count = prepending.ObserveCount();
        Assert.IsNotNull(count.Evaluation.Fault, "the count did not report the fault beneath the views it is built over");
        outsider.Key = 3;
        Assert.IsNull(count.Evaluation.Fault);
        Assert.AreEqual(4, count.Evaluation.Result);
    }
}
