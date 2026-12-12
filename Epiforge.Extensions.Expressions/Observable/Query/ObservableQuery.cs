namespace Epiforge.Extensions.Expressions.Observable.Query;

abstract class ObservableQuery :
    SyncDisposable,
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
    /// Holds what a query needs only while it defers notifications, created by the first mutation which defers them, so that a query which never changes allocates none of it
    /// </summary>
    sealed class NotificationDeferralState
    {
        internal int Depth;
        internal object? First;
        internal List<object>? Many;
        internal object? Second;
        internal object? Third;
        /// <summary>
        /// The first thing a handler threw while notifications were raised part way through a mutation, thrown once the outermost deferral scope has ended
        /// </summary>
        internal ExceptionDispatchInfo? Thrown;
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
    static Queue<Action>? deferredUntilChangeLocksReleased;

    /// <summary>
    /// Holds what this thread is to do once it holds no query's change lock and no other lock of a query counted by <see cref="QueryLockHold"/>, in the order it was asked
    /// </summary>
    [ThreadStatic]
    static Queue<Action>? deferredUntilQueryLocksReleased;

    /// <summary>
    /// Counts the change locks this thread holds, each time it holds one
    /// </summary>
    [ThreadStatic]
    static int heldChangeLocks;

    /// <summary>
    /// Counts the holds this thread has around a query's work under a lock other than its change lock which can run an element's own code, such as letting go of the query or finding a rank query by its element
    /// </summary>
    [ThreadStatic]
    static int heldQueryLocks;

    static long lastSequence;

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
    ObservableQuerySubscription? firstDependent;
    /// <summary>
    /// How many of the dependents are references to this query through which a consumer listens to it
    /// </summary>
    int handles;
    bool isInitialized;
    ObservableQuerySubscription? lastDependent;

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

    ILogger? ILockOwner.DeadlockLogger =>
        collectionObserver.TraceLogger;

    CollectionObserver? ILockOwner.DeadlockObserver =>
        collectionObserver;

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
    private protected bool DeferNotification(object eventArguments)
    {
        if (Volatile.Read(ref deferralState) is not { Depth: > 0 } state)
            return false;
        if (state.First is null)
            state.First = eventArguments;
        else if (state.Second is null)
            state.Second = eventArguments;
        else if (state.Third is null)
            state.Third = eventArguments;
        else
            (state.Many ??= []).Add(eventArguments);
        return true;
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
        state.First = null;
        state.Second = null;
        state.Third = null;
        state.Many = null;
        try
        {
            RaiseDeferredNotifications(first, second, third, many);
        }
        catch (Exception ex)
        {
            state.Thrown ??= ExceptionDispatchInfo.Capture(ex);
        }
    }

    /// <summary>
    /// Disposes of something a mutation let go of, going past what that throws, which is kept until the outermost deferral scope ends so that the mutation goes on to its end and the query goes on holding what its source does
    /// </summary>
    private protected void DisposeWhileMutating(IDisposable disposable)
    {
        try
        {
            disposable.Dispose();
        }
        catch (Exception ex)
        {
            KeepWhileMutating(ExceptionDispatchInfo.Capture(ex));
        }
    }

    /// <summary>
    /// Keeps what letting go of something threw during a mutation until the outermost deferral scope ends, so that the mutation goes on to its end and the query goes on holding what its source does; outside a mutation it is thrown at once
    /// </summary>
    private protected void KeepWhileMutating(ExceptionDispatchInfo? thrown)
    {
        if (thrown is null)
            return;
        if (Volatile.Read(ref deferralState) is { Depth: > 0 } state)
            state.Thrown ??= thrown;
        else
            thrown.Throw();
    }

    /// <summary>
    /// Disposes of something the query let go of, going past what that throws, the first exception being kept to be thrown once the query has let go of everything
    /// </summary>
    private protected static void DisposePastAThrow(IDisposable disposable, ref ExceptionDispatchInfo? thrown)
    {
        try
        {
            disposable.Dispose();
        }
        catch (Exception ex)
        {
            thrown ??= ExceptionDispatchInfo.Capture(ex);
        }
    }

    void EndNotificationDeferral()
    {
        var state = deferralState!;
        object? first = null, second = null, third = null;
        List<object>? many = null;
        ExceptionDispatchInfo? thrown = null;
        if (--state.Depth == 0)
        {
            first = state.First;
            second = state.Second;
            third = state.Third;
            many = state.Many;
            thrown = state.Thrown;
            state.First = null;
            state.Second = null;
            state.Third = null;
            state.Many = null;
            state.Thrown = null;
        }
        try
        {
            RaiseDeferredNotifications(first, second, third, many);
        }
        catch (Exception ex)
        {
            thrown ??= ExceptionDispatchInfo.Capture(ex);
        }
        finally
        {
#if IS_NET_9_0_OR_GREATER
            changeAccess!.Exit();
#else
            Monitor.Exit(changeAccess!);
#endif
            var deferredThrew = ChangeLockReleased();
            thrown ??= deferredThrew;
        }
        thrown?.Throw();
    }

    /// <summary>
    /// Runs the actions deferred until this thread holds no query's change lock, once it holds none, going past what each throws so that none is left queued, and yields the first exception for the caller to throw behind any it already holds
    /// </summary>
    static ExceptionDispatchInfo? ChangeLockReleased()
    {
        if (--heldChangeLocks != 0 || runningDeferredUntilChangeLocksReleased || deferredUntilChangeLocksReleased is not { Count: > 0 } actions)
            return null;
        runningDeferredUntilChangeLocksReleased = true;
        ExceptionDispatchInfo? thrown = null;
        try
        {
            while (actions.TryDequeue(out var action))
                try
                {
                    action();
                }
                catch (Exception ex)
                {
                    thrown ??= ExceptionDispatchInfo.Capture(ex);
                }
        }
        finally
        {
            runningDeferredUntilChangeLocksReleased = false;
        }
        return thrown;
    }

    /// <summary>
    /// Does the specified action once this thread holds no query's change lock and no other lock of a query counted by <see cref="QueryLockHold"/>, at once if it holds none now
    /// </summary>
    internal static void DeferUntilQueryLocksReleased(Action action)
    {
        if (heldQueryLocks == 0)
        {
            DeferUntilChangeLocksReleased(action);
            return;
        }
        (deferredUntilQueryLocksReleased ??= new()).Enqueue(action);
    }

    /// <summary>
    /// Counts a hold around a query's work under a lock other than its change lock which can run an element's own code, until disposed of, when what was deferred until this thread holds no such lock is done, or deferred further until it holds no change lock
    /// </summary>
    private protected readonly ref struct QueryLockHold
    {
        public QueryLockHold() =>
            ++heldQueryLocks;

        public void Dispose()
        {
            if (--heldQueryLocks != 0 || deferredUntilQueryLocksReleased is not { Count: > 0 } actions)
                return;
            ExceptionDispatchInfo? thrown = null;
            while (actions.TryDequeue(out var action))
                try
                {
                    DeferUntilChangeLocksReleased(action);
                }
                catch (Exception ex)
                {
                    thrown ??= ExceptionDispatchInfo.Capture(ex);
                }
            thrown?.Throw();
        }
    }

    /// <summary>
    /// Does the specified action once this thread holds no query's change lock, at once if it holds none now, so that an action which waits on another thread never waits there while holding a lock that thread may need to make a change
    /// </summary>
    internal static void DeferUntilChangeLocksReleased(Action action)
    {
        if (heldChangeLocks == 0 && !runningDeferredUntilChangeLocksReleased)
        {
            action();
            return;
        }
        (deferredUntilChangeLocksReleased ??= new()).Enqueue(action);
    }

    /// <summary>
    /// Reads something kept on the specified context, on the calling thread where it holds this query's change lock or runs on the context, since nothing kept there can change while either is so, and on the context otherwise
    /// </summary>
    private protected T ReadOnContext<T>(SynchronizationContext synchronizationContext, Func<T> read) =>
        HoldsOwnChanges || synchronizationContext == SynchronizationContext.Current ? read() : synchronizationContext.Send(read);

    /// <summary>
    /// Reads something kept on the specified context, on the calling thread where it holds this query's change lock or runs on the context, since nothing kept there can change while either is so, and on the context otherwise
    /// </summary>
    private protected void ReadOnContext(SynchronizationContext synchronizationContext, Action read)
    {
        if (HoldsOwnChanges || synchronizationContext == SynchronizationContext.Current)
            read();
        else
            synchronizationContext.Send(read);
    }

    internal void EnterChangeLock()
    {
        if (ChangeLockHolder is { } holder && !ReferenceEquals(holder, this))
        {
            holder.EnterChangeLock();
            return;
        }
        ObservedLock.EnterHeld(ChangeAccess, this, LockKind.Change);
        ++heldChangeLocks;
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
        ChangeLockReleased()?.Throw();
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
    /// Holds this query's own changes back for the lifetime of the returned scope, so that a change made and announced within it cannot interleave with a query being built over this one
    /// </summary>
    private protected OwnChangeHold HoldOwnChanges() =>
        new(this);

    /// <summary>
    /// Initializes this query once, holding the query's own monitor as the lock on its lifetime, which nothing outside the library can take since a query is handed out only behind a scoped wrapper, so that the lock allocates nothing
    /// </summary>
    internal void Initialize()
    {
        using (ObservedLock.Enter(this, this, LockKind.Lifetime))
        {
            if (isInitialized)
                return;
            OnInitialization();
            OnInitialized();
            isInitialized = true;
            collectionObserver.TraceLogger.WhenTracing()?.LogTrace(EventIds.Epiforge_Extensions_Expressions_QueryInitialized, "Initialized observation of {Query}", this);
        }
    }

    /// <summary>
    /// Delivers a notification to the queries derived from this one, in the order they subscribed, skipping any which subscribed after delivery began, since such a query was built from the state this notification describes and would otherwise take it twice
    /// </summary>
    private protected void NotifyDependents(object eventArguments)
    {
        var bound = Volatile.Read(ref dependentSequence);
        ExceptionDispatchInfo? thrown = null;
        NotifyDependents(eventArguments, bound, false, false, ref thrown);
        if (Volatile.Read(ref handles) != 0)
            NotifyDependents(eventArguments, bound, true, false, ref thrown);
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
        NotifyDependents(eventArguments, Volatile.Read(ref dependentSequence), true, isBoxedDictionaryChange, ref thrown);
        thrown?.Throw();
    }

    void NotifyDependents(object eventArguments, int bound, bool handle, bool isBoxedDictionaryChange, ref ExceptionDispatchInfo? thrown)
    {
        var current = Volatile.Read(ref firstDependent);
        while (current is not null && unchecked(current.Sequence - bound) <= 0)
        {
            var following = current.Next;
            if (!current.IsRemoved && current.IsHandle == handle)
                try
                {
                    if (eventArguments is NotifyCollectionChangedEventArgs collectionChangedEventArgs)
                        current.Dependent.OnDependencyCollectionChanged(current, collectionChangedEventArgs);
                    else if (eventArguments is PropertyChangedEventArgs propertyChangedEventArgs)
                        current.Dependent.OnDependencyPropertyChanged(current, propertyChangedEventArgs);
                    else if (eventArguments is PropertyChangingEventArgs propertyChangingEventArgs)
                        current.Dependent.OnDependencyPropertyChanging(current, propertyChangingEventArgs);
                    else if (ReferenceEquals(eventArguments, KeysChangedNotification))
                        current.Dependent.OnDependencyKeysChanged(current);
                    else if (isBoxedDictionaryChange)
                        current.Dependent.OnDependencyDictionaryChangedBoxed(current, (NotifyDictionaryChangedEventArgs<object?, object?>)eventArguments);
                    else
                        current.Dependent.OnDependencyDictionaryChanged(current, eventArguments);
                }
                catch (Exception ex)
                {
                    thrown ??= ExceptionDispatchInfo.Capture(ex);
                }
            current = following;
        }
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
            thrownWhileChanging ??= ExceptionDispatchInfo.Capture(ex);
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

    void RaiseDeferredNotifications(object? first, object? second, object? third, List<object>? many)
    {
        if (first is null)
            return;
        ExceptionDispatchInfo? thrown = null;
        RaiseNotification(first, ref thrown);
        if (second is not null)
        {
            RaiseNotification(second, ref thrown);
            if (third is not null)
            {
                RaiseNotification(third, ref thrown);
                if (many is not null)
                    for (int i = 0, ii = many.Count; i < ii; ++i)
                        RaiseNotification(many[i], ref thrown);
            }
        }
        thrown?.Throw();
    }

    /// <summary>
    /// Raises one deferred notification, keeping the first thing a handler throws so that the notifications deferred with it are raised as well
    /// </summary>
    void RaiseNotification(object eventArguments, ref ExceptionDispatchInfo? thrown)
    {
        try
        {
            RaiseNotification(eventArguments);
        }
        catch (Exception ex)
        {
            thrown ??= ExceptionDispatchInfo.Capture(ex);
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
            thrown ??= ExceptionDispatchInfo.Capture(ex);
        }
        try
        {
            NotifyDependents(e);
        }
        catch (Exception ex)
        {
            thrown ??= ExceptionDispatchInfo.Capture(ex);
        }
        try
        {
            base.OnPropertyChanged(e);
        }
        catch (Exception ex)
        {
            thrown ??= ExceptionDispatchInfo.Capture(ex);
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
            thrown ??= ExceptionDispatchInfo.Capture(ex);
        }
        try
        {
            base.OnPropertyChanging(e);
        }
        catch (Exception ex)
        {
            thrown ??= ExceptionDispatchInfo.Capture(ex);
        }
        thrown?.Throw();
    }

    /// <summary>
    /// Releases one observation of this query, one release at a time and never during initialization, since disposal ignores a call made while another is under way and a release ignored is an observation never released
    /// </summary>
    internal void Release()
    {
        using var queryLockHold = new QueryLockHold();
        using (ObservedLock.Enter(this, this, LockKind.Lifetime))
            Dispose();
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
            DisposePastAThrow(handle, ref alsoThrown);
            throw;
        }
        return handle;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    protected void RemovedFromCache() =>
        collectionObserver.TraceLogger.WhenTracing()?.LogTrace(EventIds.Epiforge_Extensions_Expressions_QueryDisposed, "Disposed observation of {Query}", this);

    /// <summary>
    /// Subscribes a query derived from this one to its notifications, which it will receive before any handler subscribed to this query's events
    /// </summary>
    internal ObservableQuerySubscription SubscribeDependent(IObservableQueryDependent dependent) =>
        Subscribe(dependent, false, true);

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

    ObservableQuerySubscription Subscribe(IObservableQueryDependent dependent, bool isHandle, bool observesChanges)
    {
        ArgumentNullException.ThrowIfNull(dependent);
        using (ObservedLock.Enter(ChildrenAccess, this, LockKind.Children))
        {
            if (isHandle)
                Volatile.Write(ref handles, handles + 1);
            if (observesChanges)
                Volatile.Write(ref changeObservers, changeObservers + 1);
            var sequence = unchecked(dependentSequence + 1);
            var subscription = new ObservableQuerySubscription(dependent, sequence, isHandle) { ObservesChanges = observesChanges };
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

    internal void UnsubscribeDependent(ObservableQuerySubscription subscription)
    {
        ArgumentNullException.ThrowIfNull(subscription);
        using (ObservedLock.Enter(ChildrenAccess, this, LockKind.Children))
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
}
