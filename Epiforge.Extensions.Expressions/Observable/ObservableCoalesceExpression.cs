namespace Epiforge.Extensions.Expressions.Observable;

sealed class ObservableCoalesceExpression(ExpressionObserver observer, BinaryExpression binaryExpression, bool deferEvaluation) :
    ObservableBinaryExpression(observer, binaryExpression, deferEvaluation)
{
    #region Delegates

    delegate object? UnaryOperationDelegate(object? operand);

    #endregion Delegates

    /// <summary>
    /// The delegate compiled of each conversion, which every observation of the expression the conversion is in shares, weakly, so that what the conversion captured is let go of as the consumer lets go of the conversion
    /// </summary>
    static readonly ConditionalWeakTable<LambdaExpression, UnaryOperationDelegate> conversionDelegates = [];

    static UnaryOperationDelegate ConversionDelegatesFactory(LambdaExpression lambdaExpression)
    {
        var parameter = Expression.Parameter(typeof(object));
        var conversion = Expression.Lambda<UnaryOperationDelegate>(BooleanBoxes.Convert(Expression.Invoke(lambdaExpression, Expression.Convert(parameter, lambdaExpression.Parameters[0].Type))), parameter);
#if IS_NET_8_0_OR_GREATER
        if (!RuntimeFeature.IsDynamicCodeSupported && ClosureCompiler.TryCompile(conversion) is { } closures)
            return closures.Invoke;
#endif
        return conversion.Compile();
    }

    UnaryOperationDelegate? conversionDelegate;

    protected override void Evaluate()
    {
        var isTakingRightArm = false;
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
                if (leftResult is not null)
                {
                    var value = conversionDelegate is null ? leftResult : conversionDelegate(leftResult);
                    Evaluation = (null, value);
                    observer.TraceLogger.WhenTracing()?.LogTrace(EventIds.Epiforge_Extensions_Expressions_ExpressionEvaluated, "{BinaryExpression} evaluated: {Value}", BinaryExpression, value);
                }
                else
                {
                    isTakingRightArm = right is null;
                    var (rightFault, rightResult) = EvaluationOfRightArm();
                    isTakingRightArm = false;
                    if (rightFault is not null)
                    {
                        Evaluation = (rightFault, defaultResult);
                        observer.TraceLogger.WhenTracing()?.LogTrace(EventIds.Epiforge_Extensions_Expressions_ExpressionFaulted, rightFault, "{BinaryExpression} right-hand operand faulted: {Fault}", BinaryExpression, rightFault);
                    }
                    else
                    {
                        Evaluation = (null, rightResult);
                        observer.TraceLogger.WhenTracing()?.LogTrace(EventIds.Epiforge_Extensions_Expressions_ExpressionEvaluated, "{BinaryExpression} evaluated: {Value}", BinaryExpression, rightResult);
                    }
                }
            }
        }
        catch (Exception ex) when (!isTakingRightArm)
        {
            Evaluation = (ex, defaultResult);
            observer.TraceLogger.WhenTracing()?.LogTrace(EventIds.Epiforge_Extensions_Expressions_ExpressionFaulted, ex, "{BinaryExpression} faulted: {Fault}", BinaryExpression, ex);
        }
    }

    protected override void OnInitialization()
    {
        base.OnInitialization();
        if (BinaryExpression.Conversion is { } conversion)
            conversionDelegate = conversionDelegates.GetValue(conversion, ConversionDelegatesFactory);
        EvaluateAsBuilt();
        ThrowIfUntakenAndUnobservable(right, BinaryExpression.Right);
    }
}
