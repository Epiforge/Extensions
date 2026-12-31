namespace Epiforge.Extensions.Expressions.Observable;

/// <summary>
/// A node which reads some of its operands, its arms, only where another operand says to, such as the branches of a conditional: the node for an arm is built, evaluated and subscribed to as an evaluation of this one first takes it, so that no node is ever cached which has not finished an evaluation, and no thread finds one to read the default of its type from
/// </summary>
abstract class ObservableExpressionWithArms(ExpressionObserver observer, Expression expression) :
    ObservableExpression(observer, expression),
    IObservableExpressionDependent
{
    /// <summary>
    /// Holds the nodes of the constants listened to which are in arms not taken as the node was built, reporting what they meet through that node and otherwise deaf to them
    /// </summary>
    sealed class ArmConstants(ObservableExpressionWithArms node) :
        IObservableExpressionDependent
    {
        internal readonly List<(ObservableExpression Constant, ObservableExpressionSubscription? Subscription)> Held = [];

        public ObservableExpression? Hearer =>
            node;

        public void OnDependencyEvaluationChanged(ObservableExpression dependency)
        {
        }

    }

    ArmConstants? constants;
    bool isBuilt;
    bool isTakingArm;

    /// <summary>
    /// Refuses, where the node was built without taking the arm specified, what building the arm would refuse, and listens to the constants in it which are listened to, as an observation does from its start whichever arms it takes
    /// </summary>
    private protected void ThrowIfUntakenAndUnobservable(ObservableExpression? arm, Expression armExpression)
    {
        if (arm is null)
            ExpressionObserver.ThrowIfUnobservableNode(armExpression, this);
    }

    /// <summary>
    /// Evaluates as the last step of building but <see cref="ThrowIfUntakenAndUnobservable(ObservableExpression?, Expression)"/>, letting what building an arm throws through to whoever asked for the observation, whereas an evaluation after it holds that as the node's fault
    /// </summary>
    private protected void EvaluateAsBuilt()
    {
        EvaluateAsOwner();
        isBuilt = true;
    }

    /// <summary>
    /// Evaluates, and once more where building an arm changed what had been read to choose it
    /// </summary>
    void IObservableExpressionDependent.OnDependencyEvaluationChanged(ObservableExpression dependency) =>
        EvaluateOnce(isTakingArm);

    void IObservableExpressionDependent.OnDependencyValueContentsChanged(ObservableExpression dependency) =>
        PassOnContentsOf(dependency);

    /// <summary>
    /// Holds the node of a constant in an arm not taken where the observer listens to the constant's value
    /// </summary>
    internal void HoldIfListenedTo(ConstantExpression constantExpression)
    {
        if (!ObservableConstantExpression.IsListenedTo(constantExpression.Value))
            return;
        var constant = observer.GetObservableExpression(constantExpression);
        constants ??= new(this);
        constants.Held.Add((constant, constant.SubscribeDependent(constants, false)));
    }

    /// <summary>
    /// Lets go of the constants held for the arms not taken, going past what that throws, the first exception being kept in the place specified
    /// </summary>
    private protected void ReleaseArmConstants(ref ExceptionDispatchInfo? thrown)
    {
        if (constants is { } holding)
            foreach (var (constant, subscription) in holding.Held)
                ReleaseOperand(constant, subscription, ref thrown);
    }

    /// <summary>
    /// Takes an arm for the first time, yielding its evaluation: its node is built, and so evaluated, before the observer caches it, then subscribed to, and only then read, so that a change made meanwhile is either read or told of
    /// </summary>
    /// <remarks>
    /// Only the thread evaluating this node calls this. What building the arm throws is this node's fault, and the next evaluation to take the arm builds it again. What the consumer's housekeeping code throws meanwhile is reported through this node's dependents, or through what this node is being built for where it has none yet. Where building the arm had this node let go of, the arm is let go of too, as nothing else would
    /// </remarks>
    private protected (Exception? Fault, object? Result) TakeArm(Expression armExpression, ref ObservableExpression? arm, ref ObservableExpressionSubscription? armSubscription)
    {
        ObservableExpression taken;
        ObservableExpressionSubscription? takenSubscription;
        isTakingArm = true;
        try
        {
            taken = observer.GetObservableExpression(armExpression);
        }
        catch (Exception ex) when (isBuilt && ex is not ThreadAbortException)
        {
            return (ex, defaultResult);
        }
        finally
        {
            isTakingArm = false;
        }
        takenSubscription = taken.CanChange ? taken.SubscribeDependent(this) : null;
        if (IsRetired)
        {
            ExceptionDispatchInfo? thrown = null;
            ReleaseOperand(taken, takenSubscription, ref thrown);
            if (thrown is not null)
                ReportHousekeeping(thrown.SourceException);
            return CurrentEvaluation;
        }
        armSubscription = takenSubscription;
        Volatile.Write(ref arm, taken);
        return taken.Evaluation;
    }
}