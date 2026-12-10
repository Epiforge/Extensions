namespace Epiforge.Extensions.Expressions.Observable.Query;

/// <summary>
/// Compares the elements of an ordering by the keys it keeps for them, reading each key where the ordering keeps it rather than looking it up for every comparison
/// </summary>
/// <remarks>
/// A missing key sorts ahead of any other in ascending order and after any other in descending order, as the default comparer places null, and two missing keys tie, leaving the elements to the keys after them
/// </remarks>
sealed class ObservableCollectionOrderingComparer<TElement>(bool[] directions) :
    IComparer<ObservableCollectionOrderingComparer<TElement>.Entry>
{
    /// <summary>
    /// What a key's comparison threw while <see cref="KeepsWhatComparingThrows"/>, the first of it, kept for the owning ordering to throw once the source change it is following has been followed to its end, or taken by the key change during which it was kept before that change lets go of the ordering's lock
    /// </summary>
    internal ExceptionDispatchInfo? Thrown;

    /// <summary>
    /// Whether a key's comparison which throws is taken as finding the keys equal, its exception kept in <see cref="Thrown"/>, so that a sort or a search of the order finishes; set only while the owning ordering follows a source change or places a key change, with its lock held
    /// </summary>
    internal bool KeepsWhatComparingThrows;

    /// <summary>
    /// The keys an ordering keeps for one distinct element, the observations yielding them and where the element stands
    /// </summary>
    /// <remarks>
    /// The first key is held in the entry itself, and only an ordering by more than one key makes entries with an array of the keys after it, since most orderings have one key and an array of one costs a header and a reference beside the key it holds
    /// </remarks>
    internal class Entry(TElement element)
    {
        internal readonly TElement Element = element;
        internal int FaultedKeys;
        internal Key FirstKey;
        internal PrefixWeightedSequenceNode<Entry>? Node;
        internal int Occurrences;

        /// <summary>
        /// Gets/sets when the entry's keys were first evaluated, which only an entry made to remember it keeps, and only an ordering which listens to its elements itself asks to have remembered
        /// </summary>
        internal virtual long Arrival
        {
            get => 0;
            set
            {
            }
        }

        /// <summary>
        /// Gets the word by which a thread claims the entry to evaluate one of its keys for a change, two bits of it to a key, which only an entry made to remember when its keys were first evaluated keeps, and which is only ever changed by exchange
        /// </summary>
        internal virtual ref long Claims =>
            throw new NotSupportedException();

        internal static Entry Create(TElement element, int keyCount) =>
            keyCount > 1 ? new EntryWithLaterKeys(element, keyCount - 1) : new Entry(element);

        internal static Entry CreateArriving(TElement element, int keyCount, long arrival) =>
            keyCount > 1 ? new ArrivingEntryWithLaterKeys(element, keyCount - 1) { Arrival = arrival } : new ArrivingEntry(element) { Arrival = arrival };

        internal ref Key KeyAt(int index)
        {
            if (index == 0)
                return ref FirstKey;
            return ref ((EntryWithLaterKeys)this).LaterKeys[index - 1];
        }
    }

    /// <summary>
    /// An entry of an ordering by more than one key, holding the keys after the first
    /// </summary>
    internal class EntryWithLaterKeys(TElement element, int laterKeyCount) :
        Entry(element)
    {
        internal readonly Key[] LaterKeys = new Key[laterKeyCount];
    }

    /// <summary>
    /// An entry which remembers when its keys were first evaluated
    /// </summary>
    internal sealed class ArrivingEntry(TElement element) :
        Entry(element)
    {
        long claims;

        internal override long Arrival { get; set; }

        internal override ref long Claims =>
            ref claims;
    }

    /// <summary>
    /// An entry of an ordering by more than one key which remembers when its keys were first evaluated
    /// </summary>
    internal sealed class ArrivingEntryWithLaterKeys(TElement element, int laterKeyCount) :
        EntryWithLaterKeys(element, laterKeyCount)
    {
        long claims;

        internal override long Arrival { get; set; }

        internal override ref long Claims =>
            ref claims;
    }

    internal struct Key
    {
        internal IComparable? Comparable;
        internal Exception? Fault;
        internal IObservableExpression<TElement, IComparable> Observation;
    }

    public int Compare(Entry? x, Entry? y)
    {
        for (var i = 0; i < directions.Length; ++i)
        {
            var isDescending = directions[i];
            var xComparable = x!.KeyAt(i).Comparable;
            var yComparable = y!.KeyAt(i).Comparable;
            if (xComparable is null)
            {
                if (yComparable is null)
                    continue;
                return isDescending ? 1 : -1;
            }
            if (yComparable is null)
                return isDescending ? -1 : 1;
            int comparison;
            if (!KeepsWhatComparingThrows)
                comparison = xComparable.CompareTo(yComparable);
            else
                try
                {
                    comparison = xComparable.CompareTo(yComparable);
                }
                catch (Exception ex)
                {
                    Thrown ??= ExceptionDispatchInfo.Capture(ex);
                    comparison = 0;
                }
            if (comparison != 0)
                return isDescending ? comparison > 0 ? -1 : 1 : comparison;
        }
        return 0;
    }
}
