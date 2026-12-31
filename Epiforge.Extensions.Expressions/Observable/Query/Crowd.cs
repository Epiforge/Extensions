namespace Epiforge.Extensions.Expressions.Observable.Query;

/// <summary>
/// The many nodes which hang on one subject, any of which hangs or leaves without the others being walked past
/// </summary>
sealed class Crowd<T>
{
    internal Crowd(Subject<T> subject)
    {
        Link<T> last = subject;
        for (var node = subject.Next; node is not null; node = node.Next)
        {
            Note(node, last);
            last = node;
        }
    }

    readonly Dictionary<Placed<T>, Link<T>> before = new(ReferenceEqualityComparer.Instance);
    readonly Dictionary<object, Few<Placed<T>>> byQuery = new(ReferenceEqualityComparer.Instance);

    int listening;

    /// <summary>
    /// Takes in a node which hangs already
    /// </summary>
    internal void Add(Placed<T> node, Link<T> after)
    {
        if (before.ContainsKey(node))
            return;
        Note(node, after);
        if (node.Next is { } next)
            before[next] = node;
    }

    internal Link<T> Before(Placed<T> node) =>
        before[node];

    internal int Count =>
        before.Count;

    internal bool IsListening =>
        listening > 0;

    void Note(Placed<T> node, Link<T> after)
    {
        before.Add(node, after);
        if (node.Listens)
            ++listening;
        ref var nodes = ref CollectionsMarshal.GetValueRefOrAddDefault(byQuery, node.Keeper, out _);
        nodes.Add(node);
    }

    internal Few<Placed<T>> Of(object query) =>
        byQuery.GetValueOrDefault(query);

    /// <summary>
    /// Forgets a node which no longer hangs
    /// </summary>
    internal void Remove(Placed<T> node)
    {
        if (!before.Remove(node, out var after))
            return;
        if (node.Listens)
            --listening;
        if (node.Next is { } next)
            before[next] = after;
        ref var nodes = ref CollectionsMarshal.GetValueRefOrNullRef(byQuery, node.Keeper);
        for (var i = 0; i < nodes.Count; ++i)
            if (nodes[i] == node)
            {
                nodes.RemoveRange(i, 1);
                break;
            }
        if (nodes.Count == 0)
            byQuery.Remove(node.Keeper);
    }
}
