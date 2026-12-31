namespace Epiforge.Extensions.Expressions.Observable.Query;

/// <summary>
/// What a thread reads, and what followed from what those readings changed themselves, in whichever queries
/// </summary>
sealed class Chain
{
    [ThreadStatic]
    static Chain? current;

    /// <summary>
    /// That of this thread
    /// </summary>
    internal static Chain Current =>
        current ??= new();

    static long births = 1;

    Action? ended;
    object? mark;

    /// <summary>
    /// How many changes this thread is taking, while which a query may not have heard yet what another shows
    /// </summary>
    internal int Changes { get; set; }

    /// <summary>
    /// The query which reads a lambda, if one does
    /// </summary>
    internal ICaller? Caller { get; set; }

    /// <summary>
    /// How many changes this thread heard of from outside and is still telling of
    /// </summary>
    internal int Entered { get; set; }

    /// <summary>
    /// How many readings, each of which changed what the next one reads, led to what is read now
    /// </summary>
    internal int Depth { get; set; }

    internal bool IsTelling =>
        tellingNow > 0;

    int tellingNow;

    /// <summary>
    /// The tellings under way, each inside the one before it, and after them those which are kept for the next
    /// </summary>
    readonly List<Telling> tellings = [];

    /// <summary>
    /// Tells this chain from the one before
    /// </summary>
    internal object Mark =>
        mark ??= new();

    /// <summary>
    /// Counts one more query, before it reads anything
    /// </summary>
    internal static long NextBirth() =>
        Interlocked.Increment(ref births);

    /// <summary>
    /// Begins to tell several of one change, some of whom don't know of it yet when others do
    /// </summary>
    /// <param name="teller">Who tells, or <c>null</c> if others may hear the same by another way</param>
    internal Told BeginTelling(IFollowed? teller)
    {
        if (tellingNow == tellings.Count)
            tellings.Add(new());
        var telling = tellings[tellingNow++];
        (telling.Births, telling.Teller) = (Volatile.Read(ref births), teller);
        return new(this);
    }

    /// <summary>
    /// Whether a query may have yet to hear of what this thread is telling, itself or through what it is built on or follows
    /// </summary>
    /// <param name="query">The query</param>
    /// <param name="observer">The observer it belongs to</param>
    /// <param name="birth">When it was made; it read what was told before that</param>
    internal bool MayHaveYetToHear(object query, CollectionObserver observer, long birth)
    {
        for (var i = tellingNow - 1; i >= 0 && tellings[i].Births >= birth; --i)
            if (tellings[i].Teller is not { } teller || tellings[i].FollowersOf(teller, observer).Contain(query))
                return true;
        return false;
    }

    /// <summary>
    /// Runs as something changes which queries follow, and begins another chain unless a reading changed it
    /// </summary>
    internal void Begin()
    {
        if (Caller is null)
            (mark, Depth) = (null, 0);
    }

    /// <summary>
    /// Whether what changed is to be read again by all, which it is unless a reading changed it and the chain is to end: then only by those which called for no others, since it can't come back through them
    /// </summary>
    internal bool GoesOn() =>
        Caller?.MayCall() ?? true;

    /// <summary>
    /// Ends one of the changes this thread is telling of
    /// </summary>
    internal void Leave()
    {
        if (--Entered > 0 || ended is not { } acts)
            return;
        ended = null;
        acts();
    }

    /// <summary>
    /// Has something done once this thread has told of all it changes
    /// </summary>
    internal void WhenEnded(Action act)
    {
        if (Entered == 0)
            act();
        else
            ended += act;
    }

    /// <summary>
    /// A telling, which ends as this is disposed of
    /// </summary>
    internal readonly struct Told(Chain chain) :
        IDisposable
    {
        public void Dispose()
        {
            var telling = chain.tellings[--chain.tellingNow];
            telling.End();
        }
    }

    sealed class Telling
    {
        /// <summary>
        /// How many queries had been made when it began
        /// </summary>
        internal long Births { get; set; }

        Followers? followers;
        bool isWalked;

        internal void End()
        {
            Teller = null;
            if (!isWalked)
                return;
            isWalked = false;
            if (!followers!.Clear())
                followers = null;
        }

        internal Followers FollowersOf(IFollowed teller, CollectionObserver observer)
        {
            followers ??= new();
            if (!isWalked)
            {
                isWalked = true;
                followers.Add(teller);
            }
            if (teller is Hearing { Source: var source })
                followers.AddThoseWhoHear(source, observer);
            return followers;
        }

        internal IFollowed? Teller { get; set; }
    }
}

/// <summary>
/// A query which reads a lambda
/// </summary>
interface ICaller
{
    /// <summary>
    /// Counts the reading under way as one which calls for others, and yields whether it still may
    /// </summary>
    bool MayCall();
}
