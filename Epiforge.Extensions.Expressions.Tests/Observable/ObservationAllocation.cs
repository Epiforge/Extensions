namespace Epiforge.Extensions.Expressions.Tests.Observable;

/// <summary>
/// What building one more observation of an expression allocates, which is what that observation holds for as long as it lives, held to a ceiling for each shape of expression so that it cannot grow unnoticed
/// </summary>
/// <remarks>
/// Every observation measured is of one object which two observations already watch, so that whatever is made once for an object and event exists before the measurement begins and an observation measured allocates only what is its own. Where the runtime cannot generate code an evaluation allocates as well, which is why each shape has a second ceiling
/// </remarks>
[TestClass]
public class ObservationAllocation
{
    const int observationCount = 1000;

    public sealed class Node :
        INotifyPropertyChanged
    {
        Node? next;
        int rank;
        int score;

        public Node? Next
        {
            get => next;
            set
            {
                next = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Next)));
            }
        }

        public int Rank
        {
            get => rank;
            set
            {
                rank = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Rank)));
            }
        }

        public int Score
        {
            get => score;
            set
            {
                score = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Score)));
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged;
    }

    static readonly PropertyChangedEventHandler evaluationChanged = (sender, e) => { };
    static readonly PropertyChangingEventHandler evaluationChanging = (sender, e) => { };

    static void AssertAnObservationAllocatesAtMost(Expression<Func<Node, bool>> lambda, int ceiling, int ceilingWithoutDynamicCode, bool handled = false)
    {
        var observer = new ExpressionObserver();
        var subject = new Node { Rank = 1, Score = 1, Next = new Node { Rank = 1 } };
        var observations = new IObservableExpression<Node, bool>[observationCount + 2];
        observations[0] = observer.ObserveWithoutOptimization(lambda, subject);
        observations[1] = observer.ObserveWithoutOptimization(lambda, subject);
        var allocatedBefore = GC.GetAllocatedBytesForCurrentThread();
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
        var allocated = (GC.GetAllocatedBytesForCurrentThread() - allocatedBefore) / (double)observationCount;
        var cachedObservableExpressions = observer.CachedObservableExpressions;
        for (var i = 0; i < observations.Length; ++i)
            observations[i].Dispose();
        Assert.AreEqual(0, cachedObservableExpressions, $"the fast path declined {lambda} and fell back to the graph, which is not what this test measures");
        var allowed = RuntimeFeature.IsDynamicCodeSupported ? ceiling : ceilingWithoutDynamicCode;
        Assert.IsTrue(allocated <= allowed, $"an observation of {lambda} allocated {allocated:F1} B, which is more than the {allowed} B it may");
    }

    [TestMethod]
    public void AnObservationOfAMemberAllocatesWithinItsCeiling() =>
        AssertAnObservationAllocatesAtMost(s => s.Rank > 0, 288, 336);

    [TestMethod]
    public void AnObservationOfADeferredOperandAllocatesWithinItsCeiling() =>
        AssertAnObservationAllocatesAtMost(s => s.Rank > 0 && s.Score > 0, 416, 536);

    [TestMethod]
    public void AnObservationOfAChainAllocatesWithinItsCeiling() =>
        AssertAnObservationAllocatesAtMost(s => s.Next!.Rank > 0, 424, 496);

    [TestMethod]
    public void AnObservationOfAChainAndADeferredOperandAllocatesWithinItsCeiling() =>
        AssertAnObservationAllocatesAtMost(s => s.Next!.Rank > 0 && s.Score > 0, 512, 632);

#if IS_NET_10_0_OR_GREATER
    [TestMethod]
    public void AnObservationWithOneHandlerOfEachEventAllocatesWithinItsCeiling() =>
        AssertAnObservationAllocatesAtMost(s => s.Rank > 0, 289, 337, true);
#endif
}
