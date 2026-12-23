namespace Epiforge.Extensions.Expressions.Observable;

/// <summary>
/// Names the event a source is registered with, which is what a registration is shared by, because one object raising one event serves every subscription over it however many different properties those subscriptions name
/// </summary>
enum DirectSubscriptionRegistration :
    byte
{
    CollectionChanged,
    DictionaryChanged,
    PropertyChanged
}

/// <summary>
/// One subscription's place on a source object's event, which registers with the event itself while it is the only one there and is joined to a shared registration once another arrives
/// </summary>
/// <remarks>
/// Most objects a query observes are observed by one subscription, for which a shared registration is an object and a hop that serve nobody. The first subscription over an object and event therefore registers its own handler, and a second creates the shared registration without registering again: it takes over the first one's handler, which forwards to it from then on, so the object sees one handler added however many subscriptions come and go
/// </remarks>
class DirectSubscriptionAttachment
{
    internal DirectSubscriptionAttachment(DirectObservableExpression observation, DirectSubscriptionKind kind, string? propertyName, bool forcesNotification, byte group)
    {
        ForcesNotification = forcesNotification;
        Group = group;
        this.kind = (byte)kind;
        Observation = observation;
        PropertyName = propertyName;
    }

    internal readonly bool ForcesNotification;
    /// <summary>
    /// The bits of the held slots of the observation a notification makes again, which are none unless the attachment is a <see cref="RemakingDirectSubscriptionAttachment"/>
    /// </summary>
    internal virtual long RemakeBits =>
        0;
    /// <summary>
    /// The operand not always evaluated which the member this attachment names is read within, numbered from one, or zero where it is read outside every such operand
    /// </summary>
    internal readonly byte Group;
    internal volatile bool IsRemoved;
    readonly byte kind;
    internal DirectSubscriptionKind Kind =>
        (DirectSubscriptionKind)kind;
    internal volatile DirectSubscriptionAttachment? Next;
    /// <summary>
    /// The observation notified, which is let go of on detachment because an attachment whose handler a shared registration took over stays registered until the last subscription over its object leaves
    /// </summary>
    internal volatile DirectObservableExpression? Observation;
    /// <summary>
    /// Where the attachment comes among those of its source, each of which has a higher place than those attached before it, by which a change is told only to those there were as it was announced
    /// </summary>
    internal int Place;
    internal DirectSubscriptionAttachment? Previous;
    internal readonly string? PropertyName;
    /// <summary>
    /// The object registered with while this attachment registers for itself, or the <see cref="DirectSubscriptionSource"/> it belongs to once the registration is shared
    /// </summary>
    internal volatile object? Source;

    /// <summary>
    /// Makes the handler this attachment registers with the source's event while it is the only subscription there
    /// </summary>
    internal Delegate CreateHandler(DirectSubscriptionRegistration registration) =>
        registration switch
        {
            DirectSubscriptionRegistration.DictionaryChanged => new EventHandler<NotifyDictionaryChangedEventArgs<object?, object?>>(SourceDictionaryChanged),
            DirectSubscriptionRegistration.CollectionChanged => new NotifyCollectionChangedEventHandler(SourceCollectionChanged),
            _ => new PropertyChangedEventHandler(SourcePropertyChanged)
        };

    /// <summary>
    /// Notifies the observation of a change its source announced, unless the attachment has been detached, which lets go of the observation
    /// </summary>
    internal void Notify() =>
        Observation?.OnSourceChanged(ForcesNotification, Group, RemakeBits);

    /// <summary>
    /// Notifies the observation within a propagation of its own, what the notification throws being thrown before anything the end of the propagation throws
    /// </summary>
    void NotifyInPropagation()
    {
        using var call = OwedInterrupts.ThrowFree(Observation, "a change of a source");
        var propagation = new PropagationScope(Observation?.Engine.Values);
        ExceptionDispatchInfo? thrown = null;
        try
        {
            Notify();
        }
        catch (Exception ex)
        {
            thrown = ExceptionDispatchInfo.Capture(ex);
        }
        try
        {
            propagation.Dispose();
        }
        catch (Exception ex)
        {
            thrown ??= ExceptionDispatchInfo.Capture(ex);
        }
        thrown?.Throw();
        call.Done();
    }

    void SourceCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (Source is DirectSubscriptionSource shared)
        {
            shared.SourceCollectionChanged(sender, e);
            return;
        }
        if (IsRemoved)
            return;
        NotifyInPropagation();
    }

    void SourceDictionaryChanged(object? sender, NotifyDictionaryChangedEventArgs<object?, object?> e)
    {
        if (Source is DirectSubscriptionSource shared)
        {
            shared.SourceDictionaryChanged(sender, e);
            return;
        }
        if (IsRemoved)
            return;
        NotifyInPropagation();
    }

    /// <remarks>
    /// A change to a property this attachment did not name begins no propagation, as a shared registration finding no attachment which wants the name begins none
    /// </remarks>
    void SourcePropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (Source is DirectSubscriptionSource shared)
        {
            shared.SourcePropertyChanged(sender, e);
            return;
        }
        if (IsRemoved || !Wants(e.PropertyName))
            return;
        NotifyInPropagation();
    }

    /// <summary>
    /// Determines whether a property change reported under the specified name is one this attachment named, which its source asks of each of its attachments because they no longer have a source apiece
    /// </summary>
    /// <param name="reportedName">The name the source reported, which is absent where the source means every property</param>
    internal bool Wants(string? reportedName) =>
        Kind switch
        {
            DirectSubscriptionKind.MemberPropertyChanged => string.IsNullOrEmpty(reportedName) || reportedName == PropertyName,
            DirectSubscriptionKind.IndexerPropertyChanged => reportedName == PropertyName || IsConventionalIndexerName(reportedName),
            _ => reportedName == PropertyName
        };

    /// <summary>
    /// Determines whether the reported name is the conventional indexed form of this attachment's property name, compared without composing that form, since composing it would allocate on every change of every other property of the source
    /// </summary>
    bool IsConventionalIndexerName(string? reportedName) =>
        PropertyName is { } propertyName && reportedName is { } reported && reported.Length == propertyName.Length + 2 && reported[^2] == '[' && reported[^1] == ']' && string.CompareOrdinal(reported, 0, propertyName, 0, propertyName.Length) == 0;
}

/// <summary>
/// An attachment to contents a held slot of the observation is made from, a notification of which makes that slot again, kept apart from the others so that an attachment which makes nothing again holds nothing for it
/// </summary>
sealed class RemakingDirectSubscriptionAttachment(DirectObservableExpression observation, DirectSubscriptionKind kind, string? propertyName, bool forcesNotification, byte group, long remakeBits) :
    DirectSubscriptionAttachment(observation, kind, propertyName, forcesNotification, group)
{
    /// <summary>
    /// The bits of the held slots of the observation a notification makes again, which are those of the site the attachment was made for
    /// </summary>
    internal override long RemakeBits { get; } = remakeBits;
}

/// <summary>
/// One registration with one event of one source object, shared by every subscription over that object and event whatever property each of them names
/// </summary>
/// <remarks>
/// The expression graph has always registered once per object and event and decided relevance per node; the fast path registered once per property until 8 September, which put a handler on an object for every property an expression read of it. Sharing the registration means a change to one property walks the attachments of the others, and each of them is asked whether it wants the name before anything is evaluated.
/// A registration is shared only once a second subscription arrives, and is then made around the handler the first one registered, which forwards to it; see <see cref="DirectSubscriptionAttachment"/>
/// </remarks>
sealed class DirectSubscriptionSource
{
    internal DirectSubscriptionSource(object source, DirectSubscriptionRegistration registration, Delegate handler)
    {
        this.handler = handler;
        this.registration = registration;
        this.source = source;
    }

    DirectSubscriptionAttachment? firstAttachment;

    /// <summary>
    /// The handler registered, which the attachment first over this object registered for itself and which is the one removed on release, since removing another made from the same method would allocate it
    /// </summary>
    readonly Delegate handler;
    DirectSubscriptionAttachment? lastAttachment;
    /// <summary>
    /// The place of the attachment attached last, whether or not it is still attached
    /// </summary>
    int lastPlace;
    readonly DirectSubscriptionRegistration registration;
    readonly object source;

    internal int Attachments;

    /// <summary>
    /// Whether the source refused the handler and this is a record of the refused object rather than a registration, in which case letting go of it removes nothing (13.3)
    /// </summary>
    internal bool Refused;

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

    internal Delegate Handler =>
        handler;

    internal DirectSubscriptionAttachment? First =>
        Volatile.Read(ref firstAttachment);

    internal object Source =>
        source;

    internal (object Source, DirectSubscriptionRegistration Registration) Key =>
        (source, registration);

    /// <summary>
    /// Tells every attachment listed ahead of the one specified that the source may have changed in every respect, as the handler a later attachment added is on at last, so that every observation which reads the refused object is evaluated once it is heard (13.3(d))
    /// </summary>
    internal void HeardAtLast(DirectSubscriptionAttachment? ahead) =>
        NotifyAttachments(Volatile.Read(ref lastPlace), Volatile.Read(ref firstAttachment), null, false, ahead);

    /// <remarks>
    /// The registry calls this only while holding its own lock, which is what makes the list safe to mutate without one of its own. The attachment learns it belongs here only once it is in the list, because the attachment whose handler this registration took over forwards to it from that moment, and a change forwarded before it was listed would not reach it
    /// </remarks>
    internal void Attach(DirectSubscriptionAttachment attachment)
    {
        if (lastPlace == int.MaxValue)
            PlaceAgain();
        attachment.Place = lastPlace + 1;
        Volatile.Write(ref lastPlace, attachment.Place);
        attachment.Previous = lastAttachment;
        if (lastAttachment is null)
            Volatile.Write(ref firstAttachment, attachment);
        else
            lastAttachment.Next = attachment;
        lastAttachment = attachment;
        ++Attachments;
        attachment.Source = this;
    }

    /// <remarks>
    /// The registry calls this only while holding its own lock, which is what makes the list safe to mutate without one of its own
    /// </remarks>
    internal void Detach(DirectSubscriptionAttachment attachment)
    {
        if (attachment.IsRemoved)
            return;
        attachment.IsRemoved = true;
        attachment.Observation = null;
        if (attachment.Previous is null)
            Volatile.Write(ref firstAttachment, attachment.Next);
        else
            attachment.Previous.Next = attachment.Next;
        if (attachment.Next is null)
            lastAttachment = attachment.Previous;
        else
            attachment.Next.Previous = attachment.Previous;
        attachment.Previous = null;
        --Attachments;
    }

    /// <summary>
    /// Gives the attachments their places from the first again, once there is no higher place to give
    /// </summary>
    void PlaceAgain()
    {
        var place = 0;
        for (var attachment = firstAttachment; attachment is not null; attachment = attachment.Next)
            attachment.Place = ++place;
        Volatile.Write(ref lastPlace, place);
    }

    /// <summary>
    /// Adds the handler to the source, which did not take it before
    /// </summary>
    internal void Register()
    {
        DirectSubscriptionRegistry.Register(source, registration, handler);
        Refused = false;
    }

    /// <summary>
    /// Adds the handler an interrupt kept the source from taking, taking it off first, since the source may have it all the same
    /// </summary>
    internal void RegisterAgain()
    {
        DirectSubscriptionRegistry.Unregister(source, registration, handler);
        DirectSubscriptionRegistry.Register(source, registration, handler);
    }

    internal void Release(DirectSubscriptionRegistry registry, IHousekeepingReporter reporter)
    {
        if (!Refused)
            registry.LetGo(source, registration, handler, reporter);
        else if (Interrupted)
            registry.OweLetGo(source, registration, handler, reporter);
    }

    /// <summary>
    /// Notifies every attachment from the one specified to the last place specified, those attached since evaluating with what they read as they attach, which wants a change reported under the specified name, or every one where no name is specified, within one propagation; what notifying one throws keeps none of the others from being notified, and the first exception, before anything the end of the propagation throws, is thrown once every one has been
    /// </summary>
    static void NotifyAttachments(int last, DirectSubscriptionAttachment? current, string? reportedName, bool byName, DirectSubscriptionAttachment? ahead = null)
    {
        using var call = OwedInterrupts.ThrowFree(current?.Observation, "a change of a source");
        var propagation = new PropagationScope(null);
        ExceptionDispatchInfo? thrown = null;
        while (current is not null && current.Place <= last && !ReferenceEquals(current, ahead))
        {
            var following = current.Next;
            if (!byName || current.Wants(reportedName))
                try
                {
                    if (current.Observation is { } notified)
                    {
                        notified.Engine.Values.Touch();
                        ObservationSeams.Notifying?.Invoke(notified);
                    }
                    current.Notify();
                }
                catch (Exception ex) when (ex is not ThreadAbortException && current.Observation is { } observed && observed.ReportsHousekeeping(ex))
                {
                }
                catch (Exception ex)
                {
                    thrown ??= ExceptionDispatchInfo.Capture(ex);
                }
            current = following;
        }
        try
        {
            propagation.Dispose();
        }
        catch (Exception ex)
        {
            thrown ??= ExceptionDispatchInfo.Capture(ex);
        }
        thrown?.Throw();
        call.Done();
    }

    internal void SourceCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e) =>
        NotifyAttachments(Volatile.Read(ref lastPlace), Volatile.Read(ref firstAttachment), null, false);

    internal void SourceDictionaryChanged(object? sender, NotifyDictionaryChangedEventArgs<object?, object?> e) =>
        NotifyAttachments(Volatile.Read(ref lastPlace), Volatile.Read(ref firstAttachment), null, false);

    /// <remarks>
    /// The list is walked to the first attachment which wants the name before a propagation is entered, so that a change to a property nobody named begins no propagation, which is what a handler registered per property did by returning
    /// </remarks>
    internal void SourcePropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        var reportedName = e.PropertyName;
        var last = Volatile.Read(ref lastPlace);
        var current = Volatile.Read(ref firstAttachment);
        while (current is not null && (current.IsRemoved || !current.Wants(reportedName)))
            current = current.Next;
        if (current is not null)
            NotifyAttachments(last, current, reportedName, true);
    }
}

sealed class DirectSubscriptionRegistry
{
    sealed class KeyComparer :
        IEqualityComparer<(object Source, DirectSubscriptionRegistration Registration)>
    {
        internal static readonly KeyComparer Default = new();

        public bool Equals((object Source, DirectSubscriptionRegistration Registration) x, (object Source, DirectSubscriptionRegistration Registration) y) =>
            ReferenceEquals(x.Source, y.Source) && x.Registration == y.Registration;

        public int GetHashCode((object Source, DirectSubscriptionRegistration Registration) obj) =>
            HashCode.Combine(RuntimeHelpers.GetHashCode(obj.Source), obj.Registration);
    }

    internal DirectSubscriptionRegistry(bool fences) =>
        this.fences = fences;

    internal static void Register(object source, DirectSubscriptionRegistration registration, Delegate handler)
    {
        var noted = HousekeepingFaults.Noted;
        try
        {
            switch (registration)
            {
                case DirectSubscriptionRegistration.DictionaryChanged:
                    ((INotifyDictionaryChanged)source).DictionaryChanged += (EventHandler<NotifyDictionaryChangedEventArgs<object?, object?>>)handler;
                    break;
                case DirectSubscriptionRegistration.CollectionChanged:
                    ((INotifyCollectionChanged)source).CollectionChanged += (NotifyCollectionChangedEventHandler)handler;
                    break;
                default:
                    ((INotifyPropertyChanged)source).PropertyChanged += (PropertyChangedEventHandler)handler;
                    break;
            }
        }
        catch (Exception ex) when (HousekeepingFaults.Note(ex, ObserverFaultKind.EventAccessor, source, noted))
        {
            throw;
        }
    }

    /// <summary>
    /// Yields the event a subscription of the specified kind registers with, which is the same event for every kind reported through <see cref="INotifyPropertyChanged.PropertyChanged" /> however each of them reads the name
    /// </summary>
    static DirectSubscriptionRegistration RegistrationOf(DirectSubscriptionKind kind) =>
        kind switch
        {
            DirectSubscriptionKind.DictionaryChanged => DirectSubscriptionRegistration.DictionaryChanged,
            DirectSubscriptionKind.CollectionChanged => DirectSubscriptionRegistration.CollectionChanged,
            _ => DirectSubscriptionRegistration.PropertyChanged
        };

    internal static void Unregister(object source, DirectSubscriptionRegistration registration, Delegate handler)
    {
        var noted = HousekeepingFaults.Noted;
        try
        {
            switch (registration)
            {
                case DirectSubscriptionRegistration.DictionaryChanged:
                    ((INotifyDictionaryChanged)source).DictionaryChanged -= (EventHandler<NotifyDictionaryChangedEventArgs<object?, object?>>)handler;
                    break;
                case DirectSubscriptionRegistration.CollectionChanged:
                    ((INotifyCollectionChanged)source).CollectionChanged -= (NotifyCollectionChangedEventHandler)handler;
                    break;
                default:
                    ((INotifyPropertyChanged)source).PropertyChanged -= (PropertyChangedEventHandler)handler;
                    break;
            }
        }
        catch (Exception ex) when (HousekeepingFaults.Note(ex, ObserverFaultKind.EventAccessor, source, noted))
        {
            throw;
        }
    }

    /// <summary>
    /// Takes a handler off a source, which is done again later where an interrupt of the thread kept the source from doing it, what that then throws being reported through the reporter specified
    /// </summary>
    internal void LetGo(object source, DirectSubscriptionRegistration registration, Delegate handler, IHousekeepingReporter reporter)
    {
        try
        {
            Unregister(source, registration, handler);
        }
        catch (ThreadInterruptedException ex) when (OwedInterrupts.Owe(ex))
        {
            OweLetGo(source, registration, handler, reporter);
        }
    }

    internal void OweLetGo(object source, DirectSubscriptionRegistration registration, Delegate handler, IHousekeepingReporter reporter) =>
        Owed.Owe(reporter, () => LetGo(source, registration, handler, reporter));

    /// <summary>
    /// Records that a source did not take a record's handler, and where it was an interrupt of the thread which kept it from doing so, has the handler tried again by the next thread to use the engine, yielding whether it was
    /// </summary>
    bool Refuse(DirectSubscriptionSource record, Exception refusal, IHousekeepingReporter reporter)
    {
        record.RefusedAt = Interlocked.Increment(ref refusals);
        if (!OwedInterrupts.Owe(refusal))
            return false;
        record.Interrupted = true;
        Owed.Owe(reporter, () => TryInterrupted(record, reporter));
        return true;
    }

    /// <summary>
    /// Adds the handler an interrupt kept a source from taking, with the registry's lock held only before and after, since adding it runs the source's code, and then has every observation reading the source evaluated, as <see cref="TryAgain"/> does; where the record was let go of meanwhile, the handler is taken off again
    /// </summary>
    void TryInterrupted(DirectSubscriptionSource record, IHousekeepingReporter reporter)
    {
        using (ObservedLock.Enter(registrationsAccess, null, LockKind.Registry))
            if (record.Attachments == 0)
                return;
        Exception? refusal = null;
        try
        {
            record.RegisterAgain();
        }
        catch (Exception ex) when (ex is not ThreadAbortException)
        {
            refusal = ex;
        }
        IHousekeepingReporter? reading = null;
        using (ObservedLock.Enter(registrationsAccess, null, LockKind.Registry))
        {
            if (record.Attachments > 0)
            {
                reading = record.First!.Observation!.LastingReporter;
                record.Interrupted = false;
                if (refusal is null)
                {
                    record.Refused = false;
                    --refusedSources;
                }
                else if (Refuse(record, refusal, reading))
                    return;
            }
        }
        if (reading is null)
        {
            if (refusal is not null)
                OwedInterrupts.Owe(refusal);
            LetGo(record.Source, record.Key.Registration, record.Handler, reporter);
            return;
        }
        if (fences)
            Interlocked.MemoryBarrier();
        if (refusal is not null)
            Report(refusal, reading);
        record.HeardAtLast(null);
    }

    /// <summary>
    /// Reports what a source threw as it was given a handler, through the reporter specified
    /// </summary>
    internal static void Report(Exception refusal, IHousekeepingReporter reporter)
    {
        var (kind, subject) = HousekeepingFaults.RoleOf(refusal, ObserverFaultKind.LibraryDefect);
        reporter.ReportHousekeeping(refusal, kind, subject);
    }

    /// <summary>
    /// What interrupts of threads kept sources from doing with a handler, which the next thread to use the engine has them do
    /// </summary>
    internal OwedWork Owed { get; init; } = new(new(null));

    /// <summary>
    /// Whether an attachment fences once it is listed, before the observation reads its source, so that a change the source made visible before raising it is either heard by the attachment or read by the observation; an observer used on one thread need not pay for it
    /// </summary>
    readonly bool fences;
    /// <summary>
    /// What each object and event is registered through: the handler of the one attachment registered for itself, or the shared registration once there is more than one
    /// </summary>
    readonly Dictionary<(object Source, DirectSubscriptionRegistration Registration), object> registrations = new(KeyComparer.Default);
    /// <summary>
    /// The records of sources of a value type, each boxing of which is another object, indexed by the hash code the source gave as it was first attached and found within that bucket by the source's own equality, both of which run there inside the evaluation attaching, so that what they throw faults that evaluation, and let go of by the record itself, so that letting go never runs the source's code; kept apart from the table, whose removal would hash the source again
    /// </summary>
    Dictionary<int, List<DirectSubscriptionSource>>? valueSources;
    /// <summary>
    /// How many refusals the registry has recorded, which marks when each record was last refused; only written under the registrations' lock
    /// </summary>
    long refusals;
    /// <summary>
    /// How many records of refused objects are listed, so that trying a source again costs one read where there are none; only written under the registrations' lock
    /// </summary>
    int refusedSources;

    /// <summary>
    /// Gets whether any record of a refused object is held, so that an arrival gathers nothing to try again where none is
    /// </summary>
    internal bool HoldsRefusals =>
        Volatile.Read(ref refusedSources) != 0;

    /// <summary>
    /// Takes the hash code of a source of a value type, carrying what it throws in a <see cref="SourceIdentityException"/> for the observation attaching to fault with
    /// </summary>
    internal static int IdentityOf(object source)
    {
        try
        {
            return source.GetHashCode();
        }
        catch (Exception ex) when (ex is not ThreadAbortException)
        {
            throw new SourceIdentityException(ex);
        }
    }

    /// <summary>
    /// Asks a source of a value type whether it equals a source recorded, carrying what it throws in a <see cref="SourceIdentityException"/> for the observation attaching to fault with
    /// </summary>
    internal static bool IdentityEquals(object source, object recorded)
    {
        try
        {
            return source.Equals(recorded);
        }
        catch (Exception ex) when (ex is not ThreadAbortException)
        {
            throw new SourceIdentityException(ex);
        }
    }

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
    /// Tries again the handlers the records specified were refused before the specified mark, as an occurrence of an element arrives at an observation attached to them (13.3(d)): where the add succeeds, the record is heard; where it is refused again, that is reported for the record's first observation; either way every observation reading the source is evaluated, since the arrival is the only notice of such an element the query is given. The records are those the observation is attached to, found by reference, so that no code of the source's runs to find them and no other record is visited
    /// </summary>
    internal void TryAgain(List<DirectSubscriptionSource> candidates, long before)
    {
        List<(DirectSubscriptionSource Record, Exception? Refusal, IHousekeepingReporter Reading)>? tried = null;
        using (ObservedLock.Enter(registrationsAccess, null, LockKind.Registry))
            foreach (var record in candidates)
                if (record.IsToBeTriedAgain && record.RefusedAt <= before && record.Attachments > 0)
                {
                    Exception? refusal = null;
                    var reading = record.First!.Observation!.LastingReporter;
                    try
                    {
                        record.Register();
                        --refusedSources;
                    }
                    catch (Exception ex) when (ex is not ThreadAbortException)
                    {
                        if (Refuse(record, ex, reading))
                            continue;
                        refusal = ex;
                    }
                    (tried ??= []).Add((record, refusal, reading));
                }
        if (tried is null)
            return;
        foreach (var (record, refusal, reading) in tried)
        {
            if (refusal is not null)
                Report(refusal, reading);
            record.HeardAtLast(null);
        }
    }
#if IS_NET_9_0_OR_GREATER
    readonly Lock registrationsAccess = new();
#else
    readonly object registrationsAccess = new();
#endif

    /// <summary>
    /// Attaches an observation to an object's notifications of a kind. Where the object refuses the handler and the refusal is reported for the observation, the attachment is listed in a record of the refused object and hears nothing, and the handler is tried again as the next observation attaches to the object, every observation listed ahead of it being told once the handler is on (13.3(d)); a refusal nothing takes a report of is thrown as before
    /// </summary>
    internal DirectSubscriptionAttachment Attach(object source, DirectSubscriptionKind kind, string? propertyName, DirectObservableExpression observation, bool forcesNotification, byte group) =>
        AttachRemaking(source, kind, propertyName, observation, forcesNotification, group, 0);

    /// <summary>
    /// Attaches an observation to an object's notifications of a kind as <see cref="Attach"/> does, with the bits of the held slots of the observation a notification makes again
    /// </summary>
    internal DirectSubscriptionAttachment AttachRemaking(object source, DirectSubscriptionKind kind, string? propertyName, DirectObservableExpression observation, bool forcesNotification, byte group, long remakeBits)
    {
        Owed.TryAgain();
        var attachment = remakeBits == 0 ? new DirectSubscriptionAttachment(observation, kind, propertyName, forcesNotification, group) : new RemakingDirectSubscriptionAttachment(observation, kind, propertyName, forcesNotification, group, remakeBits);
        DirectSubscriptionSource? heardAtLast = null;
        using (ObservedLock.Enter(registrationsAccess, null, LockKind.Registry))
        {
            var registration = RegistrationOf(kind);
            var key = (source, registration);
            object? existing;
            List<DirectSubscriptionSource>? valued = null;
            var hash = 0;
            if (source is ValueType)
            {
                existing = null;
                hash = IdentityOf(source);
                valueSources ??= [];
                if (!valueSources.TryGetValue(hash, out valued))
                    valued = [];
                foreach (var record in valued)
                    if (record.Key.Registration == registration && (ReferenceEquals(record.Source, source) || IdentityEquals(source, record.Source)))
                    {
                        existing = record;
                        break;
                    }
            }
            else
                registrations.TryGetValue(key, out existing);
            if (existing is null)
            {
                var handler = attachment.CreateHandler(registration);
                try
                {
                    Register(source, registration, handler);
                    if (valued is null)
                    {
                        attachment.Source = source;
                        registrations.Add(key, handler);
                    }
                    else
                    {
                        var record = new DirectSubscriptionSource(source, registration, handler) { Hash = hash };
                        record.Attach(attachment);
                        Hold(valueSources, hash, valued).Add(record);
                    }
                }
                catch (Exception ex) when (ex is not ThreadAbortException && (OwedInterrupts.Owe(ex) || observation.ReportsHousekeeping(ex)))
                {
                    var record = new DirectSubscriptionSource(source, registration, handler) { Refused = true, Hash = hash };
                    Refuse(record, ex, observation.LastingReporter);
                    record.Attach(attachment);
                    if (valued is null)
                        registrations.Add(key, record);
                    else
                        Hold(valueSources, hash, valued).Add(record);
                    ++refusedSources;
                }
            }
            else if (existing is DirectSubscriptionSource shared)
            {
                shared.Attach(attachment);
                if (shared.IsToBeTriedAgain)
                    try
                    {
                        shared.Register();
                        heardAtLast = shared;
                        --refusedSources;
                    }
                    catch (Exception ex) when (ex is not ThreadAbortException && (OwedInterrupts.Owe(ex) || observation.ReportsHousekeeping(ex)))
                    {
                        Refuse(shared, ex, observation.LastingReporter);
                        heardAtLast = shared;
                    }
                    catch
                    {
                        shared.Detach(attachment);
                        throw;
                    }
            }
            else
            {
                var firstHandler = (Delegate)existing;
                var first = (DirectSubscriptionAttachment)firstHandler.Target!;
                var sharing = new DirectSubscriptionSource(source, registration, firstHandler);
                sharing.Attach(first);
                sharing.Attach(attachment);
                registrations[key] = sharing;
            }
        }
        if (fences)
            Interlocked.MemoryBarrier();
        heardAtLast?.HeardAtLast(attachment);
        return attachment;
    }

    internal void Detach(DirectSubscriptionAttachment attachment)
    {
        if (attachment.Source is null)
            return;
        using (ObservedLock.Enter(registrationsAccess, null, LockKind.Registry))
            DetachWithAccess(attachment);
        Owed.TryAgain();
    }

    void DetachWithAccess(DirectSubscriptionAttachment attachment)
    {
        if (attachment.IsRemoved)
            return;
        var reporter = attachment.Observation!.LastingReporter;
        if (attachment.Source is DirectSubscriptionSource shared)
        {
            shared.Detach(attachment);
            if (shared.Attachments > 0)
                return;
            if (shared.Source is not ValueType)
                registrations.Remove(shared.Key);
            else if (valueSources!.TryGetValue(shared.Hash, out var bucket))
            {
                bucket.Remove(shared);
                if (bucket.Count == 0)
                    valueSources.Remove(shared.Hash);
            }
            if (shared.Refused)
                --refusedSources;
            shared.Release(this, reporter);
            return;
        }
        var source = attachment.Source;
        attachment.IsRemoved = true;
        attachment.Observation = null;
        var registration = RegistrationOf(attachment.Kind);
        if (registrations.Remove((source, registration), out var handler))
            LetGo(source, registration, (Delegate)handler, reporter);
    }
}
