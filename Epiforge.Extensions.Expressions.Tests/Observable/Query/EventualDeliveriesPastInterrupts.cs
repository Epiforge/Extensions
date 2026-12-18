namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// The thread of the pool which delivers to a query kept eventually consistent, interrupted as it delivers, with changes pending or while the pool is busy
/// </summary>
[TestClass]
[DoNotParallelize]
public class EventualDeliveriesPastInterrupts
{
    [TestMethod]
    public void AnInterruptAsTheRootIsWaitedForLeavesNothingUndeliveredAndIsReportedOnce()
    {
        var reports = new ConcurrentQueue<string>();
        var observer = CollectionObserverHelpers.Create();
        observer.UnhandledException += (_, e) =>
        {
            e.Handled = true;
            reports.Enqueue($"{e.Kind} {e.Exception.GetType().Name}");
        };
        var source = new ObservableRangeCollection<int>([0]);
        using var root = observer.ObserveReadOnlyList(source);
        var access = new object();
        using var query = root.ObserveUsingSyncRootEventually(access);
        using var inHandler = new ManualResetEventSlim();
        using var interrupted = new ManualResetEventSlim();
        using var isHeld = new ManualResetEventSlim();
        using var letGo = new ManualResetEventSlim();
        Thread? delivering = null;
        var first = true;
        query.CollectionChanged += (_, _) =>
        {
            if (!first)
                return;
            first = false;
            delivering = Thread.CurrentThread;
            inHandler.Set();
            interrupted.Wait();
        };
        source.Add(1);
        Assert.IsTrue(inHandler.Wait(5000), "nothing was delivered");
        for (var i = 2; i < 100; ++i)
            source.Add(i);
        var holder = new Thread(() =>
        {
            lock (access)
            {
                isHeld.Set();
                letGo.Wait(5000);
            }
        }) { IsBackground = true };
        holder.Start();
        Thread.Sleep(50);
        delivering!.Interrupt();
        interrupted.Set();
        Assert.IsTrue(isHeld.Wait(5000), "the root was never held");
        Thread.Sleep(200);
        letGo.Set();
        holder.Join();
        int count()
        {
            lock (access)
                return query.Count;
        }
        Assert.IsTrue(SpinWait.SpinUntil(() => count() == 100, 5000), $"the query holds {count()} of 100 with nothing changed since");
        SpinWait.SpinUntil(() => !reports.IsEmpty, 5000);
        Thread.Sleep(200);
        Assert.AreEqual($"{ObserverFaultKind.Interrupt} {nameof(InvalidOperationException)}", string.Join(", ", reports));
    }

    /// <summary>
    /// A synchronization callback interrupted on the thread of the pool running it, again and again while the pool is busy, leaves no interrupt behind on that thread for the pool's own waits to meet, which would end the process, each interrupt being reported once, and the query is a copy of its source each time
    /// </summary>
    [TestMethod]
    public void InterruptsOfACallbackOnThePoolLeaveNothingForThePoolToMeet()
    {
        var reports = new ConcurrentQueue<string>();
        var observer = CollectionObserverHelpers.Create();
        observer.UnhandledException += (_, e) =>
        {
            e.Handled = true;
            reports.Enqueue($"{e.Kind} {e.Exception.GetType().Name}");
        };
        var busy = true;
        void keepBusy(int depth)
        {
            if (!Volatile.Read(ref busy))
                return;
            Thread.SpinWait(20);
            ThreadPool.UnsafeQueueUserWorkItem(keepBusy, depth, depth % 2 == 0);
        }
        for (var i = 0; i < 24; ++i)
            keepBusy(i);
        try
        {
            for (var play = 0; play < 400; ++play)
            {
                using var waiting = new ManualResetEventSlim();
                Thread? pool = null;
                var access = new object();
                var source = new ObservableRangeCollection<int>([0]);
                using var root = observer.ObserveReadOnlyList(source);
                using var query = root.ObserveUsingSynchronizationCallbackEventually(new object(), (_, _, accessMethod, _) =>
                {
                    if (Interlocked.Exchange(ref pool, Thread.CurrentThread) is null)
                    {
                        waiting.Set();
                        Thread.Sleep(2000);
                    }
                    lock (access)
                        accessMethod();
                });
                source.Add(1);
                Assert.IsTrue(waiting.Wait(5000), $"nothing was delivered in play {play}");
                pool!.Interrupt();
                int count()
                {
                    lock (access)
                        return query.Count;
                }
                Assert.IsTrue(SpinWait.SpinUntil(() => count() == 2, 5000), $"the query holds {count()} of 2 in play {play}");
            }
        }
        finally
        {
            Volatile.Write(ref busy, false);
        }
        SpinWait.SpinUntil(() => reports.Count >= 400, 5000);
        Thread.Sleep(200);
        Assert.AreEqual(400, reports.Count, string.Join(", ", reports));
        Assert.IsTrue(reports.All(report => report == $"{ObserverFaultKind.Interrupt} {nameof(InvalidOperationException)}"), string.Join(", ", reports));
    }

    /// <summary>
    /// A synchronization callback which throws an interrupt each time it is called, though no thread was interrupted, is reported after so many tries in a row rather than tried again for good, and is called no more once the query is disposed of
    /// </summary>
    [TestMethod]
    public void ACallbackWhichAlwaysThrowsAnInterruptIsReportedRatherThanTriedForGood()
    {
        var reports = new ConcurrentQueue<ObserverFaultKind>();
        var observer = CollectionObserverHelpers.Create();
        observer.UnhandledException += (_, e) =>
        {
            e.Handled = true;
            reports.Enqueue(e.Kind);
        };
        var source = new ObservableRangeCollection<int>([0]);
        using var root = observer.ObserveReadOnlyList(source);
        var calls = 0;
        var query = root.ObserveUsingSynchronizationCallbackEventually(new object(), (_, _, _, _) =>
        {
            Interlocked.Increment(ref calls);
            throw new ThreadInterruptedException("the consumer's own");
        });
        source.Add(1);
        Assert.IsTrue(SpinWait.SpinUntil(() => !reports.IsEmpty, 5000), $"nothing was reported after {Volatile.Read(ref calls)} calls");
        Thread.Sleep(200);
        var settled = Volatile.Read(ref calls);
        Thread.Sleep(200);
        Assert.AreEqual(settled, Volatile.Read(ref calls), "the callback is still being called with nothing changed");
        query.Dispose();
    }
}
