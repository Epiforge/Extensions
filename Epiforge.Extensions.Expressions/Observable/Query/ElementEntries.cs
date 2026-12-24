namespace Epiforge.Extensions.Expressions.Observable.Query;

/// <summary>
/// The entries a query keeps for the distinct elements of its source, found by an element by its identity, as an element arrives or a change names it, and found or let go of by the entry itself without running any code of the element's, where the query's meaning never needs an element's equality and finding a leaving element's bookkeeping is the query's own business: an element of a reference type is told apart by reference, and one of a value type is filed under the hash code taken once as its entry is recorded
/// </summary>
sealed class ElementEntries<TElement, TEntry>(IEqualityComparer<TElement> elementIdentity) :
    IEnumerable<KeyValuePair<TElement, TEntry>>
    where TEntry : class
{
    readonly NullableKeyDictionary<TElement, TEntry>? byReference = typeof(TElement).IsValueType ? null : new(elementIdentity);
    readonly Dictionary<int, object>? byHash = typeof(TElement).IsValueType ? [] : null;
    readonly Dictionary<TEntry, (TElement Element, int Hash)>? filed = typeof(TElement).IsValueType ? new(ReferenceEqualityComparer.Instance) : null;

    internal int Count =>
        byReference?.Count ?? filed!.Count;

    internal IEnumerable<TEntry> Values =>
        byReference is { } referenced ? referenced.Values : filed!.Keys;

    internal void Add(TElement element, TEntry entry)
    {
        if (byReference is { } referenced)
        {
            referenced.Add(element, entry);
            return;
        }
        var hash = element is null ? 0 : ConsumerKeyedTables.HashCodeOf(elementIdentity, element);
        filed!.Add(entry, (element, hash));
        if (!byHash!.TryGetValue(hash, out var held))
            byHash[hash] = entry;
        else if (held is List<TEntry> several)
            several.Add(entry);
        else
            byHash[hash] = new List<TEntry> { (TEntry)held, entry };
    }

    public IEnumerator<KeyValuePair<TElement, TEntry>> GetEnumerator()
    {
        if (byReference is { } referenced)
        {
            foreach (var pair in referenced)
                yield return pair;
            yield break;
        }
        foreach (var (entry, (element, _)) in filed!)
            yield return new(element, entry);
    }

    IEnumerator IEnumerable.GetEnumerator() =>
        GetEnumerator();

    internal void Clear()
    {
        byReference?.Clear();
        byHash?.Clear();
        filed?.Clear();
    }

    /// <summary>
    /// Determines whether the specified entry is the one kept for its element, which runs no code of the element's
    /// </summary>
    internal bool Contains(TElement element, TEntry entry) =>
        byReference is { } referenced ? referenced.TryGetValue(element, out var kept) && ReferenceEquals(kept, entry) : filed!.ContainsKey(entry);

    /// <summary>
    /// Makes room for the specified number of entries at once, so that adding as many to none grows nothing as they are added
    /// </summary>
    internal void EnsureCapacity(int capacity)
    {
        byReference?.EnsureCapacity(capacity);
        byHash?.EnsureCapacity(capacity);
        filed?.EnsureCapacity(capacity);
    }

    /// <summary>
    /// Lets go of the specified entry, which runs no code of the element's
    /// </summary>
    internal void Remove(TElement element, TEntry entry)
    {
        if (byReference is { } referenced)
        {
            if (referenced.TryGetValue(element, out var kept) && ReferenceEquals(kept, entry))
                referenced.Remove(element);
            return;
        }
        if (!filed!.Remove(entry, out var held) || !byHash!.TryGetValue(held.Hash, out var bucket))
            return;
        if (bucket is List<TEntry> several)
        {
            several.Remove(entry);
            if (several.Count == 0)
                byHash.Remove(held.Hash);
        }
        else
            byHash.Remove(held.Hash);
    }

    /// <summary>
    /// Finds the entry of an element a change names as leaving or a consumer asks about, or, where equal elements are told apart by what they hold and none kept holds the same, the entry of an equal one, since either can name an element by an equal one
    /// </summary>
    internal bool TryGetNamed(TElement element, [NotNullWhen(true)] out TEntry? entry)
    {
        if (TryGetValue(element, out entry))
            return true;
        if (!ElementIdentity<TElement>.TellsEqualElementsApart || !byHash!.TryGetValue(element is null ? 0 : ConsumerKeyedTables.HashCodeOf(elementIdentity, element), out var held))
            return false;
        foreach (var candidate in held as List<TEntry> ?? [(TEntry)held])
            if (ConsumerKeyedTables.AreEqual(EqualityComparer<TElement>.Default, filed![candidate].Element, element))
            {
                entry = candidate;
                return true;
            }
        return false;
    }

    internal bool TryGetValue(TElement element, [NotNullWhen(true)] out TEntry? entry)
    {
        if (byReference is { } referenced)
            return referenced.TryGetValue(element, out entry);
        entry = null;
        if (!byHash!.TryGetValue(element is null ? 0 : ConsumerKeyedTables.HashCodeOf(elementIdentity, element), out var held))
            return false;
        if (held is List<TEntry> several)
        {
            foreach (var candidate in several)
                if (ConsumerKeyedTables.AreEqual(elementIdentity, filed![candidate].Element, element))
                {
                    entry = candidate;
                    return true;
                }
            return false;
        }
        var lone = (TEntry)held;
        if (!ConsumerKeyedTables.AreEqual(elementIdentity, filed![lone].Element, element))
            return false;
        entry = lone;
        return true;
    }
}
