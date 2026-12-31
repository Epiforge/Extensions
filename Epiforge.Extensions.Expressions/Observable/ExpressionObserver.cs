namespace Epiforge.Extensions.Expressions.Observable;

/// <summary>
/// Observes expressions
/// </summary>
public sealed partial class ExpressionObserver :
    IExpressionObserver
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ExpressionObserver"/> class
    /// </summary>
    public ExpressionObserver() :
        this(new ExpressionObserverOptions())
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="ExpressionObserver"/> class with options
    /// </summary>
    /// <param name="options">The options, which are copied</param>
    public ExpressionObserver(ExpressionObserverOptions options)
    {
        queries = new(options);
        queries.UnhandledException += (_, e) => UnhandledException?.Invoke(this, e);
    }

    readonly CollectionObserver queries;

    internal ExpressionObserverOptions Options =>
        queries.Options;

    /// <inheritdoc/>
    public int ExpressionsHeld =>
        queries.QueriesHeld;

    /// <inheritdoc/>
    public event EventHandler<ObserverUnhandledExceptionEventArgs>? UnhandledException;

    /// <inheritdoc/>
    public Task ConditionAsync(Expression<Func<bool>> condition) =>
        ConditionAsync(condition, CancellationToken.None);

    /// <inheritdoc/>
    public Task ConditionAsync(Expression<Func<bool>> condition, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(condition);
        if (cancellationToken.IsCancellationRequested)
            return Task.FromCanceled(cancellationToken);
        if (cancellationToken.CanBeCanceled)
            condition = condition.Update(Expression.OrElse(Expression.Property(Expression.Constant(cancellationToken), typeof(CancellationToken).GetProperty(nameof(CancellationToken.IsCancellationRequested))!), condition.Body), condition.Parameters);
        return new Condition(Observe(condition), cancellationToken).Task;
    }

    /// <summary>
    /// Puts what stands for them in the place of a lambda's parameters
    /// </summary>
    static Expression Given(LambdaExpression expression, Func<int, Type, Expression> argument) =>
        new Replacer(expression.Parameters.Select((parameter, i) => (parameter, i)).ToDictionary(one => one.parameter, one => argument(one.i, one.parameter.Type))).Visit(expression.Body);

    /// <summary>
    /// Has a lambda read its arguments as the fields of one tuple
    /// </summary>
    [DynamicDependency(DynamicallyAccessedMemberTypes.PublicFields, typeof(ValueTuple<,>))]
    [DynamicDependency(DynamicallyAccessedMemberTypes.PublicFields, typeof(ValueTuple<,,>))]
    [UnconditionalSuppressMessage("Trimming", "IL2026", Justification = "The fields of both tuples are kept")]
    static (ParameterExpression, Expression) GivenFields<TArguments>(LambdaExpression expression)
    {
        var given = Expression.Parameter(typeof(TArguments));
        return (given, Given(expression, (i, _) => Expression.Field(given, $"Item{i + 1}")));
    }

    /// <inheritdoc/>
    [return: DisposeWhenDiscarded]
    public IObservableExpression<TResult> Observe<TResult>(LambdaExpression lambdaExpression, params object?[] arguments)
    {
        ArgumentNullException.ThrowIfNull(lambdaExpression);
        return ObserveWithoutOptimization<TResult>(queries.Plans.Optimized(lambdaExpression), arguments);
    }

    /// <inheritdoc/>
    [return: DisposeWhenDiscarded]
    public IObservableExpression<TResult> Observe<TResult>(Expression<Func<TResult>> expression)
    {
        ArgumentNullException.ThrowIfNull(expression);
        return ObserveWithoutOptimization(queries.Plans.Optimized(expression));
    }

    /// <inheritdoc/>
    [return: DisposeWhenDiscarded]
    public IObservableExpression<TArgument, TResult> Observe<TArgument, TResult>(Expression<Func<TArgument, TResult>> expression, TArgument argument)
    {
        ArgumentNullException.ThrowIfNull(expression);
        return ObserveWithoutOptimization(queries.Plans.Optimized(expression), argument);
    }

    /// <inheritdoc/>
    [return: DisposeWhenDiscarded]
    public IObservableExpression<TArgument1, TArgument2, TResult> Observe<TArgument1, TArgument2, TResult>(Expression<Func<TArgument1, TArgument2, TResult>> expression, TArgument1 argument1, TArgument2 argument2)
    {
        ArgumentNullException.ThrowIfNull(expression);
        return ObserveWithoutOptimization(queries.Plans.Optimized(expression), argument1, argument2);
    }

    /// <inheritdoc/>
    [return: DisposeWhenDiscarded]
    public IObservableExpression<TArgument1, TArgument2, TArgument3, TResult> Observe<TArgument1, TArgument2, TArgument3, TResult>(Expression<Func<TArgument1, TArgument2, TArgument3, TResult>> expression, TArgument1 argument1, TArgument2 argument2, TArgument3 argument3)
    {
        ArgumentNullException.ThrowIfNull(expression);
        return ObserveWithoutOptimization(queries.Plans.Optimized(expression), argument1, argument2, argument3);
    }

    /// <inheritdoc/>
    [return: DisposeWhenDiscarded]
    public IObservableExpression<TResult> ObserveWithoutOptimization<TResult>(LambdaExpression lambdaExpression, params object?[] arguments)
    {
        ArgumentNullException.ThrowIfNull(lambdaExpression);
        ArgumentNullException.ThrowIfNull(arguments);
        if (arguments.Length != lambdaExpression.Parameters.Count)
            throw new ArgumentException($"{lambdaExpression} takes {lambdaExpression.Parameters.Count} arguments", nameof(arguments));
        arguments = [.. arguments];
        var observed = Observing(arguments, queries.Plans.ReadOnce<object?[], TResult>(lambdaExpression, static lambda =>
        {
            var given = Expression.Parameter(typeof(object?[]));
            var body = Given(lambda, (i, type) => Expression.Convert(Expression.ArrayIndex(given, Expression.Constant(i)), type));
            return (given, body.Type == typeof(TResult) ? body : Expression.Convert(body, typeof(TResult)));
        }));
        return observed.Hand(new ExpressionHandleOfAny<TResult>(observed, this, arguments));
    }

    /// <inheritdoc/>
    [return: DisposeWhenDiscarded]
    public IObservableExpression<TResult> ObserveWithoutOptimization<TResult>(Expression<Func<TResult>> expression)
    {
        ArgumentNullException.ThrowIfNull(expression);
        var observed = Observing(null, queries.Plans.Read<object?, TResult>(Expression.Parameter(typeof(object)), expression.Body));
        return observed.Hand(new ExpressionHandleOfAny<TResult>(observed, this, []));
    }

    /// <inheritdoc/>
    [return: DisposeWhenDiscarded]
    public IObservableExpression<TArgument, TResult> ObserveWithoutOptimization<TArgument, TResult>(Expression<Func<TArgument, TResult>> expression, TArgument argument)
    {
        ArgumentNullException.ThrowIfNull(expression);
        var observed = Observing(argument, queries.Plans.ReadOnce<TArgument, TResult>(expression, static lambda => (lambda.Parameters[0], lambda.Body)));
        return observed.Hand(new ExpressionHandle<TArgument, TResult>(observed, this, argument));
    }

    /// <inheritdoc/>
    [return: DisposeWhenDiscarded]
    public IObservableExpression<TArgument1, TArgument2, TResult> ObserveWithoutOptimization<TArgument1, TArgument2, TResult>(Expression<Func<TArgument1, TArgument2, TResult>> expression, TArgument1 argument1, TArgument2 argument2)
    {
        ArgumentNullException.ThrowIfNull(expression);
        var observed = Observing((argument1, argument2), queries.Plans.ReadOnce<(TArgument1, TArgument2), TResult>(expression, GivenFields<(TArgument1, TArgument2)>));
        return observed.Hand(new ExpressionHandle<TArgument1, TArgument2, TResult>(observed, this, (argument1, argument2)));
    }

    /// <inheritdoc/>
    [return: DisposeWhenDiscarded]
    public IObservableExpression<TArgument1, TArgument2, TArgument3, TResult> ObserveWithoutOptimization<TArgument1, TArgument2, TArgument3, TResult>(Expression<Func<TArgument1, TArgument2, TArgument3, TResult>> expression, TArgument1 argument1, TArgument2 argument2, TArgument3 argument3)
    {
        ArgumentNullException.ThrowIfNull(expression);
        var observed = Observing((argument1, argument2, argument3), queries.Plans.ReadOnce<(TArgument1, TArgument2, TArgument3), TResult>(expression, GivenFields<(TArgument1, TArgument2, TArgument3)>));
        return observed.Hand(new ExpressionHandle<TArgument1, TArgument2, TArgument3, TResult>(observed, this, (argument1, argument2, argument3)));
    }

    Observed<T, TResult> Observing<T, TResult>(T argument, Reading<T, TResult> lambda)
    {
        var observed = new Observed<T, TResult>(new One<T>(queries, argument), lambda);
        observed.Start();
        return observed;
    }
}
