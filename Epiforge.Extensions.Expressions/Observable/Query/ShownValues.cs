namespace Epiforge.Extensions.Expressions.Observable.Query;

/// <summary>
/// Holds what the library made of the values a query which applies its changes later shows, or has heard that it is to show, so that none is disposed of behind the query; what the library is not to dispose of, as an object of the consumer's own, is neither held nor let go of
/// </summary>
/// <remarks>
/// A value is held as the query hears of it, while its source still holds it, and let go of once the change which takes it away has been applied. Where applying one fails, the query goes on with another of these, holding what it shows then, and everything held here is let go of at once, which leaves nothing to tell of how far the change came. A type of value which can hold nothing that could be disposed of costs nothing but the question
/// </remarks>
sealed class ShownValues<T>(MadeValues made, IHousekeepingReporter reporter)
{
    /// <summary>
    /// Whether a value of the type can be, or hold, what the library is to dispose of
    /// </summary>
    static readonly bool canHold = OwedInterrupts.Once(static () => DirectRemake.KeepsApart<T>());

#if IS_NET_9_0_OR_GREATER
    readonly Lock access = new();
#else
    readonly object access = new();
#endif
    /// <summary>
    /// How many values are held here, written under the lock and read without it
    /// </summary>
    int distinct;
    /// <summary>
    /// How many times each value is held here, which is nothing once everything has been let go of for good
    /// </summary>
    Dictionary<object, int>? held = canHold && made.Disposes ? new(ReferenceEqualityComparer.Instance) : null;

    /// <summary>
    /// Gets whether anything is held here, without which nothing a change takes away need be read
    /// </summary>
    internal bool HoldsAny =>
        Volatile.Read(ref distinct) != 0;

    static List<object>? Gather(IEnumerable values, bool holds)
    {
        List<object>? holding = null;
        switch (values)
        {
            case IReadOnlyList<T> list:
                for (int i = 0, ii = list.Count; i < ii; ++i)
                    HeldValues.GatherIn(list[i], holds, ref holding);
                break;
            case IList list:
                for (int i = 0, ii = list.Count; i < ii; ++i)
                    HeldValues.GatherIn((T)list[i]!, holds, ref holding);
                break;
            case IEnumerable<T> sequence:
                foreach (var value in sequence)
                    HeldValues.GatherIn(value, holds, ref holding);
                break;
        }
        return holding;
    }

    /// <summary>
    /// Holds what the library made of values the query shows or is to show
    /// </summary>
    internal void Show(IEnumerable? values)
    {
        if (values is null || Volatile.Read(ref held) is null)
            return;
        if (Gather(values, true) is not { } holding)
            return;
        using (OwedInterrupts.EnterLeaf(access))
            if (held is { } counted)
            {
                foreach (var value in holding)
                    counted[value] = counted.TryGetValue(value, out var count) ? count + 1 : 1;
                Volatile.Write(ref distinct, counted.Count);
                return;
            }
        LetGoOf(holding);
    }

    /// <summary>
    /// Lets go of what was held of values the query no longer shows, or is never to show
    /// </summary>
    internal void ShowNoLonger(IEnumerable? values)
    {
        if (values is null || !HoldsAny || Gather(values, false) is not { } holding)
            return;
        using (OwedInterrupts.EnterLeaf(access))
        {
            holding.RemoveAll(value =>
            {
                if (held is null || !held.TryGetValue(value, out var count))
                    return true;
                if (count == 1)
                    held.Remove(value);
                else
                    held[value] = count - 1;
                return false;
            });
            Volatile.Write(ref distinct, held?.Count ?? 0);
        }
        LetGoOf(holding);
    }

    /// <summary>
    /// Lets go of everything held, for good
    /// </summary>
    internal void End()
    {
        Dictionary<object, int>? ending;
        using (OwedInterrupts.EnterLeaf(access))
        {
            ending = held;
            Volatile.Write(ref held, null);
            Volatile.Write(ref distinct, 0);
        }
        if (ending is null)
            return;
        var holding = new List<object>();
        foreach (var (value, count) in ending)
            for (var i = 0; i < count; ++i)
                holding.Add(value);
        LetGoOf(holding);
    }

    void LetGoOf(List<object> values)
    {
        foreach (var value in values)
            made.LetGoOf(value, reporter);
    }
}
