namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// A query over a dictionary which announces a change of its source one key at a time keeps what a handler told of one key makes of the fault of another
/// </summary>
[TestClass]
public class FaultsChangedAsAKeyIsAnnounced
{
    /// <summary>
    /// An element which faults a query while its value is zero
    /// </summary>
    sealed class Part(int divisor = 1) :
        PropertyChangeNotifier
    {
        int divisor = divisor;

        public int Divisor
        {
            get => divisor;
            set => SetBackedProperty(ref divisor, in value);
        }
    }

    static string Held(IObservableDictionaryQuery<int, Part> query) =>
        $"holds {string.Join(",", query.Keys.OrderBy(key => key))}, faulted {string.Join(",", Elements(query.OperationFault).OrderBy(element => element, StringComparer.Ordinal))}";

    static IEnumerable<string> Elements(Exception? fault) =>
        fault switch
        {
            null => [],
            AggregateException aggregate => aggregate.InnerExceptions.SelectMany(Elements),
            EvaluationFaultException elementFault => [$"{elementFault.Element}"],
            _ => [fault.Message]
        };

    static void AssertKeeps(ObservableDictionary<int, Part> dictionary, Action change, int toldOf, Action respond, bool observesElementsDirectly)
    {
        using var source = new CollectionObserver(new ExpressionObserver(new ExpressionObserverOptions { ObservesElementsDirectly = observesElementsDirectly })).ObserveReadOnlyDictionary(dictionary);
        using var query = source.ObserveWhere((key, part) => 1 / part.Divisor > 0);
        var responded = false;
        ((INotifyDictionaryChanged<int, Part>)query).DictionaryChanged += (_, e) =>
        {
            if (responded || !e.OldItems.Concat(e.NewItems).Any(item => item.Key == toldOf))
                return;
            responded = true;
            respond();
        };
        change();
        Assert.IsTrue(responded, "the handler was never told of the key");
        var held = Held(query);
        using var freshSource = new CollectionObserver(new ExpressionObserver()).ObserveReadOnlyDictionary(dictionary);
        using var fresh = freshSource.ObserveWhere((key, part) => 1 / part.Divisor > 0);
        Assert.AreEqual(Held(fresh), held);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AFaultBroughtAsAnAddedKeyIsAnnouncedIsKept(bool observesElementsDirectly)
    {
        var standing = new Part();
        var dictionary = new ObservableDictionary<int, Part> { [1] = standing };
        AssertKeeps(dictionary, () => dictionary.AddRange([new(2, new(0)), new(3, new())]), 3, () => standing.Divisor = 0, observesElementsDirectly);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AFaultClearedAsAnAddedKeyIsAnnouncedStaysCleared(bool observesElementsDirectly)
    {
        var standing = new Part(0);
        var dictionary = new ObservableDictionary<int, Part> { [1] = standing };
        AssertKeeps(dictionary, () => dictionary.AddRange([new(2, new(0)), new(3, new())]), 3, () => standing.Divisor = 1, observesElementsDirectly);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AFaultAnAddedKeyCameWithStaysClearedOnceAHandlerClearsIt(bool observesElementsDirectly)
    {
        var added = new Part(0);
        var dictionary = new ObservableDictionary<int, Part>();
        AssertKeeps(dictionary, () => dictionary.AddRange([new(2, added), new(3, new())]), 3, () => added.Divisor = 1, observesElementsDirectly);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AFaultAnAddedKeyCameWithIsCountedOnceWhereAHandlerClearsItAndBringsItBack(bool observesElementsDirectly)
    {
        var added = new Part(0);
        var dictionary = new ObservableDictionary<int, Part>();
        AssertKeeps(dictionary, () => dictionary.AddRange([new(2, added), new(3, new())]), 3, () =>
        {
            added.Divisor = 1;
            added.Divisor = 0;
        }, observesElementsDirectly);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AFaultBroughtAsARemovedKeyIsAnnouncedIsKept(bool observesElementsDirectly)
    {
        var standing = new Part();
        var dictionary = new ObservableDictionary<int, Part> { [1] = standing, [2] = new(0), [3] = new() };
        AssertKeeps(dictionary, () => dictionary.RemoveRange([2, 3]), 3, () => standing.Divisor = 0, observesElementsDirectly);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AFaultClearedAsARemovedKeyIsAnnouncedStaysCleared(bool observesElementsDirectly)
    {
        var standing = new Part(0);
        var dictionary = new ObservableDictionary<int, Part> { [1] = standing, [2] = new(0), [3] = new() };
        AssertKeeps(dictionary, () => dictionary.RemoveRange([2, 3]), 3, () => standing.Divisor = 1, observesElementsDirectly);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AFaultBroughtAsAReplacedKeyIsAnnouncedIsKept(bool observesElementsDirectly)
    {
        var standing = new Part();
        var dictionary = new ObservableDictionary<int, Part> { [1] = standing, [2] = new(0), [3] = new() };
        AssertKeeps(dictionary, () => dictionary.ReplaceRange([new(2, new(0)), new(3, new())]), 3, () => standing.Divisor = 0, observesElementsDirectly);
    }
}
