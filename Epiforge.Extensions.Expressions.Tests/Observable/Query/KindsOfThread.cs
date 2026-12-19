namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// Runs what a row does on a thread of the kind the row names, since the thread a row is run on is otherwise whichever the rows before it left, a thread of the pool once any of them awaited something
/// </summary>
static class KindsOfThread
{
    internal const string ItsOwn = "a thread of its own";
    internal const string ThePools = "a thread of the pool";

    static readonly TimeSpan patience = TimeSpan.FromMinutes(1);

    /// <summary>
    /// Does something on a thread of the kind specified, throwing what it throws
    /// </summary>
    internal static void Run(string kind, Action act)
    {
        ExceptionDispatchInfo? thrown = null;
        using var ended = new ManualResetEventSlim();
        void run()
        {
            try
            {
                Assert.AreEqual(kind == ThePools, Thread.CurrentThread.IsThreadPoolThread);
                act();
            }
            catch (Exception ex)
            {
                thrown = ExceptionDispatchInfo.Capture(ex);
            }
            ended.Set();
        }
        if (kind == ThePools)
            ThreadPool.UnsafeQueueUserWorkItem(_ => run(), null);
        else
            new Thread(run) { IsBackground = true }.Start();
        Assert.IsTrue(ended.Wait(patience), $"what was done on {kind} never ended");
        thrown?.Throw();
    }
}
