namespace Epiforge.Extensions.Expressions.Observable.Query;

/// <summary>
/// Turns lambdas over a dictionary's keys and values into ones over its pairs, and two lambdas into one which yields pairs
/// </summary>
static class Pairs
{
    static readonly Exception another = new ArgumentException("An item with the same key has already been added");

    /// <summary>
    /// The pairs of a query, of which the first of each key counts and any other is at fault
    /// </summary>
    static Distinct<KeyValuePair<TKey, TValue>, TKey> ByKey<TKey, TValue>(Query<KeyValuePair<TKey, TValue>> pairs, IEqualityComparer<TKey>? comparer)
        where TKey : notnull =>
        new(pairs, static (pair, _, _) => pair.Key is null ? throw new ArgumentNullException("key") : pair.Key, comparer, another);

    /// <summary>
    /// Yields a dictionary of what two lambdas yield for each element
    /// </summary>
    internal static DictionaryHandle<TKey, TValue> Of<T, TKey, TValue>(Query<T> over, Expression<Func<T, TKey>> keySelector, Expression<Func<T, TValue>> valueSelector, IEqualityComparer<TKey>? comparer)
        where TKey : notnull
    {
        (keySelector, valueSelector) = (over.Observer.Plans.Optimized(keySelector), over.Observer.Plans.Optimized(valueSelector));
        var element = keySelector.Parameters[0];
        var pair = Expression.New(typeof(KeyValuePair<TKey, TValue>).GetConstructor([typeof(TKey), typeof(TValue)])!, keySelector.Body, With(valueSelector.Body, valueSelector.Parameters[0], element));
        var pairs = new Projection<T, KeyValuePair<TKey, TValue>>(over, over.Observer.Plans.Read<T, KeyValuePair<TKey, TValue>>(element, pair), true);
        pairs.Start();
        var byKey = ByKey(pairs, comparer);
        byKey.Start();
        return DictionaryHandle<TKey, TValue>.For(byKey, byKey);
    }

    /// <summary>
    /// Yields what a lambda over a key and its value does, but over their pair
    /// </summary>
    internal static Expression Over<TKey, TValue>(ParameterExpression pair, LambdaExpression lambda) =>
        With(With(lambda.Body, lambda.Parameters[0], Expression.Property(pair, typeof(KeyValuePair<TKey, TValue>).GetProperty(nameof(KeyValuePair<TKey, TValue>.Key))!)), lambda.Parameters[1], Expression.Property(pair, typeof(KeyValuePair<TKey, TValue>).GetProperty(nameof(KeyValuePair<TKey, TValue>.Value))!));

    /// <summary>
    /// Yields an expression with another in place of a parameter
    /// </summary>
    static Expression With(Expression body, ParameterExpression parameter, Expression other) =>
        new Exchanger(parameter, other).Visit(body);

    sealed class Exchanger(ParameterExpression parameter, Expression other) :
        ExpressionVisitor
    {
        protected override Expression VisitParameter(ParameterExpression node) =>
            node == parameter ? other : node;
    }
}
