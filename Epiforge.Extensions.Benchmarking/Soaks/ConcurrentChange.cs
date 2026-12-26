namespace Epiforge.Extensions.Expressions.Tests.Observable;

public partial class ConcurrentChange
{
    /// <summary>
    /// Observations sharing nodes, built and disposed of on many threads at once, leave nothing cached once all of them are disposed of
    /// </summary>
    /// <remarks>
    /// Nothing can force this interleaving: a release is lost only when two meet inside a disposal, and nothing public can hold one there. This runs enough of them that on 6.1.0 the loss was seen in every run
    /// </remarks>
    [Soak]
    public void ConcurrentReleasesOfSharedNodesAreNotLost()
    {
        var observer = ExpressionObserverHelpers.Create(false);
        Parallel.For(0, 64000, new ParallelOptions { MaxDegreeOfParallelism = 8 }, i =>
        {
            var source = new Gated(i);
            observer.Observe(() => source.Value == 3).Dispose();
        });
        Assert.AreEqual(0, observer.CachedObservableExpressions, "releases made at once by different observations of a shared node were lost");
    }
}
