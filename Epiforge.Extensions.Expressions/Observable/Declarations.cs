namespace Epiforge.Extensions.Expressions.Observable;

/// <summary>
/// Takes a method for the same as the one C# puts in an expression, whichever class it was named through: that which declares it, or first declared what it overrides
/// </summary>
sealed class Declarations :
    IEqualityComparer<MethodInfo>
{
    internal static Declarations Comparer { get; } = new();

    public bool Equals(MethodInfo? x, MethodInfo? y)
    {
        if (x is null || y is null || x.Equals(y))
            return object.Equals(x, y);
        var (one, other) = (Of(x), Of(y));
        return one.DeclaringType is { } type && type == other.DeclaringType && one.HasSameMetadataDefinitionAs(other) && x.IsGenericMethodDefinition == y.IsGenericMethodDefinition && (x.IsGenericMethodDefinition || x.GetGenericArguments().AsSpan().SequenceEqual(y.GetGenericArguments()));
    }

    public int GetHashCode(MethodInfo method) =>
        method.Name.GetHashCode(StringComparison.Ordinal);

    internal static MethodInfo Of(MethodInfo method) =>
        (method.IsGenericMethod ? method.GetGenericMethodDefinition() : method).GetBaseDefinition();
}
