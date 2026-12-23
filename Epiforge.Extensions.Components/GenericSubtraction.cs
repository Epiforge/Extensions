namespace Epiforge.Extensions.Components;

/// <summary>
/// Provides a delegate that subtracts one value from another
/// </summary>
/// <typeparam name="TMinuend">The type of the minuend</typeparam>
/// <typeparam name="TSubtrahend">The type of the subtrahend</typeparam>
/// <typeparam name="TDifference">The type of the difference</typeparam>
[SuppressMessage("Design", "CA1005: Avoid excessive parameters on generic types")]
public static class GenericSubtraction<TMinuend, TSubtrahend, TDifference>
{
    static readonly Lazy<Func<TMinuend, TSubtrahend, TDifference>> lazyFunc = new(() =>
    {
        var minuend = Expression.Parameter(typeof(TMinuend), "minuend");
        var subtrahend = Expression.Parameter(typeof(TSubtrahend), "subtrahend");
        Expression difference;
        try
        {
            difference = Expression.Subtract(minuend, subtrahend);
        }
        catch (NotSupportedException) when (typeof(TMinuend) == typeof(TDifference) && typeof(TSubtrahend) == typeof(TDifference) && Nullable.GetUnderlyingType(typeof(TDifference)) is not null)
        {
            var type = Nullable.GetUnderlyingType(typeof(TDifference))!;
            var subtractValues = Expression.Lambda<Func<TMinuend, TSubtrahend, TDifference>>(Expression.Convert(Expression.Subtract(Expression.Convert(minuend, type), Expression.Convert(subtrahend, type)), typeof(TDifference)), minuend, subtrahend).Compile();
            return (left, right) => left is null || right is null ? default! : subtractValues(left, right);
        }
        return Expression.Lambda<Func<TMinuend, TSubtrahend, TDifference>>(difference, minuend, subtrahend).Compile();
    }, LazyThreadSafetyMode.PublicationOnly);

    /// <summary>
    /// Gets the instance
    /// </summary>
    public static Func<TMinuend, TSubtrahend, TDifference> Instance =>
        lazyFunc.Value;
}