namespace Epiforge.Extensions.Expressions.Observable;

sealed class ObservableInvocationExpression(ExpressionObserver observer, InvocationExpression invocationExpression, bool deferEvaluation) :
    ObservableExpression(observer, invocationExpression, deferEvaluation),
    IHousekeepingReporter,
    IObservableExpressionDependent
{
    const int argumentsChanged = 1;
    const int delegateChanged = 2;

    ObservableExpressionSubscription?[]? observableArgumentSubscriptions;
    IReadOnlyList<ObservableExpression>? observableArguments;
    [SuppressMessage("Usage", "CA2213: Disposable fields should be disposed")]
    ObservableExpression? observableDelegateExpression;
    ObservableExpressionSubscription? observableDelegateExpressionSubscription;
    [SuppressMessage("Usage", "CA2213: Disposable fields should be disposed")]
    ObservableExpression? observableExpression;
    ObservableExpressionSubscription? observableExpressionSubscription;
    /// <summary>
    /// What has changed since the body was built, which the next evaluation rebuilds it for, so that a body is only ever rebuilt by the thread evaluating
    /// </summary>
    int rebuilding;

    internal readonly InvocationExpression InvocationExpression = invocationExpression;

    /// <summary>
    /// Throws where the observer refuses an invocation by what it invokes, which it does for anything but a lambda or a delegate, such as a lambda held as an expression rather than compiled
    /// </summary>
    internal static void ThrowIfUnobservable(InvocationExpression invocationExpression)
    {
        if (invocationExpression.Expression is not LambdaExpression && !typeof(Delegate).IsAssignableFrom(invocationExpression.Expression.Type))
            throw new NotSupportedException($"invocation expression expression type {invocationExpression.Expression.GetType().Name} is not supported");
    }

    void CreateObservableExpression()
    {
        switch (InvocationExpression.Expression)
        {
            case LambdaExpression lambdaExpression when observableArguments is not null:
                observableExpression = observer.GetObservableExpression(ExpressionObserver.ReplaceParametersWithoutOptimization(lambdaExpression, EvaluationResults(observableArguments))!, IsDeferringEvaluation);
                break;
            case Expression expression when typeof(Delegate).IsAssignableFrom(expression.Type):
                if (observableDelegateExpression is null)
                {
                    observableDelegateExpression = observer.GetObservableExpression(expression, IsDeferringEvaluation);
                    if (observableDelegateExpression.CanChange)
                        observableDelegateExpressionSubscription = observableDelegateExpression.SubscribeDependent(this);
                }
                var (delegateFault, delegateResult) = observableDelegateExpression.Evaluation;
                if (delegateResult is Delegate @delegate)
                    observableExpression = observer.GetObservableExpression(@delegate.Target is { } target ? Expression.Call(Expression.Constant(target), @delegate.Method, InvocationExpression.Arguments) : Expression.Call(@delegate.Method, InvocationExpression.Arguments), IsDeferringEvaluation);
                else if (delegateFault is null)
                    observableExpression = observer.GetObservableExpression(InvocationOfNoDelegate(expression.Type), IsDeferringEvaluation);
                break;
        }
        if (observableExpression is not null && observableExpression.CanChange)
            observableExpressionSubscription = observableExpression.SubscribeDependent(this);
    }

    /// <summary>
    /// Yields a call of the Invoke method of a null delegate of the type specified with the arguments of this invocation, which evaluates them and shows the fault of one of them before that of there being no delegate, as the invocation compiled throws
    /// </summary>
    [UnconditionalSuppressMessage("Trimming", "IL2070", Justification = "The invocation this observes could only be made of a delegate type whose Invoke method was found the same way")]
    MethodCallExpression InvocationOfNoDelegate(Type delegateType) =>
        Expression.Call(Expression.Constant(null, delegateType), delegateType.GetMethod(nameof(Action.Invoke))!, InvocationExpression.Arguments);

    protected override bool DisposeCore()
    {
        var removedFromCache = observer.ExpressionDisposed(this);
        if (removedFromCache)
            Retire();
        return removedFromCache;
    }

    internal override void GatherRefused(RefusedRecords gathered)
    {
        observableDelegateExpression?.GatherRefused(gathered);
        if (observableArguments is { } operands)
            foreach (var operand in operands)
                operand?.GatherRefused(gathered);
        observableExpression?.GatherRefused(gathered);
    }

    private protected override void TearDown()
    {
        ExceptionDispatchInfo? thrown = null;
        ReleaseOperand(observableExpression, observableExpressionSubscription, ref thrown);
        ReleaseOperand(observableDelegateExpression, observableDelegateExpressionSubscription, ref thrown);
        if (observableArguments is not null)
            for (int i = 0, ii = observableArguments.Count; i < ii; i++)
                ReleaseOperand(observableArguments[i], observableArgumentSubscriptions?[i], ref thrown);
        RemovedFromCache();
        thrown?.Throw();
    }

    protected override void Evaluate()
    {
        if (Volatile.Read(ref rebuilding) != 0 && Interlocked.Exchange(ref rebuilding, 0) is var rebuild and not 0 && !Rebuild(rebuild))
            return;
        while (observableExpression is null && observableDelegateExpression is not null)
        {
            if (observableDelegateExpression.Evaluation.Fault is { } delegateFault)
            {
                Evaluation = (delegateFault, defaultResult);
                observer.TraceLogger.WhenTracing()?.LogTrace(EventIds.Epiforge_Extensions_Expressions_ExpressionFaulted, delegateFault, "{InvocationExpression} delegate is faulted: {Fault}", InvocationExpression, delegateFault);
                return;
            }
            CreateObservableExpression();
        }
        var (observableExpressionFault, observableExpressionResult) = observableExpression?.Evaluation ?? (null, null);
        if (observableExpressionFault is not null)
        {
            Evaluation = (observableExpressionFault, defaultResult);
            observer.TraceLogger.WhenTracing()?.LogTrace(EventIds.Epiforge_Extensions_Expressions_ExpressionFaulted, observableExpressionFault, "{InvocationExpression} is faulted: {Fault}", InvocationExpression, observableExpressionFault);
        }
        else if (observableArguments is { } faultedArguments && FirstFault(faultedArguments) is { } observableArgumentFault)
        {
            Evaluation = (observableArgumentFault, defaultResult);
            observer.TraceLogger.WhenTracing()?.LogTrace(EventIds.Epiforge_Extensions_Expressions_ExpressionFaulted, observableArgumentFault, "{InvocationExpression} argument is faulted: {Fault}", InvocationExpression, observableArgumentFault);
        }
        else
        {
            Evaluation = (null, observableExpressionResult);
            observer.TraceLogger.WhenTracing()?.LogTrace(EventIds.Epiforge_Extensions_Expressions_ExpressionEvaluated, "{InvocationExpression} evaluated: {Value}", InvocationExpression, observableExpressionResult);
        }
    }

    void IObservableExpressionDependent.OnDependencyEvaluationChanged(ObservableExpression dependency)
    {
        if (ReferenceEquals(dependency, observableExpression))
            EvaluateOnce();
        else if (!IsEvaluatingOnThisThread)
        {
            Interlocked.Or(ref rebuilding, ReferenceEquals(dependency, observableDelegateExpression) ? delegateChanged : argumentsChanged);
            EvaluateOnce();
        }
    }

    /// <summary>
    /// Rebuilds the body for what changed, yielding whether the evaluation which found the change should go on to evaluate, which it should not while evaluation is deferred; the body before is let go of and then unsubscribed from, and what letting go of it throws is reported once the new body is built, so that it neither keeps the body from being rebuilt nor becomes the node's fault; the body is let go of with this invocation as what reports for it, so that a teardown left to another thread evaluating the body reports what it meets rather than throwing it into that thread's change (R5b)
    /// </summary>
    bool Rebuild(int rebuild)
    {
        ExceptionDispatchInfo? thrown = null;
        if (observableExpression is not null)
        {
            using (BuildingFor.Releasing(this))
                ReleaseOperand(observableExpression, observableExpressionSubscription, ref thrown);
            observableExpressionSubscription = null;
            observableExpression = null;
        }
        if ((rebuild & delegateChanged) != 0 || observableArguments is not { } faultCheckedArguments || FirstFault(faultCheckedArguments) is null)
            CreateObservableExpression();
        if (thrown is not null && !ReportsHousekeeping(thrown.SourceException))
            thrown.Throw();
        return !IsDeferringEvaluation;
    }

    /// <summary>
    /// Reports what tearing down a body this invocation let go of met, through the invocation's own dependents, where another thread evaluating the body was left to tear it down, so that it is reported rather than thrown into that thread's change (R5b); where nothing takes the report it is thrown, as it was before
    /// </summary>
    void IHousekeepingReporter.ReportHousekeeping(Exception exception, ObserverFaultKind kind, object? subject)
    {
        if (!ReportsHousekeeping(exception, kind, subject))
            ExceptionDispatchInfo.Capture(exception).Throw();
    }

    protected override void OnInitialization()
    {
        ThrowIfUnobservable(InvocationExpression);
        if (InvocationExpression.Expression is LambdaExpression)
        {
            var invocationExpressionArguments = InvocationExpression.Arguments;
            ObservableExpressionSubscription?[] subscriptions = invocationExpressionArguments.Count == 0 ? [] : new ObservableExpressionSubscription?[invocationExpressionArguments.Count];
            observableArgumentSubscriptions = subscriptions;
            var observableArgumentsList = new List<ObservableExpression>(invocationExpressionArguments.Count);
            observableArguments = observableArgumentsList;
            for (int i = 0, ii = invocationExpressionArguments.Count; i < ii; ++i)
            {
                var invocationExpressionArgument = invocationExpressionArguments[i];
                observableArgumentsList.Add(observer.GetObservableExpression(invocationExpressionArgument, IsDeferringEvaluation));
            }
            for (int i = 0, ii = observableArgumentsList.Count; i < ii; ++i)
                if (observableArgumentsList[i] is { CanChange: true } observableArgument)
                    subscriptions[i] = observableArgument.SubscribeDependent(this);
        }
        if (observableArguments is not { } faultCheckedArguments || FirstFault(faultCheckedArguments) is null)
            CreateObservableExpression();
        EvaluateIfNotDeferred();
    }
}
