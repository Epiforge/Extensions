namespace Epiforge.Extensions.Expressions.Observable.Query;

/// <summary>
/// Chooses how an ordering holds its keys
/// </summary>
static class Orderings
{
    static readonly ConstructorInfo severalKeysConstructor = typeof(SeveralKeys).GetConstructors()[0];
    static readonly ConstructorInfo anyKeyConstructor = typeof(AnyKey).GetConstructors()[0];

    [UnconditionalSuppressMessage("AOT", "IL3050", Justification = "Only reached where dynamic code is supported")]
    [UnconditionalSuppressMessage("Trimming", "IL2076", Justification = "The types are values of the runtime's own, whose constructors nobody calls")]
    internal static Query<T> By<T>(Query<T> over, Expression<Func<T, IComparable>> selector, bool isDescending)
    {
        selector = over.Observer.Plans.Optimized(selector);
        var parameter = selector.Parameters[0];
        if (selector.Body is UnaryExpression { NodeType: ExpressionType.Convert, Operand: { Type: var type } key }
            && type.IsPrimitive | type == typeof(decimal) | type == typeof(DateTime) | type == typeof(DateTimeOffset) | type == typeof(TimeSpan) | type == typeof(Guid)
            && RuntimeFeature.IsDynamicCodeSupported)
            return (Query<T>)typeof(Orderings).GetMethod(nameof(ByValue), BindingFlags.NonPublic | BindingFlags.Static)!.MakeGenericMethod(typeof(T), type).Invoke(null, BindingFlags.DoNotWrapExceptions, null, [over, parameter, key, isDescending], null)!;
        return Ordered<T, AnyKey>(over, parameter, Expression.New(anyKeyConstructor, selector.Body), isDescending, isDescending);
    }

    [UnconditionalSuppressMessage("AOT", "IL3050", Justification = "An array of references, of a type which the keys themselves use")]
    internal static Query<T> By<T>(Query<T> over, (Expression<Func<T, IComparable>> selector, bool isDescending)[] selectorsAndDirections)
    {
        if (selectorsAndDirections is [var (selector, isDescending)])
            return By(over, selector, isDescending);
        selectorsAndDirections = Array.ConvertAll(selectorsAndDirections, one => (over.Observer.Plans.Optimized(one.selector), one.isDescending));
        var parameter = Expression.Parameter(typeof(T));
        var keys = Expression.NewArrayInit(typeof(IComparable), selectorsAndDirections.Select(one => new Replacer(new Dictionary<ParameterExpression, Expression> { [one.selector.Parameters[0]] = parameter }).Visit(one.selector.Body)));
        var areDescending = over.Observer.Twins.DirectionsLike(Array.ConvertAll(selectorsAndDirections, one => one.isDescending));
        return Ordered<T, SeveralKeys>(over, parameter, Expression.New(severalKeysConstructor, keys, Expression.Constant(areDescending)), false, null);
    }

    static Query<T> ByValue<T, TValue>(Query<T> over, ParameterExpression parameter, Expression key, bool isDescending)
        where TValue : struct, IComparable<TValue> =>
        Ordered<T, ValueKey<TValue>>(over, parameter, Expression.New(typeof(ValueKey<TValue>).GetConstructors()[0], key), isDescending, isDescending);

    static Query<T> Ordered<T, TKey>(Query<T> over, ParameterExpression parameter, Expression key, bool isDescending, object? how)
        where TKey : struct, IComparable<TKey>
    {
        var reading = over.Observer.Plans.Read<T, TKey>(parameter, key, out var captured);
        return Handle<T>.One(over, Likeness.Of(over, typeof(Ordering<T, TKey>), how, reading.Plan, key, captured), () => new Ordering<T, TKey>(over, reading, isDescending));
    }
}
