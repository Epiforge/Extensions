namespace Epiforge.Extensions.Expressions.Tests;

/// <summary>
/// The counts by which a test finds what nobody disposed of
/// </summary>
[TestClass]
public class ObserversCountWhatIsHeld
{
    [TestMethod]
    public void OneForEachRequestUntilItIsDisposedOf()
    {
        var observer = new CollectionObserver();
        var runners = new ObservableRangeCollection<Runner>([new("a", 5), new("b", 7)]);
        Assert.AreEqual(0, observer.QueriesHeld);
        var all = observer.ObserveReadOnlyList(runners);
        var again = observer.ObserveReadOnlyList(runners);
        var those = new IDisposable[] { again, all, all.ObserveWhere(runner => runner.Minutes > 5), all.ObserveCount(), all.ObserveToDictionary(runner => runner.Name!, runner => runner), all.ObserveToLookup(runner => runner.Minutes) };
        for (var i = 0; i < those.Length; ++i)
        {
            Assert.AreEqual(those.Length - i, observer.QueriesHeld);
            those[i].Dispose();
            those[i].Dispose();
        }
        Assert.AreEqual(0, observer.QueriesHeld);
    }

    [TestMethod]
    public void AndThoseWhichLambdasMadeAsLongAsTheyAreKept()
    {
        var observer = new CollectionObserver();
        var teams = new ObservableRangeCollection<Runner>([new("a", 5), new("b", 7)]);
        var all = observer.ObserveReadOnlyList(teams);
        var counts = all.ObserveSelect(runner => all.ObserveWhere(other => other.Minutes > runner.Minutes));
        Assert.AreEqual(4, observer.QueriesHeld);
        teams.RemoveAt(0);
        Assert.AreEqual(3, observer.QueriesHeld);
        counts.Dispose();
        Assert.AreEqual(1, observer.QueriesHeld);
        all.Dispose();
        Assert.AreEqual(0, observer.QueriesHeld);
    }

    [TestMethod]
    public void AndExpressionsByThemselves()
    {
        var observer = new ExpressionObserver();
        var one = new Runner("a", 5);
        var first = observer.Observe(runner => runner.Minutes, one);
        var second = observer.Observe(() => one.Name);
        Assert.AreEqual(2, observer.ExpressionsHeld);
        var condition = observer.ConditionAsync(() => one.Minutes > 9);
        Assert.AreEqual(3, observer.ExpressionsHeld);
        one.Minutes = 10;
        Assert.IsTrue(condition.IsCompletedSuccessfully);
        first.Dispose();
        second.Dispose();
        Assert.AreEqual(0, observer.ExpressionsHeld);
    }

    [TestMethod]
    public void AndWhatIsMadeOverAQueryOutlivesItsHandleWhateverTypeItIsTakenFor()
    {
        var runners = new ObservableCollection<Runner> { new("a", 1), new("b", 2) };
        var observer = new CollectionObserver();
        var all = observer.ObserveReadOnlyList(runners);
        var few = all.ObserveWhere(runner => runner.Minutes < 9);
        var names = all.ObserveToDictionary(runner => runner.Name!);
        var lookup = all.ObserveToLookup(runner => runner.Minutes);
        var objects = observer.ObserveReadOnlyList<object>(few);
        var others = observer.ObserveEnumerable<INotifyPropertyChanged>(few);
        var byName = observer.ObserveReadOnlyDictionary(names);
        var byMinutes = observer.ObserveReadOnlyDictionary(lookup);
        var pairs = observer.ObserveEnumerable(names);
        Assert.AreEqual(9, observer.QueriesHeld);
        foreach (var query in new IDisposable[] { all, few, names, lookup })
            query.Dispose();
        runners.Add(new("c", 3));
        runners[0].Minutes = 3;
        CollectionAssert.AreEqual(runners, objects.ToArray());
        CollectionAssert.AreEqual(runners, others.ToArray());
        Assert.HasCount(3, byName);
        Assert.AreEqual(3, pairs.Count);
        Assert.AreEqual(2, byMinutes[3].Count);
        foreach (var query in new IDisposable[] { objects, others, byName, byMinutes, pairs })
            query.Dispose();
        Assert.AreEqual(0, observer.QueriesHeld);
        Assert.IsFalse(runners.Any(runner => runner.IsHeard));
    }
}
