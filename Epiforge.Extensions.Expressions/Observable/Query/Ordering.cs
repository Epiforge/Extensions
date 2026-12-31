namespace Epiforge.Extensions.Expressions.Observable.Query;

/// <summary>
/// The elements of another query in the order of their keys; those whose keys are equal stand as they do in that query
/// </summary>
/// <remarks>
/// A node without a key which can be compared stands aside, behind those which have a place, until it gets one.
/// Only equal keys have this look where the elements stand below. Where that is ahead of what was told, all are put in order once it no longer is.
/// </remarks>
sealed class Ordering<T, TKey>(Query<T> over, Reading<T, TKey> key, bool isDescending) :
    Derived<T, T>(over, key.Plan)
    where TKey : struct, IComparable<TKey>
{
    int aside;

    /// <summary>
    /// Those which stand aside since their keys clash with those of others, and have a place once these are gone
    /// </summary>
    List<KeyedNode>? clashing;

    bool isToSettle;
    readonly Places<T, KeyedNode> nodes = new();

    internal override int Count =>
        nodes.Count - aside;

    internal override T this[int index] =>
        (uint)index < (uint)Count ? nodes[index].Element : throw new ArgumentOutOfRangeException(nameof(index));

    internal override Link<T> LinkAt(int index) =>
        nodes[index];

    KeyedNode Admit(Link<T> link, int leaf)
    {
        var node = new KeyedNode(this, link, leaf);
        TryEvaluate(key.Evaluate, node, out node.Key);
        return node;
    }

    /// <summary>
    /// Yields which of two elements stands first below
    /// </summary>
    int AsBelow(KeyedNode x, KeyedNode y)
    {
        if (x.Leaf != y.Leaf)
            return x.Leaf.CompareTo(y.Leaf);
        if (IsBehind(x.Leaf))
        {
            if (!isToSettle)
                BeginSteps();
            isToSettle = true;
            Unsettle();
        }
        return x.Taken.ComparePlaceTo(y.Taken);
    }

    void Clash(KeyedNode node, Exception exception)
    {
        NoteFault(node, exception);
        (clashing ??= []).Add(node);
    }

    int Compare(TKey x, TKey y) =>
        isDescending ? y.CompareTo(x) : x.CompareTo(y);

    int Compare(KeyedNode x, KeyedNode y) =>
        Compare(x.Key, y.Key) is var byKey && byKey != 0 ? byKey : AsBelow(x, y);

    /// <summary>
    /// Yields those nodes which have a key which can be compared, in order
    /// </summary>
    /// <param name="nodes">The nodes</param>
    /// <param name="areAsBelow">Whether they are all there are, in the order the query below shows, so that where they stand in it needn't be asked for</param>
    KeyedNode[] InOrder(KeyedNode[] nodes, bool areAsBelow = false)
    {
        var placed = Array.FindAll(nodes, node => !node.IsFaulted);
        try
        {
            var keyed = new (TKey Key, KeyedNode Node, int Place)[placed.Length];
            for (var i = 0; i < keyed.Length; ++i)
                keyed[i] = (placed[i].Key, placed[i], i);
            Array.Sort(keyed, (x, y) => Compare(x.Key, y.Key) is var byKey && byKey != 0 ? byKey : areAsBelow ? x.Place.CompareTo(y.Place) : AsBelow(x.Node, y.Node));
            return Array.ConvertAll(keyed, one => one.Node);
        }
        catch
        {
            var ordered = new List<KeyedNode>();
            foreach (var node in placed)
                try
                {
                    var place = ordered.FindIndex(other => (areAsBelow ? Compare(other.Key, node.Key) : Compare(other, node)) > 0);
                    ordered.Insert(place < 0 ? ordered.Count : place, node);
                }
                catch (Exception ex)
                {
                    Clash(node, ex);
                }
            return [.. ordered];
        }
    }

    /// <summary>
    /// Finds the place a node belongs in, seen from where it stands now, or notes its fault if its key can't be compared
    /// </summary>
    int FindPlace(KeyedNode node)
    {
        if (node.IsFaulted)
            return nodes.Count;
        try
        {
            if (node.Block is null || node.IsAside)
                return nodes.FirstWhere(new IsPast(this, node, true));
            var isMovingUp = nodes.Previous(node) is { } previous && Compare(node, previous) < 0;
            return !isMovingUp && (nodes.Next(node) is not { IsAside: false } next || Compare(node, next) < 0)
                ? nodes.PlaceOf(node)
                : nodes.FirstWhere(new IsPast(this, node, isMovingUp));
        }
        catch (Exception ex)
        {
            Clash(node, ex);
            return nodes.Count;
        }
    }

    void Join(KeyedNode[] arrived)
    {
        var joining = InOrder(arrived);
        for (int first = 0, next; first < joining.Length; first = next)
        {
            next = first + 1;
            var node = joining[first];
            var place = FindPlace(node);
            if (node.IsFaulted)
                continue;
            var follower = place < Count ? nodes[place] : null;
            while (next < joining.Length && (follower is null || StandsBefore(joining[next], follower)))
                ++next;
            TellChanging();
            var run = new Few<KeyedNode>(joining[first..next]);
            nodes.InsertRange(place, run);
            Tell(Change<T>.Spliced(place, default, Links(run)), true);
        }
        PutAside(arrived);
    }

    void Leave(KeyedNode[] leaving)
    {
        foreach (var node in leaving)
            if (node.IsAside)
            {
                nodes.Remove(node);
                --aside;
            }
        var places = Array.ConvertAll(Array.FindAll(leaving, node => !node.IsAside), nodes.PlaceOf);
        Array.Sort(places);
        for (int last = places.Length - 1, before; last >= 0; last = before)
        {
            for (before = last - 1; before >= 0 && places[before] == places[before + 1] - 1; --before)
                ;
            TellChanging();
            var place = places[before + 1];
            Tell(Change<T>.Spliced(place, Links(nodes.RemoveRange(place, last - before)), default), true);
        }
        foreach (var node in leaving)
            node.Leave(this);
    }

    /// <summary>
    /// Moves a node to where its key belongs, aside if it has none, or back from there
    /// </summary>
    void Move(KeyedNode node, bool isAside, int to)
    {
        var from = nodes.PlaceOf(node);
        var wasAside = node.IsAside;
        if (isAside != wasAside)
            TellChanging();
        nodes.Remove(node);
        node.IsAside = isAside;
        nodes.Insert(to > from ? to - 1 : to, node);
        aside += (isAside ? 1 : 0) - (wasAside ? 1 : 0);
        var link = new Few<Link<T>>(node);
        Tell(isAside ? Change<T>.Spliced(from, link, default) : wasAside ? Change<T>.Spliced(to, default, link) : Change<T>.Moved(link, from, to > from ? to - 1 : to), isAside != wasAside);
    }

    /// <summary>
    /// Has a node stand where it belongs, which is aside if it has no key
    /// </summary>
    void Place(KeyedNode node)
    {
        var to = FindPlace(node);
        if (node.IsFaulted ? !node.IsAside : node.IsAside || nodes.PlaceOf(node) is var from && to != from && to != from + 1)
            Move(node, node.IsFaulted, to);
    }

    protected override void Reconsider(Node node)
    {
        var keyed = (KeyedNode)node;
        clashing?.Remove(keyed);
        TryEvaluate(key.Evaluate, keyed, out keyed.Key);
        var isInSteps = clashing is { Count: > 0 };
        if (isInSteps)
            BeginSteps();
        Place(keyed);
        Reconcile();
        if (isInSteps)
            EndSteps();
    }

    protected override bool TryReadAgain(Node node) =>
        TryReadAgain(key.Evaluate, node);

    /// <summary>
    /// Reads every key again
    /// </summary>
    protected override void ReconsiderAll()
    {
        clashing = null;
        var all = new KeyedNode[nodes.Count];
        nodes.CopyTo(all);
        foreach (var node in all)
            TryEvaluate(key.Evaluate, node, out node.Key);
        Settle();
    }

    /// <summary>
    /// Has those come back whose keys clash with no others any more
    /// </summary>
    void Reconcile()
    {
        if (clashing is not { Count: > 0 } those)
            return;
        foreach (var node in those.ToArray())
        {
            try
            {
                nodes.FirstWhere(new IsPast(this, node, true));
            }
            catch
            {
                continue;
            }
            those.Remove(node);
            Mend(node);
            Place(node);
        }
    }

    /// <summary>
    /// Puts all in order: first those who lost their keys step aside, then those out of order move, then those who have one again come back
    /// </summary>
    void Settle()
    {
        var all = new KeyedNode[nodes.Count];
        nodes.CopyTo(all);
        var wasToSettle = isToSettle;
        isToSettle = false;
        BeginSteps();
        var ordered = InOrder(Array.FindAll(all, node => !node.IsAside));
        foreach (var node in all)
            if (!node.IsAside && node.IsFaulted)
                Move(node, true, nodes.Count);
        var strays = Strays(ordered);
        for (int first = 0, next; first < strays.Count; first = next)
        {
            var from = nodes.PlaceOf(ordered[strays[first]]);
            for (next = first + 1; next < strays.Count && strays[next] - strays[first] == next - first && nodes.PlaceOf(ordered[strays[next]]) == from + next - first; ++next)
                ;
            var run = nodes.RemoveRange(from, next - first);
            var to = strays[first] == 0 ? 0 : nodes.PlaceOf(ordered[strays[first] - 1]) + 1;
            nodes.InsertRange(to, run);
            if (to != from)
                Tell(Change<T>.Moved(Links(run), from, to), false);
        }
        foreach (var node in all)
            if (node.IsAside && !node.IsFaulted)
                Place(node);
        EndSteps();
        if (wasToSettle)
            EndSteps();
    }

    /// <summary>
    /// Has those which moved below move among their equals, first those which moved farthest so that none passes one which has yet to
    /// </summary>
    protected override void Shift(in Change<T> change)
    {
        if (change.Old.Count > 1)
            BeginSteps();
        for (var i = 0; i < change.Old.Count; ++i)
            if (NodeOf(change.Old[change.To > change.From ? change.Old.Count - 1 - i : i], change.Leaf) is KeyedNode { IsAside: false } node)
                Place(node);
        if (change.Old.Count > 1)
            EndSteps();
        if (isToSettle)
            Unsettle();
    }

    protected override void TellOutcome()
    {
        if (isToSettle && !Enumerable.Range(0, Over.Leaves).Any(IsBehind))
            Settle();
        base.TellOutcome();
    }

    /// <summary>
    /// Puts those behind all others which have no key which can be compared
    /// </summary>
    void PutAside(KeyedNode[] arrived)
    {
        foreach (var node in arrived)
            if (node.IsFaulted)
            {
                node.IsAside = true;
                nodes.Insert(nodes.Count, node);
                ++aside;
            }
    }

    protected override void Refill(in Few<Link<T>> elements)
    {
        clashing = null;
        var wasToSettle = isToSettle;
        isToSettle = false;
        var counts = new List<int>();
        Over.AddCounts(counts);
        var joining = new KeyedNode[elements.Count];
        for (int leaf = 0, i = 0; leaf < counts.Count; ++leaf)
            for (var end = i + counts[leaf]; i < end; ++i)
                joining[i] = Admit(elements[i], leaf);
        var ordered = InOrder(joining, true);
        var isCountChanging = ordered.Length != Count;
        if (isCountChanging)
            TellChanging();
        var old = IsRead ? new Few<Link<T>>(Links()) : default;
        var leaving = nodes.RemoveRange(0, nodes.Count);
        nodes.InsertRange(0, new(ordered));
        aside = 0;
        PutAside(joining);
        Tell(Change<T>.Reset(old), isCountChanging);
        for (var i = 0; i < leaving.Count; ++i)
            leaving[i].Leave(this);
        if (wasToSettle)
            EndSteps();
    }

    protected override void Splice(in Change<T> change)
    {
        var joining = new KeyedNode[change.New.Count];
        for (var i = 0; i < joining.Length; ++i)
            joining[i] = Admit(change.New[i], change.Leaf);
        var leaving = new KeyedNode[change.Old.Count];
        for (var i = 0; i < leaving.Length; ++i)
        {
            leaving[i] = (KeyedNode)Leaving(change.Old[i], change.Leaf);
            clashing?.Remove(leaving[i]);
        }
        if (joining.Length == 1 && leaving.Length == 1 && TryStay(leaving[0], joining[0]))
            return;
        var isInSteps = leaving.Length + joining.Length > 1 || clashing is { Count: > 0 };
        if (isInSteps)
            BeginSteps();
        Leave(leaving);
        Join(joining);
        Reconcile();
        if (isInSteps)
            EndSteps();
        if (isToSettle)
            Unsettle();
    }

    bool StandsBefore(KeyedNode node, KeyedNode other)
    {
        try
        {
            return Compare(node, other) < 0;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// Puts an element which was put in its own place below, by the key it had, in its own place here too, of which only queries over this one are told
    /// </summary>
    bool TryStay(KeyedNode node, KeyedNode next)
    {
        if (node.IsAside || node.IsFaulted || next.IsFaulted || clashing is { Count: > 0 } || !Alike.Are(node.Element, next.Element))
            return false;
        try
        {
            if (Compare(node.Key, next.Key) != 0)
                return false;
        }
        catch
        {
            return false;
        }
        var place = nodes.PlaceOf(node);
        nodes.Replace(node, next);
        var change = Change<T>.Spliced(place, new(node), new(next));
        Tell(change, false, Settle(change) with { Handles = default });
        node.Leave(this);
        return true;
    }

    /// <summary>
    /// Finds the fewest nodes which have to move for the others to stand in order already, by where they are to stand
    /// </summary>
    /// <remarks>
    /// Those which stay are the longest increasing subsequence of the places the nodes have now.
    /// </remarks>
    List<int> Strays(KeyedNode[] ordered)
    {
        var places = Array.ConvertAll(ordered, nodes.PlaceOf);
        var ends = new List<int>();
        var previous = new int[places.Length];
        for (var i = 0; i < places.Length; ++i)
        {
            int low = 0, high = ends.Count;
            while (low < high)
            {
                var middle = low + high >>> 1;
                if (places[ends[middle]] < places[i])
                    low = middle + 1;
                else
                    high = middle;
            }
            previous[i] = low > 0 ? ends[low - 1] : -1;
            if (low == ends.Count)
                ends.Add(i);
            else
                ends[low] = i;
        }
        var strays = new List<int>();
        var staying = ends.Count > 0 ? ends[^1] : -1;
        for (var i = places.Length - 1; i >= 0; --i)
            if (i == staying)
                staying = previous[i];
            else
                strays.Add(i);
        strays.Reverse();
        return strays;
    }

    internal override void CopyTo(Span<Link<T>> links)
    {
        var node = Count > 0 ? nodes[0] : null;
        for (var i = 0; i < Count; ++i, node = nodes.Next(node!))
            links[i] = node!;
    }

    protected override void UnhookNodes()
    {
        for (var node = nodes.Count > 0 ? nodes[0] : null; node is not null; node = nodes.Next(node))
            node.Leave(this);
    }

    static Few<Link<T>> Links(in Few<KeyedNode> nodes)
    {
        var links = default(Few<Link<T>>);
        for (var i = 0; i < nodes.Count; ++i)
            links.Add(nodes[i]);
        return links;
    }

    /// <summary>
    /// Tells who stands behind a node, which itself counts as past its new place if it is moving up
    /// </summary>
    readonly struct IsPast(Ordering<T, TKey> ordering, KeyedNode node, bool isMovingUp) :
        Places<T, KeyedNode>.ITest
    {
        public bool Holds(KeyedNode other) =>
            other.IsAside || (other == node ? isMovingUp : ordering.Compare(other, node) > 0);
    }

    internal sealed class KeyedNode(Ordering<T, TKey> owner, Link<T> taken, int leaf) :
        Node(owner, taken)
    {
        internal bool IsAside;
        internal TKey Key;
        internal readonly int Leaf = leaf;
        internal readonly Link<T> Taken = taken;

        internal override bool IsFrom(Link<T> link, int leaf) =>
            Taken == link && Leaf == leaf;
    }
}
