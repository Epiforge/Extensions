namespace Epiforge.Extensions.Components;

/// <summary>
/// Provides a delegate that adds two values
/// </summary>
/// <typeparam name="TLeftAddend">The type of the left addend</typeparam>
/// <typeparam name="TRightAddend">The type of the right addend</typeparam>
/// <typeparam name="TSum">The type of the sum</typeparam>
[SuppressMessage("Design", "CA1005: Avoid excessive parameters on generic types")]
public static class GenericAddition<TLeftAddend, TRightAddend, TSum>
{
    static readonly Lazy<Func<TLeftAddend, TRightAddend, TSum>> lazyFunc = new(() =>
    {
        var leftAddend = Expression.Parameter(typeof(TLeftAddend), "leftAddend");
        var rightAddend = Expression.Parameter(typeof(TRightAddend), "rightAddend");
        Expression sum;
        try
        {
            sum = Expression.Add(leftAddend, rightAddend);
        }
        catch (NotSupportedException) when (typeof(TLeftAddend) == typeof(TSum) && typeof(TRightAddend) == typeof(TSum) && Nullable.GetUnderlyingType(typeof(TSum)) is not null)
        {
            var type = Nullable.GetUnderlyingType(typeof(TSum))!;
            var addValues = Expression.Lambda<Func<TLeftAddend, TRightAddend, TSum>>(Expression.Convert(Expression.Add(Expression.Convert(leftAddend, type), Expression.Convert(rightAddend, type)), typeof(TSum)), leftAddend, rightAddend).Compile();
            return (left, right) => left is null || right is null ? default! : addValues(left, right);
        }
        return Expression.Lambda<Func<TLeftAddend, TRightAddend, TSum>>(sum, leftAddend, rightAddend).Compile();
    }, LazyThreadSafetyMode.PublicationOnly);

    /// <summary>
    /// Gets the delegate
    /// </summary>
    public static Func<TLeftAddend, TRightAddend, TSum> Instance =>
        lazyFunc.Value;
}
