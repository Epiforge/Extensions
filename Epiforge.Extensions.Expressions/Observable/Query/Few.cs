namespace Epiforge.Extensions.Expressions.Observable.Query;

/// <summary>
/// Items of which there is nearly always just one, for which nothing is allocated
/// </summary>
struct Few<T>
{
    T one;
    T[]? several;

    internal Few(T item)
    {
        one = item;
        Count = 1;
    }

    internal Few(T[] items)
    {
        one = default!;
        several = items.Length > 0 ? items : null;
        Count = items.Length;
    }

    internal int Count { get; private set; }

    internal readonly T this[int index] =>
        several is null ? one : several[index];

    internal void Add(T item)
    {
        if (Count == 0)
            one = item;
        else
        {
            if (several is null)
                several = [one, item, default!, default!];
            else if (Count == several.Length)
                Array.Resize(ref several, Count * 2);
            several[Count] = item;
        }
        ++Count;
    }

    /// <summary>
    /// Takes items in between, which is for a field that nobody has a copy of
    /// </summary>
    internal void InsertRange(int index, in Few<T> items)
    {
        if (items.Count == 0)
            return;
        var count = Count + items.Count;
        if (count == 1)
        {
            this = new(items[0]);
            return;
        }
        var room = several ?? [];
        if (room.Length < count)
            Array.Resize(ref room, Math.Max(count, room.Length * 2));
        if (several is null && Count == 1)
            room[0] = one;
        Array.Copy(room, index, room, index + items.Count, Count - index);
        for (var i = 0; i < items.Count; ++i)
            room[index + i] = items[i];
        (one, several, Count) = (default!, room, count);
    }

    /// <summary>
    /// Takes items out, which is for a field that nobody has a copy of
    /// </summary>
    internal Few<T> RemoveRange(int index, int count)
    {
        var removed = default(Few<T>);
        for (var i = 0; i < count; ++i)
            removed.Add(this[index + i]);
        if (count == 0)
            return removed;
        var left = Count - count;
        if (left == 0)
            this = default;
        else if (left == 1)
            this = new(this[index == 0 ? count : 0]);
        else
        {
            Array.Copy(several!, index + count, several!, index, left - index);
            Array.Clear(several!, left, count);
            if (left < several!.Length / 4)
                Array.Resize(ref several, left);
            Count = left;
        }
        return removed;
    }

    internal readonly T[] ToArray()
    {
        if (several is null)
            return Count == 0 ? [] : [one];
        return Count == several.Length ? several : several[..Count];
    }
}
