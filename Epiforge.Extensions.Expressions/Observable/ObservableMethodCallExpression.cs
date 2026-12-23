namespace Epiforge.Extensions.Expressions.Observable;

sealed class ObservableMethodCallExpression(ExpressionObserver observer, MethodCallExpression methodCallExpression, bool deferEvaluation) :
    ObservableExpression(observer, methodCallExpression, deferEvaluation),
    IObservableExpressionDependent
{
    ReadOnlyCollection<ObservableExpression>? arguments;
    ObservableExpressionSubscription?[]? argumentSubscriptions;
    readonly bool couldHandBack = MadeInstance.CouldHandBack(methodCallExpression);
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

    protected override bool DisposeCore()
    {
        var removedFromCache = observer.ExpressionDisposed(this);
        if (removedFromCache)
            Retire();
        return removedFromCache;
    }

    internal override void GatherRefused(RefusedRecords gathered)
    {
        @object?.GatherRefused(gathered);
        if (arguments is { } operands)
            foreach (var operand in operands)
                operand?.GatherRefused(gathered);
    }

    private protected override void TearDown()
    {
        ExceptionDispatchInfo? thrown = null;
        DisposeValueIfNecessaryAndPossible(ref thrown);
        ReleaseOperand(@object, objectSubscription, ref thrown);
        if (arguments is not null)
            for (int i = 0, ii = arguments.Count; i < ii; ++i)
                ReleaseOperand(arguments[i], argumentSubscriptions?[i], ref thrown);
        RemovedFromCache();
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
                observer.TraceLogger.WhenTracing()?.LogTrace(EventIds.Epiforge_Extensions_Expressions_ExpressionFaulted, objectFault, "{MethodCallExpression} object faulted: {Fault}", MethodCallExpression, objectFault);
            }
            else if (arguments is { } faultedArguments && FirstFault(faultedArguments) is { } argumentFault)
            {
                Evaluation = (argumentFault, defaultResult);
                observer.TraceLogger.WhenTracing()?.LogTrace(EventIds.Epiforge_Extensions_Expressions_ExpressionFaulted, argumentFault, "{MethodCallExpression} argument faulted: {Fault}", MethodCallExpression, argumentFault);
            }
            else if (objectResult is null && @object is not null && !IsNullable(MethodCallExpression.Object!))
            {
                var nullReference = new NullReferenceException();
                Evaluation = (nullReference, defaultResult);
                observer.TraceLogger.WhenTracing()?.LogTrace(EventIds.Epiforge_Extensions_Expressions_ExpressionFaulted, nullReference, "{MethodCallExpression} object was null: {Fault}", MethodCallExpression, nullReference);
            }
            else
            {
                var value = objectResult is null && @object is not null && Nullable.GetUnderlyingType(method!.DeclaringType!) is null ? InvokeInheritedOnEmptyNullable(method, arguments!) : methodInvoker is not { } invoker ? null : couldHandBack && arguments is { } operands ? InvokeHandingBack(invoker, objectResult, operands) : Invoke(invoker, objectResult, arguments);
                Evaluation = (null, value);
                observer.TraceLogger.WhenTracing()?.LogTrace(EventIds.Epiforge_Extensions_Expressions_ExpressionEvaluated, "{MethodCallExpression} evaluated: {Value}", MethodCallExpression, value);
            }
        }
        catch (Exception ex)
        {
            Evaluation = (ex, defaultResult);
            observer.TraceLogger.WhenTracing()?.LogTrace(EventIds.Epiforge_Extensions_Expressions_ExpressionFaulted, ex, "{MethodCallExpression} faulted: {Fault}", MethodCallExpression, ex);
        }
    }

    protected override bool GetShouldValueBeDisposed() =>
        method is not null && observer.IsMethodReturnValueDisposed(method);

    protected override void OnInitialization()
    {
        method = MethodCallExpression.Method;
        methodInvoker = method.GetFastInvoker();
        if (MethodCallExpression.Object is { } methodCallExpressionObject)
        {
            @object = observer.GetObservableExpression(methodCallExpressionObject, IsDeferringEvaluation);
            if (@object.CanChange)
                objectSubscription = @object.SubscribeDependent(this);
        }
        var methodCallExpressionArguments = MethodCallExpression.Arguments;
        ObservableExpressionSubscription?[] subscriptions = methodCallExpressionArguments.Count == 0 ? [] : new ObservableExpressionSubscription?[methodCallExpressionArguments.Count];
        argumentSubscriptions = subscriptions;
        var argumentsList = new List<ObservableExpression>(methodCallExpressionArguments.Count);
        arguments = argumentsList.AsReadOnly();
        for (int i = 0, ii = methodCallExpressionArguments.Count; i < ii; ++i)
        {
            var methodCallExpressionArgument = methodCallExpressionArguments[i];
            var argument = observer.GetObservableExpression(methodCallExpressionArgument, IsDeferringEvaluation);
            argumentsList.Add(argument);
            if (argument.CanChange)
                subscriptions[i] = argument.SubscribeDependent(this);
        }
        EvaluateIfNotDeferred();
    }

    void IObservableExpressionDependent.OnDependencyEvaluationChanged(ObservableExpression dependency) =>
        EvaluateOnce();
}
