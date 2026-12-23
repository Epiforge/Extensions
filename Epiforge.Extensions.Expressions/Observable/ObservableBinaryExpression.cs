namespace Epiforge.Extensions.Expressions.Observable;

class ObservableBinaryExpression(ExpressionObserver observer, BinaryExpression binaryExpression, bool deferEvaluation) :
    ObservableExpressionWithArms(observer, binaryExpression, deferEvaluation)
{
    #region Delegates

    delegate object? BinaryOperationDelegate(object? left, object? right);

    #endregion Delegates

    sealed record ImplementationsKey(ExpressionType NodeType, Type LeftType, Type RightType, Type ReturnValueType, bool IsLiftedToNull, MethodInfo? Method);

    static readonly ConcurrentDictionary<ImplementationsKey, BinaryOperationDelegate> implementations = new();

    static BinaryOperationDelegate ImplementationsValueFactory(ImplementationsKey key)
    {
        var leftParameter = Expression.Parameter(typeof(object));
        var rightParameter = Expression.Parameter(typeof(object));
        var leftConversion = Expression.Convert(leftParameter, key.LeftType);
        var rightConversion = Expression.Convert(rightParameter, key.RightType);
        var operation = key.Method is null ? Expression.MakeBinary(key.NodeType, leftConversion, rightConversion) : Expression.MakeBinary(key.NodeType, leftConversion, rightConversion, key.IsLiftedToNull, key.Method);
        var lambda = Expression.Lambda<BinaryOperationDelegate>(BooleanBoxes.Convert(operation), leftParameter, rightParameter);
#if IS_NET_8_0_OR_GREATER
        if (!RuntimeFeature.IsDynamicCodeSupported && ClosureCompiler.TryCompile(lambda) is { } closures)
            return closures.Invoke;
#endif
        return lambda.Compile();
    }

    private protected readonly bool couldHandBack = MadeInstance.CouldHandBack(binaryExpression);
    BinaryOperationDelegate? @delegate;
    [SuppressMessage("Usage", "CA2213: Disposable fields should be disposed")]
    protected ObservableExpression? left;
    ObservableExpressionSubscription? leftSubscription;
    [SuppressMessage("Usage", "CA2213: Disposable fields should be disposed")]
    protected ObservableExpression? right;
    ObservableExpressionSubscription? rightSubscription;

    internal readonly BinaryExpression BinaryExpression = binaryExpression;

    protected override bool DisposeCore()
    {
        var removedFromCache = observer.ExpressionDisposed(this);
        if (removedFromCache)
            Retire();
        return removedFromCache;
    }

    internal override void GatherRefused(RefusedRecords gathered)
    {
        left?.GatherRefused(gathered);
        right?.GatherRefused(gathered);
    }

    private protected override void TearDown()
    {
        ExceptionDispatchInfo? thrown = null;
        DisposeValueIfNecessaryAndPossible(ref thrown);
        ReleaseOperand(left, leftSubscription, ref thrown);
        ReleaseOperand(right, rightSubscription, ref thrown);
        ReleaseArmConstants(ref thrown);
        RemovedFromCache();
        thrown?.Throw();
    }

    protected override void Evaluate()
    {
        try
        {
            var (leftFault, leftResult) = left?.Evaluation ?? (null, null);
            if (leftFault is not null)
            {
                Evaluation = (leftFault, defaultResult);
                observer.TraceLogger.WhenTracing()?.LogTrace(EventIds.Epiforge_Extensions_Expressions_ExpressionFaulted, leftFault, "{BinaryExpression} left-hand operand faulted: {Fault}", BinaryExpression, leftFault);
            }
            else
            {
                var (rightFault, rightResult) = right?.Evaluation ?? (null, null);
                if (rightFault is not null)
                {
                    Evaluation = (rightFault, defaultResult);
                    observer.TraceLogger.WhenTracing()?.LogTrace(EventIds.Epiforge_Extensions_Expressions_ExpressionFaulted, rightFault, "{BinaryExpression} right-hand operand faulted: {Fault}", BinaryExpression, rightFault);
                }
                else
                {
                    var value = @delegate?.Invoke(leftResult, rightResult);
                    if (couldHandBack)
                        value = MadeInstance.HandedBack(MadeInstance.HandedBack(value, rightResult), leftResult);
                    Evaluation = (null, value);
                    observer.TraceLogger.WhenTracing()?.LogTrace(EventIds.Epiforge_Extensions_Expressions_ExpressionEvaluated, "{BinaryExpression} evaluated: {Value}", BinaryExpression, value);
                }
            }
        }
        catch (Exception ex)
        {
            Evaluation = (ex, defaultResult);
            observer.TraceLogger.WhenTracing()?.LogTrace(EventIds.Epiforge_Extensions_Expressions_ExpressionFaulted, ex, "{BinaryExpression} faulted: {Fault}", BinaryExpression, ex);
        }
    }

    /// <summary>
    /// Yields the evaluation of the right operand where it is an arm, taking it where this is the first evaluation to reach it
    /// </summary>
    private protected (Exception? Fault, object? Result) EvaluationOfRightArm() =>
        right is { } taken ? taken.Evaluation : TakeArm(BinaryExpression.Right, ref right, ref rightSubscription);

    protected override bool GetShouldValueBeDisposed() =>
        BinaryExpression.Method is { } method && observer.IsMethodReturnValueDisposed(method);

    protected override void OnInitialization()
    {
        var binaryExpression = BinaryExpression;
        left = observer.GetObservableExpression(binaryExpression.Left, IsDeferringEvaluation);
        if (left.CanChange)
            leftSubscription = left.SubscribeDependent(this);
        switch (Expression.NodeType)
        {
            case ExpressionType.Coalesce:
                break;
            case ExpressionType.AndAlso or ExpressionType.OrElse when Expression.Type == typeof(bool) || binaryExpression.Method is not null:
                EvaluateAsBuilt();
                ThrowIfUntakenAndUnobservable(right, binaryExpression.Right);
                break;
            default:
                right = observer.GetObservableExpression(binaryExpression.Right, IsDeferringEvaluation);
                @delegate = implementations.GetOrAdd(new ImplementationsKey(binaryExpression.NodeType, binaryExpression.Left.Type, binaryExpression.Right.Type, binaryExpression.Type, binaryExpression.IsLiftedToNull, binaryExpression.Method), ImplementationsValueFactory);
                if (right.CanChange)
                    rightSubscription = right.SubscribeDependent(this);
                EvaluateIfNotDeferred();
                break;
        }
    }
}
