namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// An element which occurs more than once, as the source it is in is reset: it arrives anew, as one occurring once does, so what nothing announces is read again for every occurrence of it
/// </summary>
[TestClass]
public class OccurrencesThroughAReset
{
    sealed class Unannounced
    {
        public int Factor = 1;
    }

    static string Held(IEnumerable<TestMatter> matters) =>
        string.Join(",", matters.Select(matter => matter.Name));

    static (IObservableQuery Query, Func<string> Held) Build(string kind, IObservableCollectionQuery<TestMatter> source, Unannounced unannounced)
    {
        switch (kind)
        {
            case "where":
                var filtered = source.ObserveWhere(matter => matter.Hours * unannounced.Factor > 2);
                return (filtered, () => Held(filtered));
            case "select":
                var projected = source.ObserveSelect(matter => matter.Hours * unannounced.Factor);
                return (projected, () => string.Join(",", projected));
            default:
                var ordered = source.ObserveOrderBy(matter => matter.Hours * unannounced.Factor);
                return (ordered, () => Held(ordered));
        }
    }

    [TestMethod]
    [DataRow("where", false, "b", "a,b,a", "b")]
    [DataRow("where", true, "b", "a,b,a", "b")]
    [DataRow("select", false, "1,3,1", "10,30,10", "0,30,0")]
    [DataRow("select", true, "1,3,1", "10,30,10", "0,30,0")]
    [DataRow("order by", false, "a,a,b", "a,a,b", "a,a,b")]
    [DataRow("order by", true, "a,a,b", "a,a,b", "a,a,b")]
    public void EachReadsWhatNothingAnnouncesAfresh(string kind, bool observesElementsDirectly, string before, string after, string changed)
    {
        var unannounced = new Unannounced();
        var a = new TestMatter("a", 1);
        var b = new TestMatter("b", 3);
        var source = new ObservableRangeCollection<TestMatter>([a, b, a]);
        var observer = ElementObservation.Observer(observesElementsDirectly);
        using (var sourceQuery = observer.ObserveReadOnlyList(source))
        {
            var (query, held) = Build(kind, sourceQuery, unannounced);
            using (query)
            {
                Assert.AreEqual(before, held());
                unannounced.Factor = 10;
                source.Reset([a, b, a]);
                Assert.AreEqual(after, held());
                a.Hours = 0;
                Assert.AreEqual(changed, held(), "a change after the reset was not followed for every occurrence");
                source.RemoveAt(0);
                source.Insert(0, a);
                unannounced.Factor = 1;
                source.Reset([a, b, a]);
                a.Hours = 1;
                Assert.AreEqual(before, held(), "a second reset did not read what nothing announces afresh");
            }
        }
        Assert.AreEqual(0, observer.CachedObservableQueries);
        Assert.AreEqual(0, observer.ExpressionObserver.CachedObservableExpressions, "an observation was left");
    }
}
