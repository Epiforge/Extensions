namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

public partial class CrossQueryDeadlocks
{
    /// <summary>
    /// Threads changing elements of one filter whose handler holds its change lock a while, so that each waits for the others long enough to be entered in the table, with no cycle among them: nothing is reported
    /// </summary>
    [Soak]
    [DataRow(false)]
    [DataRow(true)]
    public void WritersWaitingLongForOneChangeLockAreNotReported(bool observesElementsDirectly)
    {
        var log = new DeadlockLog();
        var observer = CreateObserver(log, observesElementsDirectly);
        var items = Enumerable.Range(0, 16).Select(i => new Item($"i{i}")).ToList();
        var source = new NamedSource("source one");
        foreach (var item in items)
            source.Add(item);
        using var sourceQuery = observer.ObserveReadOnlyList(source);
        using var query = sourceQuery.ObserveWhere(e => e.Rank > 0);
        query.CollectionChanged += (_, _) => Thread.Sleep(30);
        var writers = Enumerable.Range(0, 4).Select(writer => (Action)(() =>
        {
            for (var change = 0; change < 8; ++change)
            {
                var item = items[writer * 4 + change % 4];
                item.Rank = 1 - item.Rank;
            }
        }));
        var run = RunMembers(log, false, 0, [.. writers]);
        Assert.AreEqual(0, run.Interrupts);
        Assert.IsFalse(run.Reported);
        Assert.IsTrue(run.AllJoined);
        Assert.IsTrue(Array.TrueForAll(run.Thrown, thrown => thrown is null));
        CollectionAssert.AreEquivalent(source.Where(e => e.Rank > 0).ToList(), query.ToList());
    }
}
