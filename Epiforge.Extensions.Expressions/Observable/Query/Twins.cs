namespace Epiforge.Extensions.Expressions.Observable.Query;

/// <summary>
/// The queries of an observer which may stand for equal ones, by what makes them equal
/// </summary>
/// <remarks>
/// While this thread tells of a change, a query may not have heard yet what a new one would show already. One which was made after that telling began has read what changed, and has heard of whatever was told since, so it may stand for others even then. So may an older one, if neither it nor anything it is built on or follows hears whoever is telling (<see cref="Followers" />).
/// </remarks>
/// <param name="isKnownWhenTold">Whether each telling is known, as it isn't by the graph, so that queries are shared while one is under way</param>
sealed class Twins(bool isKnownWhenTold)
{
    readonly Dictionary<string, bool[]> directions = [];
    readonly Dictionary<object, Likeness> likenesses = new(ReferenceEqualityComparer.Instance);
    readonly Dictionary<Likeness, Pair> queries = [];

    /// <summary>
    /// Adds a query which its maker uses, and yields the one to use, which is another if somebody was faster. One which was there and may not be used while a change is told keeps its place, and the new one is found beside it for as long as that is so.
    /// </summary>
    /// <param name="likeness">What makes another equal to it</param>
    /// <param name="query">The query</param>
    /// <param name="birth">When it was made</param>
    internal Query<T> Add<T>(Likeness likeness, Query<T> query, long birth)
    {
        Query<T>? twin;
        lock (queries)
        {
            twin = Find<T>(likeness);
            if (twin is null)
            {
                queries.TryGetValue(likeness, out var pair);
                var isBeside = pair.Settled.Query is Query<T> { IsReleased: false };
                if ((isBeside ? pair.Newest : pair.Settled).Query is { } before)
                    likenesses.Remove(before);
                queries[likeness] = isBeside ? pair with { Newest = new(query, birth) } : pair with { Settled = new(query, birth) };
                likenesses.Add(query, likeness);
            }
        }
        if (twin is null)
            return query;
        query.LetGo();
        return twin;
    }

    /// <summary>
    /// Has each query made from now on be a new one, since a chain of changes without end kept those there are from following
    /// </summary>
    internal void Clear()
    {
        lock (queries)
        {
            likenesses.Clear();
            queries.Clear();
        }
    }

    /// <summary>
    /// Yields one array for all orderings by several keys which have the same directions
    /// </summary>
    internal bool[] DirectionsLike(bool[] areDescending)
    {
        var text = string.Concat(areDescending.Select(isDescending => isDescending ? '-' : '+'));
        lock (directions)
            return directions.TryGetValue(text, out var known) ? known : directions[text] = areDescending;
    }

    /// <summary>
    /// Finds the query which stands for equal ones and uses it, unless there is none or it might show something else than a new one
    /// </summary>
    internal Query<T>? Find<T>(Likeness likeness)
    {
        var chain = Chain.Current;
        var isQuiet = chain is { Changes: 0, IsTelling: false };
        if (!isQuiet && (!isKnownWhenTold || !chain.IsTelling))
            return null;
        lock (queries)
        {
            if (!queries.TryGetValue(likeness, out var pair))
                return null;
            foreach (var (known, birth) in new ReadOnlySpan<Born>([pair.Settled, pair.Newest]))
                if (known is Query<T> twin && (isQuiet || !twin.IsInTheMiddle && !chain.MayHaveYetToHear(twin, twin.Observer, birth)) && !twin.Observer.Hearings.MayHaveMissed(twin) && twin.TryUse())
                    return twin;
            return null;
        }
    }

    /// <summary>
    /// Uses the query which stands for equal ones, or makes it
    /// </summary>
    /// <param name="likeness">What makes another equal to it</param>
    /// <param name="make">Makes a query which its maker uses</param>
    internal Query<T> One<T>(Likeness likeness, Func<Query<T>> make)
    {
        if (Find<T>(likeness) is { } twin)
            return twin;
        var birth = Chain.NextBirth();
        return Add(likeness, make(), birth);
    }

    /// <summary>
    /// Forgets a query which was let go of or keeps an old value beside an equal one, unless another took its place already, and has the one found beside it take it
    /// </summary>
    internal void Forget(object query)
    {
        lock (queries)
        {
            if (!likenesses.Remove(query, out var likeness))
                return;
            var pair = queries[likeness];
            if (pair.Newest.Query == query)
                queries[likeness] = pair with { Newest = default };
            else if (pair.Newest.Query is null)
                queries.Remove(likeness);
            else
                queries[likeness] = new(pair.Newest, default);
        }
    }

    readonly record struct Born(object? Query, long Birth);

    readonly record struct Pair(Born Settled, Born Newest);
}
