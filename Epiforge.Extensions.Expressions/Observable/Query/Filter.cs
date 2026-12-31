namespace Epiforge.Extensions.Expressions.Observable.Query;

/// <summary>
/// The elements of another query which satisfy a condition, in that query's order
/// </summary>
sealed class Filter<T>(Query<T> over, Reading<T, bool> condition) :
    Derived<T, T>(over, condition.Plan)
{
    bool isExchanging;
    readonly Places<T, Node> nodes = new();

    internal override int Count =>
        nodes.ChosenCount;

    /// <summary>
    /// Whether the query below may be ahead of what is here, from when that changes until its elements have been exchanged here
    /// </summary>
    internal bool IsPassed =>
        isExchanging || IsBehind(0);

    internal override T this[int index] =>
        (uint)index < (uint)Count ? nodes.ChosenAt(index).Element : throw new ArgumentOutOfRangeException(nameof(index));

    Few<Node> Admit(in Few<Link<T>> elements, out Few<Link<T>> satisfying)
    {
        var admitted = default(Few<Node>);
        satisfying = default;
        for (var i = 0; i < elements.Count; ++i)
        {
            var node = new Node(this, elements[i]);
            admitted.Add(node);
            if (node.IsChosen = Satisfies(node))
                satisfying.Add(node);
        }
        return admitted;
    }

    /// <summary>
    /// Finds what stands here for an element of the query below, unless that doesn't satisfy the condition
    /// </summary>
    internal Link<T>? Find(Link<T> link) =>
        NodeOf(link, 0) is { IsChosen: true } node ? node : null;

    /// <summary>
    /// Gives an element its new answer and tells of it
    /// </summary>
    /// <remarks>
    /// This is kept out of whoever calls it, since it takes much of the stack, which would be cleared at every change that leaves the answer as it was.
    /// </remarks>
    [MethodImpl(MethodImplOptions.NoInlining)]
    void Answer(Node node, bool isChosen)
    {
        if (!IsHeard)
        {
            nodes.Choose(node, isChosen);
            return;
        }
        TellChanging();
        nodes.Choose(node, isChosen);
        var link = new Few<Link<T>>(node);
        var rank = nodes.ChosenBefore(node);
        Tell(isChosen ? Change<T>.Spliced(rank, default, link) : Change<T>.Spliced(rank, link, default), true);
    }

    protected override void Reconsider(Node node)
    {
        var isChosen = Satisfies(node);
        if (isChosen != node.IsChosen)
            Answer(node, isChosen);
    }

    /// <summary>
    /// Reads every element again, and tells of neighbors which join or leave as one run
    /// </summary>
    protected override void ReconsiderAll()
    {
        var changed = Changed();
        for (int first = 0, next; first < changed.Count; first = next)
        {
            var isJoining = !changed[first].IsChosen;
            var rank = nodes.ChosenBefore(changed[first]);
            var run = default(Few<Link<T>>);
            for (next = first; next < changed.Count && changed[next].IsChosen != isJoining && nodes.ChosenBefore(changed[next]) == (isJoining ? rank : rank + run.Count); ++next)
                run.Add(changed[next]);
            if (first == 0 && next < changed.Count)
                BeginSteps();
            TellChanging();
            for (var i = first; i < next; ++i)
                nodes.Choose(changed[i], isJoining);
            Tell(isJoining ? Change<T>.Spliced(rank, default, run) : Change<T>.Spliced(rank, run, default), true);
            if (first > 0 && next == changed.Count)
                EndSteps();
        }
    }

    /// <summary>
    /// Reads every element again, and yields those which are to join or leave
    /// </summary>
    List<Node> Changed()
    {
        var count = nodes.Count;
        var all = ArrayPool<Node>.Shared.Rent(count);
        try
        {
            nodes.CopyTo(all.AsSpan(0, count));
            var changed = new List<Node>();
            foreach (var node in all.AsSpan(0, count))
                if (Satisfies(node) != node.IsChosen)
                    changed.Add(node);
            return changed;
        }
        finally
        {
            ArrayPool<Node>.Shared.Return(all, true);
        }
    }

    protected override bool TryReadAgain(Node node) =>
        TryReadAgain(condition.Evaluate, node);

    protected override void Refill(in Few<Link<T>> elements)
    {
        isExchanging = true;
        var joining = Admit(elements, out var gained);
        var isCountChanging = gained.Count != Count;
        if (isCountChanging)
            TellChanging();
        var leaving = nodes.RemoveRange(0, nodes.Count);
        nodes.InsertRange(0, joining);
        isExchanging = false;
        Tell(Change<T>.Reset(IsRead ? Satisfying(leaving) : default), isCountChanging);
        LetLeave(leaving);
    }

    internal override Link<T> LinkAt(int index) =>
        nodes.ChosenAt(index);

    protected override void Shift(in Change<T> change)
    {
        var rank = nodes.ChosenBefore(change.From);
        var moving = nodes.RemoveRange(change.From, change.Old.Count);
        nodes.InsertRange(change.To, moving);
        var moved = Satisfying(moving);
        if (moved.Count > 0 && nodes.ChosenBefore(change.To) is var newRank && newRank != rank)
            Tell(Change<T>.Moved(moved, rank, newRank), false);
    }

    protected override void Splice(in Change<T> change)
    {
        var (at, count) = (change.At, change.Old.Count);
        isExchanging = true;
        var joining = Admit(change.New, out var gained);
        var rank = nodes.ChosenBefore(at);
        var isCountChanging = nodes.ChosenBefore(at + count) - rank != gained.Count;
        if (isCountChanging)
            TellChanging();
        var leaving = nodes.RemoveRange(at, count);
        nodes.InsertRange(at, joining);
        isExchanging = false;
        var lost = Satisfying(leaving);
        if (lost.Count > 0 || gained.Count > 0)
            Tell(Change<T>.Spliced(rank, lost, gained), isCountChanging);
        LetLeave(leaving);
    }

    internal override void CopyTo(Span<Link<T>> links)
    {
        var i = 0;
        for (var node = nodes.Count > 0 ? nodes[0] : null; node is not null; node = nodes.Next(node))
            if (node.IsChosen)
                links[i++] = node;
    }

    protected override void UnhookNodes()
    {
        for (var node = nodes.Count > 0 ? nodes[0] : null; node is not null; node = nodes.Next(node))
            node.Leave(this);
    }

    void LetLeave(in Few<Node> leaving)
    {
        for (var i = 0; i < leaving.Count; ++i)
            leaving[i].Leave(this);
    }

    bool Satisfies(Node node) =>
        TryEvaluate(condition.Evaluate, node, out var isSatisfied) && isSatisfied;

    static Few<Link<T>> Satisfying(in Few<Node> nodes)
    {
        var satisfying = default(Few<Link<T>>);
        for (var i = 0; i < nodes.Count; ++i)
            if (nodes[i].IsChosen)
                satisfying.Add(nodes[i]);
        return satisfying;
    }
}
