namespace Epiforge.Extensions.Expressions.Observable.Query;

/// <summary>
/// Lets go of queries kept by something the consumer owns, whose hashing or equality runs as the query is found
/// </summary>
static class CachedQueries
{
    /// <summary>
    /// Removes the query kept by a key, noting what the code of the consumer's the key runs throws as a comparison's
    /// </summary>
    internal static void RemoveKeptBy<TKey, TQuery>(this IDictionary<TKey, TQuery> cache, TKey key)
    {
        var noted = HousekeepingFaults.Noted;
        try
        {
            cache.Remove(key);
        }
        catch (Exception ex) when (HousekeepingFaults.Note(ex, ObserverFaultKind.ConsumerComparison, null, noted))
        {
        }
    }
}