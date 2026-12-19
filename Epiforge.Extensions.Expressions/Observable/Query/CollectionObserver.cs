namespace Epiforge.Extensions.Expressions.Observable.Query;

/// <inheritdoc/>
public class CollectionObserver :
    ICollectionObserver,
    IHandlerFaultReporter,
    IHousekeepingReporter,
    ILockOwner
{
    /// <summary>
    /// Initializes a new instance of <see cref="CollectionObserver"/>
    /// </summary>
    public CollectionObserver() :
        this(new ExpressionObserver())
    {
    }

    /// <summary>
    /// Initializes a new instance of <see cref="CollectionObserver"/> using the specified <paramref name="expressionObserver"/> for predicates, selectors, and transforms
    /// </summary>
    /// <param name="expressionObserver">The expression observer to use for predicates, selectors, and transforms</param>
    public CollectionObserver(IExpressionObserver expressionObserver)
    {
        ArgumentNullException.ThrowIfNull(expressionObserver);
        ExpressionObserver = expressionObserver;
        Engine = expressionObserver is ExpressionObserver observer ? observer.Engine : new(expressionObserver);
        TraceLogger = Engine.TraceLogger;
    }

    /// <summary>
    /// Gets the engine which compiles and builds what the queries observe by subscribing directly to their change sources, which is that of the expression observer where it is this library's own, so that the queries and that observer's own observations share what either compiled and registered, and otherwise one of this collection observer's own reading that observer's policy
    /// </summary>
    internal readonly DirectEngine Engine;

    /// <summary>
    /// Gets the logger the queries' own traces are written through, which is the expression observer's logger made unable to throw
    /// </summary>
    internal readonly ILogger? TraceLogger;

    ILogger? ILockOwner.DeadlockLogger =>
        TraceLogger;

    CollectionObserver? ILockOwner.DeadlockObserver =>
        this;

    bool ILockOwner.WaitsPastInterrupts =>
        false;

    /// <summary>
    /// Occurs when threads are found waiting in a cycle for locks of the library, at least one of them a lock of a query this observer made, each thread holding the lock the one before it waits for; it is raised on the thread pool, once for each such cycle, while the threads in it go on waiting, since the library cannot free them without leaving what they were doing half done
    /// </summary>
    /// <remarks>
    /// Every handler is called whatever one of them throws, and what a handler throws is reported on <see cref="UnhandledException"/> as <see cref="ObserverFaultKind.ConsumerHandler"/>, naming no query
    /// </remarks>
    public event EventHandler<QueriesDeadlockedEventArgs>? QueriesDeadlocked
    {
        add => EventHandlers.Add(ref queriesDeadlocked, value);
        remove => EventHandlers.Remove(ref queriesDeadlocked, value);
    }

    EventHandler<QueriesDeadlockedEventArgs>[]? queriesDeadlocked;

    internal void OnQueriesDeadlocked(QueriesDeadlockedEventArgs e)
    {
        if (Volatile.Read(ref queriesDeadlocked) is not { } handlers)
            return;
        foreach (var handler in handlers)
            try
            {
                using (OwedInterrupts.BeginConsumersCode())
                    handler(this, e);
            }
            catch (Exception ex) when (ex is not ThreadAbortException)
            {
                Report(ex, ObserverFaultKind.ConsumerHandler, handler.Target, null);
            }
    }

    void IHandlerFaultReporter.ReportHandlerFault(Exception exception, Delegate handler) =>
        Report(exception, ObserverFaultKind.ConsumerHandler, handler.Target, null);

    /// <summary>
    /// Occurs when a query this observer made, or this observer, catches an exception rather than let it leave a change, or makes one to report a condition: a handler of the query's events which threw, or of <see cref="QueriesDeadlocked"/>, whose report names no query; the disposal of a value it let go of; an event accessor of an object it listens to; the synchronization context or callback a synchronizing query was given, which threw as the query delivered to it; a defect of the library; the query out of step with its source; or a chain of handlers' changes past the library's bound, each reported as its <see cref="ObserverFaultKind"/>; it is raised once for each exception, once the call into the library on which it arose has returned, and an exception no handler marks as handled is thrown on the thread pool
    /// </summary>
    public event EventHandler<CollectionObserverUnhandledExceptionEventArgs>? UnhandledException;

    internal void OnUnhandledException(CollectionObserverUnhandledExceptionEventArgs e) =>
        UnhandledException?.Invoke(this, e);

    /// <summary>
    /// Reports an exception a query of this observer caught rather than let it leave a change
    /// </summary>
    internal void Report(Exception exception, ObserverFaultKind kind, object? subject, IObservableQuery? query, bool ownsQuery = false) =>
        ObserverReports.Report(new CollectionObserverUnhandledExceptionEventArgs(this, exception, kind, subject, query, ownsQuery));

    void IHousekeepingReporter.ReportHousekeeping(Exception exception, ObserverFaultKind kind, object? subject) =>
        Report(exception, kind, subject, null);

    readonly Dictionary<IEnumerable, ObservableQuery> cachedEnumerableObservableCollections = new(ReferenceEqualityComparer.Instance);
    readonly Dictionary<IEnumerable, ObservableQuery> cachedGenericEnumerableObservableCollections = new(ReferenceEqualityComparer.Instance);
    readonly Dictionary<IEnumerable, ObservableQuery> cachedGenericListObservableCollections = new(ReferenceEqualityComparer.Instance);
    readonly Dictionary<IEnumerable, ObservableQuery> cachedListObservableCollections = new(ReferenceEqualityComparer.Instance);
    readonly Dictionary<IEnumerable, ObservableQuery> cachedReadOnlyDictionaryObservableDictionaries = new(ReferenceEqualityComparer.Instance);
    readonly Dictionary<IEnumerable, ObservableQuery> cachedReadOnlyListObservableCollections = new(ReferenceEqualityComparer.Instance);
#if IS_NET_9_0_OR_GREATER
    readonly Lock cachedEnumerableObservableCollectionsAccess = new();
    readonly Lock cachedGenericEnumerableObservableCollectionsAccess = new();
    readonly Lock cachedGenericListObservableCollectionsAccess = new();
    readonly Lock cachedListObservableCollectionsAccess = new();
    readonly Lock cachedReadOnlyDictionaryObservableDictionariesAccess = new();
    readonly Lock cachedReadOnlyListObservableCollectionsAccess = new();
#else
    readonly object cachedEnumerableObservableCollectionsAccess = new();
    readonly object cachedGenericEnumerableObservableCollectionsAccess = new();
    readonly object cachedGenericListObservableCollectionsAccess = new();
    readonly object cachedListObservableCollectionsAccess = new();
    readonly object cachedReadOnlyDictionaryObservableDictionariesAccess = new();
    readonly object cachedReadOnlyListObservableCollectionsAccess = new();
#endif

    /// <inheritdoc/>
    public int CachedObservableQueries
    {
        get
        {
            var count = 0;
            using (ObservedLock.Enter(cachedEnumerableObservableCollectionsAccess, this, LockKind.Cache))
                count += cachedEnumerableObservableCollections.Values.Sum(query => 1 + query.CachedObservableQueries);
            using (ObservedLock.Enter(cachedGenericEnumerableObservableCollectionsAccess, this, LockKind.Cache))
                count += cachedGenericEnumerableObservableCollections.Values.Sum(query => 1 + query.CachedObservableQueries);
            using (ObservedLock.Enter(cachedGenericListObservableCollectionsAccess, this, LockKind.Cache))
                count += cachedGenericListObservableCollections.Values.Sum(query => 1 + query.CachedObservableQueries);
            using (ObservedLock.Enter(cachedListObservableCollectionsAccess, this, LockKind.Cache))
                count += cachedListObservableCollections.Values.Sum(query => 1 + query.CachedObservableQueries);
            using (ObservedLock.Enter(cachedReadOnlyDictionaryObservableDictionariesAccess, this, LockKind.Cache))
                count += cachedReadOnlyDictionaryObservableDictionaries.Values.Sum(query => 1 + query.CachedObservableQueries);
            using (ObservedLock.Enter(cachedReadOnlyListObservableCollectionsAccess, this, LockKind.Cache))
                count += cachedReadOnlyListObservableCollections.Values.Sum(query => 1 + query.CachedObservableQueries);
            return count;
        }
    }

    /// <inheritdoc/>
    public IExpressionObserver ExpressionObserver { get; }

    /// <summary>
    /// Yields what evaluates a lambda where nothing it reads can change but named members of its argument, announced by the argument's own property changes, and subexpressions reading nothing of the argument, which are shared, and where one state serves every argument, so that whoever listens to each argument and to what is shared, and evaluates again, observes the lambda without an observation of each argument; otherwise nothing
    /// </summary>
    /// <remarks>
    /// Whether a query observes its elements itself is said by <see cref="DirectEngine.ObservesElementsDirectly"/>, which follows the expression observer's option for this library's own observer and is false for any other. What is asked here is something only the engine of this library's own observer has: a lambda compiled so that one state can serve every argument. A query asks this only where <see cref="DirectEngine.ObservesElementsDirectly"/> says it may, which only that engine does, and observes its elements itself where this says it can
    /// </remarks>
    internal DirectEvaluator<TArgument, TResult>? ElementSourcedEvaluator<TArgument, TResult>(Expression<Func<TArgument, TResult>> lambdaExpression, out string? ineligibility)
    {
        ineligibility = null;
        if (!Engine.UseObservationAcceleration)
        {
            ineligibility = "its observer does not subscribe directly to change sources";
            return null;
        }
        var compiled = Engine.CompiledLambda(lambdaExpression, false);
        if (compiled is not DirectEvaluator<TArgument, TResult> { Sites: { } sites } evaluator)
        {
            ineligibility = $"{lambdaExpression} cannot be observed by subscribing directly to its change sources";
            return null;
        }
        if ((evaluator.KeepsFieldsOfItsTargets || evaluator.IgnoredSlots.Length != 0) && Array.Exists(sites, site => site.SendsAUnitApart) || evaluator.RecordCanDrift && (evaluator.FixedSubexpressions.Length != 0 || evaluator.LinkCount != 0 || !Array.TrueForAll(sites, site => site.IsOfArgumentAlone)))
        {
            ineligibility = $"{lambdaExpression} reads a value nothing announces a change to through its element, or makes a value it must hold, which each occurrence of an element would read or make again";
            return null;
        }
        var observesApart = !typeof(TArgument).IsValueType;
        if (!observesApart && typeof(INotifyPropertyChanged).IsAssignableFrom(typeof(TArgument)))
        {
            ineligibility = "its elements are of a value type which announces its changes, which a query observing its elements itself does not listen to";
            return null;
        }
        if (!observesApart && (evaluator.LinkCount != 0 || evaluator.FixedSubexpressions.Length != 0 || evaluator.Shared.Length != 0))
        {
            ineligibility = $"its elements are of a value type and {lambdaExpression} follows a reference, reads a value nothing announces a change to, or shares a subexpression";
            return null;
        }
        for (var i = 0; i < sites.Length; ++i)
            if (!sites[i].IsOfArgumentAlone && !(observesApart && (sites[i].Link >= 0 || sites[i].DeferredGroup != 0)) && !(sites[i].IsContentsOfPin && sites[i].DeferredGroup == 0) && !sites[i].IsContentsOfConstant)
            {
                ineligibility = $"{lambdaExpression} reads something other than members of its element and subexpressions which read nothing of its element";
                return null;
            }
        var fixedSubexpressions = evaluator.FixedSubexpressions;
        for (var i = 0; i < fixedSubexpressions.Length; ++i)
            if (fixedSubexpressions[i] is MemberExpression && ReadsParameter(fixedSubexpressions[i]))
            {
                ineligibility = $"{lambdaExpression} reads a value nothing announces a change to through its element";
                return null;
            }
        return evaluator;
    }

    /// <summary>
    /// Observes an expression, without optimizing it, for a consumer within the library which decides by a comparer of its own whether a result differs from the one before it, so that the observation announces every result the comparer tells apart from the last and none it holds equal to it. The consumer keeps what the observations of its expression share, which is made the first time it asks. An expression observed by a graph of observable expressions, or by an expression observer other than this library's, announces as it does for any consumer
    /// </summary>
    [return: DisposeWhenDiscarded]
    internal IObservableExpression<TArgument, TResult> ObserveComparingBy<TArgument, TResult>(Expression<Func<TArgument, TResult>> expression, TArgument argument, IEqualityComparer<TResult> resultComparer, ref DirectEvaluator? comparing)
    {
        if (!Engine.UseObservationAcceleration)
            return ExpressionObserver.ObserveWithoutOptimization(expression, argument);
        comparing ??= Engine.CompiledLambda(expression, false) is DirectEvaluator<TArgument, TResult> { Sites: not null } compiled ? compiled.ComparingBy(resultComparer) : DirectEvaluator.Ineligible;
        if (comparing.Sites is null)
            return ExpressionObserver.ObserveWithoutOptimization(expression, argument);
        using (new BuildingObservation())
            return Engine.ObserveComparing<TArgument, TResult>(comparing, argument);
    }

    /// <inheritdoc/>
    public IObservableCollectionQuery<object?> ObserveEnumerable(IEnumerable enumerable)
    {
        ArgumentNullException.ThrowIfNull(enumerable);
        using var call = OwedInterrupts.ThrowFree(this, "a make");
        ObservableCollectionQueryEnumerable enumerableObservableCollection;
        using (ObservedLock.Enter(cachedEnumerableObservableCollectionsAccess, this, LockKind.Cache))
        {
            if (cachedEnumerableObservableCollections.TryGetValue(enumerable, out var cachedCollectionObservableCollection))
            {
                enumerableObservableCollection = (ObservableCollectionQueryEnumerable)cachedCollectionObservableCollection;
                ++enumerableObservableCollection.Observations;
                return enumerableObservableCollection.AsScoped();
            }
        }
        var built = new ObservableCollectionQueryEnumerable(this, enumerable);
        built.Observations = 1;
        built.Initialize();
        using (ObservedLock.EnterPastInterrupts(cachedEnumerableObservableCollectionsAccess, this, LockKind.Cache))
        {
            ref var cached = ref CollectionsMarshal.GetValueRefOrAddDefault(cachedEnumerableObservableCollections, enumerable, out var exists);
            if (!exists)
            {
                cached = built;
                built.IsCached = true;
                return built.AsScoped();
            }
            enumerableObservableCollection = (ObservableCollectionQueryEnumerable)cached!;
            ++enumerableObservableCollection.Observations;
        }
        return ObservableQuery.ReleaseLosingBuild(built, enumerableObservableCollection.AsScoped());
    }

    /// <inheritdoc/>
    public IObservableCollectionQuery<object?> ObserveList(IList list)
    {
        ArgumentNullException.ThrowIfNull(list);
        using var call = OwedInterrupts.ThrowFree(this, "a make");
        ObservableCollectionQueryList listObservableCollection;
        using (ObservedLock.Enter(cachedListObservableCollectionsAccess, this, LockKind.Cache))
        {
            if (cachedListObservableCollections.TryGetValue(list, out var cachedCollectionObservableCollection))
            {
                listObservableCollection = (ObservableCollectionQueryList)cachedCollectionObservableCollection;
                ++listObservableCollection.Observations;
                return listObservableCollection.AsScoped();
            }
        }
        var built = new ObservableCollectionQueryList(this, list);
        built.Observations = 1;
        built.Initialize();
        using (ObservedLock.EnterPastInterrupts(cachedListObservableCollectionsAccess, this, LockKind.Cache))
        {
            ref var cached = ref CollectionsMarshal.GetValueRefOrAddDefault(cachedListObservableCollections, list, out var exists);
            if (!exists)
            {
                cached = built;
                built.IsCached = true;
                return built.AsScoped();
            }
            listObservableCollection = (ObservableCollectionQueryList)cached!;
            ++listObservableCollection.Observations;
        }
        return ObservableQuery.ReleaseLosingBuild(built, listObservableCollection.AsScoped());
    }

    /// <inheritdoc/>
    public IObservableCollectionQuery<TElement> ObserveEnumerable<TElement>(IEnumerable<TElement> enumerable)
    {
        ArgumentNullException.ThrowIfNull(enumerable);
        using var call = OwedInterrupts.ThrowFree(this, "a make");
        ObservableCollectionQueryGenericEnumerable<TElement> enumerableObservableCollection;
        using (ObservedLock.Enter(cachedGenericEnumerableObservableCollectionsAccess, this, LockKind.Cache))
        {
            if (cachedGenericEnumerableObservableCollections.TryGetValue(enumerable, out var cachedEnumerableObservableCollection))
            {
                enumerableObservableCollection = (ObservableCollectionQueryGenericEnumerable<TElement>)cachedEnumerableObservableCollection;
                ++enumerableObservableCollection.Observations;
                return enumerableObservableCollection.AsScoped();
            }
        }
        var built = new ObservableCollectionQueryGenericEnumerable<TElement>(this, enumerable);
        built.Observations = 1;
        built.Initialize();
        using (ObservedLock.EnterPastInterrupts(cachedGenericEnumerableObservableCollectionsAccess, this, LockKind.Cache))
        {
            ref var cached = ref CollectionsMarshal.GetValueRefOrAddDefault(cachedGenericEnumerableObservableCollections, enumerable, out var exists);
            if (!exists)
            {
                cached = built;
                built.IsCached = true;
                return built.AsScoped();
            }
            enumerableObservableCollection = (ObservableCollectionQueryGenericEnumerable<TElement>)cached!;
            ++enumerableObservableCollection.Observations;
        }
        return ObservableQuery.ReleaseLosingBuild(built, enumerableObservableCollection.AsScoped());
    }

    /// <inheritdoc/>
    public IObservableCollectionQuery<TElement> ObserveList<TElement>(IList<TElement> list)
    {
        ArgumentNullException.ThrowIfNull(list);
        using var call = OwedInterrupts.ThrowFree(this, "a make");
        ObservableCollectionQueryGenericList<TElement> listObservableCollection;
        using (ObservedLock.Enter(cachedGenericListObservableCollectionsAccess, this, LockKind.Cache))
        {
            if (cachedGenericListObservableCollections.TryGetValue(list, out var cachedListObservableCollection))
            {
                listObservableCollection = (ObservableCollectionQueryGenericList<TElement>)cachedListObservableCollection;
                ++listObservableCollection.Observations;
                return listObservableCollection.AsScoped();
            }
        }
        var built = new ObservableCollectionQueryGenericList<TElement>(this, list);
        built.Observations = 1;
        built.Initialize();
        using (ObservedLock.EnterPastInterrupts(cachedGenericListObservableCollectionsAccess, this, LockKind.Cache))
        {
            ref var cached = ref CollectionsMarshal.GetValueRefOrAddDefault(cachedGenericListObservableCollections, list, out var exists);
            if (!exists)
            {
                cached = built;
                built.IsCached = true;
                return built.AsScoped();
            }
            listObservableCollection = (ObservableCollectionQueryGenericList<TElement>)cached!;
            ++listObservableCollection.Observations;
        }
        return ObservableQuery.ReleaseLosingBuild(built, listObservableCollection.AsScoped());
    }

    internal ObservableCollectionQueryReadOnlyList<TElement> GetObservableCollectionQuery<TElement>(IReadOnlyList<TElement> readOnlyList, ObservableQuery? changeLockHolder = null)
    {
        ArgumentNullException.ThrowIfNull(readOnlyList);
        ObservableCollectionQueryReadOnlyList<TElement> readOnlyListObservableCollection;
        using (ObservedLock.Enter(cachedReadOnlyListObservableCollectionsAccess, this, LockKind.Cache))
        {
            if (cachedReadOnlyListObservableCollections.TryGetValue(readOnlyList, out var cachedReadOnlyListObservableCollection))
            {
                readOnlyListObservableCollection = (ObservableCollectionQueryReadOnlyList<TElement>)cachedReadOnlyListObservableCollection;
                ++readOnlyListObservableCollection.Observations;
                return readOnlyListObservableCollection;
            }
        }
        var built = new ObservableCollectionQueryReadOnlyList<TElement>(this, readOnlyList, changeLockHolder);
        built.Observations = 1;
        built.Initialize();
        using (ObservedLock.EnterPastInterrupts(cachedReadOnlyListObservableCollectionsAccess, this, LockKind.Cache))
        {
            ref var cached = ref CollectionsMarshal.GetValueRefOrAddDefault(cachedReadOnlyListObservableCollections, readOnlyList, out var exists);
            if (!exists)
            {
                cached = built;
                built.IsCached = true;
                return built;
            }
            readOnlyListObservableCollection = (ObservableCollectionQueryReadOnlyList<TElement>)cached!;
            ++readOnlyListObservableCollection.Observations;
        }
        return ObservableQuery.ReleaseLosingBuild(built, readOnlyListObservableCollection);
    }

    /// <inheritdoc/>
    public IObservableCollectionQuery<TElement> ObserveReadOnlyList<TElement>(IReadOnlyList<TElement> readOnlyList)
    {
        using var call = OwedInterrupts.ThrowFree(this, "a make");
        return GetObservableCollectionQuery(readOnlyList).AsScoped();
    }

    /// <inheritdoc/>
    public IObservableDictionaryQuery<TKey, TValue> ObserveReadOnlyDictionary<TKey, TValue>(IReadOnlyDictionary<TKey, TValue> dictionary)
        where TKey : notnull
    {
        ArgumentNullException.ThrowIfNull(dictionary);
        using var call = OwedInterrupts.ThrowFree(this, "a make");
        ObservableDictionaryQueryReadOnlyDictionary<TKey, TValue> readOnlyDictionaryObservableDictionary;
        using (ObservedLock.Enter(cachedReadOnlyDictionaryObservableDictionariesAccess, this, LockKind.Cache))
        {
            if (cachedReadOnlyDictionaryObservableDictionaries.TryGetValue(dictionary, out var cachedReadOnlyDictionaryObservableDictionary))
            {
                readOnlyDictionaryObservableDictionary = (ObservableDictionaryQueryReadOnlyDictionary<TKey, TValue>)cachedReadOnlyDictionaryObservableDictionary;
                ++readOnlyDictionaryObservableDictionary.Observations;
                return readOnlyDictionaryObservableDictionary.AsScoped();
            }
        }
        var built = new ObservableDictionaryQueryReadOnlyDictionary<TKey, TValue>(this, dictionary);
        built.Observations = 1;
        built.Initialize();
        using (ObservedLock.EnterPastInterrupts(cachedReadOnlyDictionaryObservableDictionariesAccess, this, LockKind.Cache))
        {
            ref var cached = ref CollectionsMarshal.GetValueRefOrAddDefault(cachedReadOnlyDictionaryObservableDictionaries, dictionary, out var exists);
            if (!exists)
            {
                cached = built;
                built.IsCached = true;
                return built.AsScoped();
            }
            readOnlyDictionaryObservableDictionary = (ObservableDictionaryQueryReadOnlyDictionary<TKey, TValue>)cached!;
            ++readOnlyDictionaryObservableDictionary.Observations;
        }
        return ObservableQuery.ReleaseLosingBuild(built, readOnlyDictionaryObservableDictionary.AsScoped());
    }

    internal bool QueryDisposed(ObservableCollectionQueryEnumerable enumerableObservableCollection)
    {
        if (!ObservedLock.TryEnterUninterrupted(cachedEnumerableObservableCollectionsAccess, this, LockKind.Cache, out var entered))
            return enumerableObservableCollection.OweRelease();
        using (entered)
        {
            var remaining = --enumerableObservableCollection.Observations;
            if (remaining < 0)
                throw new InvalidOperationException("an observation was released more times than it was acquired");
            if (remaining == 0)
            {
                if (enumerableObservableCollection.IsCached)
                    cachedEnumerableObservableCollections.Remove(enumerableObservableCollection.Enumerable);
                return true;
            }
        }
        return false;
    }

    internal bool QueryDisposed(ObservableCollectionQueryList listObservableCollection)
    {
        if (!ObservedLock.TryEnterUninterrupted(cachedListObservableCollectionsAccess, this, LockKind.Cache, out var entered))
            return listObservableCollection.OweRelease();
        using (entered)
        {
            var remaining = --listObservableCollection.Observations;
            if (remaining < 0)
                throw new InvalidOperationException("an observation was released more times than it was acquired");
            if (remaining == 0)
            {
                if (listObservableCollection.IsCached)
                    cachedListObservableCollections.Remove(listObservableCollection.List);
                return true;
            }
        }
        return false;
    }

    internal bool QueryDisposed<TElement>(ObservableCollectionQueryGenericEnumerable<TElement> enumerableObservableCollection)
    {
        if (!ObservedLock.TryEnterUninterrupted(cachedGenericEnumerableObservableCollectionsAccess, this, LockKind.Cache, out var entered))
            return enumerableObservableCollection.OweRelease();
        using (entered)
        {
            var remaining = --enumerableObservableCollection.Observations;
            if (remaining < 0)
                throw new InvalidOperationException("an observation was released more times than it was acquired");
            if (remaining == 0)
            {
                if (enumerableObservableCollection.IsCached)
                    cachedGenericEnumerableObservableCollections.Remove(enumerableObservableCollection.Enumerable);
                return true;
            }
        }
        return false;
    }

    internal bool QueryDisposed<TElement>(ObservableCollectionQueryGenericList<TElement> listObservableCollection)
    {
        if (!ObservedLock.TryEnterUninterrupted(cachedGenericListObservableCollectionsAccess, this, LockKind.Cache, out var entered))
            return listObservableCollection.OweRelease();
        using (entered)
        {
            var remaining = --listObservableCollection.Observations;
            if (remaining < 0)
                throw new InvalidOperationException("an observation was released more times than it was acquired");
            if (remaining == 0)
            {
                if (listObservableCollection.IsCached)
                    cachedGenericListObservableCollections.Remove(listObservableCollection.List);
                return true;
            }
        }
        return false;
    }

    internal bool QueryDisposed<TElement>(ObservableCollectionQueryReadOnlyList<TElement> readOnlyListObservableCollection)
    {
        if (!ObservedLock.TryEnterUninterrupted(cachedReadOnlyListObservableCollectionsAccess, this, LockKind.Cache, out var entered))
            return readOnlyListObservableCollection.OweRelease();
        using (entered)
        {
            var remaining = --readOnlyListObservableCollection.Observations;
            if (remaining < 0)
                throw new InvalidOperationException("an observation was released more times than it was acquired");
            if (remaining == 0)
            {
                if (readOnlyListObservableCollection.IsCached)
                    cachedReadOnlyListObservableCollections.Remove(readOnlyListObservableCollection.ReadOnlyList);
                return true;
            }
        }
        return false;
    }

    internal bool QueryDisposed<TKey, TValue>(ObservableDictionaryQueryReadOnlyDictionary<TKey, TValue> readOnlyDictionaryObservableDictionary)
        where TKey : notnull
    {
        if (!ObservedLock.TryEnterUninterrupted(cachedReadOnlyDictionaryObservableDictionariesAccess, this, LockKind.Cache, out var entered))
            return readOnlyDictionaryObservableDictionary.OweRelease();
        using (entered)
        {
            var remaining = --readOnlyDictionaryObservableDictionary.Observations;
            if (remaining < 0)
                throw new InvalidOperationException("an observation was released more times than it was acquired");
            if (remaining == 0)
            {
                if (readOnlyDictionaryObservableDictionary.IsCached)
                    cachedReadOnlyDictionaryObservableDictionaries.Remove(readOnlyDictionaryObservableDictionary.ReadOnlyDictionary);
                return true;
            }
        }
        return false;
    }

    /// <summary>
    /// Warns that a query built while <see cref="IExpressionObserver.ObservesElementsDirectly"/> is on builds an observation of each element instead, naming the query and why
    /// </summary>
    internal void WarnElementsNotObservedDirectly(string query, string ineligibility) =>
        TraceLogger?.LogWarning(EventIds.Epiforge_Extensions_Expressions_QueryNotObservingElementsDirectly, "{Query} builds an observation of each element rather than observing its elements itself, as its observer's ObservesElementsDirectly asks, because {Ineligibility}", query, ineligibility);

    /// <summary>
    /// Warns that a chain of changes a query took, each made by a handler of the change before it, has passed the library's bound on generations
    /// </summary>
    internal void WarnHandlerLoop(string query, int generations) =>
        TraceLogger?.LogWarning(EventIds.Epiforge_Extensions_Expressions_HandlerLoop, "{Query} has taken a chain of {Generations} changes, each made by a handler of the change before it; the chain goes on, and is reported again each time its length doubles", query, generations);

    /// <summary>
    /// Warns that a query found what it holds out of step with its source, which a defect of the library alone can cause; the query follows no change of its source until a copy of it puts the query right
    /// </summary>
    internal void WarnQueryOutOfStep(string query) =>
        TraceLogger?.LogWarning(EventIds.Epiforge_Extensions_Expressions_QueryOutOfStep, "{Query} found what it holds out of step with its source, which only a defect of the library can cause; it follows its source again from a copy of it at the source's next change", query);

    /// <summary>
    /// Warns that a query observing its elements itself heard a change announced by an object which is not one of its elements, naming the query and the type of that object; the query evaluates every element again for each such change
    /// </summary>
    internal void WarnElementChangeAnnouncedByAnotherSender(string query, Type senderType) =>
        TraceLogger?.LogWarning(EventIds.Epiforge_Extensions_Expressions_ElementChangeAnnouncedByAnotherSender, "{Query} heard a change announced by an object of type {SenderType}, which is not one of its elements; its results stay right, since it evaluates every element again for each such change. The usual cause is an element raising PropertyChanged with another object as the sender, where it is to raise it with itself as the sender or with none; an element leaving the query while a change it announced is still on its way can also cause it", query, senderType);

    static bool ReadsParameter(Expression? expression) =>
        expression switch
        {
            ParameterExpression => true,
            MemberExpression memberExpression => ReadsParameter(memberExpression.Expression),
            UnaryExpression unaryExpression => ReadsParameter(unaryExpression.Operand),
            _ => false
        };
}
