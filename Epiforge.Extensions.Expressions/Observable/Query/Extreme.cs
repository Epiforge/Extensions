namespace Epiforge.Extensions.Expressions.Observable.Query;

/// <summary>
/// The greatest or least of what a lambda yields for the elements of another query, passing over nulls as LINQ does, or the element it is of
/// </summary>
/// <remarks>
/// Candidates are kept as a heap: none stands before the one at half its index. So the first is the one, and any change costs no more comparisons than the heap is deep.
/// </remarks>
sealed class Extreme<T, TKey, TResult>(Query<T> over, Reading<T, TKey> key, IComparer<TKey> comparer, bool isGreatest, Func<T, TKey, TResult> yield) :
    Scalar<T, TResult>(over, key.Plan)
{
    readonly List<Candidate> heap = [];

    /// <summary>
    /// Whether the candidates are in no order: all are new, or some could not be compared
    /// </summary>
    bool isToOrder;

    protected override Exception? Evaluate(out TResult value)
    {
        value = default!;
        if (heap.Count == 0)
            return default(TResult) is null ? null : Refusals.None;
        if (isToOrder)
        {
            for (var index = heap.Count / 2; index-- > 0;)
                Sink(heap[index]);
            isToOrder = false;
        }
        var first = heap[0];
        value = yield(first.Key is null ? Over[0] : first.Root.Element, first.Key);
        return null;
    }

    Candidate Join(Link<T> link)
    {
        var candidate = new Candidate(this, link) { Index = heap.Count };
        heap.Add(candidate);
        TryEvaluate(key.Evaluate, candidate, out candidate.Key);
        return candidate;
    }

    protected override void Reconsider(Node node)
    {
        var candidate = (Candidate)node;
        TryEvaluate(key.Evaluate, candidate, out candidate.Key);
        Place(candidate);
        Unsettle();
    }

    protected override bool TryReadAgain(Node node) =>
        TryReadAgain(key.Evaluate, node);

    protected override void ReconsiderAll()
    {
        foreach (var candidate in heap)
            TryEvaluate(key.Evaluate, candidate, out candidate.Key);
        isToOrder = true;
        Unsettle();
    }

    protected override void Refill(in Few<Link<T>> elements)
    {
        UnhookNodes();
        heap.Clear();
        for (var i = 0; i < elements.Count; ++i)
            Join(elements[i]);
        isToOrder = true;
        Unsettle();
    }

    /// <summary>
    /// Looks again who is the first, which counts while all keys are null
    /// </summary>
    protected override void Shift(in Change<T> change)
    {
        if (heap[0].Key is null)
            Unsettle();
    }

    protected override void Splice(in Change<T> change)
    {
        for (var i = 0; i < change.Old.Count; ++i)
        {
            var leaving = (Candidate)Leaving(change.Old[i], change.Leaf);
            var last = heap[^1];
            heap[last.Index = leaving.Index] = last;
            heap.RemoveAt(heap.Count - 1);
            leaving.Leave(this);
            if (last != leaving)
                Place(last);
        }
        for (var i = 0; i < change.New.Count; ++i)
            Place(Join(change.New[i]));
        Unsettle();
    }

    /// <summary>
    /// Has a candidate rise or sink to where it belongs
    /// </summary>
    void Place(Candidate candidate)
    {
        if (isToOrder)
            return;
        try
        {
            while (candidate.Index > 0 && heap[(candidate.Index - 1) / 2] is var above && StandsBefore(candidate, above))
                Swap(candidate, above);
            Sink(candidate);
        }
        catch
        {
            isToOrder = true;
        }
    }

    void Sink(Candidate candidate)
    {
        while (candidate.Index * 2 + 1 is var next && next < heap.Count)
        {
            if (next + 1 < heap.Count && StandsBefore(heap[next + 1], heap[next]))
                ++next;
            if (!StandsBefore(heap[next], candidate))
                return;
            Swap(heap[next], candidate);
        }
    }

    bool StandsBefore(Candidate one, Candidate other) =>
        one.Key is not null && (other.Key is null || (isGreatest ? comparer.Compare(one.Key, other.Key) > 0 : comparer.Compare(one.Key, other.Key) < 0));

    void Swap(Candidate one, Candidate other)
    {
        (one.Index, other.Index) = (other.Index, one.Index);
        (heap[one.Index], heap[other.Index]) = (one, other);
    }

    protected override void UnhookNodes()
    {
        foreach (var candidate in heap)
            candidate.Leave(this);
    }

    sealed class Candidate(Extreme<T, TKey, TResult> owner, Link<T> taken) :
        Node(owner, taken)
    {
        internal TKey Key = default!;
    }
}
