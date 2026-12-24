namespace Epiforge.Extensions.Expressions.Observable.Query;

abstract class ObservableDictionaryQuery<TKey, TValue>(CollectionObserver collectionObserver) :
    ObservableQuery(collectionObserver),
    IObservableDictionaryQuery<TKey, TValue>
    where TKey : notnull
{
    /// <summary>
    /// Distinguishes deferred boxed dictionary change notifications from unboxed ones, whose runtime types coincide when the key and value are both <see cref="object"/>
    /// </summary>
    sealed class DeferredDictionaryChangedBoxed(NotifyDictionaryChangedEventArgs<object?, object?> eventArguments)
    {
        internal readonly NotifyDictionaryChangedEventArgs<object?, object?> EventArguments = eventArguments;
    }

    #region Cache Comparers

    class CachedSelectQueryEqualityComparer :
        IEqualityComparer<(Expression keyValuePairSelector, object equalityComparer)>
    {
        public static CachedSelectQueryEqualityComparer Default { get; } = new();

        public bool Equals((Expression keyValuePairSelector, object equalityComparer) x, (Expression keyValuePairSelector, object equalityComparer) y)
        {
            var expressionEqualityComparer = ExpressionEqualityComparer.Default;
            return expressionEqualityComparer.Equals(x.keyValuePairSelector, y.keyValuePairSelector) && ReferenceEquals(x.equalityComparer, y.equalityComparer);
        }

        public int GetHashCode([DisallowNull] (Expression keyValuePairSelector, object equalityComparer) obj)
        {
            var hashCode = new System.HashCode();
            var expressionEqualityComparer = ExpressionEqualityComparer.Default;
            hashCode.Add(expressionEqualityComparer.GetHashCode(obj.keyValuePairSelector));
            hashCode.Add(obj.equalityComparer);
            return hashCode.ToHashCode();
        }
    }

    /// <summary>
    /// Tells apart the keys of a dictionary which holds each key by reference, so that the query for the value of one is not handed out for another which equals it
    /// </summary>
    sealed class CachedValueForQueryReferenceComparer :
        IEqualityComparer<(TKey key, bool notFoundIsDefault)>
    {
        public static CachedValueForQueryReferenceComparer Default { get; } = new();

        public bool Equals((TKey key, bool notFoundIsDefault) x, (TKey key, bool notFoundIsDefault) y) =>
            x.notFoundIsDefault == y.notFoundIsDefault && ReferenceEquals(x.key, y.key);

        public int GetHashCode([DisallowNull] (TKey key, bool notFoundIsDefault) obj) =>
            System.HashCode.Combine(RuntimeHelpers.GetHashCode(obj.key), obj.notFoundIsDefault);
    }

    #endregion Cache Comparers

    /// <summary>
    /// Holds the lambda over a key-value pair observed in place of a caller's predicate, built once for each predicate and kept for as long as its caller keeps the predicate, since the observer's caches of optimized and compiled lambdas match by reference
    /// </summary>
    static class PairPredicates
    {
        static readonly ConditionalWeakTable<Expression<Func<TKey, TValue, bool>>, Expression<Func<KeyValuePair<TKey, TValue>, bool>>> byPredicate = [];

        internal static Expression<Func<KeyValuePair<TKey, TValue>, bool>> For(Expression<Func<TKey, TValue, bool>> predicate) =>
            byPredicate.GetValue(predicate, static source =>
            {
                var keyValuePairParameter = Expression.Parameter(typeof(KeyValuePair<TKey, TValue>));
                var keyExpression = Expression.Property(keyValuePairParameter, typeof(KeyValuePair<TKey, TValue>).GetProperty(nameof(KeyValuePair<,>.Key))!);
                var valueExpression = Expression.Property(keyValuePairParameter, typeof(KeyValuePair<TKey, TValue>).GetProperty(nameof(KeyValuePair<,>.Value))!);
                var predicateExpression = LambdaInvocationRewriter.Apply(source, keyExpression, valueExpression) ?? Expression.Invoke(source, keyExpression, valueExpression);
                return Expression.Lambda<Func<KeyValuePair<TKey, TValue>, bool>>(predicateExpression, keyValuePairParameter);
            });
    }

    /// <summary>
    /// Holds the lambda over a key-value pair observed in place of a caller's key and value selectors, built once for each pair of selectors and kept for as long as its caller keeps both, since the observer's caches of optimized and compiled lambdas match by reference
    /// </summary>
    static class PairProjections<TResultKey, TResultValue>
    {
        static readonly PairedLambdas<Expression<Func<TKey, TValue, TResultKey>>, Expression<Func<TKey, TValue, TResultValue>>, Expression<Func<KeyValuePair<TKey, TValue>, KeyValuePair<TResultKey, TResultValue>>>> projections = new(static (keySelector, valueSelector) =>
        {
            var sourceKeyValuePairParameter = Expression.Parameter(typeof(KeyValuePair<TKey, TValue>));
            var sourceKeyExpression = Expression.Property(sourceKeyValuePairParameter, typeof(KeyValuePair<TKey, TValue>).GetProperty(nameof(KeyValuePair<,>.Key))!);
            var sourceValueExpression = Expression.Property(sourceKeyValuePairParameter, typeof(KeyValuePair<TKey, TValue>).GetProperty(nameof(KeyValuePair<,>.Value))!);
            var (key, value) = (LambdaInvocationRewriter.Apply(keySelector, sourceKeyExpression, sourceValueExpression), LambdaInvocationRewriter.Apply(valueSelector, sourceKeyExpression, sourceValueExpression));
            var keyValuePairExpression = Expression.New(typeof(KeyValuePair<TResultKey, TResultValue>).GetConstructor([typeof(TResultKey), typeof(TResultValue)])!, key ?? Expression.Invoke(keySelector, sourceKeyExpression, sourceValueExpression), value ?? Expression.Invoke(valueSelector, sourceKeyExpression, sourceValueExpression));
            return (Expression.Lambda<Func<KeyValuePair<TKey, TValue>, KeyValuePair<TResultKey, TResultValue>>>(keyValuePairExpression, sourceKeyValuePairParameter), key is null || value is null);
        });

        internal static Expression<Func<KeyValuePair<TKey, TValue>, KeyValuePair<TResultKey, TResultValue>>> For(Expression<Func<TKey, TValue, TResultKey>> keySelector, Expression<Func<TKey, TValue, TResultValue>> valueSelector) =>
            projections.For(keySelector, valueSelector);
    }

    /// <summary>
    /// Holds the lambda over a key-value pair observed in place of a caller's selector, built once for each selector and kept for as long as its caller keeps the selector, since the observer's caches of optimized and compiled lambdas match by reference
    /// </summary>
    static class PairSelectors<TElement>
    {
        static readonly ConditionalWeakTable<Expression<Func<TKey, TValue, TElement>>, Expression<Func<KeyValuePair<TKey, TValue>, TElement>>> bySelector = [];

        internal static Expression<Func<KeyValuePair<TKey, TValue>, TElement>> For(Expression<Func<TKey, TValue, TElement>> selector) =>
            bySelector.GetValue(selector, static source =>
            {
                var keyValuePairParameter = Expression.Parameter(typeof(KeyValuePair<TKey, TValue>));
                var keyExpression = Expression.Property(keyValuePairParameter, typeof(KeyValuePair<TKey, TValue>).GetProperty(nameof(KeyValuePair<,>.Key))!);
                var valueExpression = Expression.Property(keyValuePairParameter, typeof(KeyValuePair<TKey, TValue>).GetProperty(nameof(KeyValuePair<,>.Value))!);
                var selectorExpression = LambdaInvocationRewriter.Apply(source, keyExpression, valueExpression) ?? Expression.Invoke(source, keyExpression, valueExpression);
                return Expression.Lambda<Func<KeyValuePair<TKey, TValue>, TElement>>(selectorExpression, keyValuePairParameter);
            });
    }

    /// <summary>
    /// Holds the reversal of each comparer a caller seeks the last key by, built once for each comparer and kept for as long as its caller keeps the comparer, since the cache of keyed queries matches comparers by equality and a reversal has none of its own
    /// </summary>
    static class ReversedComparers
    {
        static readonly ConditionalWeakTable<IComparer<TKey>, ReversedComparer<TKey>> byComparer = [];

        internal static ReversedComparer<TKey> For(IComparer<TKey> comparer) =>
            byComparer.GetValue(comparer, static source => new(source));
    }

    /// <summary>
    /// Holds the lambda selecting a value, built once for each pair of key and value types, since the observer's caches of optimized and compiled lambdas match by reference
    /// </summary>
    static class ValueLambdas
    {
        internal static readonly Expression<Func<TKey, TValue, TValue>> Selector = OwedInterrupts.Once<Expression<Func<TKey, TValue, TValue>>>(static () => (key, value) => value);
    }

    /// <summary>
    /// Stands among the deferred notifications for an announcement of the count, made for a change of which nothing is told in any other way
    /// </summary>
    static readonly object countAnnouncement = new();
    /// <summary>
    /// The name a dictionary gives its indexer when it announces that the values it holds have changed
    /// </summary>
    const string indexerPropertyName = "Item[]";
    static readonly PropertyChangedEventArgs operationFaultPropertyChangedEventArgs = new(nameof(OperationFault));
    static readonly PropertyChangingEventArgs operationFaultPropertyChangingEventArgs = new(nameof(OperationFault));

    /// <summary>
    /// The count this query last announced, from which it tells whether a change it announces changes the count, kept as -2 less it while the count is announced as changing, so that <see cref="Count"/> then reads it and a subscriber finds the count the change is leaving; -1 until the query is initialized, and for a query which does not announce its count
    /// </summary>
    int announcedCount = -1;
    Dictionary<(object seedFactory, object func, object resultSelector), ObservableQuery>? cachedAggregateQueries;
    Dictionary<Expression, ObservableDictionaryAllQuery<TKey, TValue>>? cachedAllQueries;
    NullableKeyDictionary<Expression?, ObservableDictionaryAnyQuery<TKey, TValue>>? cachedAnyQueries;
    ObservableDictionaryConcurrentQuery<TKey, TValue>? cachedConcurrentQuery;
    Dictionary<(Type resultType, bool isFilter), ObservableQuery>? cachedConversionQueries;
    ObservableDictionaryCountQuery<TKey, TValue>? cachedCountQuery;
    Dictionary<(IComparer<TKey>? keyComparer, bool notFoundIsDefault), ObservableDictionaryKeyedQuery<TKey, TValue>>? cachedKeyedQueries;
    Dictionary<(Expression keyValuePairSelector, object equalityComparer), ObservableQuery>? cachedSelectQueries;
    Dictionary<Expression, ObservableQuery>? cachedToCollectionQueries;
    Dictionary<SynchronizationContext, ObservableDictionaryUsingSynchronizationContextEventuallyQuery<TKey, TValue>>? cachedUsingSynchronizationContextEventuallyQueries;
    Dictionary<SynchronizationContext, ObservableDictionaryUsingSynchronizationContextQuery<TKey, TValue>>? cachedUsingSynchronizationContextQueries;
    Dictionary<(TKey key, bool notFoundIsDefault), ObservableDictionaryValueForQuery<TKey, TValue>>? cachedValueForQueries;
    Dictionary<Expression<Func<KeyValuePair<TKey, TValue>, bool>>, ObservableQuery>? cachedWhereQueries;
    NotifyCollectionChangedEventHandler? collectionChanged;
    EventHandler<NotifyDictionaryChangedEventArgs<TKey, TValue>>? dictionaryChanged;
    EventHandler<NotifyDictionaryChangedEventArgs<object?, object?>>? dictionaryChangedBoxed;
#if IS_NET_9_0_OR_GREATER
    readonly Lock changeAccess = new();
#else
    readonly object changeAccess = new();
#endif
    /// <summary>
    /// How many references to this query, through which a consumer listens to it, are told of its changes as changes of a dictionary of any key and value types
    /// </summary>
    int boxedDictionaryHandles;
    /// <summary>
    /// How many references to this query, through which a consumer listens to it, are told of its changes as changes of a collection
    /// </summary>
    int collectionHandles;
    /// <summary>
    /// How many queries derived from this one, and references to it through which a consumer listens to it, are told of its changes as changes of a dictionary
    /// </summary>
    int dictionaryDependents;
    Exception? inheritedOperationFault;
    Exception? operationFault;
    Exception? ownOperationFault;

    public abstract TValue this[TKey key] { get; }

    TValue IDictionary<TKey, TValue>.this[TKey key]
    {
        get => this[key];
        set => throw new NotSupportedException();
    }

    public override int CachedObservableQueries
    {
        get
        {
            if (ExistingChildrenAccess is not { } access)
                return 0;
            var count = 0;
            using (ObservedLock.Enter(access, this, LockKind.Children))
            {
                count += cachedAggregateQueries?.Values.Sum(aggregateQuery => 1 + aggregateQuery.CachedObservableQueries) ?? 0;
                count += cachedAllQueries?.Values.Sum(allQuery => 1 + allQuery.CachedObservableQueries) ?? 0;
                count += cachedAnyQueries?.Values.Sum(anyQuery => 1 + anyQuery.CachedObservableQueries) ?? 0;
                count += cachedConcurrentQuery is null ? 0 : 1 + cachedConcurrentQuery.CachedObservableQueries;
                count += cachedConversionQueries?.Values.Sum(conversionQuery => 1 + conversionQuery.CachedObservableQueries) ?? 0;
                count += cachedCountQuery is null ? 0 : 1 + cachedCountQuery.CachedObservableQueries;
                count += cachedKeyedQueries?.Values.Sum(keyedQuery => 1 + keyedQuery.CachedObservableQueries) ?? 0;
                count += cachedSelectQueries?.Values.Sum(selectQuery => 1 + selectQuery.CachedObservableQueries) ?? 0;
                count += cachedToCollectionQueries?.Values.Sum(toCollectionQuery => 1 + toCollectionQuery.CachedObservableQueries) ?? 0;
                count += cachedUsingSynchronizationContextEventuallyQueries?.Values.Sum(usingSynchronizationContextEventuallyQuery => 1 + usingSynchronizationContextEventuallyQuery.CachedObservableQueries) ?? 0;
                count += cachedUsingSynchronizationContextQueries?.Values.Sum(usingSynchronizationContextQuery => 1 + usingSynchronizationContextQuery.CachedObservableQueries) ?? 0;
                count += cachedValueForQueries?.Values.Sum(valueQuery => 1 + valueQuery.CachedObservableQueries) ?? 0;
                count += cachedWhereQueries?.Values.Sum(whereQuery => 1 + whereQuery.CachedObservableQueries) ?? 0;
            }
            return count;
        }
    }

    public int Count =>
        CountAsAnnounced;

    /// <summary>
    /// Gets the count as this query announces it: what it was while it is announced as changing, and what it is otherwise
    /// </summary>
    private protected virtual int CountAsAnnounced =>
        Volatile.Read(ref announcedCount) is < -1 and var changing ? -2 - changing : CurrentCount;

    /// <summary>
    /// Gets the number of key-value pairs this query holds now
    /// </summary>
    private protected abstract int CurrentCount { get; }

    /// <summary>
    /// Gets the number of key-value pairs this query holds now, by which the library sizes, bounds and indexes what it reads of this query, since <see cref="Count"/> reads what it was while it is announced as changing
    /// </summary>
    internal int HeldCount =>
        CurrentCount;

    /// <summary>
    /// Gets the number of key-value pairs this query holds as it finishes initializing, before anything but the initializing thread can reach it
    /// </summary>
    private protected virtual int CountAtInitialization =>
        CurrentCount;

    /// <summary>
    /// Gets whether this query announces its count, which it does from the notifications it delivers, and so only where it delivers them for every change
    /// </summary>
    private protected virtual bool AnnouncesCount =>
        true;

    public bool IsReadOnly =>
        true;

    public virtual bool IsSynchronized =>
        false;

    internal virtual IEqualityComparer<TKey> KeyComparer =>
        EqualityComparer<TKey>.Default;

    /// <summary>
    /// Gets the comparer by which the dictionary behind this query sorts the keys this query holds, or a null reference where it does not sort them or does not tell what by
    /// </summary>
    internal virtual IComparer<TKey>? KeyOrdering =>
        null;

    public abstract IEnumerable<TKey> Keys { get; }

    /// <summary>
    /// Copies the key-value pairs this query holds now, which copying it as any other dictionary is copied does not do while its count is announced as changing, comparing none of their keys
    /// </summary>
    internal HeldPairs<TKey, TValue> ReadHeld()
    {
        var held = new HeldPairs<TKey, TValue>(HeldCount);
        foreach (var keyValuePair in this)
            held.Add(keyValuePair);
        return held;
    }

    /// <summary>
    /// Copies the key-value pairs this query holds now, in the order it holds them, for a query built over this one to read while what its read runs changes this one; where the reader is taking this query up, what this query has announced so far is in the copy, and what it announces from then on is not
    /// </summary>
    internal List<KeyValuePair<TKey, TValue>> ReadHeldPairs(ObservableQuerySubscription? reader)
    {
        var held = new List<KeyValuePair<TKey, TValue>>(HeldCount);
        foreach (var keyValuePair in this)
            held.Add(keyValuePair);
        reader?.Heard?.ForgetChanges(ContentsNumber);
        return held;
    }

    internal override int CountElementsBrought(object eventArguments) =>
        eventArguments is NotifyDictionaryChangedEventArgs<TKey, TValue> { Action: not NotifyDictionaryChangedAction.Reset } e ? e.NewItems.Count : HeldCount;

    ICollection<TKey> IDictionary<TKey, TValue>.Keys =>
        Keys.ToList().AsReadOnly();

    public virtual Exception? OperationFault
    {
        get => operationFault;
        protected set
        {
            if (FaultList.DescribeTheSame(ownOperationFault, value))
                return;
            ownOperationFault = value;
            PublishOperationFault();
        }
    }

    /// <summary>
    /// The fault of this query's own evaluations, without the fault of the query it is built over which <see cref="OperationFault" /> also reports
    /// </summary>
    private protected Exception? OwnOperationFault =>
        ownOperationFault;

    /// <summary>
    /// Takes on the fault of the query this one is built over, so that a view reports a fault arising anywhere beneath it
    /// </summary>
    private protected void InheritOperationFault(Exception? fault)
    {
        if (ReferenceEquals(inheritedOperationFault, fault))
            return;
        inheritedOperationFault = fault;
        PublishOperationFault();
    }

    void PublishOperationFault()
    {
        Exception? fault;
        if (inheritedOperationFault is null)
            fault = ownOperationFault;
        else if (ownOperationFault is null)
            fault = inheritedOperationFault;
        else
        {
            var faultList = new FaultList(inheritedOperationFault);
            faultList.Add(ownOperationFault);
            fault = faultList.Fault;
        }
        if (FaultList.DescribeTheSame(operationFault, fault))
            return;
        SetBackedProperty(ref operationFault, in fault, operationFaultPropertyChangingEventArgs, operationFaultPropertyChangedEventArgs);
    }

    internal IObservableDictionaryQuery<TKey, TValue> AsScoped() =>
        new ScopedObservableDictionaryQuery<TKey, TValue>(this);

    private protected override IObservableQuery MakeReportHandle() =>
        new ScopedObservableDictionaryQuery<TKey, TValue>(this, false);

    public virtual object SyncRoot =>
        throw new NotSupportedException("The SyncRoot property may not be used for the synchronization of observable queries.");

    public abstract IEnumerable<TValue> Values { get; }

    ICollection<TValue> IDictionary<TKey, TValue>.Values =>
        Values.ToList().AsReadOnly();

    public event EventHandler<NotifyDictionaryChangedEventArgs<TKey, TValue>>? DictionaryChanged
    {
        add
        {
            using (ObservedLock.Enter(changeAccess, this, LockKind.Subscription))
            {
                if (dictionaryChanged is null && dictionaryDependents == 0)
                    OnChangeObservationBegan(ObservableDictionaryChangeObservation.Dictionary);
                dictionaryChanged += value;
            }
        }
        remove
        {
            using (ObservedLock.Enter(changeAccess, this, LockKind.Subscription))
            {
                dictionaryChanged -= value;
                if (dictionaryChanged is null && dictionaryDependents == 0)
                    OnChangeObservationEnded(ObservableDictionaryChangeObservation.Dictionary);
            }
        }
    }

    public event EventHandler<NotifyDictionaryChangedEventArgs<object?, object?>>? DictionaryChangedBoxed
    {
        add
        {
            using (ObservedLock.Enter(changeAccess, this, LockKind.Subscription))
            {
                if (dictionaryChangedBoxed is null && boxedDictionaryHandles == 0)
                    OnChangeObservationBegan(ObservableDictionaryChangeObservation.BoxedDictionary);
                dictionaryChangedBoxed += value;
            }
        }
        remove
        {
            using (ObservedLock.Enter(changeAccess, this, LockKind.Subscription))
            {
                dictionaryChangedBoxed -= value;
                if (dictionaryChangedBoxed is null && boxedDictionaryHandles == 0)
                    OnChangeObservationEnded(ObservableDictionaryChangeObservation.BoxedDictionary);
            }
        }
    }

    public event NotifyCollectionChangedEventHandler? CollectionChanged
    {
        add
        {
            using (ObservedLock.Enter(changeAccess, this, LockKind.Subscription))
            {
                if (collectionChanged is null && collectionHandles == 0)
                    OnChangeObservationBegan(ObservableDictionaryChangeObservation.Collection);
                collectionChanged += value;
            }
        }
        remove
        {
            using (ObservedLock.Enter(changeAccess, this, LockKind.Subscription))
            {
                collectionChanged -= value;
                if (collectionChanged is null && collectionHandles == 0)
                    OnChangeObservationEnded(ObservableDictionaryChangeObservation.Collection);
            }
        }
    }

    event EventHandler<NotifyDictionaryChangedEventArgs<object?, object?>>? INotifyDictionaryChanged.DictionaryChanged
    {
        add => DictionaryChangedBoxed += value;
        remove => DictionaryChangedBoxed -= value;
    }

    public abstract bool Contains(KeyValuePair<TKey, TValue> item);

    public abstract bool ContainsKey(TKey key);

    public abstract void CopyTo(KeyValuePair<TKey, TValue>[] array, int arrayIndex);

    public abstract IEnumerator<KeyValuePair<TKey, TValue>> GetEnumerator();

    IEnumerator IEnumerable.GetEnumerator() =>
        GetEnumerator();

    public abstract IReadOnlyList<KeyValuePair<TKey, TValue>> GetRange(IEnumerable<TKey> keys);

    protected virtual void OnChanged(NotifyDictionaryChangedEventArgs<TKey, TValue> e)
    {
        ArgumentNullException.ThrowIfNull(e);
        ExceptionDispatchInfo? thrown = null;
        try
        {
            if (collectionChanged is not null || Volatile.Read(ref collectionHandles) != 0)
                switch (e.Action)
                {
                    case NotifyDictionaryChangedAction.Add:
                        OnCollectionChanged(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Add, (IList)e.NewItems));
                        break;
                    case NotifyDictionaryChangedAction.Remove:
                        OnCollectionChanged(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Remove, (IList)e.OldItems));
                        break;
                    case NotifyDictionaryChangedAction.Replace:
                        OnCollectionChanged(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Replace, (IList)e.NewItems, (IList)e.OldItems));
                        break;
                    case NotifyDictionaryChangedAction.Reset:
                        OnCollectionChanged(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Reset));
                        break;
                }
        }
        catch (Exception ex)
        {
            thrown = ExceptionDispatchInfo.Capture(ex);
        }
        try
        {
            if (dictionaryChangedBoxed is not null || Volatile.Read(ref boxedDictionaryHandles) != 0)
                switch (e.Action)
                {
                    case NotifyDictionaryChangedAction.Add:
                        OnDictionaryChangedBoxed(new NotifyDictionaryChangedEventArgs<object?, object?>(NotifyDictionaryChangedAction.Add, e.NewItems.Select(kv => new KeyValuePair<object?, object?>(kv.Key, kv.Value))));
                        break;
                    case NotifyDictionaryChangedAction.Remove:
                        OnDictionaryChangedBoxed(new NotifyDictionaryChangedEventArgs<object?, object?>(NotifyDictionaryChangedAction.Remove, e.OldItems.Select(kv => new KeyValuePair<object?, object?>(kv.Key, kv.Value))));
                        break;
                    case NotifyDictionaryChangedAction.Replace:
                        OnDictionaryChangedBoxed(new NotifyDictionaryChangedEventArgs<object?, object?>(NotifyDictionaryChangedAction.Replace, e.NewItems.Select(kv => new KeyValuePair<object?, object?>(kv.Key, kv.Value)), e.OldItems.Select(kv => new KeyValuePair<object?, object?>(kv.Key, kv.Value))));
                        break;
                    case NotifyDictionaryChangedAction.Reset:
                        OnDictionaryChangedBoxed(new NotifyDictionaryChangedEventArgs<object?, object?>(NotifyDictionaryChangedAction.Reset));
                        break;
                }
        }
        catch (Exception ex)
        {
            Keep(ref thrown, ex);
        }
        try
        {
            OnDictionaryChanged(e);
        }
        catch (Exception ex)
        {
            Keep(ref thrown, ex);
        }
        thrown?.Throw();
    }

    /// <summary>
    /// Called when one of the events with which this query describes a change gains its first subscriber, so that a query which produces that event's arguments at a cost may produce only the ones somebody is listening for
    /// </summary>
    private protected virtual void OnChangeObservationBegan(ObservableDictionaryChangeObservation observation)
    {
    }

    /// <summary>
    /// Called when one of the events with which this query describes a change loses its last subscriber
    /// </summary>
    private protected virtual void OnChangeObservationEnded(ObservableDictionaryChangeObservation observation)
    {
    }

    /// <summary>
    /// Announces the count a change leaves where no notification describing the change will be delivered, because its caller found that none was, so that a subscriber listening only for the count is still told
    /// </summary>
    private protected void AnnounceCountOfUnobservedChange()
    {
        if (!DeferNotification(countAnnouncement))
            AnnounceCount();
    }

    private protected override void OnInitialized()
    {
        if (AnnouncesCount)
            announcedCount = CountAtInitialization;
    }

    protected virtual void OnCollectionChanged(NotifyCollectionChangedEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        if (DeferNotification(e))
            return;
        using (BoundDelivery())
            RaiseCollectionChanged(e);
    }

    protected virtual void OnDictionaryChanged(NotifyDictionaryChangedEventArgs<TKey, TValue> e)
    {
        if (DeferNotification(e))
            return;
        using (BoundDelivery())
            RaiseDictionaryChanged(e);
    }

    protected virtual void OnDictionaryChangedBoxed(NotifyDictionaryChangedEventArgs<object?, object?> e)
    {
        if (!DeferNotification(new DeferredDictionaryChangedBoxed(e)))
            RaiseDictionaryChangedBoxed(e);
    }

    protected override void OnPropertyChanged(PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(Count) || announcedCount == -1)
            base.OnPropertyChanged(e);
    }

    private protected override void OnRaisingPropertyChanged(PropertyChangedEventArgs e)
    {
        if (e.PropertyName == indexerPropertyName)
            AnnounceCount();
    }

    protected override void OnPropertyChanging(PropertyChangingEventArgs e)
    {
        if (e.PropertyName != nameof(Count) || announcedCount == -1)
            base.OnPropertyChanging(e);
    }

    /// <summary>
    /// Announces the count a change leaves, before the first of the notifications describing it, as a dictionary which changes in place does, so that the count is announced as changing while it still reads what it was and as changed once it reads what the change leaves
    /// </summary>
    /// <remarks>
    /// The count announced is the one this query holds, which is the one the change leaves because a query delivers each notification while it is as that notification leaves it
    /// </remarks>
    void AnnounceCount()
    {
        var announced = announcedCount;
        if (announced < 0)
            return;
        var count = CurrentCount;
        if (count == announced)
            return;
        Volatile.Write(ref announcedCount, -2 - announced);
        ExceptionDispatchInfo? thrown = null;
        try
        {
            RaisePropertyChanging(countPropertyChangingEventArgs);
        }
        catch (Exception ex)
        {
            thrown = ExceptionDispatchInfo.Capture(ex);
        }
        finally
        {
            Volatile.Write(ref announcedCount, count);
        }
        try
        {
            RaisePropertyChanged(countPropertyChangedEventArgs);
        }
        catch (Exception ex)
        {
            Keep(ref thrown, ex);
        }
        thrown?.Throw();
    }

    void RaiseCollectionChanged(NotifyCollectionChangedEventArgs e)
    {
        ExceptionDispatchInfo? thrown = null;
        try
        {
            AnnounceCount();
        }
        catch (Exception ex)
        {
            thrown = ExceptionDispatchInfo.Capture(ex);
        }
        var eventArgs = Logger?.IsEnabled(LogLevel.Trace) ?? false ? e.ToStringForLogging() : null;
        Logger.WhenTracing()?.LogTrace(Collections.EventIds.Epiforge_Extensions_Collections_RaisingCollectionChanged, "Raising CollectionChanged: {EventArgs}", eventArgs);
        try
        {
            NotifyHandles(e, false);
        }
        catch (Exception ex)
        {
            Keep(ref thrown, ex);
        }
        try
        {
            collectionChanged?.Invoke(this, e);
        }
        catch (Exception ex)
        {
            Keep(ref thrown, ex);
        }
        thrown?.Throw();
        Logger.WhenTracing()?.LogTrace(Collections.EventIds.Epiforge_Extensions_Collections_RaisedCollectionChanged, "Raised CollectionChanged: {EventArgs}", eventArgs);
    }

    void RaiseDictionaryChanged(NotifyDictionaryChangedEventArgs<TKey, TValue> e)
    {
        ExceptionDispatchInfo? thrown = null;
        try
        {
            AnnounceCount();
        }
        catch (Exception ex)
        {
            thrown = ExceptionDispatchInfo.Capture(ex);
        }
        Logger.WhenTracing()?.LogTrace(Collections.EventIds.Epiforge_Extensions_Collections_RaisingDictionaryChanged, "Raising DictionaryChanged: {EventArgs}", e);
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
            dictionaryChanged?.Invoke(this, e);
        }
        catch (Exception ex)
        {
            Keep(ref thrown, ex);
        }
        thrown?.Throw();
        Logger.WhenTracing()?.LogTrace(Collections.EventIds.Epiforge_Extensions_Collections_RaisedDictionaryChanged, "Raised DictionaryChanged: {EventArgs}", e);
    }

    void RaiseDictionaryChangedBoxed(NotifyDictionaryChangedEventArgs<object?, object?> e)
    {
        ExceptionDispatchInfo? thrown = null;
        try
        {
            AnnounceCount();
        }
        catch (Exception ex)
        {
            thrown = ExceptionDispatchInfo.Capture(ex);
        }
        try
        {
            NotifyHandles(e, true);
        }
        catch (Exception ex)
        {
            Keep(ref thrown, ex);
        }
        try
        {
            dictionaryChangedBoxed?.Invoke(this, e);
        }
        catch (Exception ex)
        {
            Keep(ref thrown, ex);
        }
        thrown?.Throw();
    }

    private protected override void TellWhole(ObservableQuerySubscription subscription, ref ExceptionDispatchInfo? thrown)
    {
        TellOf(subscription, operationFaultPropertyChangingEventArgs, operationFaultPropertyChangedEventArgs, ref thrown);
        KeepingThrown(() => subscription.Dependent.OnDependencyDictionaryChanged(subscription, new NotifyDictionaryChangedEventArgs<TKey, TValue>(NotifyDictionaryChangedAction.Reset)), ref thrown);
        if (subscription.IsHandle)
        {
            KeepingThrown(() => subscription.Dependent.OnDependencyDictionaryChangedBoxed(subscription, new NotifyDictionaryChangedEventArgs<object?, object?>(NotifyDictionaryChangedAction.Reset)), ref thrown);
            KeepingThrown(() => subscription.Dependent.OnDependencyCollectionChanged(subscription, new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Reset)), ref thrown);
        }
        if (announcedCount != -1)
            TellOf(subscription, countPropertyChangingEventArgs, countPropertyChangedEventArgs, ref thrown);
    }

    private protected override void RaiseWhole(ref ExceptionDispatchInfo? thrown)
    {
        RaiseBothOf(operationFaultPropertyChangingEventArgs, operationFaultPropertyChangedEventArgs, ref thrown);
        KeepingThrown(() => RaiseCollectionChanged(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Reset)), ref thrown);
        KeepingThrown(() => RaiseDictionaryChangedBoxed(new NotifyDictionaryChangedEventArgs<object?, object?>(NotifyDictionaryChangedAction.Reset)), ref thrown);
        KeepingThrown(() => RaiseDictionaryChanged(new NotifyDictionaryChangedEventArgs<TKey, TValue>(NotifyDictionaryChangedAction.Reset)), ref thrown);
        if (announcedCount != -1)
            RaiseBothOf(countPropertyChangingEventArgs, countPropertyChangedEventArgs, ref thrown);
    }

    private protected override void RaiseNotification(object eventArguments)
    {
        if (ReferenceEquals(eventArguments, countAnnouncement))
            AnnounceCount();
        else if (eventArguments is DeferredDictionaryChangedBoxed deferredDictionaryChangedBoxed)
            RaiseDictionaryChangedBoxed(deferredDictionaryChangedBoxed.EventArguments);
        else if (eventArguments is NotifyDictionaryChangedEventArgs<TKey, TValue> dictionaryChangedEventArgs)
            RaiseDictionaryChanged(dictionaryChangedEventArgs);
        else if (eventArguments is NotifyCollectionChangedEventArgs collectionChangedEventArgs)
            RaiseCollectionChanged(collectionChangedEventArgs);
        else
            base.RaiseNotification(eventArguments);
    }

    /// <summary>
    /// Has this query describe its changes in the specified way for a reference to it through which a consumer listens to it, whether or not anything else listens for them described so, until <see cref="EndHandleObservation"/> is called for it
    /// </summary>
    internal void BeginHandleObservation(ObservableDictionaryChangeObservation observation)
    {
        using (ObservedLock.Enter(changeAccess, this, LockKind.Subscription))
            switch (observation)
            {
                case ObservableDictionaryChangeObservation.BoxedDictionary:
                    if (dictionaryChangedBoxed is null && boxedDictionaryHandles == 0)
                        OnChangeObservationBegan(observation);
                    Volatile.Write(ref boxedDictionaryHandles, boxedDictionaryHandles + 1);
                    break;
                case ObservableDictionaryChangeObservation.Collection:
                    if (collectionChanged is null && collectionHandles == 0)
                        OnChangeObservationBegan(observation);
                    Volatile.Write(ref collectionHandles, collectionHandles + 1);
                    break;
                default:
                    if (dictionaryChanged is null && dictionaryDependents == 0)
                        OnChangeObservationBegan(observation);
                    Volatile.Write(ref dictionaryDependents, dictionaryDependents + 1);
                    break;
            }
    }

    /// <summary>
    /// Ends what <see cref="BeginHandleObservation"/> began
    /// </summary>
    internal void EndHandleObservation(ObservableDictionaryChangeObservation observation)
    {
        if (!ObservedLock.TryEnterUninterrupted(changeAccess, this, LockKind.Subscription, out var entered))
        {
            OweEndingHandleObservation(observation);
            return;
        }
        using (entered)
            switch (observation)
            {
                case ObservableDictionaryChangeObservation.BoxedDictionary:
                    Volatile.Write(ref boxedDictionaryHandles, boxedDictionaryHandles - 1);
                    if (dictionaryChangedBoxed is null && boxedDictionaryHandles == 0)
                        OnChangeObservationEnded(observation);
                    break;
                case ObservableDictionaryChangeObservation.Collection:
                    Volatile.Write(ref collectionHandles, collectionHandles - 1);
                    if (collectionChanged is null && collectionHandles == 0)
                        OnChangeObservationEnded(observation);
                    break;
                default:
                    Volatile.Write(ref dictionaryDependents, dictionaryDependents - 1);
                    if (dictionaryChanged is null && dictionaryDependents == 0)
                        OnChangeObservationEnded(observation);
                    break;
            }
    }

    void OweEndingHandleObservation(ObservableDictionaryChangeObservation observation) =>
        OweLettingGo(() => EndHandleObservation(observation));

    void OweUnsubscribingDictionaryDependent(ObservableQuerySubscription subscription) =>
        OweLettingGo(() => UnsubscribeDictionaryDependent(subscription));

    /// <summary>
    /// Subscribes a query derived from this one to its changes, described as changes of a dictionary, which it will receive before any handler subscribed to this query's events; while it is subscribed this query describes its changes so whether or not anything else listens for them; one which takes this query up is told nothing until it has (see <see cref="ObservableQuery.EndTakingUp"/>), and, where it is to evaluate what it read without holding this query, what every thread has this query announce is kept until then
    /// </summary>
    internal ObservableQuerySubscription SubscribeDictionaryDependent(IObservableQueryDependent dependent, bool takesUp = false, bool hearsEveryThread = false)
    {
        using (ObservedLock.Enter(changeAccess, this, LockKind.Subscription))
        {
            if (dictionaryChanged is null && dictionaryDependents == 0)
                OnChangeObservationBegan(ObservableDictionaryChangeObservation.Dictionary);
            Volatile.Write(ref dictionaryDependents, dictionaryDependents + 1);
        }
        return SubscribeDependent(dependent, takesUp, hearsEveryThread);
    }

    /// <summary>
    /// Takes this query up for a dependent which is to evaluate what it reads without holding this query: subscribes it and copies the pairs this query holds, and its fault, with this query held for just that, so that they are of one moment; what this query announces from then on, on whichever thread, is kept for the dependent until <see cref="ObservableQuery.HoldToEndTakingUp"/>
    /// </summary>
    internal List<KeyValuePair<TKey, TValue>> TakeUpPairs(IObservableQueryDependent dependent, [NotNull] ref ObservableQuerySubscription? subscription, out Exception? operationFault)
    {
        using var changeHold = HoldChangesOf(this);
        subscription = SubscribeDictionaryDependent(dependent, true, true);
        operationFault = OperationFault;
        return ReadHeldPairs(subscription);
    }

    public abstract bool TryGetValue(TKey key, out TValue value);

    /// <summary>
    /// Ends what <see cref="SubscribeDictionaryDependent"/> began
    /// </summary>
    internal void UnsubscribeDictionaryDependent(ObservableQuerySubscription? subscription)
    {
        if (subscription is null)
            return;
        if (!ObservedLock.TryEnterUninterrupted(changeAccess, this, LockKind.Subscription, out var entered))
        {
            OweUnsubscribingDictionaryDependent(subscription);
            return;
        }
        using (entered)
        {
            if (subscription.IsRemoved)
                return;
            UnsubscribeDependent(subscription);
            Volatile.Write(ref dictionaryDependents, dictionaryDependents - 1);
            if (dictionaryDependents == 0 && dictionaryChanged is null)
                OnChangeObservationEnded(ObservableDictionaryChangeObservation.Dictionary);
        }
    }

    #region Unsupported Operations

    void IDictionary<TKey, TValue>.Add(TKey key, TValue value) =>
        throw new NotSupportedException();

    void ICollection<KeyValuePair<TKey, TValue>>.Add(KeyValuePair<TKey, TValue> item) =>
        throw new NotSupportedException();

    void ICollection<KeyValuePair<TKey, TValue>>.Clear() =>
        throw new NotSupportedException();

    bool IDictionary<TKey, TValue>.Remove(TKey key) =>
        throw new NotSupportedException();

    bool ICollection<KeyValuePair<TKey, TValue>>.Remove(KeyValuePair<TKey, TValue> item) =>
        throw new NotSupportedException();

    #endregion Unsupported Operations

    #region Observation Methods

    [return: DisposeWhenDiscarded]
    public IObservableScalarQuery<TResult> ObserveAggregate<TAccumulate, TResult>(Func<TAccumulate> seedFactory, Func<TAccumulate, TKey, TValue, TAccumulate> func, Func<TAccumulate, TResult> resultSelector)
    {
        ArgumentNullException.ThrowIfNull(seedFactory);
        ArgumentNullException.ThrowIfNull(func);
        ArgumentNullException.ThrowIfNull(resultSelector);
        ObservableDictionaryAggregateQuery<TKey, TValue, TAccumulate, TResult> aggregateQuery;
        using (ObservedLock.Enter(ChildrenAccess, this, LockKind.Children))
        {
            var key = (seedFactory, func, resultSelector);
            if ((cachedAggregateQueries ??= []).TryGetValue(key, out var cachedAggregateQuery))
            {
                aggregateQuery = (ObservableDictionaryAggregateQuery<TKey, TValue, TAccumulate, TResult>)cachedAggregateQuery;
                ++aggregateQuery.Observations;
                return aggregateQuery.AsScoped();
            }
        }
        var built = new ObservableDictionaryAggregateQuery<TKey, TValue, TAccumulate, TResult>(collectionObserver, this, seedFactory, func, resultSelector);
        built.Observations = 1;
        built.Initialize();
        using (ObservedLock.EnterPastInterrupts(ChildrenAccess, this, LockKind.Children))
        {
            var key = (seedFactory, func, resultSelector);
            ref var cached = ref CollectionsMarshal.GetValueRefOrAddDefault(cachedAggregateQueries ??= [], key, out var exists);
            if (!exists)
            {
                cached = built;
                built.IsCached = true;
                return built.AsScoped();
            }
            aggregateQuery = (ObservableDictionaryAggregateQuery<TKey, TValue, TAccumulate, TResult>)cached!;
            ++aggregateQuery.Observations;
        }
        return ObservableQuery.ReleaseLosingBuild(built, aggregateQuery.AsScoped());
    }

    [return: DisposeWhenDiscarded]
    public IObservableScalarQuery<bool> ObserveAll(Expression<Func<TKey, TValue, bool>> predicate)
    {
        ArgumentNullException.ThrowIfNull(predicate);
        var key = predicate;
        if (collectionObserver.ExpressionObserver.Optimizer is { } optimizer)
            key = (Expression<Func<TKey, TValue, bool>>)optimizer(key);
        ObservableDictionaryAllQuery<TKey, TValue> allQuery;
        using (ObservedLock.Enter(ChildrenAccess, this, LockKind.Children))
        {
            if ((cachedAllQueries ??= new(ExpressionEqualityComparer.Default)).TryGetValue(key, out allQuery!))
            {
                ++allQuery.Observations;
                return allQuery.AsScoped();
            }
        }
        var built = new ObservableDictionaryAllQuery<TKey, TValue>(collectionObserver, this, key);
        built.Observations = 1;
        built.Initialize();
        using (ObservedLock.EnterPastInterrupts(ChildrenAccess, this, LockKind.Children))
        {
            ref var cached = ref CollectionsMarshal.GetValueRefOrAddDefault(cachedAllQueries ??= new(ExpressionEqualityComparer.Default), key, out var exists);
            if (!exists)
            {
                cached = built;
                built.IsCached = true;
                return built.AsScoped();
            }
            allQuery = cached!;
            ++allQuery.Observations;
        }
        return ObservableQuery.ReleaseLosingBuild(built, allQuery.AsScoped());
    }

    [return: DisposeWhenDiscarded]
    public IObservableScalarQuery<bool> ObserveAny()
    {
        ObservableDictionaryAnyQuery<TKey, TValue> anyQuery;
        using (ObservedLock.Enter(ChildrenAccess, this, LockKind.Children))
        {
            if ((cachedAnyQueries ??= new(ExpressionEqualityComparer.Default!)).TryGetValue(null, out anyQuery!))
            {
                ++anyQuery.Observations;
                return anyQuery.AsScoped();
            }
        }
        var built = new ObservableDictionaryAnyQuery<TKey, TValue>(collectionObserver, this);
        built.Observations = 1;
        built.Initialize();
        using (ObservedLock.EnterPastInterrupts(ChildrenAccess, this, LockKind.Children))
        {
            if (!(cachedAnyQueries ??= new(ExpressionEqualityComparer.Default!)).TryGetValue(null, out anyQuery!))
            {
                cachedAnyQueries.Add(null, built);
                built.IsCached = true;
                return built.AsScoped();
            }
            ++anyQuery.Observations;
        }
        return ObservableQuery.ReleaseLosingBuild(built, anyQuery.AsScoped());
    }

    [return: DisposeWhenDiscarded]
    public IObservableScalarQuery<bool> ObserveAny(Expression<Func<TKey, TValue, bool>> predicate)
    {
        ArgumentNullException.ThrowIfNull(predicate);
        var key = predicate;
        if (collectionObserver.ExpressionObserver.Optimizer is { } optimizer)
            key = (Expression<Func<TKey, TValue, bool>>)optimizer(key);
        ObservableDictionaryAnyQuery<TKey, TValue> anyQuery;
        using (ObservedLock.Enter(ChildrenAccess, this, LockKind.Children))
        {
            if ((cachedAnyQueries ??= new(ExpressionEqualityComparer.Default!)).TryGetValue(key, out anyQuery!))
            {
                ++anyQuery.Observations;
                return anyQuery.AsScoped();
            }
        }
        var built = new ObservableDictionaryAnyQuery<TKey, TValue>(collectionObserver, this, key);
        built.Observations = 1;
        built.Initialize();
        using (ObservedLock.EnterPastInterrupts(ChildrenAccess, this, LockKind.Children))
        {
            if (!(cachedAnyQueries ??= new(ExpressionEqualityComparer.Default!)).TryGetValue(key, out anyQuery!))
            {
                cachedAnyQueries.Add(key, built);
                built.IsCached = true;
                return built.AsScoped();
            }
            ++anyQuery.Observations;
        }
        return ObservableQuery.ReleaseLosingBuild(built, anyQuery.AsScoped());
    }

    [return: DisposeWhenDiscarded]
    public IObservableScalarQuery<TValue> ObserveAverage() =>
        ObserveAverage(ValueLambdas.Selector);

    [return: DisposeWhenDiscarded]
    public IObservableScalarQuery<TResult> ObserveAverage<TResult>(Expression<Func<TKey, TValue, TResult>> selector)
    {
        var toCollectionQuery = ObserveToCollection(selector);
        try
        {
            var averageQuery = toCollectionQuery.ObserveAverage();
            averageQuery.Disposed += (_, _) => toCollectionQuery.Dispose();
            return averageQuery;
        }
        catch
        {
            toCollectionQuery.Dispose();
            throw;
        }
    }

    [return: DisposeWhenDiscarded]
    public IObservableDictionaryQuery<TKey, TResult> ObserveCast<TResult>() =>
        ObserveConversion<TResult>(false);

    [return: DisposeWhenDiscarded]
    public IObservableDictionaryQuery<TKey, TValue> ObserveConcurrently()
    {
        ObservableDictionaryConcurrentQuery<TKey, TValue>? concurrentQuery;
        using (ObservedLock.Enter(ChildrenAccess, this, LockKind.Children))
        {
            concurrentQuery = cachedConcurrentQuery;
            if (concurrentQuery is not null)
            {
                ++concurrentQuery.Observations;
                return concurrentQuery.AsScoped();
            }
        }
        var built = new ObservableDictionaryConcurrentQuery<TKey, TValue>(collectionObserver, this);
        built.Observations = 1;
        built.Initialize();
        using (ObservedLock.EnterPastInterrupts(ChildrenAccess, this, LockKind.Children))
        {
            concurrentQuery = cachedConcurrentQuery;
            if (concurrentQuery is null)
            {
                cachedConcurrentQuery = built;
                built.IsCached = true;
                return built.AsScoped();
            }
            ++concurrentQuery.Observations;
        }
        return ObservableQuery.ReleaseLosingBuild(built, concurrentQuery.AsScoped());
    }

    IObservableDictionaryQuery<TKey, TResult> ObserveConversion<TResult>(bool isFilter)
    {
        ObservableQuery conversionQuery;
        var key = (typeof(TResult), isFilter);
        using (ObservedLock.Enter(ChildrenAccess, this, LockKind.Children))
        {
            if ((cachedConversionQueries ??= []).TryGetValue(key, out conversionQuery!))
            {
                ++conversionQuery.Observations;
                return ((ObservableDictionaryConversionQuery<TKey, TValue, TResult>)conversionQuery).AsScoped();
            }
        }
        var built = new ObservableDictionaryConversionQuery<TKey, TValue, TResult>(collectionObserver, this, isFilter);
        built.Observations = 1;
        built.Initialize();
        using (ObservedLock.EnterPastInterrupts(ChildrenAccess, this, LockKind.Children))
        {
            if (!(cachedConversionQueries ??= []).TryGetValue(key, out conversionQuery!))
            {
                cachedConversionQueries.Add(key, built);
                built.IsCached = true;
                return built.AsScoped();
            }
            ++conversionQuery.Observations;
        }
        return ObservableQuery.ReleaseLosingBuild(built, ((ObservableDictionaryConversionQuery<TKey, TValue, TResult>)conversionQuery).AsScoped());
    }

    [return: DisposeWhenDiscarded]
    public IObservableScalarQuery<int> ObserveCount()
    {
        ObservableDictionaryCountQuery<TKey, TValue>? countQuery;
        using (ObservedLock.Enter(ChildrenAccess, this, LockKind.Children))
        {
            countQuery = cachedCountQuery;
            if (countQuery is not null)
            {
                ++countQuery.Observations;
                return countQuery.AsScoped();
            }
        }
        var built = new ObservableDictionaryCountQuery<TKey, TValue>(collectionObserver, this);
        built.Observations = 1;
        built.Initialize();
        using (ObservedLock.EnterPastInterrupts(ChildrenAccess, this, LockKind.Children))
        {
            countQuery = cachedCountQuery;
            if (countQuery is null)
            {
                cachedCountQuery = built;
                built.IsCached = true;
                return built.AsScoped();
            }
            ++countQuery.Observations;
        }
        return ObservableQuery.ReleaseLosingBuild(built, countQuery.AsScoped());
    }

    [return: DisposeWhenDiscarded]
    public IObservableScalarQuery<int> ObserveCount(Expression<Func<TKey, TValue, bool>> predicate)
    {
        ArgumentNullException.ThrowIfNull(predicate);
        var where = ObserveWhere(predicate);
        try
        {
            var count = where.ObserveCount();
            count.Disposed += (_, _) => where.Dispose();
            return count;
        }
        catch
        {
            where.Dispose();
            throw;
        }
    }

    [return: DisposeWhenDiscarded]
    public IObservableScalarQuery<KeyValuePair<TKey, TValue>> ObserveFirst() =>
        ObserveFirst(KeyOrdering ?? DefaultComparison<TKey>.Comparer);

    [return: DisposeWhenDiscarded]
    public IObservableScalarQuery<KeyValuePair<TKey, TValue>> ObserveFirst(Expression<Func<TKey, TValue, bool>> predicate) =>
        ObserveFirst(predicate, KeyOrdering ?? DefaultComparison<TKey>.Comparer);

    [return: DisposeWhenDiscarded]
    public IObservableScalarQuery<KeyValuePair<TKey, TValue>> ObserveFirst(IComparer<TKey> comparer) =>
        ObserveKeyed(comparer, false, false);

    [return: DisposeWhenDiscarded]
    public IObservableScalarQuery<KeyValuePair<TKey, TValue>> ObserveFirst(Expression<Func<TKey, TValue, bool>> predicate, IComparer<TKey> comparer)
    {
        var where = ObserveWhere(predicate);
        try
        {
            var first = where.ObserveFirst(comparer);
            first.Disposed += (_, _) => where.Dispose();
            return first;
        }
        catch
        {
            where.Dispose();
            throw;
        }
    }

    [return: DisposeWhenDiscarded]
    public IObservableScalarQuery<KeyValuePair<TKey, TValue>> ObserveFirstOrDefault() =>
        ObserveFirstOrDefault(KeyOrdering ?? DefaultComparison<TKey>.Comparer);

    [return: DisposeWhenDiscarded]
    public IObservableScalarQuery<KeyValuePair<TKey, TValue>> ObserveFirstOrDefault(Expression<Func<TKey, TValue, bool>> predicate) =>
        ObserveFirstOrDefault(predicate, KeyOrdering ?? DefaultComparison<TKey>.Comparer);

    [return: DisposeWhenDiscarded]
    public IObservableScalarQuery<KeyValuePair<TKey, TValue>> ObserveFirstOrDefault(IComparer<TKey> comparer) =>
        ObserveKeyed(comparer, true, false);

    [return: DisposeWhenDiscarded]
    public IObservableScalarQuery<KeyValuePair<TKey, TValue>> ObserveFirstOrDefault(Expression<Func<TKey, TValue, bool>> predicate, IComparer<TKey> comparer)
    {
        var where = ObserveWhere(predicate);
        try
        {
            var firstOrDefault = where.ObserveFirstOrDefault(comparer);
            firstOrDefault.Disposed += (_, _) => where.Dispose();
            return firstOrDefault;
        }
        catch
        {
            where.Dispose();
            throw;
        }
    }

    [return: DisposeWhenDiscarded]
    IObservableScalarQuery<KeyValuePair<TKey, TValue>> ObserveKeyed(IComparer<TKey>? keyComparer, bool notFoundIsDefault, bool isLastOfTied)
    {
        ObservableDictionaryKeyedQuery<TKey, TValue> keyedQuery;
        using (ObservedLock.Enter(ChildrenAccess, this, LockKind.Children))
        {
            var key = (keyComparer, notFoundIsDefault);
            if ((cachedKeyedQueries ??= []).TryGetValue(key, out keyedQuery!))
            {
                ++keyedQuery.Observations;
                return keyedQuery.AsScoped();
            }
        }
        var built = new ObservableDictionaryKeyedQuery<TKey, TValue>(collectionObserver, this, keyComparer, notFoundIsDefault, isLastOfTied);
        built.Observations = 1;
        built.Initialize();
        using (ObservedLock.EnterPastInterrupts(ChildrenAccess, this, LockKind.Children))
        {
            var key = (keyComparer, notFoundIsDefault);
            ref var cached = ref CollectionsMarshal.GetValueRefOrAddDefault(cachedKeyedQueries ??= [], key, out var exists);
            if (!exists)
            {
                cached = built;
                built.IsCached = true;
                return built.AsScoped();
            }
            keyedQuery = cached!;
            ++keyedQuery.Observations;
        }
        return ObservableQuery.ReleaseLosingBuild(built, keyedQuery.AsScoped());
    }

    [return: DisposeWhenDiscarded]
    public IObservableScalarQuery<KeyValuePair<TKey, TValue>> ObserveLast() =>
        ObserveLast(KeyOrdering ?? DefaultComparison<TKey>.Comparer);

    [return: DisposeWhenDiscarded]
    public IObservableScalarQuery<KeyValuePair<TKey, TValue>> ObserveLast(Expression<Func<TKey, TValue, bool>> predicate) =>
        ObserveLast(predicate, KeyOrdering ?? DefaultComparison<TKey>.Comparer);

    [return: DisposeWhenDiscarded]
    public IObservableScalarQuery<KeyValuePair<TKey, TValue>> ObserveLast(IComparer<TKey> comparer) =>
        ObserveKeyed(ReversedComparers.For(comparer), false, true);

    [return: DisposeWhenDiscarded]
    public IObservableScalarQuery<KeyValuePair<TKey, TValue>> ObserveLast(Expression<Func<TKey, TValue, bool>> predicate, IComparer<TKey> comparer)
    {
        var where = ObserveWhere(predicate);
        try
        {
            var last = where.ObserveLast(comparer);
            last.Disposed += (_, _) => where.Dispose();
            return last;
        }
        catch
        {
            where.Dispose();
            throw;
        }
    }

    [return: DisposeWhenDiscarded]
    public IObservableScalarQuery<KeyValuePair<TKey, TValue>> ObserveLastOrDefault() =>
        ObserveLastOrDefault(KeyOrdering ?? DefaultComparison<TKey>.Comparer);

    [return: DisposeWhenDiscarded]
    public IObservableScalarQuery<KeyValuePair<TKey, TValue>> ObserveLastOrDefault(Expression<Func<TKey, TValue, bool>> predicate) =>
        ObserveLastOrDefault(predicate, KeyOrdering ?? DefaultComparison<TKey>.Comparer);

    [return: DisposeWhenDiscarded]
    public IObservableScalarQuery<KeyValuePair<TKey, TValue>> ObserveLastOrDefault(IComparer<TKey> comparer) =>
        ObserveKeyed(ReversedComparers.For(comparer), true, true);

    [return: DisposeWhenDiscarded]
    public IObservableScalarQuery<KeyValuePair<TKey, TValue>> ObserveLastOrDefault(Expression<Func<TKey, TValue, bool>> predicate, IComparer<TKey> comparer)
    {
        var where = ObserveWhere(predicate);
        try
        {
            var lastOrDefault = where.ObserveLastOrDefault(comparer);
            lastOrDefault.Disposed += (_, _) => where.Dispose();
            return lastOrDefault;
        }
        catch
        {
            where.Dispose();
            throw;
        }
    }

    [return: DisposeWhenDiscarded]
    public IObservableScalarQuery<TValue> ObserveMax() =>
        ObserveMax(ValueLambdas.Selector);

    [return: DisposeWhenDiscarded]
    public IObservableScalarQuery<TResult> ObserveMax<TResult>(Expression<Func<TKey, TValue, TResult>> selector)
    {
        var comparer = DefaultComparison<TResult>.Comparer;
        var toCollectionQuery = ObserveToCollection(selector);
        try
        {
            var maxQuery = toCollectionQuery.ObserveMax(comparer);
            maxQuery.Disposed += (_, _) => toCollectionQuery.Dispose();
            return maxQuery;
        }
        catch
        {
            toCollectionQuery.Dispose();
            throw;
        }
    }

    [return: DisposeWhenDiscarded]
    public IObservableScalarQuery<TValue> ObserveMin() =>
        ObserveMin(ValueLambdas.Selector);

    [return: DisposeWhenDiscarded]
    public IObservableScalarQuery<TResult> ObserveMin<TResult>(Expression<Func<TKey, TValue, TResult>> selector)
    {
        var comparer = DefaultComparison<TResult>.Comparer;
        var toCollectionQuery = ObserveToCollection(selector);
        try
        {
            var minQuery = toCollectionQuery.ObserveMin(comparer);
            minQuery.Disposed += (_, _) => toCollectionQuery.Dispose();
            return minQuery;
        }
        catch
        {
            toCollectionQuery.Dispose();
            throw;
        }
    }

    [return: DisposeWhenDiscarded]
    public IObservableDictionaryQuery<TKey, TResult> ObserveOfType<TResult>() =>
        ObserveConversion<TResult>(true);

    [return: DisposeWhenDiscarded]
    public IObservableDictionaryQuery<TResultKey, TResultValue> ObserveSelect<TResultKey, TResultValue>(Expression<Func<TKey, TValue, TResultKey>> keySelector, Expression<Func<TKey, TValue, TResultValue>> valueSelector)
        where TResultKey : notnull =>
        ObserveSelect(keySelector, valueSelector, EqualityComparer<TResultKey>.Default);

    [return: DisposeWhenDiscarded]
    public IObservableDictionaryQuery<TResultKey, TResultValue> ObserveSelect<TResultKey, TResultValue>(Expression<Func<TKey, TValue, TResultKey>> keySelector, Expression<Func<TKey, TValue, TResultValue>> valueSelector, IEqualityComparer<TResultKey> equalityComparer)
        where TResultKey : notnull
    {
        ArgumentNullException.ThrowIfNull(keySelector);
        ArgumentNullException.ThrowIfNull(valueSelector);
        ArgumentNullException.ThrowIfNull(equalityComparer);
        var keyValuePairSelector = PairProjections<TResultKey, TResultValue>.For(keySelector, valueSelector);
        ObservableQuery selectQuery;
        var key = (keyValuePairSelector, equalityComparer);
        if (collectionObserver.ExpressionObserver.Optimizer is { } optimizer)
            key = ((Expression<Func<KeyValuePair<TKey, TValue>, KeyValuePair<TResultKey, TResultValue>>>)optimizer(keyValuePairSelector), equalityComparer);
        using (ObservedLock.Enter(ChildrenAccess, this, LockKind.Children))
        {
            if ((cachedSelectQueries ??= new(CachedSelectQueryEqualityComparer.Default)).TryGetValue(key, out selectQuery!))
            {
                ++selectQuery.Observations;
                return ((ObservableDictionarySelectQuery<TResultKey, TResultValue, TKey, TValue>)selectQuery).AsScoped();
            }
        }
        var built = new ObservableDictionarySelectQuery<TResultKey, TResultValue, TKey, TValue>(collectionObserver, this, key.keyValuePairSelector, key.equalityComparer);
        built.Observations = 1;
        built.Initialize();
        using (ObservedLock.EnterPastInterrupts(ChildrenAccess, this, LockKind.Children))
        {
            ref var cached = ref CollectionsMarshal.GetValueRefOrAddDefault(cachedSelectQueries ??= new(CachedSelectQueryEqualityComparer.Default), key, out var exists);
            if (!exists)
            {
                cached = built;
                built.IsCached = true;
                return ((ObservableDictionarySelectQuery<TResultKey, TResultValue, TKey, TValue>)built).AsScoped();
            }
            selectQuery = cached!;
            ++selectQuery.Observations;
        }
        return ObservableQuery.ReleaseLosingBuild(built, ((ObservableDictionarySelectQuery<TResultKey, TResultValue, TKey, TValue>)selectQuery).AsScoped());
    }

    [return: DisposeWhenDiscarded]
    public IObservableScalarQuery<KeyValuePair<TKey, TValue>> ObserveSingle() =>
        ObserveKeyed(null, false, false);

    [return: DisposeWhenDiscarded]
    public IObservableScalarQuery<KeyValuePair<TKey, TValue>> ObserveSingle(Expression<Func<TKey, TValue, bool>> predicate)
    {
        var where = ObserveWhere(predicate);
        try
        {
            var single = where.ObserveSingle();
            single.Disposed += (_, _) => where.Dispose();
            return single;
        }
        catch
        {
            where.Dispose();
            throw;
        }
    }

    [return: DisposeWhenDiscarded]
    public IObservableScalarQuery<KeyValuePair<TKey, TValue>> ObserveSingleOrDefault() =>
        ObserveKeyed(null, true, false);

    [return: DisposeWhenDiscarded]
    public IObservableScalarQuery<KeyValuePair<TKey, TValue>> ObserveSingleOrDefault(Expression<Func<TKey, TValue, bool>> predicate)
    {
        var where = ObserveWhere(predicate);
        try
        {
            var singleOrDefault = where.ObserveSingleOrDefault();
            singleOrDefault.Disposed += (_, _) => where.Dispose();
            return singleOrDefault;
        }
        catch
        {
            where.Dispose();
            throw;
        }
    }

    [return: DisposeWhenDiscarded]
    public IObservableScalarQuery<TValue> ObserveSum() =>
        ObserveSum(ValueLambdas.Selector);

    [return: DisposeWhenDiscarded]
    public IObservableScalarQuery<TResult> ObserveSum<TResult>(Expression<Func<TKey, TValue, TResult>> selector)
    {
        var toCollectionQuery = ObserveToCollection(selector);
        try
        {
            var sumQuery = toCollectionQuery.ObserveSum();
            sumQuery.Disposed += (_, _) => toCollectionQuery.Dispose();
            return sumQuery;
        }
        catch
        {
            toCollectionQuery.Dispose();
            throw;
        }
    }

    [return: DisposeWhenDiscarded]
    public IObservableCollectionQuery<TValue> ObserveToCollection() =>
        ObserveToCollection(ValueLambdas.Selector);

    [return: DisposeWhenDiscarded]
    public IObservableCollectionQuery<TElement> ObserveToCollection<TElement>(Expression<Func<TKey, TValue, TElement>> selector)
    {
        ArgumentNullException.ThrowIfNull(selector);
        ObservableQuery toCollectionQuery;
        var key = PairSelectors<TElement>.For(selector);
        if (collectionObserver.ExpressionObserver.Optimizer is { } optimizer)
            key = (Expression<Func<KeyValuePair<TKey, TValue>, TElement>>)optimizer(key);
        using (ObservedLock.Enter(ChildrenAccess, this, LockKind.Children))
        {
            if ((cachedToCollectionQueries ??= new(ExpressionEqualityComparer.Default)).TryGetValue(key, out toCollectionQuery!))
            {
                ++toCollectionQuery.Observations;
                return ((ObservableDictionaryToCollectionQuery<TElement, TKey, TValue>)toCollectionQuery).AsScoped();
            }
        }
        var built = new ObservableDictionaryToCollectionQuery<TElement, TKey, TValue>(collectionObserver, this, key);
        built.Observations = 1;
        built.Initialize();
        using (ObservedLock.EnterPastInterrupts(ChildrenAccess, this, LockKind.Children))
        {
            ref var cached = ref CollectionsMarshal.GetValueRefOrAddDefault(cachedToCollectionQueries ??= new(ExpressionEqualityComparer.Default), key, out var exists);
            if (!exists)
            {
                cached = built;
                built.IsCached = true;
                return ((ObservableDictionaryToCollectionQuery<TElement, TKey, TValue>)built).AsScoped();
            }
            toCollectionQuery = cached!;
            ++toCollectionQuery.Observations;
        }
        return ObservableQuery.ReleaseLosingBuild(built, ((ObservableDictionaryToCollectionQuery<TElement, TKey, TValue>)toCollectionQuery).AsScoped());
    }

    [return: DisposeWhenDiscarded]
    public IObservableDictionaryQuery<TKey, TValue> ObserveUsingSynchronizationContext(SynchronizationContext synchronizationContext)
    {
        ArgumentNullException.ThrowIfNull(synchronizationContext);
        ObservableDictionaryUsingSynchronizationContextQuery<TKey, TValue> usingSynchronizationContextQuery;
        using (ObservedLock.Enter(ChildrenAccess, this, LockKind.Children))
        {
            if ((cachedUsingSynchronizationContextQueries ??= new(ReferenceEqualityComparer.Instance)).TryGetValue(synchronizationContext, out usingSynchronizationContextQuery!))
            {
                ++usingSynchronizationContextQuery.Observations;
                return usingSynchronizationContextQuery.AsScoped();
            }
        }
        var built = new ObservableDictionaryUsingSynchronizationContextQuery<TKey, TValue>(collectionObserver, this, synchronizationContext);
        built.Observations = 1;
        built.Initialize();
        using (ObservedLock.EnterPastInterrupts(ChildrenAccess, this, LockKind.Children))
        {
            ref var cached = ref CollectionsMarshal.GetValueRefOrAddDefault(cachedUsingSynchronizationContextQueries ??= new(ReferenceEqualityComparer.Instance), synchronizationContext, out var exists);
            if (!exists)
            {
                cached = built;
                built.IsCached = true;
                return built.AsScoped();
            }
            usingSynchronizationContextQuery = cached!;
            ++usingSynchronizationContextQuery.Observations;
        }
        return ObservableQuery.ReleaseLosingBuild(built, usingSynchronizationContextQuery.AsScoped());
    }

    [return: DisposeWhenDiscarded]
    public IObservableDictionaryQuery<TKey, TValue> ObserveUsingSynchronizationContextEventually(SynchronizationContext synchronizationContext)
    {
        ArgumentNullException.ThrowIfNull(synchronizationContext);
        ObservableDictionaryUsingSynchronizationContextEventuallyQuery<TKey, TValue> usingSynchronizationContextEventuallyQuery;
        using (ObservedLock.Enter(ChildrenAccess, this, LockKind.Children))
        {
            if ((cachedUsingSynchronizationContextEventuallyQueries ??= new(ReferenceEqualityComparer.Instance)).TryGetValue(synchronizationContext, out usingSynchronizationContextEventuallyQuery!))
            {
                ++usingSynchronizationContextEventuallyQuery.Observations;
                return usingSynchronizationContextEventuallyQuery.AsScoped();
            }
        }
        var built = new ObservableDictionaryUsingSynchronizationContextEventuallyQuery<TKey, TValue>(collectionObserver, this, synchronizationContext);
        built.Observations = 1;
        built.Initialize();
        using (ObservedLock.EnterPastInterrupts(ChildrenAccess, this, LockKind.Children))
        {
            ref var cached = ref CollectionsMarshal.GetValueRefOrAddDefault(cachedUsingSynchronizationContextEventuallyQueries ??= new(ReferenceEqualityComparer.Instance), synchronizationContext, out var exists);
            if (!exists)
            {
                cached = built;
                built.IsCached = true;
                return built.AsScoped();
            }
            usingSynchronizationContextEventuallyQuery = cached!;
            ++usingSynchronizationContextEventuallyQuery.Observations;
        }
        return ObservableQuery.ReleaseLosingBuild(built, usingSynchronizationContextEventuallyQuery.AsScoped());
    }

    [return: DisposeWhenDiscarded]
    public IObservableScalarQuery<TValue> ObserveValueFor(TKey key) =>
        ObserveValueFor(key, false);

    [return: DisposeWhenDiscarded]
    public IObservableScalarQuery<TValue> ObserveValueForOrDefault(TKey key) =>
        ObserveValueFor(key, true);

    /// <summary>
    /// Looks up a key in something kept on the specified context as <see cref="ObservableQuery.ReadOnContext{T}(SynchronizationContext, Func{T})"/> reads it, marked there as a consumer's look-up where it is one and what the comparer throws would otherwise be noted
    /// </summary>
    private protected T LookUpOnContext<T>(SynchronizationContext synchronizationContext, Func<T> lookUp) =>
        ReadOnContext(synchronizationContext, KeyLookUp.IsUnderway && KeyComparer is IKeyEqualityNotingThrows ? KeyLookUp.Carry(lookUp) : lookUp);

    [return: DisposeWhenDiscarded]
    IObservableScalarQuery<TValue> ObserveValueFor(TKey key, bool notFoundIsDefault)
    {
        ArgumentNullException.ThrowIfNull(key);
        ObservableDictionaryValueForQuery<TKey, TValue> valueForQuery;
        var cacheKey = (key, notFoundIsDefault);
        using (ObservedLock.Enter(ChildrenAccess, this, LockKind.Children))
        {
            if ((cachedValueForQueries ??= new(KeyComparer is ReferenceEqualityComparer ? CachedValueForQueryReferenceComparer.Default : null)).TryGetValue(cacheKey, out valueForQuery!))
            {
                ++valueForQuery.Observations;
                return valueForQuery.AsScoped();
            }
        }
        var built = new ObservableDictionaryValueForQuery<TKey, TValue>(collectionObserver, this, key, notFoundIsDefault);
        built.Observations = 1;
        built.Initialize();
        using (ObservedLock.EnterPastInterrupts(ChildrenAccess, this, LockKind.Children))
        {
            ref var cached = ref CollectionsMarshal.GetValueRefOrAddDefault(cachedValueForQueries ??= new(KeyComparer is ReferenceEqualityComparer ? CachedValueForQueryReferenceComparer.Default : null), cacheKey, out var exists);
            if (!exists)
            {
                cached = built;
                built.IsCached = true;
                return built.AsScoped();
            }
            valueForQuery = cached!;
            ++valueForQuery.Observations;
        }
        return ObservableQuery.ReleaseLosingBuild(built, valueForQuery.AsScoped());
    }

    [return: DisposeWhenDiscarded]
    public IObservableDictionaryQuery<TKey, TValue> ObserveWhere(Expression<Func<TKey, TValue, bool>> predicate)
    {
        ArgumentNullException.ThrowIfNull(predicate);
        ObservableQuery whereQuery;
        var key = PairPredicates.For(predicate);
        if (collectionObserver.ExpressionObserver.Optimizer is { } optimizer)
            key = (Expression<Func<KeyValuePair<TKey, TValue>, bool>>)optimizer(key);
        using (ObservedLock.Enter(ChildrenAccess, this, LockKind.Children))
        {
            if ((cachedWhereQueries ??= new(ExpressionEqualityComparer.Default)).TryGetValue(key, out whereQuery!))
            {
                ++whereQuery.Observations;
                return ((ObservableDictionaryWhereQuery<TKey, TValue>)whereQuery).AsScoped();
            }
        }
        var built = new ObservableDictionaryWhereQuery<TKey, TValue>(collectionObserver, this, key);
        built.Observations = 1;
        built.Initialize();
        using (ObservedLock.EnterPastInterrupts(ChildrenAccess, this, LockKind.Children))
        {
            ref var cached = ref CollectionsMarshal.GetValueRefOrAddDefault(cachedWhereQueries ??= new(ExpressionEqualityComparer.Default), key, out var exists);
            if (!exists)
            {
                cached = built;
                built.IsCached = true;
                return ((ObservableDictionaryWhereQuery<TKey, TValue>)built).AsScoped();
            }
            whereQuery = cached!;
            ++whereQuery.Observations;
        }
        return ObservableQuery.ReleaseLosingBuild(built, ((ObservableDictionaryWhereQuery<TKey, TValue>)whereQuery).AsScoped());
    }

    #endregion Observation Methods

    #region Query Disposal Methods

    internal bool QueryDisposed<TAccumulate, TResult>(ObservableDictionaryAggregateQuery<TKey, TValue, TAccumulate, TResult> aggregateQuery)
    {
        if (!ObservedLock.TryEnterUninterrupted(ChildrenAccess, this, LockKind.Children, out var entered))
            return aggregateQuery.OweRelease();
        using (entered)
        {
            var remaining = --aggregateQuery.Observations;
            if (remaining < 0)
                throw new InvalidOperationException("an observation was released more times than it was acquired");
            if (remaining == 0)
            {
                if (aggregateQuery.IsCached)
                    cachedAggregateQueries!.Remove((aggregateQuery.SeedFactory, aggregateQuery.Func, aggregateQuery.ResultSelector));
                return true;
            }
        }
        return false;
    }

    internal bool QueryDisposed(ObservableDictionaryAllQuery<TKey, TValue> query)
    {
        if (!ObservedLock.TryEnterUninterrupted(ChildrenAccess, this, LockKind.Children, out var entered))
            return query.OweRelease();
        using (entered)
        {
            var remaining = --query.Observations;
            if (remaining < 0)
                throw new InvalidOperationException("an observation was released more times than it was acquired");
            if (remaining == 0)
            {
                if (query.IsCached)
                    cachedAllQueries!.Remove(query.Predicate);
                return true;
            }
        }
        return false;
    }

    internal bool QueryDisposed(ObservableDictionaryAnyQuery<TKey, TValue> query)
    {
        if (!ObservedLock.TryEnterUninterrupted(ChildrenAccess, this, LockKind.Children, out var entered))
            return query.OweRelease();
        using (entered)
        {
            var remaining = --query.Observations;
            if (remaining < 0)
                throw new InvalidOperationException("an observation was released more times than it was acquired");
            if (remaining == 0)
            {
                if (query.IsCached)
                    cachedAnyQueries!.Remove(query.Predicate);
                return true;
            }
        }
        return false;
    }

    internal bool QueryDisposed(ObservableDictionaryConcurrentQuery<TKey, TValue> query)
    {
        if (!ObservedLock.TryEnterUninterrupted(ChildrenAccess, this, LockKind.Children, out var entered))
            return query.OweRelease();
        using (entered)
        {
            var remaining = --query.Observations;
            if (remaining < 0)
                throw new InvalidOperationException("an observation was released more times than it was acquired");
            if (remaining == 0)
            {
                if (query.IsCached)
                    cachedConcurrentQuery = null;
                return true;
            }
        }
        return false;
    }

    internal bool QueryDisposed<TResult>(ObservableDictionaryConversionQuery<TKey, TValue, TResult> query)
    {
        if (!ObservedLock.TryEnterUninterrupted(ChildrenAccess, this, LockKind.Children, out var entered))
            return query.OweRelease();
        using (entered)
        {
            var remaining = --query.Observations;
            if (remaining < 0)
                throw new InvalidOperationException("an observation was released more times than it was acquired");
            if (remaining == 0)
            {
                if (query.IsCached)
                    cachedConversionQueries!.Remove((typeof(TResult), query.IsFilter));
                return true;
            }
        }
        return false;
    }

    internal bool QueryDisposed(ObservableDictionaryCountQuery<TKey, TValue> query)
    {
        if (!ObservedLock.TryEnterUninterrupted(ChildrenAccess, this, LockKind.Children, out var entered))
            return query.OweRelease();
        using (entered)
        {
            var remaining = --query.Observations;
            if (remaining < 0)
                throw new InvalidOperationException("an observation was released more times than it was acquired");
            if (remaining == 0)
            {
                if (query.IsCached)
                    cachedCountQuery = null;
                return true;
            }
        }
        return false;
    }

    internal bool QueryDisposed(ObservableDictionaryKeyedQuery<TKey, TValue> query)
    {
        if (!ObservedLock.TryEnterUninterrupted(ChildrenAccess, this, LockKind.Children, out var entered))
            return query.OweRelease();
        using (entered)
        {
            var remaining = --query.Observations;
            if (remaining < 0)
                throw new InvalidOperationException("an observation was released more times than it was acquired");
            if (remaining == 0)
            {
                if (query.IsCached)
                    cachedKeyedQueries!.Remove((query.KeyComparer, query.NotFoundIsDefault));
                return true;
            }
        }
        return false;
    }

    internal bool QueryDisposed<TResultKey, TResultValue>(ObservableDictionarySelectQuery<TResultKey, TResultValue, TKey, TValue> query)
        where TResultKey : notnull
    {
        if (!ObservedLock.TryEnterUninterrupted(ChildrenAccess, this, LockKind.Children, out var entered))
            return query.OweRelease();
        using (entered)
        {
            var remaining = --query.Observations;
            if (remaining < 0)
                throw new InvalidOperationException("an observation was released more times than it was acquired");
            if (remaining == 0)
            {
                if (query.IsCached)
                    cachedSelectQueries!.Remove((query.KeyValuePairSelector, query.EqualityComparer));
                return true;
            }
        }
        return false;
    }

    internal bool QueryDisposed<TElement>(ObservableDictionaryToCollectionQuery<TElement, TKey, TValue> query)
    {
        if (!ObservedLock.TryEnterUninterrupted(ChildrenAccess, this, LockKind.Children, out var entered))
            return query.OweRelease();
        using (entered)
        {
            var remaining = --query.Observations;
            if (remaining < 0)
                throw new InvalidOperationException("an observation was released more times than it was acquired");
            if (remaining == 0)
            {
                if (query.IsCached)
                    cachedToCollectionQueries!.Remove(query.Selector);
                return true;
            }
        }
        return false;
    }

    internal bool QueryDisposed(ObservableDictionaryUsingSynchronizationContextEventuallyQuery<TKey, TValue> usingSynchronizationContextEventuallyQuery)
    {
        if (!ObservedLock.TryEnterUninterrupted(ChildrenAccess, this, LockKind.Children, out var entered))
            return usingSynchronizationContextEventuallyQuery.OweRelease();
        using (entered)
        {
            var remaining = --usingSynchronizationContextEventuallyQuery.Observations;
            if (remaining < 0)
                throw new InvalidOperationException("an observation was released more times than it was acquired");
            if (remaining == 0)
            {
                if (usingSynchronizationContextEventuallyQuery.IsCached)
                    cachedUsingSynchronizationContextEventuallyQueries!.Remove(usingSynchronizationContextEventuallyQuery.SynchronizationContext);
                return true;
            }
        }
        return false;
    }

    internal bool QueryDisposed(ObservableDictionaryUsingSynchronizationContextQuery<TKey, TValue> usingSynchronizationContextQuery)
    {
        if (!ObservedLock.TryEnterUninterrupted(ChildrenAccess, this, LockKind.Children, out var entered))
            return usingSynchronizationContextQuery.OweRelease();
        using (entered)
        {
            var remaining = --usingSynchronizationContextQuery.Observations;
            if (remaining < 0)
                throw new InvalidOperationException("an observation was released more times than it was acquired");
            if (remaining == 0)
            {
                if (usingSynchronizationContextQuery.IsCached)
                    cachedUsingSynchronizationContextQueries!.Remove(usingSynchronizationContextQuery.SynchronizationContext);
                return true;
            }
        }
        return false;
    }

    internal bool QueryDisposed(ObservableDictionaryValueForQuery<TKey, TValue> query)
    {
        if (!ObservedLock.TryEnterUninterrupted(ChildrenAccess, this, LockKind.Children, out var entered))
            return query.OweRelease();
        using (entered)
        {
            var remaining = --query.Observations;
            if (remaining < 0)
                throw new InvalidOperationException("an observation was released more times than it was acquired");
            if (remaining == 0)
            {
                if (query.IsCached)
                    cachedValueForQueries!.Remove((query.Key, query.NotFoundIsDefault));
                return true;
            }
        }
        return false;
    }

    internal bool QueryDisposed(ObservableDictionaryWhereQuery<TKey, TValue> query)
    {
        if (!ObservedLock.TryEnterUninterrupted(ChildrenAccess, this, LockKind.Children, out var entered))
            return query.OweRelease();
        using (entered)
        {
            var remaining = --query.Observations;
            if (remaining < 0)
                throw new InvalidOperationException("an observation was released more times than it was acquired");
            if (remaining == 0)
            {
                if (query.IsCached)
                    cachedWhereQueries!.Remove(query.Predicate);
                return true;
            }
        }
        return false;
    }

    #endregion Query Disposal Methods
}
