namespace Epiforge.Extensions.Expressions.Observable;

/// <summary>
/// A direct observation whose consumer decides by a comparer of its own whether a result changed, which is why it is a type of its own: an observation of any other consumer does none of this
/// </summary>
sealed class ComparingDirectObservableExpression<TArgument, TResult> :
    DirectObservableExpression<TArgument, TResult>,
    IEvaluationAnnouncer
{
    internal ComparingDirectObservableExpression(ExpressionObserver observer, DirectEvaluator<TArgument, TResult> evaluator, TArgument argument, object?[] state) :
        base(observer, evaluator, argument, state)
    {
    }

    protected override void Evaluate()
    {
        if (IdentityFaulted)
            return;
        try
        {
            MarkRemakes();
            var value = evaluator.Evaluate(argument, state, evaluator.Constants);
            TakeCompared(value, evaluator.ResultComparer!);
            observer.TraceLogger.WhenTracing()?.LogTrace(EventIds.Epiforge_Extensions_Expressions_ExpressionEvaluated, "{Expression} evaluated directly: {Value}", Expression, value);
        }
        catch (Exception ex)
        {
            Evaluation = (ex, defaultResult);
            observer.TraceLogger.WhenTracing()?.LogTrace(EventIds.Epiforge_Extensions_Expressions_ExpressionFaulted, ex, "{Expression} faulted: {Fault}", Expression, ex);
        }
    }

    bool IEvaluationAnnouncer.ResultEquals(object? x, object? y) =>
        ComparedResultEquals(x, y);
}

/// <summary>
/// A direct observation deferring one or more of its operands whose consumer decides by a comparer of its own whether a result changed, which is why it is a type of its own: an observation of any other consumer does none of this
/// </summary>
sealed class ComparingDeferringDirectObservableExpression<TArgument, TResult> :
    DeferringDirectObservableExpression<TArgument, TResult>,
    IEvaluationAnnouncer
{
    internal ComparingDeferringDirectObservableExpression(ExpressionObserver observer, DirectEvaluator<TArgument, TResult> evaluator, TArgument argument, object?[] state) :
        base(observer, evaluator, argument, state)
    {
    }

    protected override void Evaluate() =>
        EvaluateComparing();

    bool IEvaluationAnnouncer.ResultEquals(object? x, object? y) =>
        ComparedResultEquals(x, y);
}

/// <summary>
/// A direct observation following one or more links whose consumer decides by a comparer of its own whether a result changed, which is why it is a type of its own: an observation of any other consumer does none of this
/// </summary>
[SuppressMessage("Maintainability", "CA1501: Avoid excessive inheritance", Justification = "each level keeps what it adds out of the observations which need none of it")]
sealed class ComparingLinkingDirectObservableExpression<TArgument, TResult> :
    LinkingDirectObservableExpression<TArgument, TResult>,
    IEvaluationAnnouncer
{
    internal ComparingLinkingDirectObservableExpression(ExpressionObserver observer, DirectEvaluator<TArgument, TResult> evaluator, TArgument argument, object?[] state) :
        base(observer, evaluator, argument, state)
    {
    }

    protected override void Evaluate()
    {
        EvaluateComparing();
        LetGoOfLeft();
    }

    bool IEvaluationAnnouncer.ResultEquals(object? x, object? y) =>
        ComparedResultEquals(x, y);
}
