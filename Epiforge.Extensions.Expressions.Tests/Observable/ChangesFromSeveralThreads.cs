namespace Epiforge.Extensions.Expressions.Tests.Observable;

/// <summary>
/// Observations of an element which several threads change at once, which must hold what the element holds once nothing is changing
/// </summary>
/// <remarks>
/// The element stores its value and raises its event with nothing between, as a source which is not one of this library's may. Like the rows of <see cref="ConstructionDuringChange"/>, these cannot force the interleaving they are after and make the attempt many times, so a row which passes has not met the fault rather than proved its absence
/// </remarks>
[TestClass]
public class ChangesFromSeveralThreads
{
    static readonly TimeSpan duration = TimeSpan.FromSeconds(2);
    static readonly TimeSpan patience = TimeSpan.FromSeconds(10);

    /// <summary>
    /// An element which stores a value and then raises its event, with nothing to make the value visible to other threads before it does
    /// </summary>
    public sealed class Plain :
        INotifyPropertyChanged
    {
        static readonly PropertyChangedEventArgs changed = new(nameof(Value));

        int value;

        public int Value
        {
            get => value;
            set
            {
                this.value = value;
                PropertyChanged?.Invoke(this, changed);
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged;
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void AnObservationOfAnElementSeveralThreadsChangeHoldsWhatTheElementHolds(bool useDirectSubscription)
    {
        var elements = new Plain[2];
        for (var i = 0; i < elements.Length; ++i)
            elements[i] = new();
        var observer = ExpressionObserverHelpers.Create(useDirectSubscription);
        var observations = new IObservableExpression<Plain, int>[elements.Length];
        for (var i = 0; i < elements.Length; ++i)
            observations[i] = observer.Observe(plain => plain.Value, elements[i]);
        var stale = 0;
        var parked = 0;
        var pausing = false;
        var stop = false;
        Exception? thrown = null;
        using var resume = new ManualResetEventSlim(true);
        var writers = new Thread[4];
        for (var i = 0; i < writers.Length; ++i)
        {
            var seed = i;
            writers[i] = new Thread(() =>
            {
                try
                {
                    var random = new Random(seed);
                    while (!Volatile.Read(ref stop))
                    {
                        if (Volatile.Read(ref pausing))
                        {
                            Interlocked.Increment(ref parked);
                            resume.Wait();
                            Interlocked.Decrement(ref parked);
                            continue;
                        }
                        elements[random.Next(elements.Length)].Value = random.Next();
                    }
                }
                catch (Exception ex)
                {
                    thrown = ex;
                }
            })
            { IsBackground = true };
            writers[i].Start();
        }
        try
        {
            var deadline = Environment.TickCount64 + (long)duration.TotalMilliseconds;
            while (stale == 0 && Environment.TickCount64 < deadline)
            {
                Thread.SpinWait(20000);
                resume.Reset();
                Volatile.Write(ref pausing, true);
                if (!SpinWait.SpinUntil(() => Volatile.Read(ref parked) == writers.Length || thrown is not null, patience))
                    throw new TimeoutException("the threads changing the elements never stopped between changes");
                for (var i = 0; i < observations.Length; ++i)
                {
                    var (fault, value) = observations[i].Evaluation;
                    if (fault is not null || value != elements[i].Value)
                        ++stale;
                }
                Volatile.Write(ref pausing, false);
                resume.Set();
                if (!SpinWait.SpinUntil(() => Volatile.Read(ref parked) == 0 || thrown is not null, patience))
                    throw new TimeoutException("the threads changing the elements never went on");
            }
        }
        finally
        {
            Volatile.Write(ref stop, true);
            Volatile.Write(ref pausing, false);
            resume.Set();
            foreach (var writer in writers)
                writer.Join(patience);
        }
        foreach (var observation in observations)
            observation.Dispose();
        Assert.IsNull(thrown, "a thread changing the elements threw");
        Assert.AreEqual(0, stale, "an observation of an element several threads were changing held a value the element no longer had once nothing was changing");
        Assert.AreEqual(0, observer.CachedObservableExpressions);
    }
}
