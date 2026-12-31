namespace Epiforge.Extensions.Expressions.Observable.Query;

/// <summary>
/// The app's objects which the queries of an observer hear, each once however many want to
/// </summary>
sealed class Hearings(CollectionObserver observer)
{
    readonly Register contents = new();
    readonly Register entries = new();
    readonly Register properties = new();

    /// <summary>
    /// Has somebody hear an object from now on, and yields whether it let them
    /// </summary>
    /// <remarks>
    /// Others find the handler only once it is there. Whoever comes before that adds one as well rather than wait for the app's code on another thread, and removes it again if the other was faster.
    /// An object which refused may have added the handler all the same, so that one is removed as well, but nobody else relies on it. Once the object takes a handler, those it refused hear it too, and read it again for what they missed.
    /// </remarks>
    /// <param name="hearer">Who is to hear it</param>
    /// <param name="source">The object</param>
    /// <param name="kind">Which of its events</param>
    /// <param name="isThrown">Whether what the object throws goes to the caller, who then hears nothing</param>
    internal bool Begin(IHears hearer, object source, HearingKind kind, bool isThrown = false)
    {
        source = Announcer(source);
        var those = Of(kind);
        lock (those)
            if (those.Heard.TryGetValue(source, out var known))
            {
                known.Add(hearer);
                return true;
            }
        var own = new Hearing(observer, source, kind, hearer);
        bool isListening;
        try
        {
            isListening = own.Listen(true, isThrown);
        }
        catch
        {
            own.Listen(false);
            throw;
        }
        if (!isListening)
        {
            lock (those)
                those.Refuse(hearer, own);
            return false;
        }
        List<(IHears Hearer, Hearing Refused)>? others;
        bool isFaster;
        lock (those)
        {
            isFaster = !those.Heard.TryAdd(source, own);
            var heard = those.Heard[source];
            if (isFaster)
                heard.Add(hearer);
            others = those.TakeRefused(source);
            foreach (var (other, _) in others ?? [])
                heard.Add(other);
        }
        if (isFaster)
            own.Listen(false);
        foreach (var (_, refused) in others ?? [])
            refused.Listen(false);
        if (others is null)
            return true;
        using var telling = Chain.Current.BeginTelling(null);
        foreach (var (other, _) in others)
            other.Hear(source, kind == HearingKind.Properties ? new PropertyChangedEventArgs(null) : EventArgs.Empty);
        return true;
    }

    static object Announcer(object source) =>
        source is IAnnouncedBy handing ? handing.Announcer : source;

    /// <summary>
    /// Adds all here who hear an object, whichever of its events
    /// </summary>
    internal void AddThoseWhoHear(object source, Followers followers)
    {
        foreach (var those in (ReadOnlySpan<Register>)[contents, entries, properties])
        {
            Hearing? known;
            lock (those)
                those.Heard.TryGetValue(source, out known);
            if (known is not null)
                followers.Add(known);
        }
    }

    /// <summary>
    /// Whether a query, or anything it is built on or follows, at any depth, reads an object which refused to be heard, so that it may show what was
    /// </summary>
    internal bool MayHaveMissed(object query)
    {
        Followers? followers = null;
        foreach (var those in (ReadOnlySpan<Register>)[contents, entries, properties])
            if (those.HasRefused)
                lock (those)
                    those.AddRefused(followers ??= new());
        return followers?.Contain(query) is true;
    }

    /// <summary>
    /// Has somebody no longer hear an object
    /// </summary>
    internal void End(IHears hearer, object source, HearingKind kind)
    {
        source = Announcer(source);
        Hearing? known;
        var those = Of(kind);
        lock (those)
        {
            known = those.TakeRefused(hearer, source);
            if (known is null)
            {
                if (!those.Heard.TryGetValue(source, out known) || !known.Remove(hearer))
                    return;
                those.Heard.Remove(source);
            }
        }
        Discards.LetGo(known);
    }

    Register Of(HearingKind kind) =>
        kind switch
        {
            HearingKind.Contents => contents,
            HearingKind.Entries => entries,
            _ => properties
        };

    /// <summary>
    /// The objects of which one kind of event is heard
    /// </summary>
    sealed class Register
    {
        internal readonly Dictionary<object, Hearing> Heard = new(ReferenceEqualityComparer.Instance);

        /// <summary>
        /// Those which threw when somebody wanted to hear them, with who that was
        /// </summary>
        readonly Dictionary<object, Dictionary<IHears, Stack<Hearing>>> refused = new(ReferenceEqualityComparer.Instance);

        internal bool HasRefused =>
            refused.Count > 0;

        internal void AddRefused(Followers followers)
        {
            foreach (var hearers in refused.Values)
                foreach (var hearer in hearers.Keys)
                    followers.Add(hearer);
        }

        internal void Refuse(IHears hearer, Hearing hearing)
        {
            var hearers = CollectionsMarshal.GetValueRefOrAddDefault(refused, hearing.Source, out _) ??= new(ReferenceEqualityComparer.Instance);
            (CollectionsMarshal.GetValueRefOrAddDefault(hearers, hearer, out _) ??= new()).Push(hearing);
        }

        internal List<(IHears Hearer, Hearing Refused)>? TakeRefused(object source) =>
            refused.Remove(source, out var hearers) ? [.. hearers.SelectMany(static one => one.Value, static (one, hearing) => (one.Key, hearing))] : null;

        internal Hearing? TakeRefused(IHears hearer, object source)
        {
            if (refused.Count == 0 || !refused.TryGetValue(source, out var hearers) || !hearers.TryGetValue(hearer, out var those))
                return null;
            var hearing = those.Pop();
            if (those.Count == 0)
                hearers.Remove(hearer);
            if (hearers.Count == 0)
                refused.Remove(source);
            return hearing;
        }
    }
}
