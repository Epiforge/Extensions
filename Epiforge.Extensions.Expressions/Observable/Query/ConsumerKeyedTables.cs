namespace Epiforge.Extensions.Expressions.Observable.Query;

/// <summary>
/// Reads and changes tables kept by the consumer's keys or elements, and compares those, noting what a comparer or their own hashing or equality throws as the consumer's comparison, while neither a key a table refuses nor a defect in what is done with what a table yields is noted as one
/// </summary>
static class ConsumerKeyedTables
{
    /// <summary>
    /// Determines whether two keys, elements or results are equal
    /// </summary>
    internal static bool AreEqual<T>(IEqualityComparer<T> comparer, T x, T y)
    {
        var noted = HousekeepingFaults.Noted;
        try
        {
            return comparer.Equals(x, y);
        }
        catch (Exception ex) when (HousekeepingFaults.Note(ex, ObserverFaultKind.ConsumerComparison, null, noted))
        {
            throw;
        }
    }

    /// <summary>
    /// Adds what is kept by a key the table does not hold
    /// </summary>
    internal static void AddKeyed<TKey, TValue>(this Dictionary<TKey, TValue> table, TKey key, TValue value)
        where TKey : notnull
    {
        var noted = HousekeepingFaults.Noted;
        bool isAdded;
        try
        {
            isAdded = table.TryAdd(key, value);
        }
        catch (Exception ex) when (HousekeepingFaults.Note(ex, ObserverFaultKind.ConsumerComparison, null, noted))
        {
            throw;
        }
        if (!isAdded)
            throw new ArgumentException("the table holds the key already", nameof(key));
    }

    /// <summary>
    /// Adds what is kept by a key the table does not hold
    /// </summary>
    internal static void AddKeyed<TKey, TValue>(this NullableKeyDictionary<TKey, TValue> table, TKey key, TValue value)
    {
        var noted = HousekeepingFaults.Noted;
        bool isAdded;
        try
        {
            isAdded = table.TryAdd(key, value);
        }
        catch (Exception ex) when (HousekeepingFaults.Note(ex, ObserverFaultKind.ConsumerComparison, null, noted))
        {
            throw;
        }
        if (!isAdded)
            throw new ArgumentException("the table holds the key already", nameof(key));
    }

    /// <summary>
    /// Adds what is kept by a key the table does not hold
    /// </summary>
    internal static void AddKeyed<TKey, TValue>(this ObservableDictionary<TKey, TValue> table, TKey key, TValue value)
        where TKey : notnull
    {
        var noted = HousekeepingFaults.Noted;
        bool isAdded;
        try
        {
            isAdded = table.TryAdd(key, value);
        }
        catch (Exception ex) when (!IsRefusal<TKey, TValue>(ex, table.Comparer, table.Keys, [new(key, value)]) && HousekeepingFaults.Note(ex, ObserverFaultKind.ConsumerComparison, null, noted))
        {
            throw;
        }
        if (!isAdded)
            throw new ArgumentException("the table holds the key already", nameof(key));
    }

    /// <summary>
    /// Adds what is kept by a key, unless the table holds the key
    /// </summary>
    internal static void AddKeyed<TKey, TValue>(this ObservableConcurrentDictionary<TKey, TValue> table, TKey key, TValue value)
        where TKey : notnull
    {
        var noted = HousekeepingFaults.Noted;
        try
        {
            table.TryAdd(key, value);
        }
        catch (Exception ex) when (HousekeepingFaults.Note(ex, ObserverFaultKind.ConsumerComparison, null, noted))
        {
            throw;
        }
    }

    /// <summary>
    /// Adds a key to a set, yielding whether the set did not hold it
    /// </summary>
    internal static bool AddKeyed<TKey>(this HashSet<TKey> keys, TKey key)
    {
        var noted = HousekeepingFaults.Noted;
        try
        {
            return keys.Add(key);
        }
        catch (Exception ex) when (HousekeepingFaults.Note(ex, ObserverFaultKind.ConsumerComparison, null, noted))
        {
            throw;
        }
    }

    /// <summary>
    /// Adds what is kept by keys the table does not hold
    /// </summary>
    internal static void AddRangeKeyed<TKey, TValue>(this ObservableDictionary<TKey, TValue> table, IReadOnlyList<KeyValuePair<TKey, TValue>> keyValuePairs)
        where TKey : notnull
    {
        var noted = HousekeepingFaults.Noted;
        try
        {
            table.AddRange(keyValuePairs);
        }
        catch (Exception ex) when (!IsRefusal(ex, table.Comparer, table.Keys, keyValuePairs) && HousekeepingFaults.Note(ex, ObserverFaultKind.ConsumerComparison, null, noted))
        {
            throw;
        }
    }

    /// <summary>
    /// Determines whether a table holds a key
    /// </summary>
    internal static bool ContainsKeyed<TKey, TValue>(this Dictionary<TKey, TValue> table, TKey key)
        where TKey : notnull =>
        table.TryGetKeyed(key, out _);

    /// <summary>
    /// Determines whether a set holds a key
    /// </summary>
    internal static bool ContainsKeyed<TKey>(this HashSet<TKey> keys, TKey key)
    {
        var noted = HousekeepingFaults.Noted;
        try
        {
            return keys.Contains(key);
        }
        catch (Exception ex) when (HousekeepingFaults.Note(ex, ObserverFaultKind.ConsumerComparison, null, noted))
        {
            throw;
        }
    }

    /// <summary>
    /// Copies a dictionary into a table which tells its keys apart by the comparer specified
    /// </summary>
    internal static Dictionary<TKey, TValue> CopyKeyed<TKey, TValue>(IReadOnlyDictionary<TKey, TValue> dictionary, IEqualityComparer<TKey> comparer)
        where TKey : notnull
    {
        var noted = HousekeepingFaults.Noted;
        try
        {
            return new(dictionary, comparer);
        }
        catch (Exception ex) when (!IsRefusal(ex, comparer, [], dictionary) && HousekeepingFaults.Note(ex, ObserverFaultKind.ConsumerComparison, null, noted))
        {
            throw;
        }
    }

    /// <summary>
    /// Gets what is kept by a key the table holds
    /// </summary>
    internal static TValue GetKeyed<TKey, TValue>(this Dictionary<TKey, TValue> table, TKey key)
        where TKey : notnull =>
        table.TryGetKeyed(key, out var value) ? value : throw new KeyNotFoundException();

    /// <summary>
    /// Gets what is kept by a key the table holds
    /// </summary>
    internal static TValue GetKeyed<TKey, TValue>(this NullableKeyDictionary<TKey, TValue> table, TKey key) =>
        table.TryGetKeyed(key, out var value) ? value : throw new KeyNotFoundException();

    /// <summary>
    /// Takes the hash code of a key or an element
    /// </summary>
    internal static int HashCodeOf<T>(IEqualityComparer<T> comparer, [DisallowNull] T element)
    {
        var noted = HousekeepingFaults.Noted;
        try
        {
            return comparer.GetHashCode(element);
        }
        catch (Exception ex) when (HousekeepingFaults.Note(ex, ObserverFaultKind.ConsumerComparison, null, noted))
        {
            throw;
        }
    }

    /// <summary>
    /// Determines, once a table threw as it was given keys, whether it refused one as null, repeated or held already, none of which is what a comparison of the consumer's threw; asked of nothing but the exception a refusal is, so that no comparison is made again for any other
    /// </summary>
    static bool IsRefusal<TKey, TValue>(Exception exception, IEqualityComparer<TKey> comparer, IEnumerable<TKey> held, IEnumerable<KeyValuePair<TKey, TValue>> adding)
    {
        if (exception is not ArgumentException)
            return false;
        try
        {
            var keys = new HashSet<TKey>(held, comparer);
            foreach (var (key, _) in adding)
                if (key is null || !keys.Add(key))
                    return true;
        }
        catch (Exception)
        {
        }
        return false;
    }

    /// <summary>
    /// Yields the place of what is kept by a key, or a null reference where the table does not hold the key
    /// </summary>
    internal static ref TValue KeyedOrNull<TKey, TValue>(this Dictionary<TKey, TValue> table, TKey key)
        where TKey : notnull
    {
        var noted = HousekeepingFaults.Noted;
        try
        {
            return ref CollectionsMarshal.GetValueRefOrNullRef(table, key);
        }
        catch (Exception ex) when (HousekeepingFaults.Note(ex, ObserverFaultKind.ConsumerComparison, null, noted))
        {
            throw;
        }
    }

    /// <summary>
    /// Removes what is kept by a key
    /// </summary>
    internal static void RemoveKeyed<TKey, TValue>(this Dictionary<TKey, TValue> table, TKey key)
        where TKey : notnull
    {
        var noted = HousekeepingFaults.Noted;
        try
        {
            table.Remove(key);
        }
        catch (Exception ex) when (HousekeepingFaults.Note(ex, ObserverFaultKind.ConsumerComparison, null, noted))
        {
            throw;
        }
    }

    /// <summary>
    /// Removes what is kept by a key
    /// </summary>
    internal static void RemoveKeyed<TKey, TValue>(this NullableKeyDictionary<TKey, TValue> table, TKey key)
    {
        var noted = HousekeepingFaults.Noted;
        try
        {
            table.Remove(key);
        }
        catch (Exception ex) when (HousekeepingFaults.Note(ex, ObserverFaultKind.ConsumerComparison, null, noted))
        {
            throw;
        }
    }

    /// <summary>
    /// Removes what is kept by a key
    /// </summary>
    internal static void RemoveKeyed<TKey, TValue>(this ObservableDictionary<TKey, TValue> table, TKey key)
        where TKey : notnull
    {
        var noted = HousekeepingFaults.Noted;
        try
        {
            table.Remove(key);
        }
        catch (Exception ex) when (HousekeepingFaults.Note(ex, ObserverFaultKind.ConsumerComparison, null, noted))
        {
            throw;
        }
    }

    /// <summary>
    /// Removes what is kept by a key
    /// </summary>
    internal static void RemoveKeyed<TKey, TValue>(this ObservableConcurrentDictionary<TKey, TValue> table, TKey key)
        where TKey : notnull
    {
        var noted = HousekeepingFaults.Noted;
        try
        {
            table.TryRemove(key, out _);
        }
        catch (Exception ex) when (HousekeepingFaults.Note(ex, ObserverFaultKind.ConsumerComparison, null, noted))
        {
            throw;
        }
    }

    /// <summary>
    /// Removes and yields what is kept by a key
    /// </summary>
    internal static bool RemoveKeyed<TKey, TValue>(this Dictionary<TKey, TValue> table, TKey key, [MaybeNullWhen(false)] out TValue value)
        where TKey : notnull
    {
        var noted = HousekeepingFaults.Noted;
        try
        {
            return table.Remove(key, out value);
        }
        catch (Exception ex) when (HousekeepingFaults.Note(ex, ObserverFaultKind.ConsumerComparison, null, noted))
        {
            throw;
        }
    }

    /// <summary>
    /// Removes what is kept by keys
    /// </summary>
    internal static void RemoveRangeKeyed<TKey, TValue>(this ObservableDictionary<TKey, TValue> table, IEnumerable<TKey> keys)
        where TKey : notnull
    {
        var noted = HousekeepingFaults.Noted;
        try
        {
            table.RemoveRange(keys);
        }
        catch (Exception ex) when (HousekeepingFaults.Note(ex, ObserverFaultKind.ConsumerComparison, null, noted))
        {
            throw;
        }
    }

    /// <summary>
    /// Removes what is kept by keys and adds what is kept by others, which the table does not hold
    /// </summary>
    internal static void ReplaceRangeKeyed<TKey, TValue>(this ObservableDictionary<TKey, TValue> table, IEnumerable<TKey> keys, IReadOnlyList<KeyValuePair<TKey, TValue>> keyValuePairs)
        where TKey : notnull
    {
        var noted = HousekeepingFaults.Noted;
        var count = table.Count;
        try
        {
            table.ReplaceRange(keys, keyValuePairs);
        }
        catch (Exception ex) when (!IsRefusal(ex, table.Comparer, table.Count < count ? table.Keys : table.Keys.Except(keys, table.Comparer), keyValuePairs) && HousekeepingFaults.Note(ex, ObserverFaultKind.ConsumerComparison, null, noted))
        {
            throw;
        }
    }

    /// <summary>
    /// Has a table hold what another does
    /// </summary>
    internal static void ResetKeyed<TKey, TValue>(this ObservableDictionary<TKey, TValue> table, IDictionary<TKey, TValue> dictionary)
        where TKey : notnull
    {
        var noted = HousekeepingFaults.Noted;
        try
        {
            table.Reset(dictionary);
        }
        catch (Exception ex) when (!IsRefusal(ex, table.Comparer, [], dictionary) && HousekeepingFaults.Note(ex, ObserverFaultKind.ConsumerComparison, null, noted))
        {
            throw;
        }
    }

    /// <summary>
    /// Has a table hold what another does
    /// </summary>
    internal static void ResetKeyed<TKey, TValue>(this ObservableConcurrentDictionary<TKey, TValue> table, IDictionary<TKey, TValue> dictionary)
        where TKey : notnull
    {
        var noted = HousekeepingFaults.Noted;
        try
        {
            table.Reset(dictionary);
        }
        catch (Exception ex) when (!IsRefusal(ex, table.Comparer, [], dictionary) && HousekeepingFaults.Note(ex, ObserverFaultKind.ConsumerComparison, null, noted))
        {
            throw;
        }
    }

    /// <summary>
    /// Sets what is kept by a key
    /// </summary>
    internal static void SetKeyed<TKey, TValue>(this Dictionary<TKey, TValue> table, TKey key, TValue value)
        where TKey : notnull
    {
        var noted = HousekeepingFaults.Noted;
        try
        {
            table[key] = value;
        }
        catch (Exception ex) when (HousekeepingFaults.Note(ex, ObserverFaultKind.ConsumerComparison, null, noted))
        {
            throw;
        }
    }

    /// <summary>
    /// Sets what is kept by a key
    /// </summary>
    internal static void SetKeyed<TKey, TValue>(this ObservableDictionary<TKey, TValue> table, TKey key, TValue value)
        where TKey : notnull
    {
        var noted = HousekeepingFaults.Noted;
        try
        {
            table[key] = value;
        }
        catch (Exception ex) when (HousekeepingFaults.Note(ex, ObserverFaultKind.ConsumerComparison, null, noted))
        {
            throw;
        }
    }

    /// <summary>
    /// Finds what is kept by a key
    /// </summary>
    internal static bool TryGetKeyed<TKey, TValue>(this Dictionary<TKey, TValue> table, TKey key, [MaybeNullWhen(false)] out TValue value)
        where TKey : notnull
    {
        var noted = HousekeepingFaults.Noted;
        try
        {
            return table.TryGetValue(key, out value);
        }
        catch (Exception ex) when (HousekeepingFaults.Note(ex, ObserverFaultKind.ConsumerComparison, null, noted))
        {
            throw;
        }
    }

    /// <summary>
    /// Finds what is kept by a key
    /// </summary>
    internal static bool TryGetKeyed<TKey, TValue>(this NullableKeyDictionary<TKey, TValue> table, TKey key, [MaybeNullWhen(false)] out TValue value)
    {
        var noted = HousekeepingFaults.Noted;
        try
        {
            return table.TryGetValue(key, out value);
        }
        catch (Exception ex) when (HousekeepingFaults.Note(ex, ObserverFaultKind.ConsumerComparison, null, noted))
        {
            throw;
        }
    }
}