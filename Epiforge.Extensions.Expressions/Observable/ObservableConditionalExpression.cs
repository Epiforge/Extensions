namespace Epiforge.Extensions.Expressions.Observable;

sealed class ObservableConditionalExpression(ExpressionObserver observer, ConditionalExpression conditionalExpression) :
    ObservableExpressionWithArms(observer, conditionalExpression)
{
    [SuppressMessage("Usage", "CA2213: Disposable fields should be disposed")]
    ObservableExpression? ifFalse;
    ObservableExpressionSubscription? ifFalseSubscription;
    [SuppressMessage("Usage", "CA2213: Disposable fields should be disposed")]
    ObservableExpression? ifTrue;
    ObservableExpressionSubscription? ifTrueSubscription;
    [SuppressMessage("Usage", "CA2213: Disposable fields should be disposed")]
    ObservableExpression? test;
    ObservableExpressionSubscription? testSubscription;

    internal readonly ConditionalExpression ConditionalExpression = conditionalExpression;

    protected override bool DisposeCore() =>
        RetiredWhere(observer.ExpressionDisposed(this));

    private protected override void TearDown()
    {
        ExceptionDispatchInfo? thrown = null;
        ReleaseOperand(test, testSubscription, ref thrown);
        ReleaseOperand(ifTrue, ifTrueSubscription, ref thrown);
        ReleaseOperand(ifFalse, ifFalseSubscription, ref thrown);
        ReleaseArmConstants(ref thrown);
        thrown?.Throw();
    }

    protected override void Evaluate()
    {
        var (testFault, testResult) = test?.Evaluation ?? (null, null);
        if (testFault is not null)
        {
            Evaluation = (testFault, defaultResult);
        }
        else if (testResult is bool testBool)
        {
            if (testBool)
                Evaluation = ifTrue is { } taken ? taken.Evaluation : TakeArm(ConditionalExpression.IfTrue, ref ifTrue, ref ifTrueSubscription);
            else
                Evaluation = ifFalse is { } taken ? taken.Evaluation : TakeArm(ConditionalExpression.IfFalse, ref ifFalse, ref ifFalseSubscription);
        }
        else
        {
            Evaluation = (new InvalidCastException(), defaultResult);
        }
    }

    protected override void OnInitialization()
    {
        var conditionalExpression = ConditionalExpression;
        test = observer.GetObservableExpression(conditionalExpression.Test);
        if (test.CanChange)
            testSubscription = test.SubscribeDependent(this);
        EvaluateAsBuilt();
        ThrowIfUntakenAndUnobservable(ifTrue, conditionalExpression.IfTrue);
        ThrowIfUntakenAndUnobservable(ifFalse, conditionalExpression.IfFalse);
    }
}
