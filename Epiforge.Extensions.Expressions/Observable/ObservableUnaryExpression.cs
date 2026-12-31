namespace Epiforge.Extensions.Expressions.Observable;

sealed class ObservableUnaryExpression(ExpressionObserver observer, UnaryExpression unaryExpression) :
    ObservableExpression(observer, unaryExpression),
    IObservableExpressionDependent
{
    #region Delegates

    delegate object? UnaryOperationDelegate(object? operand);

    #endregion Delegates

    sealed record ImplementationsKey(ExpressionType NodeType, Type OperandType, Type ReturnValueType, MethodInfo? Method);

    static readonly ConcurrentDictionary<ImplementationsKey, UnaryOperationDelegate> implementations = new();

    static UnaryOperationDelegate ImplementationsValueFactory(ImplementationsKey key)
    {
        var operandParameter = Expression.Parameter(typeof(object));
        var operandConversion = Expression.Convert(operandParameter, key.OperandType);
        var operation = key.Method is null ? Expression.MakeUnary(key.NodeType, operandConversion, key.ReturnValueType) : Expression.MakeUnary(key.NodeType, operandConversion, key.ReturnValueType, key.Method);
        var lambda = Expression.Lambda<UnaryOperationDelegate>(BooleanBoxes.Convert(operation), operandParameter);
        return lambda.Compile();
    }

    UnaryOperationDelegate? @delegate;
    MethodInfo? method;
    [SuppressMessage("Usage", "CA2213: Disposable fields should be disposed")]
    ObservableExpression? operand;
    ObservableExpressionSubscription? operandSubscription;

    internal readonly UnaryExpression UnaryExpression = unaryExpression;

    protected override bool DisposeCore() =>
        RetiredWhere(observer.ExpressionDisposed(this));

    private protected override void TearDown()
    {
        ExceptionDispatchInfo? thrown = null;
        if (operand is not null)
        {
            ReleaseOperand(operand, operandSubscription, ref thrown);
            DisposeValueIfNecessaryAndPossible(ref thrown);
        }
        thrown?.Throw();
    }

    protected override void Evaluate()
    {
        try
        {
            var (operandFault, operandResult) = operand?.Evaluation ?? (null, null);
            if (operandFault is not null)
            {
                Evaluation = (operandFault, defaultResult);
            }
            else
            {
                var value = @delegate?.Invoke(operandResult);
                Evaluation = (null, value);
            }
        }
        catch (Exception ex)
        {
            Evaluation = (ex, defaultResult);
        }
    }

    protected override bool GetShouldValueBeDisposed() =>
        method is not null && observer.IsMethodReturnValueDisposed(method);

    protected override void OnInitialization()
    {
        operand = observer.GetObservableExpression(UnaryExpression.Operand);
        if (operand.CanChange)
            operandSubscription = operand.SubscribeDependent(this);
        method = UnaryExpression.Method;
        @delegate = implementations.GetOrAdd(new(UnaryExpression.NodeType, UnaryExpression.Operand.Type, UnaryExpression.Type, UnaryExpression.Method), ImplementationsValueFactory);
        EvaluateAsOwner();
    }

    void IObservableExpressionDependent.OnDependencyEvaluationChanged(ObservableExpression dependency) =>
        EvaluateOnce();

    void IObservableExpressionDependent.OnDependencyValueContentsChanged(ObservableExpression dependency) =>
        PassOnContentsOf(dependency);
}
