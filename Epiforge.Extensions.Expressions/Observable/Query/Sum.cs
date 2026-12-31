namespace Epiforge.Extensions.Expressions.Observable.Query;

/// <summary>
/// The sum or the average of what a lambda yields for the elements of another query, passing over nulls as LINQ does
/// </summary>
/// <remarks>
/// Where the elements are summed themselves nothing is kept of them, since what they add can't change.
/// </remarks>
sealed class Sum<T, TResult>(Query<T> over, Reading<T, TResult> term, bool isOfElements, bool isAverage = false) :
    Scalar<T, TResult>(over, term.Plan)
{
    int count;
    bool isToRecount;
    readonly List<Term> terms = [];
    readonly Total<TResult> total = Total<TResult>.New();

    /// <summary>
    /// How many of the values aren't null, where they can be
    /// </summary>
    int values;

    /// <summary>
    /// Begins at nothing again, whatever floating point left of what is gone
    /// </summary>
    void Clear()
    {
        count = 0;
        isToRecount = false;
        total.Clear();
        values = 0;
    }

    protected override Exception? Evaluate(out TResult value)
    {
        if (isToRecount)
        {
            total.Clear();
            foreach (var term in isOfElements ? Over.Links().Select(ValueOf) : terms.Select(term => term.Value))
                total.Add(term);
            isToRecount = false;
        }
        value = default!;
        var isNullable = default(TResult) is null;
        if (isAverage && count == 0 && !isNullable)
            return Refusals.None;
        var averaged = isNullable ? values : count;
        if (!isAverage)
            value = total.Value;
        else if (averaged > 0)
            value = total.Over(averaged);
        return null;
    }

    /// <summary>
    /// Has a value count in place of another
    /// </summary>
    void Exchange(TResult old, TResult @new)
    {
        Unsettle();
        values += (@new is null ? 0 : 1) - (old is null ? 0 : 1);
        if (isToRecount |= total.IsLost)
            return;
        try
        {
            total.Subtract(old);
            total.Add(@new);
        }
        catch
        {
            isToRecount = true;
        }
    }

    protected override void Reconsider(Node node)
    {
        var term = (Term)node;
        var old = term.Value;
        Read(term);
        Exchange(old, term.Value);
    }

    protected override bool TryReadAgain(Node node) =>
        TryReadAgain(term.Evaluate, node);

    protected override void ReconsiderAll()
    {
        foreach (var term in terms)
            Reconsider(term);
    }

    void Read(Term node) =>
        TryEvaluate(term.Evaluate, node, out node.Value);

    protected override void Refill(in Few<Link<T>> elements)
    {
        foreach (var term in terms)
            term.Leave(this);
        terms.Clear();
        Clear();
        Splice(Change<T>.Spliced(0, default, elements));
    }

    protected override void Splice(in Change<T> change)
    {
        for (var i = 0; i < change.New.Count; ++i)
            Exchange(default!, isOfElements ? ValueOf(change.New[i]) : Join(change.New[i]).Value);
        for (var i = 0; i < change.Old.Count; ++i)
            Exchange(isOfElements ? ValueOf(change.Old[i]) : LetLeave((Term)Leaving(change.Old[i], change.Leaf)).Value, default!);
        count += change.New.Count - change.Old.Count;
        if (count == 0)
            Clear();
    }

    Term Join(Link<T> link)
    {
        var term = new Term(this, link) { Index = terms.Count };
        terms.Add(term);
        Read(term);
        return term;
    }

    /// <summary>
    /// Has the last term take the place of one which leaves
    /// </summary>
    Term LetLeave(Term term)
    {
        var last = terms[^1];
        terms[last.Index = term.Index] = last;
        terms.RemoveAt(terms.Count - 1);
        term.Leave(this);
        return term;
    }

    protected override void UnhookNodes()
    {
        foreach (var term in terms)
            term.Leave(this);
    }

    TResult ValueOf(Link<T> link) =>
        term.Evaluate(link.Root.Element, null, null);

    sealed class Term(Sum<T, TResult> owner, Link<T> taken) :
        Node(owner, taken)
    {
        internal TResult Value = default!;
    }
}
