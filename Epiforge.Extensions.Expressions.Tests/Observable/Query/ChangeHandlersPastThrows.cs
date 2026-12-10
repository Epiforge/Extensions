namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// Where every handler of a change throws, every one is still called and the change throws what the first threw, whether the handlers are subscribed through one reference to a query or through several
/// </summary>
[TestClass]
public class ChangeHandlersPastThrows
{
    public sealed class FirstHandlerException :
        Exception
    {
    }

    public sealed class SecondHandlerException :
        Exception
    {
    }

    static Exception? Caught(Action action)
    {
        try
        {
            action();
            return null;
        }
        catch (Exception ex)
        {
            return ex;
        }
    }

    static void Subscribe(object reference, string eventName, bool first, Action called)
    {
        void handle()
        {
            called();
            if (first)
                throw new FirstHandlerException();
            throw new SecondHandlerException();
        }
        switch (eventName)
        {
            case "CollectionChanged":
                ((INotifyCollectionChanged)reference).CollectionChanged += (_, _) => handle();
                break;
            case "DictionaryChanged":
                ((INotifyDictionaryChanged)reference).DictionaryChanged += (_, _) => handle();
                break;
            case "typed DictionaryChanged":
                ((INotifyDictionaryChanged<string, int>)reference).DictionaryChanged += (_, _) => handle();
                break;
            default:
                ((INotifyPropertyChanged)reference).PropertyChanged += (_, e) =>
                {
                    if (e.PropertyName == nameof(IObservableScalarQuery<int>.Evaluation))
                        handle();
                };
                break;
        }
    }

    [TestMethod]
    [DataRow("collection", "CollectionChanged", true)]
    [DataRow("dictionary", "CollectionChanged", true)]
    [DataRow("dictionary", "DictionaryChanged", true)]
    [DataRow("dictionary", "typed DictionaryChanged", true)]
    [DataRow("scalar", "PropertyChanged", true)]
    [DataRow("collection", "CollectionChanged", false)]
    [DataRow("dictionary", "CollectionChanged", false)]
    [DataRow("dictionary", "DictionaryChanged", false)]
    [DataRow("dictionary", "typed DictionaryChanged", false)]
    [DataRow("scalar", "PropertyChanged", false)]
    public void EveryHandlerOfAChangeIsCalledAndTheFirstExceptionReachesTheChange(string kind, string eventName, bool throughTwoReferences)
    {
        var firstCalls = 0;
        var secondCalls = 0;
        var collectionObserver = ElementObservation.Observer(false);
        var collection = new ObservableRangeCollection<int>([1, 3]);
        var dictionary = new ObservableDictionary<string, int>(new Dictionary<string, int> { ["a"] = 1 });
        using var collectionQuery = collectionObserver.ObserveReadOnlyList(collection);
        using var dictionaryQuery = collectionObserver.ObserveReadOnlyDictionary(dictionary);
        IDisposable observe() =>
            kind switch
            {
                "collection" => collectionQuery.ObserveWhere(value => value > 0),
                "scalar" => collectionQuery.ObserveSum(value => value),
                _ => dictionaryQuery.ObserveWhere((key, value) => value > 0)
            };
        var firstReference = observe();
        var secondReference = throughTwoReferences ? observe() : firstReference;
        try
        {
            Subscribe(firstReference, eventName, true, () => ++firstCalls);
            Subscribe(secondReference, eventName, false, () => ++secondCalls);
            var thrown = Caught(kind == "dictionary" ? () => dictionary.Add("b", 2) : () => collection.Add(2));
            Assert.AreNotEqual(0, firstCalls, "the first handler was not called");
            Assert.AreNotEqual(0, secondCalls, "the second handler was not called, the first having thrown");
            Assert.IsInstanceOfType<FirstHandlerException>(thrown, $"the change did not throw what the first handler threw; it threw {thrown?.GetType().Name ?? "nothing"}");
        }
        finally
        {
            Caught(firstReference.Dispose);
            if (throughTwoReferences)
                Caught(secondReference.Dispose);
        }
    }

    /// <summary>
    /// Two queries built over one dictionary query are each told of its change in turn; where the first built has a handler of its own which throws, as that query is told, the second is still told and holds the change
    /// </summary>
    [TestMethod]
    [DataRow("where", "select")]
    [DataRow("select", "where")]
    [DataRow("where", "keyed")]
    [DataRow("keyed", "where")]
    [DataRow("keyed", "keyed")]
    public void AQueryBuiltOverADictionaryQueryHoldsAChangeThoughAHandlerOfAQueryBuiltOverItBeforeThrows(string firstKind, string secondKind)
    {
        var bothKeyed = firstKind == "keyed" && secondKind == "keyed";
        var dictionary = new ObservableDictionary<int, int>(bothKeyed ? new Dictionary<int, int>() : new Dictionary<int, int> { [1] = 10 });
        using var dictionaryQuery = ElementObservation.Observer(false).ObserveReadOnlyDictionary(dictionary);
        (IDisposable Built, Func<string> Held) build(string kind, bool isFirst)
        {
            switch (kind)
            {
                case "where":
                    var where = dictionaryQuery.ObserveWhere((key, value) => value > 0);
                    if (isFirst)
                        where.CollectionChanged += (_, _) => throw new FirstHandlerException();
                    return (where, () => $"{where.Count}");
                case "select":
                    var select = dictionaryQuery.ObserveSelect((key, value) => key, (key, value) => value * 2, EqualityComparer<int>.Default);
                    if (isFirst)
                        select.CollectionChanged += (_, _) => throw new FirstHandlerException();
                    return (select, () => $"{select.Count}");
                default:
                    var keyed = isFirst ? dictionaryQuery.ObserveFirstOrDefault(Comparer<int>.Default) : dictionaryQuery.ObserveLast(Comparer<int>.Default);
                    if (isFirst)
                        keyed.PropertyChanged += (_, e) =>
                        {
                            if (e.PropertyName == nameof(IObservableScalarQuery<int>.Evaluation))
                                throw new FirstHandlerException();
                        };
                    return (keyed, () => $"{keyed.Evaluation.Result.Key}");
            }
        }
        var (first, _) = build(firstKind, true);
        var (second, held) = build(secondKind, false);
        using (first)
        using (second)
        {
            var thrown = Caught(bothKeyed ? () => dictionary.Add(5, 50) : firstKind == "keyed" ? () => dictionary.Add(0, 5) : () => dictionary.Add(3, 30));
            Assert.IsInstanceOfType<FirstHandlerException>(thrown, $"the change did not throw what the first query's handler threw, so this row does not try what it is for; it threw {thrown?.GetType().Name ?? "nothing"}");
            Assert.AreEqual(secondKind == "keyed" ? (bothKeyed ? "5" : "3") : "2", held(), "the query built second did not hold the change, a handler of the query built first having thrown");
        }
    }
}
