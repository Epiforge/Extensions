namespace Epiforge.Extensions.Expressions.Tests.Observable;

public partial class SharedSubexpressions
{
    /// <summary>
    /// Observations of one lambda built on many threads at once read one window, leave nothing behind of any window built for one of them and then given up for another thread's, and release it with the last of them
    /// </summary>
    [Soak]
    [DataRow(false)]
    [DataRow(true)]
    public void ObservationsBuiltOnManyThreadsShareTheWindowAndReleaseIt(bool useDirectSubscription)
    {
        var clock = new Clock();
        var calls = new Calls();
        var observer = ExpressionObserverHelpers.Create(useDirectSubscription);
        var predicate = ComposedPredicate(clock, calls);
        var slices = SlicesOverDays(64);
        var observations = new IObservableExpression<Slice, bool>[slices.Length];
        Parallel.For(0, slices.Length, new ParallelOptions { MaxDegreeOfParallelism = 8 }, i => observations[i] = observer.Observe(predicate, slices[i]));
        try
        {
            Assert.AreEqual(1, clock.Handlers, "the clock was not attached to exactly once");
            clock.Now = clock.Now.AddDays(1);
            AssertFollowTheClock(observations, clock);
        }
        finally
        {
            Parallel.For(0, observations.Length, new ParallelOptions { MaxDegreeOfParallelism = 8 }, i => observations[i].Dispose());
        }
        Assert.AreEqual(0, clock.Handlers, "a window outlived the observations reading it");
    }
}
