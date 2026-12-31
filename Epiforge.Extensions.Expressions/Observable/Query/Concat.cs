namespace Epiforge.Extensions.Expressions.Observable.Query;

/// <summary>
/// The elements of one query and then those of another, neither of which are kept here
/// </summary>
/// <remarks>
/// A query below can be ahead: it has changed, and this hasn't told of it yet. Whoever looks meanwhile sees what there was before, worked out from what isn't told yet.
/// </remarks>
sealed class Concat<T> :
    Query<T>
{
    internal Concat(Query<T> first, Query<T> second) :
        base(first.Observer, first.Gate)
    {
        this.first = new(this, first);
        this.second = new(this, second);
        Gate.Meet(second.Gate);
        Observer.NoteReading(second.Observer);
        Leaves = first.Leaves + second.Leaves;
    }

    readonly Side first;
    bool isFaultChanged = true;
    readonly Side second;

    Queue<(Side Side, Change<T> Change, int Joining)>? untold;

    protected override int Waiting =>
        untold?.Count ?? 0;

    internal override int Count =>
        first.Count + second.Count;

    internal override T this[int index] =>
        index - first.Count is var beyond && beyond < 0 ? first[index] : second[beyond];

    internal override int Leaves { get; }

    internal override bool IsAhead(int leaf) =>
        leaf < first.Query.Leaves ? first.IsAhead(leaf) : second.IsAhead(leaf - first.Query.Leaves);

    internal override void AddCounts(List<int> counts)
    {
        first.AddCounts(counts);
        second.AddCounts(counts);
    }

    internal override void CopyTo(Span<Link<T>> links)
    {
        var count = first.Count;
        first.CopyTo(links[..count]);
        second.CopyTo(links[count..]);
    }

    internal override void CopyTo(Span<T> elements)
    {
        var count = first.Count;
        first.CopyTo(elements[..count]);
        second.CopyTo(elements[count..]);
    }

    /// <summary>
    /// Tells of the first change which isn't told yet, which until then is what sets this apart from the queries below
    /// </summary>
    void Follow()
    {
        var (side, change, joining) = untold!.Peek();
        var isReset = change.Action == NotifyCollectionChangedAction.Reset;
        var isCountChanging = isReset || change.Old.Count != change.New.Count;
        if (isCountChanging)
            TellChanging();
        if (!isReset)
            change = side == second ? change.Behind(first.Count, first.Query.Leaves) : change;
        else if (IsRead)
        {
            var counts = new List<int>();
            AddCounts(counts);
            change = Change<T>.Reset(new(Links()), [.. counts]);
        }
        untold.Dequeue();
        side.Take(joining);
        Tell(change, isCountChanging);
    }

    void Hear(Side side, in Change<T> change)
    {
        if (IsReleased)
            return;
        var count = side.Query.Count;
        var joining = count - change.CountBefore(count);
        (untold ??= []).Enqueue((side, change, joining));
        Disturb();
        if (IsBusy)
            return;
        Begin();
        End();
    }

    void HearFault()
    {
        isFaultChanged = true;
        Disturb();
        if (IsReleased || IsBusy)
            return;
        Begin();
        End();
    }

    internal override Link<T> LinkAt(int index) =>
        index - first.Count is var beyond && beyond < 0 ? first.LinkAt(index) : second.LinkAt(beyond);

    internal void Start()
    {
        Begin();
        Disturb();
        first.Join();
        second.Join();
        TakeSteps(first.Query.Steps + second.Query.Steps);
        End();
    }

    protected override bool TakeDisturbance()
    {
        if (untold is { Count: > 0 })
        {
            Follow();
            return true;
        }
        if (TakeEndsOfSteps())
            return true;
        if (!isFaultChanged)
            return false;
        isFaultChanged = false;
        TellFault(Together(first.Query.Fault, second.Query.Fault is { } fault ? [fault] : null));
        return true;
    }

    protected override void Unhook()
    {
        untold = null;
        first.Query.Detach(first);
        second.Query.Detach(second);
    }

    /// <summary>
    /// One of the two queries, which may be the same one, as it was before what isn't told yet
    /// </summary>
    sealed class Side(Concat<T> concat, Query<T> query) :
        IPassesOn,
        IReader<T>
    {
        void IFollowed.AddFollowersTo(Followers followers) =>
            followers.Add(concat);

        /// <summary>
        /// How many changes the query had told when it last told this one
        /// </summary>
        int heard;

        /// <summary>
        /// How many elements there are but for the changes which the concat hasn't told yet, kept so that nobody asks all concats below
        /// </summary>
        int count;

        internal readonly Query<T> Query = query;

        internal int Count =>
            concat.IsReleased ? Query.Count : count;

        internal T this[int index] =>
            IsBehind ? LinkAt(index).Root.Element : Query[index];

        bool IsBehind =>
            !concat.IsReleased && (concat.untold is { Count: > 0 } || heard != Query.ChangesTold);

        public void Hear(in Change<T> change)
        {
            using var entered = concat.Gate.EnterFrom(Query.Gate);
            heard = Query.ChangesTold;
            concat.Hear(this, change);
        }

        public void HearFault()
        {
            using var entered = concat.Gate.EnterFrom(Query.Gate);
            concat.HearFault();
        }

        public void HearSteps(int by)
        {
            using var entered = concat.Gate.EnterFrom(Query.Gate);
            concat.HearSteps(by);
        }

        internal bool IsAhead(int leaf) =>
            IsBehind || Query.IsAhead(leaf);

        internal void AddCounts(List<int> counts)
        {
            var own = new List<int>();
            Query.AddCounts(own);
            if (IsBehind)
                foreach (var change in Untold().Reverse())
                    change.Undo(own);
            counts.AddRange(own);
        }

        internal void CopyTo(Span<Link<T>> links)
        {
            if (IsBehind)
                LinksBefore().CopyTo(links);
            else
                Query.CopyTo(links);
        }

        internal void CopyTo(Span<T> elements)
        {
            if (!IsBehind)
                Query.CopyTo(elements);
            else
                Write(LinksBefore(), elements);
        }

        internal void Join()
        {
            Query.Attach(this);
            heard = Query.ChangesTold;
            count = Query.Count;
        }

        internal Link<T> LinkAt(int index)
        {
            if (IsBehind)
                foreach (var change in Untold())
                    if (change.Before(ref index) is { } link)
                        return link;
            return Query.LinkAt(index);
        }

        Link<T>[] LinksBefore()
        {
            var before = Query.Links().ToList();
            foreach (var change in Untold().Reverse())
                change.Undo(before);
            return [.. before];
        }

        /// <summary>
        /// Takes note that the concat tells of a change
        /// </summary>
        internal void Take(int joining) =>
            count += joining;

        /// <summary>
        /// Yields the changes which the concat hasn't told yet, the last of which it may not even have heard of
        /// </summary>
        IEnumerable<Change<T>> Untold()
        {
            foreach (var (side, change, _) in concat.untold ?? [])
                if (side == this)
                    yield return change;
            if (heard != Query.ChangesTold)
                yield return Query.ChangeTold;
        }
    }
}
