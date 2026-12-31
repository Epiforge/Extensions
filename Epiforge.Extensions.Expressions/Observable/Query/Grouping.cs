namespace Epiforge.Extensions.Expressions.Observable.Query;

/// <summary>
/// The elements of one key, as a query which belongs to the one that groups
/// </summary>
/// <remarks>
/// It keeps nothing but whom it tells. Whatever reads it holds the query which groups.
/// </remarks>
sealed class Grouping<T, TKey> :
    Query<T>
{
    internal Grouping(Groups<T, TKey> owner, Groups<T, TKey>.Group group) :
        base(owner.Observer, owner.Gate)
    {
        this.group = group;
        this.owner = owner;
        Take(owner.Fault);
        Handle = new(this, group.Key);
        Show(Handle);
    }

    readonly Groups<T, TKey>.Group group;
    readonly Groups<T, TKey> owner;

    internal override int Count =>
        group.Members.Count;

    /// <summary>
    /// Leaves what is to be disposed of to the query which groups, since a change ends there and never here
    /// </summary>
    internal override void BeginTelling() =>
        owner.BeginTelling();

    internal GroupingHandle<TKey, T> Handle { get; }

    internal override T this[int index] =>
        (uint)index < (uint)Count ? group.Members[index].Element : throw new ArgumentOutOfRangeException(nameof(index));

    internal override void CopyTo(Span<Link<T>> links)
    {
        for (var i = 0; i < links.Length; ++i)
            links[i] = group.Members[i];
    }

    protected override void CountIn() =>
        owner.Use();

    /// <summary>
    /// Whether this is in the list of those which are followed
    /// </summary>
    internal bool IsNoted;

    internal bool IsRetired;
    internal Grouping<T, TKey>? NextFollowed;
    internal Grouping<T, TKey>? PreviousFollowed;

    internal override void NoteFollowed()
    {
        if (!IsNoted)
            owner.NoteFollowed(this);
    }

    /// <summary>
    /// Takes as many steps as the query which groups, before this tells of one of them and whenever that takes one
    /// </summary>
    internal void Align() =>
        TakeSteps(owner.Steps - Steps);

    /// <summary>
    /// Has whoever still holds this know that nothing will change any more
    /// </summary>
    internal void Retire()
    {
        owner.NoteRetired(this);
        Handle.End();
    }

    internal void Foretell() =>
        TellChanging();

    internal override void LetGo() =>
        owner.LetGo();

    internal override Link<T> LinkAt(int index) =>
        group.Members[index];

    static Few<Link<T>> Links(in Few<ByKey<T, TKey, IObservableGrouping<TKey, T>>.Member> members)
    {
        var links = default(Few<Link<T>>);
        for (var i = 0; i < members.Count; ++i)
            links.Add(members[i]);
        return links;
    }

    internal override void Return(Hold<T> handle)
    {
        if (handle != Handle)
            base.Return(handle);
    }

    internal void ShowFault(Exception? fault)
    {
        owner.NoteTelling(this);
        TellFault(fault);
    }

    protected override bool TakeDisturbance() =>
        false;

    internal void TellOf(in Change<T> change, in Audience<T> audience)
    {
        owner.NoteTelling(this);
        Tell(change, change.CountBefore(Count) != Count, audience);
    }

    /// <summary>
    /// Yields what a turn of the query which groups changed here, unless that is nothing
    /// </summary>
    internal bool TryChange(bool isAll, bool isMove, out Change<T> change)
    {
        change = isAll ? Change<T>.Reset(Links(group.Left))
            : isMove ? Change<T>.Moved(Links(group.Joining), group.At, group.To)
            : Change<T>.Spliced(group.At, Links(group.Left), Links(group.Joining));
        return !isMove || group.At != group.To;
    }

    internal override bool TryUse() =>
        owner.TryUse();

    protected override void Unhook()
    {
    }
}

/// <summary>
/// What consumers hold of a grouping, which is the same for all of them
/// </summary>
sealed class GroupingHandle<TKey, T>(Query<T> query, TKey key) :
    Handle<T>(query),
    IObservableGrouping<TKey, T>
{
    public TKey Key { get; } = key;

    /// <summary>
    /// Does nothing, since others may hold this too, and it ends with the query which groups
    /// </summary>
    public override void Dispose()
    {
    }

    internal void End() =>
        base.Dispose();

    public override string ToString() =>
        $"{Key}: {Count}";
}
