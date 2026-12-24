namespace Epiforge.Extensions.Expressions.Observable.Query;

/// <summary>
/// The key-value pairs a dictionary query held as they were copied, in the shape a dictionary asks to be reset to, which compares no keys and so looks none up, leaving that dictionary's comparer the only one to tell the keys apart
/// </summary>
sealed class HeldPairs<TKey, TValue>(int capacity) :
    List<KeyValuePair<TKey, TValue>>(capacity),
    IDictionary<TKey, TValue>
    where TKey : notnull
{
    TValue IDictionary<TKey, TValue>.this[TKey key]
    {
        get => throw new NotSupportedException();
        set => throw new NotSupportedException();
    }

    ICollection<TKey> IDictionary<TKey, TValue>.Keys =>
        [.. this.Select(keyValuePair => keyValuePair.Key)];

    ICollection<TValue> IDictionary<TKey, TValue>.Values =>
        [.. this.Select(keyValuePair => keyValuePair.Value)];

    void IDictionary<TKey, TValue>.Add(TKey key, TValue value) =>
        throw new NotSupportedException();

    bool IDictionary<TKey, TValue>.ContainsKey(TKey key) =>
        throw new NotSupportedException();

    bool IDictionary<TKey, TValue>.Remove(TKey key) =>
        throw new NotSupportedException();

    bool IDictionary<TKey, TValue>.TryGetValue(TKey key, out TValue value) =>
        throw new NotSupportedException();
}
