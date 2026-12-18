namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// A query built under an expression observer other than this library's own builds an observation of each element through that observer and holds what its source does, whatever that observer says about observing elements directly, writes no warning that it does not, and leaves the engine its collection observer made for it unused
/// </summary>
[TestClass]
public class ForeignExpressionObservers
{
    /// <summary>
    /// An expression observer of another kind, which hands everything to one of this library's
    /// </summary>
    sealed class Foreign(ExpressionObserver inner) :
        IExpressionObserver
    {
        public bool BlockOnAsyncDisposal =>
            inner.BlockOnAsyncDisposal;

        public int CachedObservableExpressions =>
            inner.CachedObservableExpressions;

        public bool ConstantExpressionsListenForCollectionChanged =>
            inner.ConstantExpressionsListenForCollectionChanged;

        public bool ConstantExpressionsListenForDictionaryChanged =>
            inner.ConstantExpressionsListenForDictionaryChanged;

        public bool DisposeConstructedObjects =>
            inner.DisposeConstructedObjects;

        public bool DisposeStaticMethodReturnValues =>
            inner.DisposeStaticMethodReturnValues;

        public bool IsThreadSafe =>
            inner.IsThreadSafe;

        public Microsoft.Extensions.Logging.ILogger? Logger =>
            inner.Logger;

        public bool MemberExpressionsListenToGeneratedTypesFieldValuesForCollectionChanged =>
            inner.MemberExpressionsListenToGeneratedTypesFieldValuesForCollectionChanged;

        public bool MemberExpressionsListenToGeneratedTypesFieldValuesForDictionaryChanged =>
            inner.MemberExpressionsListenToGeneratedTypesFieldValuesForDictionaryChanged;

        public bool ObservesElementsDirectly =>
            inner.ObservesElementsDirectly;

        public Func<Expression, Expression>? Optimizer =>
            inner.Optimizer;

        public bool PreferAsyncDisposal =>
            inner.PreferAsyncDisposal;

        public bool UseObservationAcceleration =>
            inner.UseObservationAcceleration;

        public Task ConditionAsync(Expression<Func<bool>> condition) =>
            inner.ConditionAsync(condition);

        public Task ConditionAsync(Expression<Func<bool>> condition, CancellationToken cancellationToken) =>
            inner.ConditionAsync(condition, cancellationToken);

        public bool IsConstructedTypeDisposed(Type type, params Type[] constructorParameterTypes) =>
            inner.IsConstructedTypeDisposed(type, constructorParameterTypes);

        public bool IsConstructedTypeDisposed(ConstructorInfo constructor) =>
            inner.IsConstructedTypeDisposed(constructor);

        public bool IsExpressionValueDisposed<T>(Expression<Func<T>> lambda) =>
            inner.IsExpressionValueDisposed(lambda);

        public bool IsIgnoredPropertyChangeNotification(PropertyInfo property) =>
            inner.IsIgnoredPropertyChangeNotification(property);

        public bool IsMethodReturnValueDisposed(MethodInfo method) =>
            inner.IsMethodReturnValueDisposed(method);

        public bool IsPropertyValueDisposed(PropertyInfo property) =>
            inner.IsPropertyValueDisposed(property);

        public IObservableExpression<TResult> Observe<TResult>(LambdaExpression lambdaExpression, params object?[] arguments) =>
            inner.Observe<TResult>(lambdaExpression, arguments);

        public IObservableExpression<TResult> Observe<TResult>(Expression<Func<TResult>> expression) =>
            inner.Observe(expression);

        public IObservableExpression<TArgument, TResult> Observe<TArgument, TResult>(Expression<Func<TArgument, TResult>> expression, TArgument argument) =>
            inner.Observe(expression, argument);

        public IObservableExpression<TArgument1, TArgument2, TResult> Observe<TArgument1, TArgument2, TResult>(Expression<Func<TArgument1, TArgument2, TResult>> expression, TArgument1 argument1, TArgument2 argument2) =>
            inner.Observe(expression, argument1, argument2);

        public IObservableExpression<TArgument1, TArgument2, TArgument3, TResult> Observe<TArgument1, TArgument2, TArgument3, TResult>(Expression<Func<TArgument1, TArgument2, TArgument3, TResult>> expression, TArgument1 argument1, TArgument2 argument2, TArgument3 argument3) =>
            inner.Observe(expression, argument1, argument2, argument3);

        public IObservableExpression<TResult> ObserveWithoutOptimization<TResult>(LambdaExpression lambdaExpression, params object?[] arguments) =>
            inner.ObserveWithoutOptimization<TResult>(lambdaExpression, arguments);

        public IObservableExpression<TResult> ObserveWithoutOptimization<TResult>(Expression<Func<TResult>> expression) =>
            inner.ObserveWithoutOptimization(expression);

        public IObservableExpression<TArgument, TResult> ObserveWithoutOptimization<TArgument, TResult>(Expression<Func<TArgument, TResult>> expression, TArgument argument) =>
            inner.ObserveWithoutOptimization(expression, argument);

        public IObservableExpression<TArgument1, TArgument2, TResult> ObserveWithoutOptimization<TArgument1, TArgument2, TResult>(Expression<Func<TArgument1, TArgument2, TResult>> expression, TArgument1 argument1, TArgument2 argument2) =>
            inner.ObserveWithoutOptimization(expression, argument1, argument2);

        public IObservableExpression<TArgument1, TArgument2, TArgument3, TResult> ObserveWithoutOptimization<TArgument1, TArgument2, TArgument3, TResult>(Expression<Func<TArgument1, TArgument2, TArgument3, TResult>> expression, TArgument1 argument1, TArgument2 argument2, TArgument3 argument3) =>
            inner.ObserveWithoutOptimization(expression, argument1, argument2, argument3);
    }

    /// <summary>
    /// A logger which keeps the events written to it at the warning level or above
    /// </summary>
    sealed class Warnings :
        Microsoft.Extensions.Logging.ILogger
    {
        public ConcurrentQueue<string> Written { get; } = new();

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull =>
            null;

        public bool IsEnabled(Microsoft.Extensions.Logging.LogLevel logLevel) =>
            true;

        public void Log<TState>(Microsoft.Extensions.Logging.LogLevel logLevel, Microsoft.Extensions.Logging.EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (logLevel >= Microsoft.Extensions.Logging.LogLevel.Warning)
                Written.Enqueue(eventId.Name ?? string.Empty);
        }
    }

    static int Count(object table) =>
        ((IEnumerable)table).Cast<object>().Count();

    static object? Field(object owner, string name) =>
        owner.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)!.GetValue(owner);

    [TestMethod]
    [DataRow("where")]
    [DataRow("select")]
    [DataRow("order by")]
    public void AQueryUnderAForeignObserverBuildsAnObservationOfEachElementThroughItWritesNoWarningAndLeavesItsEngineUnused(string kind)
    {
        var warnings = new Warnings();
        var collectionObserver = new CollectionObserver(new Foreign(new ExpressionObserver(new ExpressionObserverOptions { Logger = warnings, ObservesElementsDirectly = true })));
        var a = new WatchedMember("a", 1);
        var b = new WatchedMember("b", 5);
        var source = new ObservableRangeCollection<WatchedMember>([a, b]);
        using var sourceQuery = collectionObserver.ObserveReadOnlyList(source);
        using IDisposable query = kind switch
        {
            "where" => sourceQuery.ObserveWhere(member => member.Rank > 3),
            "select" => sourceQuery.ObserveSelect(member => member.Rank * 2),
            _ => sourceQuery.ObserveOrderBy(member => member.Rank)
        };
        string Expected() =>
            kind switch
            {
                "where" => string.Join(",", source.Where(member => member.Rank > 3)),
                "select" => string.Join(",", source.Select(member => member.Rank * 2)),
                _ => string.Join(",", source.OrderBy(member => member.Rank))
            };
        string Held() =>
            string.Join(",", ((IEnumerable)query).Cast<object>());
        ElementObservation.AssertObserves(query, false);
        a.Rank = 10;
        source.Add(new WatchedMember("c", 7));
        b.Rank = 0;
        Assert.AreEqual(Expected(), Held(), "the query does not hold what its source makes");
        Assert.IsFalse(source.Any(ElementObservation.IsObservedDirectly), "the query listens to an element itself");
        Assert.AreEqual(string.Empty, string.Join(" / ", warnings.Written), "the query wrote a warning");
        var engine = Field(collectionObserver, "Engine")!;
        Assert.AreEqual(0, Count(Field(engine, "compiledLambdas")!), "the engine compiled a lambda");
        Assert.AreEqual(0, Count(Field(engine, "compiledOptimizedLambdas")!), "the engine compiled an optimized lambda");
        Assert.AreEqual(0, Count(Field(Field(engine, "DirectSubscriptions")!, "registrations")!), "the engine registered a handler with an object's event");
        Assert.AreEqual(0, Count(Field(Field(engine, "SourceNotifications")!, "owners")!), "the engine attached a node to an object's notifications");
        Assert.IsNull(Field(engine, "directSubscriptionAnalyzer"), "the engine made an analyzer");
    }
}
