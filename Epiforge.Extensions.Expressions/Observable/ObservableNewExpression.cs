namespace Epiforge.Extensions.Expressions.Observable;

sealed class ObservableNewExpression(ExpressionObserver observer, NewExpression newExpression) :
    ObservableExpression(observer, newExpression),
    IObservableExpressionDependent
{
    ReadOnlyCollection<ObservableExpression>? arguments;
    ObservableExpressionSubscription?[]? argumentSubscriptions;
    ConstructorInfo? constructor;
    FastInvoker? constructorInvoker;

    internal readonly NewExpression NewExpression = newExpression;

    internal bool ShouldConstructedValueBeDisposed =>
        NewExpression.Constructor is { } made ? observer.Options.IsConstructedTypeDisposed(made) : observer.Options.DisposeConstructedObjects;

    /// <summary>
    /// Produces a new instance without disturbing this observation's own evaluation
    /// </summary>
    /// <remarks>
    /// A member initialization observation constructs through this on every evaluation rather than reusing what this node last produced. Reusing it would alias one instance across every evaluation and across every other observation sharing this cached node, and a result whose reference never changes is a result the evaluation setter can never see as changed
    /// </remarks>
    [UnconditionalSuppressMessage("Trimming", "IL2072", Justification = "Only a value type is constructed without a constructor, and its default is its zeroed instance, which needs no constructor")]
    internal object? Construct() =>
        constructorInvoker is { } invoker ? Invoke(invoker, null, arguments) : Activator.CreateInstance(NewExpression.Type, arguments is { } evaluatedArguments ? EvaluationResults(evaluatedArguments) : []);

    protected override bool DisposeCore() =>
        RetiredWhere(observer.ExpressionDisposed(this));

    private protected override void TearDown()
    {
        ExceptionDispatchInfo? thrown = null;
        DisposeValueIfNecessaryAndPossible(ref thrown);
        if (arguments is not null)
            for (int i = 0, ii = arguments.Count; i < ii; ++i)
                ReleaseOperand(arguments[i], argumentSubscriptions?[i], ref thrown);
        thrown?.Throw();
    }

    protected override void Evaluate()
    {
        try
        {
            if (arguments is { } faultedArguments && FirstFault(faultedArguments) is { } argumentFault)
            {
                Evaluation = (argumentFault, defaultResult);
            }
            else
            {
                var value = Construct();
                Evaluation = (null, value);
            }
        }
        catch (Exception ex)
        {
            Evaluation = (ex, defaultResult);
        }
    }

    protected override bool GetShouldValueBeDisposed() =>
        ShouldConstructedValueBeDisposed;

    void IObservableExpressionDependent.OnDependencyEvaluationChanged(ObservableExpression dependency)
    {
        if (!dependency.IsMerelyEqual)
            EvaluateOnce();
    }

    /// <summary>
    /// Makes the object anew, but not one which is to be disposed of and was given the same, which would have been announced if it were another
    /// </summary>
    void IObservableExpressionDependent.OnDependencyValueContentsChanged(ObservableExpression dependency)
    {
        if (dependency.LastInside is Inside.Origin || CurrentEvaluation is not (null, IDisposable or IAsyncDisposable) || !ShouldConstructedValueBeDisposed)
            EvaluateOnce();
    }

    protected override void OnInitialization()
    {
        constructor = NewExpression.Constructor;
        constructorInvoker = constructor?.GetFastInvoker();
        var newExpressionArguments = NewExpression.Arguments;
        ObservableExpressionSubscription?[] subscriptions = newExpressionArguments.Count == 0 ? [] : new ObservableExpressionSubscription?[newExpressionArguments.Count];
        argumentSubscriptions = subscriptions;
        var argumentsList = new List<ObservableExpression>(newExpressionArguments.Count);
        arguments = argumentsList.AsReadOnly();
        for (int i = 0, ii = newExpressionArguments.Count; i < ii; ++i)
        {
            var newExpressionArgument = newExpressionArguments[i];
            var argument = observer.GetObservableExpression(newExpressionArgument);
            argumentsList.Add(argument);
            if (argument.CanChange)
                subscriptions[i] = argument.SubscribeDependent(this);
        }
        EvaluateAsOwner();
    }
}
