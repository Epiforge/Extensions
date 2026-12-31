namespace Epiforge.Extensions.Expressions.Observable.Query;

/// <summary>
/// What two lambdas have in common when the same code will do for both
/// </summary>
sealed class Shape(object?[] parts) :
    IEquatable<Shape>
{
    readonly int hashCode = Hash(parts);
    readonly object?[] parts = parts;

    public bool Equals(Shape? other) =>
        other is not null && hashCode == other.hashCode && parts.AsSpan().SequenceEqual(other.parts);

    public override bool Equals(object? obj) =>
        Equals(obj as Shape);

    public override int GetHashCode() =>
        hashCode;

    static int Hash(object?[] parts)
    {
        var hash = new HashCode();
        foreach (var part in parts)
            hash.Add(part);
        return hash.ToHashCode();
    }
}
