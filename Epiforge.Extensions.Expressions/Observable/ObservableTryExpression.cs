namespace Epiforge.Extensions.Expressions.Observable;

sealed class ObservableTryExpression(ExpressionObserver observer, TryExpression tryExpression) :
    ObservableExpressionWithArms(observer, tryExpression)
{
    [SuppressMessage("Usage", "CA2213: Disposable fields should be disposed")]
    ObservableExpression? body;
    ObservableExpressionSubscription? bodySubscription;
    ObservableExpression?[]? handlers;
    ObservableExpressionSubscription?[]? handlerSubscriptions;

    internal readonly TryExpression TryExpression = tryExpression;

    void DisposeOperands()
    {
        ExceptionDispatchInfo? thrown = null;
        ReleaseOperand(body, bodySubscription, ref thrown);
        if (handlers is not null)
            for (int i = 0, ii = handlers.Length; i < ii; ++i)
                ReleaseOperand(handlers[i], handlerSubscriptions?[i], ref thrown);
        ReleaseArmConstants(ref thrown);
        thrown?.Throw();
    }

    protected override bool DisposeCore() =>
        RetiredWhere(observer.ExpressionDisposed(this));

    private protected override void TearDown()
    {
        DisposeOperands();
    }

    protected override void Evaluate()
    {
        var (bodyFault, bodyResult) = body?.Evaluation ?? (null, null);
        if (bodyFault is null)
        {
            Evaluation = (null, bodyResult);
            return;
        }
        var catchBlocks = TryExpression.Handlers;
        var faultType = bodyFault.GetType();
        for (int i = 0, ii = catchBlocks.Count; i < ii; ++i)
            if (catchBlocks[i].Test.IsAssignableFrom(faultType))
            {
                if (handlers![i] is null && ExpressionObserver.IsRethrow(catchBlocks[i].Body))
                    break;
                Evaluation = handlers[i] is { } handler ? handler.Evaluation : TakeArm(catchBlocks[i].Body, ref handlers[i], ref handlerSubscriptions![i]);
                return;
            }
        Evaluation = (bodyFault, defaultResult);
    }

    protected override void OnInitialization()
    {
        var tryExpression = TryExpression;
        body = observer.GetObservableExpression(tryExpression.Body);
        var catchBlocks = tryExpression.Handlers;
        handlers = new ObservableExpression?[catchBlocks.Count];
        handlerSubscriptions = new ObservableExpressionSubscription?[catchBlocks.Count];
        if (body.CanChange)
            bodySubscription = body.SubscribeDependent(this);
        EvaluateAsBuilt();
        for (int i = 0, ii = handlers.Length; i < ii; ++i)
            if (!ExpressionObserver.IsRethrow(catchBlocks[i].Body))
                ThrowIfUntakenAndUnobservable(handlers[i], catchBlocks[i].Body);
    }
}
