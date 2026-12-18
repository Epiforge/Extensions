namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// An element whose getter changes the element's own member as a change of what the lambda shares evaluates it asks for its evaluation again, and only the result it settles on is committed and announced, never the one it already knows is stale
/// </summary>
[TestClass]
public class SelfAskedRoundsUnannounced
{
    [TestMethod]
    [DataRow("where", "")]
    [DataRow("select", "Replace [0]>[-5] Replace [1]>[95]")]
    public void AGettersChangeOfItsOwnElementAsTheSharedValueChangesAnnouncesOnlyTheSettledResult(string kind, string expected)
    {
        var shared = new ElementChangeClaims.Claimed(0);
        var e0 = new SharedChangeHolds.Paced("e0", 0);
        var e1 = new SharedChangeHolds.Paced("e1", 1);
        var source = new ObservableRangeCollection<SharedChangeHolds.Paced>([e0, e1]);
        using var sourceQuery = ElementObservation.Observer(true).ObserveReadOnlyList(source);
        var log = new List<string>();
        IDisposable query;
        if (kind == "select")
        {
            var projection = sourceQuery.ObserveSelect(paced => paced.Rank - shared.Rank);
            projection.CollectionChanged += (_, e) => log.Add($"{e.Action} [{string.Join(",", e.OldItems?.Cast<int>() ?? [])}]>[{string.Join(",", e.NewItems?.Cast<int>() ?? [])}]");
            query = projection;
        }
        else
        {
            var filter = sourceQuery.ObserveWhere(paced => paced.Rank > shared.Rank);
            filter.CollectionChanged += (_, e) => log.Add($"{e.Action} [{string.Join(",", e.OldItems?.Cast<SharedChangeHolds.Paced>().Select(paced => paced.Label) ?? [])}]>[{string.Join(",", e.NewItems?.Cast<SharedChangeHolds.Paced>().Select(paced => paced.Label) ?? [])}]");
            query = filter;
        }
        using (query)
        {
            ElementObservation.AssertObserves(query, true);
            e1.OnNextRankRead(() => e1.Rank = 100);
            shared.Rank = 5;
            Assert.AreEqual(expected, string.Join(" ", log), "a result the evaluation already knew to be stale was announced");
        }
    }
}
