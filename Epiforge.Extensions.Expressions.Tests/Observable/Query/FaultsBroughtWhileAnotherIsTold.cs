namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// A query over a dictionary query whose fault one thread is telling holds its own changes until it has told it, so that a fault another thread brings it meanwhile is not lost
/// </summary>
[TestClass]
public class FaultsBroughtWhileAnotherIsTold
{
    /// <summary>
    /// An element one value of which the source of the query reads, and the other the query itself
    /// </summary>
    sealed class Part :
        PropertyChangeNotifier
    {
        int read = 1;
        int readBySource = 1;

        public int Read
        {
            get => read;
            set => SetBackedProperty(ref read, in value);
        }

        public int ReadBySource
        {
            get => readBySource;
            set => SetBackedProperty(ref readBySource, in value);
        }
    }

    static (IObservableQuery Query, Func<Exception?> Fault) Over(string kind, IObservableDictionaryQuery<int, Part> source)
    {
        switch (kind)
        {
            case "to collection":
                var collection = source.ObserveToCollection((key, part) => 1 / part.Read);
                return (collection, () => collection.OperationFault);
            case "where":
                var where = source.ObserveWhere((key, part) => 1 / part.Read > 0);
                return (where, () => where.OperationFault);
            default:
                var select = source.ObserveSelect((key, part) => key, (key, part) => 1 / part.Read);
                return (select, () => select.OperationFault);
        }
    }

    static IEnumerable<string> Elements(Exception? fault) =>
        fault switch
        {
            null => [],
            AggregateException aggregate => aggregate.InnerExceptions.SelectMany(Elements),
            EvaluationFaultException elementFault => [$"{elementFault.Element}"],
            _ => [fault.Message]
        };

    [TestMethod]
    [DataRow("to collection", false)]
    [DataRow("to collection", true)]
    [DataRow("where", false)]
    [DataRow("where", true)]
    [DataRow("select", false)]
    [DataRow("select", true)]
    public void AFaultAnotherThreadBringsAsTheSourcesFaultIsToldIsKept(string kind, bool observesElementsDirectly)
    {
        var one = new Part();
        var two = new Part();
        var dictionary = new ObservableDictionary<int, Part> { [1] = one, [2] = two };
        using var source = new CollectionObserver(new ExpressionObserver(new ExpressionObserverOptions { ObservesElementsDirectly = observesElementsDirectly })).ObserveReadOnlyDictionary(dictionary).ObserveWhere((key, part) => 1 / part.ReadBySource > 0);
        var (query, fault) = Over(kind, source);
        using (query)
        {
            Thread? other = null;
            query.PropertyChanging += (_, e) =>
            {
                if (e.PropertyName != nameof(IObservableCollectionQuery<>.OperationFault) || other is not null)
                    return;
                other = new Thread(() => two.Read = 0) { IsBackground = true };
                other.Start();
                other.Join(TimeSpan.FromMilliseconds(500));
            };
            one.ReadBySource = 0;
            Assert.IsNotNull(other, "the source's fault was never told");
            Assert.IsTrue(other.Join(TimeSpan.FromSeconds(20)), "the other thread never ended");
            Assert.AreEqual("1,2", string.Join(",", Elements(fault()).OrderBy(element => element, StringComparer.Ordinal)));
        }
    }
}
