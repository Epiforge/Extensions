namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// A handler of one query over a collection or a dictionary, told of a change, changes it once more, so that a query of whether it holds anything hears of the second change before the first; the query must say what is so as it hears each, not what adding up the changes in that order comes to
/// </summary>
[TestClass]
public class WhetherAnythingIsHeldAsChangesAreNested
{
    sealed class Numbered(int number)
    {
        public int Number { get; } = number;
    }

    static void AssertAnnounced(IObservableScalarQuery<int> first, IObservableScalarQuery<bool> any, Action change, Action changeOnceMore, bool expected, string expectedAnnouncements)
    {
        var announced = new List<bool>();
        var changed = false;
        first.PropertyChanged += (_, e) =>
        {
            if (changed || e.PropertyName != nameof(first.Evaluation))
                return;
            changed = true;
            changeOnceMore();
        };
        any.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(any.Evaluation))
                announced.Add(any.Evaluation.Result);
        };
        change();
        Assert.IsTrue(changed, "the handler did not make its change");
        Assert.IsNull(any.Evaluation.Fault);
        Assert.AreEqual(expected, any.Evaluation.Result, "the query was wrong at rest");
        Assert.AreEqual(expectedAnnouncements, string.Join(", ", announced), "the query announced what was never so");
    }

    static void AssertOverAList<TElement>(Func<int, TElement> make, string change)
    {
        var list = new ObservableRangeCollection<TElement>(change == "reset" ? [make(1), make(2)] : [make(1)]);
        using var source = CollectionObserverHelpers.Create().ObserveReadOnlyList(list);
        using var first = source.ObserveCount();
        using var any = source.ObserveAny();
        if (change == "clear")
            AssertAnnounced(first, any, () => list.Add(make(2)), list.Clear, false, "False");
        else if (change == "remove")
            AssertAnnounced(first, any, () => list.Add(make(2)), () => list.RemoveAt(0), true, "");
        else
            AssertAnnounced(first, any, () => list.RemoveRange(0, 2), () => list.Reset([make(3)]), true, "");
    }

    static void AssertOverADictionary<TValue>(Func<int, TValue> make, string change)
    {
        var dictionary = new ObservableDictionary<int, TValue>(Enumerable.Range(1, change == "reset" ? 2 : 1).ToDictionary(key => key, make));
        using var source = CollectionObserverHelpers.Create().ObserveReadOnlyDictionary(dictionary);
        using var first = source.ObserveCount();
        using var any = source.ObserveAny();
        if (change == "remove")
            AssertAnnounced(first, any, () => dictionary.Add(2, make(2)), () => dictionary.Remove(1), true, "");
        else
            AssertAnnounced(first, any, dictionary.Clear, () => dictionary.Reset(new Dictionary<int, TValue> { [3] = make(3) }), true, "");
    }

    [TestMethod]
    [DataRow("clear")]
    [DataRow("remove")]
    [DataRow("reset")]
    public void OverAListOfObjects(string change) =>
        AssertOverAList(number => new Numbered(number), change);

    [TestMethod]
    [DataRow("clear")]
    [DataRow("remove")]
    [DataRow("reset")]
    public void OverAListOfValues(string change) =>
        AssertOverAList(number => number, change);

    [TestMethod]
    [DataRow("remove")]
    [DataRow("reset")]
    public void OverADictionaryOfObjects(string change) =>
        AssertOverADictionary(number => new Numbered(number), change);

    [TestMethod]
    [DataRow("remove")]
    [DataRow("reset")]
    public void OverADictionaryOfValues(string change) =>
        AssertOverADictionary(number => number, change);
}
