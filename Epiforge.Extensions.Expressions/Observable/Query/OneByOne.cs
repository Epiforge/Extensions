namespace Epiforge.Extensions.Expressions.Observable.Query;

/// <summary>
/// The elements of another query, telling of each which comes, goes or moves by itself
/// </summary>
sealed class OneByOne<T>(Query<T> over) :
    Placement<T>(over)
{
    protected override void Refill(in Few<Link<T>> elements)
    {
        var joining = default(Few<Node>);
        for (var i = 0; i < elements.Count; ++i)
            joining.Add(new(this, elements[i]));
        ExchangeAll(joining);
    }

    protected override void Shift(in Change<T> change)
    {
        var (from, to, count) = (change.From, change.To, change.Old.Count);
        if (count > 1)
            BeginSteps();
        for (var i = 0; i < count; ++i)
            if (to > from)
                Move(from, to + count - 1, 1);
            else
                Move(from + i, to + i, 1);
        if (count > 1)
            EndSteps();
    }

    protected override void Splice(in Change<T> change)
    {
        var (at, old, @new) = (change.At, change.Old.Count, change.New.Count);
        var isInSteps = Math.Max(old, @new) > 1;
        if (isInSteps)
            BeginSteps();
        while (old > @new)
            Exchange(at + --old, 1, default);
        for (var i = 0; i < @new; ++i)
            Exchange(at + i, i < old ? 1 : 0, new(new Node(this, change.New[i])));
        if (isInSteps)
            EndSteps();
    }
}
