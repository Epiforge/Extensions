namespace Epiforge.Extensions.Expressions.Tests.Observable;

/// <summary>
/// A link an evaluation leaves unreached because an operand before it faulted keeps what it is attached to and is not read again, so that the evaluation which first reaches it again reads what it leads to then
/// </summary>
[TestClass]
public class LinksPastAFault
{
    public sealed class Node :
        INotifyPropertyChanged
    {
        Node? next;
        int rank;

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

        public event PropertyChangedEventHandler? PropertyChanged;
    }

    /// <summary>
    /// A holder announcing nothing, so that what it holds is a value the observation pins when its evaluation first reaches it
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
    /// What a captured holder announcing nothing holds, replaced while an operand before it faults, is pinned as it is when the evaluation first reaches it, and a change of what it leads to is heard
    /// </summary>
    [TestMethod]
    [DataRow(false, IgnoreMessage = "waits for the release in which the graph reads each operand as the evaluation reaches it, rather than keep what it read before an earlier operand faulted")]
    [DataRow(true)]
    public void AValueReplacedWhileAnEarlierOperandFaultsIsPinnedWhenFirstReached(bool useDirectSubscription)
    {
        var holder = new Holder { Held = new Node { Next = new Node { Rank = 1 } } };
        var subject = new Subject { Score = 0 };
        using var observation = ExpressionObserverHelpers.Create(useDirectSubscription).Observe(s => 10 / s.Score + holder.Held!.Next!.Rank, subject);
        Assert.IsInstanceOfType<DivideByZeroException>(observation.Evaluation.Fault, "the first operand did not fault, so this row does not try what it is for");
        var replacement = new Node { Next = new Node { Rank = 2 } };
        holder.Held = replacement;
        subject.Score = 1;
        Assert.AreEqual(12, observation.Evaluation.Result, "the evaluation which first reached the link again did not read what it leads to then");
        replacement.Next!.Rank = 3;
        Assert.AreEqual(13, observation.Evaluation.Result, "a change of what the replaced link leads to was not heard");
    }
}
