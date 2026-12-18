namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// A query is read on one thread as another changes it, or announces its fault, and neither keeps the other waiting nor finds what it reads changed beneath it
/// </summary>
[TestClass]
public class QueriesReadByAnotherThread
{
    static CollectionObserver Observer(bool direct)
    {
        var observer = ElementObservation.Observer(direct);
        observer.UnhandledException += (_, e) => e.Handled = true;
        return observer;
    }

    static string Show(IEnumerable items) =>
        string.Join(",", items.Cast<object>());

    static readonly Dictionary<string, Func<CollectionObserver, ObservableRangeCollection<int>, (IEnumerable Query, IDisposable Holding)>> lists = new()
    {
        ["enumerable"] = (observer, contents) => Both(observer.ObserveEnumerable((IEnumerable)contents)),
        ["generic enumerable"] = (observer, contents) => Both(observer.ObserveEnumerable<int>(contents)),
        ["generic list"] = (observer, contents) => Both(observer.ObserveList<int>(contents)),
        ["list"] = (observer, contents) => Both(observer.ObserveList((IList)contents)),
        ["read-only list"] = (observer, contents) => Both(observer.ObserveReadOnlyList(contents))
    };

    static (IEnumerable, IDisposable) Both<T>(T query)
        where T : IEnumerable, IDisposable =>
        (query, query);

    public static IEnumerable<object[]> ListRows =>
        lists.Keys.Select(list => new object[] { list });

    /// <summary>
    /// An enumeration of what an observed sequence holds goes on with what it held as the enumeration began, though another thread changes the sequence before it ends
    /// </summary>
    [TestMethod]
    [DynamicData(nameof(ListRows))]
    public void AnEnumerationGoesOnAsAnotherThreadChangesTheSequence(string list)
    {
        var contents = new ObservableRangeCollection<int>([1, 2, 3]);
        var (query, holding) = lists[list](Observer(true), contents);
        using (holding)
        {
            var read = new List<object?>();
            var enumerator = query.GetEnumerator();
            using (enumerator as IDisposable)
                while (enumerator.MoveNext())
                {
                    read.Add(enumerator.Current);
                    var changing = new Thread(() => contents.Insert(0, 9)) { IsBackground = true };
                    changing.Start();
                    Assert.IsTrue(changing.Join(10000), "the change waited for the enumeration");
                }
            Assert.AreEqual("1,2,3", Show(read));
            Assert.AreEqual("9,9,9,1,2,3", Show(query));
        }
    }

    static readonly Dictionary<string, Func<IObservableCollectionQuery<int>, IObservableQuery>> queries = new()
    {
        ["append"] = source => source.ObserveAppend(-1),
        ["cast"] = source => source.ObserveCast<object>(),
        ["concat"] = source => source.ObserveConcat(source),
        ["distinct"] = source => source.ObserveDistinct(),
        ["group by"] = source => source.ObserveGroupBy(item => item),
        ["individual changes"] = source => source.ObserveIndividualChanges(),
        ["of type"] = source => source.ObserveOfType<object>(),
        ["order by"] = source => source.ObserveOrderBy(item => item),
        ["prepend"] = source => source.ObservePrepend(-1),
        ["select"] = source => source.ObserveSelect(item => item + 1),
        ["select many"] = source => source.ObserveSelectMany(item => new[] { item }),
        ["slice"] = source => source.ObserveSkip(1),
        ["to dictionary"] = source => source.ObserveToDictionary(item => item),
        ["to lookup"] = source => source.ObserveToLookup(item => item),
        ["where"] = source => source.ObserveWhere(item => item != 5)
    };

    public static IEnumerable<object[]> FaultRows =>
        from query in queries.Keys from direct in new[] { true, false } select new object[] { query, direct };

    /// <summary>
    /// A handler of a query's fault finds another thread able to read the query, whose contents the thread announcing the fault leaves unguarded as it does
    /// </summary>
    [TestMethod]
    [DynamicData(nameof(FaultRows))]
    public void AQueryIsReadByAnotherThreadAsItsFaultIsAnnounced(string query, bool direct)
    {
        var contents = new ObservableRangeCollection<int>([1, 2]);
        var observer = Observer(direct);
        using var root = observer.ObserveReadOnlyList(contents);
        using var faulting = root.ObserveSelect(item => 100 / item);
        using var over = queries[query](faulting);
        var announced = 0;
        var waited = 0;
        over.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName != nameof(IObservableCollectionQuery<>.OperationFault))
                return;
            ++announced;
            var reading = new Thread(() => Show((IEnumerable)over)) { IsBackground = true };
            reading.Start();
            if (!reading.Join(2000))
                ++waited;
        };
        contents.Add(0);
        contents.RemoveAt(2);
        Assert.AreNotEqual(0, announced);
        Assert.AreEqual(0, waited, "a thread reading the query waited for the one announcing its fault");
    }
}
