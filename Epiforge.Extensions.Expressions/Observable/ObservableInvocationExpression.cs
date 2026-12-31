namespace Epiforge.Extensions.Expressions.Observable;

sealed class ObservableInvocationExpression(ExpressionObserver observer, InvocationExpression invocationExpression) :
    ObservableExpression(observer, invocationExpression),
    IObservableExpressionDependent
{
    /// <summary>
    /// Hears the arguments apart from the body, since both may be one node, as in Invoke(n => order.Lines, order.Lines)
    /// </summary>
    sealed class Arguments(ObservableInvocationExpression invocation) :
        IObservableExpressionDependent
    {
        public ObservableExpression? Hearer =>
            invocation;

        void IObservableExpressionDependent.OnDependencyEvaluationChanged(ObservableExpression dependency) =>
            invocation.RebuildFor(argumentsChanged);

        void IObservableExpressionDependent.OnDependencyValueContentsChanged(ObservableExpression dependency)
        {
        }
    }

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
                observableExpression = observer.GetObservableExpression(ExpressionObserver.ReplaceParametersWithoutOptimization(lambdaExpression, EvaluationResults(observableArguments))!);
                break;
            case Expression expression when typeof(Delegate).IsAssignableFrom(expression.Type):
                if (observableDelegateExpression is null)
                {
                    observableDelegateExpression = observer.GetObservableExpression(expression);
                    if (observableDelegateExpression.CanChange)
                        observableDelegateExpressionSubscription = observableDelegateExpression.SubscribeDependent(this);
                }
                var (delegateFault, delegateResult) = observableDelegateExpression.Evaluation;
                if (delegateFault is null)
                    observableExpression = observer.GetObservableExpression(InvocationOf(expression.Type, delegateResult));
                break;
        }
        if (observableExpression is not null && observableExpression.CanChange)
            observableExpressionSubscription = observableExpression.SubscribeDependent(this);
    }

    /// <summary>
    /// Yields a call of the Invoke method of a delegate with the arguments of this invocation, which for a null one evaluates them and shows the fault of one of them before that of there being no delegate, as the invocation compiled throws
    /// </summary>
    [UnconditionalSuppressMessage("Trimming", "IL2070", Justification = "The invocation this observes could only be made of a delegate type whose Invoke method was found the same way")]
    MethodCallExpression InvocationOf(Type delegateType, object? @delegate) =>
        Expression.Call(Expression.Constant(@delegate, delegateType), delegateType.GetMethod(nameof(Action.Invoke))!, InvocationExpression.Arguments);

    protected override bool DisposeCore() =>
        RetiredWhere(observer.ExpressionDisposed(this));

    private protected override void TearDown()
    {
        ExceptionDispatchInfo? thrown = null;
        ReleaseOperand(observableExpression, observableExpressionSubscription, ref thrown);
        ReleaseOperand(observableDelegateExpression, observableDelegateExpressionSubscription, ref thrown);
        if (observableArguments is not null)
            for (int i = 0, ii = observableArguments.Count; i < ii; i++)
                ReleaseOperand(observableArguments[i], observableArgumentSubscriptions?[i], ref thrown);
        thrown?.Throw();
    }

    protected override void Evaluate()
    {
        if (Volatile.Read(ref rebuilding) != 0 && Interlocked.Exchange(ref rebuilding, 0) is var rebuild and not 0)
            Rebuild(rebuild);
        while (observableExpression is null && observableDelegateExpression is not null)
        {
            if (observableDelegateExpression.Evaluation.Fault is { } delegateFault)
            {
                Evaluation = (delegateFault, defaultResult);
                return;
            }
            CreateObservableExpression();
        }
        var (observableExpressionFault, observableExpressionResult) = observableExpression?.Evaluation ?? (null, null);
        if (observableExpressionFault is not null)
        {
            Evaluation = (observableExpressionFault, defaultResult);
        }
        else if (observableArguments is { } faultedArguments && FirstFault(faultedArguments) is { } observableArgumentFault)
        {
            Evaluation = (observableArgumentFault, defaultResult);
        }
        else
        {
            Evaluation = (null, observableExpressionResult);
        }
    }

    void IObservableExpressionDependent.OnDependencyValueContentsChanged(ObservableExpression dependency)
    {
        if (ReferenceEquals(dependency, observableExpression))
            PassOnContentsOf(dependency);
    }

    void IObservableExpressionDependent.OnDependencyEvaluationChanged(ObservableExpression dependency)
    {
        if (ReferenceEquals(dependency, observableExpression))
            EvaluateOnce();
        else
            RebuildFor(delegateChanged);
    }

    void RebuildFor(int change)
    {
        if (IsEvaluatingOnThisThread)
            return;
        Interlocked.Or(ref rebuilding, change);
        EvaluateOnce();
    }

    /// <summary>
    /// Rebuilds the body for what changed; the body before is let go of and then unsubscribed from, and what letting go of it throws is reported once the new body is built, so that it neither keeps the body from being rebuilt nor becomes the node's fault; the body is let go of with this invocation as what reports for it, so that a teardown left to another thread evaluating the body reports what it meets rather than throwing it into that thread's change
    /// </summary>
    void Rebuild(int rebuild)
    {
        ExceptionDispatchInfo? thrown = null;
        if (observableExpression is not null)
        {
            ReleaseOperand(observableExpression, observableExpressionSubscription, ref thrown);
            observableExpressionSubscription = null;
            observableExpression = null;
        }
        if ((rebuild & delegateChanged) != 0 || observableArguments is not { } faultCheckedArguments || FirstFault(faultCheckedArguments) is null)
            CreateObservableExpression();
        if (thrown is not null)
            ReportHousekeeping(thrown.SourceException);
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
                observableArgumentsList.Add(observer.GetObservableExpression(invocationExpressionArgument));
            }
            var arguments = new Arguments(this);
            for (int i = 0, ii = observableArgumentsList.Count; i < ii; ++i)
                if (observableArgumentsList[i] is { CanChange: true } observableArgument)
                    subscriptions[i] = observableArgument.SubscribeDependent(arguments);
        }
        if (observableArguments is not { } faultCheckedArguments || FirstFault(faultCheckedArguments) is null)
            CreateObservableExpression();
        EvaluateAsOwner();
    }
}
