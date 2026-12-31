namespace Epiforge.Extensions.Expressions.Observable.Query;

/// <summary>
/// The first of all elements of another query which have the same key, in that query's order
/// </summary>
/// <remarks>
/// Whoever loses a key to another goes before that one comes, so that no key is ever there twice.
/// Any other element of a key is at fault for a reason which is given here, unless there is none.
/// </remarks>
sealed class Distinct<T, TKey>(Query<T> over, Evaluator<T, TKey> key, IEqualityComparer<TKey>? comparer, Exception? ifAnother = null) :
    ByKey<T, TKey, T>(over, new(Plan<T>.Deaf, key), comparer),
    IIndex<TKey, T>
{
    public IEqualityComparer<TKey>? Comparer { get; } = comparer;

    public IComparer<TKey>? Order =>
        null;

    internal override int Count =>
        members.ChosenCount;

    internal override T this[int index] =>
        (uint)index < (uint)Count ? members.ChosenAt(index).Element : throw new ArgumentOutOfRangeException(nameof(index));

    bool isInSteps;

    /// <summary>
    /// Begins to take steps if a member which neither leaves nor joins is the first of its key by a change, or no longer is
    /// </summary>
    void Begin(in Turn turn, Predicate<Kin> isOther)
    {
        for (var i = 0; i < turn.Touched.Count; ++i)
            isInSteps |= isOther(turn.Touched[i]);
        if (isInSteps)
            BeginSteps();
    }

    /// <summary>
    /// Shows a member or doesn't any more, and tells of it
    /// </summary>
    void Choose(Member member, bool isChosen)
    {
        TellChanging();
        members.Choose(member, isChosen);
        var link = new Few<Link<T>>(member);
        var rank = members.ChosenBefore(member);
        Tell(isChosen ? Change<T>.Spliced(rank, default, link) : Change<T>.Spliced(rank, link, default), true);
    }

    static Few<Link<T>> Chosen(in Few<Member> members)
    {
        var chosen = default(Few<Link<T>>);
        for (var i = 0; i < members.Count; ++i)
            if (members[i].IsChosen)
                chosen.Add(members[i]);
        return chosen;
    }

    internal override void CopyTo(Span<Link<T>> links)
    {
        var i = 0;
        for (var member = members.Count > 0 ? members[0] : null; member is not null; member = members.Next(member))
            if (member.IsChosen)
                links[i++] = member;
    }

    /// <remarks>
    /// While a change is told, that may still be the one there was, or none.
    /// </remarks>
    public Link<T>? Find(TKey key) =>
        !TryFind(key, out var kin) ? null
        : kin.Members.Count > 0 && kin.Members[0].IsChosen ? kin.Members[0]
        : kin.Stir?.First is { Block: not null, IsChosen: true } first ? first
        : null;

    protected override void Follow(in Turn turn)
    {
        if (ifAnother is not null)
            FindFault(turn);
        if (turn.To >= 0)
            Begin(turn, static kin => kin.First != kin.Members[0]);
        var (lost, gained) = (Chosen(turn.Leaving), Chosen(turn.Joining));
        if (turn.IsAll)
            Tell(Change<T>.Reset(lost), lost.Count != gained.Count);
        else if (turn.To >= 0)
        {
            var rank = members.ChosenBefore(turn.To);
            var before = turn.To > turn.At ? members.ChosenBefore(turn.At) : members.ChosenBefore(turn.At + turn.Leaving.Count) - lost.Count;
            if (lost.Count > 0 && rank != before)
                Tell(Change<T>.Moved(lost, before, rank), false);
        }
        else if (lost.Count > 0 || gained.Count > 0)
            Tell(Change<T>.Spliced(members.ChosenBefore(turn.At), lost, gained), lost.Count != gained.Count);
        for (var i = 0; i < turn.Touched.Count; ++i)
        {
            var kin = turn.Touched[i];
            if (kin.Members.Count == 0 || kin.Members[0].IsChosen)
                continue;
            if (kin.First is { Block: not null } first)
                Choose(first, false);
            Choose(kin.Members[0], true);
        }
        if (isInSteps)
            EndSteps();
        isInSteps = false;
    }

    /// <summary>
    /// Has whoever isn't the first of a key be at fault, and whoever is not
    /// </summary>
    void FindFault(in Turn turn)
    {
        for (var i = 0; i < turn.Joining.Count; ++i)
            if (turn.Joining[i] is { IsChosen: false, IsFaulted: false, Kin: not null } another)
                NoteFault(another, ifAnother!);
        for (var i = 0; i < turn.Touched.Count; ++i)
        {
            var kin = turn.Touched[i];
            if (kin.Members.Count == 0)
                continue;
            if (kin.First is { Block: not null, IsFaulted: false } first && first != kin.Members[0])
                NoteFault(first, ifAnother!);
            if (kin.Members[0].IsFaulted)
                Mend(kin.Members[0]);
        }
    }

    protected override void Foretell(in Turn turn)
    {
        Begin(turn, static kin => kin.At == 0 && (kin.Leaving == 0 ? kin.First is not null : kin.Joining.Count == 0 && kin.Members.Count > kin.Leaving));
        for (var i = 0; i < turn.Touched.Count; ++i)
            if (turn.Touched[i] is { At: 0, Joining.Count: > 0 } kin)
            {
                if (kin is { Leaving: 0, First: { } first })
                    Choose(first, false);
                kin.Joining[0].IsChosen = true;
            }
        if (Chosen(turn.Leaving).Count != Chosen(turn.Joining).Count)
            TellChanging();
    }

    internal override Link<T> LinkAt(int index) =>
        members.ChosenAt(index);
}
