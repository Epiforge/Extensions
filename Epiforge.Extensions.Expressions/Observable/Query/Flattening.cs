namespace Epiforge.Extensions.Expressions.Observable.Query;

/// <summary>
/// The elements of the sequences a lambda yields for each element of another query, one sequence after the other
/// </summary>
/// <remarks>
/// Each is an element of its own here, so that a sequence which several elements share stands in as many places.
/// A sequence which announces its changes is followed, and any other is read again whenever the lambda is.
/// </remarks>
sealed class Flattening<T, TResult>(Query<T> over, Reading<T, IEnumerable<TResult>?> selector) :
    Derived<T, TResult>(over, selector.Plan)
{
    /// <summary>
    /// The groups, of which those which have elements are chosen
    /// </summary>
    readonly Places<T, Group> groups = new();

    readonly Places<TResult, Subject<TResult>> items = new();
    Queue<(Follower Follower, Change<TResult> Change)>? untold;

    protected override int Waiting =>
        base.Waiting + (untold?.Count ?? 0);

    internal override int Count =>
        items.Count;

    internal override TResult this[int index] =>
        (uint)index < (uint)Count ? items[index].Element : throw new ArgumentOutOfRangeException(nameof(index));

    Group Admit(Link<T> link, List<TResult> elements)
    {
        var group = new Group(this, link);
        if (TryRead(group, out var own))
            elements.AddRange(own);
        group.Count = own.Length;
        return group;
    }

    Few<Group> Admit(in Few<Link<T>> links, out Few<Subject<TResult>> joining)
    {
        var admitted = default(Few<Group>);
        var elements = new List<TResult>();
        for (var i = 0; i < links.Count; ++i)
            admitted.Add(Admit(links[i], elements));
        joining = Subjects(elements);
        for (int i = 0, first = 0; i < admitted.Count; first += admitted[i++].Count)
            if (admitted[i].Count > 0)
                (admitted[i].First, admitted[i].IsChosen) = (joining[first], true);
        return admitted;
    }

    internal override void CopyTo(Span<Link<TResult>> links) =>
        items.CopyTo(links);

    internal override void CopyTo(Span<TResult> elements)
    {
        var i = 0;
        for (var item = Count > 0 ? items[0] : null; item is not null; item = items.Next(item))
            elements[i++] = item.Element;
    }

    /// <summary>
    /// Takes one run in the place of another, and tells of it
    /// </summary>
    void Exchange(int at, int count, in Few<Subject<TResult>> joining)
    {
        if (count == 0 && joining.Count == 0)
            return;
        var leaving = items.RemoveRange(at, count);
        items.InsertRange(at, joining);
        Tell(Change<TResult>.Spliced(at, Links(leaving), Links(joining)), count != joining.Count);
    }

    void Exchange(in Renewal renewal)
    {
        var (group, at, count, elements) = renewal;
        var first = StartOf(group);
        if (count != elements.Count)
            TellChanging();
        var joining = Subjects(elements);
        group.Count += joining.Count - count;
        if (group.IsChosen != group.Count > 0)
            groups.Choose(group, group.Count > 0);
        if (at == 0)
            group.First = joining.Count > 0 ? joining[0] : group.Count > 0 ? items[first + count] : null;
        Exchange(first + at, count, joining);
    }

    void Follow(Follower follower, in Change<TResult> change)
    {
        var group = follower.Group;
        switch (change.Action)
        {
            case NotifyCollectionChangedAction.Move:
                var first = StartOf(group);
                Move(first + change.From, first + change.To, change.Old.Count);
                group.First = items[first];
                break;
            case NotifyCollectionChangedAction.Reset:
                if (untold is { Count: > 0 })
                    untold = new(untold.Where(one => one.Follower != follower));
                if (Difference(group, follower.Query.ToArray()) is { } renewal)
                    Exchange(renewal);
                break;
            default:
                var elements = new List<TResult>(change.New.Count);
                for (var i = 0; i < change.New.Count; ++i)
                    elements.Add(change.New[i].Root.Element);
                Exchange(new(group, change.At, change.Old.Count, elements));
                break;
        }
    }

    void Hear(Follower follower, in Change<TResult> change)
    {
        if (IsBusy)
        {
            (untold ??= []).Enqueue((follower, change));
            Disturb();
            return;
        }
        Begin();
        try
        {
            Follow(follower, change);
        }
        finally
        {
            End();
        }
    }

    /// <summary>
    /// Yields the shortest run of a group's elements which has to go for others, so that those before and behind it stay the elements they are, or all of them if their equality throws
    /// </summary>
    Renewal? Difference(Group group, TResult[] elements)
    {
        var first = StartOf(group);
        int before = 0, behind = 0;
        var least = Math.Min(group.Count, elements.Length);
        try
        {
            while (before < least && Alike.Stays(items[first + before].Element, elements[before]))
                ++before;
            while (behind < least - before && Alike.Stays(items[first + group.Count - 1 - behind].Element, elements[^(behind + 1)]))
                ++behind;
        }
        catch (Exception)
        {
            (before, behind) = (0, 0);
        }
        return group.Count == elements.Length && before == elements.Length ? null : new(group, before, group.Count - before - behind, elements[before..^behind]);
    }

    static void LetLeave(Flattening<T, TResult> owner, in Few<Group> leaving)
    {
        for (var i = 0; i < leaving.Count; ++i)
        {
            leaving[i].Follower?.Leave();
            leaving[i].Leave(owner);
        }
    }

    internal override Link<TResult> LinkAt(int index) =>
        items[index];

    static Few<Link<TResult>> Links(in Few<Subject<TResult>> subjects)
    {
        var links = default(Few<Link<TResult>>);
        for (var i = 0; i < subjects.Count; ++i)
            links.Add(subjects[i]);
        return links;
    }

    void Move(int from, int to, int count)
    {
        if (count == 0 || from == to)
            return;
        var moving = items.RemoveRange(from, count);
        items.InsertRange(to, moving);
        Tell(Change<TResult>.Moved(Links(moving), from, to), false);
    }

    protected override void Reconsider(Node node)
    {
        if (Renewed((Group)node, out var left) is { } renewal)
            Exchange(renewal);
        left?.Leave();
    }

    protected override bool TryReadAgain(Node node) =>
        TryReadAgain(selector.Evaluate, node);

    protected override void ReconsiderAll()
    {
        var renewals = new List<Renewal>();
        var leaving = new List<Follower>();
        for (var group = groups.Count > 0 ? groups[0] : null; group is not null; group = groups.Next(group))
        {
            if (Renewed(group, out var left) is { } renewal)
                renewals.Add(renewal);
            if (left is not null)
                leaving.Add(left);
        }
        if (renewals.Count > 1)
            BeginSteps();
        foreach (var renewal in renewals)
            Exchange(renewal);
        if (renewals.Count > 1)
            EndSteps();
        foreach (var left in leaving)
            left.Leave();
    }

    protected override void Refill(in Few<Link<T>> elements)
    {
        var admitted = Admit(elements, out var joining);
        var isCountChanging = joining.Count != Count;
        if (isCountChanging)
            TellChanging();
        var left = groups.RemoveRange(0, groups.Count);
        groups.InsertRange(0, admitted);
        var leaving = items.RemoveRange(0, Count);
        items.InsertRange(0, joining);
        Tell(Change<TResult>.Reset(IsRead ? Links(leaving) : default), isCountChanging);
        LetLeave(this, left);
    }

    /// <summary>
    /// Reads the sequence for a group again, and yields what has to change for it, and whom it followed until now if that is over
    /// </summary>
    Renewal? Renewed(Group group, out Follower? left)
    {
        left = group.Follower;
        var isOther = TryRead(group, out var elements);
        if (left == group.Follower)
            left = null;
        return isOther ? Difference(group, elements) : null;
    }

    protected override void Shift(in Change<T> change)
    {
        var first = StartOf(groups[change.From]);
        var moving = groups.RemoveRange(change.From, change.Old.Count);
        var count = SumOf(moving);
        var last = change.To < groups.Count ? StartOf(groups[change.To]) : Count;
        groups.InsertRange(change.To, moving);
        Move(first, last > first ? last - count : last, count);
    }

    protected override void Splice(in Change<T> change)
    {
        var admitted = Admit(change.New, out var joining);
        var first = change.At < groups.Count ? StartOf(groups[change.At]) : Count;
        var left = groups.RemoveRange(change.At, change.Old.Count);
        var count = SumOf(left);
        if (count != joining.Count)
            TellChanging();
        groups.InsertRange(change.At, admitted);
        Exchange(first, count, joining);
        LetLeave(this, left);
    }

    /// <summary>
    /// Finds where a group's elements begin, or would if it had any
    /// </summary>
    int StartOf(Group group)
    {
        if (group.Count > 0)
            return items.PlaceOf(group.First!);
        if (groups.ChosenBefore(group) is not (> 0 and var rank))
            return 0;
        var before = groups.ChosenAt(rank - 1);
        return items.PlaceOf(before.First!) + before.Count;
    }

    static Few<Subject<TResult>> Subjects(IReadOnlyList<TResult> elements)
    {
        if (elements.Count == 1)
            return new(new Subject<TResult>(elements[0]));
        var subjects = new Subject<TResult>[elements.Count];
        for (var i = 0; i < subjects.Length; ++i)
            subjects[i] = new(elements[i]);
        return new(subjects);
    }

    static int SumOf(in Few<Group> groups)
    {
        var sum = 0;
        for (var i = 0; i < groups.Count; ++i)
            sum += groups[i].Count;
        return sum;
    }

    protected override bool TakeOtherDisturbance()
    {
        if (untold is not { Count: > 0 })
            return false;
        var (follower, change) = untold.Dequeue();
        if (!follower.HasLeft)
            Follow(follower, change);
        return true;
    }

    /// <summary>
    /// Reads the sequence for a group and its elements, unless it is the one which is followed already
    /// </summary>
    bool TryRead(Group group, out TResult[] elements)
    {
        elements = [];
        TryEvaluate(selector.Evaluate, group, out var sequence);
        if (group.Follower is { } follower && ReferenceEquals(sequence, follower.Sequence))
        {
            follower.HearFault();
            return false;
        }
        group.Follower?.Quit();
        group.Follower = null;
        try
        {
            elements = sequence switch
            {
                null => [],
                _ when CollectionObserver.Announcing(sequence) is { } list => Observer.Using(list, query => group.Follow(this, sequence, query)),
                _ => [.. sequence]
            };
        }
        catch (Exception ex)
        {
            NoteFault(group, ex);
        }
        return true;
    }

    protected override void UnhookNodes()
    {
        for (var group = groups.Count > 0 ? groups[0] : null; group is not null; group = groups.Next(group))
        {
            group.Follower?.Leave();
            group.Leave(this);
        }
    }

    /// <summary>
    /// Follows the sequence of a group for as long as the lambda yields it
    /// </summary>
    sealed class Follower(Flattening<T, TResult> owner, Group group, object sequence, Query<TResult> query) :
        IPassesOn,
        IReader<TResult>
    {
        void IFollowed.AddFollowersTo(Followers followers) =>
            followers.Add(owner);

        internal readonly Group Group = group;
        internal readonly Query<TResult> Query = query;
        internal readonly object Sequence = sequence;
        int steps;

        internal bool HasLeft { get; private set; }

        public void Hear(in Change<TResult> change)
        {
            using var entered = owner.Gate.EnterFrom(Query.Gate);
            if (!HasLeft && !owner.IsReleased)
                owner.Hear(this, change);
        }

        public void HearFault()
        {
            using var entered = owner.Gate.EnterFrom(Query.Gate);
            if (HasLeft || owner.IsReleased)
                return;
            owner.NoteFaultBelow(Group, Query.Fault);
        }

        public void HearSteps(int by)
        {
            using var entered = owner.Gate.EnterFrom(Query.Gate);
            if (!HasLeft)
                HearStepsOf(by);
        }

        internal TResult[] Join()
        {
            owner.Gate.Meet(Query.Gate);
            owner.Observer.NoteReading(Query.Observer);
            Query.Attach(this);
            HearSteps(Query.Steps);
            HearFault();
            return Query.ToArray();
        }

        internal void Leave()
        {
            Quit();
            Query.Detach(this);
            HearStepsOf(-steps);
        }

        void HearStepsOf(int by)
        {
            if (by == 0)
                return;
            steps += by;
            owner.HearSteps(by);
        }

        /// <summary>
        /// Hears nothing more, though the query may be needed until what takes its place has been told
        /// </summary>
        internal void Quit() =>
            HasLeft = true;
    }

    /// <summary>
    /// An element below with its sequence, of which this knows where its elements begin and how many there are
    /// </summary>
    sealed class Group(Flattening<T, TResult> owner, Link<T> taken) :
        Node(owner, taken)
    {
        internal int Count;
        internal Subject<TResult>? First;
        internal Follower? Follower;

        internal TResult[] Follow(Flattening<T, TResult> owner, object sequence, Query<TResult> query) =>
            (Follower = new(owner, this, sequence, query)).Join();
    }

    readonly record struct Renewal(Group Group, int At, int Count, IReadOnlyList<TResult> Elements);
}
