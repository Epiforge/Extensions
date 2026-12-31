namespace Epiforge.Extensions.Expressions.Tests;

[TestClass]
public class OneObserverIsMadeWithTheOther
{
    [TestMethod]
    public void AndHasItsOptions()
    {
        var expressions = new ExpressionObserver(new() { Optimizer = Double });
        var observer = new CollectionObserver(expressions);
        Assert.AreSame(expressions, observer.ExpressionObserver);
        CollectionAssert.AreEqual(new[] { 2 }, observer.ObserveReadOnlyList<int>([1]).ObserveSelect(one => one).ToList());
    }

    [TestMethod]
    public void OrMakesOneWithItsOwn()
    {
        var observer = new CollectionObserver(new ExpressionObserverOptions { Optimizer = Double });
        Assert.AreSame(observer.ExpressionObserver, observer.ExpressionObserver);
        Assert.AreEqual(2, observer.ExpressionObserver.Observe(one => one, 1).Evaluation.Result);
        Assert.AreEqual(1, new CollectionObserver().ExpressionObserver.Observe(one => one, 1).Evaluation.Result);
    }

    [TestMethod]
    public void ButNotWithOneWhoseOptionsNobodyKnows()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => new CollectionObserver((IExpressionObserver)null!));
        var thrown = Assert.ThrowsExactly<ArgumentException>(() => new CollectionObserver(new Another()));
        StringAssert.Contains(thrown.Message, nameof(Another));
    }

    static Expression Double(Expression lambda) =>
        lambda is Expression<Func<int, int>> { Parameters: [var one] } ? Expression.Lambda<Func<int, int>>(Expression.Add(one, one), one) : lambda;

    sealed class Another :
        IExpressionObserver
    {
        public int ExpressionsHeld =>
            0;

        public event EventHandler<ObserverUnhandledExceptionEventArgs>? UnhandledException { add { } remove { } }

        public Task ConditionAsync(Expression<Func<bool>> condition) =>
            throw new NotImplementedException();

        public Task ConditionAsync(Expression<Func<bool>> condition, CancellationToken cancellationToken) =>
            throw new NotImplementedException();

        public IObservableExpression<TResult> Observe<TResult>(LambdaExpression lambdaExpression, params object?[] arguments) =>
            throw new NotImplementedException();

        public IObservableExpression<TResult> Observe<TResult>(Expression<Func<TResult>> expression) =>
            throw new NotImplementedException();

        public IObservableExpression<TArgument, TResult> Observe<TArgument, TResult>(Expression<Func<TArgument, TResult>> expression, TArgument argument) =>
            throw new NotImplementedException();

        public IObservableExpression<TArgument1, TArgument2, TResult> Observe<TArgument1, TArgument2, TResult>(Expression<Func<TArgument1, TArgument2, TResult>> expression, TArgument1 argument1, TArgument2 argument2) =>
            throw new NotImplementedException();

        public IObservableExpression<TArgument1, TArgument2, TArgument3, TResult> Observe<TArgument1, TArgument2, TArgument3, TResult>(Expression<Func<TArgument1, TArgument2, TArgument3, TResult>> expression, TArgument1 argument1, TArgument2 argument2, TArgument3 argument3) =>
            throw new NotImplementedException();

        public IObservableExpression<TResult> ObserveWithoutOptimization<TResult>(LambdaExpression lambdaExpression, params object?[] arguments) =>
            throw new NotImplementedException();

        public IObservableExpression<TResult> ObserveWithoutOptimization<TResult>(Expression<Func<TResult>> expression) =>
            throw new NotImplementedException();

        public IObservableExpression<TArgument, TResult> ObserveWithoutOptimization<TArgument, TResult>(Expression<Func<TArgument, TResult>> expression, TArgument argument) =>
            throw new NotImplementedException();

        public IObservableExpression<TArgument1, TArgument2, TResult> ObserveWithoutOptimization<TArgument1, TArgument2, TResult>(Expression<Func<TArgument1, TArgument2, TResult>> expression, TArgument1 argument1, TArgument2 argument2) =>
            throw new NotImplementedException();

        public IObservableExpression<TArgument1, TArgument2, TArgument3, TResult> ObserveWithoutOptimization<TArgument1, TArgument2, TArgument3, TResult>(Expression<Func<TArgument1, TArgument2, TArgument3, TResult>> expression, TArgument1 argument1, TArgument2 argument2, TArgument3 argument3) =>
            throw new NotImplementedException();
    }
}
