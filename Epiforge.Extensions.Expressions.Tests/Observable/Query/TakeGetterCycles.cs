namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// A filter or a projection given a change of what its lambda shares during which getters change elements in a cycle, each change reaching an element whose evaluation again changes the next, whether it observes its elements itself or builds an observation of each
/// </summary>
[TestClass]
public class TakeGetterCycles
{
    [TestMethod]
    [DataRow(false, true)]
    [DataRow(false, false)]
    [DataRow(true, true)]
    [DataRow(true, false)]
    public void AGetterCycleThroughTwoPendingPlacesEndsAsTheSourceIs(bool select, bool observesElementsDirectly)
    {
        var shared = new ElementChangeClaims.Claimed(0);
        var k = new SharedChangeRuns.EchoingPartnered(5);
        var j = new SharedChangeRuns.EchoingPartnered(5);
        var i = new SharedChangeRuns.EchoingPartnered(5);
        var labels = new Dictionary<SharedChangeRuns.EchoingPartnered, string> { [k] = "k", [j] = "j", [i] = "i" };
        var source = new ObservableRangeCollection<SharedChangeRuns.EchoingPartnered>(new[] { k, j, i });
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        IDisposable query;
        Func<string> holds;
        Func<string> expected;
        if (select)
        {
            var projection = sourceQuery.ObserveSelect(element => element.Other + element.Rank - shared.Rank);
            ElementObservation.AssertObserves(projection, observesElementsDirectly);
            query = projection;
            holds = () => string.Join(",", projection);
            expected = () => string.Join(",", source.Select(element => element.Other + element.Rank - shared.Rank));
        }
        else
        {
            var filter = sourceQuery.ObserveWhere(element => element.Other + element.Rank > shared.Rank);
            ElementObservation.AssertObserves(filter, observesElementsDirectly);
            query = filter;
            holds = () => string.Join(",", filter.Select(element => labels[element]));
            expected = () => string.Join(",", source.Where(element => element.Other + element.Rank > shared.Rank).Select(element => labels[element]));
        }
        using (query)
        {
            i.OnNextRankRead(() =>
            {
                k.OnNextRankRead(() => j.Rank = 8);
                j.OnNextRankRead(() => k.Other = -10);
                k.Rank = 9;
            });
            shared.Rank = 6;
            Assert.AreEqual(expected(), holds(), "the query does not hold what its source does once getters changed its elements in a cycle during a change of what its lambda shares");
        }
    }
}
