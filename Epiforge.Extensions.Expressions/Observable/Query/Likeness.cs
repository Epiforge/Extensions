namespace Epiforge.Extensions.Expressions.Observable.Query;

/// <summary>
/// What two queries have in common when one can stand for both
/// </summary>
/// <param name="over">The query they are over</param>
/// <param name="kind">The type of the query</param>
/// <param name="how">What its operator was given beside a lambda, or null</param>
/// <param name="shape">The shape of its lambda, or null if the operator has none</param>
/// <param name="captured">What its lambda captured</param>
sealed class Likeness(object over, Type kind, object? how, Shape? shape, object?[] captured) :
    IEquatable<Likeness>
{
    readonly object?[] captured = captured;
    readonly CultureInfo culture = CultureInfo.CurrentCulture;
    readonly int hashCode = HashCode.Combine(RuntimeHelpers.GetHashCode(over), kind, how, shape, Hash(captured));
    readonly object? how = how;
    readonly Type kind = kind;
    readonly object over = over;
    readonly Shape? shape = shape;

    /// <summary>
    /// Finds what makes a query with a lambda equal to another, or null if it has to be one of its own. A lambda without a shape has another inside which reads its element, and is compared as it was written.
    /// </summary>
    internal static Likeness? Of<T>(Query<T> over, Type kind, object? how, Plan<T> plan, Expression lambda, object?[] captured) =>
        !UnsaidFinder.IsIn(lambda) ? new(over, kind, how, plan.Shape, plan.Shape is null ? [.. captured, lambda] : captured) : null;

    static bool AreAlike(object? one, object? other) =>
        Alike.Are(one, other) || one is Expression written && ExpressionEqualityComparer.Default.Equals(written, other as Expression);

    public bool Equals(Likeness? other)
    {
        if (other is null || hashCode != other.hashCode || over != other.over || kind != other.kind || culture != other.culture || !Equals(how, other.how) || !Equals(shape, other.shape) || captured.Length != other.captured.Length)
            return false;
        for (var i = 0; i < captured.Length; ++i)
            if (!AreAlike(captured[i], other.captured[i]))
                return false;
        return true;
    }

    public override bool Equals(object? obj) =>
        Equals(obj as Likeness);

    public override int GetHashCode() =>
        hashCode;

    /// <remarks>
    /// Nothing of the app's is asked for its hash code, so the app's structures count by their type alone.
    /// </remarks>
    static int Hash(object?[] captured)
    {
        var hash = new HashCode();
        foreach (var one in captured)
            hash.Add(one switch
            {
                null => 0,
                string text => text.GetHashCode(),
                Expression written => ExpressionEqualityComparer.Default.GetHashCode(written),
                bool or byte or sbyte or char or short or ushort or int or uint or long or ulong or nint or nuint or float or double or decimal or Guid or DateTime or DateTimeOffset or TimeSpan or DateOnly or TimeOnly or Enum => one.GetHashCode(),
                ValueType value => value.GetType() is var type && OfNet.Is(type) ? value.GetHashCode() : type.GetHashCode(),
                _ => RuntimeHelpers.GetHashCode(one)
            });
        return hash.ToHashCode();
    }
}
