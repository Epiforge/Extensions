namespace Epiforge.Extensions.Expressions.Observable.Query;

/// <summary>
/// The queries which may have yet to hear of what somebody tells: those which hear it, and whatever follows or is built on them, at any depth
/// </summary>
/// <remarks>
/// They are looked for only when somebody asks for a query which is older than the telling, once for each telling and no further than it takes to come upon that query. No element is looked at, only queries. The next telling uses the same memory.
/// </remarks>
sealed class Followers
{
    /// <summary>
    /// For how many the memory is kept in any case
    /// </summary>
    const int fewestKept = 16384;

    /// <summary>
    /// After how many tellings in a row with fewer the memory for more is let go of
    /// </summary>
    const int mostTimesFew = 64;

    readonly HashSet<CollectionObserver> asked = [];
    readonly HashSet<object> found = new(ReferenceEqualityComparer.Instance);
    readonly Stack<IFollowed> left = new();

    int timesFew;

    internal void Add(object one)
    {
        if (one is IPassesOn passing)
            passing.AddFollowersTo(this);
        else if (one is IFollowed query && found.Add(query))
            left.Push(query);
    }

    /// <summary>
    /// Adds those of the engine's own who have a handler on an event
    /// </summary>
    internal void AddOf(Delegate? handlers)
    {
        if (handlers is null)
            return;
#if NET9_0_OR_GREATER
        foreach (var handler in Delegate.EnumerateInvocationList(handlers))
#else
        foreach (var handler in handlers.GetInvocationList())
#endif
            if (handler.Target is { } target)
                Add(target);
    }

    /// <summary>
    /// Adds those who hear an object in an observer, or in others it reads queries of
    /// </summary>
    internal void AddThoseWhoHear(object source, CollectionObserver observer)
    {
        if (!asked.Add(observer))
            return;
        observer.Hearings.AddThoseWhoHear(source, this);
        foreach (var one in observer.OthersRead)
            if (one.TryGetTarget(out var other))
                AddThoseWhoHear(source, other);
    }

    /// <summary>
    /// Forgets them all, and yields whether this may be used again rather than hold much more memory than the last tellings had use for
    /// </summary>
    internal bool Clear()
    {
        timesFew = found.Count > fewestKept ? 0 : timesFew + 1;
        if (timesFew > mostTimesFew && found.EnsureCapacity(0) > 2 * fewestKept)
            return false;
        asked.Clear();
        found.Clear();
        left.Clear();
        return true;
    }

    internal bool Contain(object query)
    {
        while (!found.Contains(query))
            if (left.TryPop(out var next))
                next.AddFollowersTo(this);
            else
                return false;
        return true;
    }
}

/// <summary>
/// Is heard or built on by others
/// </summary>
interface IFollowed
{
    /// <summary>
    /// Adds those who hear this or are built on it directly
    /// </summary>
    void AddFollowersTo(Followers followers);
}

/// <summary>
/// Is no query, but hears for some
/// </summary>
interface IPassesOn :
    IFollowed;
