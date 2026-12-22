namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// A query over a dictionary stays in step with it past a range the dictionary refused for repeating a key
/// </summary>
[TestClass]
public class DictionaryRangesRepeatingAKey
{
    static void AssertInStep<TDictionary>(TDictionary source, Action<TDictionary> change)
        where TDictionary : IReadOnlyDictionary<string, int>
    {
        var observer = CollectionObserverHelpers.Create();
        using var query = observer.ObserveReadOnlyDictionary(source);
        Assert.ThrowsException<ArgumentException>(() => change(source));
        CollectionAssert.AreEquivalent(source.ToArray(), query.ToArray(), "the dictionary changed without the query hearing of it");
    }

    [TestMethod]
    public void AddRangeOfADictionary() =>
        AssertInStep(new ObservableDictionary<string, int> { ["x"] = 0 }, source => source.AddRange([new("a", 1), new("a", 2)]));

    [TestMethod]
    public void AddRangeOfASortedDictionary() =>
        AssertInStep(new ObservableSortedDictionary<string, int> { ["x"] = 0 }, source => source.AddRange([new("a", 1), new("a", 2)]));

    [TestMethod]
    public void ReplaceRangeOfADictionary() =>
        AssertInStep(new ObservableDictionary<string, int> { ["x"] = 0 }, source => source.ReplaceRange(["x"], [new("a", 1), new("a", 2)]));

    [TestMethod]
    public void ReplaceRangeOfASortedDictionary() =>
        AssertInStep(new ObservableSortedDictionary<string, int> { ["x"] = 0 }, source => source.ReplaceRange(["x"], [new("a", 1), new("a", 2)]));
}
