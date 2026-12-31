namespace Epiforge.Extensions.Expressions.Observable;

sealed class ObservableNewArrayInitExpression(ExpressionObserver observer, NewArrayExpression newArrayExpression) :
    ObservableExpression(observer, newArrayExpression),
    IObservableExpressionDependent
{
    Type? elementType;
    ReadOnlyCollection<ObservableExpression>? initializers;
    ObservableExpressionSubscription?[]? initializerSubscriptions;

    internal readonly NewArrayExpression NewArrayExpression = newArrayExpression;

    protected override bool DisposeCore() =>
        RetiredWhere(observer.ExpressionDisposed(this));

    private protected override void TearDown()
    {
        ExceptionDispatchInfo? thrown = null;
        if (initializers is not null)
            for (int i = 0, ii = initializers.Count; i < ii; ++i)
                ReleaseOperand(initializers[i], initializerSubscriptions?[i], ref thrown);
        thrown?.Throw();
    }

    [UnconditionalSuppressMessage("AOT", "IL3050", Justification = "The array is of the type the caller's expression already created with Expression.NewArrayInit, so whatever this needs the caller's own expression needed first")]
    protected override void Evaluate()
    {
        if (initializers is { } faultedInitializers && FirstFault(faultedInitializers) is { } initializerFault)
        {
            Evaluation = (initializerFault, defaultResult);
        }
        else
        {
            if (NewArrayExpression.NodeType is ExpressionType.NewArrayBounds)
            {
                Evaluation = EvaluationOfSized();
                return;
            }
            var array = Array.CreateInstance(elementType!, initializers?.Count ?? 0);
            for (int i = 0, ii = initializers?.Count ?? 0; i < ii; ++i)
                array.SetValue(initializers?[i].Evaluation.Result, i);
            Evaluation = (null, array);
        }
    }

    /// <summary>
    /// Makes an array of a size, whose operands say how long it is in each dimension
    /// </summary>
    [UnconditionalSuppressMessage("AOT", "IL3050", Justification = "The array is of the type the caller's expression already created with Expression.NewArrayBounds")]
    (Exception? Fault, object? Result) EvaluationOfSized()
    {
        var lengths = initializers!.Select(length => Convert.ToInt64(length.Evaluation.Result, CultureInfo.InvariantCulture)).ToArray();
        return Array.Exists(lengths, static length => length is < 0 or > int.MaxValue) ? (new OverflowException(), defaultResult) : (null, Array.CreateInstance(elementType!, lengths));
    }

    void IObservableExpressionDependent.OnDependencyEvaluationChanged(ObservableExpression dependency) =>
        EvaluateOnce();

    protected override void OnInitialization()
    {
        elementType = NewArrayExpression.Type.GetElementType();
        var newArrayExpressionInitializers = NewArrayExpression.Expressions;
        var subscriptions = new ObservableExpressionSubscription?[newArrayExpressionInitializers.Count];
        initializerSubscriptions = subscriptions;
        var initializersList = new List<ObservableExpression>(newArrayExpressionInitializers.Count);
        initializers = initializersList.AsReadOnly();
        for (int i = 0, ii = newArrayExpressionInitializers.Count; i < ii; ++i)
        {
            var newArrayExpressionInitializer = newArrayExpressionInitializers[i];
            var initializer = observer.GetObservableExpression(newArrayExpressionInitializer);
            initializersList.Add(initializer);
            if (initializer.CanChange)
                subscriptions[i] = initializer.SubscribeDependent(this);
        }
        EvaluateAsOwner();
    }
}
