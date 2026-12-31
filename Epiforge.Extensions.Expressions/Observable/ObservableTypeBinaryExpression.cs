namespace Epiforge.Extensions.Expressions.Observable;

sealed class ObservableTypeBinaryExpression(ExpressionObserver observer, TypeBinaryExpression typeBinaryExpression) :
    ObservableExpression(observer, typeBinaryExpression),
    IObservableExpressionDependent
{
    #region Delegates

    delegate object? TypeIsDelegate(object? obj);

    #endregion Delegates

    static readonly ConcurrentDictionary<Type, TypeIsDelegate> delegates = new();

    static TypeIsDelegate CreateDelegate(Type type)
    {
        var parameter = Expression.Parameter(typeof(object));
        var lambda = Expression.Lambda<TypeIsDelegate>(BooleanBoxes.Convert(Expression.TypeIs(parameter, type)), parameter);
        return lambda.Compile();
    }

    TypeIsDelegate? @delegate;
    [SuppressMessage("Usage", "CA2213: Disposable fields should be disposed")]
    ObservableExpression? expression;
    ObservableExpressionSubscription? expressionSubscription;

    internal readonly TypeBinaryExpression TypeBinaryExpression = typeBinaryExpression;

    protected override bool DisposeCore() =>
        RetiredWhere(observer.ExpressionDisposed(this));

    private protected override void TearDown()
    {
        ExceptionDispatchInfo? thrown = null;
        ReleaseOperand(expression, expressionSubscription, ref thrown);
        thrown?.Throw();
    }

    protected override void Evaluate()
    {
        var (expressionFault, expressionValue) = expression?.Evaluation ?? (null, null);
        if (expressionFault is not null)
        {
            Evaluation = (expressionFault, defaultResult);
        }
        else
        {
            var value = @delegate?.Invoke(expressionValue);
            Evaluation = (null, value);
        }
    }

    void IObservableExpressionDependent.OnDependencyEvaluationChanged(ObservableExpression dependency) =>
        EvaluateOnce();

    protected override void OnInitialization()
    {
        expression = observer.GetObservableExpression(TypeBinaryExpression.Expression);
        if (expression.CanChange)
            expressionSubscription = expression.SubscribeDependent(this);
        @delegate = delegates.GetOrAdd(TypeBinaryExpression.TypeOperand, CreateDelegate);
        EvaluateAsOwner();
    }
}
