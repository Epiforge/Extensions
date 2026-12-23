namespace Epiforge.Extensions.Expressions.Observable.Query;

/// <summary>
/// How much room a query's copy of a sequence it observes has, so that the first elements to arrive after it is made find room in it rather than have it made again at twice its size
/// </summary>
/// <remarks>
/// A copy is made with room for a sixteenth more than it holds. One which has run out of room doubles while it is small and grows by less the larger it is, down to a quarter, which leaves less of it empty while adding elements one at a time still copies only a few elements for each
/// </remarks>
static class CopyCapacity
{
    const int leastGrown = 4;
    const int mostDoubled = 1024;

    /// <summary>
    /// Copies a list and leaves room for a number of elements about to be added to the copy
    /// </summary>
    internal static List<T> Copy<T>(List<T> list, int arriving)
    {
        var copy = new List<T>(WithRoom(list.Count + arriving));
        copy.AddRange(list);
        return copy;
    }

    /// <summary>
    /// Makes room in a copy for a number of elements about to be added to it, where it has too little
    /// </summary>
    internal static void Reserve<T>(List<T> copy, int arriving)
    {
        var count = copy.Count;
        var needed = count + arriving;
        if (needed <= copy.Capacity)
            return;
        var grown = Math.Min(Array.MaxLength, (long)count + Math.Min(count, count / 4 + mostDoubled * 3 / 4));
        copy.Capacity = Math.Max(Math.Max(leastGrown, WithRoom(needed)), (int)grown);
    }

    /// <summary>
    /// Gets the capacity of a copy made to hold a number of elements
    /// </summary>
    internal static int WithRoom(int count) =>
        (int)Math.Max(count, Math.Min(Array.MaxLength, (long)count + count / 16));
}
