namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

public partial class ChildQueryCaches
{
    [Soak]
    public void ConcurrentObservationsOfOneParent()
    {
        var collectionObserver = CollectionObserverHelpers.Create();
        using var second = collectionObserver.ObserveReadOnlyList(new ObservableRangeCollection<int>([6, 7]));
        using var sourceQuery = collectionObserver.ObserveReadOnlyList(new ObservableRangeCollection<int>(Enumerable.Range(1, 5)));
        Func<IDisposable>[] observations =
        [
            () => sourceQuery.ObserveAny(),
            () => sourceQuery.ObserveConcat(second),
            () => sourceQuery.ObserveCount(),
            () => sourceQuery.ObserveFirst(),
            () => sourceQuery.ObserveGroupBy(n => n % 2),
            () => sourceQuery.ObserveOrderBy(n => n),
            () => sourceQuery.ObserveSelect(n => n * 2),
            () => sourceQuery.ObserveSelectMany(n => new[] { n, n }),
            () => sourceQuery.ObserveSlice(1..3),
            () => sourceQuery.ObserveWhere(n => n > 2)
        ];
        Parallel.For(0, 2000, new ParallelOptions { MaxDegreeOfParallelism = 8 }, i =>
        {
            using var observation = observations[i % observations.Length]();
        });
        Assert.AreEqual(0, sourceQuery.CachedObservableQueries);
    }
}
