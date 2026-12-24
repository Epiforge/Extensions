namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// A query over a dictionary query whose fault appears or clears announces its own fault without holding the lock under which its elements are read, so that another thread reads it meanwhile
/// </summary>
[TestClass]
public class FaultsToldWhileElementsCanBeRead
{
    [TestMethod]
    [DataRow("to collection")]
    [DataRow("where")]
    [DataRow("select")]
    [DataRow("cast")]
    [DataRow("of type")]
    public void AnotherThreadReadsAQueryOverADictionaryAsItsFaultIsTold(string kind)
    {
        var dictionary = new ObservableDictionary<int, int> { [1] = 1, [2] = 2 };
        using var faulting = CollectionObserverHelpers.Create().ObserveReadOnlyDictionary(dictionary).ObserveWhere((key, value) => 10 / value > 0);
        var (query, read, fault) = Over(kind, faulting);
        using (query)
        {
            var told = new List<string>();
            var unread = new List<string>();
            void Told(string what)
            {
                told.Add($"{what}, {(fault() is null ? "sound" : "faulted")}");
                var reader = new Thread(() => read()) { IsBackground = true };
                reader.Start();
                if (!reader.Join(TimeSpan.FromSeconds(5)))
                    unread.Add(what);
            }
            query.PropertyChanging += (_, e) =>
            {
                if (e.PropertyName == nameof(IObservableCollectionQuery<>.OperationFault))
                    Told("changing");
            };
            query.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(IObservableCollectionQuery<>.OperationFault))
                    Told("changed");
            };
            dictionary[1] = 0;
            dictionary[1] = 1;
            CollectionAssert.AreEqual(new[] { "changing, sound", "changed, faulted", "changing, faulted", "changed, sound" }, told, $"the fault was not told as it appeared and as it cleared ({string.Join("; ", told)})");
            Assert.AreEqual(0, unread.Count, $"another thread could not read the query while its fault was told ({string.Join(", ", unread)})");
        }
    }

    static (IObservableQuery Query, Func<int> Read, Func<Exception?> Fault) Over(string kind, IObservableDictionaryQuery<int, int> faulting)
    {
        switch (kind)
        {
            case "to collection":
                var collection = faulting.ObserveToCollection();
                return (collection, () => collection.Count, () => collection.OperationFault);
            case "where":
                var where = faulting.ObserveWhere((key, value) => value > 0);
                return (where, () => where.Count, () => where.OperationFault);
            case "select":
                var select = faulting.ObserveSelect((key, value) => key, (key, value) => value + 1);
                return (select, () => select.Count, () => select.OperationFault);
            case "cast":
                var cast = faulting.ObserveCast<object>();
                return (cast, () => cast.Count, () => cast.OperationFault);
            default:
                var ofType = faulting.ObserveOfType<object>();
                return (ofType, () => ofType.Count, () => ofType.OperationFault);
        }
    }
}
