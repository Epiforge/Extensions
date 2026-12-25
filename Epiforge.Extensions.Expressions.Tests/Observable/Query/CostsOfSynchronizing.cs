namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// What delivering a change through a consumer's synchronization, and reading what is kept there, cost a consumer which interrupts no thread
/// </summary>
[TestClass]
[DoNotParallelize]
public class CostsOfSynchronizing
{
    static readonly TimeSpan patience = TimeSpan.FromSeconds(30);

    static CollectionObserver Observer() =>
        new(new ExpressionObserver(new ExpressionObserverOptions()));

#if IS_NET_10_0_OR_GREATER
    const int warmUps = 2000;
    const int measured = 1000;

    static void AssertAllocatesAtMost(int ceiling, Action act)
    {
        for (var i = 0; i < warmUps; ++i)
            act();
        var least = long.MaxValue;
        for (var pass = 0; pass < 5; ++pass)
        {
            var before = GC.GetAllocatedBytesForCurrentThread();
            for (var i = 0; i < measured; ++i)
                act();
            least = Math.Min(least, GC.GetAllocatedBytesForCurrentThread() - before);
        }
        Assert.IsTrue(least <= (long)ceiling * measured, $"each allocated {least / (double)measured:F1} B, which is more than the {ceiling} B it may");
    }

    [TestMethod]
    public void AChangeDeliveredByASynchronizationCallbackAllocatesWithinItsCeiling()
    {
        var source = new ObservableRangeCollection<int>([1, 2, 3]);
        var access = new object();
        using var root = Observer().ObserveReadOnlyList(source);
        using var query = root.ObserveUsingSynchronizationCallback(access, (_, _, accessMethod, _) =>
        {
            lock (access)
                accessMethod();
        });
        var value = 0;
        AssertAllocatesAtMost(288, () => source[0] = ++value);
        Assert.AreEqual(value, query[0]);
    }

    [TestMethod]
    public void AChangeDeliveredEventuallyByASynchronizationCallbackAllocatesWithinItsCeiling()
    {
        var source = new ObservableRangeCollection<int>([1, 2, 3]);
        using var root = Observer().ObserveReadOnlyList(source);
        using var delivered = new SemaphoreSlim(0);
        var allocated = 0L;
        using var query = root.ObserveUsingSynchronizationCallbackEventually(delivered, (_, _, accessMethod, _) =>
        {
            var before = GC.GetAllocatedBytesForCurrentThread();
            accessMethod();
            allocated = GC.GetAllocatedBytesForCurrentThread() - before;
            delivered.Release();
        });
        var value = 0;
        long deliver()
        {
            source[0] = ++value;
            Assert.IsTrue(delivered.Wait(patience), "a change was never delivered");
            return allocated;
        }
        for (var i = 0; i < warmUps; ++i)
            deliver();
        var least = long.MaxValue;
        for (var pass = 0; pass < 5; ++pass)
        {
            var total = 0L;
            for (var i = 0; i < measured; ++i)
                total += deliver();
            least = Math.Min(least, total);
        }
        Assert.IsTrue(least <= 144L * measured, $"each allocated {least / (double)measured:F1} B, which is more than the 144 B it may");
    }

    [TestMethod]
    [DataRow("Count", 128)]
    [DataRow("an element", 96)]
    public void AReadOnTheContextAQueryIsKeptOnAllocatesWithinItsCeiling(string read, int ceiling)
    {
        var outer = SynchronizationContext.Current;
        var context = new SynchronizationContext();
        SynchronizationContext.SetSynchronizationContext(context);
        try
        {
            using var root = Observer().ObserveReadOnlyList(new ObservableRangeCollection<int>([1, 2, 3]));
            using var query = root.ObserveUsingSynchronizationContext(context);
            var total = 0;
            if (read == "Count")
                AssertAllocatesAtMost(ceiling, () => total += query.Count);
            else
                AssertAllocatesAtMost(ceiling, () => total += query[0]);
            Assert.AreNotEqual(0, total);
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(outer);
        }
    }
#endif
}
