namespace Epiforge.Extensions.Expressions.Observable.Query;

/// <summary>
/// An element of a list or a node which reads it, after either of which further nodes can hang
/// </summary>
abstract class Link<T>
{
    internal Run<T>? Block;

    /// <summary>
    /// Where it stands in its block, or stood when last told; only the block can say which
    /// </summary>
    internal int Index;

    internal bool IsChosen;

    /// <summary>
    /// Whether this stands for an element there would be but for an exception, which queries by key leave out
    /// </summary>
    internal virtual bool IsMissing =>
        false;

    internal Placed<T>? Next;

    internal abstract Subject<T> Root { get; }

    /// <summary>
    /// Yields which of two stands first in the query they both belong to
    /// </summary>
    internal int ComparePlaceTo(Link<T> other) =>
        Block is { } block && block == other.Block ? block.IndexOf(this).CompareTo(block.IndexOf(other)) : (Block?.Number ?? -1).CompareTo(other.Block?.Number ?? -1);
}

/// <summary>
/// An element in one place of a list, which is heard once however many queries read it
/// </summary>
/// <remarks>
/// The nodes which read it hang on it in a chain, each after the one it was taken from, so that a query hears before those over it.
/// A node which leaves keeps what follows it, so that whoever walks the chain meanwhile finds the way on.
/// Once somebody has to walk far for a node, a <see cref="Crowd{T}" /> keeps which stands before each, until few are left.
/// </remarks>
class Subject<T>(T element) :
    Link<T>,
    IPassesOn,
    IHears
{
    /// <summary>
    /// How many nodes are looked at for one before a crowd is kept
    /// </summary>
    internal const int MostWalked = 128;

    static readonly ConditionalWeakTable<Subject<T>, Crowd<T>> crowds = new();

    internal readonly T Element = element;

    /// <summary>
    /// Through which it is heard, of whichever observer began to
    /// </summary>
    Hearings? hearings;

    bool isCrowded;

    /// <summary>
    /// Whether the element threw when this wanted to hear it, so that whoever comes next has it asked again
    /// </summary>
    bool isRefused;

    INotifyPropertyChanged? Notifier =>
        typeof(T).IsValueType ? null : Element as INotifyPropertyChanged;

    bool IsListening
    {
        get
        {
            if (isCrowded)
                return CrowdNow().IsListening;
            var steps = 0;
            for (var node = Next; node is not null; node = node.Next)
                if (node.Listens)
                    return true;
                else if (++steps > MostWalked)
                    return CrowdNow().IsListening;
            return false;
        }
    }

    internal sealed override Subject<T> Root =>
        this;

    /// <summary>
    /// Hangs a node behind another, and begins to listen if it is the first which needs that
    /// </summary>
    /// <remarks>
    /// Other threads may hang or remove nodes too while a query is made or let go of, but never during a change, which is why that takes no lock, unless queries of two gates may hang nodes here.
    /// </remarks>
    internal void Add(Placed<T> node, Link<T> after, CollectionObserver observer, bool mayMeetOthers)
    {
        bool isFirst;
        if (mayMeetOthers || isCrowded || Gate.HaveMet)
            lock (this)
                isFirst = Hang(node, after);
        else
            isFirst = Hang(node, after);
        var wasRefused = isRefused;
        if (isFirst || wasRefused)
            Listen(true, observer);
        if (wasRefused && !isRefused)
            Tell(null, node);
    }

    void IFollowed.AddFollowersTo(Followers followers)
    {
        lock (this)
            for (var node = Next; node is not null; node = node.Next)
                if (node.Listens)
                    followers.Add(node.Keeper);
    }

    void IHears.Hear(object? sender, EventArgs e)
    {
        isRefused = false;
        Tell(((PropertyChangedEventArgs)e).PropertyName, null);
    }

    /// <summary>
    /// Has all nodes hear of a property, or of any if there is no name
    /// </summary>
    /// <param name="propertyName">The name</param>
    /// <param name="newcomer">One which has just read the element and needn't</param>
    void Tell(string? propertyName, Placed<T>? newcomer)
    {
        if (Next is not { } first)
            return;
        var gate = first.Gate;
        using var change = gate.Enter();
        for (var node = Next; node is not null; node = node.Next)
        {
            if (node == newcomer)
                continue;
            using var entered = Gate.HaveMet ? node.Gate.EnterFrom(gate) : default;
            node.Hear(propertyName);
        }
    }

    bool Hang(Placed<T> node, Link<T> after)
    {
        if (after is Placed<T> { HasLeft: true })
            after = this;
        var isFirst = node.Listens && !IsListening;
        node.Next = after.Next;
        after.Next = node;
        if (isCrowded)
            CrowdNow().Add(node, after);
        return isFirst;
    }

    /// <summary>
    /// Yields the crowd which is kept from now on
    /// </summary>
    Crowd<T> CrowdNow()
    {
        isCrowded = true;
        return crowds.GetValue(this, static subject => new(subject));
    }

    void Listen(bool isBeginning, CollectionObserver observer)
    {
        if (Notifier is not { } notifier)
            return;
        if (!isBeginning || isRefused)
            hearings?.End(this, notifier, HearingKind.Properties);
        isRefused = isBeginning && !(hearings ??= observer.Hearings).Begin(this, notifier, HearingKind.Properties);
    }

    internal void Remove(Placed<T> node, CollectionObserver observer, bool mayMeetOthers)
    {
        bool wasLast;
        if (mayMeetOthers || isCrowded || Gate.HaveMet)
            lock (this)
                wasLast = Unhang(node);
        else
            wasLast = Unhang(node);
        if (wasLast && Notifier is not null)
            Listen(false, observer);
    }

    /// <summary>
    /// Finds the nodes of a query without a look at all others
    /// </summary>
    internal Few<Placed<T>> NodesOf(object query)
    {
        lock (this)
            return CrowdNow().Of(query);
    }

    bool Unhang(Placed<T> node)
    {
        Link<T> before = this;
        for (var steps = 0; before.Next != node; before = before.Next!)
            if (isCrowded || ++steps > MostWalked)
            {
                before = CrowdNow().Before(node);
                break;
            }
        before.Next = node.Next;
        if (isCrowded)
        {
            var crowd = CrowdNow();
            crowd.Remove(node);
            if (crowd.Count <= MostWalked / 2)
                isCrowded = !crowds.Remove(this);
        }
        return node.Listens && !IsListening;
    }
}
