namespace Epiforge.Extensions.Expressions.Observable;

sealed class ObservableMethodCallExpression(ExpressionObserver observer, MethodCallExpression methodCallExpression) :
    ObservableExpression(observer, methodCallExpression),
    IObservableExpressionDependent
{
    ReadOnlyCollection<ObservableExpression>? arguments;
    ObservableExpressionSubscription?[]? argumentSubscriptions;
    MethodInfo? method;
    FastInvoker? methodInvoker;
    [SuppressMessage("Usage", "CA2213: Disposable fields should be disposed")]
    ObservableExpression? @object;
    ObservableExpressionSubscription? objectSubscription;

    internal readonly MethodCallExpression MethodCallExpression = methodCallExpression;

    /// <summary>
    /// Invokes a method every object has on a nullable which holds no value, giving what the nullable's own gives, as compiled code does: a compiler has the expression call the method as the object declares it, which cannot be invoked on null
    /// </summary>
    static object? InvokeInheritedOnEmptyNullable(MethodInfo method, IReadOnlyList<ObservableExpression> arguments) =>
        method.Name switch
        {
            nameof(Equals) => BooleanBoxes.Box(arguments[0].Evaluation.Result is null),
            nameof(GetHashCode) => 0,
            nameof(ToString) => string.Empty,
            _ => throw new NullReferenceException()
        };

    protected override bool DisposeCore() =>
        RetiredWhere(observer.ExpressionDisposed(this));

    private protected override void TearDown()
    {
        ExceptionDispatchInfo? thrown = null;
        DisposeValueIfNecessaryAndPossible(ref thrown);
        ReleaseOperand(@object, objectSubscription, ref thrown);
        if (arguments is not null)
            for (int i = 0, ii = arguments.Count; i < ii; ++i)
                ReleaseOperand(arguments[i], argumentSubscriptions?[i], ref thrown);
        thrown?.Throw();
    }

    protected override void Evaluate()
    {
        try
        {
            var (objectFault, objectResult) = @object?.Evaluation ?? (null, null);
            if (objectFault is not null)
            {
                Evaluation = (objectFault, defaultResult);
            }
            else if (arguments is { } faultedArguments && FirstFault(faultedArguments) is { } argumentFault)
            {
                Evaluation = (argumentFault, defaultResult);
            }
            else if (objectResult is null && @object is not null && !IsNullable(MethodCallExpression.Object!))
            {
                var nullReference = new NullReferenceException();
                Evaluation = (nullReference, defaultResult);
            }
            else
            {
                var value = objectResult is null && @object is not null && Nullable.GetUnderlyingType(method!.DeclaringType!) is null ? InvokeInheritedOnEmptyNullable(method, arguments!) : methodInvoker is not { } invoker ? null : Invoke(invoker, @object is null ? null : CalledOn(MethodCallExpression.Object!, objectResult), arguments);
                Evaluation = (null, value);
            }
        }
        catch (Exception ex)
        {
            Evaluation = (ex, defaultResult);
        }
    }

    private protected override bool IsWhereValuesComeFrom =>
        true;

    protected override bool GetShouldValueBeDisposed() =>
        method is not null && observer.IsMethodReturnValueDisposed(method);

    protected override void OnInitialization()
    {
        method = MethodCallExpression.Method;
        methodInvoker = method.GetFastInvoker();
        if (MethodCallExpression.Object is { } methodCallExpressionObject)
        {
            @object = observer.GetObservableExpression(methodCallExpressionObject);
            if (@object.CanChange)
                objectSubscription = @object.SubscribeDependent(this, !typeof(IObservableQuery).IsAssignableFrom(method.ReturnType));
        }
        var methodCallExpressionArguments = MethodCallExpression.Arguments;
        ObservableExpressionSubscription?[] subscriptions = methodCallExpressionArguments.Count == 0 ? [] : new ObservableExpressionSubscription?[methodCallExpressionArguments.Count];
        argumentSubscriptions = subscriptions;
        var argumentsList = new List<ObservableExpression>(methodCallExpressionArguments.Count);
        arguments = argumentsList.AsReadOnly();
        for (int i = 0, ii = methodCallExpressionArguments.Count; i < ii; ++i)
        {
            var methodCallExpressionArgument = methodCallExpressionArguments[i];
            var argument = observer.GetObservableExpression(methodCallExpressionArgument);
            argumentsList.Add(argument);
            if (argument.CanChange)
                subscriptions[i] = argument.SubscribeDependent(this, !typeof(IObservableQuery).IsAssignableFrom(method.ReturnType));
        }
        EvaluateAsOwner();
    }

    void IObservableExpressionDependent.OnDependencyValueContentsChanged(ObservableExpression dependency)
    {
        if (dependency.LastInside is not Inside.Anything || CurrentEvaluation is not (null, IDisposable or IAsyncDisposable) || !GetShouldValueBeDisposed())
            EvaluateForContents(CurrentEvaluation.Result is not (null or string or ValueType), dependency.LastInside is Inside.Anything ? Inside.Anything : Inside.Contents);
    }

    void IObservableExpressionDependent.OnDependencyEvaluationChanged(ObservableExpression dependency)
    {
        if (!dependency.IsMerelyEqual || !GetShouldValueBeDisposed())
            EvaluateOnce();
    }
}
