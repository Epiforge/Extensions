namespace Epiforge.Extensions.Collections.Generic;

/// <summary>
/// Represents the position of an item within a <see cref="PrefixWeightedSequence{T}"/>, and remains valid for as long as that item remains in the sequence
/// </summary>
/// <typeparam name="T">The type of the items in the sequence</typeparam>
public sealed class PrefixWeightedSequenceNode<T>
{
    internal PrefixWeightedSequenceNode(T item, int weight, uint priority)
    {
        this.item = item;
        Priority = priority;
        SubtreeCount = 1;
        SubtreeWeight = weight;
        Weight = weight;
    }

    T item;
    internal PrefixWeightedSequenceNode<T>? Left;
    internal PrefixWeightedSequenceNode<T>? Parent;
    internal PrefixWeightedSequenceNode<T>? Right;
    internal int SubtreeCount;
    internal int SubtreeWeight;

    /// <summary>
    /// Gets the item at this position
    /// </summary>
    public T Item =>
        item;

    /// <summary>
    /// Gets a writable reference to the item at this position, through which a member of an item of a value type can be changed where it is held
    /// </summary>
    /// <remarks>The reference can also replace the whole item, of any type, and stays writable after the node is removed. The sequence keeps its own structure apart from its items, so no write through it can disturb that structure, but the sequence's <c>CountWhile</c> reads items and requires that its test hold for every item before any item for which it does not, so a write must not break that for a test it is given. The sequence does not synchronize writes through the reference</remarks>
    public ref T ItemReference =>
        ref item;

    internal uint Priority { get; }

    /// <summary>
    /// Gets the weight currently assigned to this position
    /// </summary>
    public int Weight { get; internal set; }
}
