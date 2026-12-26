namespace Epiforge.Extensions.Expressions.Tests.Observable;

using Node = ObservationAllocation.Node;

/// <summary>
/// An observation holds nothing for what few observations need, the arguments it was made with, handlers of its disposal and values to be made again, and has each of them all the same once it is needed, in whatever order and on whatever thread that comes about
/// </summary>
[TestClass]
public partial class WhatFewObservationsNeed
{
    const int observationCount = 1000;

    public sealed class Bag :
        ObservableCollection<int>
    {
    }

    public sealed class Tally(Bag bag) :
        IDisposable
    {
        public int Total { get; } = bag.Sum();

        public void Dispose()
        {
        }
    }

    static readonly PropertyChangedEventHandler evaluationChanged = (sender, e) => { };
    static readonly PropertyChangingEventHandler evaluationChanging = (sender, e) => { };

    static Expression<Func<Node, bool>> Shape(string shape) =>
        shape switch
        {
            "deferred operand" => node => node.Rank > 0 && node.Score > 0,
            "chain" => node => node.Next!.Rank > 0,
            "chain and deferred operand" => node => node.Next!.Rank > 0 && node.Score > 0,
            _ => node => node.Rank > 0
        };

    [TestMethod]
    [DataRow("member", 264, 312)]
    [DataRow("deferred operand", 384, 504)]
    [DataRow("chain", 392, 464)]
    [DataRow("chain and deferred operand", 472, 592)]
#if IS_NET_10_0_OR_GREATER
    [DataRow("member with handlers", 272, 320)]
#endif
    public void AnObservationHoldsNothingForWhatFewNeed(string shape, int ceiling, int ceilingWithoutDynamicCode)
    {
        var observer = new ExpressionObserver();
        var subject = new Node { Rank = 1, Score = 1, Next = new Node { Rank = 1 } };
        var lambda = Shape(shape);
        var handled = shape == "member with handlers";
        var observations = new IObservableExpression<Node, bool>[observationCount + 2];
        observations[0] = observer.ObserveWithoutOptimization(lambda, subject);
        observations[1] = observer.ObserveWithoutOptimization(lambda, subject);
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 2; i < observations.Length; ++i)
        {
            var observation = observer.ObserveWithoutOptimization(lambda, subject);
            if (handled)
            {
                observation.PropertyChanging += evaluationChanging;
                observation.PropertyChanged += evaluationChanged;
            }
            observations[i] = observation;
        }
        var allocated = (GC.GetAllocatedBytesForCurrentThread() - before) / (double)observationCount;
        Assert.AreEqual(0, observer.CachedObservableExpressions, "the graph observed it, so this measures nothing");
        foreach (var observation in observations)
            observation.Dispose();
        Console.WriteLine($"{shape}: {allocated:0.0} B");
        var allowed = RuntimeFeature.IsDynamicCodeSupported ? ceiling : ceilingWithoutDynamicCode;
        Assert.IsTrue(allocated <= allowed, $"an observation of a {shape} allocated {allocated:0.0} B, more than the {allowed} B it may");
    }

    static ExpressionObserver TallyingObserver()
    {
        var options = new ExpressionObserverOptions();
        options.AddConstructedTypeDisposal(typeof(Tally), typeof(Bag));
        return new(options);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void WhateverIsNeededFirstTheRestIsHadOnceNeeded(bool changesFirst)
    {
        var observer = TallyingObserver();
        var bag = new Bag { 1 };
        var observation = observer.ObserveWithoutOptimization((Bag given) => new Tally(given).Total, bag);
        Assert.AreEqual(0, observer.CachedObservableExpressions, "the graph observed it, so this tries nothing");
        var told = new List<string>();
        if (changesFirst)
        {
            bag.Add(2);
            Assert.AreEqual(3, observation.Evaluation.Result);
        }
        var arguments = observation.Arguments;
        CollectionAssert.AreEqual(new object?[] { bag }, arguments.ToArray());
        observation.Disposing += (sender, e) => told.Add("disposing");
        observation.Disposed += (sender, e) => told.Add("disposed");
        bag.Add(4);
        Assert.AreEqual(bag.Sum(), observation.Evaluation.Result);
        Assert.AreSame(arguments, observation.Arguments);
        observation.Dispose();
        CollectionAssert.AreEqual(new[] { "disposing", "disposed" }, told);
        Assert.AreSame(arguments, observation.Arguments);
    }
}
