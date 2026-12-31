namespace Epiforge.Extensions.Expressions.Observable.Query;

/// <summary>
/// What a consumer holds of a query which yields elements
/// </summary>
class Handle<T> :
    Hold<T>,
    IList,
    ILent,
    IObservableCollectionQuery<T>
{
    protected Handle(Query<T> query) :
        base(query)
    {
    }

    static readonly PropertyChangedEventArgs countChanged = new(nameof(Count));
    static readonly PropertyChangingEventArgs countChanging = new(nameof(Count));
    static readonly PropertyChangedEventArgs faultChanged = new(nameof(OperationFault));
    static readonly PropertyChangingEventArgs faultChanging = new(nameof(OperationFault));
    static readonly PropertyChangedEventArgs indexerChanged = new("Item[]");

    NotifyCollectionChangedEventHandler? collectionChanged;
    NotifyCollectionChangedEventHandler? newCollectionChanged;

    internal override void AddFollowersTo(Followers followers)
    {
        base.AddFollowersTo(followers);
        followers.AddOf(collectionChanged);
        followers.AddOf(newCollectionChanged);
    }

    public event NotifyCollectionChangedEventHandler? CollectionChanged
    {
        add => Add(ref collectionChanged, ref newCollectionChanged, value);
        remove => Remove(ref collectionChanged, ref newCollectionChanged, value);
    }

    public int Count =>
        Query.Count;

    internal override bool IsHeard =>
        collectionChanged is not null || base.IsHeard;

    public Exception? OperationFault =>
        Query.Fault;

    public T this[int index] =>
        Query[index];

    /// <summary>
    /// The query, for something to be made over it, which only whoever still holds it may do
    /// </summary>
    internal Query<T> Usable =>
        IsDisposed ? throw new ObjectDisposedException(nameof(IObservableCollectionQuery<T>)) : Query;

    internal static Handle<T> For(Query<T> query) =>
        query.Hand(new Handle<T>(query));

    public virtual IDisposable? Another() =>
        Lend(() => new Handle<T>(Query));

    public IEnumerator<T> GetEnumerator() =>
        ((IEnumerable<T>)Query.ToArray()).GetEnumerator();

    public IReadOnlyList<T> GetRange(int index, int count) =>
        Query.ToArray()[index..(index + count)];

    static IObservableScalarQuery<TResult> Average<TResult>(Query<T> over, Expression<Func<T, TResult>> selector)
    {
        selector = over.Observer.Plans.Optimized(selector);
        return Total(over, selector, true);
    }

    /// <summary>
    /// Yields what compares values where no comparer was given, or throws if nothing can
    /// </summary>
    internal static IComparer<TKey> ComparerFor<TKey>()
    {
        var type = typeof(TKey);
        if (type.IsSealed && Nullable.GetUnderlyingType(type) is null && !typeof(IComparable<TKey>).IsAssignableFrom(type) && !typeof(IComparable).IsAssignableFrom(type))
            throw new ArgumentException($"No two values of {type} can be compared without a comparer");
        return Comparer<TKey>.Default;
    }

    IObservableScalarQuery<TResult> Extreme<TKey, TResult>(Expression<Func<T, TKey>> selector, IComparer<TKey> comparer, bool isGreatest, Func<T, TKey, TResult> yield)
    {
        ArgumentNullException.ThrowIfNull(selector);
        ArgumentNullException.ThrowIfNull(comparer);
        selector = Query.Observer.Plans.Optimized(selector);
        var over = Usable;
        var reading = Query.Observer.Plans.Read<T, TKey>(selector.Parameters[0], selector.Body);
        var likeness = selector.Body == selector.Parameters[0] && comparer == Comparer<TKey>.Default && OfNet.IsOrdered(typeof(T)) ? new Likeness(over, typeof(Extreme<T, TKey, TResult>), isGreatest, null, []) : null;
        return Scalar(over, likeness, () => new Extreme<T, TKey, TResult>(over, reading, comparer, isGreatest, yield));
    }

    /// <summary>
    /// The element at a place, which is counted from the end if it is negative.
    /// </summary>
    static ScalarHandle<T> At(Query<T> over, int place, Exception? ifNone, Exception? ifOutside = null, bool isToBeAlone = false) =>
        Scalar(over, new(over, typeof(ElementAt<T>), (place, ifNone, ifOutside, isToBeAlone), null, []), () => new ElementAt<T>(over, count => place < 0 ? count + place : place, ifNone, ifOutside, isToBeAlone));

    Query<IObservableGrouping<TKey, T>> Groups<TKey>(Expression<Func<T, TKey>> keySelector, IEqualityComparer<TKey>? comparer, bool isLookup)
    {
        ArgumentNullException.ThrowIfNull(keySelector);
        keySelector = Query.Observer.Plans.Optimized(keySelector);
        var over = Usable;
        var reading = over.Observer.Plans.Read<T, TKey>(keySelector.Parameters[0], keySelector.Body, out var captured);
        return One(over, Likeness.Of(over, typeof(Groups<T, TKey>), isLookup, reading.Plan, keySelector, [.. captured, comparer]), () => new Groups<T, TKey>(over, reading, comparer, isLookup));
    }

    static LookupHandle<TKey, T> Lookup<TKey>(Query<IObservableGrouping<TKey, T>> groups)
        where TKey : notnull
    {
        try
        {
            return groups.Hand(new LookupHandle<TKey, T>((Groups<T, TKey>)groups));
        }
        finally
        {
            groups.LetGo();
        }
    }

    public IObservableScalarQuery<TResult> ObserveAggregate<TAccumulate, TResult>(Func<TAccumulate> seedFactory, Func<TAccumulate, T, TAccumulate> func, Func<TAccumulate, TResult> resultSelector)
    {
        ArgumentNullException.ThrowIfNull(seedFactory);
        ArgumentNullException.ThrowIfNull(func);
        ArgumentNullException.ThrowIfNull(resultSelector);
        return Scalar(new Whole<T, TResult, (Func<TAccumulate> Seed, Func<TAccumulate, T, TAccumulate> Add, Func<TAccumulate, TResult> Yield)>(Usable, (seedFactory, func, resultSelector), static (query, fold) => fold.Yield(query.Fold(fold.Seed, fold.Add))));
    }

    public IObservableScalarQuery<bool> ObserveAll(Expression<Func<T, bool>> predicate)
    {
        ArgumentNullException.ThrowIfNull(predicate);
        return Scalar(Those(Expression.Lambda<Func<T, bool>>(Expression.Not(predicate.Body), predicate.Parameters)), static those => IsEmpty(those, true));
    }

    public IObservableScalarQuery<bool> ObserveAny() =>
        IsEmpty(Usable, false);

    public IObservableScalarQuery<bool> ObserveAny(Expression<Func<T, bool>> predicate) =>
        Scalar(Those(predicate), static those => IsEmpty(those, false));

    public IObservableCollectionQuery<T> ObserveAppend(T element) =>
        With(element, false);

    public IObservableScalarQuery<T> ObserveAverage() =>
        Average(Usable, element => element);

    public IObservableScalarQuery<TResult> ObserveAverage<TResult>(Expression<Func<T, TResult>> selector)
    {
        ArgumentNullException.ThrowIfNull(selector);
        return Average(Usable, selector);
    }

    public IObservableCollectionQuery<TResult> ObserveCast<TResult>() =>
        Usable is Query<TResult> same ? Handle<TResult>.For(same) : Handle<TResult>.ForUsed(CastOf<TResult>(Usable));

    public IObservableCollectionQuery<T> ObserveConcat(IObservableCollectionQuery<T> second)
    {
        ArgumentNullException.ThrowIfNull(second);
        var first = Usable;
        return first.Observer.Using(second, other => ForUsed(Together(first, other, new(first, typeof(Concat<T>), null, null, [other]))));
    }

    public IObservableScalarQuery<int> ObserveCount() =>
        HowMany(Usable);

    public IObservableScalarQuery<int> ObserveCount(Expression<Func<T, bool>> predicate) =>
        Scalar(Those(predicate), HowMany);

    public IObservableScalarQuery<T> ObserveElementAt(int index) =>
        At(Usable, index, Refusals.Outside, Refusals.Outside);

    public IObservableScalarQuery<T> ObserveElementAt(Func<int, int> indexForCount)
    {
        ArgumentNullException.ThrowIfNull(indexForCount);
        return Scalar(new ElementAt<T>(Usable, indexForCount, Refusals.None, Refusals.Outside));
    }

    public IObservableScalarQuery<T?> ObserveElementAtOrDefault(int index) =>
        At(Usable, index, null)!;

    public IObservableScalarQuery<T> ObserveFirst() =>
        At(Usable, 0, Refusals.None);

    public IObservableScalarQuery<T> ObserveFirst(Expression<Func<T, bool>> predicate) =>
        Scalar(Those(predicate), static those => At(those, 0, Refusals.None));

    public IObservableScalarQuery<T?> ObserveFirstOrDefault() =>
        At(Usable, 0, null)!;

    public IObservableScalarQuery<T?> ObserveFirstOrDefault(Expression<Func<T, bool>> predicate) =>
        Scalar(Those(predicate), static those => At(those, 0, null))!;

    public IObservableCollectionQuery<T> ObserveDistinct() =>
        Distinct(null);

    public IObservableCollectionQuery<T> ObserveDistinct(IEqualityComparer<T> comparer)
    {
        ArgumentNullException.ThrowIfNull(comparer);
        return Distinct(comparer);
    }

    Handle<T> Distinct(IEqualityComparer<T>? comparer)
    {
        var over = Usable;
        if (comparer == EqualityComparer<T>.Default)
            comparer = null;
        var likeness = OfNet.Is(typeof(T)) && (comparer is null || ReferenceEquals(comparer, StringComparer.Ordinal) || ReferenceEquals(comparer, StringComparer.OrdinalIgnoreCase)) ? new Likeness(over, typeof(Distinct<T, T>), null, null, [comparer]) : null;
        return ForUsed(One(over, likeness, () => new Distinct<T, T>(over, static (element, _, _) => element, comparer)));
    }

    public IObservableCollectionQuery<IObservableGrouping<TKey, T>> ObserveGroupBy<TKey>(Expression<Func<T, TKey>> keySelector) =>
        Handle<IObservableGrouping<TKey, T>>.ForUsed(Groups(keySelector, null, false));

    public IObservableCollectionQuery<IObservableGrouping<TKey, T>> ObserveGroupBy<TKey>(Expression<Func<T, TKey>> keySelector, IEqualityComparer<TKey> keyEqualityComparer)
    {
        ArgumentNullException.ThrowIfNull(keyEqualityComparer);
        return Handle<IObservableGrouping<TKey, T>>.ForUsed(Groups(keySelector, keyEqualityComparer, false));
    }

    public IObservableCollectionQuery<T> ObserveIndividualChanges()
    {
        var over = Usable;
        return ForUsed(One(over, new(over, typeof(OneByOne<T>), null, null, []), () => new OneByOne<T>(over)));
    }

    public IObservableScalarQuery<T> ObserveLast() =>
        At(Usable, -1, Refusals.None);

    public IObservableScalarQuery<T> ObserveLast(Expression<Func<T, bool>> predicate) =>
        Scalar(Those(predicate), static those => At(those, -1, Refusals.None));

    public IObservableScalarQuery<T?> ObserveLastOrDefault() =>
        At(Usable, -1, null)!;

    public IObservableScalarQuery<T?> ObserveLastOrDefault(Expression<Func<T, bool>> predicate) =>
        Scalar(Those(predicate), static those => At(those, -1, null))!;

    public IObservableScalarQuery<T> ObserveMax() =>
        ObserveMax(element => element, ComparerFor<T>());

    public IObservableScalarQuery<T> ObserveMax(IComparer<T> comparer) =>
        ObserveMax(element => element, comparer);

    public IObservableScalarQuery<TResult> ObserveMax<TResult>(Expression<Func<T, TResult>> selector) =>
        ObserveMax(selector, ComparerFor<TResult>());

    public IObservableScalarQuery<TResult> ObserveMax<TResult>(Expression<Func<T, TResult>> selector, IComparer<TResult> comparer) =>
        Extreme(selector, comparer, true, static (_, value) => value);

    public IObservableScalarQuery<T> ObserveMaxBy<TKey>(Expression<Func<T, TKey>> keySelector) =>
        ObserveMaxBy(keySelector, ComparerFor<TKey>());

    public IObservableScalarQuery<T> ObserveMaxBy<TKey>(Expression<Func<T, TKey>> keySelector, IComparer<TKey> comparer) =>
        Extreme(keySelector, comparer, true, static (element, _) => element);

    public IObservableScalarQuery<T> ObserveMin() =>
        ObserveMin(element => element, ComparerFor<T>());

    public IObservableScalarQuery<T> ObserveMin(IComparer<T> comparer) =>
        ObserveMin(element => element, comparer);

    public IObservableScalarQuery<TResult> ObserveMin<TResult>(Expression<Func<T, TResult>> selector) =>
        ObserveMin(selector, ComparerFor<TResult>());

    public IObservableScalarQuery<TResult> ObserveMin<TResult>(Expression<Func<T, TResult>> selector, IComparer<TResult> comparer) =>
        Extreme(selector, comparer, false, static (_, value) => value);

    public IObservableScalarQuery<T> ObserveMinBy<TKey>(Expression<Func<T, TKey>> keySelector) =>
        ObserveMinBy(keySelector, ComparerFor<TKey>());

    public IObservableScalarQuery<T> ObserveMinBy<TKey>(Expression<Func<T, TKey>> keySelector, IComparer<TKey> comparer) =>
        Extreme(keySelector, comparer, false, static (element, _) => element);

    public IObservableCollectionQuery<TResult> ObserveOfType<TResult>()
    {
        var over = Usable;
        var ofType = One(over, new(over, typeof(Filter<T>), typeof(TResult), null, []), () => new Filter<T>(over, Conversion<T, TResult>.Is));
        try
        {
            return Handle<TResult>.ForUsed(CastOf<TResult>(ofType));
        }
        finally
        {
            ofType.LetGo();
        }
    }

    public IObservableCollectionQuery<T> ObserveOrderBy(Expression<Func<T, IComparable>> selector) =>
        ObserveOrderBy(selector, false);

    public IObservableCollectionQuery<T> ObserveOrderBy(Expression<Func<T, IComparable>> selector, bool isDescending)
    {
        ArgumentNullException.ThrowIfNull(selector);
        return ForUsed(Orderings.By(Usable, selector, isDescending));
    }

    public IObservableCollectionQuery<T> ObserveOrderBy(params (Expression<Func<T, IComparable>> selector, bool isDescending)[] selectorsAndDirections)
    {
        ArgumentNullException.ThrowIfNull(selectorsAndDirections);
        return ForUsed(Orderings.By(Usable, selectorsAndDirections));
    }

    public IObservableCollectionQuery<T> ObservePrepend(T element) =>
        With(element, true);

    public IObservableCollectionQuery<TResult> ObserveSelect<TResult>(Expression<Func<T, TResult>> selector)
    {
        ArgumentNullException.ThrowIfNull(selector);
        selector = Query.Observer.Plans.Optimized(selector);
        var over = Usable;
        var reading = over.Observer.Plans.Read<T, TResult>(selector.Parameters[0], selector.Body, out var captured);
        var likeness = reading.Plan.MayEnd || MakingFinder.IsIn(selector.Body) ? null : Likeness.Of(over, typeof(Projection<T, TResult>), "lambda", reading.Plan, selector, captured);
        return Handle<TResult>.ForUsed(One(over, likeness, () => new Projection<T, TResult>(over, reading)));
    }

    public IObservableCollectionQuery<TResult> ObserveSelectMany<TResult>(Expression<Func<T, IEnumerable<TResult>>> selector)
    {
        ArgumentNullException.ThrowIfNull(selector);
        selector = Query.Observer.Plans.Optimized(selector);
        var over = Usable;
        var reading = over.Observer.Plans.Read<T, IEnumerable<TResult>?>(selector.Parameters[0], selector.Body, out var captured);
        var likeness = SoleCall.Is(selector.Body, over.Observer.Options) ? Likeness.Of(over, typeof(Flattening<T, TResult>), null, reading.Plan, selector, captured) : null;
        return Handle<TResult>.ForUsed(One(over, likeness, () => new Flattening<T, TResult>(over, reading)));
    }

    public IObservableScalarQuery<T> ObserveSingle() =>
        At(Usable, 0, Refusals.None, isToBeAlone: true);

    public IObservableScalarQuery<T> ObserveSingle(Expression<Func<T, bool>> predicate) =>
        Scalar(Those(predicate), static those => At(those, 0, Refusals.None, isToBeAlone: true));

    public IObservableScalarQuery<T?> ObserveSingleOrDefault() =>
        At(Usable, 0, null, isToBeAlone: true)!;

    public IObservableScalarQuery<T?> ObserveSingleOrDefault(Expression<Func<T, bool>> predicate) =>
        Scalar(Those(predicate), static those => At(those, 0, null, isToBeAlone: true))!;

    public IObservableCollectionQuery<T> ObserveSkip(int count) =>
        ObserveSlice(count < 0 ? ^-Math.Max(count, -int.MaxValue).. : count..);

    public IObservableCollectionQuery<T> ObserveSlice(Range range)
    {
        var over = Usable;
        return ForUsed(One(over, new(over, typeof(Slice<T>), range, null, []), () => new Slice<T>(over, range)));
    }

    public IObservableScalarQuery<T> ObserveSum() =>
        ObserveSum(element => element);

    public IObservableScalarQuery<TResult> ObserveSum<TResult>(Expression<Func<T, TResult>> selector)
    {
        ArgumentNullException.ThrowIfNull(selector);
        selector = Query.Observer.Plans.Optimized(selector);
        return Total(Usable, selector, false);
    }

    public IObservableCollectionQuery<T> ObserveTake(int count) =>
        ObserveSlice(count < 0 ? ..^-Math.Max(count, -int.MaxValue) : ..count);

    public IObservableDictionaryQuery<TKey, T> ObserveToDictionary<TKey>(Expression<Func<T, TKey>> keySelector)
        where TKey : notnull =>
        ToDictionary(keySelector, element => element, null);

    public IObservableDictionaryQuery<TKey, T> ObserveToDictionary<TKey>(Expression<Func<T, TKey>> keySelector, IEqualityComparer<TKey> equalityComparer)
        where TKey : notnull =>
        ObserveToDictionary(keySelector, element => element, equalityComparer);

    public IObservableDictionaryQuery<TKey, TValue> ObserveToDictionary<TKey, TValue>(Expression<Func<T, TKey>> keySelector, Expression<Func<T, TValue>> valueSelector)
        where TKey : notnull =>
        ToDictionary(keySelector, valueSelector, null);

    public IObservableDictionaryQuery<TKey, TValue> ObserveToDictionary<TKey, TValue>(Expression<Func<T, TKey>> keySelector, Expression<Func<T, TValue>> valueSelector, IEqualityComparer<TKey> equalityComparer)
        where TKey : notnull
    {
        ArgumentNullException.ThrowIfNull(equalityComparer);
        return ToDictionary(keySelector, valueSelector, equalityComparer);
    }

    public IObservableLookupQuery<TKey, T> ObserveToLookup<TKey>(Expression<Func<T, TKey>> keySelector)
        where TKey : notnull =>
        Lookup(Groups(keySelector, null, true));

    public IObservableLookupQuery<TKey, T> ObserveToLookup<TKey>(Expression<Func<T, TKey>> keySelector, IEqualityComparer<TKey> keyEqualityComparer)
        where TKey : notnull
    {
        ArgumentNullException.ThrowIfNull(keyEqualityComparer);
        return Lookup(Groups(keySelector, keyEqualityComparer, true));
    }

    public IObservableCollectionQuery<T> ObserveUsingSynchronizationCallbackEventually(object context, CollectionSynchronizationCallback synchronizationCallback)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(synchronizationCallback);
        var copy = new CopyByCallback<T>(Usable, context, synchronizationCallback);
        var handle = copy.Handle = For(copy);
        copy.Start();
        return handle;
    }

    public IObservableCollectionQuery<T> ObserveUsingSynchronizationContextEventually(SynchronizationContext synchronizationContext)
    {
        ArgumentNullException.ThrowIfNull(synchronizationContext);
        var copy = new CopyOnContext<T>(Usable, synchronizationContext);
        copy.Start();
        return For(copy);
    }

    public IObservableCollectionQuery<T> ObserveWhere(Expression<Func<T, bool>> predicate) =>
        ForUsed(Those(predicate));

    /// <summary>
    /// Starts a query, or uses one which was made before and stands for it as well, for as long as whoever asks doesn't let go of it
    /// </summary>
    /// <param name="over">The query it is over</param>
    /// <param name="likeness">What makes another equal to it, or null if none may stand for it</param>
    /// <param name="make">Makes the query</param>
    internal static Query<TResult> One<TResult>(Query<T> over, Likeness? likeness, Func<Derived<T, TResult>> make)
    {
        if (likeness is null)
            return Used(make());
        return over.Observer.Twins.One(likeness, () => Used(make()));
    }

    static ScalarHandle<int> HowMany(Query<T> over) =>
        Scalar(over, new(over, typeof(Whole<T, int, bool>), nameof(HowMany), null, []), () => new Whole<T, int, bool>(over, false, static (query, _) => query.Count));

    static ScalarHandle<bool> IsEmpty(Query<T> over, bool isToBe) =>
        Scalar(over, new(over, typeof(Whole<T, bool, bool>), isToBe, null, []), () => new Whole<T, bool, bool>(over, isToBe, static (query, isToBe) => query.Count == 0 == isToBe));

    /// <summary>
    /// The elements of one query and then those of another, used until whoever asks lets go of them
    /// </summary>
    static Query<T> Together(Query<T> first, Query<T> second, Likeness? likeness)
    {
        return likeness is null ? Make() : first.Observer.Twins.One(likeness, Make);

        Query<T> Make()
        {
            var concat = new Concat<T>(first, second);
            concat.Start();
            concat.TryUse();
            return concat;
        }
    }

    /// <summary>
    /// The sum or the average, which equal ones have in common where no lambda is given, and the elements are whole numbers, whose total doesn't depend on what was there before
    /// </summary>
    static ScalarHandle<TResult> Total<TResult>(Query<T> over, Expression<Func<T, TResult>> selector, bool isAverage)
    {
        var isOfElements = selector.Body == selector.Parameters[0];
        var reading = over.Observer.Plans.Read<T, TResult>(selector.Parameters[0], selector.Body);
        var likeness = isOfElements && OfNet.IsAdded(typeof(T)) ? new Likeness(over, typeof(Sum<T, TResult>), isAverage, null, []) : null;
        return Scalar(over, likeness, () => new Sum<T, TResult>(over, reading, isOfElements, isAverage));
    }

    /// <summary>
    /// The elements with one more before or after them. That it is this one can't be told from another only if they are alike, which two expressions that are written the same aren't.
    /// </summary>
    Handle<T> With(T element, bool isBefore)
    {
        var over = Usable;
        var likeness = element is Expression ? null : new Likeness(over, typeof(Concat<T>), isBefore, null, [element]);
        var one = new Source<T>(over.Observer, [element], null);
        one.TryUse();
        try
        {
            return ForUsed(isBefore ? Together(one, over, likeness) : Together(over, one, likeness));
        }
        finally
        {
            one.LetGo();
        }
    }

    internal static Query<TResult> CastOf<TResult>(Query<T> over) =>
        One(over, new(over, typeof(Projection<T, TResult>), null, null, []), () => new Projection<T, TResult>(over, Conversion<T, TResult>.Cast));

    /// <summary>
    /// Hands out a query which was used until now by whoever made it
    /// </summary>
    internal static Handle<T> ForUsed(Query<T> query)
    {
        try
        {
            return For(query);
        }
        finally
        {
            query.LetGo();
        }
    }

    static ScalarHandle<TResult> Scalar<TResult>(Query<T> used, Func<Query<T>, ScalarHandle<TResult>> make)
    {
        try
        {
            return make(used);
        }
        finally
        {
            used.LetGo();
        }
    }

    static Query<TResult> Used<TResult>(Derived<T, TResult> query)
    {
        query.Start();
        query.TryUse();
        return query;
    }

    static ScalarHandle<TResult> Scalar<TResult>(Query<T> over, Likeness? likeness, Func<Scalar<T, TResult>> make)
    {
        var one = One(over, likeness, make);
        try
        {
            return ScalarHandle<TResult>.For(one);
        }
        finally
        {
            one.LetGo();
        }
    }

    static ScalarHandle<TResult> Scalar<TResult>(Scalar<T, TResult> query)
    {
        query.Start();
        return ScalarHandle<TResult>.For(query);
    }

    internal override void Tell(in Change<T> change, bool isCountChanged)
    {
        if (isCountChanged)
            Raise(countChanged);
        Raise(indexerChanged);
        if (!IsDisposed && collectionChanged is { } handlers)
            Query.Observer.Call(handlers, this, change.ToEventArgs(), static (handler, sender, e) => handler(sender, e));
    }

    internal override void TellChanging() =>
        Raise(countChanging);

    internal override void TellFaultChanged() =>
        Raise(faultChanged);

    internal override void TellFaultChanging() =>
        Raise(faultChanging);

    internal override void WelcomeNewcomers()
    {
        base.WelcomeNewcomers();
        collectionChanged += newCollectionChanged;
        newCollectionChanged = null;
    }

    /// <summary>
    /// The elements which satisfy a condition, used until whoever asks lets go of them
    /// </summary>
    Query<T> Those(Expression<Func<T, bool>> predicate) =>
        Those(Usable, predicate);

    /// <inheritdoc cref="Those(Expression{Func{T, bool}})"/>
    internal static Query<T> Those(Query<T> over, Expression<Func<T, bool>> predicate)
    {
        ArgumentNullException.ThrowIfNull(predicate);
        predicate = over.Observer.Plans.Optimized(predicate);
        var condition = over.Observer.Plans.Read<T, bool>(predicate.Parameters[0], predicate.Body, out var captured);
        return One(over, Likeness.Of(over, typeof(Filter<T>), null, condition.Plan, predicate, captured), () => new Filter<T>(over, condition));
    }

    DictionaryHandle<TKey, TValue> ToDictionary<TKey, TValue>(Expression<Func<T, TKey>> keySelector, Expression<Func<T, TValue>> valueSelector, IEqualityComparer<TKey>? comparer)
        where TKey : notnull
    {
        ArgumentNullException.ThrowIfNull(keySelector);
        ArgumentNullException.ThrowIfNull(valueSelector);
        return Pairs.Of(Usable, keySelector, valueSelector, comparer);
    }

    bool IList.IsFixedSize =>
        false;

    bool IList.IsReadOnly =>
        true;

    bool ICollection<T>.IsReadOnly =>
        true;

    bool ICollection.IsSynchronized =>
        false;

    object ICollection.SyncRoot =>
        this;

    object? IList.this[int index]
    {
        get => this[index];
        set => throw new NotSupportedException();
    }

    T IList<T>.this[int index]
    {
        get => this[index];
        set => throw new NotSupportedException();
    }

    int IList.Add(object? value) =>
        throw new NotSupportedException();

    void ICollection<T>.Add(T item) =>
        throw new NotSupportedException();

    void IList.Clear() =>
        throw new NotSupportedException();

    void ICollection<T>.Clear() =>
        throw new NotSupportedException();

    bool IList.Contains(object? value) =>
        ((IList)Query.ToArray()).Contains(value);

    public bool Contains(T item) =>
        IndexOf(item) >= 0;

    void ICollection.CopyTo(Array array, int index) =>
        Query.ToArray().CopyTo(array, index);

    public void CopyTo(T[] array, int arrayIndex) =>
        Query.ToArray().CopyTo(array, arrayIndex);

    IEnumerator IEnumerable.GetEnumerator() =>
        GetEnumerator();

    int IList.IndexOf(object? value) =>
        ((IList)Query.ToArray()).IndexOf(value);

    public int IndexOf(T item) =>
        Array.IndexOf(Query.ToArray(), item);

    void IList.Insert(int index, object? value) =>
        throw new NotSupportedException();

    void IList<T>.Insert(int index, T item) =>
        throw new NotSupportedException();

    void IList.Remove(object? value) =>
        throw new NotSupportedException();

    bool ICollection<T>.Remove(T item) =>
        throw new NotSupportedException();

    void IList.RemoveAt(int index) =>
        throw new NotSupportedException();

    void IList<T>.RemoveAt(int index) =>
        throw new NotSupportedException();
}
