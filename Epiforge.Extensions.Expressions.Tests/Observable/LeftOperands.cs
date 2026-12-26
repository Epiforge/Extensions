namespace Epiforge.Extensions.Expressions.Tests.Observable;

/// <summary>
/// What an observation evaluates again for a change of a member read only within an operand not always evaluated: nothing once its last evaluation left the operand, and again once an evaluation has entered it again
/// </summary>
[TestClass]
public class LeftOperands
{
    public sealed class Counted :
        INotifyPropertyChanged
    {
        int rank;
        int score;

        public int Rank
        {
            get
            {
                ++RankReads;
                return rank;
            }
            set
            {
                rank = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Rank)));
            }
        }

        public int RankReads { get; set; }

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

    [TestMethod]
    public void AChangeWithinAnOperandTheLastEvaluationLeftIsNotEvaluatedForAndOneWithinAnOperandEnteredAgainIs()
    {
        var observer = new ExpressionObserver(new ExpressionObserverOptions { UseObservationAcceleration = true });
        var subject = new Counted { Rank = 1, Score = 1 };
        using var observation = observer.ObserveWithoutOptimization(s => s.Rank > 0 && s.Score > 0, subject);
        Assert.AreEqual(0, observer.CachedObservableExpressions, "the fast path declined the lambda and fell back to the graph, which is not what this test measures");
        Assert.IsTrue(observation.Evaluation.Result);
        subject.Rank = 0;
        Assert.IsFalse(observation.Evaluation.Result);
        subject.RankReads = 0;
        subject.Score = 2;
        subject.Score = 3;
        subject.Score = 4;
        Assert.AreEqual(0, subject.RankReads, "the observation evaluated again for a change within an operand its last evaluation left");
        Assert.IsFalse(observation.Evaluation.Result);
        subject.Rank = 1;
        Assert.IsTrue(observation.Evaluation.Result);
        subject.RankReads = 0;
        subject.Score = 0;
        Assert.IsTrue(subject.RankReads > 0, "the observation did not evaluate again for a change within an operand its last evaluation entered");
        Assert.IsFalse(observation.Evaluation.Result);
        subject.RankReads = 0;
        subject.Score = 5;
        Assert.IsTrue(subject.RankReads > 0, "the observation did not evaluate again for a second change within an operand its last evaluation entered");
        Assert.IsTrue(observation.Evaluation.Result);
    }
}
