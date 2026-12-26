namespace Epiforge.Extensions.Expressions.Tests.Observable;

public partial class WhatFewObservationsNeed
{
    static readonly TimeSpan bound = TimeSpan.FromSeconds(60);

    [Soak]
    public void WhatTwoThreadsNeedFirstAtOnceIsKeptForBoth()
    {
        const int rounds = 20_000;
        var observer = TallyingObserver();
        IObservableExpression<Bag, int>? observation = null;
        var disposals = 0;
        using var barrier = new Barrier(2);
        Exception? thrown = null;
        var other = new Thread(() =>
        {
            try
            {
                for (var round = 0; round < rounds; ++round)
                {
                    if (!barrier.SignalAndWait(bound))
                        throw new TimeoutException("the changing thread did not arrive");
                    var current = Volatile.Read(ref observation)!;
                    current.Disposing += (sender, e) => ++disposals;
                    _ = current.Arguments;
                    if (!barrier.SignalAndWait(bound))
                        throw new TimeoutException("the changing thread did not finish");
                }
            }
            catch (Exception ex)
            {
                thrown = ex;
            }
        })
        { IsBackground = true };
        other.Start();
        for (var round = 0; round < rounds; ++round)
        {
            var bag = new Bag { 1 };
            using var current = observer.ObserveWithoutOptimization((Bag given) => new Tally(given).Total, bag);
            Volatile.Write(ref observation, current);
            Assert.IsTrue(barrier.SignalAndWait(bound), $"the other thread did not arrive: {thrown}");
            bag.Add(2);
            Assert.AreEqual(3, current.Evaluation.Result, $"in round {round} the value was not made again");
            Assert.IsTrue(barrier.SignalAndWait(bound), $"the other thread did not finish: {thrown}");
        }
        Assert.IsTrue(other.Join(bound));
        Assert.IsNull(thrown);
        Assert.AreEqual(rounds, disposals);
    }
}
