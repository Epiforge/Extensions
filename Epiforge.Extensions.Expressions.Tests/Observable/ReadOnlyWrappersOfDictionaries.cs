namespace Epiforge.Extensions.Expressions.Tests.Observable;

/// <summary>
/// An expression which reaches a read-only wrapper of a dictionary through a property hears of the wrapper only what it announces of itself
/// </summary>
[TestClass]
public class ReadOnlyWrappersOfDictionaries
{
    public sealed class Holder(IReadOnlyObservableRangeDictionary<string, int> contents)
    {
        public IReadOnlyObservableRangeDictionary<string, int> Contents { get; } = contents;
    }

    static ExpressionObserver Observer(bool useObservationAcceleration, bool observesElementsDirectly) =>
        ExpressionObserverHelpers.Create(new ExpressionObserverOptions
        {
            ObservesElementsDirectly = observesElementsDirectly,
            UseObservationAcceleration = useObservationAcceleration
        });

    [TestMethod]
    [DataRow(false, false)]
    [DataRow(false, true)]
    [DataRow(true, false)]
    [DataRow(true, true)]
    public void ACountReachedThroughAPropertyFollowsTheDictionary(bool useObservationAcceleration, bool observesElementsDirectly)
    {
        var dictionary = new ObservableDictionary<string, int> { ["first"] = 1 };
        using var wrapper = new ReadOnlyObservableRangeDictionary<string, int>(dictionary);
        var holder = new Holder(wrapper);
        var observer = Observer(useObservationAcceleration, observesElementsDirectly);
        using (var count = observer.Observe(() => holder.Contents.Count))
        {
            Assert.AreEqual((null, 1), count.Evaluation);
            dictionary.Add("second", 2);
            Assert.AreEqual((null, 2), count.Evaluation);
            dictionary.Remove("first");
            Assert.AreEqual((null, 1), count.Evaluation);
            dictionary.Clear();
            Assert.AreEqual((null, 0), count.Evaluation);
        }
        Assert.AreEqual(0, observer.CachedObservableExpressions);
    }

    /// <remarks>
    /// The dictionary announces its count and then its values, so what reads both is told of the new count beside the old value on the way
    /// </remarks>
    [TestMethod]
    [DataRow(false, false)]
    [DataRow(false, true)]
    [DataRow(true, false)]
    [DataRow(true, true)]
    public void AnExpressionWhichReadsAWrapperTwiceAnnouncesWhatItDoesOverTheDictionary(bool useObservationAcceleration, bool observesElementsDirectly)
    {
        var dictionary = new ObservableDictionary<string, int> { ["first"] = 7 };
        using var wrapper = new ReadOnlyObservableRangeDictionary<string, int>(dictionary);
        var observer = Observer(useObservationAcceleration, observesElementsDirectly);
        using (var overDictionary = observer.Observe(() => dictionary.Count + dictionary["first"]))
        using (var overWrapper = observer.Observe(() => wrapper.Count + wrapper["first"]))
        {
            var ofDictionary = new List<int>();
            var ofWrapper = new List<int>();
            overDictionary.PropertyChanged += (_, _) => ofDictionary.Add(overDictionary.Evaluation.Result);
            overWrapper.PropertyChanged += (_, _) => ofWrapper.Add(overWrapper.Evaluation.Result);
            dictionary.Reset(new Dictionary<string, int> { ["first"] = 1, ["second"] = 2 });
            dictionary["first"] = 4;
            dictionary.Remove("second");
            CollectionAssert.AreEqual(new List<int> { 9, 3, 6, 5 }, ofDictionary);
            CollectionAssert.AreEqual(ofDictionary, ofWrapper);
        }
        Assert.AreEqual(0, observer.CachedObservableExpressions);
    }
}
