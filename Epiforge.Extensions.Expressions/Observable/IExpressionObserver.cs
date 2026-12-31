namespace Epiforge.Extensions.Expressions.Observable;

/// <summary>
/// Represents an observer of expressions
/// </summary>
/// <remarks>
/// A lambda expression is followed through what it reads itself: properties, indexers, and the collections it calls a method on or gives to a method, a delegate or an operator. What those read inside isn't seen. An object which the lambda makes and which is to be disposed of stays as long as its constructor is given the same, and any other until the lambda is evaluated again. What changes inside a collection which a constructor is given doesn't count, unless that is a captured variable, a query which the lambda makes, or the element or argument itself, for which nobody else can say so. What can't be followed is refused with a <see cref="NotSupportedException"/> when the observation is made: a lambda which isn't given to a query, a block, a loop or a switch, an assignment, and an initializer of something to be disposed of.
/// </remarks>
public interface IExpressionObserver
{
    /// <summary>
    /// Gets how many observed expressions of this observer were handed out and not disposed of yet, those behind conditions which are still waited for included
    /// </summary>
    /// <remarks>
    /// This is for finding leaks in tests. An expression is no longer counted once its <see cref="IDisposable.Dispose"/> has returned.
    /// </remarks>
    int ExpressionsHeld { get; }

    /// <summary>
    /// Occurs when the library caught an exception of code which is not its own, which it keeps from whoever made the change
    /// </summary>
    /// <remarks>
    /// Handle this when you begin to use an observer. An exception which no handler marks as handled is thrown again on the thread pool, which ends the program.
    /// </remarks>
    event EventHandler<ObserverUnhandledExceptionEventArgs>? UnhandledException;

    /// <summary>
    /// Returns a task which completes once a condition holds, at once if it does already
    /// </summary>
    /// <param name="condition">The condition</param>
    /// <remarks>
    /// If the condition throws, the task has that fault. One which a change reaches by several paths may hold for a moment in between, and the task completes then too. If a change has it hold, the task completes only after the thread which made that has told of all of it, so don't block on it in a handler.
    /// </remarks>
    Task ConditionAsync(Expression<Func<bool>> condition);

    /// <summary>
    /// Returns a task which completes once a condition holds, at once if it does already
    /// </summary>
    /// <param name="condition">The condition</param>
    /// <param name="cancellationToken">A token which may cancel awaiting the condition</param>
    /// <remarks>
    /// If the condition throws, the task has that fault. One which a change reaches by several paths may hold for a moment in between, and the task completes then too. If a change has it hold, the task completes only after the thread which made that has told of all of it, so don't block on it in a handler. When it is canceled, what the condition reads is let go of in the synchronization context this was called in, or, if there was none, at the next change of something the condition reads. It may be canceled on any thread at any time.
    /// </remarks>
    Task ConditionAsync(Expression<Func<bool>> condition, CancellationToken cancellationToken);

    /// <summary>
    /// Observes what a lambda expression yields
    /// </summary>
    /// <typeparam name="TResult">The type of what it yields</typeparam>
    /// <param name="lambdaExpression">The lambda expression</param>
    /// <param name="arguments">Its arguments</param>
    /// <returns>An observation belonging to the caller alone, who disposes of it</returns>
    /// <exception cref="ArgumentException">The lambda expression takes another number of arguments</exception>
    /// <exception cref="InvalidOperationException">What it yields can't be converted to <typeparamref name="TResult"/></exception>
    /// <exception cref="NotSupportedException">It can't be observed</exception>
    [return: DisposeWhenDiscarded]
    IObservableExpression<TResult> Observe<TResult>(LambdaExpression lambdaExpression, params object?[] arguments);

    /// <summary>
    /// Observes what a lambda expression yields
    /// </summary>
    /// <typeparam name="TResult">The type of what it yields</typeparam>
    /// <param name="expression">The lambda expression</param>
    /// <returns>An observation belonging to the caller alone, who disposes of it</returns>
    [return: DisposeWhenDiscarded]
    IObservableExpression<TResult> Observe<TResult>(Expression<Func<TResult>> expression);

    /// <summary>
    /// Observes what a lambda expression yields
    /// </summary>
    /// <typeparam name="TArgument">The type of the argument</typeparam>
    /// <typeparam name="TResult">The type of what it yields</typeparam>
    /// <param name="expression">The lambda expression</param>
    /// <param name="argument">Its argument</param>
    /// <returns>An observation belonging to the caller alone, who disposes of it</returns>
    [return: DisposeWhenDiscarded]
    IObservableExpression<TArgument, TResult> Observe<TArgument, TResult>(Expression<Func<TArgument, TResult>> expression, TArgument argument);

    /// <summary>
    /// Observes what a lambda expression yields
    /// </summary>
    /// <typeparam name="TArgument1">The type of argument 1</typeparam>
    /// <typeparam name="TArgument2">The type of argument 2</typeparam>
    /// <typeparam name="TResult">The type of what it yields</typeparam>
    /// <param name="expression">The lambda expression</param>
    /// <param name="argument1">Argument 1</param>
    /// <param name="argument2">Argument 2</param>
    /// <returns>An observation belonging to the caller alone, who disposes of it</returns>
    [return: DisposeWhenDiscarded]
    IObservableExpression<TArgument1, TArgument2, TResult> Observe<TArgument1, TArgument2, TResult>(Expression<Func<TArgument1, TArgument2, TResult>> expression, TArgument1 argument1, TArgument2 argument2);

    /// <summary>
    /// Observes what a lambda expression yields
    /// </summary>
    /// <typeparam name="TArgument1">The type of argument 1</typeparam>
    /// <typeparam name="TArgument2">The type of argument 2</typeparam>
    /// <typeparam name="TArgument3">The type of argument 3</typeparam>
    /// <typeparam name="TResult">The type of what it yields</typeparam>
    /// <param name="expression">The lambda expression</param>
    /// <param name="argument1">Argument 1</param>
    /// <param name="argument2">Argument 2</param>
    /// <param name="argument3">Argument 3</param>
    /// <returns>An observation belonging to the caller alone, who disposes of it</returns>
    [return: DisposeWhenDiscarded]
    IObservableExpression<TArgument1, TArgument2, TArgument3, TResult> Observe<TArgument1, TArgument2, TArgument3, TResult>(Expression<Func<TArgument1, TArgument2, TArgument3, TResult>> expression, TArgument1 argument1, TArgument2 argument2, TArgument3 argument3);

    /// <summary>
    /// Observes what a lambda expression yields, without giving it to <see cref="ExpressionObserverOptions.Optimizer"/>
    /// </summary>
    /// <typeparam name="TResult">The type of what it yields</typeparam>
    /// <param name="lambdaExpression">The lambda expression</param>
    /// <param name="arguments">Its arguments</param>
    /// <returns>An observation belonging to the caller alone, who disposes of it</returns>
    [return: DisposeWhenDiscarded]
    IObservableExpression<TResult> ObserveWithoutOptimization<TResult>(LambdaExpression lambdaExpression, params object?[] arguments);

    /// <summary>
    /// Observes what a lambda expression yields, without giving it to <see cref="ExpressionObserverOptions.Optimizer"/>
    /// </summary>
    /// <typeparam name="TResult">The type of what it yields</typeparam>
    /// <param name="expression">The lambda expression</param>
    /// <returns>An observation belonging to the caller alone, who disposes of it</returns>
    [return: DisposeWhenDiscarded]
    IObservableExpression<TResult> ObserveWithoutOptimization<TResult>(Expression<Func<TResult>> expression);

    /// <summary>
    /// Observes what a lambda expression yields, without giving it to <see cref="ExpressionObserverOptions.Optimizer"/>
    /// </summary>
    /// <typeparam name="TArgument">The type of the argument</typeparam>
    /// <typeparam name="TResult">The type of what it yields</typeparam>
    /// <param name="expression">The lambda expression</param>
    /// <param name="argument">Its argument</param>
    /// <returns>An observation belonging to the caller alone, who disposes of it</returns>
    [return: DisposeWhenDiscarded]
    IObservableExpression<TArgument, TResult> ObserveWithoutOptimization<TArgument, TResult>(Expression<Func<TArgument, TResult>> expression, TArgument argument);

    /// <summary>
    /// Observes what a lambda expression yields, without giving it to <see cref="ExpressionObserverOptions.Optimizer"/>
    /// </summary>
    /// <typeparam name="TArgument1">The type of argument 1</typeparam>
    /// <typeparam name="TArgument2">The type of argument 2</typeparam>
    /// <typeparam name="TResult">The type of what it yields</typeparam>
    /// <param name="expression">The lambda expression</param>
    /// <param name="argument1">Argument 1</param>
    /// <param name="argument2">Argument 2</param>
    /// <returns>An observation belonging to the caller alone, who disposes of it</returns>
    [return: DisposeWhenDiscarded]
    IObservableExpression<TArgument1, TArgument2, TResult> ObserveWithoutOptimization<TArgument1, TArgument2, TResult>(Expression<Func<TArgument1, TArgument2, TResult>> expression, TArgument1 argument1, TArgument2 argument2);

    /// <summary>
    /// Observes what a lambda expression yields, without giving it to <see cref="ExpressionObserverOptions.Optimizer"/>
    /// </summary>
    /// <typeparam name="TArgument1">The type of argument 1</typeparam>
    /// <typeparam name="TArgument2">The type of argument 2</typeparam>
    /// <typeparam name="TArgument3">The type of argument 3</typeparam>
    /// <typeparam name="TResult">The type of what it yields</typeparam>
    /// <param name="expression">The lambda expression</param>
    /// <param name="argument1">Argument 1</param>
    /// <param name="argument2">Argument 2</param>
    /// <param name="argument3">Argument 3</param>
    /// <returns>An observation belonging to the caller alone, who disposes of it</returns>
    [return: DisposeWhenDiscarded]
    IObservableExpression<TArgument1, TArgument2, TArgument3, TResult> ObserveWithoutOptimization<TArgument1, TArgument2, TArgument3, TResult>(Expression<Func<TArgument1, TArgument2, TArgument3, TResult>> expression, TArgument1 argument1, TArgument2 argument2, TArgument3 argument3);
}
