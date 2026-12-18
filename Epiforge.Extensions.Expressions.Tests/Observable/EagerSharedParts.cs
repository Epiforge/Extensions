namespace Epiforge.Extensions.Expressions.Tests.Observable;

/// <summary>
/// A part shared by every observation of a lambda, which an evaluation reaches only past an operand which can throw, is taken when the evaluation first reaches it, so that what it pins is what is current then
/// </summary>
[TestClass]
public class EagerSharedParts
{
    public sealed class Node :
        INotifyPropertyChanged
    {
        int rank;

        public int Rank
        {
            get => rank;
            set
            {
                rank = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Rank)));
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged;
    }

    /// <summary>
    /// A holder announcing nothing, so that what it holds is a value a part pins when it is taken
    /// </summary>
    public sealed class Holder
    {
        public Node? Held { get; set; }
    }

    public sealed class Subject :
        INotifyPropertyChanged
    {
        int score;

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

    /// <summary>
    /// An observation whose evaluation faults before a shared part, the value the part pins replaced during the fault, reads the part as it is when the evaluation first reaches it
    /// </summary>
    [TestMethod]
    public void ASharedPartPastAnOperandWhichCanThrowIsTakenWhenFirstReached()
    {
        var holder = new Holder { Held = new Node { Rank = 1 } };
        var subject = new Subject { Score = 0 };
        using var observation = ExpressionObserverHelpers.Create(true).Observe(s => 10 / s.Score + holder.Held!.Rank, subject);
        Assert.IsInstanceOfType<DivideByZeroException>(observation.Evaluation.Fault, "the first operand did not fault, so this row does not try what it is for");
        var replacement = new Node { Rank = 2 };
        holder.Held = replacement;
        subject.Score = 1;
        Assert.AreEqual(12, observation.Evaluation.Result, "the shared part was taken before the evaluation first reached it");
        replacement.Rank = 3;
        Assert.AreEqual(13, observation.Evaluation.Result, "a change of what the part pinned when first reached was not heard");
    }

    /// <summary>
    /// A query observing its elements itself, whose first arrival faults before a shared part, the value the part pins replaced before an arrival first reaches it, holds what the part gives as it is then
    /// </summary>
    [TestMethod]
    public void AQuerysSharedPartPastAnOperandWhichCanThrowIsTakenWhenFirstReached()
    {
        var holder = new Holder { Held = new Node { Rank = 1 } };
        var items = new ObservableRangeCollection<Subject>([new Subject { Score = 0 }]);
        using var source = new CollectionObserver(new ExpressionObserver(new ExpressionObserverOptions { ObservesElementsDirectly = true })).ObserveReadOnlyList(items);
        using var query = source.ObserveSelect(s => 10 / s.Score + holder.Held!.Rank);
        var replacement = new Node { Rank = 2 };
        holder.Held = replacement;
        items[0].Score = 1;
        Assert.AreEqual("12", string.Join(",", query), "the shared part was taken before an evaluation first reached it");
        replacement.Rank = 3;
        Assert.AreEqual("13", string.Join(",", query), "a change of what the part pinned when first reached was not heard");
    }
}
