namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// A handler subscribed to what a consumer holds which throws silences no handler subscribed after it to the same event of the same reference, and what it threw is reported, not thrown into whatever made the change
/// </summary>
[TestClass]
public class ConsumerHandlersPastThrows
{
    public sealed class FirstHandlerException :
        Exception
    {
        public FirstHandlerException() :
            base("the first handler throws")
        {
        }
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

    /// <summary>
    /// Subscribes a throwing handler and then a counting one to the event named of a reference of the kind named, makes a change which raises the event, and yields what the change threw, how many times the counting handler was called, and whether the reference was let go of entirely
    /// </summary>
    static (Exception? Thrown, int Heard, bool LetGo) Raise(string kind, string eventName, ThrownOnPurpose onPurpose)
    {
        var heard = 0;
        var collectionObserver = ElementObservation.Observer(false);
        switch (kind)
        {
            case "collection" or "scalar" or "lookup":
                {
                    var source = new ObservableRangeCollection<int>([1, 3]);
                    var sourceQuery = collectionObserver.ObserveReadOnlyList(source);
                    IObservableQuery reference = kind switch
                    {
                        "collection" => sourceQuery.ObserveWhere(value => value > 0),
                        "scalar" => sourceQuery.ObserveCount(),
                        _ => sourceQuery.ObserveToLookup(value => value % 2)
                    };
                    try
                    {
                        Subscribe(reference, eventName, () => ++heard, onPurpose);
                        var thrown = Caught(eventName is "Disposing" or "Disposed" ? reference.Dispose : () => source.Add(4));
                        return (thrown, heard, reference.IsDisposed && sourceQuery.CachedObservableQueries == 0);
                    }
                    finally
                    {
                        Caught(reference.Dispose);
                        sourceQuery.Dispose();
                    }
                }
            case "dictionary":
                {
                    var source = new ObservableDictionary<string, int>(new Dictionary<string, int> { ["a"] = 1, ["b"] = 3 });
                    var sourceQuery = collectionObserver.ObserveReadOnlyDictionary(source);
                    var reference = sourceQuery.ObserveWhere((key, value) => value > 0);
                    try
                    {
                        Subscribe(reference, eventName, () => ++heard, onPurpose);
                        var thrown = Caught(eventName is "Disposing" or "Disposed" ? reference.Dispose : () => source.Add("c", 4));
                        return (thrown, heard, reference.IsDisposed && sourceQuery.CachedObservableQueries == 0);
                    }
                    finally
                    {
                        Caught(reference.Dispose);
                        sourceQuery.Dispose();
                    }
                }
            default:
                {
                    var person = new TestPerson { Name = "Anne" };
                    var observer = ExpressionObserverHelpers.Create(kind == "direct expression");
                    var reference = observer.Observe(p => p.Name!.Length, person);
                    try
                    {
                        Subscribe(reference, eventName, () => ++heard, onPurpose);
                        var thrown = Caught(eventName is "Disposing" or "Disposed" ? reference.Dispose : () => person.Name = "Benjamin");
                        return (thrown, heard, reference.IsDisposed && observer.CachedObservableExpressions == 0);
                    }
                    finally
                    {
                        Caught(reference.Dispose);
                    }
                }
        }
    }

    static void Subscribe(object reference, string eventName, Action heard, ThrownOnPurpose onPurpose)
    {
        switch (eventName)
        {
            case "CollectionChanged":
                ((INotifyCollectionChanged)reference).CollectionChanged += onPurpose.Handler<NotifyCollectionChangedEventHandler>((_, _) => throw onPurpose.Keep(new FirstHandlerException()));
                ((INotifyCollectionChanged)reference).CollectionChanged += (_, _) => heard();
                break;
            case "DictionaryChanged":
                ((INotifyDictionaryChanged)reference).DictionaryChanged += onPurpose.Handler<EventHandler<NotifyDictionaryChangedEventArgs<object?, object?>>>((_, _) => throw onPurpose.Keep(new FirstHandlerException()));
                ((INotifyDictionaryChanged)reference).DictionaryChanged += (_, _) => heard();
                break;
            case "typed DictionaryChanged" when reference is INotifyDictionaryChanged<string, int> dictionary:
                dictionary.DictionaryChanged += onPurpose.Handler<EventHandler<NotifyDictionaryChangedEventArgs<string, int>>>((_, _) => throw onPurpose.Keep(new FirstHandlerException()));
                dictionary.DictionaryChanged += (_, _) => heard();
                break;
            case "typed DictionaryChanged":
                ((INotifyDictionaryChanged<int, IObservableGrouping<int, int>>)reference).DictionaryChanged += onPurpose.Handler<EventHandler<NotifyDictionaryChangedEventArgs<int, IObservableGrouping<int, int>>>>((_, _) => throw onPurpose.Keep(new FirstHandlerException()));
                ((INotifyDictionaryChanged<int, IObservableGrouping<int, int>>)reference).DictionaryChanged += (_, _) => heard();
                break;
            case "PropertyChanged":
                ((INotifyPropertyChanged)reference).PropertyChanged += onPurpose.Handler<PropertyChangedEventHandler>((_, _) => throw onPurpose.Keep(new FirstHandlerException()));
                ((INotifyPropertyChanged)reference).PropertyChanged += (_, _) => heard();
                break;
            case "PropertyChanging":
                ((INotifyPropertyChanging)reference).PropertyChanging += onPurpose.Handler<PropertyChangingEventHandler>((_, _) => throw onPurpose.Keep(new FirstHandlerException()));
                ((INotifyPropertyChanging)reference).PropertyChanging += (_, _) => heard();
                break;
            case "Disposing":
                ((INotifyDisposing)reference).Disposing += onPurpose.Handler<EventHandler>((_, _) => throw onPurpose.Keep(new FirstHandlerException()));
                ((INotifyDisposing)reference).Disposing += (_, _) => heard();
                break;
            default:
                ((INotifyDisposed)reference).Disposed += onPurpose.Handler<EventHandler>((_, _) => throw onPurpose.Keep(new FirstHandlerException()));
                ((INotifyDisposed)reference).Disposed += (_, _) => heard();
                break;
        }
    }

    [TestMethod]
    [DataRow("collection", "CollectionChanged")]
    [DataRow("collection", "PropertyChanged")]
    [DataRow("collection", "PropertyChanging")]
    [DataRow("collection", "Disposing")]
    [DataRow("collection", "Disposed")]
    [DataRow("dictionary", "CollectionChanged")]
    [DataRow("dictionary", "DictionaryChanged")]
    [DataRow("dictionary", "typed DictionaryChanged")]
    [DataRow("dictionary", "PropertyChanged")]
    [DataRow("dictionary", "PropertyChanging")]
    [DataRow("dictionary", "Disposing")]
    [DataRow("dictionary", "Disposed")]
    [DataRow("scalar", "PropertyChanged")]
    [DataRow("scalar", "PropertyChanging")]
    [DataRow("scalar", "Disposing")]
    [DataRow("scalar", "Disposed")]
    [DataRow("lookup", "CollectionChanged")]
    [DataRow("lookup", "DictionaryChanged")]
    [DataRow("lookup", "typed DictionaryChanged")]
    [DataRow("lookup", "PropertyChanged")]
    [DataRow("lookup", "PropertyChanging")]
    [DataRow("lookup", "Disposing")]
    [DataRow("lookup", "Disposed")]
    [DataRow("expression", "PropertyChanged")]
    [DataRow("expression", "PropertyChanging")]
    [DataRow("expression", "Disposing")]
    [DataRow("expression", "Disposed")]
    [DataRow("direct expression", "PropertyChanged")]
    [DataRow("direct expression", "PropertyChanging")]
    [DataRow("direct expression", "Disposing")]
    [DataRow("direct expression", "Disposed")]
    public void AHandlerAfterOneWhichThrowsStillHears(string kind, string eventName)
    {
        var onPurpose = new ThrownOnPurpose(ObserverFaultKind.ConsumerHandler);
        using var reported = onPurpose.Expect();
        var (thrown, heard, letGo) = Raise(kind, eventName, onPurpose);
        onPurpose.AssertReported(reported, thrown, "the change");
        Assert.AreNotEqual(0, heard, "the handler subscribed after the one which threw was not called");
        if (eventName is "Disposing" or "Disposed")
            Assert.IsTrue(letGo, "the reference whose disposal met a handler which threw was not let go of entirely");
    }
}
