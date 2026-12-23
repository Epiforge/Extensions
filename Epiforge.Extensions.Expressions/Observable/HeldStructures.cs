namespace Epiforge.Extensions.Expressions.Observable;

/// <summary>
/// The boxes of the structures <see cref="HeldValues"/> counts, by what each holds, since a structure a query shows is a copy, by which nothing else could find the box the library is to dispose of
/// </summary>
/// <remarks>
/// Each box is kept weakly, so that one never let go of is not kept for being listed. A structure changed through its box since it was listed is no longer found by what it holds
/// </remarks>
static class HeldStructures
{
#if IS_NET_9_0_OR_GREATER
    static readonly Lock access = new();
#else
    static readonly object access = new();
#endif
    static readonly Dictionary<int, List<WeakReference<object>>> boxes = [];
    static int listed;
    static int mostListed = 64;

    /// <summary>
    /// Lists a box, forgetting those which are gone each time as many are listed as twice those last found still there
    /// </summary>
    internal static void Add(object box)
    {
        var hashCode = MadeInstance.HashCodeOf(box);
        using (OwedInterrupts.EnterLeaf(access))
            OwedInterrupts.Leaf((box, hashCode), static adding =>
            {
                if (listed >= mostListed)
                    ForgetGone();
                if (!boxes.TryGetValue(adding.hashCode, out var alike))
                    boxes.Add(adding.hashCode, alike = []);
                alike.Add(new(adding.box));
                ++listed;
            });
    }

    static void ForgetGone()
    {
        listed = 0;
        foreach (var hashCode in boxes.Keys.ToArray())
        {
            var alike = boxes[hashCode];
            alike.RemoveAll(static each => !each.TryGetTarget(out _));
            if (alike.Count == 0)
                boxes.Remove(hashCode);
            listed += alike.Count;
        }
        mostListed = Math.Max(64, listed * 2);
    }

    /// <summary>
    /// Yields every box listed which the structure specified is a copy of, or nothing where there is none, more than one where nothing tells them apart
    /// </summary>
    internal static List<object>? CopiedBy(object structure)
    {
        var found = Alike(structure);
        if (found is null || !StructureFields.AnyMayBeUnseen)
            return found;
        for (var i = found.Count - 1; i >= 0; --i)
            if (!MadeInstance.IsSame(found[i], structure))
                found.RemoveAt(i);
        return found.Count == 0 ? null : found;
    }

    /// <summary>
    /// Yields every box listed which the structure specified is a copy of, or which could be one where the equality of the structure has to be asked, which is to be done holding no lock
    /// </summary>
    static List<object>? Alike(object structure)
    {
        var hashCode = MadeInstance.HashCodeOf(structure);
        using (OwedInterrupts.EnterLeaf(access))
            return OwedInterrupts.LeafOf((structure, hashCode), static finding =>
            {
                List<object>? found = null;
                if (boxes.TryGetValue(finding.hashCode, out var alike))
                    foreach (var each in alike)
                        if (each.TryGetTarget(out var box) && (StructureFields.AnyMayBeUnseen || MadeInstance.IsSame(box, finding.structure)))
                            (found ??= []).Add(box);
                return found;
            });
    }

    internal static void Remove(object box)
    {
        var hashCode = MadeInstance.HashCodeOf(box);
        using (OwedInterrupts.EnterLeaf(access))
            OwedInterrupts.Leaf((box, hashCode), static removing =>
            {
                if (!boxes.TryGetValue(removing.hashCode, out var alike))
                    return;
                for (var i = 0; i < alike.Count; ++i)
                    if (alike[i].TryGetTarget(out var box) && ReferenceEquals(box, removing.box))
                    {
                        alike.RemoveAt(i);
                        --listed;
                        break;
                    }
                if (alike.Count == 0)
                    boxes.Remove(removing.hashCode);
            });
    }
}
