namespace Epiforge.Extensions.Expressions.Observable;

sealed class ObservableCoalesceExpression(ExpressionObserver observer, BinaryExpression binaryExpression) :
    ObservableBinaryExpression(observer, binaryExpression)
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
            }
            else
            {
                if (leftResult is not null)
                {
                    var value = conversionDelegate is null ? leftResult : conversionDelegate(leftResult);
                    Evaluation = (null, value);
                }
                else
                {
                    isTakingRightArm = right is null;
                    var (rightFault, rightResult) = EvaluationOfRightArm();
                    isTakingRightArm = false;
                    if (rightFault is not null)
                    {
                        Evaluation = (rightFault, defaultResult);
                    }
                    else
                    {
                        Evaluation = (null, rightResult);
                    }
                }
            }
        }
        catch (Exception ex) when (!isTakingRightArm)
        {
            Evaluation = (ex, defaultResult);
        }
    }

    [UnconditionalSuppressMessage("AOT", "IL3050", Justification = "Both types are in the caller's expression, and the lambda is interpreted where no code can be generated")]
    protected override void OnInitialization()
    {
        base.OnInitialization();
        if (BinaryExpression.Conversion is { } conversion)
            conversionDelegate = conversionDelegates.GetValue(conversion, ConversionDelegatesFactory);
        else if ((Nullable.GetUnderlyingType(BinaryExpression.Left.Type) ?? BinaryExpression.Left.Type) is var type && type.IsValueType && type != (Nullable.GetUnderlyingType(BinaryExpression.Type) ?? BinaryExpression.Type))
            conversionDelegate = ConversionDelegatesFactory(Expression.Lambda(Expression.Convert(Expression.Parameter(type) is var given ? given : given, BinaryExpression.Type), given));
        EvaluateAsBuilt();
        ThrowIfUntakenAndUnobservable(right, BinaryExpression.Right);
    }
}
