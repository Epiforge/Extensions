namespace Epiforge.Extensions.Expressions.Observable.Query;

/// <summary>
/// Where a test may act as a query delivers its changes, which nothing but a test sets
/// </summary>
static class ObservableQuerySeams
{
    /// <summary>
    /// Done with the synchronizing query about to apply a change of its source and that change, which a test uses to stand for a defect of the library in that apply
    /// </summary>
    internal static Action<object, object>? Applying = null;

    /// <summary>
    /// Done with the query a change is being delivered to, just before it is delivered, which a test uses to stand for a defect of the library in that query
    /// </summary>
    internal static Action<object>? Delivering = null;

    /// <summary>
    /// Done with a query about to tell a dependent everything it holds, once it has read the number of what it holds and before it tells any of it
    /// </summary>
    internal static Action<object>? DeliveringWhole = null;

    /// <summary>
    /// Done with what a query is announcing as a dependent takes the query up, once what is kept for the dependent has been found and before the announcement is added to it, which a test uses to have the dependent end taking the query up just then
    /// </summary>
    internal static Action<object>? Hearing = null;

    /// <summary>
    /// Asked with the query taking a change of its source by index, whether to take it as not fitting what the query holds, which a test uses to stand for a defect of the library putting the query out of step with its source
    /// </summary>
    internal static Func<object, bool>? OutOfStep = null;

    /// <summary>
    /// Done with the query raising a change of its contents and the name of the step of the raise about to run, which a test uses to stand for a defect of the library in that step
    /// </summary>
    internal static Action<object, string>? Raising = null;

    /// <summary>
    /// Done with a slice which is about to plan what to announce of a change of its source, which a test uses to have another thread change the source just then
    /// </summary>
    internal static Action<object>? Planning = null;

    /// <summary>
    /// Done with a query which reads through to others once it has taken a change of one of them and before it numbers its own, which a test uses to have another thread read it just then
    /// </summary>
    internal static Action<object>? Numbering = null;

    /// <summary>
    /// Done with a sequence or dictionary a query is taking up, between the two of hearing its changes and reading what it holds, which a test uses to have it change just then
    /// </summary>
    internal static Action<object>? TakingUp = null;

    /// <summary>
    /// Done with a sequence or dictionary a query has just read, before it finds how far into the changes of it that was, which a test uses to have it change just then
    /// </summary>
    internal static Action<object>? Read = null;
}

abstract class ObservableQuery :
    SyncDisposable,
    IHousekeepingReporter,
    IObservableQuery,
    ILockOwner
{
    /// <summary>
    /// Holds the locks under which one or more queries change, taken in the order the queries were constructed, until disposed of
    /// </summary>
    private protected readonly ref struct ChangeHold
    {
        internal ChangeHold(ObservableQuery? source)
        {
            if (source is null)
                return;
            if (!source.ChangesThroughOthers)
            {
                source.EnterChangeLock();
                single = source;
                return;
            }
            var queries = RentChangeLocks();
            source.CollectChangeLocks(queries);
            many = Order(queries);
        }

        internal ChangeHold(IEnumerable<ObservableQuery> sources)
        {
            var queries = RentChangeLocks();
            foreach (var source in sources)
                source.CollectChangeLocks(queries);
            many = Order(queries);
        }

        internal ChangeHold(ObservableQuery first, ObservableQuery? second)
        {
            if (!first.ChangesThroughOthers && (second is null || !second.ChangesThroughOthers))
            {
                if (second is not null && second.Sequence < first.Sequence)
                    (first, second) = (second, first);
                first.EnterChangeLock();
                single = first;
                if (second is not null && !ReferenceEquals(second, first))
                {
                    try
                    {
                        second.EnterChangeLock();
                    }
                    catch (Exception ex)
                    {
                        ExitChangeLocksPastAThrow([first], 1, ex);
                        throw;
                    }
                    this.second = second;
                }
                return;
            }
            var queries = RentChangeLocks();
            first.CollectChangeLocks(queries);
            second?.CollectChangeLocks(queries);
            many = Order(queries);
        }

        readonly List<ObservableQuery>? many;
        readonly ObservableQuery? second;
        readonly ObservableQuery? single;

        public void Dispose()
        {
            second?.ExitChangeLock();
            single?.ExitChangeLock();
            if (many is not null)
            {
                for (var i = many.Count - 1; i >= 0; --i)
                    many[i].ExitChangeLock();
                many.Clear();
                spareChangeLocks = many;
            }
        }

        /// <summary>
        /// Keeps the list a finished hold on this thread ordered its locks in for the next such hold, so that holding several locks allocates nothing once a thread has done it
        /// </summary>
        [ThreadStatic]
        static List<ObservableQuery>? spareChangeLocks;

        static List<ObservableQuery> RentChangeLocks()
        {
            if (spareChangeLocks is { } queries)
            {
                spareChangeLocks = null;
                return queries;
            }
            return [];
        }

        static List<ObservableQuery> Order(List<ObservableQuery> queries)
        {
            queries.Sort(static (x, y) => x.Sequence.CompareTo(y.Sequence));
            var distinct = 0;
            for (var i = 0; i < queries.Count; ++i)
                if (distinct == 0 || !ReferenceEquals(queries[distinct - 1], queries[i]))
                    queries[distinct++] = queries[i];
            queries.RemoveRange(distinct, queries.Count - distinct);
            var entered = 0;
            try
            {
                for (; entered < queries.Count; ++entered)
                    queries[entered].EnterChangeLock();
            }
            catch (Exception ex)
            {
                ExitChangeLocksPastAThrow(queries, entered, ex);
                queries.Clear();
                spareChangeLocks = queries;
                throw;
            }
            return queries;
        }

        /// <summary>
        /// Exits, latest first, the change locks a hold entered before entering the next one threw, so that a hold which could not be made leaves the thread holding none of its locks; what exiting throws is thrown with what entering threw, since neither may be lost
        /// </summary>
        static void ExitChangeLocksPastAThrow(IReadOnlyList<ObservableQuery> queries, int entered, Exception enteringThrew)
        {
            List<Exception>? exitingThrew = null;
            while (entered > 0)
                try
                {
                    queries[--entered].ExitChangeLock();
                }
                catch (Exception ex)
                {
                    (exitingThrew ??= []).Add(ex);
                }
            if (exitingThrew is not null)
                throw new AggregateException([enteringThrew, .. exitingThrew]);
        }
    }

    /// <summary>
    /// Holds a query's notifications back until the mutation which produced them has released the lock guarding its state, so that no subscriber ever runs while that lock is held
    /// </summary>
    private protected readonly ref struct NotificationDeferral
    {
        internal NotificationDeferral(ObservableQuery query)
        {
            this.query = query;
            query.BeginNotificationDeferral();
        }

        readonly ObservableQuery query;

        public void Dispose() =>
            query.EndNotificationDeferral();
    }

    /// <summary>
    /// Counts the calling thread as one holding a change lock until disposed of (see <see cref="BuildWithoutHolding"/>)
    /// </summary>
    private protected readonly ref struct BuildingScope
    {
        internal BuildingScope(MadeValues values)
        {
            this.values = values;
            ++heldChangeLocks;
            ObserverReports.Locked();
            values.Touch();
        }

        readonly MadeValues values;

        public void Dispose() =>
            ChangeLockReleased(values);
    }

    /// <summary>
    /// Holds a query's change lock while the thread which has its turn commits a step, deferring what the step announces, and on ending lets the lock go and only then raises what was deferred, to the queries which had subscribed when the step committed and to the handles
    /// </summary>
    private protected readonly ref struct CommitSection
    {
        internal CommitSection(ObservableQuery query)
        {
            this.query = query;
            query.BeginNotificationDeferral();
        }

        readonly ObservableQuery query;

        public void Dispose() =>
            query.EndCommitSection();
    }

    /// <summary>
    /// Holds what a query needs only while it defers notifications, created by the first mutation which defers them, so that a query which never changes allocates none of it
    /// </summary>
    sealed class NotificationDeferralState
    {
        internal int Depth;
        internal object? First;
        internal long FirstNumber;
        internal List<object>? Many;
        internal List<long>? ManyNumbers;
        internal object? Second;
        internal long SecondNumber;
        internal object? Third;
        internal long ThirdNumber;
        /// <summary>
        /// The first thing a handler threw while notifications were raised part way through a mutation, thrown once the outermost deferral scope has ended
        /// </summary>
        internal ExceptionDispatchInfo? Thrown;
        /// <summary>
        /// What the mutation let go of, disposed of once the outermost deferral scope has raised what it deferred, so that nothing a change still compares, nor anything it announces, has been disposed of meanwhile
        /// </summary>
        internal List<IDisposable?>? Leaving;
    }

    /// <summary>
    /// Holds the lock under which a query changes, without holding back the notifications raised while it is held, until disposed of
    /// </summary>
    private protected readonly ref struct OwnChangeHold
    {
        internal OwnChangeHold(ObservableQuery query)
        {
            query.EnterChangeLock();
            this.query = query;
        }

        readonly ObservableQuery query;

        public void Dispose() =>
            query.ExitChangeLock();
    }

    protected static readonly PropertyChangedEventArgs countPropertyChangedEventArgs = new(nameof(IReadOnlyList<>.Count));
    protected static readonly PropertyChangingEventArgs countPropertyChangingEventArgs = new(nameof(IReadOnlyList<>.Count));

    /// <summary>
    /// Holds what this thread is to do once it holds no query's change lock, in the order it was asked
    /// </summary>
    [ThreadStatic]
    static Queue<CarriedWork>? deferredUntilChangeLocksReleased;

    /// <summary>
    /// Counts the change locks this thread holds, each time it holds one
    /// </summary>
    [ThreadStatic]
    static int heldChangeLocks;

    static long lastSequence;

    /// <summary>
    /// The number of the change of contents a query is delivering to the query built over it which this thread is in, or zero where that change has none
    /// </summary>
    [ThreadStatic]
    static long deliveringNumber;
    /// <summary>
    /// The query whose change is being delivered with <see cref="deliveringNumber"/>
    /// </summary>
    [ThreadStatic]
    static ObservableQuery? deliveringQuery;

    /// <summary>
    /// Is set while this thread does what it deferred until it held no change lock, so that a lock taken and released by one of those actions does not start them again out of order
    /// </summary>
    [ThreadStatic]
    static bool runningDeferredUntilChangeLocksReleased;

    public ObservableQuery(CollectionObserver collectionObserver)
    {
        this.collectionObserver = collectionObserver;
        Logger = collectionObserver.TraceLogger;
    }

#if IS_NET_9_0_OR_GREATER
    Lock? changeAccess;
#else
    object? changeAccess;
#endif
#if IS_NET_9_0_OR_GREATER
    Lock? childrenAccess;
#else
    object? childrenAccess;
#endif
    protected readonly CollectionObserver collectionObserver;
    NotificationDeferralState? deferralState;
    /// <summary>
    /// Whether <see cref="SetBackedPropertyPastAThrow{T}"/> is storing a property, for <see cref="OnPropertyChanging(PropertyChangingEventArgs)"/> to keep what a handler throws until it has
    /// </summary>
    bool keepsWhatChangingThrows;
    /// <summary>
    /// What a handler of a property's changing threw while <see cref="SetBackedPropertyPastAThrow{T}"/> stored it
    /// </summary>
    ExceptionDispatchInfo? thrownWhileChanging;
    /// <summary>
    /// How many of the dependents are told of this query's changes in order to follow them
    /// </summary>
    int changeObservers;
    /// <summary>
    /// What an ordering gives <see cref="NotifyDependents(object)"/> to tell the queries derived from it that a key of one of its elements changed
    /// </summary>
    private protected static readonly object KeysChangedNotification = new();

    int dependentSequence;
    /// <summary>
    /// How many of the ways this query hears of changes an interrupt of a thread cut short, while any of which what it announces is dropped, since it announces everything once it has been told everything
    /// </summary>
    int cuts;
    /// <summary>
    /// The number of the last change each subscription which has passed changes by has passed by (see <see cref="ObservableQuerySubscription.HasPassed"/>)
    /// </summary>
    static readonly ConditionalWeakTable<ObservableQuerySubscription, StrongBox<long>> passedBy = new();
    /// <summary>
    /// The number of the last change of contents this query produced, counted under its change lock in the order produced, so that a query built over it can tell whether its changes reach it in that order
    /// </summary>
    long contentsNumber;
    ObservableQuerySubscription? firstDependent;
    /// <summary>
    /// How many of the dependents are references to this query through which a consumer listens to it
    /// </summary>
    int handles;
    bool isInitialized;
    ObservableQuerySubscription? lastDependent;
    /// <summary>
    /// The number to deliver with the change of contents being raised, which the raising thread sets just before it raises one
    /// </summary>
    long raisingNumber;
    /// <summary>
    /// Whether the thread which has this query's turn is in a take, during which what a commit section's raise throws is kept until the take has ended rather than cutting the take short
    /// </summary>
    bool keepsRaiseThrown;
    /// <summary>
    /// The first thing a commit section's raise threw during the take under way
    /// </summary>
    ExceptionDispatchInfo? raiseThrown;
    /// <summary>
    /// The last subscription, by sequence, a commit section's notifications are delivered to, set while the thread which committed raises them, and zero otherwise
    /// </summary>
    int raisingBound;
    bool raisesWithBound;
    /// <summary>
    /// The query a batch of whose notifications the calling thread is raising, and the last subscription, by sequence, of a query derived from it as the raising began, past which none of the batch is delivered, since a query built meanwhile read what the batch describes
    /// </summary>
    [ThreadStatic]
    static (ObservableQuery? Query, int Bound, bool SpansStep) deliveryBound;

    /// <summary>
    /// Is set once the query or observer which built this query has cached it, which it does only once the query is built, so that a query built while another thread cached one under the same key, and released for it, leaves that one in the cache
    /// </summary>
    internal bool IsCached;

    internal int Observations;

    /// <summary>
    /// Orders queries by construction, so that a query is later than every query it is built over and locks taken in this order are taken in the order changes flow
    /// </summary>
    internal readonly long Sequence = Interlocked.Increment(ref lastSequence);

    public virtual int CachedObservableQueries { get; } = 0;

    /// <summary>
    /// Gets the query whose lock this query changes under, which is another query only where that query alone ever changes this one and does so only while holding its own lock, so that such a query announces its changes without taking any
    /// </summary>
    private protected virtual ObservableQuery? ChangeLockHolder =>
        null;

    /// <summary>
    /// Gets whether reading this query reads other queries as they stand rather than only what this query has kept, so that holding this query still requires holding those
    /// </summary>
    internal virtual bool ChangesThroughOthers =>
        false;

    /// <summary>
    /// Gets the lock guarding what this query keeps of the queries built over it, which is its caches of them and its list of the queries derived from it, created by whichever first needs it, so that a query nothing is built over allocates none
    /// </summary>
#if IS_NET_9_0_OR_GREATER
    private protected Lock ChildrenAccess
#else
    private protected object ChildrenAccess
#endif
    {
        get
        {
            if (Volatile.Read(ref childrenAccess) is { } access)
                return access;
            access = new();
            return Interlocked.CompareExchange(ref childrenAccess, access, null) ?? access;
        }
    }

    public ICollectionObserver CollectionObserver =>
        collectionObserver;

    /// <summary>
    /// Gets the number of the last change of contents this query produced, which a query built over it reads with what it reads of it, under the same hold
    /// </summary>
    internal long ContentsNumber =>
        Volatile.Read(ref contentsNumber);

    /// <summary>
    /// Gets the number of the last change of contents this query produced, and whether it has shown more than that, which only a query which keeps no contents of its own does
    /// </summary>
    internal virtual (long Number, bool HasShownMore) ReadPosition() =>
        (ContentsNumber, false);

    /// <summary>
    /// Gets the number of the change of contents being delivered to the calling query, which it reads before anything else as it hears the change, or zero where the change has none
    /// </summary>
    private protected static long DeliveringNumber =>
        deliveringNumber;

    /// <summary>
    /// Gets the number of the change of the specified query's contents being delivered on the calling thread, to a query derived from it or through what a consumer listens to it through, or zero where none is
    /// </summary>
    internal static long DeliveringNumberOf(ObservableQuery? query) =>
        query is not null && ReferenceEquals(deliveringQuery, query) ? deliveringNumber : 0;

    /// <summary>
    /// Places a change of a source's contents, by the number it was delivered with (see <see cref="DeliveringNumber"/>), against the number of the last change of them the calling query has taken, so that a query which takes its source's changes one at a time takes each in the order the source made them, though a change made from within the delivery of another reaches it first: yields <c>false</c> for a change the query has taken already, by reading the source's contents as they came to stand after it, which it is to ignore; turns a change which reaches it ahead of one the source made before into a reset, which reads the source's contents again; and records the number of what the query takes, which for a reset is that of the source's contents as they stand (see <see cref="ContentsNumber"/>)
    /// </summary>
    private protected static bool PlaceSourceChange(ObservableQuery? source, long number, ref long heardNumber, ref NotifyCollectionChangedEventArgs e)
    {
        if (number != 0)
        {
            if (number <= heardNumber)
                return false;
            if (number != heardNumber + 1)
                e = new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Reset);
            heardNumber = number;
        }
        if (e.Action is NotifyCollectionChangedAction.Reset && source is not null)
            heardNumber = source.ContentsNumber;
        return true;
    }

    /// <summary>
    /// How many times a query which can only be evaluated whole evaluates what it first read without holding what it is built over, before it holds that to evaluate it once more, so that a source which never rests keeps no build from ending
    /// </summary>
    private protected const int EvaluationsBeforeHolding = 3;

    /// <summary>
    /// Gets how many changes of contents this query and everything it reads through have made, so that two reads of it which differ tell that something changed between them
    /// </summary>
    internal virtual long ChangesRead =>
        ContentsNumber;

    /// <summary>
    /// Gets whether no other thread is part way through changing this query or anything it reads through, found without waiting for one which is
    /// </summary>
    /// <remarks>
    /// Whatever a change did which could be read before it was numbered has been numbered by the time the change lock is let go of, so that one who reads this query and then finds it at rest, with the number it had before, has read no part of a change it is yet to hear of
    /// </remarks>
    internal virtual bool IsAtRest
    {
        get
        {
            if (ChangeLockHolder is { } holder && !ReferenceEquals(holder, this))
                return holder.IsAtRest;
            if (Interlocked.CompareExchange(ref changeAccess, null, null) is not { } access || HoldsOwnChanges)
                return true;
#if IS_NET_9_0_OR_GREATER
            if (!access.TryEnter())
                return false;
            access.Exit();
#else
            if (!Monitor.TryEnter(access))
                return false;
            Monitor.Exit(access);
#endif
            return true;
        }
    }

    /// <summary>
    /// Begins to deliver a change of contents of this query on the calling thread through an event of its own, yielding what is to be given back to <see cref="EndDelivering"/>
    /// </summary>
    private protected (long, ObservableQuery?) BeginDelivering(long number)
    {
        var outer = (deliveringNumber, deliveringQuery);
        (deliveringNumber, deliveringQuery) = (number, this);
        return outer;
    }

    private protected static void EndDelivering((long, ObservableQuery?) outer) =>
        (deliveringNumber, deliveringQuery) = outer;

    /// <summary>
    /// Gets whether what this query reads shows a change it has yet to hear of, which is so only of a query which keeps no contents of its own but reads those of the one query it is built over, from when that one changes until this one has heard
    /// </summary>
    internal virtual bool IsBehindWhatItReads =>
        false;

    ILogger? ILockOwner.DeadlockLogger =>
        collectionObserver.TraceLogger;

    /// <summary>
    /// Reports an exception which a handler of an event of the specified handle of this query threw, which the raise caught rather than let it leave the change; where the handler is that of a query reading the handle, that query reports it as what it threw taking a change
    /// </summary>
    internal void ReportHandlerFault(Exception exception, object? subject, IObservableQuery handle)
    {
        if (subject is ObservableQuery query && exception is not ThreadInterruptedException)
            query.ReportTakingFault(exception);
        else
            collectionObserver.Report(exception, ObserverFaultKind.ConsumerHandler, subject, handle);
    }

    bool ILockOwner.WaitsPastInterrupts =>
        HasTurn;

    /// <summary>
    /// Gets whether the calling thread has this query's turn, which it never does where the query takes its changes without one
    /// </summary>
    private protected virtual bool HasTurn =>
        false;

#if IS_NET_9_0_OR_GREATER
    private protected Lock? ExistingChildrenAccess =>
#else
    private protected object? ExistingChildrenAccess =>
#endif
        Volatile.Read(ref childrenAccess);

    /// <summary>
    /// Gets whether this thread holds exactly one change lock, which is how things stand while a query announces a change to one built directly over it, and not while a handler of one query's announcement is changing another
    /// </summary>
    private protected static bool HoldsOneChangeLock =>
        heldChangeLocks == 1;

    /// <summary>
    /// Gets whether the calling thread holds this query's own change lock
    /// </summary>
    private protected bool HoldsOwnChanges =>
#if IS_NET_9_0_OR_GREATER
        Volatile.Read(ref changeAccess) is { } access && access.IsHeldByCurrentThread;
#else
        Volatile.Read(ref changeAccess) is { } access && Monitor.IsEntered(access);
#endif

    /// <summary>
    /// Gets whether any query derived from this one, or any reference to it through which a consumer listens for its changes, is subscribed to it
    /// </summary>
    private protected bool HasChangeObservers =>
        Volatile.Read(ref changeObservers) != 0;

    /// <summary>
    /// Gets the lock under which this query changes and announces its changes, created by whichever first needs it, so that a query which never changes and is never built over allocates none
    /// </summary>
#if IS_NET_9_0_OR_GREATER
    Lock ChangeAccess
#else
    object ChangeAccess
#endif
    {
        get
        {
            if (Volatile.Read(ref changeAccess) is { } access)
                return access;
            access = new();
            return Interlocked.CompareExchange(ref changeAccess, access, null) ?? access;
        }
    }

    NotificationDeferralState DeferralState
    {
        get
        {
            if (Volatile.Read(ref deferralState) is { } state)
                return state;
            state = new();
            return Interlocked.CompareExchange(ref deferralState, state, null) ?? state;
        }
    }

    void BeginNotificationDeferral()
    {
        ObservedLock.EnterHeld(ChangeAccess, this, LockKind.Change);
        ++heldChangeLocks;
        ObserverReports.Locked();
        collectionObserver.Engine.Values.Touch();
        ++DeferralState.Depth;
    }

    /// <summary>
    /// Adds this query and every query reading this one reads through to the specified list
    /// </summary>
    internal virtual void CollectChangeLocks(List<ObservableQuery> queries) =>
        queries.Add(this);

    /// <summary>
    /// Holds this query's notifications back for the lifetime of the returned scope, raising them in the order they were produced once the outermost scope ends
    /// </summary>
    private protected NotificationDeferral DeferNotificationsUntilMutationCompletes() =>
        new(this);

    /// <summary>
    /// Records notification arguments to be raised when the outermost deferral scope ends, returning <c>false</c> when no deferral is in progress and the caller should raise them itself
    /// </summary>
    private protected bool DeferNotification(object eventArguments) =>
        DeferNotification(eventArguments, 0);

    /// <summary>
    /// Records notification arguments as <see cref="DeferNotification(object)"/> does, with the number of the change of contents they describe
    /// </summary>
    /// <remarks>
    /// What is recorded belongs to the thread holding the query's change lock, so that a thread without it, as one announcing that the query is disposed of while another commits a change to it, raises what it announces itself
    /// </remarks>
    private protected bool DeferNotification(object eventArguments, long number)
    {
        if (Volatile.Read(ref deferralState) is not { Depth: > 0 } state || !HoldsOwnChanges)
            return false;
        if (state.First is null)
        {
            state.First = eventArguments;
            state.FirstNumber = number;
        }
        else if (state.Second is null)
        {
            state.Second = eventArguments;
            state.SecondNumber = number;
        }
        else if (state.Third is null)
        {
            state.Third = eventArguments;
            state.ThirdNumber = number;
        }
        else
        {
            (state.Many ??= []).Add(eventArguments);
            (state.ManyNumbers ??= []).Add(number);
        }
        return true;
    }

    /// <summary>
    /// Numbers a change of contents this query has produced, and records it to be raised when the outermost deferral scope ends, returning <c>false</c> when no deferral is in progress, in which case the change is to be raised at once with <see cref="TakeRaisingNumber"/> as it is set
    /// </summary>
    private protected bool DeferNumberedNotification(object eventArguments)
    {
        var number = Interlocked.Increment(ref contentsNumber);
        if (DeferNotification(eventArguments, number))
            return true;
        raisingNumber = number;
        return false;
    }

    /// <summary>
    /// Takes the number of the change of contents about to be raised, which the thread raising it set
    /// </summary>
    private protected long TakeRaisingNumber()
    {
        var number = raisingNumber;
        raisingNumber = 0;
        return number;
    }

    /// <summary>
    /// Raises the notifications deferred so far by the outermost deferral scope, which a mutation producing more than one notification calls without holding the lock guarding its state between the steps that produce them, so that each notification is delivered while the query is as that notification leaves it rather than as the whole mutation leaves it; what a handler throws is kept until the outermost deferral scope ends, so that the mutation goes on to its end and the query goes on holding what its source does
    /// </summary>
    private protected void RaiseNotificationsDeferredSoFar()
    {
        if (Volatile.Read(ref deferralState) is not { Depth: 1 } state || state.First is not { } first)
            return;
        var second = state.Second;
        var third = state.Third;
        var many = state.Many;
        var numbers = (state.FirstNumber, state.SecondNumber, state.ThirdNumber, state.ManyNumbers);
        state.First = null;
        state.Second = null;
        state.Third = null;
        state.Many = null;
        state.ManyNumbers = null;
        if (Volatile.Read(ref cuts) != 0)
            return;
        try
        {
            RaiseDeferredNotifications(first, second, third, many, numbers);
        }
        catch (Exception ex)
        {
            Keep(ref state.Thrown, ex);
        }
    }

    /// <summary>
    /// Disposes of something a mutation let go of, with the query's lock held, going past what that throws, which is reported so that the mutation goes on to its end and the query goes on holding what its source does; during a mutation it is disposed of only once the outermost deferral scope has raised what it deferred, as is what it holds for an occurrence let go of
    /// </summary>
    private protected void DisposeWhileMutating(IDisposable disposable)
    {
        var state = Volatile.Read(ref deferralState) is { Depth: > 0 } deferring ? deferring : null;
        if (state is not null)
        {
            (state.Leaving ??= []).Add(disposable);
            return;
        }
        ExceptionDispatchInfo? thrown = null;
        DisposePastAThrow(disposable, ref thrown);
        KeepWhileMutating(thrown);
    }

    /// <summary>
    /// Reports what something threw during a mutation, by the role noted for it where it passed the consumer's code and otherwise as a defect of the library, so that the mutation goes on to its end and the query goes on holding what its source does; outside a mutation it is thrown at once
    /// </summary>
    private protected void KeepWhileMutating(ExceptionDispatchInfo? thrown)
    {
        if (thrown is null)
            return;
        if (Volatile.Read(ref deferralState) is { Depth: > 0 } state && thrown.SourceException is ThreadInterruptedException)
            Keep(ref state.Thrown, thrown);
        else if (Volatile.Read(ref deferralState) is { Depth: > 0 })
            Report(thrown.SourceException, ObserverFaultKind.LibraryDefect);
        else
            thrown.Throw();
    }

    /// <summary>
    /// Whether the take under way is the consumer's own call, letting go of the query, which keeps the first exception it catches to throw into that call
    /// </summary>
    private protected bool TakesForCall;

    /// <summary>
    /// Keeps an exception a take caught where the take is the consumer's own call and has kept none yet, to be thrown into that call once the take has done all it can, and otherwise reports it, so that no exception is lost and none leaves a change made by an object's event
    /// </summary>
    private protected void KeepOrReport(ref ExceptionDispatchInfo? kept, Exception exception)
    {
        if (TakesForCall && kept is null)
            kept = ExceptionDispatchInfo.Capture(exception);
        else if (exception is ThreadInterruptedException && keepsRaiseThrown)
            Keep(ref raiseThrown, exception);
        else
            Report(exception, ObserverFaultKind.LibraryDefect);
    }

    /// <summary>
    /// Determines whether a change of the source given by index fits a query which holds the specified number of occurrences, the take's guard against a defect of the library, which alone can put the two out of step once the hearing side has tested the change; a test may have it not fit
    /// </summary>
    private protected bool FitsHeld(NotifyCollectionChangedEventArgs e, int held)
    {
        if (ObservableQuerySeams.OutOfStep is { } outOfStep && outOfStep(this))
            return false;
        var oldCount = e.OldItems?.Count ?? 0;
        var newCount = e.NewItems?.Count ?? 0;
        return e.Action switch
        {
            NotifyCollectionChangedAction.Add => e.NewStartingIndex >= 0 && e.NewStartingIndex <= held,
            NotifyCollectionChangedAction.Remove or NotifyCollectionChangedAction.Replace => e.OldStartingIndex >= 0 && e.OldStartingIndex + oldCount <= held,
            NotifyCollectionChangedAction.Move => e.OldStartingIndex >= 0 && e.OldStartingIndex + oldCount <= held && e.NewStartingIndex >= 0 && e.NewStartingIndex + newCount <= held,
            _ => true
        };
    }

    /// <summary>
    /// Reports what this query threw as it applied a change of its source to what it holds, by the role noted for it and otherwise as a defect of the library, and yields what the query is to show in its fault until a copy of its source puts it right: what a comparison of the consumer's threw, or that the query is out of step, which is reported as well
    /// </summary>
    private protected Exception ReportApplyingFault(Exception exception)
    {
        var (kind, _) = HousekeepingFaults.RoleOf(exception, ObserverFaultKind.LibraryDefect);
        Report(exception, ObserverFaultKind.LibraryDefect);
        return kind is ObserverFaultKind.ConsumerComparison ? exception : ReportOutOfStep();
    }

    /// <summary>
    /// Makes and reports what a query out of step with its source shows, warning the observer's logger, and yields it for the query to show in its fault until a copy of its source puts it right
    /// </summary>
    private protected InvalidOperationException ReportOutOfStep()
    {
        var described = Described();
        var outOfStep = new InvalidOperationException($"{described} found what it holds out of step with its source, which only a defect of the library can cause; it follows its source again from a copy of it at the source's next change");
        Report(outOfStep, ObserverFaultKind.OwnerOutOfStep);
        collectionObserver.WarnQueryOutOfStep(described);
        return outOfStep;
    }

    /// <summary>
    /// Reports a chain of changes, each made by a handler of the change before it, which passed the bound on generations, warns the observer's logger, and raises what is kept where the thread holds no lock (R2-1); describing the query throws nothing here, so that the turn loses no change and nothing leaves it (R2-5)
    /// </summary>
    private protected void ReportHandlerLoop(int generations)
    {
        var described = Described();
        Report(new InvalidOperationException($"{described} has taken a chain of {generations} changes, each made by a handler of the change before it; the chain goes on, and is reported again each time its length doubles"), ObserverFaultKind.HandlerLoop);
        collectionObserver.WarnHandlerLoop(described, generations);
        ObserverReports.RaiseKeptAtTheLoop();
    }

    /// <summary>
    /// Describes this query for a report or a warning, by the name of its type where describing it throws, as describing it can run consumer code (an appended element's <see cref="object.ToString"/>); what that throws is passed over, as what the observer's logger throws is (R2-5)
    /// </summary>
    string Described()
    {
        try
        {
            return ToString() ?? GetType().Name;
        }
        catch (Exception ex) when (ex is not ThreadAbortException)
        {
            return GetType().Name;
        }
    }

    /// <summary>
    /// Reports an exception this query caught rather than let it leave a change, by the role noted for it where it passed the consumer's code, and otherwise as the specified kind
    /// </summary>
    private protected void Report(Exception exception, ObserverFaultKind otherwise)
    {
        var (kind, subject) = HousekeepingFaults.RoleOf(exception, otherwise);
        collectionObserver.Report(exception, kind, subject, ReportedAs.MakeReportHandle(), true);
    }

    /// <summary>
    /// Gets the query the reports of this one name, which is another only where this one is a part of it which the consumer never made
    /// </summary>
    private protected virtual ObservableQuery ReportedAs =>
        this;

    void IHousekeepingReporter.ReportHousekeeping(Exception exception, ObserverFaultKind kind, object? subject) =>
        collectionObserver.Report(exception, kind, subject, MakeReportHandle(), true);

    /// <summary>
    /// Observes an expression for this query, so that the observation, and anything built for it meanwhile, reports its housekeeping through this query on its collection observer; where the argument refused a handler before it arrived this time, as an element of which another occurrence arrives, its refusal is tried again (13.3(d)), since an observation of it the observer already holds is shared rather than built again
    /// </summary>
    [return: DisposeWhenDiscarded]
    private protected IObservableExpression<TArgument, TResult> ObserveForThis<TArgument, TResult>(Expression<Func<TArgument, TResult>> expression, TArgument argument)
    {
        using (new BuildingFor(this))
        {
            var engine = collectionObserver.Engine;
            var refusedBefore = engine.SourceNotifications.RefusalMark;
            var directRefusedBefore = engine.DirectSubscriptions.RefusalMark;
            var observation = collectionObserver.ExpressionObserver.ObserveWithoutOptimization(expression, argument);
            try
            {
                TryAgainRefusedThrough(observation, refusedBefore, directRefusedBefore);
            }
            catch
            {
                observation.Dispose();
                throw;
            }
            return observation;
        }
    }

    /// <summary>
    /// Lets go of whatever of the specified the query held for an occurrence, entering the query's lock for all of it at once, past interrupts, and leaves in the place of each what is left of it to be disposed of, yielding whatever was thrown, so that it keeps none of the others from being let go of and is reported once the lock has been let go; done by a query which holds anything so
    /// </summary>
    private protected virtual List<Exception>? LetGoOfHeldForOccurrences(List<IDisposable?> leaving) =>
        LetGoOfHeldForOccurrencesWithAccess(leaving);

    private protected static List<Exception>? LetGoOfHeldForOccurrencesWithAccess(List<IDisposable?> leaving)
    {
        List<Exception>? thrown = null;
        for (int i = 0, ii = leaving.Count; i < ii; ++i)
            if (leaving[i] is IHeldForOccurrence held)
            {
                leaving[i] = held.LetGo(out var exception);
                if (exception is not null)
                    (thrown ??= []).Add(exception);
            }
        return thrown;
    }

    /// <summary>
    /// Changes what the query keeps of something it lets go of, with the query's lock held, yielding what is left to be disposed of, if anything, which nothing the query keeps knows of any longer, so that it can be disposed of once the lock has been released; whatever is thrown meanwhile is handed to the caller rather than thrown
    /// </summary>
    IDisposable? LetGoWithAccess(IDisposable disposable, out Exception? thrown)
    {
        if (disposable is IHeldForOccurrence held)
            return held.LetGo(out thrown);
        thrown = null;
        return disposable;
    }

    /// <summary>
    /// Tries again what the objects an observation the query holds is attached to refused before, as another occurrence of its element arrives at a query which already holds the observation and so builds nothing for this occurrence (13.3(d))
    /// </summary>
    private protected void TryAgainRefusedBy(IObservableExpression observation)
    {
        using (new BuildingFor(this))
        {
            var engine = collectionObserver.Engine;
            TryAgainRefusedThrough(observation, engine.SourceNotifications.RefusalMark, engine.DirectSubscriptions.RefusalMark);
        }
    }

    /// <summary>
    /// Tries again what the objects an observation is attached to, or any node it reads is attached to, refused before the specified marks, found through the observation itself, so that no code of an object's runs to find its record, no record the observation is not attached to is visited, and an object the element only leads to is reached as the element itself is (13.3(d))
    /// </summary>
    void TryAgainRefusedThrough(IObservableExpression observation, long refusedBefore, long directRefusedBefore)
    {
        var engine = collectionObserver.Engine;
        if (observation is not IGathersRefused gathering || !engine.SourceNotifications.HoldsRefusals && !engine.DirectSubscriptions.HoldsRefusals)
            return;
        var gathered = new RefusedRecords();
        gathering.GatherRefused(gathered);
        if (gathered.Owners is { } owners)
            engine.SourceNotifications.TryAgain(owners, refusedBefore);
        if (gathered.Sources is { } sources)
            engine.DirectSubscriptions.TryAgain(sources, directRefusedBefore);
    }

    /// <summary>
    /// Reports what a synchronization context or callback this query delivers through threw as it was given a delivery, on the collection observer naming the query and the object whose code threw; what it was delivering waits for the query's next delivery
    /// </summary>
    private protected void ReportSynchronizationRefused(Exception exception, object? subject) =>
        collectionObserver.Report(exception, ObserverFaultKind.ConsumerSynchronization, subject, MakeReportHandle(), true);

    /// <summary>
    /// Reports what letting go of a handle to this query threw, which a handle's disposal reports rather than throws, as every disposal of the library does (R2-7)
    /// </summary>
    internal void ReportTeardownFault(Exception exception) =>
        Report(exception, ObserverFaultKind.LibraryDefect);

    /// <summary>
    /// Reports what this query threw as it took a change of its source or of an observation, by the role noted for it and otherwise as a defect of the library, so that neither the source nor whoever listens to the observation's observer is told of it as its own
    /// </summary>
    internal void ReportTakingFault(Exception exception) =>
        Report(exception, ObserverFaultKind.LibraryDefect);

    /// <summary>
    /// Makes a reference to this query for a report to hand to its handlers, which lets go of nothing of the query when disposed of, so that a handler which disposes of it costs no other holder of the query anything, and which the report disposes of once its handlers have returned
    /// </summary>
    private protected abstract IObservableQuery MakeReportHandle();

    /// <summary>
    /// Disposes of something the query let go of, with the query's lock held, going past what that throws, the first exception being kept to be thrown once the query has let go of everything and each later one reported
    /// </summary>
    private protected void DisposePastAThrow(IDisposable disposable, ref ExceptionDispatchInfo? thrown)
    {
        var leaving = LetGoWithAccess(disposable, out var exception);
        if (exception is not null)
            Keep(ref thrown, exception);
        if (leaving is null)
            return;
        try
        {
            leaving.Dispose();
        }
        catch (Exception ex)
        {
            Keep(ref thrown, ex);
        }
    }

    /// <summary>
    /// Keeps an exception in the place specified where none is kept there, and otherwise reports it, by the role noted for it, on the collection observer naming this query, so that past the first one kept to be thrown, none is lost (R2-4)
    /// </summary>
    private protected void Keep(ref ExceptionDispatchInfo? thrown, Exception exception)
    {
        Keep(ref thrown, ExceptionDispatchInfo.Capture(exception));
    }

    /// <summary>
    /// Subscribes a handler to an event of something the consumer owns through the event's accessor, whose throw is the consumer's: it is noted as that accessor's, naming the object, and thrown on
    /// </summary>
    private protected static void Subscribe(object owner, Action subscription)
    {
        var noted = HousekeepingFaults.Noted;
        try
        {
            subscription();
        }
        catch (Exception ex) when (HousekeepingFaults.Note(ex, ObserverFaultKind.EventAccessor, owner, noted))
        {
        }
    }

    /// <summary>
    /// Lets go of a handler of an event of something the consumer owns through the event's accessor, whose throw is the consumer's: it is noted as that accessor's, naming the object, and kept as <see cref="Keep(ref ExceptionDispatchInfo?, Exception)"/> keeps one, so that what remains to be let go of still is; a handler which an interrupt of the thread kept the accessor from taking off is taken off when the engine is next used
    /// </summary>
    private protected void LetGoOf(object owner, Action removal, ref ExceptionDispatchInfo? thrown)
    {
        var noted = HousekeepingFaults.Noted;
        try
        {
            removal();
        }
        catch (ThreadInterruptedException ex) when (OwedInterrupts.Owe(ex))
        {
            OweLettingGo(removal);
        }
        catch (Exception ex) when (HousekeepingFaults.Note(ex, ObserverFaultKind.EventAccessor, owner, noted))
        {
        }
        catch (Exception ex)
        {
            Keep(ref thrown, ex);
        }
    }

    /// <summary>
    /// Keeps the first exception of several, dropping the rest, save that an interrupt takes the place of one which is not, so that it is never what is dropped
    /// </summary>
    private protected static void KeepFirst(ref ExceptionDispatchInfo? thrown, Exception exception)
    {
        if (thrown is null || exception is ThreadInterruptedException && thrown.SourceException is not ThreadInterruptedException)
            thrown = ExceptionDispatchInfo.Capture(exception);
    }

    /// <summary>
    /// Keeps a captured exception as <see cref="Keep(ref ExceptionDispatchInfo?, Exception)"/> keeps one
    /// </summary>
    private protected void Keep(ref ExceptionDispatchInfo? thrown, ExceptionDispatchInfo captured)
    {
        if (thrown is null)
        {
            thrown = captured;
            return;
        }
        if (captured.SourceException is ThreadInterruptedException && thrown.SourceException is not ThreadInterruptedException)
            (thrown, captured) = (captured, thrown);
        Report(captured.SourceException, ObserverFaultKind.LibraryDefect);
    }

    void EndNotificationDeferral()
    {
        var state = deferralState!;
        object? first = null, second = null, third = null;
        List<object>? many = null;
        (long, long, long, List<long>?) numbers = default;
        ExceptionDispatchInfo? thrown = null;
        List<IDisposable?>? leaving = null;
        if (--state.Depth == 0)
        {
            (first, second, third, many, numbers, thrown) = TakeDeferred(state);
            if (Volatile.Read(ref cuts) != 0)
                first = null;
            leaving = state.Leaving;
            state.Leaving = null;
        }
        try
        {
            RaiseDeferredNotifications(first, second, third, many, numbers);
        }
        catch (Exception ex)
        {
            Keep(ref thrown, ex);
        }
        finally
        {
            DisposeLeaving(leaving);
#if IS_NET_9_0_OR_GREATER
            changeAccess!.Exit();
#else
            Monitor.Exit(changeAccess!);
#endif
            ChangeLockReleased(collectionObserver.Engine.Values);
        }
        thrown?.Throw();
    }

    /// <summary>
    /// Disposes of what a mutation let go of, once what it deferred has been raised, reporting what that throws as a mutation does
    /// </summary>
    void DisposeLeaving(List<IDisposable?>? leaving)
    {
        if (leaving is null)
            return;
        for (int i = 0, ii = leaving.Count; i < ii; ++i)
            if (leaving[i] is IHeldForOccurrence)
            {
                if (LetGoOfHeldForOccurrences(leaving) is { } thrown)
                    foreach (var exception in thrown)
                        if (!OwedInterrupts.Owe(exception))
                            Report(exception, ObserverFaultKind.LibraryDefect);
                break;
            }
        for (int i = 0, ii = leaving.Count; i < ii; ++i)
            try
            {
                leaving[i]?.Dispose();
            }
            catch (Exception ex) when (ex is not ThreadInterruptedException || !OweAgain(ex, leaving[i]!.Dispose))
            {
                Report(ex, ObserverFaultKind.LibraryDefect);
            }
    }

    static (object? First, object? Second, object? Third, List<object>? Many, (long, long, long, List<long>?) Numbers, ExceptionDispatchInfo? Thrown) TakeDeferred(NotificationDeferralState state)
    {
        var taken = (state.First, state.Second, state.Third, state.Many, (state.FirstNumber, state.SecondNumber, state.ThirdNumber, state.ManyNumbers), state.Thrown);
        state.First = null;
        state.Second = null;
        state.Third = null;
        state.Many = null;
        state.ManyNumbers = null;
        state.Thrown = null;
        return taken;
    }

    /// <summary>
    /// Ends a commit section: what the step deferred is taken off with the bound of the subscriptions it is to be delivered to, both under the change lock, which is then let go, and what was deferred is raised after, what a handler throws being thrown once it has all been raised
    /// </summary>
    void EndCommitSection()
    {
        Debug.Assert(ObserverReports.Counts(collectionObserver.Engine.Values), "a thread raises what a commit deferred without being counted, so that what is announced can be disposed of meanwhile");
        var state = deferralState!;
        object? first = null, second = null, third = null;
        List<object>? many = null;
        (long, long, long, List<long>?) numbers = default;
        ExceptionDispatchInfo? thrown = null;
        var bound = Volatile.Read(ref dependentSequence);
        List<IDisposable?>? leaving = null;
        if (--state.Depth == 0)
        {
            (first, second, third, many, numbers, thrown) = TakeDeferred(state);
            if (Volatile.Read(ref cuts) != 0)
                first = null;
            leaving = state.Leaving;
            state.Leaving = null;
        }
        try
        {
#if IS_NET_9_0_OR_GREATER
            changeAccess!.Exit();
#else
            Monitor.Exit(changeAccess!);
#endif
        }
        finally
        {
            ChangeLockReleased(collectionObserver.Engine.Values);
        }
        raisingBound = bound;
        raisesWithBound = true;
        try
        {
            RaiseDeferredNotifications(first, second, third, many, numbers);
        }
        catch (Exception ex)
        {
            Keep(ref thrown, ex);
        }
        finally
        {
            raisesWithBound = false;
            DisposeLeaving(leaving);
        }
        if (thrown is null)
            return;
        if (keepsRaiseThrown)
            Keep(ref raiseThrown, thrown);
        else
            thrown.Throw();
    }

    /// <summary>
    /// Takes a change in this query's turn with the specified action, keeping what each commit section's raise throws until the take has ended, so that a handler which throws costs the take none of its later steps and none of what it lets go of; what the take itself throws is thrown first, and otherwise the first thing a raise threw
    /// </summary>
    private protected void TakeKeepingRaiseThrown<TChange>(Action<TChange> take, TChange change)
    {
        keepsRaiseThrown = true;
        try
        {
            take(change);
        }
        catch
        {
            keepsRaiseThrown = false;
            raiseThrown = null;
            throw;
        }
        keepsRaiseThrown = false;
        var thrown = raiseThrown;
        raiseThrown = null;
        thrown?.Throw();
    }

    /// <summary>
    /// Holds this query's change lock while the thread which has its turn commits a step, raising what the step announces once the lock is let go
    /// </summary>
    private protected CommitSection BeginCommit() =>
        new(this);

    /// <summary>
    /// Runs the actions deferred until this thread holds no query's change lock, once it holds none, none of which throws here (see <see cref="CarriedWork"/>), the lock being counted as let go of by both counts of it before anything is run, and the thread being inside a call into the library until all have run, since what they tell of may have been made by the library, which disposes of it once no thread which could hold it is
    /// </summary>
    static void ChangeLockReleased(MadeValues values)
    {
        --heldChangeLocks;
        if (heldChangeLocks != 0 || runningDeferredUntilChangeLocksReleased || deferredUntilChangeLocksReleased is not { Count: > 0 } actions)
        {
            ObserverReports.Unlocked();
            return;
        }
        using var reports = new ObserverReports(values);
        ObserverReports.Unlocked();
        runningDeferredUntilChangeLocksReleased = true;
        try
        {
            while (actions.TryDequeue(out var action))
                action.Do();
        }
        finally
        {
            runningDeferredUntilChangeLocksReleased = false;
        }
    }

    /// <summary>
    /// Does the specified action once this thread holds no query's change lock, at once if it holds none now, so that an action which waits on another thread never waits there while holding a lock that thread may need to make a change; what the action throws is reported through the reporter specified, whichever it is
    /// </summary>
    internal static void DeferUntilChangeLocksReleased(MadeValues values, IHousekeepingReporter reporter, Action action)
    {
        if (heldChangeLocks == 0 && !runningDeferredUntilChangeLocksReleased)
        {
            new CarriedWork(values, reporter, action).Do();
            return;
        }
        (deferredUntilChangeLocksReleased ??= new()).Enqueue(new(values, reporter, OwedWork.Continuing(action)));
    }

    /// <summary>
    /// Reads something kept on the specified context, on the calling thread where it holds this query's change lock or runs on the context, since nothing kept there can change while either is so, and on the context otherwise
    /// </summary>
    private protected T ReadOnContext<T>(SynchronizationContext synchronizationContext, Func<T> read)
    {
        if (HoldsOwnChanges || ContextWork.IsOn(synchronizationContext))
            return read();
        return SendToContext(synchronizationContext, read);
    }

    T SendToContext<T>(SynchronizationContext synchronizationContext, Func<T> read)
    {
        var reader = Thread.CurrentThread;
        using var waiting = TurnWaits.BeginOutside(synchronizationContext);
        return synchronizationContext.Send(() =>
        {
            using var work = ContextWork.Begin(synchronizationContext);
            if (Thread.CurrentThread == reader)
            {
                TurnWaits.ArrivesWhereSent(synchronizationContext);
                return read();
            }
            var reading = new StrongBox<(Func<T> Read, T Value)>((read, default!));
            if (!OwedInterrupts.HandedOff(reading, static reading => reading.Value.Value = reading.Value.Read(), true, this))
                throw new InvalidOperationException(HandedOffGivenUp);
            return reading.Value.Value;
        });
    }

    /// <summary>
    /// Reads something kept on the specified context, on the calling thread where it holds this query's change lock or runs on the context, since nothing kept there can change while either is so, and on the context otherwise
    /// </summary>
    private protected void ReadOnContext(SynchronizationContext synchronizationContext, Action read)
    {
        if (HoldsOwnChanges || ContextWork.IsOn(synchronizationContext))
            read();
        else
            SendToContext(synchronizationContext, read);
    }

    void SendToContext(SynchronizationContext synchronizationContext, Action read)
    {
        var reader = Thread.CurrentThread;
        using var waiting = TurnWaits.BeginOutside(synchronizationContext);
        synchronizationContext.Send(() =>
        {
            using var work = ContextWork.Begin(synchronizationContext);
            if (Thread.CurrentThread == reader)
            {
                TurnWaits.ArrivesWhereSent(synchronizationContext);
                read();
            }
            else if (!OwedInterrupts.HandedOff(read, static read => read(), true, this))
                throw new InvalidOperationException(HandedOffGivenUp);
        });
    }

    /// <summary>
    /// What is reported, or thrown to a reader, where interrupts cut short work of the library's own on a thread it was handed so many times in a row that it was given up
    /// </summary>
    const string HandedOffGivenUp = "An interrupt cut short work of the library on a thread it was handed, such as a synchronization context's, 64 times in a row, so the work was given up: a query may not show what its source holds until the source next changes";

    /// <summary>
    /// Does work of this query's on a thread it was handed, the thread pool's or a synchronization context's, as <see cref="OwedInterrupts.HandedOff{TState}(TState, Action{TState}, bool, IHousekeepingReporter?)"/> describes, reporting where interrupts cut it short so many times in a row that it was given up
    /// </summary>
    private protected void HandedOff(Action work)
    {
        if (!OwedInterrupts.HandedOff(work, static work => work(), true, this))
            Report(new InvalidOperationException(HandedOffGivenUp), ObserverFaultKind.LibraryDefect);
    }

    /// <summary>
    /// Does work of this query's which the specified context was given to run, as <see cref="HandedOff(Action)"/> does
    /// </summary>
    private protected void HandedOff(SynchronizationContext synchronizationContext, Action work)
    {
        using var contextWork = ContextWork.Begin(synchronizationContext);
        HandedOff(work);
    }

    /// <summary>
    /// Yields a delegate which does work of this query's as <see cref="HandedOff(Action)"/> does, converting the work to a delegate once rather than each time it is done
    /// </summary>
    private protected Action HandingOff(Action work) =>
        () => HandedOff(work);

    internal void EnterChangeLock()
    {
        if (ChangeLockHolder is { } holder && !ReferenceEquals(holder, this))
        {
            holder.EnterChangeLock();
            return;
        }
        ObservedLock.EnterHeld(ChangeAccess, this, LockKind.Change);
        ++heldChangeLocks;
        ObserverReports.Locked();
        collectionObserver.Engine.Values.Touch();
    }

    internal void ExitChangeLock()
    {
        if (ChangeLockHolder is { } holder && !ReferenceEquals(holder, this))
        {
            holder.ExitChangeLock();
            return;
        }
#if IS_NET_9_0_OR_GREATER
        changeAccess!.Exit();
#else
        Monitor.Exit(changeAccess!);
#endif
        ChangeLockReleased(collectionObserver.Engine.Values);
    }

    /// <summary>
    /// Holds the specified query, and whatever it reads through, unchanged until the returned scope ends, so that what this query reads of it and its subscription to it describe the same moment
    /// </summary>
    private protected static ChangeHold HoldChangesOf(ObservableQuery? source) =>
        new(source);

    /// <summary>
    /// Holds the specified queries, and whatever they read through, unchanged until the returned scope ends
    /// </summary>
    private protected static ChangeHold HoldChangesOf(ObservableQuery first, ObservableQuery? second) =>
        new(first, second);

    /// <summary>
    /// Holds the specified queries, and whatever they read through, unchanged until the returned scope ends
    /// </summary>
    private protected static ChangeHold HoldChangesOf(IEnumerable<ObservableQuery> sources) =>
        new(sources);

    /// <summary>
    /// Counts the calling thread as one holding a change lock for the lifetime of the returned scope, though it holds none, as it builds this query, so that what waits until a thread holds none waits for the build as it does for one which holds what the query is built over throughout
    /// </summary>
    private protected BuildingScope BuildWithoutHolding() =>
        new(collectionObserver.Engine.Values);

    /// <summary>
    /// Holds this query's own changes back for the lifetime of the returned scope, so that a change made and announced within it cannot interleave with a query being built over this one
    /// </summary>
    private protected OwnChangeHold HoldOwnChanges() =>
        new(this);

    /// <summary>
    /// Does what interrupts of threads kept the query's observer, and every other it reads, from doing, as a consumer begins to read the query, and makes every other observer which counts the thread a reader of what this one makes
    /// </summary>
    internal void BeginRead()
    {
        collectionObserver.Engine.Owed.TryAgainToRead();
        ObserverReports.Reads(collectionObserver.Engine.Values);
    }

    /// <summary>
    /// Does what interrupts of threads kept the query's observer, and every other it reads, from doing, as a consumer uses the query otherwise than by reading it: adding or removing a handler; a disposal begins no such use, since it lets go of what is owed for what is disposed of rather than doing it, but does what is owed for everything else once it has taken a handler off a source
    /// </summary>
    internal void BeginUse() =>
        collectionObserver.Engine.Owed.TryAgainToRead();

    /// <summary>
    /// Initializes this query once, what that throws being forgotten as anything's where nothing of the library is there to report it, so that it is the consumer's to take
    /// </summary>
    internal void Initialize()
    {
        try
        {
            InitializeOnce();
        }
        catch (Exception ex) when (ex is not ThreadAbortException)
        {
            if (!ObserverReports.IsInside)
                HousekeepingFaults.Forget(ex);
            throw;
        }
    }

    /// <summary>
    /// Initializes this query once, holding the query's own monitor as the lock on its lifetime, which nothing outside the library can take since a query is handed out only behind a scoped wrapper, so that the lock allocates nothing
    /// </summary>
    void InitializeOnce()
    {
        using (ObservedLock.Enter(this, this, LockKind.Lifetime))
        {
            if (isInitialized)
                return;
            collectionObserver.Engine.Values.Touch();
            collectionObserver.Engine.Owed.TryAgainToRead();
            var lookUp = KeyLookUp.Begin();
            try
            {
                OnInitialization();
            }
            catch
            {
                lookUp.Dispose();
                if (Observations > 0)
                    try
                    {
                        Release();
                    }
                    catch (Exception ex)
                    {
                        Report(ex, ObserverFaultKind.LibraryDefect);
                    }
                throw;
            }
            lookUp.Dispose();
            OnInitialized();
            isInitialized = true;
            collectionObserver.TraceLogger.WhenTracing()?.LogTrace(EventIds.Epiforge_Extensions_Expressions_QueryInitialized, "Initialized observation of {Query}", this);
        }
    }

    /// <summary>
    /// Delivers a notification to the queries derived from this one, in the order they subscribed, skipping any which subscribed after delivery began, since such a query was built from the state this notification describes and would otherwise take it twice
    /// </summary>
    private protected void NotifyDependents(object eventArguments) =>
        NotifyDependents(eventArguments, 0);

    /// <summary>
    /// Delivers a notification to the queries derived from this one as <see cref="NotifyDependents(object)"/> does, with the number of the change of contents it describes, or zero where it describes none; a notification a commit section deferred goes only to those which had subscribed when the step committed
    /// </summary>
    private protected void NotifyDependents(object eventArguments, long number)
    {
        var bound = raisesWithBound ? raisingBound : Volatile.Read(ref dependentSequence);
        var dependentBound = !raisesWithBound && deliveryBound is var (query, began, _) && ReferenceEquals(query, this) ? began : bound;
        ExceptionDispatchInfo? thrown = null;
        var outer = (deliveringNumber, deliveringQuery);
        (deliveringNumber, deliveringQuery) = (number, this);
        try
        {
            NotifyDependents(eventArguments, dependentBound, false, false, ref thrown);
            if (Volatile.Read(ref handles) != 0)
                NotifyDependents(eventArguments, bound, true, false, ref thrown);
        }
        finally
        {
            (deliveringNumber, deliveringQuery) = outer;
        }
        thrown?.Throw();
    }

    /// <summary>
    /// Delivers a notification to the references to this query through which a consumer listens to it, and to no query derived from it, which a query does with a description of a change no query derived from it reads
    /// </summary>
    private protected void NotifyHandles(object eventArguments, bool isBoxedDictionaryChange)
    {
        if (Volatile.Read(ref handles) == 0)
            return;
        ExceptionDispatchInfo? thrown = null;
        NotifyDependents(eventArguments, raisesWithBound ? raisingBound : Volatile.Read(ref dependentSequence), true, isBoxedDictionaryChange, ref thrown);
        thrown?.Throw();
    }

    /// <summary>
    /// Delivers a notification to a dependent
    /// </summary>
    static void Deliver(ObservableQuerySubscription subscription, object eventArguments, bool isBoxedDictionaryChange)
    {
        if (eventArguments is NotifyCollectionChangedEventArgs collectionChangedEventArgs)
            subscription.Dependent.OnDependencyCollectionChanged(subscription, collectionChangedEventArgs);
        else if (eventArguments is PropertyChangedEventArgs propertyChangedEventArgs)
            subscription.Dependent.OnDependencyPropertyChanged(subscription, propertyChangedEventArgs);
        else if (eventArguments is PropertyChangingEventArgs propertyChangingEventArgs)
            subscription.Dependent.OnDependencyPropertyChanging(subscription, propertyChangingEventArgs);
        else if (ReferenceEquals(eventArguments, KeysChangedNotification))
            subscription.Dependent.OnDependencyKeysChanged(subscription);
        else if (isBoxedDictionaryChange)
            subscription.Dependent.OnDependencyDictionaryChangedBoxed(subscription, (NotifyDictionaryChangedEventArgs<object?, object?>)eventArguments);
        else
            subscription.Dependent.OnDependencyDictionaryChanged(subscription, eventArguments);
    }

    void NotifyDependents(object eventArguments, int bound, bool handle, bool isBoxedDictionaryChange, ref ExceptionDispatchInfo? thrown)
    {
        var current = Volatile.Read(ref firstDependent);
        while (current is not null && unchecked(current.Sequence - bound) <= 0)
        {
            var following = current.Next;
            if (!current.IsRemoved && current.IsHandle == handle && (!current.IsMarked || IsToBeDelivered(current, eventArguments)))
                try
                {
                    ObservableQuerySeams.Delivering?.Invoke(current.Dependent);
                    Deliver(current, eventArguments, isBoxedDictionaryChange);
                }
                catch (Exception ex) when (Cut(current, ex))
                {
                    OweWhole(current, ex);
                }
                catch (Exception ex)
                {
                    (current.Dependent as ObservableQuery ?? this).ReportTakingFault(ex);
                }
            current = following;
        }
    }

    /// <summary>
    /// Counts the elements a change of this query's contents brought, by which a build tells a chain of changes which goes on without end from the changes of many elements
    /// </summary>
    internal virtual int CountElementsBrought(object eventArguments) =>
        1;

    /// <summary>
    /// Gets the subscription to the source whose elements this query evaluates without holding the source as it first reads it, where it is one which does, looked at only where a thread would wait for this query
    /// </summary>
    private protected virtual ObservableQuerySubscription? EvaluatedSource =>
        null;

    /// <summary>
    /// Enters the lock under which this query takes what an observation of an element evaluates to, as <see cref="ObservedLock.Enter(object, ILockOwner?, LockKind)"/> does, yielding whether it was entered, which it is not where another thread holds it as it evaluates what this query first read, that thread then taking the observation once it has (see <see cref="TakeObservationsHeard"/>), so that the calling thread, whatever it holds, waits for none of that
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private protected bool TryEnterToTake(object access, object observation, out ObservedLock.MonitorScope entered)
    {
        if (!Monitor.TryEnter(access) && !WaitToTake(access, observation))
        {
            entered = default;
            return false;
        }
        ObserverReports.Locked();
        entered = new(access);
        return true;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    bool WaitToTake(object access, object observation)
    {
        if (EvaluatedSource?.Heard?.TryAddObservation(observation) is true)
            return false;
        LockWaits.Wait(access, this, LockKind.Access);
        return true;
    }

    /// <summary>
    /// Takes the observations which other threads had evaluate to something else as this query evaluated what it first read, each as it would have been taken then
    /// </summary>
    private protected static void TakeObservationsHeard(Queue<object>? observations, Action<object> take)
    {
        if (observations is not null)
            while (observations.TryDequeue(out var observation))
                take(observation);
    }

    /// <summary>
    /// Marks a subscription as cut short where what ended a delivery through it is an interrupt, yielding whether it is; asked as a filter, before anything the delivery was doing is unwound, so that a step it leaves half done announces nothing as it ends
    /// </summary>
    static bool Cut(ObservableQuerySubscription subscription, Exception exception)
    {
        if (exception is not ThreadInterruptedException)
            return false;
        if (subscription.Mark() && subscription.Dependent is ObservableQuery reader)
            Interlocked.Increment(ref reader.cuts);
        return true;
    }

    /// <summary>
    /// Marks the way this query hears of its source's changes as cut short where what ended its taking one is an interrupt, as <see cref="Cut(ObservableQuerySubscription, Exception)"/> does, yielding whether it did
    /// </summary>
    private protected static bool CutHearing(ObservableQuerySubscription? subscription, Exception exception) =>
        subscription is not null && Cut(subscription, exception);

    /// <summary>
    /// Owes a dependent everything this query holds, and the thread the interrupt which cut short what it was being told
    /// </summary>
    internal void OweWhole(ObservableQuerySubscription subscription, Exception exception)
    {
        var isInterrupt = OwedInterrupts.Owe(exception);
        var reader = subscription.Dependent as ObservableQuery ?? this;
        reader.collectionObserver.Engine.Owed.Owe(reader, () => DeliverWhole(subscription), reader.Sequence);
        if (!isInterrupt)
            Report(exception, ObserverFaultKind.LibraryDefect);
    }

    /// <summary>
    /// Determines whether a change is to be delivered through a subscription an interrupt has marked: not where it was cut short, in which case everything is delivered instead, once the calling thread has raised what it is raising, unless it is owed an interrupt itself; nor where the dependent read what the change left already; nor where the dependent is taking this query up, for which it is kept until it has
    /// </summary>
    /// <remarks>
    /// Where the thread building the dependent holds this query throughout, another thread announces nothing meanwhile but that this query is disposed of, which it announces without holding it and which no dependent acts on; that is delivered as ever rather than kept. Where it does not (see <see cref="HoldToEndTakingUp"/>), what every thread has this query announce is kept until that thread finds nothing left, which it may as another thread announces without holding this query; that thread is then told so by what it found to keep the change in, which is therefore read once
    /// </remarks>
    bool IsToBeDelivered(ObservableQuerySubscription subscription, object eventArguments)
    {
        var heard = subscription.Heard;
        if (subscription.IsTakingUp && (heard is { HearsEveryThread: true } || (ChangeLockHolder ?? this).HoldsOwnChanges))
        {
            ObservableQuerySeams.Hearing?.Invoke(eventArguments);
            if ((heard ?? (subscription.Heard = new(this))).TryAdd(eventArguments, deliveringNumber))
                return false;
        }
        if (subscription.IsCut)
        {
            if (!OwedInterrupts.IsOwed)
                DeferUntilChangeLocksReleased(collectionObserver.Engine.Values, this, () => DeliverWhole(subscription));
            return false;
        }
        var number = DeliveringNumberOf(this);
        if (number == 0 || !passedBy.TryGetValue(subscription, out var passed))
            return true;
        if (number <= Volatile.Read(ref passed.Value))
            return false;
        subscription.HasPassed = false;
        OwedInterrupts.Leaf(subscription, static subscription => passedBy.Remove(subscription));
        return true;
    }

    /// <summary>
    /// Tells a dependent everything this query holds, as it stands, where an interrupt cut short what it was being told, with this query held unchanged, and has the dependent announce everything in turn, whether or not any of it differs, since what it announced before may not have reached whoever listens to it
    /// </summary>
    /// <remarks>
    /// What the dependent announces goes on being dropped until it announces everything (see <see cref="AnnounceEverythingTold"/>), since a change another thread makes to it meanwhile follows changes nobody listening to it heard of
    /// </remarks>
    void DeliverWhole(ObservableQuerySubscription subscription)
    {
        if (!subscription.IsCut)
            return;
        using var reports = new ObserverReports(collectionObserver.Engine.Values);
        ObservableQuery? muted = null;
        try
        {
            using var changeHold = HoldChangesOf(this);
            var reader = subscription.Dependent as ObservableQuery;
            if (!subscription.Unmark())
                return;
            muted = reader;
            if (subscription.IsRemoved)
                return;
            PassBy(subscription, ContentsNumber);
            ObservableQuerySeams.DeliveringWhole?.Invoke(this);
            var outer = (deliveringNumber, deliveringQuery);
            (deliveringNumber, deliveringQuery) = (0, this);
            ExceptionDispatchInfo? thrown = null;
            try
            {
                TellWhole(subscription, ref thrown);
            }
            finally
            {
                (deliveringNumber, deliveringQuery) = outer;
            }
            if (thrown is not null)
                Cut(subscription, thrown.SourceException);
            if (reader is not null && !reader.IsSynchronizing)
            {
                muted = null;
                try
                {
                    reader.HaveEverythingToldAnnounced(subscription);
                }
                catch (Exception ex)
                {
                    Keep(ref thrown, ex);
                }
            }
            thrown?.Throw();
        }
        catch (Exception ex) when (Cut(subscription, ex))
        {
            OweWhole(subscription, ex);
        }
        catch (Exception ex)
        {
            Report(ex, ObserverFaultKind.LibraryDefect);
        }
        finally
        {
            if (muted is not null)
                Interlocked.Decrement(ref muted.cuts);
        }
    }

    /// <summary>
    /// Has a dependent which has read this query's contents as the change of the number specified left them pass by the changes up to that one which are yet to be delivered to it
    /// </summary>
    static void PassBy(ObservableQuerySubscription subscription, long number)
    {
        OwedInterrupts.Leaf((subscription, number), static passing => passedBy.AddOrUpdate(passing.subscription, new(passing.number)));
        subscription.HasPassed = true;
    }

    /// <summary>
    /// Has <see cref="AnnounceEverythingTold"/> done where this query announces its changes: at once, or, where it takes them in turn, in its turn, so that it overtakes nothing another thread is still announcing
    /// </summary>
    private protected virtual void HaveEverythingToldAnnounced(ObservableQuerySubscription subscription) =>
        AnnounceEverythingTold(subscription);

    /// <summary>
    /// Announces everything this query holds, once it has been told everything through the subscription specified, and from then on announces what it takes again; both with its change lock held, without which no other thread announces a change of it, so that none is announced to whoever has not heard everything before it; what a handler of this very thread changes meanwhile is announced as it is while any Reset is being announced: where this query takes its changes in turn, after everything has been, and otherwise at once, so that handlers yet to hear everything hear that change first
    /// </summary>
    private protected void AnnounceEverythingTold(ObservableQuerySubscription subscription)
    {
        var isMuted = true;
        try
        {
            using var changeHold = HoldOwnChanges();
            Interlocked.Decrement(ref cuts);
            isMuted = false;
            ExceptionDispatchInfo? thrown = null;
            AnnounceWhole(ref thrown);
            if (thrown is not null)
                Cut(subscription, thrown.SourceException);
            thrown?.Throw();
        }
        catch (Exception ex) when (Cut(subscription, ex))
        {
            throw;
        }
        finally
        {
            if (isMuted)
                Interlocked.Decrement(ref cuts);
        }
    }

    /// <summary>
    /// Gets whether this query announces only where something of the consumer's has it apply what it heard, so that it announces everything there itself, as <see cref="AnnounceWholeOwed"/> has it do
    /// </summary>
    private protected virtual bool IsSynchronizing =>
        false;

    /// <summary>
    /// Whether an interrupt cut short what this query was applying, so that it is to announce everything it holds once it has copied its source again
    /// </summary>
    volatile bool announcesWhole;

    /// <summary>
    /// Owes a synchronizing query a copy of its source, and the thread the interrupt, where it cut short what the query was applying
    /// </summary>
    private protected void OweCopy(ObservableQuery source, ObservableQuerySubscription subscription, Exception exception)
    {
        announcesWhole = true;
        source.OweWhole(subscription, exception);
    }

    /// <summary>
    /// Announces everything this query holds, once it has copied its source again, where an interrupt had cut short what it was applying
    /// </summary>
    private protected void AnnounceWholeOwed()
    {
        if (!announcesWhole)
            return;
        ExceptionDispatchInfo? thrown = null;
        AnnounceWhole(ref thrown);
        announcesWhole = false;
        thrown?.Throw();
    }

    /// <summary>
    /// Owes the calling thread the interrupt an exception is, and something an interrupt ended to be done again, yielding whether the exception is one
    /// </summary>
    private protected bool OweAgain(Exception exception, Action again)
    {
        if (!OwedInterrupts.Owe(exception))
            return false;
        collectionObserver.Engine.Owed.Owe(this, again, Sequence);
        return true;
    }

    /// <summary>
    /// Announces everything this query holds, whether or not it differs from what it last announced
    /// </summary>
    private protected void AnnounceWhole(ref ExceptionDispatchInfo? thrown)
    {
        using var changeHold = HoldOwnChanges();
        using var bounded = BoundDelivery();
        RaiseWhole(ref thrown);
    }

    /// <summary>
    /// Tells a dependent everything this query holds, through the subscription specified
    /// </summary>
    private protected abstract void TellWhole(ObservableQuerySubscription subscription, ref ExceptionDispatchInfo? thrown);

    /// <summary>
    /// Raises every announcement this query makes of what it holds, with its change lock held
    /// </summary>
    private protected abstract void RaiseWhole(ref ExceptionDispatchInfo? thrown);

    /// <summary>
    /// Numbers a change of contents about to be raised at once, with this query's change lock held
    /// </summary>
    private protected void NumberRaising() =>
        raisingNumber = Interlocked.Increment(ref contentsNumber);

    /// <summary>
    /// Does something, keeping what it throws so that whatever follows it is done as well
    /// </summary>
    private protected void KeepingThrown(Action step, ref ExceptionDispatchInfo? thrown)
    {
        try
        {
            step();
        }
        catch (Exception ex)
        {
            Keep(ref thrown, ex);
        }
    }

    /// <summary>
    /// Tells a dependent that a property has changed, as both announcements of it do
    /// </summary>
    private protected void TellOf(ObservableQuerySubscription subscription, PropertyChangingEventArgs changing, PropertyChangedEventArgs changed, ref ExceptionDispatchInfo? thrown)
    {
        KeepingThrown(() => subscription.Dependent.OnDependencyPropertyChanging(subscription, changing), ref thrown);
        KeepingThrown(() => subscription.Dependent.OnDependencyPropertyChanged(subscription, changed), ref thrown);
    }

    /// <summary>
    /// Raises both announcements of a property
    /// </summary>
    private protected void RaiseBothOf(PropertyChangingEventArgs changing, PropertyChangedEventArgs changed, ref ExceptionDispatchInfo? thrown)
    {
        KeepingThrown(() => RaisePropertyChanging(changing), ref thrown);
        KeepingThrown(() => RaisePropertyChanged(changed), ref thrown);
    }

    protected abstract void OnInitialization();

    /// <summary>
    /// Called once this query has been initialized, before it is handed to anyone who could subscribe to it
    /// </summary>
    private protected virtual void OnInitialized()
    {
    }

    /// <summary>
    /// Called as a property change is about to be raised, so that a query may first announce what the change implies of another property
    /// </summary>
    private protected virtual void OnRaisingPropertyChanged(PropertyChangedEventArgs e)
    {
    }

    protected override void OnPropertyChanged(PropertyChangedEventArgs e)
    {
        if (!DeferNotification(e))
            RaisePropertyChanged(e);
    }

    /// <remarks>
    /// Within <see cref="SetBackedPropertyPastAThrow{T}"/>, what a handler throws is kept and thrown once the property has been stored and its change announced
    /// </remarks>
    protected override void OnPropertyChanging(PropertyChangingEventArgs e)
    {
        if (DeferNotification(e))
            return;
        if (!keepsWhatChangingThrows)
        {
            RaisePropertyChanging(e);
            return;
        }
        try
        {
            RaisePropertyChanging(e);
        }
        catch (Exception ex)
        {
            Keep(ref thrownWhileChanging, ex);
        }
    }

    /// <summary>
    /// Stores a property and announces its change as <c>SetBackedProperty</c> does, except that what a handler of its changing throws keeps the value from neither being stored nor announced, and is thrown once it has been
    /// </summary>
    private protected bool SetBackedPropertyPastAThrow<T>(ref T field, in T value, PropertyChangingEventArgs changingEventArgs, PropertyChangedEventArgs changedEventArgs)
    {
        keepsWhatChangingThrows = true;
        bool changed;
        try
        {
            changed = SetBackedProperty(ref field, in value, changingEventArgs, changedEventArgs);
        }
        finally
        {
            keepsWhatChangingThrows = false;
        }
        var thrown = thrownWhileChanging;
        thrownWhileChanging = null;
        thrown?.Throw();
        return changed;
    }

    /// <summary>
    /// Stores a property and announces its change as <c>SetBackedPropertyPastAThrow</c> does, deciding by the comparer specified whether it changed
    /// </summary>
    private protected bool SetBackedPropertyByComparerPastAThrow<T>(ref T field, T value, IEqualityComparer<T> equalityComparer, PropertyChangingEventArgs changingEventArgs, PropertyChangedEventArgs changedEventArgs)
    {
        keepsWhatChangingThrows = true;
        bool changed;
        try
        {
            changed = SetBackedProperty(ref field, value, equalityComparer, changingEventArgs, changedEventArgs);
        }
        finally
        {
            keepsWhatChangingThrows = false;
        }
        var thrown = thrownWhileChanging;
        thrownWhileChanging = null;
        thrown?.Throw();
        return changed;
    }

    /// <summary>
    /// Has what the calling thread raises of this query, until the scope yielded is disposed of, delivered to no query derived from it which subscribes meanwhile, as one built by a handler of an earlier notification does, having read what is yet to be raised
    /// </summary>
    private protected DeliveryBound BoundDelivery()
    {
        var outer = deliveryBound;
        if (!outer.SpansStep || !ReferenceEquals(outer.Query, this))
            deliveryBound = (this, Volatile.Read(ref dependentSequence), false);
        return new(outer);
    }

    /// <summary>
    /// Bounds delivery as <see cref="BoundDelivery()"/> does for everything raised until the scope yielded is disposed of, by a query which is about to make one step of a change to a collection of its own, whose announcements it passes on once the collection has changed
    /// </summary>
    private protected DeliveryBound BoundDeliveryOfStep()
    {
        var outer = deliveryBound;
        deliveryBound = (this, Volatile.Read(ref dependentSequence), true);
        return new(outer);
    }

    /// <summary>
    /// Bounds delivery as <see cref="BoundDelivery()"/> does, by a bound found earlier
    /// </summary>
    private protected DeliveryBound BoundDelivery(int bound)
    {
        var outer = deliveryBound;
        deliveryBound = (this, bound, false);
        return new(outer);
    }

    /// <summary>
    /// The number and the bound of the step a collection of the query's own has made and is announcing, taken as it first announces anything of it, when it has changed already, and zero where it is announcing none; only touched with the query's change lock held
    /// </summary>
    (long Number, int Bound) stepOfOwnCollection;

    /// <summary>
    /// Notes that a collection of the query's own, whose announcements it passes on, has made a step it is about to announce, so that a query built as any of that is announced, which reads what the step left, reads the number of the step with it and is not told of the step
    /// </summary>
    private protected void NoteStepOfOwnCollection()
    {
        if (stepOfOwnCollection.Number == 0)
            stepOfOwnCollection = (Interlocked.Increment(ref contentsNumber), Volatile.Read(ref dependentSequence));
    }

    /// <summary>
    /// Takes the number and the bound <see cref="NoteStepOfOwnCollection"/> noted of the step whose description the query is about to pass on
    /// </summary>
    private protected (long Number, int Bound) TakeStepOfOwnCollection()
    {
        NoteStepOfOwnCollection();
        var step = stepOfOwnCollection;
        stepOfOwnCollection = default;
        return step;
    }

    /// <summary>
    /// Begins to make a change of the source to a collection of the query's own, which a handler of what the collection announces can do within another such change, whose step under way is put back as the scope yielded is disposed of
    /// </summary>
    private protected StepsOfOwnCollection BeginStepsOfOwnCollection() =>
        new(this);

    private protected readonly ref struct StepsOfOwnCollection
    {
        internal StepsOfOwnCollection(ObservableQuery query)
        {
            this.query = query;
            outer = query.stepOfOwnCollection;
            query.stepOfOwnCollection = default;
        }

        readonly (long Number, int Bound) outer;
        readonly ObservableQuery query;

        public void Dispose() =>
            query.stepOfOwnCollection = outer;
    }

    /// <summary>
    /// Has a change of contents numbered already raised with its number
    /// </summary>
    private protected void RaiseWithNumber(long number) =>
        raisingNumber = number;

    /// <summary>
    /// Puts back the bound on what the calling thread delivers, as it was before <see cref="BoundDelivery()"/>, as it is disposed of
    /// </summary>
    private protected readonly ref struct DeliveryBound((ObservableQuery? Query, int Bound, bool SpansStep) outer)
    {
        readonly (ObservableQuery? Query, int Bound, bool SpansStep) outer = outer;

        public void Dispose() =>
            deliveryBound = outer;
    }

    void RaiseDeferredNotifications(object? first, object? second, object? third, List<object>? many, (long First, long Second, long Third, List<long>? Many) numbers)
    {
        if (first is null)
            return;
        ExceptionDispatchInfo? thrown = null;
        using var bounded = BoundDelivery();
        RaiseNotification(first, numbers.First, ref thrown);
        if (second is not null)
        {
            RaiseNotification(second, numbers.Second, ref thrown);
            if (third is not null)
            {
                RaiseNotification(third, numbers.Third, ref thrown);
                if (many is not null)
                    for (int i = 0, ii = many.Count; i < ii; ++i)
                        RaiseNotification(many[i], numbers.Many is { } manyNumbers ? manyNumbers[i] : 0, ref thrown);
            }
        }
        thrown?.Throw();
    }

    /// <summary>
    /// Raises one deferred notification, with the number of the change of contents it describes, keeping the first thing a handler throws so that the notifications deferred with it are raised as well
    /// </summary>
    void RaiseNotification(object eventArguments, long number, ref ExceptionDispatchInfo? thrown)
    {
        try
        {
            raisingNumber = number;
            RaiseNotification(eventArguments);
        }
        catch (Exception ex)
        {
            Keep(ref thrown, ex);
        }
    }

    /// <summary>
    /// Raises the event which the specified deferred notification arguments describe
    /// </summary>
    private protected virtual void RaiseNotification(object eventArguments)
    {
        if (eventArguments is PropertyChangedEventArgs propertyChangedEventArgs)
            RaisePropertyChanged(propertyChangedEventArgs);
        else if (eventArguments is PropertyChangingEventArgs propertyChangingEventArgs)
            RaisePropertyChanging(propertyChangingEventArgs);
    }

    /// <remarks>
    /// What a handler or a query derived from this one throws keeps nothing after it from being told: the first thing thrown is thrown once everything has been
    /// </remarks>
    private protected void RaisePropertyChanged(PropertyChangedEventArgs e)
    {
        ExceptionDispatchInfo? thrown = null;
        try
        {
            OnRaisingPropertyChanged(e);
        }
        catch (Exception ex)
        {
            thrown = ExceptionDispatchInfo.Capture(ex);
        }
        try
        {
            NotifyDependents(e);
        }
        catch (Exception ex)
        {
            Keep(ref thrown, ex);
        }
        try
        {
            base.OnPropertyChanged(e);
        }
        catch (Exception ex)
        {
            Keep(ref thrown, ex);
        }
        thrown?.Throw();
    }

    /// <remarks>
    /// What a handler or a query derived from this one throws keeps nothing after it from being told: the first thing thrown is thrown once everything has been
    /// </remarks>
    private protected void RaisePropertyChanging(PropertyChangingEventArgs e)
    {
        ExceptionDispatchInfo? thrown = null;
        try
        {
            NotifyDependents(e);
        }
        catch (Exception ex)
        {
            thrown = ExceptionDispatchInfo.Capture(ex);
        }
        try
        {
            base.OnPropertyChanging(e);
        }
        catch (Exception ex)
        {
            Keep(ref thrown, ex);
        }
        thrown?.Throw();
    }

    /// <summary>
    /// Has a step of letting go of something, which an interrupt kept from being begun, done when the engine is next used, by whichever thread uses it, so that nothing is let go of twice and no other step is kept from being done; a step owed and cut again is owed again
    /// </summary>
    internal void OweLettingGo(Action step) =>
        collectionObserver.Engine.Owed.Owe(this, step);

    /// <summary>
    /// Has a release which an interrupt ended before it was counted done when the engine is next used, yielding that the query is not let go of yet
    /// </summary>
    internal bool OweRelease()
    {
        OweLettingGo(Release);
        return false;
    }

    /// <summary>
    /// Releases one observation of this query, one release at a time and never during initialization, since disposal ignores a call made while another is under way and a release ignored is an observation never released; a release ended by an interrupt before it is counted is owed whole
    /// </summary>
    internal void Release()
    {
        if (!ObservedLock.TryEnterUninterrupted(this, this, LockKind.Lifetime, out var entered))
        {
            OweRelease();
            return;
        }
        using (entered)
        {
            collectionObserver.Engine.Values.Touch();
            Dispose();
        }
    }

    /// <summary>
    /// Releases a query a thread built only to find the same query built and cached by another meanwhile, yielding the handle to the cached query the thread took instead; where releasing the one built throws, the handle taken is let go of before the exception is thrown, so that no observation of the cached query is left held by a handle nobody was given
    /// </summary>
    internal static THandle ReleaseLosingBuild<THandle>(ObservableQuery losing, THandle handle)
        where THandle : IDisposable
    {
        try
        {
            losing.Release();
        }
        catch
        {
            ExceptionDispatchInfo? alsoThrown = null;
            losing.DisposePastAThrow(handle, ref alsoThrown);
            if (alsoThrown is not null)
                losing.Report(alsoThrown.SourceException, ObserverFaultKind.LibraryDefect);
            throw;
        }
        return handle;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    protected void RemovedFromCache() =>
        collectionObserver.TraceLogger.WhenTracing()?.LogTrace(EventIds.Epiforge_Extensions_Expressions_QueryDisposed, "Disposed observation of {Query}", this);

    /// <summary>
    /// Subscribes a query derived from this one to its notifications, which it will receive before any handler subscribed to this query's events; one which takes this query up subscribes before it first reads it, with this query held, and is told nothing until it has (see <see cref="EndTakingUp"/>), and, where it is to evaluate what it read without holding this query, what every thread has this query announce is kept until then
    /// </summary>
    internal ObservableQuerySubscription SubscribeDependent(IObservableQueryDependent dependent, bool takesUp = false, bool hearsEveryThread = false) =>
        Subscribe(dependent, false, true, takesUp, hearsEveryThread);

    /// <summary>
    /// Ends a dependent's taking this query up once it has first read it, with this query still held: what this query announced since is delivered to the dependent in order, what taking one of them makes this query announce joining the end, and from then on this query delivers to it as it announces
    /// </summary>
    /// <param name="subscription">The dependent's subscription to this query</param>
    /// <param name="deliver">What the dependent does with each announcement, where it is not to be told of it as it is of any other</param>
    internal void EndTakingUp(ObservableQuerySubscription subscription, Action<object>? deliver = null)
    {
        using var unrefused = StackRoom.RefuseNothing();
        var passed = 0L;
        while (subscription.Heard is { } heard && heard.TryTake(out var eventArguments, out var number))
        {
            ThrowIfPastBound(subscription);
            var outer = (deliveringNumber, deliveringQuery);
            (deliveringNumber, deliveringQuery) = (number, this);
            try
            {
                if (deliver is null)
                    Deliver(subscription, eventArguments, false);
                else
                    deliver(eventArguments);
            }
            finally
            {
                (deliveringNumber, deliveringQuery) = outer;
            }
            if (heard.TryTakeReadNumber(ref passed))
                PassBy(subscription, passed);
        }
        subscription.Heard = null;
        subscription.IsTakingUp = false;
    }

    /// <summary>
    /// Ends a dependent's taking this query up as <see cref="EndTakingUp"/> does, where the dependent evaluated what it first read without holding this query, which is held again for just this
    /// </summary>
    internal void HoldToEndTakingUp(ObservableQuerySubscription subscription)
    {
        using var changeHold = HoldChangesOf(this);
        EndTakingUp(subscription);
    }

    /// <summary>
    /// Ends a dependent's taking this query up as <see cref="EndTakingUp"/> does, where the dependent reads this query as it stands whatever it is told, which is ahead of all but the last of what was announced: however much that is, the dependent is told everything this query holds, once, and again only where its reading that made this query announce more
    /// </summary>
    internal void EndTakingUpWhole(ObservableQuerySubscription subscription)
    {
        using var unrefused = StackRoom.RefuseNothing();
        while (IsToBeReadAgain(subscription))
        {
            var outer = (deliveringNumber, deliveringQuery);
            (deliveringNumber, deliveringQuery) = (0, this);
            ExceptionDispatchInfo? thrown = null;
            try
            {
                TellWhole(subscription, ref thrown);
            }
            finally
            {
                (deliveringNumber, deliveringQuery) = outer;
            }
            thrown?.Throw();
        }
    }

    /// <summary>
    /// Determines whether a dependent which is taking this query up, and has read it with this query held, is to read it again, since this query announced something as it did; where it did not, the dependent has ended taking it up
    /// </summary>
    internal bool IsToBeReadAgain(ObservableQuerySubscription subscription)
    {
        if (subscription.Heard is not { } heard || !heard.TryTakeAll())
        {
            subscription.Heard = null;
            subscription.IsTakingUp = false;
            return false;
        }
        ThrowIfPastBound(subscription);
        return true;
    }

    /// <summary>
    /// Throws where changes of this query, each made by what a dependent which is taking it up ran as it took one before, have passed the bound on them, since the build would otherwise never end; only the thread building the dependent makes any (see <see cref="IsToBeDelivered"/>)
    /// </summary>
    private protected void ThrowIfPastBound(ObservableQuerySubscription subscription)
    {
        if (subscription.Heard is { IsPastBound: true })
            throw new InvalidOperationException($"{(subscription.Dependent as ObservableQuery)?.Described()} cannot be built, since what it runs as it takes a change of {Described()} makes another, and has gone on doing so past the bound on such changes");
    }

    /// <summary>
    /// Subscribes a reference to this query, through which a consumer listens to it, to its notifications, which it will receive once every query derived from this one has and before any handler subscribed to this query's own events, so that what a consumer's handler finds has been brought up to date, and what one consumer's handler throws keeps no other reference from being told
    /// </summary>
    internal ObservableQuerySubscription SubscribeHandle(IObservableQueryDependent handle, bool observesChanges = true) =>
        Subscribe(handle, true, observesChanges);

    /// <summary>
    /// Sets whether a reference to this query through which a consumer listens is told of its changes in order to follow them, which it is while a handler of those changes is subscribed to it
    /// </summary>
    internal void SetObservesChanges(ObservableQuerySubscription subscription, bool observesChanges)
    {
        using (ObservedLock.Enter(ChildrenAccess, this, LockKind.Children))
        {
            if (subscription.IsRemoved || subscription.ObservesChanges == observesChanges)
                return;
            subscription.ObservesChanges = observesChanges;
            Volatile.Write(ref changeObservers, changeObservers + (observesChanges ? 1 : -1));
        }
    }

    ObservableQuerySubscription Subscribe(IObservableQueryDependent dependent, bool isHandle, bool observesChanges, bool takesUp = false, bool hearsEveryThread = false)
    {
        ArgumentNullException.ThrowIfNull(dependent);
        if (!isHandle && dependent is ObservableQuery reader)
            collectionObserver.Engine.Values.AddReader(reader.collectionObserver.Engine.Values);
        using (ObservedLock.Enter(ChildrenAccess, this, LockKind.Children))
        {
            if (isHandle)
                Volatile.Write(ref handles, handles + 1);
            if (observesChanges)
                Volatile.Write(ref changeObservers, changeObservers + 1);
            var sequence = unchecked(dependentSequence + 1);
            var subscription = new ObservableQuerySubscription(dependent, sequence, isHandle) { ObservesChanges = observesChanges, IsTakingUp = takesUp, Heard = hearsEveryThread ? new(this, true) : null };
            subscription.Previous = lastDependent;
            if (lastDependent is null)
                Volatile.Write(ref firstDependent, subscription);
            else
                lastDependent.Next = subscription;
            lastDependent = subscription;
            Volatile.Write(ref dependentSequence, sequence);
            return subscription;
        }
    }

    /// <summary>
    /// Gets the query a scoped collection query stands for
    /// </summary>
    private protected static ObservableQuery Unscoped<T>(IObservableCollectionQuery<T> query) =>
        query is ScopedObservableCollectionQuery<T> scoped ? scoped.query : (ObservableQuery)query;

    /// <summary>
    /// Gets the query a scoped dictionary query stands for
    /// </summary>
    private protected static ObservableQuery Unscoped<TKey, TValue>(IObservableDictionaryQuery<TKey, TValue> query)
        where TKey : notnull =>
        query is ScopedObservableDictionaryQuery<TKey, TValue> scoped ? scoped.query : (ObservableQuery)query;

    /// <summary>
    /// Lets go of what this query took, once the last observation of it is released and nothing can be given it again, which a query taking a lock to do so does here, so that it can be owed apart from the release
    /// </summary>
    private protected virtual void TearDown()
    {
    }

    /// <summary>
    /// Enters the lock under which this query tears itself down, yielding whether it was entered, the whole of <see cref="TearDown"/> being owed where an interrupt ended the wait
    /// </summary>
    private protected bool TryEnterToTearDown(object access, out ObservedLock.MonitorScope entered)
    {
        if (ObservedLock.TryEnterUninterrupted(access, this, LockKind.Access, out entered))
            return true;
        OweLettingGo(TearDown);
        return false;
    }

    /// <summary>
    /// Ends a subscription to this query's notifications, which is owed where an interrupt ended the wait to do so
    /// </summary>
    internal void UnsubscribeDependent(ObservableQuerySubscription? subscription)
    {
        if (subscription is null)
            return;
        if (!ObservedLock.TryEnterUninterrupted(ChildrenAccess, this, LockKind.Children, out var entered))
        {
            OweUnsubscribing(subscription);
            return;
        }
        using (entered)
        {
            if (subscription.IsRemoved)
                return;
            subscription.IsRemoved = true;
            if (subscription.IsHandle)
                Volatile.Write(ref handles, handles - 1);
            if (subscription.ObservesChanges)
                Volatile.Write(ref changeObservers, changeObservers - 1);
            if (subscription.Previous is null)
                Volatile.Write(ref firstDependent, subscription.Next);
            else
                subscription.Previous.Next = subscription.Next;
            if (subscription.Next is null)
                lastDependent = subscription.Previous;
            else
                subscription.Next.Previous = subscription.Previous;
            subscription.Previous = null;
        }
    }

    void OweUnsubscribing(ObservableQuerySubscription subscription) =>
        OweLettingGo(() => UnsubscribeDependent(subscription));
}
