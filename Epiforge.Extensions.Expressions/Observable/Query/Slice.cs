namespace Epiforge.Extensions.Expressions.Observable.Query;

/// <summary>
/// Those elements of another query which stand within a range, of which either end may be counted from the end
/// </summary>
sealed class Slice<T>(Query<T> over, Range range) :
    Placement<T>(over)
{
    /// <summary>
    /// How many elements there are below
    /// </summary>
    int below;

    int start;

    /// <summary>
    /// Has the range show what it should after a change, given where those stand now which kept their order
    /// </summary>
    /// <remarks>
    /// What stays shown lies in a few runs, and what changes lies between them. Where that makes the slice shorter it is told first, so that it never shows more than it may.
    /// </remarks>
    void Follow(int belowNow, ReadOnlySpan<Stay> stays)
    {
        var (startNow, endNow) = Within(belowNow);
        var end = start + Count;
        var gaps = default(Few<Gap>);
        int old = start, @new = startNow;
        foreach (var stay in stays)
        {
            var by = stay.To - stay.From;
            var first = Math.Max(stay.From, Math.Max(start, startNow - by));
            var last = Math.Min(stay.From + stay.Count, Math.Min(end, endNow - by));
            if (first >= last)
                continue;
            gaps.Add(new(old - start, first - old, Joining(@new, first + by)));
            (old, @new) = (last, last + by);
        }
        gaps.Add(new(old - start, end - old, Joining(@new, endNow)));
        (below, start) = (belowNow, startNow);
        var steps = 0;
        for (var i = 0; i < gaps.Count; ++i)
            if (gaps[i].Count + gaps[i].Joining.Count > 0)
                ++steps;
        if (steps > 1)
            BeginSteps();
        foreach (var isGrowing in (ReadOnlySpan<bool>)[false, true])
        {
            var moved = 0;
            for (var i = 0; i < gaps.Count; ++i)
            {
                var gap = gaps[i];
                if (gap.IsGrowing == isGrowing)
                    Exchange(gap.At + moved, gap.Count, gap.Joining);
                if (isGrowing || !gap.IsGrowing)
                    moved += gap.Joining.Count - gap.Count;
            }
        }
        if (steps > 1)
            EndSteps();
    }

    Few<Node> Joining(int from, int to)
    {
        var joining = default(Few<Node>);
        for (var place = from; place < to; ++place)
            joining.Add(new(this, Over.LinkAt(place)));
        return joining;
    }

    protected override void Refill(in Few<Link<T>> elements)
    {
        below = elements.Count;
        (start, var end) = Within(below);
        var joining = default(Few<Node>);
        for (var i = start; i < end; ++i)
            joining.Add(new(this, elements[i]));
        ExchangeAll(joining);
    }

    protected override void Shift(in Change<T> change)
    {
        var (from, to, count) = (change.From, change.To, change.Old.Count);
        var end = start + Count;
        if (Math.Min(from, to) >= start && Math.Max(from, to) + count <= end)
            Move(from - start, to - start, count);
        else if (to > from)
            Follow(below, [new(0, 0, from), new(from + count, from, to - from), new(to + count, to + count, below - to - count)]);
        else
            Follow(below, [new(0, 0, to), new(to, to + count, from - to), new(from + count, from + count, below - from - count)]);
    }

    protected override void Splice(in Change<T> change)
    {
        var (at, old, @new) = (change.At, change.Old.Count, change.New.Count);
        Follow(below - old + @new, [new(0, 0, at), new(at + old, at + @new, below - at - old)]);
    }

    (int Start, int End) Within(int count) =>
        (Math.Clamp(range.Start.GetOffset(count), 0, count), Math.Clamp(range.End.GetOffset(count), 0, count));

    /// <summary>
    /// What leaves and what joins between two runs which stay
    /// </summary>
    readonly record struct Gap(int At, int Count, Few<Node> Joining)
    {
        internal bool IsGrowing =>
            Joining.Count > Count;
    }

    /// <summary>
    /// A run below which kept its order, by where it stood and where it stands
    /// </summary>
    readonly record struct Stay(int From, int To, int Count);
}
