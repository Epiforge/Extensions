namespace Epiforge.Extensions.Expressions.Tests.Observable;

/// <summary>
/// A value nothing announces which a single observation reads is pinned when an evaluation first reaches its read, behind a condition or not, and never before, under either mechanism; a read which throws pins its fault, which faults the observation for its life and never its build
/// </summary>
/// <remarks>
/// Each observation is made without the optimizer the suite's observers carry, which folds a captured value or a static into a constant before either mechanism sees the lambda
/// </remarks>
[TestClass]
public class PinsReadOnFirstReach
{
    public sealed class Gauge :
        INotifyPropertyChanged
    {
        bool flag;
        int rank;
        public ObservableRangeCollection<int>? Items;
        public int Threshold;

        public bool Flag
        {
            get => flag;
            set
            {
                flag = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Flag)));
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

    static class Limits
    {
        public static int Field;
        public static int Reads;
        public static bool Throws;

        public static int Getter
        {
            get
            {
                ++Reads;
                if (Throws)
                    throw new InvalidOperationException(getterThrew);
                return Field;
            }
        }
    }

    const string getterThrew = "the static getter threw";

    static ExpressionObserver Observer(bool useDirectSubscription) =>
        ExpressionObserverHelpers.Create(useDirectSubscription);

    static void AssertMechanism(ExpressionObserver observer, bool useDirectSubscription)
    {
        if (useDirectSubscription)
            Assert.AreEqual(0, observer.CachedObservableExpressions, "the fast path declined the shape this row exists to cover");
    }

    static bool NamesGetterThrew(Exception? fault)
    {
        for (var current = fault; current is not null; current = current.InnerException)
            if (current.Message == getterThrew)
                return true;
        return false;
    }

    [TestMethod]
    [DataRow(false, "a captured local")]
    [DataRow(true, "a captured local")]
    [DataRow(false, "a static")]
    [DataRow(true, "a static")]
    [DataRow(false, "a field of the argument")]
    [DataRow(true, "a field of the argument")]
    public void AValueBehindAConditionIsPinnedWhenItsBranchIsFirstReached(bool useDirectSubscription, string kind)
    {
        var gauge = new Gauge { Rank = 3 };
        var local = 0;
        Limits.Field = 0;
        gauge.Threshold = 0;
        var observer = Observer(useDirectSubscription);
        using var expression = kind switch
        {
            "a captured local" => observer.ObserveWithoutOptimization(g => g.Flag && g.Rank > local, gauge),
            "a static" => observer.ObserveWithoutOptimization(g => g.Flag && g.Rank > Limits.Field, gauge),
            _ => observer.ObserveWithoutOptimization(g => g.Flag && g.Rank > g.Threshold, gauge)
        };
        AssertMechanism(observer, useDirectSubscription);
        Assert.IsFalse(expression.Evaluation.Result);
        local = 5;
        Limits.Field = 5;
        gauge.Threshold = 5;
        gauge.Flag = true;
        Assert.IsNull(expression.Evaluation.Fault);
        Assert.IsFalse(expression.Evaluation.Result, $"{kind} behind a condition was read before its branch was first reached");
    }

    [TestMethod]
    [DataRow(false, false)]
    [DataRow(true, false)]
    [DataRow(false, true)]
    [DataRow(true, true)]
    public void APinnedReadWhichThrowsFaultsTheObservationForItsLifeAndNotItsBuild(bool useDirectSubscription, bool flag)
    {
        Limits.Field = 0;
        Limits.Throws = true;
        var gauge = new Gauge { Rank = 3, Flag = flag };
        var observer = Observer(useDirectSubscription);
        IObservableExpression<Gauge, bool>? expression = null;
        try
        {
            try
            {
                expression = observer.ObserveWithoutOptimization(g => g.Flag && g.Rank > Limits.Getter, gauge);
            }
            catch (InvalidOperationException ex) when (ex.Message == getterThrew)
            {
                Assert.Fail("building the observation threw what a pinned read threw");
            }
            AssertMechanism(observer, useDirectSubscription);
            if (!flag)
            {
                Assert.IsNull(expression!.Evaluation.Fault, "an observation whose condition kept it from the pinned read was faulted by it");
                return;
            }
            Assert.IsTrue(NamesGetterThrew(expression!.Evaluation.Fault), $"the observation's fault was {expression.Evaluation.Fault?.ToString() ?? "none"}");
            Limits.Throws = false;
            gauge.Rank = 4;
            Assert.IsTrue(NamesGetterThrew(expression.Evaluation.Fault), "the pinned fault did not hold for the observation's life");
        }
        finally
        {
            expression?.Dispose();
            Limits.Throws = false;
        }
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void APinTheLambdaNeverReachesIsNeverRead(bool useDirectSubscription)
    {
        Limits.Field = 0;
        Limits.Reads = 0;
        var gauge = new Gauge { Rank = 3 };
        var observer = Observer(useDirectSubscription);
        using (var expression = observer.ObserveWithoutOptimization(g => g.Flag && g.Rank > Limits.Getter, gauge))
        {
            AssertMechanism(observer, useDirectSubscription);
            gauge.Rank = 4;
            gauge.Rank = 5;
            Assert.IsFalse(expression.Evaluation.Result);
        }
        Assert.AreEqual(0, Limits.Reads, "a static getter in a branch never taken was read");
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ACapturedLocalADeferredBranchReadsIsPinnedWhenTheBranchIsFirstReached(bool useDirectSubscription)
    {
        var log = new SubscriptionLog();
        var subject = new Recorded(log) { Rank = 1, Score = 0 };
        var first = new Recorded(log) { Rank = 2 };
        var second = new Recorded(log) { Rank = 10 };
        var third = new Recorded(log) { Rank = 100 };
        var other = first;
        var observer = Observer(useDirectSubscription);
        using var expression = observer.ObserveWithoutOptimization(s => s.Score > 0 ? other.Rank : s.Rank, subject);
        AssertMechanism(observer, useDirectSubscription);
        Assert.AreEqual(1, expression.Evaluation.Result, "the branch which reads the captured local was taken too early");
        other = second;
        subject.Score = 1;
        Assert.AreEqual(10, expression.Evaluation.Result, "the captured local was not read when the branch was first reached");
        other = third;
        subject.Score = 2;
        Assert.AreEqual(10, expression.Evaluation.Result, "the value moved after the deferred branch had already pinned it");
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AFieldOfTheArgumentADeferredBranchReadsIsPinnedWhenTheBranchIsFirstReached(bool useDirectSubscription)
    {
        var log = new SubscriptionLog();
        var subject = new Recorded(log) { Rank = 1, Score = 0, Linked = new Recorded(log) { Rank = 2 } };
        var observer = Observer(useDirectSubscription);
        using var expression = observer.ObserveWithoutOptimization(s => s.Score > 0 ? s.Linked!.Rank : s.Rank, subject);
        AssertMechanism(observer, useDirectSubscription);
        Assert.AreEqual(1, expression.Evaluation.Result, "the branch which reads the field was taken too early");
        subject.Linked = new Recorded(log) { Rank = 10 };
        subject.Score = 1;
        Assert.AreEqual(10, expression.Evaluation.Result, "the field was not read when the branch was first reached");
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AFixedFieldInAnUntakenBranchWhoseValueAnnouncesItsContentsIsHeardOnlyOnceTheBranchIsReached(bool useDirectSubscription)
    {
        var before = new ObservableRangeCollection<int>([1]);
        var after = new ObservableRangeCollection<int>([1, 2]);
        var gauge = new Gauge { Items = before };
        var observer = Observer(useDirectSubscription);
        using var expression = observer.ObserveWithoutOptimization(g => g.Flag ? g.Items!.Count : -1, gauge);
        AssertMechanism(observer, useDirectSubscription);
        Assert.AreEqual(-1, expression.Evaluation.Result);
        gauge.Items = after;
        gauge.Flag = true;
        Assert.AreEqual(2, expression.Evaluation.Result, "the field in the untaken branch was read before the branch was reached");
        after.Add(3);
        Assert.AreEqual(3, expression.Evaluation.Result, "a change of the contents of what the branch read was not heard");
        before.Add(9);
        Assert.AreEqual(3, expression.Evaluation.Result, "a change of the contents of what the field held before the branch was reached was taken");
    }
}
