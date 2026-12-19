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
    /// The node whose handler this is, for what the handler throws to be reported naming the observation it serves
    /// </summary>
    internal readonly ObservableExpression Node;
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
    internal SourceNotificationOwner(object source, SourceNotificationKind kind, Action<object?, EventArgs> handler, ObservableExpression node, bool fences) :
        base(handler, node)
    {
        this.fences = fences;
        this.kind = kind;
        this.source = source;
        Owner = this;
        last = this;
        Live = 1;
    }

    /// <summary>
    /// Adds the handler to the source's event, which marks the list as heard; where the source refuses it, what it threw is noted as the accessor's and thrown, and the list stays a record of the refused object, whose attachments hear nothing until a later attachment adds the handler (13.3)
    /// </summary>
    internal void Register()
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
        }
        catch (Exception ex) when (HousekeepingFaults.Note(ex, ObserverFaultKind.EventAccessor, source))
        {
            throw;
        }
        Refused = false;
    }

    /// <summary>
    /// Adds the handler an interrupt kept the source from taking, taking it off first, since the source may have it all the same
    /// </summary>
    internal void RegisterAgain()
    {
        Unregister();
        Register();
    }

    /// <summary>
    /// Whether the source refused the handler and the list is a record of the refused object rather than a registration, in which case letting go of it removes nothing
    /// </summary>
    internal bool Refused = true;

    /// <summary>
    /// Whether it was an interrupt of the thread adding the handler which kept the source from taking it, so that the source may have it all the same, and it is taken off before it is added again
    /// </summary>
    internal bool Interrupted;

    /// <summary>
    /// Gets whether an attachment is to have the handler added which the source did not take, which is not so where an interrupt is what kept the source from taking it, since the engine then owes it and adds it under no lock
    /// </summary>
    internal bool IsToBeTriedAgain =>
        Refused && !Interrupted;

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
    /// Tells every attachment listed ahead of the one specified that the source may have changed in every respect, as the handler a later attachment added is on at last, so that every node which reads the refused object is evaluated once it is heard (13.3(d))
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

    /// <summary>
    /// Whether each handler fences before it reads the list an attaching thread writes, so that of a thread changing the source and a thread attaching to it at once, one sees the other's write; an observer used on one thread need not pay for it
    /// </summary>
    readonly bool fences;
    readonly SourceNotificationKind kind;
    SourceNotificationAttachment last;
    readonly object source;

    internal int Live;
    /// <summary>
    /// Whether this registered the first handler with its source's event and the barrier that registration owes has yet to be put, so that an attachment joining it from another thread puts one of its own; the graph reads each source as it attaches to it, so the barrier is put as the attachment is made, before that read
    /// </summary>
    internal volatile bool Unsettled;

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
        using var call = OwedInterrupts.ThrowFree(Node, "a change of a source");
        using var propagation = new PropagationScope(Node.Engine.Values);
        SourceNotificationAttachment? current = this;
        ExceptionDispatchInfo? thrown = null;
        while (current is not null && !ReferenceEquals(current, ahead))
        {
            var following = current.Next;
            if (!current.IsRemoved && current.Handler is { } handler)
                try
                {
                    ObservationSeams.Notifying?.Invoke(current.Node);
                    handler(sender, e);
                }
                catch (Exception ex) when (ex is not ThreadAbortException && current.Node.ReportsHousekeeping(ex))
                {
                }
                catch (Exception ex)
                {
                    thrown ??= ExceptionDispatchInfo.Capture(ex);
                }
            current = following;
        }
        thrown?.Throw();
        call.Done();
    }

    /// <summary>
    /// Takes the handler off the source, where it may have it, which is done again later where an interrupt of the thread kept the source from doing it
    /// </summary>
    internal void Release(OwedWork owed, IHousekeepingReporter reporter)
    {
        if (!Refused)
            LetGo(owed, reporter);
        else if (Interrupted)
            OweLetGo(owed, reporter);
    }

    /// <summary>
    /// Takes the handler off the source, which is done again later where an interrupt of the thread kept the source from doing it, what that then throws being reported through the reporter specified
    /// </summary>
    internal void LetGo(OwedWork owed, IHousekeepingReporter reporter)
    {
        try
        {
            Unregister();
        }
        catch (ThreadInterruptedException ex) when (OwedInterrupts.Owe(ex))
        {
            OweLetGo(owed, reporter);
        }
    }

    void OweLetGo(OwedWork owed, IHousekeepingReporter reporter) =>
        owed.Owe(reporter, () => LetGo(owed, reporter));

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
            return reading.Node.LastingReporter;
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
        catch (Exception ex) when (HousekeepingFaults.Note(ex, ObserverFaultKind.EventAccessor, source))
        {
            throw;
        }
    }

    void SourceCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (fences)
            Interlocked.MemoryBarrier();
        NotifyAttachments(sender, e);
    }

    void SourceDictionaryChanged(object? sender, NotifyDictionaryChangedEventArgs<object?, object?> e)
    {
        if (fences)
            Interlocked.MemoryBarrier();
        NotifyAttachments(sender, e);
    }

    internal void SourcePropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (fences)
            Interlocked.MemoryBarrier();
        NotifyAttachments(sender, e);
    }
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
    /// Records that a source did not take a record's handler, and where it was an interrupt of the thread which kept it from doing so, has the handler tried again by the next thread to use the engine, yielding whether it was
    /// </summary>
    bool Refuse(SourceNotificationOwner owner, Exception refusal, IHousekeepingReporter reporter)
    {
        owner.RefusedAt = Interlocked.Increment(ref refusals);
        if (!OwedInterrupts.Owe(refusal))
            return false;
        owner.Interrupted = true;
        Owed.Owe(reporter, () => TryInterrupted(owner, reporter));
        return true;
    }

    /// <summary>
    /// Adds the handler an interrupt kept a source from taking, with the registry's lock held only before and after, since adding it runs the source's code, and then has every node reading the source evaluated, as <see cref="TryAgain"/> does; where the record was let go of meanwhile, the handler is taken off again
    /// </summary>
    void TryInterrupted(SourceNotificationOwner owner, IHousekeepingReporter reporter)
    {
        using (ObservedLock.Enter(ownersAccess, null, LockKind.Registry))
            if (owner.Live == 0)
                return;
        Exception? refusal = null;
        try
        {
            owner.RegisterAgain();
        }
        catch (Exception ex) when (ex is not ThreadAbortException)
        {
            refusal = ex;
        }
        IHousekeepingReporter? reading = null;
        using (ObservedLock.Enter(ownersAccess, null, LockKind.Registry))
        {
            if (owner.Live > 0)
            {
                reading = owner.Reading;
                owner.Interrupted = false;
                if (refusal is null)
                    --refusedOwners;
                else if (Refuse(owner, refusal, reading))
                    return;
            }
        }
        if (reading is null)
        {
            if (refusal is not null)
                OwedInterrupts.Owe(refusal);
            owner.LetGo(Owed, reporter);
            return;
        }
        if (fences)
            Interlocked.MemoryBarrierProcessWide();
        if (refusal is not null)
            DirectSubscriptionRegistry.Report(refusal, reading);
        owner.HeardAtLast(null);
    }

    /// <summary>
    /// Whether an attachment fences once it is listed, before the node reads its source, as the source's handlers fence before they read the list
    /// </summary>
    readonly bool fences;
#if IS_NET_9_0_OR_GREATER
    readonly Lock ownersAccess = new();
#else
    readonly object ownersAccess = new();
#endif
    /// <summary>
    /// What interrupts of threads kept sources from doing with a handler, which the next thread to use the engine has them do
    /// </summary>
    internal OwedWork Owed { get; init; } = new(new(null));

    readonly Dictionary<(object Source, SourceNotificationKind Kind), SourceNotificationOwner> owners = new(KeyComparer.Default);
    /// <summary>
    /// The records of sources of a value type, each boxing of which is another object, indexed by the hash code the source gave as it was first attached and found within that bucket by the source's own equality, both of which run there inside the evaluation attaching, so that what they throw faults that evaluation, and let go of by the record itself, so that letting go never runs the source's code; kept apart from the table, whose removal would hash the source again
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
    /// Tries again the handlers the records specified were refused before the specified mark, as an occurrence of an element arrives at an observation attached to them (13.3(d)): where the add succeeds, the record is heard and every node reading the source is evaluated, as when a later attachment adds it; where it is refused again, that is reported for the record's node and every node reading the source is evaluated all the same, since what it announced meanwhile was heard by none. The records are those the observation is attached to, found by reference, so that no code of the source's runs to find them and no other record is visited
    /// </summary>
    internal void TryAgain(List<SourceNotificationOwner> candidates, long before)
    {
        List<(SourceNotificationOwner Owner, Exception? Refusal, IHousekeepingReporter Reading)>? tried = null;
        using (ObservedLock.Enter(ownersAccess, null, LockKind.Registry))
            foreach (var owner in candidates)
                if (owner.IsToBeTriedAgain && owner.RefusedAt <= before && owner.Live > 0)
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
                        if (Refuse(owner, ex, reading))
                            continue;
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
    /// Attaches a node to an object's notifications of a kind. Where the object refuses the handler and the refusal is reported for the node, the attachment is listed in a record of the refused object and hears nothing, and the handler is tried again as the next node attaches to the object, every node listed ahead of it being told once the handler is on (13.3(d)); a refusal nothing takes a report of is thrown as before
    /// </summary>
    internal SourceNotificationAttachment? Attach(object source, SourceNotificationKind kind, Action<object?, EventArgs> handler, ObservableExpression node)
    {
        Owed.TryAgain();
        SourceNotificationAttachment attachment;
        SourceNotificationOwner? registered = null;
        SourceNotificationOwner? joinedUnsettled = null;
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
                owner = new SourceNotificationOwner(source, kind, handler, node, fences) { Unsettled = fences };
                try
                {
                    owner.Register();
                    registered = owner;
                }
                catch (Exception ex) when (ex is not ThreadAbortException && (OwedInterrupts.Owe(ex) || node.ReportsHousekeeping(ex)))
                {
                    owner.Unsettled = false;
                    Refuse(owner, ex, node.LastingReporter);
                    ++refusedOwners;
                }
                if (valued is null)
                    owners.Add(key, owner);
                else
                {
                    owner.Hash = hash;
                    Hold(valueOwners, hash, valued).Add(owner);
                }
                attachment = owner;
            }
            else
            {
                attachment = new SourceNotificationAttachment(handler, node);
                owner.Attach(attachment);
                if (owner.IsToBeTriedAgain)
                    try
                    {
                        owner.Unsettled = fences;
                        owner.Register();
                        registered = owner;
                        heardAtLast = owner;
                        --refusedOwners;
                    }
                    catch (Exception ex) when (ex is not ThreadAbortException && (OwedInterrupts.Owe(ex) || node.ReportsHousekeeping(ex)))
                    {
                        owner.Unsettled = false;
                        Refuse(owner, ex, node.LastingReporter);
                        heardAtLast = owner;
                    }
                    catch
                    {
                        owner.Unsettled = false;
                        owner.Detach(attachment);
                        throw;
                    }
                else if (owner.Unsettled)
                    joinedUnsettled = owner;
            }
        }
        if (fences)
        {
            Interlocked.MemoryBarrier();
            if (registered is not null || joinedUnsettled is not null)
            {
                Interlocked.MemoryBarrierProcessWide();
                if (registered is not null)
                    registered.Unsettled = false;
            }
        }
        heardAtLast?.HeardAtLast(attachment);
        return attachment;
    }

    internal void Detach(SourceNotificationAttachment? attachment)
    {
        if (attachment?.Owner is not { } owner)
            return;
        using (ObservedLock.Enter(ownersAccess, null, LockKind.Registry))
            DetachWithAccess(owner, attachment);
        Owed.TryAgain();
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
        owner.Release(Owed, attachment.Node.LastingReporter);
    }
}
