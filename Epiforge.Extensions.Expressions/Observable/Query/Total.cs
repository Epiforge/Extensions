namespace Epiforge.Extensions.Expressions.Observable.Query;

/// <summary>
/// Adds up values, taking null for nothing, in a type so wide that whole numbers only overflow where their sum itself doesn't fit
/// </summary>
abstract class Total<T>
{
    /// <summary>
    /// Whether nothing can be taken away from this again
    /// </summary>
    internal abstract bool IsLost { get; }

    internal abstract T Value { get; }

    internal abstract void Add(T value);

    internal abstract void Clear();

    internal static Total<T> New()
    {
        var type = Nullable.GetUnderlyingType(typeof(T)) ?? typeof(T);
        return (type.IsEnum ? TypeCode.Object : Type.GetTypeCode(type)) switch
        {
            >= TypeCode.SByte and <= TypeCode.UInt32 => new Total<T, long>(),
            TypeCode.Int64 or TypeCode.UInt64 => new Total<T, decimal>(),
            TypeCode.Single => new Total<T, double>(),
            _ => new Total<T, T>()
        };
    }

    /// <summary>
    /// Divides it by how many it is of
    /// </summary>
    internal abstract T Over(int count);

    internal abstract void Subtract(T value);
}

sealed class Total<T, TWide> :
    Total<T>
{
    /// <summary>
    /// Finds out whether values of this type can be added at all, or throws
    /// </summary>
    internal Total()
    {
        add ??= Make(Expression.Add);
        subtract ??= Make(Expression.Subtract);
        narrow ??= Narrow();
    }

    static Func<TWide, T, TWide>? add;
    static Func<TWide, int, TWide>? divide;
    static Func<TWide, T>? narrow;
    static Func<TWide, T, TWide>? subtract;
    static readonly TWide zero = Nullable.GetUnderlyingType(typeof(TWide)) is { } type ? Expression.Lambda<Func<TWide>>(Expression.Convert(Expression.Default(type), typeof(TWide))).Compile()() : default!;

    TWide total = zero;

    internal override bool IsLost =>
        total is double number && !double.IsFinite(number);

    internal override T Value =>
        narrow!(total);

    internal override void Add(T value) =>
        total = add!(total, value);

    internal override void Clear() =>
        total = zero;

    static Func<TWide, T, TWide> Make(Func<Expression, Expression, Expression> operation)
    {
        var total = Expression.Parameter(typeof(TWide));
        var value = Expression.Parameter(typeof(T));
        var result = operation(total, typeof(T) == typeof(TWide) ? value : Expression.Convert(value, typeof(TWide)));
        return Expression.Lambda<Func<TWide, T, TWide>>(default(T) is null ? Expression.Condition(Expression.Equal(value, Expression.Constant(null, typeof(T))), total, result) : result, total, value).Compile();
    }

    static Func<TWide, int, TWide> Divide()
    {
        var total = Expression.Parameter(typeof(TWide));
        var count = Expression.Parameter(typeof(int));
        Expression quotient;
        try
        {
            quotient = Expression.Divide(total, Expression.Convert(count, typeof(TWide)));
        }
        catch (InvalidOperationException)
        {
            quotient = Expression.Divide(total, Expression.Convert(count, typeof(double)));
        }
        return Expression.Lambda<Func<TWide, int, TWide>>(quotient, total, count).Compile();
    }

    static Func<TWide, T> Narrow()
    {
        var total = Expression.Parameter(typeof(TWide));
        return Expression.Lambda<Func<TWide, T>>(typeof(T) == typeof(TWide) ? total : Expression.ConvertChecked(total, typeof(T)), total).Compile();
    }

    internal override T Over(int count) =>
        narrow!((divide ??= Divide())(total, count));

    internal override void Subtract(T value) =>
        total = subtract!(total, value);
}
