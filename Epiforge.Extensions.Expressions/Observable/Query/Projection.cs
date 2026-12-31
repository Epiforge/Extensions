namespace Epiforge.Extensions.Expressions.Observable.Query;

/// <summary>
/// What a lambda yields for each element of another query, in that query's order
/// </summary>
/// <remarks>
/// Each outcome is an element of its own, on which queries over this one hang their nodes. Where nothing can change what the lambda yields, outcomes are all that is kept.
/// A query by key above may have it say which outcomes are but the default beside a fault.
/// </remarks>
sealed class Projection<T, TResult>(Query<T> over, Reading<T, TResult> selector, bool isToMiss = false) :
    Derived<T, TResult>(over, selector.Plan)
{
    readonly Places<TResult, Outcome> outcomes = new();

    internal override int Count =>
        outcomes.Count;

    internal override TResult this[int index] =>
        (uint)index < (uint)Count ? outcomes[index].Element : throw new ArgumentOutOfRangeException(nameof(index));

    internal override void CopyTo(Span<Link<TResult>> links) =>
        outcomes.CopyTo(links);

    internal override void CopyTo(Span<TResult> elements)
    {
        var i = 0;
        for (var outcome = Count > 0 ? outcomes[0] : null; outcome is not null; outcome = outcomes.Next(outcome))
            elements[i++] = outcome.Element;
    }

    void LetLeave(in Few<Outcome> leaving)
    {
        for (var i = 0; i < leaving.Count; ++i)
            leaving[i].Origin?.Leave(this);
    }

    static Few<Link<TResult>> Links(in Few<Outcome> outcomes)
    {
        var links = default(Few<Link<TResult>>);
        for (var i = 0; i < outcomes.Count; ++i)
            links.Add(outcomes[i]);
        return links;
    }

    internal override Link<TResult> LinkAt(int index) =>
        outcomes[index];

    Outcome Project(Link<T> link)
    {
        if (selector.Plan.IsFixed)
            try
            {
                return new(selector.Evaluate(link.Root.Element, null, null), null);
            }
            catch (Exception ex)
            {
                var faulted = new Origin(this, link);
                NoteFault(faulted, ex);
                return faulted.Outcome = isToMiss ? new Missing(faulted) : new Outcome(default!, faulted);
            }
        var origin = new Origin(this, link);
        var isMissing = !TryEvaluate(selector.Evaluate, origin, out var value) && isToMiss;
        return origin.Outcome = isMissing ? new Missing(origin) : new Outcome(value, origin);
    }

    Few<Outcome> Project(in Few<Link<T>> elements)
    {
        var projected = default(Few<Outcome>);
        for (var i = 0; i < elements.Count; ++i)
            projected.Add(Project(elements[i]));
        return projected;
    }

    protected override void Reconsider(Node node)
    {
        var old = ((Origin)node).Outcome;
        if (Renewed(old) is not { } @new)
            return;
        outcomes.Replace(old, @new);
        Tell(Change<TResult>.Spliced(outcomes.PlaceOf(@new), new(old), new(@new)), false);
    }

    protected override bool TryReadAgain(Node node) =>
        TryReadAgain(selector.Evaluate, node);

    /// <summary>
    /// Reads every element again, and tells of neighbors whose outcomes changed as one run
    /// </summary>
    protected override void ReconsiderAll()
    {
        var all = new Outcome[Count];
        outcomes.CopyTo(all);
        var renewed = Array.ConvertAll(all, Renewed);
        var isInSteps = Array.FindAll(renewed, outcome => outcome is not null).Length > 1;
        if (isInSteps)
            BeginSteps();
        for (var next = 0; next < all.Length; ++next)
        {
            var first = next;
            var (old, @new) = (default(Few<Link<TResult>>), default(Few<Link<TResult>>));
            for (; next < all.Length && renewed[next] is { } outcome; ++next)
            {
                outcomes.Replace(all[next], outcome);
                old.Add(all[next]);
                @new.Add(outcome);
            }
            if (old.Count > 0)
                Tell(Change<TResult>.Spliced(first, old, @new), false);
        }
        if (isInSteps)
            EndSteps();
    }

    protected override void Refill(in Few<Link<T>> elements)
    {
        var joining = Project(elements);
        var isCountChanging = joining.Count != Count;
        if (isCountChanging)
            TellChanging();
        var leaving = outcomes.RemoveRange(0, Count);
        outcomes.InsertRange(0, joining);
        Tell(Change<TResult>.Reset(IsRead ? Links(leaving) : default), isCountChanging);
        LetLeave(leaving);
    }

    /// <summary>
    /// Reads the element of an outcome again, and yields what takes its place, if anything must
    /// </summary>
    Outcome? Renewed(Outcome old)
    {
        if (old.Origin is not { } origin)
            return null;
        var isMissing = !TryEvaluate(selector.Evaluate, origin, out var value) && isToMiss;
        try
        {
            if (isMissing == old.IsMissing && Alike.Stays(old.Element, value, MayEnd))
                return null;
        }
        catch (Exception ex)
        {
            NoteFault(origin, ex);
            (value, isMissing) = (default!, isToMiss);
        }
        return origin.Outcome = isMissing ? new Missing(origin) : new Outcome(value, origin);
    }

    protected override void Shift(in Change<T> change)
    {
        var moving = outcomes.RemoveRange(change.From, change.Old.Count);
        outcomes.InsertRange(change.To, moving);
        Tell(Change<TResult>.Moved(Links(moving), change.From, change.To), false);
    }

    protected override void Splice(in Change<T> change)
    {
        var joining = Project(change.New);
        var isCountChanging = change.Old.Count != joining.Count;
        if (isCountChanging)
            TellChanging();
        var leaving = outcomes.RemoveRange(change.At, change.Old.Count);
        outcomes.InsertRange(change.At, joining);
        Tell(Change<TResult>.Spliced(change.At, Links(leaving), Links(joining)), isCountChanging);
        LetLeave(leaving);
    }

    protected override void UnhookNodes()
    {
        for (var outcome = Count > 0 ? outcomes[0] : null; outcome is not null; outcome = outcomes.Next(outcome))
            outcome.Origin?.Leave(this);
    }

    /// <summary>
    /// The element below which an outcome is of
    /// </summary>
    sealed class Origin(Projection<T, TResult> owner, Link<T> taken) :
        Node(owner, taken)
    {
        internal Outcome Outcome = null!;
    }

    /// <summary>
    /// What the lambda yielded for an element, of which this knows the origin if that may change or threw
    /// </summary>
    class Outcome(TResult value, Origin? origin) :
        Subject<TResult>(value)
    {
        internal readonly Origin? Origin = origin;
    }

    /// <summary>
    /// What stands for an element whose lambda threw, which takes a type of its own so that no other element has to say that it doesn't
    /// </summary>
    sealed class Missing(Origin origin) :
        Outcome(default!, origin)
    {
        internal override bool IsMissing =>
            true;
    }
}
