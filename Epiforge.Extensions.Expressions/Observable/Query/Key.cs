namespace Epiforge.Extensions.Expressions.Observable.Query;

/// <summary>
/// A key to find something by, which may be <c>null</c>
/// </summary>
readonly record struct Key<TKey>(TKey Value);

/// <summary>
/// Compares keys as a comparer of the app's does, which is never asked about <c>null</c>
/// </summary>
sealed class KeyComparer<TKey>(IEqualityComparer<TKey> comparer) :
    IEqualityComparer<Key<TKey>>
{
    public bool Equals(Key<TKey> x, Key<TKey> y) =>
        x.Value is null || y.Value is null ? x.Value is null && y.Value is null : comparer.Equals(x.Value, y.Value);

    public int GetHashCode(Key<TKey> key) =>
        key.Value is null ? 0 : comparer.GetHashCode(key.Value);

    /// <summary>
    /// Yields nothing for the default comparer, without which keys are compared faster
    /// </summary>
    internal static KeyComparer<TKey>? For(IEqualityComparer<TKey>? comparer) =>
        comparer is null || ReferenceEquals(comparer, EqualityComparer<TKey>.Default) ? null : new(comparer);
}
