namespace Epiforge.Extensions.Expressions.Observable.Query;

/// <summary>
/// What a consumer holds of an observed expression
/// </summary>
abstract class ExpressionHandle<TResult>(Query<TResult> query, ExpressionObserver observer) :
    ScalarHandle<TResult>(query),
    IObservableExpression<TResult>
{
    public abstract IReadOnlyList<object?> Arguments { get; }

    public IExpressionObserver Observer =>
        observer;
}

sealed class ExpressionHandleOfAny<TResult>(Query<TResult> query, ExpressionObserver observer, object?[] arguments) :
    ExpressionHandle<TResult>(query, observer)
{
    public override IReadOnlyList<object?> Arguments { get; } = Array.AsReadOnly(arguments);
}

sealed class ExpressionHandle<TArgument, TResult>(Query<TResult> query, ExpressionObserver observer, TArgument argument) :
    ExpressionHandle<TResult>(query, observer),
    IObservableExpression<TArgument, TResult>
{
    public TArgument Argument =>
        argument;

    public override IReadOnlyList<object?> Arguments =>
        [argument];
}

sealed class ExpressionHandle<TArgument1, TArgument2, TResult>(Query<TResult> query, ExpressionObserver observer, (TArgument1 First, TArgument2 Second) arguments) :
    ExpressionHandle<TResult>(query, observer),
    IObservableExpression<TArgument1, TArgument2, TResult>
{
    public TArgument1 Argument1 =>
        arguments.First;

    public TArgument2 Argument2 =>
        arguments.Second;

    public override IReadOnlyList<object?> Arguments =>
        [arguments.First, arguments.Second];
}

sealed class ExpressionHandle<TArgument1, TArgument2, TArgument3, TResult>(Query<TResult> query, ExpressionObserver observer, (TArgument1 First, TArgument2 Second, TArgument3 Third) arguments) :
    ExpressionHandle<TResult>(query, observer),
    IObservableExpression<TArgument1, TArgument2, TArgument3, TResult>
{
    public TArgument1 Argument1 =>
        arguments.First;

    public TArgument2 Argument2 =>
        arguments.Second;

    public TArgument3 Argument3 =>
        arguments.Third;

    public override IReadOnlyList<object?> Arguments =>
        [arguments.First, arguments.Second, arguments.Third];
}
