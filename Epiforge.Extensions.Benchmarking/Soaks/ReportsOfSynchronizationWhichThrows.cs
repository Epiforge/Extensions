namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

public partial class ReportsOfSynchronizationWhichThrows
{
    /// <summary>
    /// A query kept eventually consistent on a synchronization context which runs what is posted later, on several threads at once, delivers every change of its source once and in order (review of D, finding 6)
    /// </summary>
    [Soak]
    public void AnEventualContextWhichRunsWhatIsPostedOnSeveralThreadsDeliversEveryChangeInOrder()
    {
        var (collectionObserver, reports) = Observed();
        var source = new ObservableRangeCollection<int>();
        using var sourceQuery = collectionObserver.ObserveReadOnlyList(source);
        using var synchronized = sourceQuery.ObserveUsingSynchronizationContextEventually(new PoolContext());
        var heard = HeardAdded(synchronized);
        var expected = Enumerable.Range(0, 500).ToArray();
        foreach (var element in expected)
            source.Add(element);
        AssertEventually(() => { lock (heard) return heard.Count >= expected.Length; }, () => $"{heard.Count} of {expected.Length} changes were delivered; the reports were {Described(reports)}");
        lock (heard)
            CollectionAssert.AreEqual(expected, heard);
        CollectionAssert.AreEqual(expected, synchronized.ToArray());
        AssertNoReports(reports);
    }

    /// <summary>
    /// A query kept eventually consistent by a synchronization callback which runs the access method later, on several threads at once, delivers every change of its source once and in order (review of D, finding 7)
    /// </summary>
    [Soak]
    public void AnEventualCallbackWhichRunsTheAccessMethodLaterOnSeveralThreadsDeliversEveryChangeInOrder()
    {
        var (collectionObserver, reports) = Observed();
        var source = new ObservableRangeCollection<int>();
        using var sourceQuery = collectionObserver.ObserveReadOnlyList(source);
        using var synchronized = sourceQuery.ObserveUsingSynchronizationCallbackEventually(new object(), (collection, context, accessMethod, writeAccess) => ThreadPool.QueueUserWorkItem(_ => accessMethod()));
        var heard = HeardAdded(synchronized);
        var expected = Enumerable.Range(0, 500).ToArray();
        foreach (var element in expected)
            source.Add(element);
        AssertEventually(() => { lock (heard) return heard.Count >= expected.Length; }, () => $"{heard.Count} of {expected.Length} changes were delivered; the reports were {Described(reports)}");
        lock (heard)
            CollectionAssert.AreEqual(expected, heard);
        CollectionAssert.AreEqual(expected, synchronized.ToArray());
        AssertNoReports(reports);
    }
}
