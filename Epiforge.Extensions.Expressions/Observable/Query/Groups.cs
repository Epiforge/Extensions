namespace Epiforge.Extensions.Expressions.Observable.Query;

/// <summary>
/// The elements of another query grouped by key, in the order in which that query has the first of each
/// </summary>
/// <remarks>
/// A grouping stays the same object for as long as it has elements; in a lookup it stays for good, and so does one asked for by a key which nothing has.
/// </remarks>
sealed class Groups<T, TKey>(Query<T> over, Reading<T, TKey> selector, IEqualityComparer<TKey>? comparer, bool isLookup) :
    ByKey<T, TKey, IObservableGrouping<TKey, T>>(over, selector, comparer)
{
    /// <summary>
    /// To how many groupings one change may have done something for the list of them to be used again
    /// </summary>
    const int MostKept = 4;

    /// <summary>
    /// The first of the groupings which somebody follows or ever did, since of many groupings most may be followed by nobody
    /// </summary>
    Grouping<T, TKey>? followed;

    readonly object followedLock = new();

    ImmutableDictionary<Key<TKey>, Group> asked = ImmutableDictionary<Key<TKey>, Group>.Empty.WithComparers(KeyComparer<TKey>.For(comparer));
    readonly Places<IObservableGrouping<TKey, T>, Shown> shown = new();

    /// <summary>
    /// Groupings which have told something since this began to take steps, and take them too until it ends
    /// </summary>
    readonly List<Grouping<T, TKey>> inSteps = [];

    /// <summary>
    /// The list in which the last change to several groupings was kept, to be used again
    /// </summary>
    List<(Grouping<T, TKey>, Change<T>, Audience<T>)>? telling;

    internal override int Count =>
        shown.Count;

    internal override IObservableGrouping<TKey, T> this[int index] =>
        (uint)index < (uint)Count ? shown[index].Element : throw new ArgumentOutOfRangeException(nameof(index));

    protected override bool Retains =>
        isLookup;

    /// <summary>
    /// Adds the change of the list of groupings to what those which changed have told
    /// </summary>
    void Arrange(in Few<Kin> touched)
    {
        List<Group>? changed = null, joining = null;
        for (var i = 0; i < touched.Count; ++i)
        {
            var group = (Group)touched[i];
            if (group.Shown.Block is null)
            {
                if (group.Members.Count > 0)
                    (joining ??= []).Add(group);
            }
            else if (group.Members.Count == 0 || group.Members[0] != group.First || group.Leaving > 0 && group.At == 0)
                (changed ??= []).Add(group);
        }
        if (changed is null && joining is null)
            return;
        joining ??= [];
        var leaving = Misplaced(changed ?? [], out var staying);
        if (staying.Count > 1)
        {
            leaving.AddRange(staying);
            joining.AddRange(staying);
        }
        Remove(leaving);
        if (staying.Count == 1)
            Move(staying[0]);
        Insert(joining);
    }

    /// <summary>
    /// Yields the grouping of a key, which may have no elements
    /// </summary>
    /// <remarks>
    /// Any number of threads may ask at once, but none during a change. The app's comparer runs under no lock.
    /// </remarks>
    internal IObservableGrouping<TKey, T> Ask(TKey key)
    {
        if (TryFind(key, out var kin))
            return ((Group)kin).Shown.Element;
        return ImmutableInterlocked.GetOrAdd(ref asked, new(key), key => new Group(this, key.Value)).Shown.Element;
    }

    internal override void CopyTo(Span<Link<IObservableGrouping<TKey, T>>> links) =>
        shown.CopyTo(links);

    protected override void Follow(in Turn turn)
    {
        var touched = turn.Touched;
        if (touched.Count == 0 && !turn.IsAll)
            return;
        var isAlone = Steps == 0;
        if (isAlone)
            BeginSteps();
        if (touched.Count == 1)
        {
            var grouping = ((Group)touched[0]).Grouping;
            if (grouping.TryChange(turn.IsAll, turn.To >= 0, out var change))
                grouping.TellOf(change, grouping.Settle(change));
        }
        else
            TellTogether(turn);
        if (turn.IsAll)
            Replace(touched);
        else
            Arrange(touched);
        if (isAlone)
            EndSteps();
    }

    protected override void Foretell(in Turn turn)
    {
        for (var i = 0; i < turn.Touched.Count; ++i)
            if (turn.Touched[i] is Group group && group.Leaving != group.Joining.Count)
                group.Grouping.Foretell();
    }

    protected override void Forget(Kin kin) =>
        ((Group)kin).Grouping.Retire();

    void Insert(List<Group> joining)
    {
        joining.Sort(static (x, y) => x.Members[0].ComparePlaceTo(y.Members[0]));
        for (int first = 0, next; first < joining.Count; first = next)
        {
            var at = shown.FirstWhere(new Behind(joining[first].Members[0]));
            var run = default(Few<Shown>);
            for (next = first; next < joining.Count && (next == first || at == shown.Count || shown[at].Group.Members[0].ComparePlaceTo(joining[next].Members[0]) > 0); ++next)
                run.Add(joining[next].Shown);
            TellChanging();
            shown.InsertRange(at, run);
            Tell(Change<IObservableGrouping<TKey, T>>.Spliced(at, default, Links(run)), true);
        }
    }

    internal override Link<IObservableGrouping<TKey, T>> LinkAt(int index) =>
        shown[index];

    static Few<Link<IObservableGrouping<TKey, T>>> Links(in Few<Shown> shown)
    {
        var links = default(Few<Link<IObservableGrouping<TKey, T>>>);
        for (var i = 0; i < shown.Count; ++i)
            links.Add(shown[i]);
        return links;
    }

    protected override Kin Make(TKey key)
    {
        if (asked.IsEmpty || !asked.TryGetValue(new(key), out var group))
            return new Group(this, key);
        asked = asked.Remove(new(key));
        return group;
    }

    /// <summary>
    /// Finds out of those which may stand in the wrong place now which have to leave, and which only have to stand elsewhere
    /// </summary>
    /// <remarks>
    /// All others are in order. Each is measured by the nearest on either side which is known to stand right.
    /// </remarks>
    List<Group> Misplaced(List<Group> changed, out List<Group> staying)
    {
        var leaving = new List<Group>();
        staying = [];
        if (changed.Count > 1)
            changed.Sort(static (x, y) => x.Shown.ComparePlaceTo(y.Shown));
        var after = new Shown?[changed.Count];
        for (var i = changed.Count - 1; i >= 0; --i)
        {
            var next = shown.Next(changed[i].Shown);
            after[i] = i + 1 < changed.Count && next == changed[i + 1].Shown ? after[i + 1] : next;
        }
        Shown? right = null;
        for (var i = 0; i < changed.Count; ++i)
        {
            var group = changed[i];
            var previous = shown.Previous(group.Shown);
            var before = i > 0 && previous == changed[i - 1].Shown ? right : previous;
            var isRight = group.Members.Count > 0
                && (before is null || before.Group.Members[0].ComparePlaceTo(group.Members[0]) < 0)
                && (after[i] is not { } behind || behind.Group.Members[0].ComparePlaceTo(group.Members[0]) > 0);
            right = isRight ? group.Shown : before;
            if (!isRight)
                (group.Members.Count > 0 ? staying : leaving).Add(group);
        }
        return leaving;
    }

    void Move(Group group)
    {
        var from = shown.PlaceOf(group.Shown);
        shown.Remove(group.Shown);
        var to = shown.FirstWhere(new Behind(group.Members[0]));
        shown.InsertRange(to, new(group.Shown));
        Tell(Change<IObservableGrouping<TKey, T>>.Moved(new(group.Shown), from, to), false);
    }

    /// <summary>
    /// Has a grouping which is about to tell something take the steps this is taking
    /// </summary>
    internal void NoteTelling(Grouping<T, TKey> grouping)
    {
        if (grouping.Steps == Steps)
            return;
        if (grouping.Steps == 0)
            inSteps.Add(grouping);
        grouping.Align();
    }

    protected override void PassSteps(int by)
    {
        for (var i = 0; i < inSteps.Count; ++i)
            inSteps[i].Align();
        if (Steps == 0)
            inSteps.Clear();
    }

    void Remove(List<Group> leaving)
    {
        if (leaving.Count > 1)
            leaving.Sort(static (x, y) => x.Shown.ComparePlaceTo(y.Shown));
        for (int last = leaving.Count, first; last > 0; last = first)
        {
            for (first = last - 1; first > 0 && shown.Previous(leaving[first].Shown) == leaving[first - 1].Shown; --first)
            {
            }
            var at = shown.PlaceOf(leaving[first].Shown);
            TellChanging();
            var run = shown.RemoveRange(at, last - first);
            Tell(Change<IObservableGrouping<TKey, T>>.Spliced(at, Links(run), default), true);
        }
    }

    void Replace(in Few<Kin> touched)
    {
        var groups = new List<Group>();
        for (var i = 0; i < touched.Count; ++i)
            if (touched[i].Members.Count > 0)
                groups.Add((Group)touched[i]);
        groups.Sort(static (x, y) => x.Members[0].ComparePlaceTo(y.Members[0]));
        var isCountChanging = groups.Count != Count;
        if (isCountChanging)
            TellChanging();
        var leaving = shown.RemoveRange(0, Count);
        shown.InsertRange(0, new(groups.ConvertAll(static group => group.Shown).ToArray()));
        Tell(Change<IObservableGrouping<TKey, T>>.Reset(IsRead ? Links(leaving) : default), isCountChanging);
    }

    protected override void TellOutcome()
    {
        var before = Fault;
        base.TellOutcome();
        if (ReferenceEquals(before, Fault))
            return;
        foreach (var kin in Kins)
            ((Group)kin).Grouping.ShowFault(Fault);
        foreach (var group in asked.Values)
            group.Grouping.ShowFault(Fault);
    }

    /// <summary>
    /// Adds the groupings which somebody may follow too
    /// </summary>
    protected override void AddFollowersTo(Followers followers)
    {
        base.AddFollowersTo(followers);
        lock (followedLock)
            for (var grouping = followed; grouping is not null; grouping = grouping.NextFollowed)
                followers.Add(grouping);
    }

    /// <summary>
    /// Notes that somebody follows a grouping from now on
    /// </summary>
    internal void NoteFollowed(Grouping<T, TKey> grouping)
    {
        lock (followedLock)
        {
            if (grouping.IsNoted || grouping.IsRetired)
                return;
            grouping.IsNoted = true;
            (grouping.NextFollowed, followed) = (followed, grouping);
            if (grouping.NextFollowed is { } next)
                next.PreviousFollowed = grouping;
        }
    }

    internal void NoteRetired(Grouping<T, TKey> grouping)
    {
        lock (followedLock)
        {
            grouping.IsRetired = true;
            if (!grouping.IsNoted)
                return;
            grouping.IsNoted = false;
            if (grouping.PreviousFollowed is { } previous)
                previous.NextFollowed = grouping.NextFollowed;
            else
                followed = grouping.NextFollowed;
            if (grouping.NextFollowed is { } next)
                next.PreviousFollowed = grouping.PreviousFollowed;
            grouping.NextFollowed = grouping.PreviousFollowed = null;
        }
    }

    /// <summary>
    /// Tells of what one change did to several groupings, all of which show it already
    /// </summary>
    /// <remarks>
    /// Who hears of it is settled for all before the first tells. Otherwise what a handler of one makes over another would find the change made and hear of it too.
    /// </remarks>
    void TellTogether(in Turn turn)
    {
        var those = telling ?? new();
        telling = null;
        using var told = Chain.Current.BeginTelling(this);
        for (var i = 0; i < turn.Touched.Count; ++i)
        {
            var grouping = ((Group)turn.Touched[i]).Grouping;
            if (grouping.TryChange(turn.IsAll, turn.To >= 0, out var change))
                those.Add((grouping, change, grouping.Settle(change)));
        }
        foreach (var (grouping, change, audience) in those)
            grouping.TellOf(change, audience);
        if (those.Count > MostKept)
            return;
        those.Clear();
        telling = those;
    }

    /// <summary>
    /// Finds the grouping of a key which is among those shown
    /// </summary>
    internal bool TryGet(TKey key, [MaybeNullWhen(false)] out IObservableGrouping<TKey, T> grouping)
    {
        grouping = TryFind(key, out var kin) && ((Group)kin).Shown.Block is not null ? ((Group)kin).Shown.Element : null;
        return grouping is not null;
    }

    protected override void UnhookNodes()
    {
        base.UnhookNodes();
        foreach (var kin in Kins)
            Discards.Run(((Group)kin).Grouping.Retire);
        foreach (var group in asked.Values)
            Discards.Run(group.Grouping.Retire);
    }

    /// <summary>
    /// Whether a grouping's first element stands behind another
    /// </summary>
    readonly struct Behind(Member member) :
        Places<IObservableGrouping<TKey, T>, Shown>.ITest
    {
        public bool Holds(Shown shown) =>
            shown.Group.Members[0].ComparePlaceTo(member) > 0;
    }

    internal sealed class Group :
        Kin
    {
        internal Group(Groups<T, TKey> owner, TKey key) :
            base(key)
        {
            Grouping = new(owner, this);
            Shown = new(this, Grouping.Handle);
        }

        internal readonly Grouping<T, TKey> Grouping;
        internal readonly Shown Shown;
    }

    /// <summary>
    /// A grouping in its place among the others, on which queries over all of them hang their nodes
    /// </summary>
    internal sealed class Shown(Group group, IObservableGrouping<TKey, T> grouping) :
        Subject<IObservableGrouping<TKey, T>>(grouping)
    {
        internal readonly Group Group = group;
    }
}
