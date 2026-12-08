namespace Epiforge.Extensions.Expressions.Tests.Observable;

/// <summary>
/// Observations built on one thread while another changes what they read, which must hold what their sources hold once nothing is changing
/// </summary>
/// <remarks>
/// Unlike the rows of <see cref="ConcurrentChange"/>, these cannot force the interleaving they are after, since it lies between a store and the read which follows it on one thread. They make the attempt many times, and a row which passes has not met the fault rather than proved its absence
/// </remarks>
[TestClass]
public class ConstructionDuringChange
{
    static readonly TimeSpan duration = TimeSpan.FromSeconds(2);
    static readonly TimeSpan patience = TimeSpan.FromSeconds(10);
    const int rounds = 4000;

    /// <summary>
    /// An element whose property is read with nothing between the call and the field, so that a read made on subscribing comes as soon after the subscription as one can
    /// </summary>
    public sealed class Ranked :
        PropertyChangeNotifier
    {
        int rank;

        public int Rank
        {
            get => rank;
            set => SetBackedProperty(ref rank, in value);
        }
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void AnObservationBuiltWhileItsSourceChangesHoldsWhatItsSourceHolds(bool useDirectSubscription)
    {
        var elements = new Ranked[256];
        for (var i = 0; i < elements.Length; ++i)
            elements[i] = new();
        var observer = ExpressionObserverHelpers.Create(useDirectSubscription);
        var observations = new IObservableExpression<Ranked, int>[64];
        var stale = 0;
        var parked = 0;
        var pausing = false;
        var stop = false;
        Exception? thrown = null;
        using var resume = new ManualResetEventSlim(true);
        var writers = new Thread[3];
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
                        elements[random.Next(elements.Length)].Rank = random.Next();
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
        var builderRandom = new Random(writers.Length);
        try
        {
            var deadline = Environment.TickCount64 + (long)duration.TotalMilliseconds;
            for (var round = 0; round < rounds && stale == 0 && Environment.TickCount64 < deadline; ++round)
            {
                for (var i = 0; i < observations.Length; ++i)
                    observations[i] = observer.Observe(ranked => ranked.Rank, elements[builderRandom.Next(elements.Length)]);
                resume.Reset();
                Volatile.Write(ref pausing, true);
                if (!SpinWait.SpinUntil(() => Volatile.Read(ref parked) == writers.Length || thrown is not null, patience))
                    throw new TimeoutException("the threads changing the elements never stopped between changes");
                for (var i = 0; i < observations.Length; ++i)
                {
                    var (fault, rank) = observations[i].Evaluation;
                    if (fault is not null || rank != observations[i].Argument.Rank)
                        ++stale;
                    observations[i].Dispose();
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
        Assert.IsNull(thrown, "a thread changing the elements threw");
        Assert.AreEqual(0, stale, "an observation built while its source changed held a rank its source no longer had once nothing was changing");
        Assert.AreEqual(0, observer.CachedObservableExpressions);
    }
}
