namespace Epiforge.Extensions.Expressions.Observable.Query;

/// <summary>
/// Finds what is kept for an object by the object itself, for readers which hold no lock, while one thread at a time, holding its owner's lock, keeps and removes
/// </summary>
/// <remarks>
/// A key is kept in the first free slot from the one its identity's hash names, and removing it moves the keys after it in the same run back over it, so that no removed key is left behind for later searches to step over. A reader which holds no lock can therefore miss a key while it is moved, and can find in a key's slot a value moved there for another key; a reader is to check that what it finds is the key's own, and to take a miss or another key's value as finding nothing
/// </remarks>
sealed class ReferenceTable(int capacity)
{
    int kept;
    readonly int mask = capacity - 1;
    readonly object?[] slots = new object?[capacity * 2];

    internal bool IsFull =>
        kept * 2 > mask;

    /// <summary>
    /// Gets how many keys are kept
    /// </summary>
    internal int Count =>
        kept;

    /// <summary>
    /// Finds the value kept for a key, or nothing, giving up as nothing found once it has read as many slots as the table has, which a reader can only come to where keys are kept and removed ahead of it the whole way round
    /// </summary>
    internal object? Find(object key)
    {
        ref var first = ref MemoryMarshal.GetArrayDataReference(slots);
        var index = RuntimeHelpers.GetHashCode(key) & mask;
        for (var remaining = mask; remaining >= 0; --remaining)
        {
            var found = Volatile.Read(ref Unsafe.Add(ref first, index * 2));
            if (ReferenceEquals(found, key))
                return Volatile.Read(ref Unsafe.Add(ref first, index * 2 + 1));
            if (found is null)
                return null;
            index = index + 1 & mask;
        }
        return null;
    }

    /// <summary>
    /// Makes an empty table which keeps as many keys as specified before it is full
    /// </summary>
    internal static ReferenceTable WithRoomFor(int count)
    {
        var capacity = 16;
        while (count * 2 >= capacity)
            capacity *= 2;
        return new(capacity);
    }

    internal ReferenceTable Regrown()
    {
        var capacity = mask + 1;
        while (kept * 4 >= capacity)
            capacity *= 2;
        var regrown = new ReferenceTable(capacity);
        for (var index = 0; index <= mask; ++index)
            if (slots[index * 2] is { } key)
                regrown.Keep(key, slots[index * 2 + 1]!);
        return regrown;
    }

    /// <summary>
    /// Keeps a value for a key: in the key's own slot where the key is kept already, which a reader then finds holding the old value or the new, or else in the first free slot from the one the key's hash names
    /// </summary>
    internal void Keep(object key, object value)
    {
        ref var first = ref MemoryMarshal.GetArrayDataReference(slots);
        var index = RuntimeHelpers.GetHashCode(key) & mask;
        while (true)
        {
            var found = Unsafe.Add(ref first, index * 2);
            if (ReferenceEquals(found, key))
            {
                Volatile.Write(ref Unsafe.Add(ref first, index * 2 + 1), value);
                return;
            }
            if (found is null)
                break;
            index = index + 1 & mask;
        }
        Volatile.Write(ref Unsafe.Add(ref first, index * 2 + 1), value);
        Volatile.Write(ref Unsafe.Add(ref first, index * 2), key);
        ++kept;
    }

    /// <summary>
    /// Removes a key, moving each key after it in the same run whose hash names a slot at or before the one left free back into that slot, value first and key after, and freeing the last slot left, key first and value after
    /// </summary>
    internal void Remove(object key)
    {
        ref var first = ref MemoryMarshal.GetArrayDataReference(slots);
        var hole = RuntimeHelpers.GetHashCode(key) & mask;
        while (true)
        {
            var found = Unsafe.Add(ref first, hole * 2);
            if (ReferenceEquals(found, key))
                break;
            if (found is null)
                return;
            hole = hole + 1 & mask;
        }
        for (var next = hole + 1 & mask; Unsafe.Add(ref first, next * 2) is { } moving; next = next + 1 & mask)
            if ((next - (RuntimeHelpers.GetHashCode(moving) & mask) & mask) >= (next - hole & mask))
            {
                Volatile.Write(ref Unsafe.Add(ref first, hole * 2 + 1), Unsafe.Add(ref first, next * 2 + 1));
                Volatile.Write(ref Unsafe.Add(ref first, hole * 2), moving);
                hole = next;
            }
        Volatile.Write(ref Unsafe.Add(ref first, hole * 2), null);
        Volatile.Write(ref Unsafe.Add(ref first, hole * 2 + 1), null);
        --kept;
    }
}
