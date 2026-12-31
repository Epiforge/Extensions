namespace Epiforge.Extensions.Expressions.Observable;

enum SourceNotificationKind
{
    CollectionChanged,
    DictionaryChanged,
    PropertyChanged
}

class SourceNotificationAttachment
{
    internal SourceNotificationAttachment(Action<object?, EventArgs>? handler, ObservableExpression? node)
    {
        Handler = handler;
        Node = node;
    }

    internal Action<object?, EventArgs>? Handler;
    /// <summary>
    /// The node whose handler this is, for what the handler throws to be reported naming the observation it serves; let go of with the handler, since the first attachment is kept for as long as any other listens and would otherwise keep what the node last held and what its lambda captured
    /// </summary>
    internal ObservableExpression? Node;
    internal volatile bool IsRemoved;
    internal volatile SourceNotificationAttachment? Next;
    internal SourceNotificationOwner? Owner;
    internal SourceNotificationAttachment? Previous;
}

/// <summary>
/// The first attachment to one event of one source object, which is also what is registered with that event, so that however many nodes are interested every one of them reacts within a single propagation and no consumer sees a value composed of inputs which were never simultaneously current
/// </summary>
/// <remarks>
/// The registration is made when this is constructed and released only when the last attachment goes, and is never exchanged for another: .NET captures an event's invocation list when it raises, so swapping a registration while a dispatch is in flight would let two handlers run in separate propagations, which is the defect this exists to prevent. That is why this remains the owner of the list after its own handler is detached, as a removed attachment the walk skips.
/// </remarks>
sealed class SourceNotificationOwner :
    SourceNotificationAttachment
{
    internal SourceNotificationOwner(object source, SourceNotificationKind kind, Action<object?, EventArgs> handler, ObservableExpression node) :
        base(handler, node)
    {
        this.kind = kind;
        this.source = source;
        observer = node.Observer;
        Owner = this;
        last = this;
        Live = 1;
    }

    /// <summary>
    /// Adds the handler to the source's event, reporting what the source throws if it refuses, and yields whether it didn't
    /// </summary>
    internal bool Register()
    {
        try
        {
            switch (kind)
            {
                case SourceNotificationKind.DictionaryChanged:
                    ((INotifyDictionaryChanged)source).DictionaryChanged += SourceDictionaryChanged;
                    break;
                case SourceNotificationKind.CollectionChanged:
                    ((INotifyCollectionChanged)source).CollectionChanged += SourceCollectionChanged;
                    break;
                default:
                    ((INotifyPropertyChanged)source).PropertyChanged += SourcePropertyChanged;
                    break;
            }
            RefusedAt = 0;
            return true;
        }
        catch (Exception ex)
        {
            observer.Report(ex, ObserverFaultKind.EventAccessor, source);
            return false;
        }
    }

    /// <summary>
    /// Has whoever reads the source see what it announced while nobody heard it
    /// </summary>
    internal void CatchUp() =>
        NotifyAttachments(source, kind switch
        {
            SourceNotificationKind.DictionaryChanged => new NotifyDictionaryChangedEventArgs<object?, object?>(NotifyDictionaryChangedAction.Reset),
            SourceNotificationKind.CollectionChanged => new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Reset),
            _ => new PropertyChangedEventArgs(null)
        });

    readonly SourceNotificationKind kind;
    SourceNotificationAttachment last;
    readonly object source;
    /// <summary>
    /// The observer every attachment is of
    /// </summary>
    readonly ExpressionObserver observer;

    internal int Live;

    /// <summary>
    /// Which of all refusals was the last of the source, or zero if it lets this hear it
    /// </summary>
    internal int RefusedAt;

    internal (object Source, SourceNotificationKind Kind) Key =>
        (source, kind);

    /// <remarks>
    /// The registry calls this only while holding its own lock, which is what makes the list safe to mutate without one of its own
    /// </remarks>
    internal void Attach(SourceNotificationAttachment attachment)
    {
        attachment.Owner = this;
        attachment.Previous = last;
        last.Next = attachment;
        last = attachment;
        ++Live;
    }

    /// <remarks>
    /// The registry calls this only while holding its own lock, which is what makes the list safe to mutate without one of its own. The owner is never unlinked, because the walk begins at it
    /// </remarks>
    internal void Detach(SourceNotificationAttachment attachment)
    {
        if (attachment.IsRemoved)
            return;
        attachment.IsRemoved = true;
        attachment.Node?.Refused?.Remove(this);
        attachment.Handler = null;
        attachment.Node = null;
        --Live;
        if (ReferenceEquals(attachment, this))
            return;
        if (attachment.Previous is { } previous)
            previous.Next = attachment.Next;
        if (attachment.Next is { } following)
            following.Previous = attachment.Previous;
        else
            last = attachment.Previous!;
        attachment.Previous = null;
    }

    /// <remarks>
    /// What a handler throws is reported, and the handlers after it are still called
    /// </remarks>
    void NotifyAttachments(object? sender, EventArgs e)
    {
        using var propagation = new PropagationScope(source);
        SourceNotificationAttachment? current = this;
        while (current is not null)
        {
            var following = current.Next;
            if (!current.IsRemoved && current.Handler is { } handler && current.Node is { } node)
                try
                {
                    handler(sender, e);
                }
                catch (Exception ex)
                {
                    node.ReportHousekeeping(ex);
                }
            current = following;
        }
    }

    internal void Unregister()
    {
        try
        {
            switch (kind)
            {
                case SourceNotificationKind.DictionaryChanged:
                    ((INotifyDictionaryChanged)source).DictionaryChanged -= SourceDictionaryChanged;
                    break;
                case SourceNotificationKind.CollectionChanged:
                    ((INotifyCollectionChanged)source).CollectionChanged -= SourceCollectionChanged;
                    break;
                default:
                    ((INotifyPropertyChanged)source).PropertyChanged -= SourcePropertyChanged;
                    break;
            }
        }
        catch (Exception ex)
        {
            observer.Report(ex, ObserverFaultKind.EventAccessor, source);
        }
    }

    void SourceCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e) =>
        NotifyAttachments(sender, e);

    void SourceDictionaryChanged(object? sender, NotifyDictionaryChangedEventArgs<object?, object?> e) =>
        NotifyAttachments(sender, e);

    internal void SourcePropertyChanged(object? sender, PropertyChangedEventArgs e) =>
        NotifyAttachments(sender, e);
}

sealed class SourceNotificationRegistry
{
    sealed class KeyComparer :
        IEqualityComparer<(object Source, SourceNotificationKind Kind)>
    {
        internal static readonly KeyComparer Default = new();

        public bool Equals((object Source, SourceNotificationKind Kind) x, (object Source, SourceNotificationKind Kind) y) =>
            ReferenceEquals(x.Source, y.Source) && x.Kind == y.Kind;

        public int GetHashCode((object Source, SourceNotificationKind Kind) obj) =>
            HashCode.Combine(RuntimeHelpers.GetHashCode(obj.Source), obj.Kind);
    }

#if IS_NET_9_0_OR_GREATER
    readonly Lock ownersAccess = new();
#else
    readonly object ownersAccess = new();
#endif
    readonly Dictionary<(object Source, SourceNotificationKind Kind), SourceNotificationOwner> owners = new(KeyComparer.Default);
    /// <summary>
    /// How many sources don't let this hear them
    /// </summary>
    int refused;

    /// <summary>
    /// How often sources refused to be heard, by which one which did before is told from one which just did
    /// </summary>
    internal int Refusals { get; private set; }

    /// <summary>
    /// Asks the sources again which a node or those beneath it read and which refused to be heard before, and has all who read one catch up which no longer refuses
    /// </summary>
    /// <param name="node">The node</param>
    /// <param name="refusals">How many refusals there were before</param>
    internal void AskAgain(ObservableExpression node, int refusals)
    {
        if (refusals == 0 || refused == 0)
            return;
        var nodes = node.WithOperands();
        var asked = new HashSet<SourceNotificationOwner>();
        lock (ownersAccess)
        {
            foreach (var one in nodes)
                foreach (var owner in one.Refused ?? [])
                    if (owner.RefusedAt > 0 && owner.RefusedAt <= refusals)
                        asked.Add(owner);
            asked.RemoveWhere(owner => !Ask(owner));
        }
        foreach (var owner in asked)
            owner.CatchUp();
    }

    /// <remarks>
    /// A source which refused may have taken the handler all the same, so that is removed first
    /// </remarks>
    bool Ask(SourceNotificationOwner owner)
    {
        if (owner.RefusedAt > 0)
        {
            --refused;
            owner.Unregister();
        }
        if (owner.Register())
            return true;
        owner.RefusedAt = ++Refusals;
        ++refused;
        return false;
    }

    /// <summary>
    /// Attaches a node to an object's notifications of a kind, and asks the object again if it refused before, unless that was what the node reads it by
    /// </summary>
    internal SourceNotificationAttachment? Attach(object source, SourceNotificationKind kind, Action<object?, EventArgs> handler, ObservableExpression node)
    {
        var attachment = Attach(source, kind, handler, node, out var asked);
        asked?.CatchUp();
        return attachment;
    }

    /// <summary>
    /// Attaches a node, leaving it to the caller to have those who read an object catch up which was asked again, for one which holds a lock that they or the app's handlers may wait for
    /// </summary>
    internal SourceNotificationAttachment? Attach(object source, SourceNotificationKind kind, Action<object?, EventArgs> handler, ObservableExpression node, out SourceNotificationOwner? asked)
    {
        SourceNotificationAttachment attachment;
        asked = null;
        lock (ownersAccess)
        {
            var key = (source, kind);
            owners.TryGetValue(key, out var owner);
            if (owner is null)
            {
                owner = new SourceNotificationOwner(source, kind, handler, node);
                Ask(owner);
                owners.Add(key, owner);
                attachment = owner;
            }
            else
            {
                if (owner.RefusedAt > 0 && !node.WithOperands().Any(one => one.Refused?.Contains(owner) is true))
                    asked = owner;
                attachment = new SourceNotificationAttachment(handler, node);
                owner.Attach(attachment);
                if (asked is not null && !Ask(asked))
                    asked = null;
            }
            if (owner.RefusedAt > 0)
                (node.Refused ??= []).Add(owner);
        }
        Interlocked.MemoryBarrier();
        return attachment;
    }

    internal void Detach(SourceNotificationAttachment? attachment)
    {
        if (attachment?.Owner is not { } owner)
            return;
        lock (ownersAccess)
            DetachWithAccess(owner, attachment);
    }

    void DetachWithAccess(SourceNotificationOwner owner, SourceNotificationAttachment attachment)
    {
        owner.Detach(attachment);
        if (owner.Live > 0)
            return;
        owners.Remove(owner.Key);
        if (owner.RefusedAt > 0)
            --refused;
        owner.Unregister();
    }
}
