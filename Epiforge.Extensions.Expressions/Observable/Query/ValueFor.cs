namespace Epiforge.Extensions.Expressions.Observable.Query;

/// <summary>
/// The value of a key, looked up again after each change
/// </summary>
sealed class ValueFor<TKey, TValue>(Query<KeyValuePair<TKey, TValue>> over, IIndex<TKey, KeyValuePair<TKey, TValue>> index, TKey key, bool isDefaultFine) :
    Whole<KeyValuePair<TKey, TValue>, TValue>(over)
{
    Subject<KeyValuePair<TKey, TValue>>? from;
    bool isFromTheSame;
    readonly Exception? ifNone = isDefaultFine ? null : new KeyNotFoundException($"The given key '{key}' was not present in the dictionary");

    protected override bool IsFromTheSame =>
        isFromTheSame;

    protected override Exception? Evaluate(out TValue value)
    {
        var found = index.Find(key);
        (var before, from) = (from, found?.Root);
        isFromTheSame = from is not null && ReferenceEquals(before, from);
        value = found is null ? default! : found.Root.Element.Value;
        return found is null ? ifNone : null;
    }
}
