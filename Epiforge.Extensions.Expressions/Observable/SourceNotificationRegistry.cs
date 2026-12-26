namespace Epiforge.Extensions.Expressions.Observable;

enum SourceNotificationKind
{
    CollectionChanged,
    DictionaryChanged,
    PropertyChanged
}

/// <summary>
/// Where a test may act as an observation is told of a change of what it reads, which nothing but a test sets
/// </summary>
static class ObservationSeams
{
    /// <summary>
    /// Done with the observation a registry is about to tell of a change, which a test uses to stand for a defect of the library in that observation
    /// </summary>
    internal static Action<object>? Notifying = null;

    /// <summary>
    /// Done with the observation announcing its evaluation and the name of the step of the announcement about to run, "changing" or "changed", which a test uses to stand for a defect of the library in that step
    /// </summary>
    internal static Action<object, string>? Announcing = null;

    /// <summary>
    /// Done with a consumer's observation being disposed of, between letting go of its node and unsubscribing from it, which a test uses to hold that moment open while another thread changes what the node reads
    /// </summary>
    internal static Action<object>? Releasing = null;

    /// <summary>
    /// Done with an observation being built, once the subexpressions it shares have pinned their inputs and before it attaches to what it reads, which a test uses to hold that moment open while another thread moves a value nothing announces
    /// </summary>
    internal static Action<object>? Attaching = null;

    /// <summary>
    /// Done with an operand a node is letting go of, between letting go of it and unsubscribing from it, which a test uses to hold that moment open while another thread changes what the operand reads
    /// </summary>
    internal static Action<object>? ReleasingOperand = null;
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
        values = node.Engine.Values;
        Owner = this;
        last = this;
        Live = 1;
    }

    /// <summary>
    /// Adds the handler to the source's event, which marks the list as heard; where the source refuses it, what it threw is noted as the accessor's and thrown, and the list stays a record of the refused object, whose attachments hear nothing until a later attachment adds the handler
    /// </summary>
    internal void Register()
    {
        var noted = HousekeepingFaults.Noted;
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
        }
        catch (Exception ex) when (HousekeepingFaults.Note(ex, ObserverFaultKind.EventAccessor, source, noted))
        {
            throw;
        }
        Refused = false;
    }

    /// <summary>
    /// Whether the source refused the handler and the list is a record of the refused object rather than a registration, in which case letting go of it removes nothing
    /// </summary>
    internal bool Refused = true;

    /// <summary>
    /// The registry's count of refusals as the source last refused the handler, by which a refusal recorded before an arrival is told from one the arrival itself met
    /// </summary>
    internal long RefusedAt;

    /// <summary>
    /// The hash code of a source of a value type, taken once as it was first attached, by which the registry finds the record without running the source's code again
    /// </summary>
    internal int Hash;

    internal object Source =>
        source;

    /// <summary>
    /// Tells every attachment listed ahead of the one specified that the source may have changed in every respect, as the handler a later attachment added is on at last, so that every node which reads the refused object is evaluated once it is heard
    /// </summary>
    internal void HeardAtLast(SourceNotificationAttachment? ahead)
    {
        EventArgs e = kind switch
        {
            SourceNotificationKind.DictionaryChanged => new NotifyDictionaryChangedEventArgs<object?, object?>(NotifyDictionaryChangedAction.Reset),
            SourceNotificationKind.CollectionChanged => new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Reset),
            _ => new PropertyChangedEventArgs(null)
        };
        NotifyAttachments(source, e, ahead);
    }

    readonly SourceNotificationKind kind;
    SourceNotificationAttachment last;
    readonly object source;
    /// <summary>
    /// The made values of the engine every attachment is of, which a change is counted against though the first attachment has let go of its node
    /// </summary>
    readonly MadeValues values;

    internal int Live;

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
    /// What a handler throws is reported naming the first observation handed to a consumer which depends on its node, and the handlers after it are still called; where no such observation depends on the node, the first such exception is thrown once every handler has been called
    /// </remarks>
    void NotifyAttachments(object? sender, EventArgs e, SourceNotificationAttachment? ahead = null)
    {
        using var unrefused = StackRoom.RefuseNothing();
        using var propagation = new PropagationScope(values);
        SourceNotificationAttachment? current = this;
        ExceptionDispatchInfo? thrown = null;
        while (current is not null && !ReferenceEquals(current, ahead))
        {
            var following = current.Next;
            if (!current.IsRemoved && current.Handler is { } handler && current.Node is { } node)
                try
                {
                    ObservationSeams.Notifying?.Invoke(node);
                    handler(sender, e);
                }
                catch (Exception ex) when (ex is not ThreadAbortException && node.ReportsHousekeeping(ex))
                {
                }
                catch (Exception ex)
                {
                    thrown ??= ExceptionDispatchInfo.Capture(ex);
                }
            current = following;
        }
        thrown?.Throw();
    }

    internal void Release()
    {
        if (!Refused)
            Unregister();
    }

    /// <summary>
    /// Gets what the first attachment which has not been let go of reports its faults through, which the registry asks only while holding its own lock and one is live
    /// </summary>
    internal IHousekeepingReporter Reading
    {
        get
        {
            SourceNotificationAttachment reading = this;
            while (reading.IsRemoved)
                reading = reading.Next!;
            return reading.Node!.LastingReporter;
        }
    }

    internal void Unregister()
    {
        var noted = HousekeepingFaults.Noted;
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
        catch (Exception ex) when (HousekeepingFaults.Note(ex, ObserverFaultKind.EventAccessor, source, noted))
        {
            throw;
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

    internal SourceNotificationRegistry(bool fences) =>
        this.fences = fences;

    /// <summary>
    /// Records that a source did not take a record's handler
    /// </summary>
    void Refuse(SourceNotificationOwner owner) =>
        owner.RefusedAt = Interlocked.Increment(ref refusals);

    /// <summary>
    /// Whether an attachment fences once it is listed, before the node reads its source, so that a change the source made visible before raising it is either heard by the attachment or read by the node; an observer used on one thread need not pay for it
    /// </summary>
    readonly bool fences;
#if IS_NET_9_0_OR_GREATER
    readonly Lock ownersAccess = new();
#else
    readonly object ownersAccess = new();
#endif
    readonly Dictionary<(object Source, SourceNotificationKind Kind), SourceNotificationOwner> owners = new(KeyComparer.Default);
    /// <summary>
    /// The records of sources of a value type, each boxing of which is another object, indexed by the hash code the source gave as it was first attached and found within that bucket by the source's own equality and what its fields hold, the hash code and the equality running there inside the evaluation attaching, so that what they throw faults that evaluation, and let go of by the record itself, so that letting go never runs the source's code; kept apart from the table, whose removal would hash the source again
    /// </summary>
    Dictionary<int, List<SourceNotificationOwner>>? valueOwners;
    /// <summary>
    /// How many refusals the registry has recorded, which marks when each record was last refused; only written under the owners' lock
    /// </summary>
    long refusals;
    /// <summary>
    /// How many records of refused objects are listed, so that trying a source again costs one read where there are none; only written under the owners' lock
    /// </summary>
    int refusedOwners;

    /// <summary>
    /// Yields a bucket of records of sources of a value type which have one hash code, listing it under that hash code as a record is first put in it, so that a bucket is listed only while it holds a record
    /// </summary>
    static List<T> Hold<T>(Dictionary<int, List<T>> buckets, int hash, List<T> bucket)
    {
        if (bucket.Count == 0)
            buckets[hash] = bucket;
        return bucket;
    }

    /// <summary>
    /// Gets the count of refusals recorded so far, which a query reads before it builds the observation of an occurrence, so that it tries again only what was refused before that occurrence arrived
    /// </summary>
    internal long RefusalMark =>
        Interlocked.Read(ref refusals);

    /// <summary>
    /// Gets whether any record of a refused object is held, so that an arrival gathers nothing to try again where none is
    /// </summary>
    internal bool HoldsRefusals =>
        Volatile.Read(ref refusedOwners) != 0;

    /// <summary>
    /// Tries again the handlers the records specified were refused before the specified mark, as an occurrence of an element arrives at an observation attached to them: where the add succeeds, the record is heard and every node reading the source is evaluated, as when a later attachment adds it; where it is refused again, that is reported for the record's node and every node reading the source is evaluated all the same, since what it announced meanwhile was heard by none. The records are those the observation is attached to, found by reference, so that no code of the source's runs to find them and no other record is visited
    /// </summary>
    internal void TryAgain(List<SourceNotificationOwner> candidates, long before)
    {
        List<(SourceNotificationOwner Owner, Exception? Refusal, IHousekeepingReporter Reading)>? tried = null;
        using (ObservedLock.Enter(ownersAccess, null, LockKind.Registry))
            foreach (var owner in candidates)
                if (owner.Refused && owner.RefusedAt <= before && owner.Live > 0)
                {
                    Exception? refusal = null;
                    var reading = owner.Reading;
                    try
                    {
                        owner.Register();
                        --refusedOwners;
                    }
                    catch (Exception ex) when (ex is not ThreadAbortException)
                    {
                        Refuse(owner);
                        refusal = ex;
                    }
                    (tried ??= []).Add((owner, refusal, reading));
                }
        if (tried is null)
            return;
        foreach (var (owner, refusal, reading) in tried)
        {
            if (refusal is not null)
                DirectSubscriptionRegistry.Report(refusal, reading);
            owner.HeardAtLast(null);
        }
    }

    /// <summary>
    /// Attaches a node to an object's notifications of a kind. Where the object refuses the handler and the refusal is reported for the node, the attachment is listed in a record of the refused object and hears nothing, and the handler is tried again as the next node attaches to the object, every node listed ahead of it being told once the handler is on; a refusal nothing takes a report of is thrown as before
    /// </summary>
    internal SourceNotificationAttachment? Attach(object source, SourceNotificationKind kind, Action<object?, EventArgs> handler, ObservableExpression node)
    {
        SourceNotificationAttachment attachment;
        SourceNotificationOwner? heardAtLast = null;
        using (ObservedLock.Enter(ownersAccess, null, LockKind.Registry))
        {
            var key = (source, kind);
            SourceNotificationOwner? owner = null;
            List<SourceNotificationOwner>? valued = null;
            var hash = 0;
            if (source is ValueType)
            {
                hash = DirectSubscriptionRegistry.IdentityOf(source);
                valueOwners ??= [];
                if (!valueOwners.TryGetValue(hash, out valued))
                    valued = [];
                foreach (var candidate in valued)
                    if (candidate.Key.Kind == kind && (ReferenceEquals(candidate.Source, source) || DirectSubscriptionRegistry.IdentityEquals(source, candidate.Source)))
                    {
                        owner = candidate;
                        break;
                    }
            }
            else
                owners.TryGetValue(key, out owner);
            if (owner is null)
            {
                owner = new SourceNotificationOwner(source, kind, handler, node);
                try
                {
                    owner.Register();
                }
                catch (Exception ex) when (ex is not ThreadAbortException && node.ReportsHousekeeping(ex))
                {
                    Refuse(owner);
                    ++refusedOwners;
                }
                if (valued is null)
                    owners.Add(key, owner);
                else
                {
                    owner.Hash = hash;
                    Hold(valueOwners!, hash, valued).Add(owner);
                }
                attachment = owner;
            }
            else
            {
                attachment = new SourceNotificationAttachment(handler, node);
                owner.Attach(attachment);
                if (owner.Refused)
                    try
                    {
                        owner.Register();
                        heardAtLast = owner;
                        --refusedOwners;
                    }
                    catch (Exception ex) when (ex is not ThreadAbortException && node.ReportsHousekeeping(ex))
                    {
                        Refuse(owner);
                        heardAtLast = owner;
                    }
                    catch
                    {
                        owner.Detach(attachment);
                        throw;
                    }
            }
        }
        if (fences)
            Interlocked.MemoryBarrier();
        heardAtLast?.HeardAtLast(attachment);
        return attachment;
    }

    internal void Detach(SourceNotificationAttachment? attachment)
    {
        if (attachment?.Owner is not { } owner)
            return;
        using (ObservedLock.Enter(ownersAccess, null, LockKind.Registry))
            DetachWithAccess(owner, attachment);
    }

    void DetachWithAccess(SourceNotificationOwner owner, SourceNotificationAttachment attachment)
    {
        owner.Detach(attachment);
        if (owner.Live > 0)
            return;
        if (owner.Source is not ValueType)
            owners.Remove(owner.Key);
        else if (valueOwners!.TryGetValue(owner.Hash, out var bucket))
        {
            bucket.Remove(owner);
            if (bucket.Count == 0)
                valueOwners.Remove(owner.Hash);
        }
        if (owner.Refused)
            --refusedOwners;
        owner.Release();
    }
}
