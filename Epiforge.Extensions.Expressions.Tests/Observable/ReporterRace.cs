namespace Epiforge.Extensions.Expressions.Tests.Observable;

/// <summary>
/// What an observation was built for is found as ever while several threads add the first handlers of its disposal at once
/// </summary>
[TestClass]
public class ReporterRace
{
    sealed class Ranked :
        INotifyPropertyChanged
    {
        public int Rank =>
            1;

        public event PropertyChangedEventHandler? PropertyChanged
        {
            add { }
            remove { }
        }
    }

    /// <summary>
    /// Every handler added is told, and what the observation reports through is what it was built for, or itself where the consumer's own code built it
    /// </summary>
    [TestMethod]
    [Timeout(60000)]
    [DataRow(true)]
    [DataRow(false)]
    public void HandlersAddedAtOnceAreAllKeptAndTheReporterIsNeverLost(bool owned)
    {
        const int threads = 4, rounds = 20000;
        var observer = new ExpressionObserver(new ExpressionObserverOptions());
        var owner = new CollectionObserver(observer);
        var building = typeof(ExpressionObserver).Assembly.GetType("Epiforge.Extensions.Expressions.Observable.BuildingFor", true)!;
        var current = building.GetField("current", BindingFlags.NonPublic | BindingFlags.Static)!;
        var armed = building.GetField("armed", BindingFlags.NonPublic | BindingFlags.Static)!;
        var element = new Ranked();
        IObservableExpression<Ranked, int>? observation = null;
        Func<object?>? reporter = null;
        var calls = 0;
        var wrongReporter = 0;
        var wrongCalls = 0;
        using var start = new Barrier(threads + 1);
        using var end = new Barrier(threads + 1);
        var workers = Enumerable.Range(0, threads).Select(index => new Thread(() =>
        {
            for (var round = 0; round < rounds; ++round)
            {
                start.SignalAndWait();
                if (index % 2 == 0)
                    ((INotifyDisposed)observation!).Disposed += (_, _) => Interlocked.Increment(ref calls);
                else
                    ((INotifyDisposing)observation!).Disposing += (_, _) => Interlocked.Increment(ref calls);
                if (!ReferenceEquals(reporter!(), owned ? owner : observation))
                    Interlocked.Increment(ref wrongReporter);
                end.SignalAndWait();
            }
        })
        { IsBackground = true }).ToArray();
        foreach (var worker in workers)
            worker.Start();
        for (var round = 0; round < rounds; ++round)
        {
            if (owned)
            {
                current.SetValue(null, owner);
                armed.SetValue(null, true);
            }
            observation = observer.Observe((Ranked e) => e.Rank, element);
            current.SetValue(null, null);
            armed.SetValue(null, false);
            var made = observation;
            var get = made.GetType().GetProperty("HousekeepingReporter", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)!.GetMethod!;
            reporter = () => get.Invoke(made, null);
            if (!ReferenceEquals(reporter(), owned ? owner : observation))
                Interlocked.Increment(ref wrongReporter);
            calls = 0;
            start.SignalAndWait();
            end.SignalAndWait();
            observation.Dispose();
            if (calls != threads)
                ++wrongCalls;
        }
        Assert.AreEqual("0, 0", $"{wrongReporter}, {wrongCalls}", "rounds with a wrong reporter, and with a handler lost");
    }
}
