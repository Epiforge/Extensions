namespace Epiforge.Extensions.Expressions.Observable.Query;

/// <summary>
/// Finds what a projection made a result of, for the fault of the result to name
/// </summary>
static class ProjectedPositions
{
    /// <summary>
    /// How far to either side of where a result was announced it is sought, since a change made as that was heard moves it by a few positions, and a search of them all for each of many faults would cost the square of their number
    /// </summary>
    const int reach = 32;

    /// <summary>
    /// Yields what stands at the position nearest an index whose result is the one held, by the instance or by what a structure holds, so that no code of the consumer's runs; or <see langword="null"/> where none within reach is, every position being within reach where no index is specified
    /// </summary>
    internal static TItem? Behind<TItem>(PrefixWeightedSequence<TItem> positions, object? held, int? index, Func<TItem, object?> resultOf)
        where TItem : class
    {
        var count = positions.Count;
        if (count == 0)
            return null;
        var nearest = Math.Clamp(index ?? 0, 0, count - 1);
        for (int distance = 0, farthest = index is null ? count - 1 : reach; distance <= farthest; ++distance)
        {
            if (nearest + distance < count && positions.NodeAt(nearest + distance).Item is var after && RuntimeHelpers.Equals(resultOf(after), held))
                return after;
            if (distance > 0 && nearest - distance >= 0 && positions.NodeAt(nearest - distance).Item is var before && RuntimeHelpers.Equals(resultOf(before), held))
                return before;
        }
        return null;
    }
}