namespace Epiforge.Extensions.Expressions.Observable.Query;

/// <summary>
/// Elements which come from outside of all queries and are kept here, so that queries over this see each change as it is told
/// </summary>
abstract class Listed<T>(CollectionObserver observer, Gate gate) :
    Query<T>(observer, gate)
{
    protected Places<T, Subject<T>> held = new();

    internal sealed override int Count =>
        held.Count;

    internal sealed override T this[int index] =>
        (uint)index < (uint)Count ? held[index].Element : throw new ArgumentOutOfRangeException(nameof(index));

    internal sealed override void CopyTo(Span<Link<T>> links) =>
        held.CopyTo(links);

    internal sealed override void CopyTo(Span<T> elements)
    {
        var i = 0;
        for (var subject = held.Count > 0 ? held[0] : null; subject is not null; subject = held.Next(subject))
            elements[i++] = subject.Element;
    }

    /// <summary>
    /// Makes a change of elements which are all at hand, and tells of it
    /// </summary>
    protected void Exchange(in Change<T> change)
    {
        var isCountChanging = change.Old.Count != change.New.Count;
        if (isCountChanging)
            TellChanging();
        if (change.Old.Count > 0)
            held.RemoveRange(change.From, change.Old.Count);
        var joining = default(Few<Subject<T>>);
        for (var i = 0; i < change.New.Count; ++i)
            joining.Add(change.New[i].Root);
        if (joining.Count > 0)
            held.InsertRange(change.To, joining);
        Tell(change, isCountChanging);
    }

    /// <summary>
    /// Has others in the place of all elements, and tells of it
    /// </summary>
    protected void Exchange(Places<T, Subject<T>> others)
    {
        var isCountChanging = others.Count != held.Count;
        if (isCountChanging)
            TellChanging();
        var old = IsRead ? new Few<Link<T>>(Links()) : default;
        held = others;
        Tell(Change<T>.Reset(old), isCountChanging);
    }

    internal sealed override Link<T> LinkAt(int index) =>
        held[index];

    protected static Places<T, Subject<T>> Placed(IEnumerable<T> elements)
    {
        var placed = new Places<T, Subject<T>>();
        var subjects = default(Few<Subject<T>>);
        foreach (var element in elements)
            subjects.Add(new(element));
        placed.InsertRange(0, subjects);
        return placed;
    }
}
