namespace Epiforge.Extensions.Expressions.Tests.Observable;

public partial class DisposedObservationsAreNotKeptByOthers
{
    /// <summary>
    /// Observations come to an object and leave it on several threads while others change it, the first to listen among those leaving, and every one told is there to be told, nothing is thrown or reported, and one which stays holds the last change
    /// </summary>
    [Soak, Timeout(120000)]
    public void ObservationsLeaveAnObjectWhileOtherThreadsChangeIt()
    {
        var observer = ExpressionObserverHelpers.Create(false, new ExpressionObserverOptions { IsThreadSafe = true });
        var faults = new ConcurrentQueue<Exception>();
        observer.UnhandledException += (_, e) =>
        {
            faults.Enqueue(e.Exception);
            e.Handled = true;
        };
        var toldOfNothing = 0;
        notifyingSeam.SetValue(null, (Action<object>)(node =>
        {
            if (node is null)
                Interlocked.Increment(ref toldOfNothing);
        }));
        for (var round = 0; round < 300; ++round)
        {
            var model = new Model();
            var first = observer.Observe(x => x.Size, model);
            using var staying = observer.Observe(x => x.Size + 1, model);
            using var beginning = new Barrier(4);
            void Play(Action<int> act)
            {
                beginning.SignalAndWait();
                try
                {
                    for (var i = 1; i <= 40; ++i)
                        act(i);
                }
                catch (Exception ex)
                {
                    faults.Enqueue(ex);
                }
            }
            var threads = new[]
            {
                new Thread(() => Play(i => model.Size = i)),
                new Thread(() => Play(_ => model.Big = null)),
                new Thread(() => Play(i =>
                {
                    if (i == 3)
                        first.Dispose();
                    observer.Observe(x => x.Size + 2, model).Dispose();
                })),
                new Thread(() => Play(_ => observer.Observe(x => x.Size + 3, model).Dispose()))
            };
            foreach (var thread in threads)
                thread.Start();
            foreach (var thread in threads)
                thread.Join();
            Assert.AreEqual(41, staying.Evaluation.Result);
        }
        Assert.AreEqual("", string.Join(Environment.NewLine, faults));
        Assert.AreEqual(0, toldOfNothing);
    }
}
