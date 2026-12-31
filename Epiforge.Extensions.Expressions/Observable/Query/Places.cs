namespace Epiforge.Extensions.Expressions.Observable.Query;

/// <summary>
/// What a query keeps of an element, and hears it through
/// </summary>
abstract class Placed<T> :
    Link<T>
{
    internal bool HasLeft;

    internal bool IsFaulted;

    internal abstract Gate Gate { get; }

    /// <summary>
    /// The query this is of
    /// </summary>
    internal abstract object Keeper { get; }

    /// <summary>
    /// Whether anything the element announces of itself matters to this
    /// </summary>
    internal abstract bool Listens { get; }

    internal abstract void Hear(string? propertyName);
}

/// <summary>
/// A run of neighbors, which knows how many runs come before it and where in it each stands
/// </summary>
abstract class Run<T>
{
    internal int Number;

    internal abstract int IndexOf(Link<T> link);
}

/// <summary>
/// Nodes in order, some of them chosen; finds a node by its place, a place by its node, and the same among the chosen alone
/// </summary>
/// <remarks>
/// The nodes sit in blocks, so that an edit moves one block and not everything behind it.
/// It doesn't tell those it moves, which would cost more than the move. A block knows by how many places what its nodes were told may be off,
/// looks that far to either side, and tells them all again before it gets far. Looking writes nothing, so any number of threads may.
/// How many nodes the blocks before one hold is found by a tree of sums (Fenwick's), which is made anew whenever a block comes or goes.
/// </remarks>
sealed class Places<T, TNode>
    where TNode : Link<T>
{
    const int blockSize = 256;
    const int filledSize = blockSize * 3 / 4;
    const int mostOff = 16;

    sealed class Block :
        Run<T>
    {
        /// <summary>
        /// A bit for each node, and beyond the last of them anything
        /// </summary>
        internal ulong[] Chosen = [];
        internal TNode[] Nodes = [];
        int off;

        internal override int IndexOf(Link<T> link)
        {
            var nodes = Nodes;
            var told = link.Index;
            for (var by = 0; by <= off; ++by)
            {
                if ((uint)(told - by) < (uint)nodes.Length && nodes[told - by] == link)
                    return told - by;
                if ((uint)(told + by) < (uint)nodes.Length && nodes[told + by] == link)
                    return told + by;
            }
            throw new InvalidOperationException("a query was changed by several threads at once, or read while it was changed");
        }

        /// <summary>
        /// Makes room for as many chosen as there is room for nodes
        /// </summary>
        void Extend()
        {
            if (Chosen.Length < Nodes.Length + 63 >> 6)
                Array.Resize(ref Chosen, Nodes.Length + 63 >> 6);
        }

        internal void Insert(int index, TNode node, int count)
        {
            if (count == Nodes.Length)
                Array.Resize(ref Nodes, Math.Clamp(count * 2, 1, blockSize));
            Array.Copy(Nodes, index, Nodes, index + 1, count - index);
            Nodes[index] = node;
            node.Block = this;
            node.Index = index;
            if (node.IsChosen || Chosen.Length > 0)
            {
                Extend();
                var word = index >> 6;
                for (var i = Chosen.Length - 1; i > word; --i)
                    Chosen[i] = Chosen[i] << 1 | Chosen[i - 1] >> 63;
                var below = (1UL << index) - 1;
                Chosen[word] = Chosen[word] & below | (Chosen[word] & ~below) << 1;
                Mark(index, node.IsChosen);
            }
            Shifted(index < count ? 1 : 0, count + 1);
        }

        internal void Mark(int index, bool isChosen)
        {
            if (isChosen)
            {
                Extend();
                Chosen[index >> 6] |= 1UL << index;
            }
            else if (Chosen.Length > 0)
                Chosen[index >> 6] &= ~(1UL << index);
        }

        internal void Remove(int index, int removed, int count)
        {
            for (var i = index; i < index + removed; ++i)
                Nodes[i].Block = null;
            Array.Copy(Nodes, index + removed, Nodes, index, count - index - removed);
            Array.Clear(Nodes, count - removed, removed);
            var word = index >> 6;
            if (Chosen.Length > 0 && removed < count)
                for (var time = 0; time < removed; ++time)
                {
                    var below = (1UL << index) - 1;
                    Chosen[word] = Chosen[word] & below | Chosen[word] >> 1 & ~below;
                    for (var i = word + 1; i < Chosen.Length; ++i)
                    {
                        Chosen[i - 1] |= Chosen[i] << 63;
                        Chosen[i] >>= 1;
                    }
                }
            Shifted(index + removed < count ? removed : 0, count - removed);
        }

        void Shifted(int by, int count)
        {
            if ((off += by) > mostOff)
                Tell(count);
        }

        /// <summary>
        /// Tells every node where it stands
        /// </summary>
        internal void Tell(int count)
        {
            for (var i = 0; i < count; ++i)
            {
                Nodes[i].Block = this;
                Nodes[i].Index = i;
            }
            off = 0;
        }
    }

    Entry[] entries = [];
    int used;

    struct Entry
    {
        internal Block Block;
        internal int Chosen;

        /// <summary>
        /// How many are chosen in this block and those before it which it sums up
        /// </summary>
        internal int ChosenSum;

        internal int Count;
        internal int CountSum;
    }

    internal int ChosenCount { get; private set; }

    internal int Count { get; private set; }

    internal TNode this[int place]
    {
        get
        {
            var number = NumberOf(ref place);
            return entries[number].Block.Nodes[place];
        }
    }

    /// <summary>
    /// Gives a node its answer
    /// </summary>
    internal void Choose(TNode node, bool isChosen)
    {
        node.IsChosen = isChosen;
        var number = node.Block!.Number;
        entries[number].Block.Mark(node.Block.IndexOf(node), isChosen);
        Sum(number, 0, isChosen ? 1 : -1);
    }

    internal TNode ChosenAt(int rank)
    {
        var number = 0;
        for (var step = HighestStep; step > 0; step >>= 1)
            if (number + step <= used && entries[number + step - 1].ChosenSum <= rank)
            {
                number += step;
                rank -= entries[number - 1].ChosenSum;
            }
        var block = entries[number].Block;
        for (var word = 0; ; ++word)
        {
            var bits = block.Chosen[word];
            var here = BitOperations.PopCount(bits);
            if (rank < here)
            {
                for (; rank > 0; --rank)
                    bits &= bits - 1;
                return block.Nodes[word * 64 + BitOperations.TrailingZeroCount(bits)];
            }
            rank -= here;
        }
    }

    internal int ChosenBefore(int place)
    {
        if (place == Count)
            return ChosenCount;
        var number = NumberOf(ref place);
        return ChosenBefore(number, place);
    }

    internal int ChosenBefore(TNode node) =>
        ChosenBefore(node.Block!.Number, node.Block.IndexOf(node));

    int ChosenBefore(int number, int index)
    {
        var rank = 0;
        for (var i = number; i > 0; i &= i - 1)
            rank += entries[i - 1].ChosenSum;
        var chosen = entries[number].Block.Chosen;
        if (chosen.Length == 0)
            return rank;
        var last = Math.Min(index >> 6, chosen.Length);
        for (var word = 0; word < last; ++word)
            rank += BitOperations.PopCount(chosen[word]);
        return last == chosen.Length ? rank : rank + BitOperations.PopCount(chosen[last] & (1UL << index) - 1);
    }

    internal void CopyTo(Span<TNode> nodes)
    {
        for (var number = 0; number < used; ++number)
        {
            var count = entries[number].Count;
            entries[number].Block.Nodes.AsSpan(0, count).CopyTo(nodes);
            nodes = nodes[count..];
        }
    }

    internal void CopyTo(Span<Link<T>> links)
    {
        var i = 0;
        for (var number = 0; number < used; ++number)
            foreach (var node in entries[number].Block.Nodes.AsSpan(0, entries[number].Count))
                links[i++] = node;
    }

    /// <summary>
    /// Finds the first place whose node satisfies a test which every node after it satisfies too
    /// </summary>
    internal int FirstWhere<TTest>(TTest test)
        where TTest : struct, ITest
    {
        int low = 0, high = used;
        while (low < high)
        {
            var middle = low + high >>> 1;
            if (test.Holds(entries[middle].Block.Nodes[entries[middle].Count - 1]))
                high = middle;
            else
                low = middle + 1;
        }
        if (low == used)
            return Count;
        var nodes = entries[low].Block.Nodes;
        var before = PlacesBefore(low);
        (low, high) = (0, entries[low].Count - 1);
        while (low < high)
        {
            var middle = low + high >>> 1;
            if (test.Holds(nodes[middle]))
                high = middle;
            else
                low = middle + 1;
        }
        return before + low;
    }

    internal void Insert(int place, TNode node)
    {
        var number = used - 1;
        if (used == 0)
            AddBlock(number = 0, new());
        else if (place == Count)
            place = entries[number].Count;
        else
            number = NumberOf(ref place);
        if (entries[number].Count == blockSize)
        {
            Split(number);
            if (place > entries[number].Count)
                place -= entries[number++].Count;
        }
        entries[number].Block.Insert(place, node, entries[number].Count);
        Sum(number, 1, node.IsChosen ? 1 : 0);
    }

    internal void InsertRange(int place, in Few<TNode> nodes)
    {
        if (Count == 0 && nodes.Count > 1)
            Fill(nodes.ToArray());
        else
            for (var i = 0; i < nodes.Count; ++i)
                Insert(place + i, nodes[i]);
    }

    internal TNode? Next(TNode node)
    {
        var number = node.Block!.Number;
        var next = node.Block.IndexOf(node) + 1;
        if (next < entries[number].Count)
            return entries[number].Block.Nodes[next];
        return number + 1 < used ? entries[number + 1].Block.Nodes[0] : null;
    }

    internal int PlaceOf(TNode node) =>
        PlacesBefore(node.Block!.Number) + node.Block.IndexOf(node);

    internal TNode? Previous(TNode node)
    {
        var number = node.Block!.Number;
        if (node.Block.IndexOf(node) is var index && index > 0)
            return entries[number].Block.Nodes[index - 1];
        return number > 0 ? entries[number - 1].Block.Nodes[entries[number - 1].Count - 1] : null;
    }

    internal Few<TNode> RemoveRange(int place, int count)
    {
        if (count == 0)
            return default;
        if (count == 1)
        {
            var number = NumberOf(ref place);
            var node = entries[number].Block.Nodes[place];
            Remove(number, place, 1);
            return new(node);
        }
        var removed = new TNode[count];
        for (var taken = 0; taken < count;)
        {
            var index = place;
            var number = NumberOf(ref index);
            var here = Math.Min(count - taken, entries[number].Count - index);
            entries[number].Block.Nodes.AsSpan(index, here).CopyTo(removed.AsSpan(taken));
            Remove(number, index, here);
            taken += here;
        }
        return new(removed);
    }

    internal void Remove(TNode node) =>
        Remove(node.Block!.Number, node.Block.IndexOf(node), 1);

    /// <summary>
    /// Puts a node in the place of another, whose answer it takes over
    /// </summary>
    internal void Replace(TNode old, TNode @new)
    {
        var block = (Block)old.Block!;
        block.Nodes[block.IndexOf(old)] = @new;
        (@new.Block, @new.Index, @new.IsChosen) = (block, old.Index, old.IsChosen);
        old.Block = null;
    }

    void AddBlock(int number, Block block)
    {
        if (used == entries.Length)
            Array.Resize(ref entries, Math.Max(1, used * 2));
        Array.Copy(entries, number, entries, number + 1, used++ - number);
        entries[number] = new() { Block = block };
        NumberBlocks(number);
    }

    void Fill(ReadOnlySpan<TNode> nodes)
    {
        entries = new Entry[(nodes.Length + filledSize - 1) / filledSize];
        Count = nodes.Length;
        for (; !nodes.IsEmpty; ++used)
        {
            var here = Math.Min(nodes.Length, filledSize);
            var block = new Block { Nodes = nodes[..here].ToArray(), Number = used };
            block.Tell(here);
            var chosen = 0;
            for (var i = 0; i < here; ++i)
                if (block.Nodes[i].IsChosen)
                {
                    block.Mark(i, true);
                    ++chosen;
                }
            entries[used] = new() { Block = block, Chosen = chosen, Count = here };
            ChosenCount += chosen;
            nodes = nodes[here..];
        }
        SumAll();
    }

    /// <summary>
    /// The most blocks which one entry sums up
    /// </summary>
    int HighestStep =>
        used == 0 ? 0 : 1 << BitOperations.Log2((uint)used);

    void NumberBlocks(int from)
    {
        for (var i = from; i < used; ++i)
            entries[i].Block.Number = i;
    }

    int NumberOf(ref int place)
    {
        var number = 0;
        for (var step = HighestStep; step > 0; step >>= 1)
            if (number + step <= used && entries[number + step - 1].CountSum <= place)
            {
                number += step;
                place -= entries[number - 1].CountSum;
            }
        return number;
    }

    int PlacesBefore(int number)
    {
        var before = 0;
        for (var i = number; i > 0; i &= i - 1)
            before += entries[i - 1].CountSum;
        return before;
    }

    void Remove(int number, int index, int count)
    {
        ref var entry = ref entries[number];
        var chosen = 0;
        foreach (var node in entry.Block.Nodes.AsSpan(index, count))
            if (node.IsChosen)
                ++chosen;
        entry.Block.Remove(index, count, entry.Count);
        Sum(number, -count, -chosen);
        if (entry.Count == 0)
        {
            Array.Copy(entries, number + 1, entries, number, --used - number);
            entries[used] = default;
            NumberBlocks(number);
            SumAll();
        }
    }

    void Split(int number)
    {
        var upper = new Block { Nodes = new TNode[blockSize] };
        AddBlock(number + 1, upper);
        ref var from = ref entries[number];
        ref var to = ref entries[number + 1];
        const int half = blockSize / 2;
        Array.Copy(from.Block.Nodes, half, upper.Nodes, 0, half);
        Array.Clear(from.Block.Nodes, half, half);
        upper.Tell(half);
        if (from.Chosen > 0)
        {
            upper.Chosen = [.. from.Block.Chosen[(half >> 6)..], .. new ulong[half >> 6]];
            foreach (var word in upper.Chosen)
                to.Chosen += BitOperations.PopCount(word);
            from.Chosen -= to.Chosen;
        }
        from.Count = to.Count = half;
        SumAll();
    }

    /// <summary>
    /// Counts more or fewer nodes in a block
    /// </summary>
    void Sum(int number, int count, int chosen)
    {
        entries[number].Chosen += chosen;
        entries[number].Count += count;
        ChosenCount += chosen;
        Count += count;
        for (var i = number; i < used; i |= i + 1)
        {
            entries[i].ChosenSum += chosen;
            entries[i].CountSum += count;
        }
    }

    void SumAll()
    {
        for (var i = 0; i < used; ++i)
            (entries[i].ChosenSum, entries[i].CountSum) = (entries[i].Chosen, entries[i].Count);
        for (var i = 0; i < used; ++i)
            if ((i | i + 1) is var above && above < used)
            {
                entries[above].ChosenSum += entries[i].ChosenSum;
                entries[above].CountSum += entries[i].CountSum;
            }
    }

    internal interface ITest
    {
        bool Holds(TNode node);
    }
}
