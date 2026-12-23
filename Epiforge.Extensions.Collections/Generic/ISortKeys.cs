namespace Epiforge.Extensions.Collections.Generic;

/// <summary>
/// Represents a keyed data structure that uses an <see cref="IComparer{T}"/> to sort keys
/// </summary>
/// <typeparam name="TKey">The type of the keys in the keyed data structure</typeparam>
public interface ISortKeys<TKey>
{
    /// <summary>
    /// Gets the <see cref="IComparer{TKey}"/> that is used to sort keys
    /// </summary>
    /// <remarks>The comparer also decides which keys are the same: two keys it orders alike are one key, so the data structure must not hold both</remarks>
    IComparer<TKey> Comparer { get; }
}
