namespace Epiforge.Extensions.Collections.Generic;

/// <summary>
/// Represents a sequence of items, each carrying a non-negative weight, in which positional insertion and removal, the total weight preceding a position, and the item occupying a weight offset are all logarithmic in the number of items
/// </summary>
/// <typeparam name="T">The type of the items in the sequence</typeparam>
public sealed class PrefixWeightedSequence<T>
{
    static int CountOf(PrefixWeightedSequenceNode<T>? node) =>
        node is null ? 0 : node.SubtreeCount;

    static bool IsFingerCloser(long distance, int itemCount)
    {
        if (distance <= 1)
            return true;
        if (distance > int.MaxValue)
            return false;
        var reach = distance * distance;
        return reach <= int.MaxValue && reach * reach <= itemCount;
    }

    static uint MixPriority(uint value)
    {
        unchecked
        {
            value ^= value >> 16;
            value *= 0x85EBCA6B;
            value ^= value >> 13;
            value *= 0xC2B2AE35;
            value ^= value >> 16;
        }
        return value;
    }

    static PrefixWeightedSequenceNode<T>? Merge(PrefixWeightedSequenceNode<T>? left, PrefixWeightedSequenceNode<T>? right)
    {
        if (left is null)
        {
            if (right is not null)
                right.Parent = null;
            return right;
        }
        if (right is null)
        {
            left.Parent = null;
            return left;
        }
        if (left.Priority > right.Priority)
        {
            left.Right = Merge(left.Right, right);
            Update(left);
            left.Parent = null;
            return left;
        }
        right.Left = Merge(left, right.Left);
        Update(right);
        right.Parent = null;
        return right;
    }

    /// <summary>
    /// Does something which waits only for a lock held for a few statements, doing it again past an interrupt of the thread, which is set again once it is done, so that no interrupt ends what the caller is in the middle of
    /// </summary>
    static TResult PastInterrupts<TState, TResult>(TState state, Func<TState, TResult> act)
    {
        var isInterrupted = false;
        while (true)
            try
            {
                var result = act(state);
                if (isInterrupted)
                    Thread.CurrentThread.Interrupt();
                return result;
            }
            catch (ThreadInterruptedException)
            {
                isInterrupted = true;
            }
    }

    static (PrefixWeightedSequenceNode<T>? First, PrefixWeightedSequenceNode<T>? Remainder) Split(PrefixWeightedSequenceNode<T>? node, int count)
    {
        if (node is null)
            return (null, null);
        var leftCount = CountOf(node.Left);
        if (count <= leftCount)
        {
            var (first, remainder) = Split(node.Left, count);
            node.Left = remainder;
            Update(node);
            node.Parent = null;
            if (first is not null)
                first.Parent = null;
            return (first, node);
        }
        var (takenFromRight, remainingOnRight) = Split(node.Right, count - leftCount - 1);
        node.Right = takenFromRight;
        Update(node);
        node.Parent = null;
        if (remainingOnRight is not null)
            remainingOnRight.Parent = null;
        return (node, remainingOnRight);
    }

    static void Collect(PrefixWeightedSequenceNode<T>? node, PrefixWeightedSequenceNode<T>[] nodes, ref int collected)
    {
        while (node is not null)
        {
            Collect(node.Left, nodes, ref collected);
            nodes[collected++] = node;
            node = node.Right;
        }
    }

    static void UpdateSubtree(PrefixWeightedSequenceNode<T>? node)
    {
        if (node is null)
            return;
        UpdateSubtree(node.Left);
        UpdateSubtree(node.Right);
        Update(node);
    }

    static void Update(PrefixWeightedSequenceNode<T> node)
    {
        node.SubtreeCount = 1 + CountOf(node.Left) + CountOf(node.Right);
        node.SubtreeWeight = node.Weight + WeightOf(node.Left) + WeightOf(node.Right);
        if (node.Left is not null)
            node.Left.Parent = node;
        if (node.Right is not null)
            node.Right.Parent = node;
    }

    static int WeightOf(PrefixWeightedSequenceNode<T>? node) =>
        node is null ? 0 : node.SubtreeWeight;

    uint priorityCounter;
    PrefixWeightedSequenceNode<T>? root;

    /// <summary>
    /// Gets the number of items in the sequence
    /// </summary>
    public int Count =>
        CountOf(root);

    /// <summary>
    /// Gets the first node in the sequence, or <c>null</c> when the sequence is empty
    /// </summary>
    public PrefixWeightedSequenceNode<T>? FirstNode
    {
        get
        {
            var leftmost = root;
            while (leftmost is not null && leftmost.Left is not null)
                leftmost = leftmost.Left;
            return leftmost;
        }
    }

    /// <summary>
    /// Gets the sum of the weights of every item in the sequence
    /// </summary>
    public int TotalWeight =>
        WeightOf(root);

    /// <summary>
    /// Removes every item from the sequence
    /// </summary>
    public void Clear() =>
        root = null;

    /// <summary>
    /// Counts the items at the start of the sequence for which the specified test holds, which is the position at which it first does not
    /// </summary>
    /// <typeparam name="TState">The type of the state passed to <paramref name="test"/></typeparam>
    /// <param name="test">The test, given <paramref name="state"/> and an item</param>
    /// <param name="state">The state to pass to <paramref name="test"/>, which lets a caller pass a static delegate rather than allocating a closure</param>
    /// <returns>The number of items at the start of the sequence for which <paramref name="test"/> holds</returns>
    /// <remarks>This descends the sequence once, testing one item at each level, rather than looking items up by position, and so it requires that the test hold for every item before any item for which it does not; for a test which does not, the count is unspecified</remarks>
    public int CountWhile<TState>(Func<TState, T, bool> test, TState state)
    {
        ArgumentNullException.ThrowIfNull(test);
        var count = 0;
        var current = root;
        while (current is not null)
        {
            if (test(state, current.Item))
            {
                count += CountOf(current.Left) + 1;
                current = current.Right;
            }
            else
                current = current.Left;
        }
        return count;
    }

    /// <summary>
    /// Gets the position of the specified node within the sequence
    /// </summary>
    /// <param name="node">A node belonging to this sequence</param>
    /// <returns>The zero-based position of <paramref name="node"/></returns>
    public int IndexOf(PrefixWeightedSequenceNode<T> node)
    {
        ArgumentNullException.ThrowIfNull(node);
        var index = CountOf(node.Left);
        for (var child = node; child.Parent is not null; child = child.Parent)
            if (ReferenceEquals(child, child.Parent.Right))
                index += CountOf(child.Parent.Left) + 1;
        return index;
    }

    /// <summary>
    /// Inserts an item at the specified position
    /// </summary>
    /// <param name="index">The zero-based position at which to insert the item</param>
    /// <param name="item">The item to insert</param>
    /// <param name="weight">The weight to assign to the item</param>
    /// <returns>The node representing the item's position</returns>
    public PrefixWeightedSequenceNode<T> Insert(int index, T item, int weight)
    {
        if (index < 0 || index > Count)
            throw new ArgumentOutOfRangeException(nameof(index));
        if (weight < 0)
            throw new ArgumentOutOfRangeException(nameof(weight));
        var inserted = new PrefixWeightedSequenceNode<T>(item, weight, MixPriority(++priorityCounter));
        var (first, remainder) = Split(root, index);
        root = Merge(Merge(first, inserted), remainder);
        return inserted;
    }

    /// <summary>
    /// Moves the specified node to a new position, which is expressed relative to the sequence with the node already removed from it
    /// </summary>
    /// <param name="node">A node belonging to this sequence</param>
    /// <param name="newIndex">The zero-based position at which to reinsert the node</param>
    /// <remarks>This takes the node out where it stands and reinserts it where it belongs, touching two paths through the sequence where moving a range of one by position touches six</remarks>
    public void Move(PrefixWeightedSequenceNode<T> node, int newIndex)
    {
        ArgumentNullException.ThrowIfNull(node);
        if (newIndex < 0 || newIndex > Count - 1)
            throw new ArgumentOutOfRangeException(nameof(newIndex));
        var weight = node.Weight;
        var merged = Merge(node.Left, node.Right);
        var parent = node.Parent;
        if (merged is not null)
            merged.Parent = parent;
        if (parent is null)
            root = merged;
        else if (ReferenceEquals(parent.Left, node))
            parent.Left = merged;
        else
            parent.Right = merged;
        for (var ancestor = parent; ancestor is not null; ancestor = ancestor.Parent)
        {
            --ancestor.SubtreeCount;
            ancestor.SubtreeWeight -= weight;
        }
        PrefixWeightedSequenceNode<T>? attachTo = null;
        var attachLeft = false;
        var current = root;
        var index = newIndex;
        while (current is not null && current.Priority > node.Priority)
        {
            ++current.SubtreeCount;
            current.SubtreeWeight += weight;
            attachTo = current;
            var leftCount = CountOf(current.Left);
            if (index <= leftCount)
            {
                attachLeft = true;
                current = current.Left;
            }
            else
            {
                attachLeft = false;
                index -= leftCount + 1;
                current = current.Right;
            }
        }
        var (first, remainder) = Split(current, index);
        node.Left = first;
        node.Right = remainder;
        Update(node);
        node.Parent = attachTo;
        if (attachTo is null)
            root = node;
        else if (attachLeft)
            attachTo.Left = node;
        else
            attachTo.Right = node;
    }

    /// <summary>
    /// Inserts items at the specified position, building them into the sequence at once rather than one at a time
    /// </summary>
    /// <param name="index">The zero-based position at which to insert the first item</param>
    /// <param name="items">The items to insert, in order, each with its weight</param>
    /// <returns>The nodes representing the inserted items, in order</returns>
    public PrefixWeightedSequenceNode<T>[] InsertRange(int index, IReadOnlyList<(T Item, int Weight)> items)
    {
        ArgumentNullException.ThrowIfNull(items);
        if (index < 0 || index > Count)
            throw new ArgumentOutOfRangeException(nameof(index));
        var count = items.Count;
        if (count == 0)
            return [];
        var nodes = new PrefixWeightedSequenceNode<T>[count];
        var spine = PastInterrupts(count, static count => ArrayPool<PrefixWeightedSequenceNode<T>>.Shared.Rent(count));
        var spineCount = 0;
        for (var i = 0; i < count; ++i)
        {
            var (item, weight) = items[i];
            if (weight < 0)
                throw new ArgumentOutOfRangeException(nameof(items));
            var node = new PrefixWeightedSequenceNode<T>(item, weight, MixPriority(++priorityCounter));
            nodes[i] = node;
            PrefixWeightedSequenceNode<T>? last = null;
            while (spineCount > 0 && spine[spineCount - 1].Priority < node.Priority)
                last = spine[--spineCount];
            node.Left = last;
            if (spineCount > 0)
                spine[spineCount - 1].Right = node;
            spine[spineCount++] = node;
        }
        var built = spine[0];
        PastInterrupts(spine, static spine =>
        {
            ArrayPool<PrefixWeightedSequenceNode<T>>.Shared.Return(spine, true);
            return spine;
        });
        UpdateSubtree(built);
        built.Parent = null;
        var (first, remainder) = Split(root, index);
        root = Merge(Merge(first, built), remainder);
        return nodes;
    }

    /// <summary>
    /// Moves a range of items to a new position, which is expressed relative to the sequence with the range already removed from it
    /// </summary>
    /// <param name="oldIndex">The zero-based position of the first item to move</param>
    /// <param name="newIndex">The zero-based position at which to reinsert the items</param>
    /// <param name="count">The number of items to move</param>
    public void MoveRange(int oldIndex, int newIndex, int count)
    {
        if (count < 0 || count > Count)
            throw new ArgumentOutOfRangeException(nameof(count));
        if (oldIndex < 0 || oldIndex > Count - count)
            throw new ArgumentOutOfRangeException(nameof(oldIndex));
        if (newIndex < 0 || newIndex > Count - count)
            throw new ArgumentOutOfRangeException(nameof(newIndex));
        var (before, remainder) = Split(root, oldIndex);
        var (moved, after) = Split(remainder, count);
        var (head, tail) = Split(Merge(before, after), newIndex);
        root = Merge(Merge(head, moved), tail);
    }

    /// <summary>
    /// Gets the node following the specified node, or <c>null</c> when it is the last in the sequence
    /// </summary>
    /// <param name="node">A node belonging to this sequence</param>
    /// <returns>The next node, or <c>null</c></returns>
    public PrefixWeightedSequenceNode<T>? Next(PrefixWeightedSequenceNode<T> node)
    {
        ArgumentNullException.ThrowIfNull(node);
        if (node.Right is not null)
        {
            var leftmost = node.Right;
            while (leftmost.Left is not null)
                leftmost = leftmost.Left;
            return leftmost;
        }
        var child = node;
        var parent = node.Parent;
        while (parent is not null && ReferenceEquals(child, parent.Right))
        {
            child = parent;
            parent = parent.Parent;
        }
        return parent;
    }

    /// <summary>
    /// Gets the node at the specified position
    /// </summary>
    /// <param name="index">The zero-based position</param>
    /// <returns>The node at <paramref name="index"/></returns>
    public PrefixWeightedSequenceNode<T> NodeAt(int index)
    {
        if (index < 0 || index >= Count)
            throw new ArgumentOutOfRangeException(nameof(index));
        var current = root;
        while (current is not null)
        {
            var leftCount = CountOf(current.Left);
            if (index < leftCount)
                current = current.Left;
            else if (index == leftCount)
                return current;
            else
            {
                index -= leftCount + 1;
                current = current.Right;
            }
        }
        throw new ArgumentOutOfRangeException(nameof(index));
    }

    /// <summary>
    /// Gets the node at the specified position, searching outward from a node the caller already has in hand
    /// </summary>
    /// <param name="finger">A node belonging to this sequence</param>
    /// <param name="fingerIndex">The zero-based position of <paramref name="finger"/></param>
    /// <param name="index">The zero-based position of the node to get</param>
    /// <returns>The node at <paramref name="index"/></returns>
    /// <remarks>Searching outward from <paramref name="finger"/> costs the logarithm of the distance rather than the logarithm of the number of items, so this method does that when the distance is small enough to be worth it and searches from the root when it is not; the caller is responsible for the accuracy of <paramref name="fingerIndex"/>, and an inaccurate one yields an inaccurate result</remarks>
    public PrefixWeightedSequenceNode<T> NodeAtFrom(PrefixWeightedSequenceNode<T> finger, int fingerIndex, int index)
    {
        ArgumentNullException.ThrowIfNull(finger);
        if (index < 0 || index >= Count)
            throw new ArgumentOutOfRangeException(nameof(index));
        if (index == fingerIndex)
            return finger;
        if (index == fingerIndex + 1 && Next(finger) is { } successor)
            return successor;
        var distance = (long)index - fingerIndex;
        if (distance < 0)
            distance = -distance;
        if (!IsFingerCloser(distance, Count))
            return NodeAt(index);
        var subtree = finger;
        var start = fingerIndex - CountOf(finger.Left);
        while (index < start || index >= start + subtree.SubtreeCount)
        {
            if (subtree.Parent is not { } parent)
                throw new ArgumentOutOfRangeException(nameof(fingerIndex));
            if (ReferenceEquals(subtree, parent.Right))
                start -= CountOf(parent.Left) + 1;
            subtree = parent;
        }
        index -= start;
        var current = subtree;
        while (current is not null)
        {
            var leftCount = CountOf(current.Left);
            if (index < leftCount)
                current = current.Left;
            else if (index == leftCount)
                return current;
            else
            {
                index -= leftCount + 1;
                current = current.Right;
            }
        }
        throw new ArgumentOutOfRangeException(nameof(fingerIndex));
    }

    /// <summary>
    /// Gets the node which spans the specified offset into the total weight, or <c>null</c> when the offset lies beyond it
    /// </summary>
    /// <param name="weightOffset">The zero-based offset into the total weight</param>
    /// <returns>The node spanning <paramref name="weightOffset"/>, or <c>null</c></returns>
    public PrefixWeightedSequenceNode<T>? NodeAtWeight(int weightOffset)
    {
        if (weightOffset < 0)
            return null;
        var current = root;
        while (current is not null)
        {
            var leftWeight = WeightOf(current.Left);
            if (weightOffset < leftWeight)
                current = current.Left;
            else
            {
                weightOffset -= leftWeight;
                if (weightOffset < current.Weight)
                    return current;
                weightOffset -= current.Weight;
                current = current.Right;
            }
        }
        return null;
    }

    /// <summary>
    /// Gets the node which spans the specified offset into the total weight, searching outward from a node the caller already has in hand, or <c>null</c> when the offset lies beyond the total weight
    /// </summary>
    /// <param name="finger">A node belonging to this sequence</param>
    /// <param name="fingerWeightOffset">The sum of the weights of the items preceding <paramref name="finger"/></param>
    /// <param name="weightOffset">The zero-based offset into the total weight</param>
    /// <returns>The node spanning <paramref name="weightOffset"/>, or <c>null</c></returns>
    /// <remarks>Searching outward from <paramref name="finger"/> costs the logarithm of the distance rather than the logarithm of the number of items, and climbs over runs of zero-weight items rather than visiting them, so this method does that when the distance is small enough to be worth it and searches from the root when it is not; the caller is responsible for the accuracy of <paramref name="fingerWeightOffset"/>, and an inaccurate one yields an inaccurate result</remarks>
    public PrefixWeightedSequenceNode<T>? NodeAtWeightFrom(PrefixWeightedSequenceNode<T> finger, int fingerWeightOffset, int weightOffset)
    {
        ArgumentNullException.ThrowIfNull(finger);
        if (weightOffset < 0)
            return null;
        var span = TotalWeight;
        var distance = (long)weightOffset - fingerWeightOffset;
        if (distance < 0)
            distance = -distance;
        if (span <= 0 || !IsFingerCloser(distance * Count / span, Count))
            return NodeAtWeight(weightOffset);
        var subtree = finger;
        var start = fingerWeightOffset - WeightOf(finger.Left);
        while (weightOffset < start || weightOffset >= start + subtree.SubtreeWeight)
        {
            if (subtree.Parent is not { } parent)
                return null;
            if (ReferenceEquals(subtree, parent.Right))
                start -= WeightOf(parent.Left) + parent.Weight;
            subtree = parent;
        }
        weightOffset -= start;
        var current = subtree;
        while (current is not null)
        {
            var leftWeight = WeightOf(current.Left);
            if (weightOffset < leftWeight)
                current = current.Left;
            else
            {
                weightOffset -= leftWeight;
                if (weightOffset < current.Weight)
                    return current;
                weightOffset -= current.Weight;
                current = current.Right;
            }
        }
        return null;
    }

    /// <summary>
    /// Gets the sum of the weights of the items preceding the specified position
    /// </summary>
    /// <param name="index">The zero-based position</param>
    /// <returns>The total weight of the items before <paramref name="index"/></returns>
    public int PrefixWeightBefore(int index)
    {
        if (index < 0 || index > Count)
            throw new ArgumentOutOfRangeException(nameof(index));
        var prefixWeight = 0;
        var current = root;
        while (current is not null)
        {
            var leftCount = CountOf(current.Left);
            if (index <= leftCount)
                current = current.Left;
            else
            {
                prefixWeight += WeightOf(current.Left) + current.Weight;
                index -= leftCount + 1;
                current = current.Right;
            }
        }
        return prefixWeight;
    }

    /// <summary>
    /// Gets the sum of the weights of the items preceding the specified node
    /// </summary>
    /// <param name="node">A node belonging to this sequence</param>
    /// <returns>The total weight of the items before <paramref name="node"/></returns>
    /// <remarks>This climbs from the node to the root, where taking the position first and then descending from the root would traverse the sequence twice</remarks>
    public int PrefixWeightBefore(PrefixWeightedSequenceNode<T> node)
    {
        ArgumentNullException.ThrowIfNull(node);
        var prefixWeight = WeightOf(node.Left);
        for (var child = node; child.Parent is not null; child = child.Parent)
            if (ReferenceEquals(child, child.Parent.Right))
                prefixWeight += WeightOf(child.Parent.Left) + child.Parent.Weight;
        return prefixWeight;
    }

    /// <summary>
    /// Removes the item at the specified position
    /// </summary>
    /// <param name="index">The zero-based position of the item to remove</param>
    /// <returns>The node which represented the removed item</returns>
    public PrefixWeightedSequenceNode<T> RemoveAt(int index)
    {
        if (index < 0 || index >= Count)
            throw new ArgumentOutOfRangeException(nameof(index));
        var (before, remainder) = Split(root, index);
        var (removed, after) = Split(remainder, 1);
        root = Merge(before, after);
        removed!.Left = null;
        removed.Parent = null;
        removed.Right = null;
        removed.SubtreeCount = 1;
        removed.SubtreeWeight = removed.Weight;
        return removed;
    }

    /// <summary>
    /// Removes a range of items, taking them out of the sequence at once rather than one at a time
    /// </summary>
    /// <param name="index">The zero-based position of the first item to remove</param>
    /// <param name="count">The number of items to remove</param>
    /// <returns>The nodes which represented the removed items, in order</returns>
    public PrefixWeightedSequenceNode<T>[] RemoveRange(int index, int count)
    {
        if (count < 0 || count > Count)
            throw new ArgumentOutOfRangeException(nameof(count));
        if (index < 0 || index > Count - count)
            throw new ArgumentOutOfRangeException(nameof(index));
        if (count == 0)
            return [];
        var (before, remainder) = Split(root, index);
        var (removed, after) = Split(remainder, count);
        root = Merge(before, after);
        var nodes = new PrefixWeightedSequenceNode<T>[count];
        var collected = 0;
        Collect(removed, nodes, ref collected);
        foreach (var node in nodes)
        {
            node.Left = null;
            node.Parent = null;
            node.Right = null;
            node.SubtreeCount = 1;
            node.SubtreeWeight = node.Weight;
        }
        return nodes;
    }

    /// <summary>
    /// Assigns a new weight to the specified node
    /// </summary>
    /// <param name="node">A node belonging to this sequence</param>
    /// <param name="weight">The weight to assign</param>
    public void SetWeight(PrefixWeightedSequenceNode<T> node, int weight)
    {
        ArgumentNullException.ThrowIfNull(node);
        if (weight < 0)
            throw new ArgumentOutOfRangeException(nameof(weight));
        if (node.Weight == weight)
            return;
        node.Weight = weight;
        for (var ancestor = node; ancestor is not null; ancestor = ancestor.Parent)
            ancestor.SubtreeWeight = ancestor.Weight + WeightOf(ancestor.Left) + WeightOf(ancestor.Right);
    }

    /// <summary>
    /// Assigns a new weight to the specified node, reporting the total weight of the items before it
    /// </summary>
    /// <param name="node">A node belonging to this sequence</param>
    /// <param name="weight">The weight to assign</param>
    /// <param name="prefixWeightBefore">The total weight of the items before <paramref name="node"/>, which the assignment does not affect</param>
    /// <remarks>Accumulating that total over the climb which repairs the tree spares a caller which needs it a second climb, and costs a caller which does not more than the climb it rides on, which is why the two are separate methods</remarks>
    [SuppressMessage("Design", "CA1021: Avoid out parameters", Justification = "The overload without the out parameter already has this name and returns nothing, so the weight cannot be returned without renaming a released member.")]
    public void SetWeight(PrefixWeightedSequenceNode<T> node, int weight, out int prefixWeightBefore)
    {
        ArgumentNullException.ThrowIfNull(node);
        if (weight < 0)
            throw new ArgumentOutOfRangeException(nameof(weight));
        if (node.Weight == weight)
        {
            prefixWeightBefore = PrefixWeightBefore(node);
            return;
        }
        node.Weight = weight;
        var prefixWeight = WeightOf(node.Left);
        for (var ancestor = node; ancestor is not null; ancestor = ancestor.Parent)
        {
            ancestor.SubtreeWeight = ancestor.Weight + WeightOf(ancestor.Left) + WeightOf(ancestor.Right);
            if (ancestor.Parent is { } parent && ReferenceEquals(ancestor, parent.Right))
                prefixWeight += WeightOf(parent.Left) + parent.Weight;
        }
        prefixWeightBefore = prefixWeight;
    }
}
