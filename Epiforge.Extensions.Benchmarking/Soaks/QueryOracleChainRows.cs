namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

public partial class QueryOracleChainRows
{
    static readonly int[] threadedSeeds = [.. Enumerable.Range(1, 200)];

    const int writers = 3;

    /// <summary>
    /// Plays of several writers on threads of their own, judged once all have finished while a reader reads every query, on each subject
    /// </summary>
    [Soak]
    [Timeout(600000)]
    [DataRow(false)]
    [DataRow(true)]
    public void WritersOnThreadsOfTheirOwnFindNothingWrong(bool observesElementsDirectly)
    {
        var overlapping = 0;
        var passes = 0;
        foreach (var seed in threadedSeeds)
        {
            var plan = OracleChains.MakePlan(seed, writers);
            var verdict = OracleChains.Play(plan, observesElementsDirectly);
            Assert.IsTrue(verdict.Failures.Count == 0 && verdict.Thrown.Count == 0, $"{plan.Describe()}: {verdict}");
            if (OracleChains.WritersAtOnce(verdict) > 1)
                ++overlapping;
            passes += OracleChains.ReaderPasses(verdict);
        }
        Assert.IsTrue(overlapping > 0, "no play had two writers making a change at once");
        Assert.IsTrue(passes > 0, "the reader never read while the writers ran");
    }
}
