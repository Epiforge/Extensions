namespace Epiforge.Extensions.Expressions.Observable;

/// <summary>
/// Holds the one lambda observed in place of two of a caller's, built once for each pair of them and kept for as long as both are, since the observer's caches of optimized and compiled lambdas match by reference
/// </summary>
/// <remarks>
/// Where a lambda quotes another, what is built invokes that very lambda, and so holds it. Kept beside the other of the two, it would keep the one it holds, and what that captured, for as long as the other lives, which is for good for a selector in a static field. So it is kept only for as long as something observes it, and is built again for the next to observe the two after that
/// </remarks>
sealed class PairedLambdas<TFirst, TSecond, TPaired>(Func<TFirst, TSecond, (TPaired Paired, bool HoldsEither)> pair)
    where TFirst : LambdaExpression
    where TSecond : LambdaExpression
    where TPaired : LambdaExpression
{
    sealed class Pairing
    {
        internal TPaired? Kept;
        internal WeakReference<TPaired>? Observed;
    }

    readonly ConditionalWeakTable<TFirst, ConditionalWeakTable<TSecond, Pairing>> pairings = [];

    /// <summary>
    /// Yields the lambda observed in place of the two specified
    /// </summary>
    internal TPaired For(TFirst first, TSecond second)
    {
        var pairing = pairings.GetValue(first, static _ => new()).GetValue(second, static _ => new());
        if (Volatile.Read(ref pairing.Kept) is { } kept)
            return kept;
        if (Volatile.Read(ref pairing.Observed) is { } observed && observed.TryGetTarget(out var alive))
            return alive;
        var (paired, holdsEither) = pair(first, second);
        if (!holdsEither)
            return Interlocked.CompareExchange(ref pairing.Kept, paired, null) ?? paired;
        while (true)
        {
            var current = Volatile.Read(ref pairing.Observed);
            if (current is not null && current.TryGetTarget(out var published))
                return published;
            if (ReferenceEquals(Interlocked.CompareExchange(ref pairing.Observed, new(paired), current), current))
                return paired;
        }
    }
}
