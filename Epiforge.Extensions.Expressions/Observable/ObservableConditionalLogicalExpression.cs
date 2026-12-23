namespace Epiforge.Extensions.Expressions.Observable;

/// <summary>
/// Observes a conditional logical operator over a type which defines operators true and false: each evaluation reads the left operand and asks the one of them which applies whether it decides alone, in which case it is passed on, and otherwise reads the right operand and calls the operator which combines the two
/// </summary>
sealed class ObservableConditionalLogicalExpression(ExpressionObserver observer, BinaryExpression binaryExpression, bool deferEvaluation) :
    ObservableBinaryExpression(observer, binaryExpression, deferEvaluation)
{
    sealed record Operators(Func<object?, object?> Decides, Func<object?, object?, object?> Combine);

    static readonly ConcurrentDictionary<(MethodInfo Method, ExpressionType NodeType), Operators> operators = new();

    /// <summary>
    /// Asks an operand by the operator which decides alone, looked for as it was when the expression was made: on the type which declares the operator that combines, and then on each of its base classes
    /// </summary>
    [UnconditionalSuppressMessage("Trimming", "IL2075", Justification = "The expression could not have been made unless the very operator looked for here was found on the same types")]
    static UnaryExpression Deciding(Expression operand, MethodInfo combining, bool isAnd)
    {
        for (var type = combining.DeclaringType; type is not null; type = type.BaseType)
            if (type.GetMethod(isAnd ? "op_False" : "op_True", BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Static, null, [type], null) is { IsSpecialName: true } method)
                return isAnd ? Expression.IsFalse(Expression.Convert(operand, type), method) : Expression.IsTrue(Expression.Convert(operand, type), method);
        throw new NotSupportedException($"{combining.DeclaringType} has no operator {(isAnd ? "false" : "true")}");
    }

    static Operators OperatorsValueFactory((MethodInfo Method, ExpressionType NodeType) key)
    {
        var type = key.Method.ReturnType;
        var left = Expression.Parameter(typeof(object));
        var right = Expression.Parameter(typeof(object));
        var leftConversion = Expression.Convert(left, type);
        var rightConversion = Expression.Convert(right, type);
        var isAnd = key.NodeType is ExpressionType.AndAlso;
        var decides = Expression.Lambda<Func<object?, object?>>(BooleanBoxes.Convert(Deciding(left, key.Method, isAnd)), left);
        var combine = Expression.Lambda<Func<object?, object?, object?>>(Expression.Convert(isAnd ? Expression.And(leftConversion, rightConversion, key.Method) : Expression.Or(leftConversion, rightConversion, key.Method), typeof(object)), left, right);
#if IS_NET_8_0_OR_GREATER
        if (!RuntimeFeature.IsDynamicCodeSupported && ClosureCompiler.TryCompile(decides) is { } decidesClosures && ClosureCompiler.TryCompile(combine) is { } combineClosures)
            return new(decidesClosures.Invoke, combineClosures.Invoke);
#endif
        return new(decides.Compile(), combine.Compile());
    }

    /// <summary>
    /// The value held where the operator made it, rather than handed back an operand or was not called
    /// </summary>
    object? made;
    /// <summary>
    /// What <see cref="made"/> was until the value being taken came, while it is being taken
    /// </summary>
    object? madeBefore;
    Operators? operatorsOfType;

    protected override void Evaluate()
    {
        var (leftFault, leftResult) = left?.Evaluation ?? (null, null);
        if (leftFault is not null)
        {
            Take(leftFault, defaultResult, false);
            observer.TraceLogger.WhenTracing()?.LogTrace(EventIds.Epiforge_Extensions_Expressions_ExpressionFaulted, leftFault, "{BinaryExpression} left-hand operand faulted: {Fault}", BinaryExpression, leftFault);
            return;
        }
        var isLifted = BinaryExpression.IsLifted;
        try
        {
            if (isLifted && leftResult is null || operatorsOfType!.Decides(leftResult) is true)
            {
                Take(null, leftResult, false);
                observer.TraceLogger.WhenTracing()?.LogTrace(EventIds.Epiforge_Extensions_Expressions_ExpressionEvaluated, "{BinaryExpression} evaluated: {Value}", BinaryExpression, leftResult);
                return;
            }
        }
        catch (Exception ex)
        {
            Fault(ex);
            return;
        }
        var (rightFault, rightResult) = EvaluationOfRightArm();
        if (IsRetired)
            return;
        if (rightFault is not null)
        {
            Take(rightFault, defaultResult, false);
            observer.TraceLogger.WhenTracing()?.LogTrace(EventIds.Epiforge_Extensions_Expressions_ExpressionFaulted, rightFault, "{BinaryExpression} right-hand operand faulted: {Fault}", BinaryExpression, rightFault);
            return;
        }
        try
        {
            var value = isLifted && rightResult is null ? null : operatorsOfType.Combine(leftResult, rightResult);
            if (couldHandBack)
                value = MadeInstance.HandedBack(MadeInstance.HandedBack(value, rightResult), leftResult);
            Take(null, value, !ReferenceEquals(value, leftResult) && !ReferenceEquals(value, rightResult));
            observer.TraceLogger.WhenTracing()?.LogTrace(EventIds.Epiforge_Extensions_Expressions_ExpressionEvaluated, "{BinaryExpression} evaluated: {Value}", BinaryExpression, value);
        }
        catch (Exception ex)
        {
            Fault(ex);
        }
    }

    void Fault(Exception fault)
    {
        Take(fault, defaultResult, false);
        observer.TraceLogger.WhenTracing()?.LogTrace(EventIds.Epiforge_Extensions_Expressions_ExpressionFaulted, fault, "{BinaryExpression} faulted: {Fault}", BinaryExpression, fault);
    }

    private protected override bool IsToBeDisposed(object value) =>
        (ReferenceEquals(value, made) || ReferenceEquals(value, madeBefore)) && GetShouldValueBeDisposed();

    protected override void OnInitialization()
    {
        operatorsOfType = operators.GetOrAdd((BinaryExpression.Method!, BinaryExpression.NodeType), OperatorsValueFactory);
        base.OnInitialization();
    }

    /// <summary>
    /// Takes an evaluation, telling apart meanwhile what the operator made, now and before, from the operands passed on, which are not this node's to dispose of
    /// </summary>
    void Take(Exception? fault, object? result, bool isMade)
    {
        madeBefore = made;
        made = isMade ? result : null;
        try
        {
            Evaluation = (fault, result);
        }
        finally
        {
            var held = CurrentEvaluation.Result;
            if (!ReferenceEquals(held, made))
                made = ReferenceEquals(held, madeBefore) ? madeBefore : null;
            madeBefore = null;
        }
    }
}
