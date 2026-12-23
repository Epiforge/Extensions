namespace Epiforge.Extensions.Expressions.Observable.Query;

abstract class ObservableCollectionQuery<TElement>(CollectionObserver collectionObserver) :
    ObservableQuery(collectionObserver),
    IObservableCollectionQuery<TElement>
{
    #region Cache Comparers

    sealed class CachedGroupByQueryEqualityComparer :
        IEqualityComparer<(Expression keySelector, object keyEqualityComaprer)>
    {
        public static CachedGroupByQueryEqualityComparer Default { get; } = new();

        public bool Equals((Expression keySelector, object keyEqualityComaprer) x, (Expression keySelector, object keyEqualityComaprer) y) =>
            ExpressionEqualityComparer.Default.Equals(x.keySelector, y.keySelector) && ReferenceEquals(x.keyEqualityComaprer, y.keyEqualityComaprer);

        public int GetHashCode([DisallowNull] (Expression keySelector, object keyEqualityComaprer) obj)
        {
            var hashCode = new System.HashCode();
            hashCode.Add(ExpressionEqualityComparer.Default.GetHashCode(obj.keySelector));
            hashCode.Add(obj.keyEqualityComaprer?.GetHashCode() ?? 0);
            return hashCode.ToHashCode();
        }
    }

    sealed class CachedLookupQueryEqualityComparer :
        IEqualityComparer<(Expression keySelector, object keyEqualityComaprer)>
    {
        public static CachedLookupQueryEqualityComparer Default { get; } = new();

        public bool Equals((Expression keySelector, object keyEqualityComaprer) x, (Expression keySelector, object keyEqualityComaprer) y) =>
            ExpressionEqualityComparer.Default.Equals(x.keySelector, y.keySelector) && ReferenceEquals(x.keyEqualityComaprer, y.keyEqualityComaprer);

        public int GetHashCode([DisallowNull] (Expression keySelector, object keyEqualityComaprer) obj)
        {
            var hashCode = new System.HashCode();
            hashCode.Add(ExpressionEqualityComparer.Default.GetHashCode(obj.keySelector));
            hashCode.Add(obj.keyEqualityComaprer?.GetHashCode() ?? 0);
            return hashCode.ToHashCode();
        }
    }

    class CachedOrderByQueryEqualityComparer :
        IEqualityComparer<IReadOnlyList<(Expression<Func<TElement, IComparable>> selector, bool isDescending)>>
    {
        public static CachedOrderByQueryEqualityComparer Default { get; } = new();

        public bool Equals(IReadOnlyList<(Expression<Func<TElement, IComparable>> selector, bool isDescending)>? x, IReadOnlyList<(Expression<Func<TElement, IComparable>> selector, bool isDescending)>? y)
        {
            if (x is null)
                return y is null;
            if (y is null)
                return false;
            if (x.Count != y.Count)
                return false;
            for (var i = 0; i < x.Count; ++i)
            {
                var (xSelector, xIsDescending) = x[i];
                var (ySelector, yIsDescending) = y[i];
                if (xIsDescending != yIsDescending)
                    return false;
                if (!ExpressionEqualityComparer.Default.Equals(xSelector, ySelector))
                    return false;
            }
            return true;
        }

        public int GetHashCode([DisallowNull] IReadOnlyList<(Expression<Func<TElement, IComparable>> selector, bool isDescending)> obj)
        {
            var hashCode = new System.HashCode();
            foreach (var (selector, isDescending) in obj)
            {
                hashCode.Add(ExpressionEqualityComparer.Default.GetHashCode(selector));
                hashCode.Add(isDescending);
            }
            return hashCode.ToHashCode();
        }
    }

    class CachedToDictionaryQueryEqualityComparer :
        IEqualityComparer<(Expression keySelector, Expression valueSelector, object equalityComparer)>
    {
        public static CachedToDictionaryQueryEqualityComparer Default { get; } = new();

        public bool Equals((Expression keySelector, Expression valueSelector, object equalityComparer) x, (Expression keySelector, Expression valueSelector, object equalityComparer) y)
        {
            var expressionEqualityComparer = ExpressionEqualityComparer.Default;
            return expressionEqualityComparer.Equals(x.keySelector, y.keySelector) && expressionEqualityComparer.Equals(x.valueSelector, y.valueSelector) && ReferenceEquals(x.equalityComparer, y.equalityComparer);
        }

        public int GetHashCode([DisallowNull] (Expression keySelector, Expression valueSelector, object equalityComparer) obj)
        {
            var hashCode = new System.HashCode();
            var expressionEqualityComparer = ExpressionEqualityComparer.Default;
            hashCode.Add(expressionEqualityComparer.GetHashCode(obj.keySelector));
            hashCode.Add(expressionEqualityComparer.GetHashCode(obj.valueSelector));
            hashCode.Add(obj.equalityComparer);
            return hashCode.ToHashCode();
        }
    }

    sealed class CachedUsingSynchronizationCallbackQueryEqualityComparer :
        IEqualityComparer<(object context, CollectionSynchronizationCallback synchronizationCallback)>
    {
        public static CachedUsingSynchronizationCallbackQueryEqualityComparer Default { get; } = new();

        public bool Equals((object context, CollectionSynchronizationCallback synchronizationCallback) x, (object context, CollectionSynchronizationCallback synchronizationCallback) y) =>
            ReferenceEquals(x.context, y.context) && x.synchronizationCallback == y.synchronizationCallback;

        public int GetHashCode([DisallowNull] (object context, CollectionSynchronizationCallback synchronizationCallback) obj) =>
            System.HashCode.Combine(RuntimeHelpers.GetHashCode(obj.context), obj.synchronizationCallback);
    }

    #endregion Cache Comparers

    /// <summary>
    /// Holds a collection query's caches of the kinds of query built over it less often than a projection, a flattening, a filter or a concatenation, whose caches the query keeps itself, created with the first of them, so that a query over which none is built carries one field for these rather than twenty-five
    /// </summary>
    sealed class ChildQueryCaches
    {
        internal Dictionary<(object seedFactory, object func, object resultSelector), ObservableQuery>? AggregateQueries;
        internal Dictionary<Expression<Func<TElement, bool>>, ObservableCollectionAllQuery<TElement>>? AllQueries;
        internal NullableKeyDictionary<Expression<Func<TElement, bool>>?, ObservableCollectionAnyQuery<TElement>>? AnyQueries;
        internal NullableKeyDictionary<TElement, ObservableCollectionAppendQuery<TElement>>? AppendQueries;
        internal Dictionary<Expression, ObservableQuery>? AverageQueries;
        internal Dictionary<Type, ObservableQuery>? CastQueries;
        internal Dictionary<(int soughtComparison, IComparer<TElement> comparer), ObservableCollectionComparisonQuery<TElement>>? ComparisonQueries;
        internal ObservableCollectionCountQuery<TElement>? CountQuery;
        internal Dictionary<IEqualityComparer<TElement>, ObservableCollectionDistinctQuery<TElement>>? DistinctQueries;
        internal Dictionary<(Expression keySelector, object keyEqualityComparer), ObservableQuery>? GroupByQueries;
        internal Dictionary<Func<int, int>, ObservableCollectionIndexForCountQuery<TElement>>? IndexForCountQueries;
        internal Dictionary<(Index? index, bool outOfRangeIsDefault), ObservableQuery>? IndexQueries;
        internal ObservableCollectionIndividualChangesQuery<TElement>? IndividualChangeQuery;
        internal Dictionary<Type, ObservableQuery>? OfTypeQueries;
        internal Dictionary<IReadOnlyList<(Expression<Func<TElement, IComparable>> selector, bool isDescending)>, ObservableCollectionOrderByQuery<TElement>>? OrderByQueries;
        internal NullableKeyDictionary<TElement, ObservableCollectionPrependQuery<TElement>>? PrependQueries;
        internal Dictionary<Range, ObservableCollectionSliceQuery<TElement>>? SliceQueries;
        internal Dictionary<Expression, ObservableQuery>? SumQueries;
        internal Dictionary<(Expression keySelector, Expression valueSelector, object equalityComparer), ObservableQuery>? ToDictionaryQueries;
        internal Dictionary<(Expression keySelector, object keyEqualityComparer), ObservableQuery>? ToLookupQueries;
        internal Dictionary<(object context, CollectionSynchronizationCallback synchronizationCallback), ObservableCollectionUsingSynchronizationCallbackEventuallyQuery<TElement>>? UsingSynchronizationCallbackEventuallyQueries;
        internal Dictionary<(object context, CollectionSynchronizationCallback synchronizationCallback), ObservableCollectionUsingSynchronizationCallbackQuery<TElement>>? UsingSynchronizationCallbackQueries;
        internal Dictionary<SynchronizationContext, ObservableCollectionUsingSynchronizationContextEventuallyQuery<TElement>>? UsingSynchronizationContextEventuallyQueries;
        internal Dictionary<SynchronizationContext, ObservableCollectionUsingSynchronizationContextQuery<TElement>>? UsingSynchronizationContextQueries;
        internal Dictionary<object, ObservableCollectionUsingSyncRootEventuallyQuery<TElement>>? UsingSyncRootEventuallyQueries;
        internal Dictionary<object, ObservableCollectionUsingSyncRootQuery<TElement>>? UsingSyncRootQueries;
    }

    /// <summary>
    /// Holds the lambdas selecting an element and the key of a grouping of elements by themselves, built once for each element type, since the observer's caches of optimized and compiled lambdas match by reference
    /// </summary>
    static class IdentityLambdas
    {
        internal static readonly Expression<Func<IObservableGrouping<TElement, TElement>, TElement>> GroupingKey = OwedInterrupts.Once<Expression<Func<IObservableGrouping<TElement, TElement>, TElement>>>(static () => grouping => grouping.Key);
        internal static readonly Expression<Func<TElement, TElement>> Selector = OwedInterrupts.Once<Expression<Func<TElement, TElement>>>(static () => element => element);
    }

    /// <summary>
    /// Holds the lambda pairing an element with the key a key selector selects, built once for each key selector and kept for as long as its caller keeps the key selector, since the observer's caches of optimized and compiled lambdas match by reference
    /// </summary>
    static class KeyPairings<TKey>
    {
        static readonly ConditionalWeakTable<Expression<Func<TElement, TKey>>, Expression<Func<TElement, (TElement, TKey)>>> byKeySelector = [];

        internal static Expression<Func<TElement, (TElement, TKey)>> For(Expression<Func<TElement, TKey>> keySelector) =>
            byKeySelector.GetValue(keySelector, static source =>
            {
                var parameter = Expression.Parameter(typeof(TElement), "element");
                return Expression.Lambda<Func<TElement, (TElement, TKey)>>(Expression.New(typeof((TElement, TKey)).GetConstructor([typeof(TElement), typeof(TKey)])!, parameter, LambdaInvocationRewriter.Apply(source, parameter) ?? Expression.Invoke(source, parameter)), parameter);
            });
    }

    /// <summary>
    /// Stands among the deferred notifications for an announcement of the count, made for a change of which nothing is told in any other way
    /// </summary>
    static readonly object countAnnouncement = new();

    /// <summary>
    /// How many times a range is read by index, which a change made meanwhile spoils, before everything is read at once
    /// </summary>
    const int maximumRangeReadAttempts = 4;
    /// <summary>
    /// The name a collection gives its indexer when it announces that the elements it holds have changed
    /// </summary>
    const string indexerPropertyName = "Item[]";
    /// <summary>
    /// Tells apart the elements this query is asked to append or prepend, so that a query built for one is handed out for another only where the two are one: each object by itself where elements are references, and by value where they are not
    /// </summary>
    static readonly IEqualityComparer<TElement> elementIdentity = typeof(TElement).IsValueType ? EqualityComparer<TElement>.Default : (IEqualityComparer<TElement>)(object)ReferenceEqualityComparer.Instance;
    static readonly PropertyChangedEventArgs operationFaultPropertyChangedEventArgs = new(nameof(OperationFault));
    static readonly PropertyChangingEventArgs operationFaultPropertyChangingEventArgs = new(nameof(OperationFault));

    /// <summary>
    /// The count this query last announced, from which it tells whether a change it announces changes the count, kept as -2 less it while the count is announced as changing, so that <see cref="Count"/> then reads it and a subscriber finds the count the change is leaving; -1 until the query is initialized, and for a query which does not announce its count
    /// </summary>
    int announcedCount = -1;
    Dictionary<IObservableCollectionQuery<TElement>, ObservableCollectionConcatQuery<TElement>>? cachedConcatQueries;
    Dictionary<Expression, ObservableQuery>? cachedSelectQueries;
    Dictionary<Expression, ObservableQuery>? cachedSelectManyQueries;
    Dictionary<Expression<Func<TElement, bool>>, ObservableCollectionElementWhereQuery<TElement>>? cachedElementWhereQueries;
    Dictionary<Expression<Func<TElement, bool>>, ObservableCollectionWhereQuery<TElement>>? cachedWhereQueries;
    ChildQueryCaches? childQueryCaches;
    Exception? inheritedOperationFault;
    Exception? operationFault;
    Exception? ownOperationFault;

    public abstract TElement this[int index] { get; }

    object? IList.this[int index]
    {
        get => this[index];
        set => throw new NotSupportedException();
    }

    TElement IList<TElement>.this[int index]
    {
        get => this[index];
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
                count += cachedConcatQueries?.Values.Sum(concatQuery => 1 + concatQuery.CachedObservableQueries) ?? 0;
                count += cachedSelectQueries?.Values.Sum(selectQuery => 1 + selectQuery.CachedObservableQueries) ?? 0;
                count += cachedSelectManyQueries?.Values.Sum(selectManyQuery => 1 + selectManyQuery.CachedObservableQueries) ?? 0;
                count += cachedElementWhereQueries?.Values.Sum(elementWhereQuery => 1 + elementWhereQuery.CachedObservableQueries) ?? 0;
                count += cachedWhereQueries?.Values.Sum(whereQuery => 1 + whereQuery.CachedObservableQueries) ?? 0;
                if (childQueryCaches is { } caches)
                {
                    count += caches.AggregateQueries?.Values.Sum(aggregateQuery => 1 + aggregateQuery.CachedObservableQueries) ?? 0;
                    count += caches.AllQueries?.Values.Sum(allQuery => 1 + allQuery.CachedObservableQueries) ?? 0;
                    count += caches.AnyQueries?.Values.Sum(anyQuery => 1 + anyQuery.CachedObservableQueries) ?? 0;
                    count += caches.AppendQueries?.Values.Sum(appendQuery => 1 + appendQuery.CachedObservableQueries) ?? 0;
                    count += caches.AverageQueries?.Values.Sum(averageQuery => 1 + averageQuery.CachedObservableQueries) ?? 0;
                    count += caches.CastQueries?.Values.Sum(castQuery => 1 + castQuery.CachedObservableQueries) ?? 0;
                    count += caches.ComparisonQueries?.Values.Sum(comparerQuery => 1 + comparerQuery.CachedObservableQueries) ?? 0;
                    count += caches.CountQuery is null ? 0 : 1 + caches.CountQuery.CachedObservableQueries;
                    count += caches.DistinctQueries?.Values.Sum(distinctQuery => 1 + distinctQuery.CachedObservableQueries) ?? 0;
                    count += caches.GroupByQueries?.Values.Sum(groupByQuery => 1 + groupByQuery.CachedObservableQueries) ?? 0;
                    count += caches.IndexForCountQueries?.Values.Sum(indexForCountQuery => 1 + indexForCountQuery.CachedObservableQueries) ?? 0;
                    count += caches.IndexQueries?.Values.Sum(indexQuery => 1 + indexQuery.CachedObservableQueries) ?? 0;
                    count += caches.IndividualChangeQuery is null ? 0 : 1 + caches.IndividualChangeQuery.CachedObservableQueries;
                    count += caches.OfTypeQueries?.Values.Sum(ofTypeQuery => 1 + ofTypeQuery.CachedObservableQueries) ?? 0;
                    count += caches.OrderByQueries?.Values.Sum(orderByQuery => 1 + orderByQuery.CachedObservableQueries) ?? 0;
                    count += caches.PrependQueries?.Values.Sum(prependQuery => 1 + prependQuery.CachedObservableQueries) ?? 0;
                    count += caches.SliceQueries?.Values.Sum(sliceQuery => 1 + sliceQuery.CachedObservableQueries) ?? 0;
                    count += caches.SumQueries?.Values.Sum(sumQuery => 1 + sumQuery.CachedObservableQueries) ?? 0;
                    count += caches.ToDictionaryQueries?.Values.Sum(toDictionaryQuery => 1 + toDictionaryQuery.CachedObservableQueries) ?? 0;
                    count += caches.ToLookupQueries?.Values.Sum(toLookupQuery => 1 + toLookupQuery.CachedObservableQueries) ?? 0;
                    count += caches.UsingSynchronizationCallbackEventuallyQueries?.Values.Sum(usingSynchronizationCallbackEventuallyQuery => 1 + usingSynchronizationCallbackEventuallyQuery.CachedObservableQueries) ?? 0;
                    count += caches.UsingSynchronizationCallbackQueries?.Values.Sum(usingSynchronizationCallbackQuery => 1 + usingSynchronizationCallbackQuery.CachedObservableQueries) ?? 0;
                    count += caches.UsingSynchronizationContextEventuallyQueries?.Values.Sum(usingSynchronizationContextEventuallyQuery => 1 + usingSynchronizationContextEventuallyQuery.CachedObservableQueries) ?? 0;
                    count += caches.UsingSynchronizationContextQueries?.Values.Sum(usingSynchronizationContextQuery => 1 + usingSynchronizationContextQuery.CachedObservableQueries) ?? 0;
                    count += caches.UsingSyncRootEventuallyQueries?.Values.Sum(usingSyncRootEventuallyQuery => 1 + usingSyncRootEventuallyQuery.CachedObservableQueries) ?? 0;
                    count += caches.UsingSyncRootQueries?.Values.Sum(usingSyncRootQuery => 1 + usingSyncRootQuery.CachedObservableQueries) ?? 0;
                }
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

    int ICollection.Count =>
        Count;

    int IReadOnlyCollection<TElement>.Count =>
        Count;

    /// <summary>
    /// Gets the number of elements this query holds now
    /// </summary>
    private protected abstract int CurrentCount { get; }

    /// <summary>
    /// Gets the number of elements this query holds now, by which the library sizes, bounds and indexes what it reads of this query, since <see cref="Count"/> reads what it was while it is announced as changing
    /// </summary>
    internal int HeldCount =>
        CurrentCount;

    /// <summary>
    /// Gets the number of elements reading this query now shows, which is the number it holds unless it keeps none of its own
    /// </summary>
    internal virtual int ShownCount =>
        CurrentCount;

    /// <summary>
    /// Gets whether the count is being announced as changing, during which it reads what it was
    /// </summary>
    private protected bool IsAnnouncingCount =>
        Volatile.Read(ref announcedCount) < -1;

    /// <summary>
    /// Gets the number of elements this query holds as it finishes initializing, before anything but the initializing thread can reach it
    /// </summary>
    private protected virtual int CountAtInitialization =>
        CurrentCount;

    /// <summary>
    /// Yields the element of the source a projection made something this query holds of, for a fault to name, sought about the index it was read or announced at, or everywhere where that is not known; or what is held, where it is itself the element or is not found
    /// </summary>
    internal virtual object? ElementBehind(TElement held, int? index) =>
        held;

    internal virtual bool HasEnumerationPenalty =>
        false;

    internal virtual bool HasIndexerPenalty =>
        false;

    public virtual bool IsSynchronized =>
        false;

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
    /// Shows in this query's own fault a unit a defect left with no answer in place of what it showed for the unit before, or no longer shows the unit, with the lock held
    /// </summary>
    private protected void ExchangeOwedWithAccess(Exception? shown, Exception? made)
    {
        var faultList = new FaultList(OwnOperationFault);
        if (shown is not null)
            faultList.Remove(shown);
        if (made is not null)
            faultList.Add(made);
        OperationFault = faultList.Fault;
    }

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
        if (SetBackedProperty(ref operationFault, in fault, operationFaultPropertyChangingEventArgs, operationFaultPropertyChangedEventArgs))
            OnOperationFaultPublished(fault);
    }

    public virtual object SyncRoot =>
        throw new NotSupportedException("The SyncRoot property may not be used for the synchronization of observable queries; use ObserveUsingSyncRoot instead.");

    internal IObservableCollectionQuery<TElement> AsScoped() =>
        new ScopedObservableCollectionQuery<TElement>(this);

    private protected override IObservableQuery MakeReportHandle() =>
        new ScopedObservableCollectionQuery<TElement>(this, false);

    bool IList.IsFixedSize =>
        false;

    bool IList.IsReadOnly =>
        true;

    bool ICollection<TElement>.IsReadOnly =>
        true;

    public event NotifyCollectionChangedEventHandler? CollectionChanged;

    public virtual bool Contains(TElement item)
    {
        if (!HasIndexerPenalty)
            for (int i = 0, ii = Count; i < ii; ++i)
            {
                var element = this[i];
                if (EqualityComparer<TElement>.Default.Equals(element, item))
                    return true;
            }
        else
            foreach (var element in this)
                if (EqualityComparer<TElement>.Default.Equals(element, item))
                    return true;
        return false;
    }

    bool IList.Contains(object? value) =>
        value is TElement element && Contains(element);

    public virtual void CopyTo(Array array, int index)
    {
        if (array is TElement[] typedArray && IsCopiedDirectlyInto(typedArray, index) && TryCopyTo(typedArray, index))
            return;
        if (!HasIndexerPenalty)
            for (int i = 0, ii = Count; i < ii; ++i)
                array.SetValue(this[i], index + i);
        else
        {
            var i = index - 1;
            foreach (var item in this)
                array.SetValue(item, ++i);
        }
    }

    public void CopyTo(TElement[] array, int arrayIndex) =>
        CopyTo((Array)array, arrayIndex);

    /// <summary>
    /// Determines whether elements may be stored into an array without <see cref="Array.SetValue(object, int)"/>, which is so where the array is exactly an array of the element type, since a store into an array of a derived type would fail differently than <see cref="Array.SetValue(object, int)"/> does
    /// </summary>
    static bool IsCopiedDirectlyInto(TElement[] array, int arrayIndex) =>
        array.GetType() == typeof(TElement[]) && arrayIndex >= 0;

    /// <summary>
    /// Copies the elements into an array of exactly their type, where they fit from the index, without boxing them or checking the type of each store
    /// </summary>
    /// <returns><c>true</c> if the elements were copied; otherwise, <c>false</c>, having written nothing, so that the caller fails as <see cref="Array.SetValue(object, int)"/> would</returns>
    private protected virtual bool TryCopyTo(TElement[] array, int arrayIndex)
    {
        var count = Count;
        if (array.Length - arrayIndex < count)
            return false;
        if (!HasIndexerPenalty)
            for (var i = 0; i < count; ++i)
                array[arrayIndex + i] = this[i];
        else
        {
            var i = arrayIndex - 1;
            foreach (var item in this)
                array[++i] = item;
        }
        return true;
    }

    /// <summary>
    /// Brings this query's copy of an observed sequence up to date with a change the sequence announced and then announces it, reading the whole sequence again where the announcement does not say precisely what changed, or where the copy isn't as the sequence was before the change; an interrupt of the thread met meanwhile is owed to it rather than thrown, since the sequence may have others yet to tell of the change
    /// </summary>
    private protected void FollowChange(SequenceCopy<TElement> copy, NotifyCollectionChangedEventArgs e)
    {
        var isMade = false;
        try
        {
            FollowChange(copy, e, ref isMade);
        }
        catch (ThreadInterruptedException ex) when (!isMade && copy.Outdate())
        {
            if (!OweStale(copy, ex))
                throw;
        }
        catch (ThreadInterruptedException ex) when (isMade && OwedInterrupts.Owe(ex))
        {
        }
        catch when (!isMade && copy.Outdate())
        {
            throw;
        }
    }

    /// <summary>
    /// Owes the thread the interrupt which kept a change of a sequence from being followed, leaving the copy stale, so that the sequence is read afresh as its next change is announced, on the thread announcing it, which may read it then; only a query of this library, which is read under its own locks, is read again sooner, when the engine is next used, apart from where changes are followed so that what that captures is made only for an interrupt
    /// </summary>
    /// <remarks>
    /// Any other thread may be using the engine while the sequence's owner changes it, and reading a sequence of the consumer's then could read it torn; until the sequence next changes, the query holds what it held before the change it missed
    /// </remarks>
    bool OweStale(SequenceCopy<TElement> copy, Exception exception) =>
        copy.IsOfQuery ? OweAgain(exception, () => FollowStale(copy)) : OwedInterrupts.Owe(exception);

    /// <summary>
    /// Reads a sequence again for a change of it an interrupt kept from being followed, unless a later change has had it read again since
    /// </summary>
    void FollowStale(SequenceCopy<TElement> copy)
    {
        using var changeHold = HoldOwnChanges();
        if (copy.IsStale)
            FollowChange(copy, new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Reset));
    }

    void FollowChange(SequenceCopy<TElement> copy, NotifyCollectionChangedEventArgs e, ref bool isMade)
    {
        using var changeHold = HoldOwnChanges();
        if (!copy.Place(ref e))
            return;
        if (copy.IsStale)
            e = new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Reset);
        ExceptionDispatchInfo? thrown = null;
        try
        {
            e = copy.ReadDescription(e);
        }
        catch (Exception ex)
        {
            thrown = ExceptionDispatchInfo.Capture(ex);
            e = new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Reset);
        }
        var afresh = copy.Describes(e) ? null : copy.ReadAfresh();
        bool isDeferred;
        using (ObservedLock.Enter(copy, this, LockKind.Access))
            try
            {
                copy.FollowWithAccess(e, afresh);
                isDeferred = DeferNumberedNotification(e);
            }
            catch (Exception ex)
            {
                thrown = ExceptionDispatchInfo.Capture(ex);
                e = new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Reset);
                copy.FollowWithAccess(e, copy.ReadAfresh());
                isDeferred = DeferNumberedNotification(e);
            }
        isMade = true;
        if (!isDeferred)
            using (BoundDelivery())
                RaiseCollectionChanged(e);
        thrown?.Throw();
    }

    public abstract IEnumerator<TElement> GetEnumerator();

    IEnumerator IEnumerable.GetEnumerator() =>
        GetEnumerator();

    /// <summary>
    /// Begins to read the elements this query holds now, for a query built over this one, whose read may run code of the consumer's which changes this one, held unchanged otherwise; where the reader is taking this query up, what this query has announced so far is in what is read, and what it announces from then on is not
    /// </summary>
    /// <remarks>
    /// Copying what is read by index runs nothing of the consumer's which could change this query, but beginning to enumerate a query which reads through to a sequence of the consumer's may, in which case whether what was begun holds that change is not known and it is begun again; it is read whole for a reader which evaluates what it takes as other threads change it
    /// </remarks>
    internal HeldElements<TElement> BeginRead(ObservableQuerySubscription? reader)
    {
        if (!HasIndexerPenalty)
        {
            var count = HeldCount;
            var rented = RentedArrays.Rent<TElement>(count);
            try
            {
                for (var i = 0; i < count; ++i)
                    rented[i] = this[i];
            }
            catch
            {
                RentedArrays.Return(rented, true);
                throw;
            }
            reader?.Heard?.ForgetChanges(ContentsNumber);
            return new(ContentsNumber, rented, count);
        }
        reader?.Heard?.ForgetChanges(ContentsNumber);
        var begun = GetEnumerator();
        if (reader?.Heard is not { } heard)
            return new(ContentsNumber, begun);
        while (heard.HasChanges)
        {
            begun.Dispose();
            heard.StartOver(ContentsNumber);
            ThrowIfPastBound(reader);
            begun = GetEnumerator();
        }
        var held = new HeldElements<TElement>(ContentsNumber, begun);
        return heard.HearsEveryThread ? held.ReadWhole(HeldCount) : held;
    }

    /// <summary>
    /// Takes this query up for a dependent which is to evaluate what it reads without holding this query: subscribes it and reads what this query holds, whole, and its fault, with this query held for just that, so that they are of one moment; what this query announces from then on, on whichever thread, is kept for the dependent until <see cref="ObservableQuery.HoldToEndTakingUp"/>
    /// </summary>
    internal HeldElements<TElement> TakeUp(IObservableQueryDependent dependent, [NotNull] ref ObservableQuerySubscription? subscription, out Exception? operationFault)
    {
        using var changeHold = HoldChangesOf(this);
        subscription = SubscribeDependent(dependent, true, true);
        operationFault = OperationFault;
        return BeginRead(subscription);
    }

    internal override int CountElementsBrought(object eventArguments) =>
        eventArguments is NotifyCollectionChangedEventArgs { Action: not NotifyCollectionChangedAction.Reset } e ? e.NewItems?.Count ?? 1 : HeldCount;

    /// <summary>
    /// Copies the elements this query holds now, which copying it as any other collection is copied does not do while its count is announced as changing
    /// </summary>
    internal List<TElement> ReadHeld()
    {
        var held = new List<TElement>(HeldCount);
        foreach (var element in this)
            held.Add(element);
        return held;
    }

    /// <summary>
    /// Adds the elements this query shows from one position up to another to a list, reading no others, and yields whether it shows that many; what it adds is what it showed at one time, though another thread changes it meanwhile
    /// </summary>
    internal virtual bool TryReadRange(int start, int end, List<TElement> elements)
    {
        var began = elements.Count;
        for (var attempt = 0; attempt < maximumRangeReadAttempts; ++attempt)
        {
            var number = ContentsNumber;
            var available = Math.Min(end, HeldCount);
            try
            {
                for (var position = start; position < available; ++position)
                    elements.Add(this[position]);
            }
            catch (Exception) when (ContentsNumber != number)
            {
            }
            if (ContentsNumber == number)
                return available >= end;
            elements.RemoveRange(began, elements.Count - began);
        }
        var held = ReadHeld();
        for (int position = start, ii = Math.Min(end, held.Count); position < ii; ++position)
            elements.Add(held[position]);
        return held.Count >= end;
    }

    /// <summary>
    /// Copies what a sequence holds, by enumerating it where it is a query of this library, whose count may be announced as changing
    /// </summary>
    internal static List<TElement> CopyOf(IEnumerable<TElement> sequence)
    {
        if (sequence is not IObservableQuery)
            return new(sequence);
        var copy = new List<TElement>();
        foreach (var element in sequence)
            copy.Add(element);
        return copy;
    }

    public IReadOnlyList<TElement> GetRange(int index, int count)
    {
        var list = new List<TElement>();
        if (!HasIndexerPenalty)
            for (int i = index, ii = Math.Min(index + count, Count); i < ii; ++i)
                list.Add(this[i]);
        else
        {
            var enumerating = -1;
            foreach (var item in this)
            {
                ++enumerating;
                if (enumerating < index)
                    continue;
                if (list.Count >= count)
                    break;
                list.Add(item);
            }
        }
        return list.AsReadOnly();
    }

    public int IndexOf(TElement item)
    {
        if (!HasIndexerPenalty)
        {
            for (int i = 0, ii = Count; i < ii; ++i)
                if (EqualityComparer<TElement>.Default.Equals(this[i], item))
                    return i;
        }
        else
        {
            var enumerating = -1;
            foreach (var element in this)
            {
                ++enumerating;
                if (EqualityComparer<TElement>.Default.Equals(element, item))
                    return enumerating;
            }
        }
        return -1;
    }

    int IList.IndexOf(object? value) =>
        value is TElement element ? IndexOf(element) : -1;

    /// <summary>
    /// Gets whether this query announces its count, which it does from the collection notifications it delivers, and so only where it delivers them for every change
    /// </summary>
    private protected virtual bool AnnouncesCount =>
        true;

    private protected bool IsChangeObserved =>
        CollectionChanged is not null || HasChangeObservers;

    /// <summary>
    /// Announces the count a change leaves where no notification describing the change will be delivered, because its caller found nothing listening for one, so that a subscriber listening only for the count is still told; whether anything is listening is not read again, since what began to listen since the caller read it is not told of the change
    /// </summary>
    private protected void AnnounceCountOfUnobservedChange()
    {
        if (!DeferNotification(countAnnouncement))
            AnnounceCount();
    }

    protected void OnCollectionChanged(NotifyCollectionChangedEventArgs e)
    {
        if (DeferNumberedNotification(e))
            return;
        using (BoundDelivery())
            RaiseCollectionChanged(e);
    }

    /// <summary>
    /// Passes on the description of a step the collection specified holding what this query holds has made, with the number and to the queries it had as the collection first announced anything of the step (see <see cref="ObservableQuery.NoteStepOfOwnCollection"/>)
    /// </summary>
    private protected void OnOwnCollectionChanged(NotifyCollectionChangedEventArgs e)
    {
        var (number, bound) = TakeStepOfOwnCollection();
        if (DeferNotification(e, number))
            return;
        RaiseWithNumber(number);
        using (BoundDelivery(bound))
            RaiseCollectionChanged(e);
    }

    /// <summary>
    /// Passes on a property change of the collection holding what this query holds, which announces one of its count or of its contents once it has made a step and before it describes it
    /// </summary>
    private protected void OnOwnCollectionPropertyChanged(PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(Count) or indexerPropertyName)
            NoteStepOfOwnCollection();
        OnPropertyChanged(e);
    }

    /// <summary>
    /// Called once this query has announced a change in <see cref="OperationFault" />, so that queries which are part of this one can report it
    /// </summary>
    private protected virtual void OnOperationFaultPublished(Exception? fault)
    {
    }

    private protected override void OnInitialized()
    {
        if (AnnouncesCount)
            announcedCount = CountAtInitialization;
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
    /// Announces the count a change leaves, before the first of the notifications describing it, as a collection which changes in place does, so that the count is announced as changing while it still reads what it was and as changed once it reads what the change leaves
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
        var number = TakeRaisingNumber();
        ExceptionDispatchInfo? thrown = null;
        try
        {
            ObservableQuerySeams.Raising?.Invoke(this, "count");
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
            ObservableQuerySeams.Raising?.Invoke(this, "dependents");
            NotifyDependents(e, number);
        }
        catch (Exception ex)
        {
            Keep(ref thrown, ex);
        }
        try
        {
            ObservableQuerySeams.Raising?.Invoke(this, "event");
            if (CollectionChanged is { } collectionChanged)
            {
                var outer = BeginDelivering(number);
                try
                {
                    collectionChanged(this, e);
                }
                finally
                {
                    EndDelivering(outer);
                }
            }
        }
        catch (Exception ex)
        {
            Keep(ref thrown, ex);
        }
        thrown?.Throw();
        Logger.WhenTracing()?.LogTrace(Collections.EventIds.Epiforge_Extensions_Collections_RaisedCollectionChanged, "Raised CollectionChanged: {EventArgs}", eventArgs);
    }

    private protected override void TellWhole(ObservableQuerySubscription subscription, ref ExceptionDispatchInfo? thrown)
    {
        TellOf(subscription, operationFaultPropertyChangingEventArgs, operationFaultPropertyChangedEventArgs, ref thrown);
        KeepingThrown(() => subscription.Dependent.OnDependencyCollectionChanged(subscription, new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Reset)), ref thrown);
        if (announcedCount != -1)
            TellOf(subscription, countPropertyChangingEventArgs, countPropertyChangedEventArgs, ref thrown);
    }

    private protected override void RaiseWhole(ref ExceptionDispatchInfo? thrown)
    {
        RaiseBothOf(operationFaultPropertyChangingEventArgs, operationFaultPropertyChangedEventArgs, ref thrown);
        NumberRaising();
        KeepingThrown(() => RaiseCollectionChanged(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Reset)), ref thrown);
        if (announcedCount != -1)
            RaiseBothOf(countPropertyChangingEventArgs, countPropertyChangedEventArgs, ref thrown);
    }

    private protected override void RaiseNotification(object eventArguments)
    {
        if (ReferenceEquals(eventArguments, countAnnouncement))
            AnnounceCount();
        else if (eventArguments is NotifyCollectionChangedEventArgs collectionChangedEventArgs)
            RaiseCollectionChanged(collectionChangedEventArgs);
        else
            base.RaiseNotification(eventArguments);
    }

    #region Unsupported Operations

    int IList.Add(object? value) =>
        throw new NotSupportedException();

    void ICollection<TElement>.Add(TElement item) =>
        throw new NotSupportedException();

    void IList.Clear() =>
        throw new NotSupportedException();

    void ICollection<TElement>.Clear() =>
        throw new NotSupportedException();

    void IList.Insert(int index, object? value) =>
        throw new NotSupportedException();

    void IList<TElement>.Insert(int index, TElement item) =>
        throw new NotSupportedException();

    void IList.Remove(object? value) =>
        throw new NotSupportedException();

    bool ICollection<TElement>.Remove(TElement item) =>
        throw new NotSupportedException();

    void IList.RemoveAt(int index) =>
        throw new NotSupportedException();

    void IList<TElement>.RemoveAt(int index) =>
        throw new NotSupportedException();

    #endregion Unsupported Operations

    #region Observation Methods

    [return: DisposeWhenDiscarded]
    public IObservableScalarQuery<TResult> ObserveAggregate<TAccumulate, TResult>(Func<TAccumulate> seedFactory, Func<TAccumulate, TElement, TAccumulate> func, Func<TAccumulate, TResult> resultSelector)
    {
        ArgumentNullException.ThrowIfNull(seedFactory);
        ArgumentNullException.ThrowIfNull(func);
        ArgumentNullException.ThrowIfNull(resultSelector);
        ObservableCollectionAggregateQuery<TElement, TAccumulate, TResult> aggregateQuery;
        using (ObservedLock.Enter(ChildrenAccess, this, LockKind.Children))
        {
            var caches = childQueryCaches ??= new();
            var key = (seedFactory, func, resultSelector);
            if ((caches.AggregateQueries ??= []).TryGetValue(key, out var cachedAggregateQuery))
            {
                aggregateQuery = (ObservableCollectionAggregateQuery<TElement, TAccumulate, TResult>)cachedAggregateQuery;
                ++aggregateQuery.Observations;
                return aggregateQuery.AsScoped();
            }
        }
        var built = new ObservableCollectionAggregateQuery<TElement, TAccumulate, TResult>(collectionObserver, this, seedFactory, func, resultSelector);
        built.Observations = 1;
        built.Initialize();
        using (ObservedLock.EnterPastInterrupts(ChildrenAccess, this, LockKind.Children))
        {
            var caches = childQueryCaches ??= new();
            var key = (seedFactory, func, resultSelector);
            ref var cached = ref CollectionsMarshal.GetValueRefOrAddDefault(caches.AggregateQueries ??= [], key, out var exists);
            if (!exists)
            {
                cached = built;
                built.IsCached = true;
                return built.AsScoped();
            }
            aggregateQuery = (ObservableCollectionAggregateQuery<TElement, TAccumulate, TResult>)cached!;
            ++aggregateQuery.Observations;
        }
        return ObservableQuery.ReleaseLosingBuild(built, aggregateQuery.AsScoped());
    }

    [return: DisposeWhenDiscarded]
    public IObservableScalarQuery<bool> ObserveAll(Expression<Func<TElement, bool>> predicate)
    {
        ArgumentNullException.ThrowIfNull(predicate);
        ObservableCollectionAllQuery<TElement> allQuery;
        var key = predicate;
        if (collectionObserver.ExpressionObserver.Optimizer is { } optimizer)
            key = (Expression<Func<TElement, bool>>)optimizer(key);
        using (ObservedLock.Enter(ChildrenAccess, this, LockKind.Children))
        {
            var caches = childQueryCaches ??= new();
            if ((caches.AllQueries ??= new(ExpressionEqualityComparer.Default)).TryGetValue(key, out allQuery!))
            {
                ++allQuery.Observations;
                return allQuery.AsScoped();
            }
        }
        var built = new ObservableCollectionAllQuery<TElement>(collectionObserver, this, key);
        built.Observations = 1;
        built.Initialize();
        using (ObservedLock.EnterPastInterrupts(ChildrenAccess, this, LockKind.Children))
        {
            var caches = childQueryCaches ??= new();
            ref var cached = ref CollectionsMarshal.GetValueRefOrAddDefault(caches.AllQueries ??= new(ExpressionEqualityComparer.Default), key, out var exists);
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
        ObservableCollectionAnyQuery<TElement> anyQuery;
        using (ObservedLock.Enter(ChildrenAccess, this, LockKind.Children))
        {
            var caches = childQueryCaches ??= new();
            if ((caches.AnyQueries ??= new(ExpressionEqualityComparer.Default!)).TryGetValue(null, out anyQuery!))
            {
                ++anyQuery.Observations;
                return anyQuery.AsScoped();
            }
        }
        var built = new ObservableCollectionAnyQuery<TElement>(collectionObserver, this);
        built.Observations = 1;
        built.Initialize();
        using (ObservedLock.EnterPastInterrupts(ChildrenAccess, this, LockKind.Children))
        {
            var caches = childQueryCaches ??= new();
            if (!(caches.AnyQueries ??= new(ExpressionEqualityComparer.Default!)).TryGetValue(null, out anyQuery!))
            {
                caches.AnyQueries.Add(null, built);
                built.IsCached = true;
                return built.AsScoped();
            }
            ++anyQuery.Observations;
        }
        return ObservableQuery.ReleaseLosingBuild(built, anyQuery.AsScoped());
    }

    [return: DisposeWhenDiscarded]
    public IObservableScalarQuery<bool> ObserveAny(Expression<Func<TElement, bool>> predicate)
    {
        ArgumentNullException.ThrowIfNull(predicate);
        ObservableCollectionAnyQuery<TElement> anyQuery;
        var key = predicate;
        if (collectionObserver.ExpressionObserver.Optimizer is { } optimizer)
            key = (Expression<Func<TElement, bool>>)optimizer(key);
        using (ObservedLock.Enter(ChildrenAccess, this, LockKind.Children))
        {
            var caches = childQueryCaches ??= new();
            if ((caches.AnyQueries ??= new(ExpressionEqualityComparer.Default!)).TryGetValue(key, out anyQuery!))
            {
                ++anyQuery.Observations;
                return anyQuery.AsScoped();
            }
        }
        var built = new ObservableCollectionAnyQuery<TElement>(collectionObserver, this, key);
        built.Observations = 1;
        built.Initialize();
        using (ObservedLock.EnterPastInterrupts(ChildrenAccess, this, LockKind.Children))
        {
            var caches = childQueryCaches ??= new();
            if (!(caches.AnyQueries ??= new(ExpressionEqualityComparer.Default!)).TryGetValue(key, out anyQuery!))
            {
                caches.AnyQueries.Add(key, built);
                built.IsCached = true;
                return built.AsScoped();
            }
            ++anyQuery.Observations;
        }
        return ObservableQuery.ReleaseLosingBuild(built, anyQuery.AsScoped());
    }

    [return: DisposeWhenDiscarded]
    public IObservableScalarQuery<TElement> ObserveAverage() =>
        ObserveAverage(IdentityLambdas.Selector);

    [return: DisposeWhenDiscarded]
    public IObservableCollectionQuery<TElement> ObserveAppend(TElement element)
    {
        ObservableCollectionAppendQuery<TElement> appendQuery;
        using (ObservedLock.Enter(ChildrenAccess, this, LockKind.Children))
        {
            var caches = childQueryCaches ??= new();
            if ((caches.AppendQueries ??= new(elementIdentity)).TryGetValue(element, out appendQuery!))
            {
                ++appendQuery.Observations;
                return appendQuery.AsScoped();
            }
        }
        var built = new ObservableCollectionAppendQuery<TElement>(collectionObserver, this, element);
        built.Observations = 1;
        built.Initialize();
        using (ObservedLock.EnterPastInterrupts(ChildrenAccess, this, LockKind.Children))
        {
            var caches = childQueryCaches ??= new();
            if (!(caches.AppendQueries ??= new(elementIdentity)).TryGetValue(element, out appendQuery!))
            {
                caches.AppendQueries.Add(element, built);
                built.IsCached = true;
                return built.AsScoped();
            }
            ++appendQuery.Observations;
        }
        return ObservableQuery.ReleaseLosingBuild(built, appendQuery.AsScoped());
    }

    [return: DisposeWhenDiscarded]
    public IObservableScalarQuery<TResult> ObserveAverage<TResult>(Expression<Func<TElement, TResult>> selector)
    {
        ArgumentNullException.ThrowIfNull(selector);
        ObservableQuery averageQuery;
        var key = selector;
        if (collectionObserver.ExpressionObserver.Optimizer is { } optimizer)
            key = (Expression<Func<TElement, TResult>>)optimizer(key);
        using (ObservedLock.Enter(ChildrenAccess, this, LockKind.Children))
        {
            var caches = childQueryCaches ??= new();
            if ((caches.AverageQueries ??= new(ExpressionEqualityComparer.Default)).TryGetValue(key, out averageQuery!))
            {
                ++averageQuery.Observations;
                return ((ObservableCollectionAverageQuery<TElement, TResult>)averageQuery).AsScoped();
            }
        }
        var built = new ObservableCollectionAverageQuery<TElement, TResult>(collectionObserver, this, key);
        built.Observations = 1;
        built.Initialize();
        using (ObservedLock.EnterPastInterrupts(ChildrenAccess, this, LockKind.Children))
        {
            var caches = childQueryCaches ??= new();
            ref var cached = ref CollectionsMarshal.GetValueRefOrAddDefault(caches.AverageQueries ??= new(ExpressionEqualityComparer.Default), key, out var exists);
            if (!exists)
            {
                cached = built;
                built.IsCached = true;
                return ((ObservableCollectionAverageQuery<TElement, TResult>)built).AsScoped();
            }
            averageQuery = cached!;
            ++averageQuery.Observations;
        }
        return ObservableQuery.ReleaseLosingBuild(built, ((ObservableCollectionAverageQuery<TElement, TResult>)averageQuery).AsScoped());
    }

    [return: DisposeWhenDiscarded]
    public IObservableCollectionQuery<TResult> ObserveCast<TResult>()
    {
        ObservableQuery castQuery;
        using (ObservedLock.Enter(ChildrenAccess, this, LockKind.Children))
        {
            var caches = childQueryCaches ??= new();
            if ((caches.CastQueries ??= []).TryGetValue(typeof(TResult), out castQuery!))
            {
                ++castQuery.Observations;
                return ((ObservableCollectionCastQuery<TElement, TResult>)castQuery).AsScoped();
            }
        }
        var built = new ObservableCollectionCastQuery<TElement, TResult>(collectionObserver, this);
        built.Observations = 1;
        built.Initialize();
        using (ObservedLock.EnterPastInterrupts(ChildrenAccess, this, LockKind.Children))
        {
            var caches = childQueryCaches ??= new();
            if (!(caches.CastQueries ??= []).TryGetValue(typeof(TResult), out castQuery!))
            {
                caches.CastQueries.Add(typeof(TResult), built);
                built.IsCached = true;
                return built.AsScoped();
            }
            ++castQuery.Observations;
        }
        return ObservableQuery.ReleaseLosingBuild(built, ((ObservableCollectionCastQuery<TElement, TResult>)castQuery).AsScoped());
    }

    [return: DisposeWhenDiscarded]
    internal IObservableScalarQuery<TElement> ObserveComparison(int soughtComparison, IComparer<TElement> comparer)
    {
        ArgumentNullException.ThrowIfNull(comparer);
        ObservableCollectionComparisonQuery<TElement> comparisonQuery;
        using (ObservedLock.Enter(ChildrenAccess, this, LockKind.Children))
        {
            var caches = childQueryCaches ??= new();
            if ((caches.ComparisonQueries ??= []).TryGetValue((soughtComparison, comparer), out comparisonQuery!))
            {
                ++comparisonQuery.Observations;
                return comparisonQuery.AsScoped();
            }
        }
        var built = new ObservableCollectionComparisonQuery<TElement>(collectionObserver, this, soughtComparison, comparer);
        built.Observations = 1;
        built.Initialize();
        using (ObservedLock.EnterPastInterrupts(ChildrenAccess, this, LockKind.Children))
        {
            var caches = childQueryCaches ??= new();
            ref var cached = ref CollectionsMarshal.GetValueRefOrAddDefault(caches.ComparisonQueries ??= [], (soughtComparison, comparer), out var exists);
            if (!exists)
            {
                cached = built;
                built.IsCached = true;
                return built.AsScoped();
            }
            comparisonQuery = cached!;
            ++comparisonQuery.Observations;
        }
        return ObservableQuery.ReleaseLosingBuild(built, comparisonQuery.AsScoped());
    }

    [return: DisposeWhenDiscarded]
    IObservableScalarQuery<TResult> ObserveComparison<TResult>(Expression<Func<TElement, TResult>> selector, int soughtComparison, IComparer<TResult> comparer)
    {
        ArgumentNullException.ThrowIfNull(selector);
        ArgumentNullException.ThrowIfNull(comparer);
        var select = ObserveSelect(selector);
        try
        {
            var comparison = ((ScopedObservableCollectionQuery<TResult>)select).query.ObserveComparison(soughtComparison, comparer);
            comparison.Disposed += (_, _) => select.Dispose();
            return comparison;
        }
        catch
        {
            select.Dispose();
            throw;
        }
    }

    /// <summary>
    /// Pairs each element with its key, seeks the pair whose key compares as sought, and returns the element of that pair
    /// </summary>
    [return: DisposeWhenDiscarded]
    IObservableScalarQuery<TElement> ObserveComparisonBy<TKey>(Expression<Func<TElement, TKey>> keySelector, int soughtComparison, IComparer<TKey> comparer)
    {
        ArgumentNullException.ThrowIfNull(keySelector);
        ArgumentNullException.ThrowIfNull(comparer);
        var comparison = ObserveComparison(KeyPairings<TKey>.For(keySelector), soughtComparison, soughtComparison > 0 ? new ObservableCollectionKeyComparer<TElement, TKey>(comparer) : new ObservableCollectionLeastKeyComparer<TElement, TKey>(comparer));
        try
        {
            var element = comparison.ObserveTransform(ObservableCollectionKeyComparer<TElement, TKey>.ElementOf);
            element.Disposed += (_, _) => comparison.Dispose();
            return element;
        }
        catch
        {
            comparison.Dispose();
            throw;
        }
    }

    [return: DisposeWhenDiscarded]
    public IObservableCollectionQuery<TElement> ObserveConcat(IObservableCollectionQuery<TElement> second)
    {
        ArgumentNullException.ThrowIfNull(second);
        if (second is ScopedObservableCollectionQuery<TElement> scopedSecond)
            second = scopedSecond.query;
        ObservableCollectionConcatQuery<TElement> concatQuery;
        using (ObservedLock.Enter(ChildrenAccess, this, LockKind.Children))
        {
            if ((cachedConcatQueries ??= new(ReferenceEqualityComparer.Instance)).TryGetValue(second, out concatQuery!))
            {
                ++concatQuery.Observations;
                return concatQuery.AsScoped();
            }
        }
        var built = new ObservableCollectionConcatQuery<TElement>(collectionObserver, this, second);
        built.Observations = 1;
        built.Initialize();
        using (ObservedLock.EnterPastInterrupts(ChildrenAccess, this, LockKind.Children))
        {
            ref var cached = ref CollectionsMarshal.GetValueRefOrAddDefault(cachedConcatQueries ??= new(ReferenceEqualityComparer.Instance), second, out var exists);
            if (!exists)
            {
                cached = built;
                built.IsCached = true;
                return built.AsScoped();
            }
            concatQuery = cached!;
            ++concatQuery.Observations;
        }
        return ObservableQuery.ReleaseLosingBuild(built, concatQuery.AsScoped());
    }

    [return: DisposeWhenDiscarded]
    public IObservableScalarQuery<int> ObserveCount()
    {
        ObservableCollectionCountQuery<TElement>? countQuery;
        using (ObservedLock.Enter(ChildrenAccess, this, LockKind.Children))
        {
            countQuery = childQueryCaches?.CountQuery;
            if (countQuery is not null)
            {
                ++countQuery.Observations;
                return countQuery.AsScoped();
            }
        }
        var built = new ObservableCollectionCountQuery<TElement>(collectionObserver, this);
        built.Observations = 1;
        built.Initialize();
        using (ObservedLock.EnterPastInterrupts(ChildrenAccess, this, LockKind.Children))
        {
            var caches = childQueryCaches ??= new();
            countQuery = caches.CountQuery;
            if (countQuery is null)
            {
                caches.CountQuery = built;
                built.IsCached = true;
                return built.AsScoped();
            }
            ++countQuery.Observations;
        }
        return ObservableQuery.ReleaseLosingBuild(built, countQuery.AsScoped());
    }

    [return: DisposeWhenDiscarded]
    public IObservableScalarQuery<int> ObserveCount(Expression<Func<TElement, bool>> predicate)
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
    public IObservableCollectionQuery<TElement> ObserveDistinct() =>
        ObserveDistinct(EqualityComparer<TElement>.Default);

    [return: DisposeWhenDiscarded]
    public IObservableCollectionQuery<TElement> ObserveDistinct(IEqualityComparer<TElement> comparer)
    {
        ArgumentNullException.ThrowIfNull(comparer);
        ObservableCollectionDistinctQuery<TElement> distinctQuery;
        using (ObservedLock.Enter(ChildrenAccess, this, LockKind.Children))
        {
            var caches = childQueryCaches ??= new();
            if ((caches.DistinctQueries ??= []).TryGetValue(comparer, out distinctQuery!))
            {
                ++distinctQuery.Observations;
                return distinctQuery.AsScoped();
            }
        }
        var built = new ObservableCollectionDistinctQuery<TElement>(collectionObserver, this, comparer);
        built.Observations = 1;
        built.Initialize();
        using (ObservedLock.EnterPastInterrupts(ChildrenAccess, this, LockKind.Children))
        {
            var caches = childQueryCaches ??= new();
            if (!(caches.DistinctQueries ??= []).TryGetValue(comparer, out distinctQuery!))
            {
                caches.DistinctQueries.Add(comparer, built);
                built.IsCached = true;
                return built.AsScoped();
            }
            ++distinctQuery.Observations;
        }
        return ObservableQuery.ReleaseLosingBuild(built, distinctQuery.AsScoped());
    }

    [return: DisposeWhenDiscarded]
    public IObservableScalarQuery<TElement> ObserveElementAt(int index) =>
        ObserveIndex(new Index(Math.Abs(index), index < 0), false);

    [return: DisposeWhenDiscarded]
    public IObservableScalarQuery<TElement> ObserveElementAt(Func<int, int> indexForCount)
    {
        ArgumentNullException.ThrowIfNull(indexForCount);
        ObservableCollectionIndexForCountQuery<TElement> indexForCountQuery;
        using (ObservedLock.Enter(ChildrenAccess, this, LockKind.Children))
        {
            var caches = childQueryCaches ??= new();
            caches.IndexForCountQueries ??= [];
            if (caches.IndexForCountQueries.TryGetValue(indexForCount, out indexForCountQuery!))
            {
                ++indexForCountQuery.Observations;
                return indexForCountQuery.AsScoped();
            }
        }
        var built = new ObservableCollectionIndexForCountQuery<TElement>(collectionObserver, this, indexForCount);
        built.Observations = 1;
        built.Initialize();
        using (ObservedLock.EnterPastInterrupts(ChildrenAccess, this, LockKind.Children))
        {
            var caches = childQueryCaches ??= new();
            caches.IndexForCountQueries ??= [];
            ref var cached = ref CollectionsMarshal.GetValueRefOrAddDefault(caches.IndexForCountQueries, indexForCount, out var exists);
            if (!exists)
            {
                cached = built;
                built.IsCached = true;
                return built.AsScoped();
            }
            indexForCountQuery = cached!;
            ++indexForCountQuery.Observations;
        }
        return ObservableQuery.ReleaseLosingBuild(built, indexForCountQuery.AsScoped());
    }

    [return: DisposeWhenDiscarded]
    public IObservableScalarQuery<TElement> ObserveElementAtOrDefault(int index) =>
        ObserveIndex(new Index(Math.Abs(index), index < 0), true);

    [return: DisposeWhenDiscarded]
    public IObservableScalarQuery<TElement> ObserveFirst() =>
        ObserveIndex(0, false);

    [return: DisposeWhenDiscarded]
    public IObservableScalarQuery<TElement> ObserveFirst(Expression<Func<TElement, bool>> predicate)
    {
        ArgumentNullException.ThrowIfNull(predicate);
        var where = ObserveWhere(predicate);
        try
        {
            var first = where.ObserveFirst();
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
    public IObservableScalarQuery<TElement> ObserveFirstOrDefault() =>
        ObserveIndex(0, true);

    [return: DisposeWhenDiscarded]
    public IObservableScalarQuery<TElement> ObserveFirstOrDefault(Expression<Func<TElement, bool>> predicate)
    {
        ArgumentNullException.ThrowIfNull(predicate);
        var where = ObserveWhere(predicate);
        try
        {
            var firstOrDefault = where.ObserveFirstOrDefault();
            firstOrDefault.Disposed += (_, _) => where.Dispose();
            return firstOrDefault;
        }
        catch
        {
            where.Dispose();
            throw;
        }
    }

    IObservableScalarQuery<TElement> ObserveIndex(Index? index, bool outOfRangeIsDefault)
    {
        ObservableCollectionIndexQuery<TElement> indexQuery;
        using (ObservedLock.Enter(ChildrenAccess, this, LockKind.Children))
        {
            var caches = childQueryCaches ??= new();
            if ((caches.IndexQueries ??= []).TryGetValue((index, outOfRangeIsDefault), out var cachedIndexQuery))
            {
                indexQuery = (ObservableCollectionIndexQuery<TElement>)cachedIndexQuery;
                ++indexQuery.Observations;
                return indexQuery.AsScoped();
            }
        }
        var built = new ObservableCollectionIndexQuery<TElement>(collectionObserver, this, index, outOfRangeIsDefault);
        built.Observations = 1;
        built.Initialize();
        using (ObservedLock.EnterPastInterrupts(ChildrenAccess, this, LockKind.Children))
        {
            var caches = childQueryCaches ??= new();
            ref var cached = ref CollectionsMarshal.GetValueRefOrAddDefault(caches.IndexQueries ??= [], (index, outOfRangeIsDefault), out var exists);
            if (!exists)
            {
                cached = built;
                built.IsCached = true;
                return built.AsScoped();
            }
            indexQuery = (ObservableCollectionIndexQuery<TElement>)cached!;
            ++indexQuery.Observations;
        }
        return ObservableQuery.ReleaseLosingBuild(built, indexQuery.AsScoped());
    }

    [return: DisposeWhenDiscarded]
    public IObservableCollectionQuery<TElement> ObserveIndividualChanges()
    {
        ObservableCollectionIndividualChangesQuery<TElement>? individualChangesQuery;
        using (ObservedLock.Enter(ChildrenAccess, this, LockKind.Children))
        {
            individualChangesQuery = childQueryCaches?.IndividualChangeQuery;
            if (individualChangesQuery is not null)
            {
                ++individualChangesQuery.Observations;
                return individualChangesQuery.AsScoped();
            }
        }
        var built = new ObservableCollectionIndividualChangesQuery<TElement>(collectionObserver, this);
        built.Observations = 1;
        built.Initialize();
        using (ObservedLock.EnterPastInterrupts(ChildrenAccess, this, LockKind.Children))
        {
            var caches = childQueryCaches ??= new();
            individualChangesQuery = caches.IndividualChangeQuery;
            if (individualChangesQuery is null)
            {
                caches.IndividualChangeQuery = built;
                built.IsCached = true;
                return built.AsScoped();
            }
            ++individualChangesQuery.Observations;
        }
        return ObservableQuery.ReleaseLosingBuild(built, individualChangesQuery.AsScoped());
    }

    [return: DisposeWhenDiscarded]
    public IObservableCollectionQuery<IObservableGrouping<TKey, TElement>> ObserveGroupBy<TKey>(Expression<Func<TElement, TKey>> keySelector) =>
        ObserveGroupBy(keySelector, EqualityComparer<TKey>.Default);

    [return: DisposeWhenDiscarded]
    public IObservableCollectionQuery<IObservableGrouping<TKey, TElement>> ObserveGroupBy<TKey>(Expression<Func<TElement, TKey>> keySelector, IEqualityComparer<TKey> keyEqualityComparer)
    {
        ArgumentNullException.ThrowIfNull(keySelector);
        ArgumentNullException.ThrowIfNull(keyEqualityComparer);
        ObservableQuery groupByQuery;
        var optimizedKeySelector = keySelector;
        if (collectionObserver.ExpressionObserver.Optimizer is { } optimizer)
            optimizedKeySelector = (Expression<Func<TElement, TKey>>)optimizer(optimizedKeySelector);
        var key = (optimizedKeySelector, keyEqualityComparer);
        using (ObservedLock.Enter(ChildrenAccess, this, LockKind.Children))
        {
            var caches = childQueryCaches ??= new();
            if ((caches.GroupByQueries ??= new(CachedGroupByQueryEqualityComparer.Default)).TryGetValue(key, out groupByQuery!))
            {
                ++groupByQuery.Observations;
                return ((ObservableCollectionGroupByQuery<TKey, TElement>)groupByQuery).AsScoped();
            }
        }
        var built = new ObservableCollectionGroupByQuery<TKey, TElement>(collectionObserver, this, optimizedKeySelector, keyEqualityComparer);
        built.Observations = 1;
        built.Initialize();
        using (ObservedLock.EnterPastInterrupts(ChildrenAccess, this, LockKind.Children))
        {
            var caches = childQueryCaches ??= new();
            ref var cached = ref CollectionsMarshal.GetValueRefOrAddDefault(caches.GroupByQueries ??= new(CachedGroupByQueryEqualityComparer.Default), key, out var exists);
            if (!exists)
            {
                cached = built;
                built.IsCached = true;
                return ((ObservableCollectionGroupByQuery<TKey, TElement>)built).AsScoped();
            }
            groupByQuery = cached!;
            ++groupByQuery.Observations;
        }
        return ObservableQuery.ReleaseLosingBuild(built, ((ObservableCollectionGroupByQuery<TKey, TElement>)groupByQuery).AsScoped());
    }

    [return: DisposeWhenDiscarded]
    public IObservableScalarQuery<TElement> ObserveLast() =>
        ObserveIndex(^1, false);

    [return: DisposeWhenDiscarded]
    public IObservableScalarQuery<TElement> ObserveLast(Expression<Func<TElement, bool>> predicate)
    {
        ArgumentNullException.ThrowIfNull(predicate);
        var where = ObserveWhere(predicate);
        try
        {
            var last = where.ObserveLast();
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
    public IObservableScalarQuery<TElement> ObserveLastOrDefault() =>
        ObserveIndex(^1, true);

    [return: DisposeWhenDiscarded]
    public IObservableScalarQuery<TElement> ObserveLastOrDefault(Expression<Func<TElement, bool>> predicate)
    {
        ArgumentNullException.ThrowIfNull(predicate);
        var where = ObserveWhere(predicate);
        try
        {
            var lastOrDefault = where.ObserveLastOrDefault();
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
    public IObservableScalarQuery<TElement> ObserveMax() =>
        ObserveComparison(1, DefaultComparison<TElement>.Comparer);

    [return: DisposeWhenDiscarded]
    public IObservableScalarQuery<TElement> ObserveMax(IComparer<TElement> comparer) =>
        ObserveComparison(1, comparer);

    [return: DisposeWhenDiscarded]
    public IObservableScalarQuery<TResult> ObserveMax<TResult>(Expression<Func<TElement, TResult>> selector) =>
        ObserveComparison(selector, 1, DefaultComparison<TResult>.Comparer);

    [return: DisposeWhenDiscarded]
    public IObservableScalarQuery<TResult> ObserveMax<TResult>(Expression<Func<TElement, TResult>> selector, IComparer<TResult> comparer) =>
        ObserveComparison(selector, 1, comparer);

    [return: DisposeWhenDiscarded]
    public IObservableScalarQuery<TElement> ObserveMaxBy<TKey>(Expression<Func<TElement, TKey>> keySelector) =>
        ObserveComparisonBy(keySelector, 1, DefaultComparison<TKey>.Comparer);

    [return: DisposeWhenDiscarded]
    public IObservableScalarQuery<TElement> ObserveMaxBy<TKey>(Expression<Func<TElement, TKey>> keySelector, IComparer<TKey> comparer) =>
        ObserveComparisonBy(keySelector, 1, comparer);

    [return: DisposeWhenDiscarded]
    public IObservableScalarQuery<TElement> ObserveMin() =>
        ObserveComparison(-1, DefaultComparison<TElement>.Comparer);

    [return: DisposeWhenDiscarded]
    public IObservableScalarQuery<TElement> ObserveMin(IComparer<TElement> comparer) =>
        ObserveComparison(-1, comparer);

    [return: DisposeWhenDiscarded]
    public IObservableScalarQuery<TResult> ObserveMin<TResult>(Expression<Func<TElement, TResult>> selector) =>
        ObserveComparison(selector, -1, DefaultComparison<TResult>.Comparer);

    [return: DisposeWhenDiscarded]
    public IObservableScalarQuery<TResult> ObserveMin<TResult>(Expression<Func<TElement, TResult>> selector, IComparer<TResult> comparer) =>
        ObserveComparison(selector, -1, comparer);

    [return: DisposeWhenDiscarded]
    public IObservableScalarQuery<TElement> ObserveMinBy<TKey>(Expression<Func<TElement, TKey>> keySelector) =>
        ObserveComparisonBy(keySelector, -1, DefaultComparison<TKey>.Comparer);

    [return: DisposeWhenDiscarded]
    public IObservableScalarQuery<TElement> ObserveMinBy<TKey>(Expression<Func<TElement, TKey>> keySelector, IComparer<TKey> comparer) =>
        ObserveComparisonBy(keySelector, -1, comparer);

    [return: DisposeWhenDiscarded]
    public IObservableCollectionQuery<TResult> ObserveOfType<TResult>()
    {
        ObservableQuery ofTypeQuery;
        using (ObservedLock.Enter(ChildrenAccess, this, LockKind.Children))
        {
            var caches = childQueryCaches ??= new();
            if ((caches.OfTypeQueries ??= []).TryGetValue(typeof(TResult), out ofTypeQuery!))
            {
                ++ofTypeQuery.Observations;
                return ((ObservableCollectionOfTypeQuery<TElement, TResult>)ofTypeQuery).AsScoped();
            }
        }
        var built = new ObservableCollectionOfTypeQuery<TElement, TResult>(collectionObserver, this);
        built.Observations = 1;
        built.Initialize();
        using (ObservedLock.EnterPastInterrupts(ChildrenAccess, this, LockKind.Children))
        {
            var caches = childQueryCaches ??= new();
            if (!(caches.OfTypeQueries ??= []).TryGetValue(typeof(TResult), out ofTypeQuery!))
            {
                caches.OfTypeQueries.Add(typeof(TResult), built);
                built.IsCached = true;
                return built.AsScoped();
            }
            ++ofTypeQuery.Observations;
        }
        return ObservableQuery.ReleaseLosingBuild(built, ((ObservableCollectionOfTypeQuery<TElement, TResult>)ofTypeQuery).AsScoped());
    }

    [return: DisposeWhenDiscarded]
    public IObservableCollectionQuery<TElement> ObserveOrderBy(Expression<Func<TElement, IComparable>> selector) =>
        ObserveOrderBy(selector, false);

    [return: DisposeWhenDiscarded]
    public IObservableCollectionQuery<TElement> ObserveOrderBy(Expression<Func<TElement, IComparable>> selector, bool isDescending) =>
        ObserveOrderBy((selector, isDescending));

    [return: DisposeWhenDiscarded]
    public IObservableCollectionQuery<TElement> ObserveOrderBy(params (Expression<Func<TElement, IComparable>> selector, bool isDescending)[] selectorsAndDirections)
    {
        ArgumentNullException.ThrowIfNull(selectorsAndDirections);
        ObservableCollectionOrderByQuery<TElement> orderByQuery;
        var key = selectorsAndDirections.ToList().AsReadOnly();
        if (collectionObserver.ExpressionObserver.Optimizer is { } optimizer)
            key = key.Select(selectorAndDirection => ((Expression<Func<TElement, IComparable>>)optimizer(selectorAndDirection.selector), selectorAndDirection.isDescending)).ToList().AsReadOnly();
        using (ObservedLock.Enter(ChildrenAccess, this, LockKind.Children))
        {
            var caches = childQueryCaches ??= new();
            if ((caches.OrderByQueries ??= new(CachedOrderByQueryEqualityComparer.Default)).TryGetValue(key, out orderByQuery!))
            {
                ++orderByQuery.Observations;
                return orderByQuery.AsScoped();
            }
        }
        var built = new ObservableCollectionOrderByQuery<TElement>(collectionObserver, this, key);
        built.Observations = 1;
        built.Initialize();
        var isBuiltCached = false;
        using (ObservedLock.EnterPastInterrupts(ChildrenAccess, this, LockKind.Children))
        {
            var caches = childQueryCaches ??= new();
            ref var cached = ref CollectionsMarshal.GetValueRefOrAddDefault(caches.OrderByQueries ??= new(CachedOrderByQueryEqualityComparer.Default), key, out var exists);
            if (!exists)
            {
                cached = built;
                built.IsCached = true;
                isBuiltCached = true;
            }
            else
            {
                orderByQuery = cached!;
                ++orderByQuery.Observations;
            }
        }
        if (isBuiltCached)
        {
            if (built.WhyElementsAreNotObservedDirectly is { } ineligibility)
                collectionObserver.WarnElementsNotObservedDirectly($"ObserveOrderBy({string.Join(", ", key.Select(selectorAndDirection => selectorAndDirection.selector))})", ineligibility);
            return built.AsScoped();
        }
        return ObservableQuery.ReleaseLosingBuild(built, orderByQuery.AsScoped());
    }

    [return: DisposeWhenDiscarded]
    public IObservableCollectionQuery<TElement> ObservePrepend(TElement element)
    {
        ObservableCollectionPrependQuery<TElement> prependQuery;
        using (ObservedLock.Enter(ChildrenAccess, this, LockKind.Children))
        {
            var caches = childQueryCaches ??= new();
            if ((caches.PrependQueries ??= new(elementIdentity)).TryGetValue(element, out prependQuery!))
            {
                ++prependQuery.Observations;
                return prependQuery.AsScoped();
            }
        }
        var built = new ObservableCollectionPrependQuery<TElement>(collectionObserver, this, element);
        built.Observations = 1;
        built.Initialize();
        using (ObservedLock.EnterPastInterrupts(ChildrenAccess, this, LockKind.Children))
        {
            var caches = childQueryCaches ??= new();
            if (!(caches.PrependQueries ??= new(elementIdentity)).TryGetValue(element, out prependQuery!))
            {
                caches.PrependQueries.Add(element, built);
                built.IsCached = true;
                return built.AsScoped();
            }
            ++prependQuery.Observations;
        }
        return ObservableQuery.ReleaseLosingBuild(built, prependQuery.AsScoped());
    }

    [return: DisposeWhenDiscarded]
    public IObservableScalarQuery<(int Ahead, int Tied)> ObserveRank(TElement element, Expression<Func<TElement, IComparable>> selector, bool isDescending) =>
        ObserveRank(element, (selector, isDescending));

    [return: DisposeWhenDiscarded]
    public IObservableScalarQuery<(int Ahead, int Tied)> ObserveRank(TElement element, params (Expression<Func<TElement, IComparable>> selector, bool isDescending)[] selectorsAndDirections)
    {
        var orderBy = ObserveOrderBy(selectorsAndDirections);
        try
        {
            var rank = ((ObservableCollectionOrderByQuery<TElement>)((ScopedObservableCollectionQuery<TElement>)orderBy).query).ObserveRank(element);
            rank.Disposed += (_, _) => orderBy.Dispose();
            return rank;
        }
        catch
        {
            orderBy.Dispose();
            throw;
        }
    }

    [return: DisposeWhenDiscarded]
    public IObservableCollectionQuery<TResult> ObserveSelect<TResult>(Expression<Func<TElement, TResult>> selector)
    {
        ArgumentNullException.ThrowIfNull(selector);
        ObservableQuery selectQuery;
        var key = selector;
        if (collectionObserver.ExpressionObserver.Optimizer is { } optimizer)
            key = (Expression<Func<TElement, TResult>>)optimizer(key);
        using (ObservedLock.Enter(ChildrenAccess, this, LockKind.Children))
        {
            if ((cachedSelectQueries ??= new(ExpressionEqualityComparer.Default)).TryGetValue(key, out selectQuery!))
            {
                ++selectQuery.Observations;
                return ((ObservableCollectionQuery<TResult>)selectQuery).AsScoped();
            }
        }
        collectionObserver.Engine.Observable(key);
        ObservableCollectionQuery<TResult> built;
        var observesElementsDirectly = collectionObserver.Engine.ObservesElementsDirectly;
        string? ineligibility = null;
        if (observesElementsDirectly && collectionObserver.ElementSourcedEvaluator(key, out ineligibility) is { } elementEvaluator)
        {
            built = new ObservableCollectionElementSelectQuery<TElement, TResult>(collectionObserver, this, key, elementEvaluator);
        }
        else
            built = new ObservableCollectionSelectQuery<TElement, TResult>(collectionObserver, this, key);
        built.Observations = 1;
        built.Initialize();
        var isBuiltCached = false;
        using (ObservedLock.EnterPastInterrupts(ChildrenAccess, this, LockKind.Children))
        {
            ref var cached = ref CollectionsMarshal.GetValueRefOrAddDefault(cachedSelectQueries ??= new(ExpressionEqualityComparer.Default), key, out var exists);
            if (!exists)
            {
                cached = built;
                built.IsCached = true;
                isBuiltCached = true;
            }
            else
            {
                selectQuery = cached!;
                ++selectQuery.Observations;
            }
        }
        if (isBuiltCached)
        {
            if (observesElementsDirectly && ineligibility is not null)
                collectionObserver.WarnElementsNotObservedDirectly($"ObserveSelect({key})", ineligibility);
            return built.AsScoped();
        }
        return ObservableQuery.ReleaseLosingBuild(built, ((ObservableCollectionQuery<TResult>)selectQuery).AsScoped());
    }

    [return: DisposeWhenDiscarded]
    public IObservableCollectionQuery<TResult> ObserveSelectMany<TResult>(Expression<Func<TElement, IEnumerable<TResult>>> selector)
    {
        ArgumentNullException.ThrowIfNull(selector);
        ObservableQuery selectManyQuery;
        var key = selector;
        if (collectionObserver.ExpressionObserver.Optimizer is { } optimizer)
            key = (Expression<Func<TElement, IEnumerable<TResult>>>)optimizer(key);
        using (ObservedLock.Enter(ChildrenAccess, this, LockKind.Children))
        {
            if ((cachedSelectManyQueries ??= new(ExpressionEqualityComparer.Default)).TryGetValue(key, out selectManyQuery!))
            {
                ++selectManyQuery.Observations;
                return ((ObservableCollectionSelectManyQuery<TElement, TResult>)selectManyQuery).AsScoped();
            }
        }
        var built = new ObservableCollectionSelectManyQuery<TElement, TResult>(collectionObserver, this, key);
        built.Observations = 1;
        built.Initialize();
        using (ObservedLock.EnterPastInterrupts(ChildrenAccess, this, LockKind.Children))
        {
            ref var cached = ref CollectionsMarshal.GetValueRefOrAddDefault(cachedSelectManyQueries ??= new(ExpressionEqualityComparer.Default), key, out var exists);
            if (!exists)
            {
                cached = built;
                built.IsCached = true;
                return ((ObservableCollectionSelectManyQuery<TElement, TResult>)built).AsScoped();
            }
            selectManyQuery = cached!;
            ++selectManyQuery.Observations;
        }
        return ObservableQuery.ReleaseLosingBuild(built, ((ObservableCollectionSelectManyQuery<TElement, TResult>)selectManyQuery).AsScoped());
    }

    [return: DisposeWhenDiscarded]
    public IObservableScalarQuery<TElement> ObserveSingle() =>
        ObserveIndex(null, false);

    [return: DisposeWhenDiscarded]
    public IObservableScalarQuery<TElement> ObserveSingle(Expression<Func<TElement, bool>> predicate)
    {
        ArgumentNullException.ThrowIfNull(predicate);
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
    public IObservableScalarQuery<TElement> ObserveSingleOrDefault() =>
        ObserveIndex(null, true);

    [return: DisposeWhenDiscarded]
    public IObservableScalarQuery<TElement> ObserveSingleOrDefault(Expression<Func<TElement, bool>> predicate)
    {
        ArgumentNullException.ThrowIfNull(predicate);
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
    public IObservableCollectionQuery<TElement> ObserveSkip(int count) =>
        ObserveSlice(new Index(Math.Abs(count), count < 0)..^0);

    [return: DisposeWhenDiscarded]
    public IObservableCollectionQuery<TElement> ObserveSlice(Range range)
    {
        ObservableCollectionSliceQuery<TElement> sliceQuery;
        using (ObservedLock.Enter(ChildrenAccess, this, LockKind.Children))
        {
            var caches = childQueryCaches ??= new();
            if ((caches.SliceQueries ??= []).TryGetValue(range, out sliceQuery!))
            {
                ++sliceQuery.Observations;
                return sliceQuery.AsScoped();
            }
        }
        var built = new ObservableCollectionSliceQuery<TElement>(collectionObserver, this, range);
        built.Observations = 1;
        built.Initialize();
        using (ObservedLock.EnterPastInterrupts(ChildrenAccess, this, LockKind.Children))
        {
            var caches = childQueryCaches ??= new();
            ref var cached = ref CollectionsMarshal.GetValueRefOrAddDefault(caches.SliceQueries ??= [], range, out var exists);
            if (!exists)
            {
                cached = built;
                built.IsCached = true;
                return built.AsScoped();
            }
            sliceQuery = cached!;
            ++sliceQuery.Observations;
        }
        return ObservableQuery.ReleaseLosingBuild(built, sliceQuery.AsScoped());
    }

    [return: DisposeWhenDiscarded]
    public IObservableScalarQuery<TElement> ObserveSum() =>
        ObserveSum(IdentityLambdas.Selector);

    [return: DisposeWhenDiscarded]
    public IObservableScalarQuery<TResult> ObserveSum<TResult>(Expression<Func<TElement, TResult>> selector)
    {
        ArgumentNullException.ThrowIfNull(selector);
        ObservableQuery sumQuery;
        var key = selector;
        if (collectionObserver.ExpressionObserver.Optimizer is { } optimizer)
            key = (Expression<Func<TElement, TResult>>)optimizer(key);
        using (ObservedLock.Enter(ChildrenAccess, this, LockKind.Children))
        {
            var caches = childQueryCaches ??= new();
            if ((caches.SumQueries ??= new(ExpressionEqualityComparer.Default)).TryGetValue(key, out sumQuery!))
            {
                ++sumQuery.Observations;
                return ((ObservableCollectionSumQuery<TElement, TResult>)sumQuery).AsScoped();
            }
        }
        var built = new ObservableCollectionSumQuery<TElement, TResult>(collectionObserver, this, key);
        built.Observations = 1;
        built.Initialize();
        using (ObservedLock.EnterPastInterrupts(ChildrenAccess, this, LockKind.Children))
        {
            var caches = childQueryCaches ??= new();
            ref var cached = ref CollectionsMarshal.GetValueRefOrAddDefault(caches.SumQueries ??= new(ExpressionEqualityComparer.Default), key, out var exists);
            if (!exists)
            {
                cached = built;
                built.IsCached = true;
                return ((ObservableCollectionSumQuery<TElement, TResult>)built).AsScoped();
            }
            sumQuery = cached!;
            ++sumQuery.Observations;
        }
        return ObservableQuery.ReleaseLosingBuild(built, ((ObservableCollectionSumQuery<TElement, TResult>)sumQuery).AsScoped());
    }

    [return: DisposeWhenDiscarded]
    public IObservableCollectionQuery<TElement> ObserveTake(int count) =>
        ObserveSlice(0..new Index(Math.Abs(count), count < 0));

    [return: DisposeWhenDiscarded]
    public IObservableDictionaryQuery<TKey, TElement> ObserveToDictionary<TKey>(Expression<Func<TElement, TKey>> keySelector)
        where TKey : notnull =>
        ObserveToDictionary(keySelector, EqualityComparer<TKey>.Default);

    [return: DisposeWhenDiscarded]
    public IObservableDictionaryQuery<TKey, TElement> ObserveToDictionary<TKey>(Expression<Func<TElement, TKey>> keySelector, IEqualityComparer<TKey> equalityComparer)
        where TKey : notnull =>
        ObserveToDictionary(keySelector, IdentityLambdas.Selector, equalityComparer);

    [return: DisposeWhenDiscarded]
    public IObservableDictionaryQuery<TKey, TValue> ObserveToDictionary<TKey, TValue>(Expression<Func<TElement, TKey>> keySelector, Expression<Func<TElement, TValue>> valueSelector)
        where TKey : notnull =>
        ObserveToDictionary(keySelector, valueSelector, EqualityComparer<TKey>.Default);

    [return: DisposeWhenDiscarded]
    public IObservableDictionaryQuery<TKey, TValue> ObserveToDictionary<TKey, TValue>(Expression<Func<TElement, TKey>> keySelector, Expression<Func<TElement, TValue>> valueSelector, IEqualityComparer<TKey> equalityComparer)
        where TKey : notnull
    {
        ArgumentNullException.ThrowIfNull(keySelector);
        ArgumentNullException.ThrowIfNull(valueSelector);
        ArgumentNullException.ThrowIfNull(equalityComparer);
        ObservableQuery toDictionaryQuery;
        var key = (keySelector, valueSelector, equalityComparer);
        if (collectionObserver.ExpressionObserver.Optimizer is { } optimizer)
            key = ((Expression<Func<TElement, TKey>>)optimizer(keySelector), (Expression<Func<TElement, TValue>>)optimizer(valueSelector), equalityComparer);
        using (ObservedLock.Enter(ChildrenAccess, this, LockKind.Children))
        {
            var caches = childQueryCaches ??= new();
            if ((caches.ToDictionaryQueries ??= new(CachedToDictionaryQueryEqualityComparer.Default)).TryGetValue(key, out toDictionaryQuery!))
            {
                ++toDictionaryQuery.Observations;
                return ((ObservableCollectionToDictionaryQuery<TElement, TKey, TValue>)toDictionaryQuery).AsScoped();
            }
        }
        var built = new ObservableCollectionToDictionaryQuery<TElement, TKey, TValue>(collectionObserver, this, key.keySelector, key.valueSelector, key.equalityComparer);
        built.Observations = 1;
        built.Initialize();
        using (ObservedLock.EnterPastInterrupts(ChildrenAccess, this, LockKind.Children))
        {
            var caches = childQueryCaches ??= new();
            ref var cached = ref CollectionsMarshal.GetValueRefOrAddDefault(caches.ToDictionaryQueries ??= new(CachedToDictionaryQueryEqualityComparer.Default), key, out var exists);
            if (!exists)
            {
                cached = built;
                built.IsCached = true;
                return ((ObservableCollectionToDictionaryQuery<TElement, TKey, TValue>)built).AsScoped();
            }
            toDictionaryQuery = cached!;
            ++toDictionaryQuery.Observations;
        }
        return ObservableQuery.ReleaseLosingBuild(built, ((ObservableCollectionToDictionaryQuery<TElement, TKey, TValue>)toDictionaryQuery).AsScoped());
    }

    [return: DisposeWhenDiscarded]
    public IObservableLookupQuery<TKey, TElement> ObserveToLookup<TKey>(Expression<Func<TElement, TKey>> keySelector)
        where TKey : notnull =>
        ObserveToLookup(keySelector, EqualityComparer<TKey>.Default);

    [return: DisposeWhenDiscarded]
    public IObservableLookupQuery<TKey, TElement> ObserveToLookup<TKey>(Expression<Func<TElement, TKey>> keySelector, IEqualityComparer<TKey> keyEqualityComparer)
        where TKey : notnull
    {
        ArgumentNullException.ThrowIfNull(keySelector);
        ArgumentNullException.ThrowIfNull(keyEqualityComparer);
        ObservableQuery lookupQuery;
        var optimizedKeySelector = keySelector;
        if (collectionObserver.ExpressionObserver.Optimizer is { } optimizer)
            optimizedKeySelector = (Expression<Func<TElement, TKey>>)optimizer(optimizedKeySelector);
        var key = (optimizedKeySelector, keyEqualityComparer);
        using (ObservedLock.Enter(ChildrenAccess, this, LockKind.Children))
        {
            var caches = childQueryCaches ??= new();
            if ((caches.ToLookupQueries ??= new(CachedLookupQueryEqualityComparer.Default)).TryGetValue(key, out lookupQuery!))
            {
                ++lookupQuery.Observations;
                return ((ObservableCollectionLookupQuery<TKey, TElement>)lookupQuery).AsScoped();
            }
        }
        var built = new ObservableCollectionLookupQuery<TKey, TElement>(collectionObserver, this, optimizedKeySelector, keyEqualityComparer);
        built.Observations = 1;
        built.Initialize();
        using (ObservedLock.EnterPastInterrupts(ChildrenAccess, this, LockKind.Children))
        {
            var caches = childQueryCaches ??= new();
            ref var cached = ref CollectionsMarshal.GetValueRefOrAddDefault(caches.ToLookupQueries ??= new(CachedLookupQueryEqualityComparer.Default), key, out var exists);
            if (!exists)
            {
                cached = built;
                built.IsCached = true;
                return ((ObservableCollectionLookupQuery<TKey, TElement>)built).AsScoped();
            }
            lookupQuery = cached!;
            ++lookupQuery.Observations;
        }
        return ObservableQuery.ReleaseLosingBuild(built, ((ObservableCollectionLookupQuery<TKey, TElement>)lookupQuery).AsScoped());
    }

    [return: DisposeWhenDiscarded]
    public IObservableCollectionQuery<TElement> ObserveUsingSynchronizationCallback(object context, CollectionSynchronizationCallback synchronizationCallback)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(synchronizationCallback);
        ObservableCollectionUsingSynchronizationCallbackQuery<TElement> usingSynchronizationCallbackQuery;
        var key = (context, synchronizationCallback);
        using (ObservedLock.Enter(ChildrenAccess, this, LockKind.Children))
        {
            var caches = childQueryCaches ??= new();
            if ((caches.UsingSynchronizationCallbackQueries ??= new(CachedUsingSynchronizationCallbackQueryEqualityComparer.Default)).TryGetValue(key, out usingSynchronizationCallbackQuery!))
            {
                ++usingSynchronizationCallbackQuery.Observations;
                return usingSynchronizationCallbackQuery.AsScoped();
            }
        }
        var built = new ObservableCollectionUsingSynchronizationCallbackQuery<TElement>(collectionObserver, this, context, synchronizationCallback);
        built.Observations = 1;
        built.Initialize();
        using (ObservedLock.EnterPastInterrupts(ChildrenAccess, this, LockKind.Children))
        {
            var caches = childQueryCaches ??= new();
            ref var cached = ref CollectionsMarshal.GetValueRefOrAddDefault(caches.UsingSynchronizationCallbackQueries ??= new(CachedUsingSynchronizationCallbackQueryEqualityComparer.Default), key, out var exists);
            if (!exists)
            {
                cached = built;
                built.IsCached = true;
                return built.AsScoped();
            }
            usingSynchronizationCallbackQuery = cached!;
            ++usingSynchronizationCallbackQuery.Observations;
        }
        return ObservableQuery.ReleaseLosingBuild(built, usingSynchronizationCallbackQuery.AsScoped());
    }

    [return: DisposeWhenDiscarded]
    public IObservableCollectionQuery<TElement> ObserveUsingSynchronizationCallbackEventually(object context, CollectionSynchronizationCallback synchronizationCallback)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(synchronizationCallback);
        ObservableCollectionUsingSynchronizationCallbackEventuallyQuery<TElement> usingSynchronizationCallbackEventuallyQuery;
        var key = (context, synchronizationCallback);
        using (ObservedLock.Enter(ChildrenAccess, this, LockKind.Children))
        {
            var caches = childQueryCaches ??= new();
            if ((caches.UsingSynchronizationCallbackEventuallyQueries ??= new(CachedUsingSynchronizationCallbackQueryEqualityComparer.Default)).TryGetValue(key, out usingSynchronizationCallbackEventuallyQuery!))
            {
                ++usingSynchronizationCallbackEventuallyQuery.Observations;
                return usingSynchronizationCallbackEventuallyQuery.AsScoped();
            }
        }
        var built = new ObservableCollectionUsingSynchronizationCallbackEventuallyQuery<TElement>(collectionObserver, this, context, synchronizationCallback);
        built.Observations = 1;
        built.Initialize();
        using (ObservedLock.EnterPastInterrupts(ChildrenAccess, this, LockKind.Children))
        {
            var caches = childQueryCaches ??= new();
            ref var cached = ref CollectionsMarshal.GetValueRefOrAddDefault(caches.UsingSynchronizationCallbackEventuallyQueries ??= new(CachedUsingSynchronizationCallbackQueryEqualityComparer.Default), key, out var exists);
            if (!exists)
            {
                cached = built;
                built.IsCached = true;
                return built.AsScoped();
            }
            usingSynchronizationCallbackEventuallyQuery = cached!;
            ++usingSynchronizationCallbackEventuallyQuery.Observations;
        }
        return ObservableQuery.ReleaseLosingBuild(built, usingSynchronizationCallbackEventuallyQuery.AsScoped());
    }

    [return: DisposeWhenDiscarded]
    public IObservableCollectionQuery<TElement> ObserveUsingSynchronizationContext(SynchronizationContext synchronizationContext)
    {
        ArgumentNullException.ThrowIfNull(synchronizationContext);
        ObservableCollectionUsingSynchronizationContextQuery<TElement> usingSynchronizationContextQuery;
        using (ObservedLock.Enter(ChildrenAccess, this, LockKind.Children))
        {
            var caches = childQueryCaches ??= new();
            if ((caches.UsingSynchronizationContextQueries ??= new(ReferenceEqualityComparer.Instance)).TryGetValue(synchronizationContext, out usingSynchronizationContextQuery!))
            {
                ++usingSynchronizationContextQuery.Observations;
                return usingSynchronizationContextQuery.AsScoped();
            }
        }
        var built = new ObservableCollectionUsingSynchronizationContextQuery<TElement>(collectionObserver, this, synchronizationContext);
        built.Observations = 1;
        built.Initialize();
        using (ObservedLock.EnterPastInterrupts(ChildrenAccess, this, LockKind.Children))
        {
            var caches = childQueryCaches ??= new();
            ref var cached = ref CollectionsMarshal.GetValueRefOrAddDefault(caches.UsingSynchronizationContextQueries ??= new(ReferenceEqualityComparer.Instance), synchronizationContext, out var exists);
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
    public IObservableCollectionQuery<TElement> ObserveUsingSynchronizationContextEventually(SynchronizationContext synchronizationContext)
    {
        ArgumentNullException.ThrowIfNull(synchronizationContext);
        ObservableCollectionUsingSynchronizationContextEventuallyQuery<TElement> usingSynchronizationContextEventuallyQuery;
        using (ObservedLock.Enter(ChildrenAccess, this, LockKind.Children))
        {
            var caches = childQueryCaches ??= new();
            if ((caches.UsingSynchronizationContextEventuallyQueries ??= new(ReferenceEqualityComparer.Instance)).TryGetValue(synchronizationContext, out usingSynchronizationContextEventuallyQuery!))
            {
                ++usingSynchronizationContextEventuallyQuery.Observations;
                return usingSynchronizationContextEventuallyQuery.AsScoped();
            }
        }
        var built = new ObservableCollectionUsingSynchronizationContextEventuallyQuery<TElement>(collectionObserver, this, synchronizationContext);
        built.Observations = 1;
        built.Initialize();
        using (ObservedLock.EnterPastInterrupts(ChildrenAccess, this, LockKind.Children))
        {
            var caches = childQueryCaches ??= new();
            ref var cached = ref CollectionsMarshal.GetValueRefOrAddDefault(caches.UsingSynchronizationContextEventuallyQueries ??= new(ReferenceEqualityComparer.Instance), synchronizationContext, out var exists);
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
    public IObservableCollectionQuery<TElement> ObserveUsingSyncRoot(object lockObject)
    {
        ArgumentNullException.ThrowIfNull(lockObject);
        ObservableCollectionUsingSyncRootQuery<TElement> usingSyncRootQuery;
        using (ObservedLock.Enter(ChildrenAccess, this, LockKind.Children))
        {
            var caches = childQueryCaches ??= new();
            if ((caches.UsingSyncRootQueries ??= new(ReferenceEqualityComparer.Instance)).TryGetValue(lockObject, out usingSyncRootQuery!))
            {
                ++usingSyncRootQuery.Observations;
                return usingSyncRootQuery.AsScoped();
            }
        }
        var built = new ObservableCollectionUsingSyncRootQuery<TElement>(collectionObserver, this, lockObject);
        built.Observations = 1;
        built.Initialize();
        using (ObservedLock.EnterPastInterrupts(ChildrenAccess, this, LockKind.Children))
        {
            var caches = childQueryCaches ??= new();
            ref var cached = ref CollectionsMarshal.GetValueRefOrAddDefault(caches.UsingSyncRootQueries ??= new(ReferenceEqualityComparer.Instance), lockObject, out var exists);
            if (!exists)
            {
                cached = built;
                built.IsCached = true;
                return built.AsScoped();
            }
            usingSyncRootQuery = cached!;
            ++usingSyncRootQuery.Observations;
        }
        return ObservableQuery.ReleaseLosingBuild(built, usingSyncRootQuery.AsScoped());
    }

    [return: DisposeWhenDiscarded]
    public IObservableCollectionQuery<TElement> ObserveUsingSyncRootEventually(object lockObject)
    {
        ArgumentNullException.ThrowIfNull(lockObject);
        ObservableCollectionUsingSyncRootEventuallyQuery<TElement> usingSyncRootEventuallyQuery;
        using (ObservedLock.Enter(ChildrenAccess, this, LockKind.Children))
        {
            var caches = childQueryCaches ??= new();
            if ((caches.UsingSyncRootEventuallyQueries ??= new(ReferenceEqualityComparer.Instance)).TryGetValue(lockObject, out usingSyncRootEventuallyQuery!))
            {
                ++usingSyncRootEventuallyQuery.Observations;
                return usingSyncRootEventuallyQuery.AsScoped();
            }
        }
        var built = new ObservableCollectionUsingSyncRootEventuallyQuery<TElement>(collectionObserver, this, lockObject);
        built.Observations = 1;
        built.Initialize();
        using (ObservedLock.EnterPastInterrupts(ChildrenAccess, this, LockKind.Children))
        {
            var caches = childQueryCaches ??= new();
            ref var cached = ref CollectionsMarshal.GetValueRefOrAddDefault(caches.UsingSyncRootEventuallyQueries ??= new(ReferenceEqualityComparer.Instance), lockObject, out var exists);
            if (!exists)
            {
                cached = built;
                built.IsCached = true;
                return built.AsScoped();
            }
            usingSyncRootEventuallyQuery = cached!;
            ++usingSyncRootEventuallyQuery.Observations;
        }
        return ObservableQuery.ReleaseLosingBuild(built, usingSyncRootEventuallyQuery.AsScoped());
    }

    [return: DisposeWhenDiscarded]
    public IObservableCollectionQuery<TElement> ObserveWhere(Expression<Func<TElement, bool>> predicate)
    {
        ArgumentNullException.ThrowIfNull(predicate);
        ObservableCollectionWhereQuery<TElement> whereQuery;
        var key = predicate;
        if (collectionObserver.ExpressionObserver.Optimizer is { } optimizer)
            key = (Expression<Func<TElement, bool>>)optimizer(key);
        collectionObserver.Engine.Observable(key);
        var observesElementsDirectly = collectionObserver.Engine.ObservesElementsDirectly;
        string? ineligibility = null;
        if (observesElementsDirectly && collectionObserver.ElementSourcedEvaluator(key, out ineligibility) is { } elementEvaluator)
        {
            ObservableCollectionElementWhereQuery<TElement> elementWhereQuery;
            using (ObservedLock.Enter(ChildrenAccess, this, LockKind.Children))
            {
                if ((cachedElementWhereQueries ??= new(ExpressionEqualityComparer.Default)).TryGetValue(key, out elementWhereQuery!))
                {
                    ++elementWhereQuery.Observations;
                    return elementWhereQuery.AsScoped();
                }
            }
            var listening = new ObservableCollectionElementWhereQuery<TElement>(collectionObserver, this, key, elementEvaluator);
            listening.Observations = 1;
            listening.Initialize();
            using (ObservedLock.EnterPastInterrupts(ChildrenAccess, this, LockKind.Children))
            {
                ref var cachedListening = ref CollectionsMarshal.GetValueRefOrAddDefault(cachedElementWhereQueries ??= new(ExpressionEqualityComparer.Default), key, out var listeningExists);
                if (!listeningExists)
                {
                    cachedListening = listening;
                    listening.IsCached = true;
                    return listening.AsScoped();
                }
                elementWhereQuery = cachedListening!;
                ++elementWhereQuery.Observations;
            }
            return ObservableQuery.ReleaseLosingBuild(listening, elementWhereQuery.AsScoped());
        }
        using (ObservedLock.Enter(ChildrenAccess, this, LockKind.Children))
        {
            if ((cachedWhereQueries ??= new(ExpressionEqualityComparer.Default)).TryGetValue(key, out whereQuery!))
            {
                ++whereQuery.Observations;
                return whereQuery.AsScoped();
            }
        }
        var built = new ObservableCollectionWhereQuery<TElement>(collectionObserver, this, key);
        built.Observations = 1;
        built.Initialize();
        var isBuiltCached = false;
        using (ObservedLock.EnterPastInterrupts(ChildrenAccess, this, LockKind.Children))
        {
            ref var cached = ref CollectionsMarshal.GetValueRefOrAddDefault(cachedWhereQueries ??= new(ExpressionEqualityComparer.Default), key, out var exists);
            if (!exists)
            {
                cached = built;
                built.IsCached = true;
                isBuiltCached = true;
            }
            else
            {
                whereQuery = cached!;
                ++whereQuery.Observations;
            }
        }
        if (isBuiltCached)
        {
            if (observesElementsDirectly && ineligibility is not null)
                collectionObserver.WarnElementsNotObservedDirectly($"ObserveWhere({key})", ineligibility);
            return built.AsScoped();
        }
        return ObservableQuery.ReleaseLosingBuild(built, whereQuery.AsScoped());
    }

    /// <summary>
    /// Determines whether a change of the source's contents names the index of every range it adds, removes, replaces or moves, which a change given no index does not, so that the query takes it as it takes a Reset, following the source again from what it holds and announcing a Reset
    /// </summary>
    private protected static bool NamesItsIndices(NotifyCollectionChangedEventArgs e) =>
        e.Action switch
        {
            NotifyCollectionChangedAction.Add => e.NewStartingIndex >= 0,
            NotifyCollectionChangedAction.Remove => e.OldStartingIndex >= 0,
            NotifyCollectionChangedAction.Replace => e.OldStartingIndex >= 0 && e.NewStartingIndex == e.OldStartingIndex,
            NotifyCollectionChangedAction.Move => e.OldStartingIndex >= 0 && e.NewStartingIndex >= 0,
            _ => false
        };

    #endregion Observation Methods

    #region Query Disposal Methods

    internal bool QueryDisposed<TAccumulate, TResult>(ObservableCollectionAggregateQuery<TElement, TAccumulate, TResult> aggregateQuery)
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
                    childQueryCaches!.AggregateQueries!.Remove((aggregateQuery.SeedFactory, aggregateQuery.Func, aggregateQuery.ResultSelector));
                return true;
            }
        }
        return false;
    }

    internal bool QueryDisposed(ObservableCollectionAllQuery<TElement> allQuery)
    {
        if (!ObservedLock.TryEnterUninterrupted(ChildrenAccess, this, LockKind.Children, out var entered))
            return allQuery.OweRelease();
        using (entered)
        {
            var remaining = --allQuery.Observations;
            if (remaining < 0)
                throw new InvalidOperationException("an observation was released more times than it was acquired");
            if (remaining == 0)
            {
                if (allQuery.IsCached)
                    childQueryCaches!.AllQueries!.Remove(allQuery.Predicate);
                return true;
            }
        }
        return false;
    }

    internal bool QueryDisposed(ObservableCollectionAnyQuery<TElement> anyQuery)
    {
        if (!ObservedLock.TryEnterUninterrupted(ChildrenAccess, this, LockKind.Children, out var entered))
            return anyQuery.OweRelease();
        using (entered)
        {
            var remaining = --anyQuery.Observations;
            if (remaining < 0)
                throw new InvalidOperationException("an observation was released more times than it was acquired");
            if (remaining == 0)
            {
                if (anyQuery.IsCached)
                    childQueryCaches!.AnyQueries!.Remove(anyQuery.Predicate);
                return true;
            }
        }
        return false;
    }

    internal bool QueryDisposed(ObservableCollectionAppendQuery<TElement> appendQuery)
    {
        if (!ObservedLock.TryEnterUninterrupted(ChildrenAccess, this, LockKind.Children, out var entered))
            return appendQuery.OweRelease();
        using (entered)
        {
            var remaining = --appendQuery.Observations;
            if (remaining < 0)
                throw new InvalidOperationException("an observation was released more times than it was acquired");
            if (remaining == 0)
            {
                if (appendQuery.IsCached)
                    childQueryCaches!.AppendQueries!.RemoveKeptBy(appendQuery.Appended);
                return true;
            }
        }
        return false;
    }

    internal bool QueryDisposed<TResult>(ObservableCollectionAverageQuery<TElement, TResult> averageQuery)
    {
        if (!ObservedLock.TryEnterUninterrupted(ChildrenAccess, this, LockKind.Children, out var entered))
            return averageQuery.OweRelease();
        using (entered)
        {
            var remaining = --averageQuery.Observations;
            if (remaining < 0)
                throw new InvalidOperationException("an observation was released more times than it was acquired");
            if (remaining == 0)
            {
                if (averageQuery.IsCached)
                    childQueryCaches!.AverageQueries!.Remove(averageQuery.Selector);
                return true;
            }
        }
        return false;
    }

    internal bool QueryDisposed(ObservableCollectionComparisonQuery<TElement> comparisonQuery)
    {
        if (!ObservedLock.TryEnterUninterrupted(ChildrenAccess, this, LockKind.Children, out var entered))
            return comparisonQuery.OweRelease();
        using (entered)
        {
            var remaining = --comparisonQuery.Observations;
            if (remaining < 0)
                throw new InvalidOperationException("an observation was released more times than it was acquired");
            if (remaining == 0)
            {
                if (comparisonQuery.IsCached)
                    childQueryCaches!.ComparisonQueries!.RemoveKeptBy((comparisonQuery.SoughtComparison, comparisonQuery.Comparer));
                return true;
            }
        }
        return false;
    }

    internal bool QueryDisposed(ObservableCollectionConcatQuery<TElement> concatQuery)
    {
        if (!ObservedLock.TryEnterUninterrupted(ChildrenAccess, this, LockKind.Children, out var entered))
            return concatQuery.OweRelease();
        using (entered)
        {
            var remaining = --concatQuery.Observations;
            if (remaining < 0)
                throw new InvalidOperationException("an observation was released more times than it was acquired");
            if (remaining == 0)
            {
                if (concatQuery.IsCached)
                    cachedConcatQueries!.Remove(concatQuery.Second);
                return true;
            }
        }
        return false;
    }

    internal bool QueryDisposed<TKey>(ObservableCollectionGroupByQuery<TKey, TElement> groupByQuery)
    {
        if (!ObservedLock.TryEnterUninterrupted(ChildrenAccess, this, LockKind.Children, out var entered))
            return groupByQuery.OweRelease();
        using (entered)
        {
            var remaining = --groupByQuery.Observations;
            if (remaining < 0)
                throw new InvalidOperationException("an observation was released more times than it was acquired");
            if (remaining == 0)
            {
                if (groupByQuery.IsCached)
                    childQueryCaches!.GroupByQueries!.RemoveKeptBy((groupByQuery.KeySelector, groupByQuery.KeyEqualityComparer));
                return true;
            }
        }
        return false;
    }

    internal bool QueryDisposed(ObservableCollectionCountQuery<TElement> countQuery)
    {
        if (!ObservedLock.TryEnterUninterrupted(ChildrenAccess, this, LockKind.Children, out var entered))
            return countQuery.OweRelease();
        using (entered)
        {
            var remaining = --countQuery.Observations;
            if (remaining < 0)
                throw new InvalidOperationException("an observation was released more times than it was acquired");
            if (remaining == 0)
            {
                if (countQuery.IsCached)
                    childQueryCaches!.CountQuery = null;
                return true;
            }
        }
        return false;
    }

    internal bool QueryDisposed(ObservableCollectionIndexForCountQuery<TElement> indexForCountQuery)
    {
        if (!ObservedLock.TryEnterUninterrupted(ChildrenAccess, this, LockKind.Children, out var entered))
            return indexForCountQuery.OweRelease();
        using (entered)
        {
            var remaining = --indexForCountQuery.Observations;
            if (remaining < 0)
                throw new InvalidOperationException("an observation was released more times than it was acquired");
            if (remaining == 0)
            {
                if (indexForCountQuery.IsCached)
                    childQueryCaches!.IndexForCountQueries!.Remove(indexForCountQuery.IndexForCount);
                return true;
            }
        }
        return false;
    }

    internal bool QueryDisposed(ObservableCollectionIndexQuery<TElement> indexQuery)
    {
        if (!ObservedLock.TryEnterUninterrupted(ChildrenAccess, this, LockKind.Children, out var entered))
            return indexQuery.OweRelease();
        using (entered)
        {
            var remaining = --indexQuery.Observations;
            if (remaining < 0)
                throw new InvalidOperationException("an observation was released more times than it was acquired");
            if (remaining == 0)
            {
                if (indexQuery.IsCached)
                    childQueryCaches!.IndexQueries!.Remove((indexQuery.Index, indexQuery.OutOfRangeIsDefault));
                return true;
            }
        }
        return false;
    }

    internal bool QueryDisposed(ObservableCollectionIndividualChangesQuery<TElement> individualChangesQuery)
    {
        if (!ObservedLock.TryEnterUninterrupted(ChildrenAccess, this, LockKind.Children, out var entered))
            return individualChangesQuery.OweRelease();
        using (entered)
        {
            var remaining = --individualChangesQuery.Observations;
            if (remaining < 0)
                throw new InvalidOperationException("an observation was released more times than it was acquired");
            if (remaining == 0)
            {
                if (individualChangesQuery.IsCached)
                    childQueryCaches!.IndividualChangeQuery = null;
                return true;
            }
        }
        return false;
    }

    internal bool QueryDisposed<TKey>(ObservableCollectionLookupQuery<TKey, TElement> lookupQuery)
        where TKey : notnull
    {
        if (!ObservedLock.TryEnterUninterrupted(ChildrenAccess, this, LockKind.Children, out var entered))
            return lookupQuery.OweRelease();
        using (entered)
        {
            var remaining = --lookupQuery.Observations;
            if (remaining < 0)
                throw new InvalidOperationException("an observation was released more times than it was acquired");
            if (remaining == 0)
            {
                if (lookupQuery.IsCached)
                    childQueryCaches!.ToLookupQueries!.RemoveKeptBy((lookupQuery.KeySelector, lookupQuery.KeyEqualityComparer));
                return true;
            }
        }
        return false;
    }

    internal bool QueryDisposed<TResult>(ObservableCollectionOfTypeQuery<TElement, TResult> ofTypeQuery)
    {
        if (!ObservedLock.TryEnterUninterrupted(ChildrenAccess, this, LockKind.Children, out var entered))
            return ofTypeQuery.OweRelease();
        using (entered)
        {
            var remaining = --ofTypeQuery.Observations;
            if (remaining < 0)
                throw new InvalidOperationException("an observation was released more times than it was acquired");
            if (remaining == 0)
            {
                if (ofTypeQuery.IsCached)
                    childQueryCaches!.OfTypeQueries!.Remove(typeof(TResult));
                return true;
            }
        }
        return false;
    }

    internal bool QueryDisposed(ObservableCollectionOrderByQuery<TElement> orderByQuery)
    {
        if (!ObservedLock.TryEnterUninterrupted(ChildrenAccess, this, LockKind.Children, out var entered))
            return orderByQuery.OweRelease();
        using (entered)
        {
            var remaining = --orderByQuery.Observations;
            if (remaining < 0)
                throw new InvalidOperationException("an observation was released more times than it was acquired");
            if (remaining == 0)
            {
                if (orderByQuery.IsCached)
                    childQueryCaches!.OrderByQueries!.Remove(orderByQuery.SelectorsAndDirections);
                return true;
            }
        }
        return false;
    }

    internal bool QueryDisposed(ObservableCollectionPrependQuery<TElement> prependQuery)
    {
        if (!ObservedLock.TryEnterUninterrupted(ChildrenAccess, this, LockKind.Children, out var entered))
            return prependQuery.OweRelease();
        using (entered)
        {
            var remaining = --prependQuery.Observations;
            if (remaining < 0)
                throw new InvalidOperationException("an observation was released more times than it was acquired");
            if (remaining == 0)
            {
                if (prependQuery.IsCached)
                    childQueryCaches!.PrependQueries!.RemoveKeptBy(prependQuery.Prepended);
                return true;
            }
        }
        return false;
    }

    internal bool QueryDisposed(ObservableCollectionDistinctQuery<TElement> distinctQuery)
    {
        if (!ObservedLock.TryEnterUninterrupted(ChildrenAccess, this, LockKind.Children, out var entered))
            return distinctQuery.OweRelease();
        using (entered)
        {
            var remaining = --distinctQuery.Observations;
            if (remaining < 0)
                throw new InvalidOperationException("an observation was released more times than it was acquired");
            if (remaining == 0)
            {
                if (distinctQuery.IsCached)
                    childQueryCaches!.DistinctQueries!.RemoveKeptBy(distinctQuery.Comparer);
                return true;
            }
        }
        return false;
    }

    internal bool QueryDisposed<TResult>(ObservableCollectionCastQuery<TElement, TResult> castQuery)
    {
        if (!ObservedLock.TryEnterUninterrupted(ChildrenAccess, this, LockKind.Children, out var entered))
            return castQuery.OweRelease();
        using (entered)
        {
            var remaining = --castQuery.Observations;
            if (remaining < 0)
                throw new InvalidOperationException("an observation was released more times than it was acquired");
            if (remaining == 0)
            {
                if (castQuery.IsCached)
                    childQueryCaches!.CastQueries!.Remove(typeof(TResult));
                return true;
            }
        }
        return false;
    }

    internal bool QueryDisposed<TResult>(ObservableCollectionElementSelectQuery<TElement, TResult> selectQuery)
    {
        if (!ObservedLock.TryEnterUninterrupted(ChildrenAccess, this, LockKind.Children, out var entered))
            return selectQuery.OweRelease();
        using (entered)
        {
            var remaining = --selectQuery.Observations;
            if (remaining < 0)
                throw new InvalidOperationException("an observation was released more times than it was acquired");
            if (remaining == 0)
            {
                if (selectQuery.IsCached)
                    cachedSelectQueries!.Remove(selectQuery.Selector);
                return true;
            }
        }
        return false;
    }

    internal bool QueryDisposed<TResult>(ObservableCollectionSelectQuery<TElement, TResult> selectQuery)
    {
        if (!ObservedLock.TryEnterUninterrupted(ChildrenAccess, this, LockKind.Children, out var entered))
            return selectQuery.OweRelease();
        using (entered)
        {
            var remaining = --selectQuery.Observations;
            if (remaining < 0)
                throw new InvalidOperationException("an observation was released more times than it was acquired");
            if (remaining == 0)
            {
                if (selectQuery.IsCached)
                    cachedSelectQueries!.Remove(selectQuery.Selector);
                return true;
            }
        }
        return false;
    }

    internal bool QueryDisposed<TResult>(ObservableCollectionSelectManyQuery<TElement, TResult> selectManyQuery)
    {
        if (!ObservedLock.TryEnterUninterrupted(ChildrenAccess, this, LockKind.Children, out var entered))
            return selectManyQuery.OweRelease();
        using (entered)
        {
            var remaining = --selectManyQuery.Observations;
            if (remaining < 0)
                throw new InvalidOperationException("an observation was released more times than it was acquired");
            if (remaining == 0)
            {
                if (selectManyQuery.IsCached)
                    cachedSelectManyQueries!.Remove(selectManyQuery.Selector);
                return true;
            }
        }
        return false;
    }

    internal bool QueryDisposed(ObservableCollectionSliceQuery<TElement> sliceQuery)
    {
        if (!ObservedLock.TryEnterUninterrupted(ChildrenAccess, this, LockKind.Children, out var entered))
            return sliceQuery.OweRelease();
        using (entered)
        {
            var remaining = --sliceQuery.Observations;
            if (remaining < 0)
                throw new InvalidOperationException("an observation was released more times than it was acquired");
            if (remaining == 0)
            {
                if (sliceQuery.IsCached)
                    childQueryCaches!.SliceQueries!.Remove(sliceQuery.Range);
                return true;
            }
        }
        return false;
    }

    internal bool QueryDisposed<TResult>(ObservableCollectionSumQuery<TElement, TResult> sumQuery)
    {
        if (!ObservedLock.TryEnterUninterrupted(ChildrenAccess, this, LockKind.Children, out var entered))
            return sumQuery.OweRelease();
        using (entered)
        {
            var remaining = --sumQuery.Observations;
            if (remaining < 0)
                throw new InvalidOperationException("an observation was released more times than it was acquired");
            if (remaining == 0)
            {
                if (sumQuery.IsCached)
                    childQueryCaches!.SumQueries!.Remove(sumQuery.Selector);
                return true;
            }
        }
        return false;
    }

    internal bool QueryDisposed<TKey, TValue>(ObservableCollectionToDictionaryQuery<TElement, TKey, TValue> toDictionaryQuery)
        where TKey : notnull
    {
        if (!ObservedLock.TryEnterUninterrupted(ChildrenAccess, this, LockKind.Children, out var entered))
            return toDictionaryQuery.OweRelease();
        using (entered)
        {
            var remaining = --toDictionaryQuery.Observations;
            if (remaining < 0)
                throw new InvalidOperationException("an observation was released more times than it was acquired");
            if (remaining == 0)
            {
                if (toDictionaryQuery.IsCached)
                    childQueryCaches!.ToDictionaryQueries!.RemoveKeptBy((toDictionaryQuery.KeySelector, toDictionaryQuery.ValueSelector, toDictionaryQuery.EqualityComparer));
                return true;
            }
        }
        return false;
    }

    internal bool QueryDisposed(ObservableCollectionUsingSynchronizationCallbackEventuallyQuery<TElement> usingSynchronizationCallbackEventuallyQuery)
    {
        if (!ObservedLock.TryEnterUninterrupted(ChildrenAccess, this, LockKind.Children, out var entered))
            return usingSynchronizationCallbackEventuallyQuery.OweRelease();
        using (entered)
        {
            var remaining = --usingSynchronizationCallbackEventuallyQuery.Observations;
            if (remaining < 0)
                throw new InvalidOperationException("an observation was released more times than it was acquired");
            if (remaining == 0)
            {
                if (usingSynchronizationCallbackEventuallyQuery.IsCached)
                    childQueryCaches!.UsingSynchronizationCallbackEventuallyQueries!.Remove((usingSynchronizationCallbackEventuallyQuery.Context, usingSynchronizationCallbackEventuallyQuery.SynchronizationCallback));
                return true;
            }
        }
        return false;
    }

    internal bool QueryDisposed(ObservableCollectionUsingSynchronizationCallbackQuery<TElement> usingSynchronizationCallbackQuery)
    {
        if (!ObservedLock.TryEnterUninterrupted(ChildrenAccess, this, LockKind.Children, out var entered))
            return usingSynchronizationCallbackQuery.OweRelease();
        using (entered)
        {
            var remaining = --usingSynchronizationCallbackQuery.Observations;
            if (remaining < 0)
                throw new InvalidOperationException("an observation was released more times than it was acquired");
            if (remaining == 0)
            {
                if (usingSynchronizationCallbackQuery.IsCached)
                    childQueryCaches!.UsingSynchronizationCallbackQueries!.Remove((usingSynchronizationCallbackQuery.Context, usingSynchronizationCallbackQuery.SynchronizationCallback));
                return true;
            }
        }
        return false;
    }

    internal bool QueryDisposed(ObservableCollectionUsingSynchronizationContextEventuallyQuery<TElement> usingSynchronizationContextEventuallyQuery)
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
                    childQueryCaches!.UsingSynchronizationContextEventuallyQueries!.Remove(usingSynchronizationContextEventuallyQuery.SynchronizationContext);
                return true;
            }
        }
        return false;
    }

    internal bool QueryDisposed(ObservableCollectionUsingSynchronizationContextQuery<TElement> usingSynchronizationContextQuery)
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
                    childQueryCaches!.UsingSynchronizationContextQueries!.Remove(usingSynchronizationContextQuery.SynchronizationContext);
                return true;
            }
        }
        return false;
    }

    internal bool QueryDisposed(ObservableCollectionUsingSyncRootEventuallyQuery<TElement> usingSyncRootEventuallyQuery)
    {
        if (!ObservedLock.TryEnterUninterrupted(ChildrenAccess, this, LockKind.Children, out var entered))
            return usingSyncRootEventuallyQuery.OweRelease();
        using (entered)
        {
            var remaining = --usingSyncRootEventuallyQuery.Observations;
            if (remaining < 0)
                throw new InvalidOperationException("an observation was released more times than it was acquired");
            if (remaining == 0)
            {
                if (usingSyncRootEventuallyQuery.IsCached)
                    childQueryCaches!.UsingSyncRootEventuallyQueries!.Remove(usingSyncRootEventuallyQuery.SyncRoot);
                return true;
            }
        }
        return false;
    }

    internal bool QueryDisposed(ObservableCollectionUsingSyncRootQuery<TElement> usingSyncRootQuery)
    {
        if (!ObservedLock.TryEnterUninterrupted(ChildrenAccess, this, LockKind.Children, out var entered))
            return usingSyncRootQuery.OweRelease();
        using (entered)
        {
            var remaining = --usingSyncRootQuery.Observations;
            if (remaining < 0)
                throw new InvalidOperationException("an observation was released more times than it was acquired");
            if (remaining == 0)
            {
                if (usingSyncRootQuery.IsCached)
                    childQueryCaches!.UsingSyncRootQueries!.Remove(usingSyncRootQuery.SyncRoot);
                return true;
            }
        }
        return false;
    }

    internal bool QueryDisposed(ObservableCollectionElementWhereQuery<TElement> elementWhereQuery)
    {
        if (!ObservedLock.TryEnterUninterrupted(ChildrenAccess, this, LockKind.Children, out var entered))
            return elementWhereQuery.OweRelease();
        using (entered)
        {
            var remaining = --elementWhereQuery.Observations;
            if (remaining < 0)
                throw new InvalidOperationException("an observation was released more times than it was acquired");
            if (remaining == 0)
            {
                if (elementWhereQuery.IsCached)
                    cachedElementWhereQueries!.Remove(elementWhereQuery.Predicate);
                return true;
            }
        }
        return false;
    }

    internal bool QueryDisposed(ObservableCollectionWhereQuery<TElement> whereQuery)
    {
        if (!ObservedLock.TryEnterUninterrupted(ChildrenAccess, this, LockKind.Children, out var entered))
            return whereQuery.OweRelease();
        using (entered)
        {
            var remaining = --whereQuery.Observations;
            if (remaining < 0)
                throw new InvalidOperationException("an observation was released more times than it was acquired");
            if (remaining == 0)
            {
                if (whereQuery.IsCached)
                    cachedWhereQueries!.Remove(whereQuery.Predicate);
                return true;
            }
        }
        return false;
    }

    #endregion Query Disposal Methods
}
