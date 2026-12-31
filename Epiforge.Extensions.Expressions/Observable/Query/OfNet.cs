namespace Epiforge.Extensions.Expressions.Observable.Query;

/// <summary>
/// Tells which values are of .NET itself and can't be told apart where they are equal, so that they say the same whenever, by whomever and in whatever order they are asked
/// </summary>
/// <remarks>
/// Numbers which round aren't among them, nor is one which keeps its digits, nor a time which keeps where it was taken.
/// </remarks>
static class OfNet
{
    static readonly HashSet<Type> plain =
    [
        typeof(bool), typeof(byte), typeof(char), typeof(DateOnly), typeof(Guid), typeof(int), typeof(long), typeof(nint), typeof(nuint), typeof(sbyte), typeof(short), typeof(string), typeof(TimeOnly), typeof(TimeSpan), typeof(uint), typeof(ulong), typeof(ushort),
#if IS_NET_7_0_OR_GREATER
        typeof(Int128), typeof(UInt128)
#endif
    ];

    internal static bool Is(Type type) =>
        plain.Contains(type) || type.IsEnum || IsMadeOf(type, Is);

    /// <summary>
    /// Whether a type is a structure of .NET's which is nothing but the values it's made of
    /// </summary>
    static bool IsMadeOf(Type type, Predicate<Type> those) =>
        type.IsValueType && type.IsGenericType && type.Assembly == typeof(ValueTuple<>).Assembly && (Nullable.GetUnderlyingType(type) is not null || typeof(ITuple).IsAssignableFrom(type) || type.GetGenericTypeDefinition() == typeof(KeyValuePair<,>)) && Array.TrueForAll(type.GetGenericArguments(), those);

    /// <summary>
    /// Whether values never change, though they may be equal and yet not say the same
    /// </summary>
    internal static bool IsFixed(Type type) =>
        Is(type) || type == typeof(DateTime) || type == typeof(DateTimeOffset) || type == typeof(decimal) || type == typeof(double) || type == typeof(float) || type == typeof(Half) || IsMadeOf(type, IsFixed);

    /// <summary>
    /// Whether their total is the same in whatever order they are added
    /// </summary>
    internal static bool IsAdded(Type type) =>
        Type.GetTypeCode(Nullable.GetUnderlyingType(type) ?? type) is >= TypeCode.SByte and <= TypeCode.UInt64 && !type.IsEnum;

    /// <summary>
    /// Whether the least and the greatest are the same by any culture too
    /// </summary>
    internal static bool IsOrdered(Type type) =>
        Is(type) && type != typeof(string) && !Array.Exists(type.GetGenericArguments(), static argument => !IsOrdered(argument));
}
