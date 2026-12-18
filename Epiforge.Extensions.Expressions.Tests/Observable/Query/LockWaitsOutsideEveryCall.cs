namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// A wait for a lock of the library which goes on past an interrupt, made by a thread inside no call into the library, as a getter of an observer's does
/// </summary>
[TestClass]
public class LockWaitsOutsideEveryCall
{
    /// <summary>
    /// A thread whose interrupt is pending waits, for a second, for a cache lock of an observer another thread holds, through a getter of the observer's which waits past interrupts: the interrupt is met a few times rather than again and again while the lock is held, the getter returns, and the thread meets the interrupt once after it
    /// </summary>
    [TestMethod]
    public void AnInterruptedThreadWaitingForALockOutsideEveryCallMeetsItOnceAfterTheWait()
    {
        var expressionObserver = new ExpressionObserver(new ExpressionObserverOptions());
        var held = typeof(ExpressionObserver).GetField("cachedObservableBinaryExpressionsAccess", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(expressionObserver)!;
        Thread? waiter = null;
        var met = 0;
        void count(object? sender, FirstChanceExceptionEventArgs e)
        {
            if (Thread.CurrentThread == waiter && e.Exception is ThreadInterruptedException)
                Interlocked.Increment(ref met);
        }
        using var holding = new ManualResetEventSlim();
        var holder = new Thread(() =>
        {
#if IS_NET_9_0_OR_GREATER
            if (held is Lock heldLock)
            {
                using (heldLock.EnterScope())
                {
                    holding.Set();
                    Thread.Sleep(1000);
                }
                return;
            }
#endif
            lock (held)
            {
                holding.Set();
                Thread.Sleep(1000);
            }
        });
        AppDomain.CurrentDomain.FirstChanceException += count;
        try
        {
            holder.Start();
            holding.Wait();
            string? outcome = null;
            var interruptedAfter = false;
            var thread = new Thread(() =>
            {
                waiter = Thread.CurrentThread;
                Thread.CurrentThread.Interrupt();
                try
                {
                    outcome = $"returned {expressionObserver.CachedObservableExpressions}";
                }
                catch (Exception ex)
                {
                    outcome = $"threw {ex}";
                }
                try
                {
                    Thread.Sleep(0);
                }
                catch (ThreadInterruptedException)
                {
                    interruptedAfter = true;
                }
            });
            thread.Start();
            Assert.IsTrue(thread.Join(10000), "the getter never returned");
            holder.Join();
            Assert.AreEqual("returned 0", outcome);
            Assert.IsTrue(interruptedAfter, "the thread did not meet its interrupt after the wait");
            Assert.IsTrue(Volatile.Read(ref met) <= 4, $"the waiting thread met the interrupt {met} times while it waited");
        }
        finally
        {
            AppDomain.CurrentDomain.FirstChanceException -= count;
        }
    }
}
