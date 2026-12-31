namespace Epiforge.Extensions.Expressions.Observable.Query;

/// <summary>
/// Elements of another query in places of their own, of which nothing is read
/// </summary>
abstract class Placement<T>(Query<T> over) :
    Derived<T, T>(over, Plan<T>.Deaf)
{
    readonly Places<T, Node> nodes = new();

    internal sealed override int Count =>
        nodes.Count;

    internal sealed override T this[int index] =>
        (uint)index < (uint)Count ? nodes[index].Element : throw new ArgumentOutOfRangeException(nameof(index));

    internal sealed override void CopyTo(Span<Link<T>> links) =>
        nodes.CopyTo(links);

    /// <summary>
    /// Takes one run in the place of another, and tells of it
    /// </summary>
    protected void Exchange(int at, int count, in Few<Node> joining)
    {
        if (count == 0 && joining.Count == 0)
            return;
        var isCountChanging = count != joining.Count;
        if (isCountChanging)
            TellChanging();
        var leaving = nodes.RemoveRange(at, count);
        nodes.InsertRange(at, joining);
        Tell(Change<T>.Spliced(at, Links(leaving), Links(joining)), isCountChanging);
        LetLeave(leaving);
    }

    /// <summary>
    /// Takes other elements in place of all, and tells of that
    /// </summary>
    protected void ExchangeAll(in Few<Node> joining)
    {
        var isCountChanging = Count != joining.Count;
        if (isCountChanging)
            TellChanging();
        var leaving = nodes.RemoveRange(0, Count);
        nodes.InsertRange(0, joining);
        Tell(Change<T>.Reset(IsRead ? Links(leaving) : default), isCountChanging);
        LetLeave(leaving);
    }

    void LetLeave(in Few<Node> leaving)
    {
        for (var i = 0; i < leaving.Count; ++i)
            leaving[i].Leave(this);
    }

    internal sealed override Link<T> LinkAt(int index) =>
        nodes[index];

    static Few<Link<T>> Links(in Few<Node> nodes)
    {
        var links = default(Few<Link<T>>);
        for (var i = 0; i < nodes.Count; ++i)
            links.Add(nodes[i]);
        return links;
    }

    protected void Move(int from, int to, int count)
    {
        var moving = nodes.RemoveRange(from, count);
        nodes.InsertRange(to, moving);
        Tell(Change<T>.Moved(Links(moving), from, to), false);
    }

    protected sealed override void Reconsider(Node node)
    {
    }

    protected sealed override void ReconsiderAll()
    {
    }

    protected sealed override void UnhookNodes()
    {
        for (var node = Count > 0 ? nodes[0] : null; node is not null; node = nodes.Next(node))
            node.Leave(this);
    }
}
