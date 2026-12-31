namespace Epiforge.Extensions.Expressions.Observable.Query;

/// <summary>
/// Those who are told of changes; what <see cref="Now" /> yields stays as it was, whoever joins or leaves later
/// </summary>
/// <remarks>
/// A thread may leave while another makes such a copy, which has to find all others. So leaving writes to one field only, or last to the one which is looked at first.
/// Of a few, each who joins or leaves has them listed anew. Many are a <see cref="Crowd" />, listed only when they are told, which visits each of them anyway; that takes the lock under which they join and leave. Once few are left, they are listed as such again.
/// Where all is done inside one lock, <see cref="NowInLock" /> and <see cref="RemoveInLock" /> list a few anew only if whoever got the list may still go through it.
/// </remarks>
struct Several<T>
    where T : class
{
    const int MostOfAFew = 32;

    /// <summary>
    /// Stands in place of the only one while whoever got the list of a few may still go through it
    /// </summary>
    static readonly object isOut = new();

    T[]? many;

    /// <summary>
    /// The only one, or a <see cref="Crowd" />, of which <see cref="many" /> is the list unless somebody joined or left since
    /// </summary>
    object? one;

    /// <summary>
    /// How many there are
    /// </summary>
    /// <remarks>
    /// Each field is read once, since a query over those of two observers may leave on another thread meanwhile, by the gate of the other.
    /// </remarks>
    internal readonly int Count
    {
        get
        {
            if (Volatile.Read(ref Unsafe.AsRef(in many)) is { } those)
                return those.Length;
            var only = Volatile.Read(ref Unsafe.AsRef(in one));
            return only is null ? 0 : only is Crowd crowd ? crowd.Count : 1;
        }
    }

    internal readonly bool IsCrowd =>
        Volatile.Read(ref Unsafe.AsRef(in one)) is Crowd;

    readonly bool IsFew =>
        one is not Crowd && Count < MostOfAFew;

    internal readonly T this[int index] =>
        many is null ? Unsafe.As<T>(one!) : many[index];

    internal void Add(T item)
    {
        Close();
        if (Count == 0)
            (one, many) = (item, null);
        else if (IsFew)
            (one, many) = (null, many is null ? [Unsafe.As<T>(one!), item] : [.. many, item]);
        else
            Gather().AddLast(item);
    }

    internal void AddFirst(T item)
    {
        Close();
        if (Count == 0)
            (one, many) = (item, null);
        else if (IsFew)
            (one, many) = (null, many is null ? [item, Unsafe.As<T>(one!)] : [item, .. many]);
        else
            Gather().AddFirst(item);
    }

    /// <summary>
    /// Lists a few without the room which those left behind who were taken out inside a lock
    /// </summary>
    void Close()
    {
        if (many is [.., null])
            many = many[..Array.IndexOf(many, null)];
    }

    internal readonly bool Contains(T item) =>
        one is Crowd crowd ? crowd.Contains(item) : many is null ? ReferenceEquals(one, item) : IndexOf(many, item) >= 0;

    Crowd Gather()
    {
        var crowd = one as Crowd ?? new Crowd(many!);
        (one, many) = (crowd, null);
        return crowd;
    }

    /// <summary>
    /// Yields them as they are now
    /// </summary>
    internal Several<T> Now()
    {
        if (many is null && one is Crowd crowd)
            many = crowd.ToArray();
        return this;
    }

    internal Several<T> NowInLock()
    {
        Close();
        if (many is not null && one is null)
            one = isOut;
        return Now();
    }

    internal void Remove(T item)
    {
        if (one is Crowd crowd)
        {
            crowd.Remove(item);
            many = crowd.Count > MostOfAFew / 2 ? null : crowd.ToArray();
            if (many is not null)
                Volatile.Write(ref one, null);
        }
        else if (ReferenceEquals(one, item))
            one = null;
        else if (many is not null)
            many = IndexOf(many, item) is >= 0 and var index ? [.. many.AsSpan(0, index), .. many.AsSpan(index + 1)] : many;
    }

    internal void RemoveInLock(T item)
    {
        if (many is null || one is not null)
        {
            var those = many;
            Remove(item);
            if (ReferenceEquals(one, isOut) && many != those)
                one = null;
        }
        else if (IndexOf(many, item) is >= 0 and var index)
        {
            Array.Copy(many, index + 1, many, index, many.Length - index - 1);
            many[^1] = null!;
            if (many[0] is null)
                many = null;
        }
    }

    static int IndexOf(T[] many, T item)
    {
        for (var i = 0; i < many.Length; ++i)
            if (ReferenceEquals(many[i], item))
                return i;
        return -1;
    }

    /// <summary>
    /// Many in order, any of whom joins or leaves without the others being looked at
    /// </summary>
    sealed class Crowd
    {
        internal Crowd(T[] those)
        {
            foreach (var one in those)
                AddLast(one);
        }

        readonly LinkedList<T> order = new();
        readonly Dictionary<T, LinkedListNode<T>> places = new(ReferenceEqualityComparer.Instance);

        internal int Count =>
            order.Count;

        internal void AddFirst(T item) =>
            places.Add(item, order.AddFirst(item));

        internal void AddLast(T item) =>
            places.Add(item, order.AddLast(item));

        internal bool Contains(T item) =>
            places.ContainsKey(item);

        internal void Remove(T item)
        {
            if (places.Remove(item, out var place))
                order.Remove(place);
        }

        internal T[] ToArray()
        {
            var those = new T[order.Count];
            order.CopyTo(those, 0);
            return those;
        }
    }
}
