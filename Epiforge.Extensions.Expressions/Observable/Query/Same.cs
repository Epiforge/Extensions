namespace Epiforge.Extensions.Expressions.Observable.Query;

/// <summary>
/// Tells whether two values of .NET's which never change say the same, down to the digits of a <see cref="decimal"/>
/// </summary>
static class Same<T>
{
    /// <summary>
    /// Null for all other types
    /// </summary>
    internal static Func<T, T, bool>? Are { get; } =
        OfNet.Is(typeof(T)) ? EqualityComparer<T>.Default.Equals
        : !OfNet.IsFixed(typeof(T)) ? null
        : typeof(T).IsGenericType || typeof(T) == typeof(DateTimeOffset) ? static (one, other) => Alike.SayTheSame(one, other)
        : Alike.AreToTheBit;
}
