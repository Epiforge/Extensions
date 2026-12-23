namespace Epiforge.Extensions.Expressions.Observable.Query;

sealed class ObservableCollectionSumQuery<TElement, TResult>(CollectionObserver collectionObserver, ObservableCollectionQuery<TElement> observableCollectionQuery, Expression<Func<TElement, TResult>> selector) :
    ObservableCollectionScalarQuery<TElement, TResult>(collectionObserver, observableCollectionQuery),
    IObservableQueryDependent
{
#if IS_NET_9_0_OR_GREATER
    readonly Lock access = new();
#else
    readonly object access = new();
#endif

    Func<TResult, TResult, TResult>? add;
    /// <summary>
    /// The number of the last change of contents of the projection this query has taken, which is that of the contents it read whole where it last read them whole, so that a change it has read already is not taken again as it is announced
    /// </summary>
    long heardNumber;
    [SuppressMessage("Usage", "CA2213: Disposable fields should be disposed")]
    IObservableCollectionQuery<TResult>? select;
    ObservableQuerySubscription? selectSubscription;
    Func<TResult, TResult, TResult>? subtract;

    internal readonly Expression<Func<TElement, TResult>> Selector = selector;

    /// <summary>
    /// Gets whether the elements are of a nullable value type, in which case those which are null are passed over, a total of nothing being zero as it is shown and null as it is added up
    /// </summary>
    internal static bool IsNullable
    {
        get
        {
            if (typeof(TResult).IsValueType)
                if (default(TResult) is null)
                    return true;
            return false;
        }
    }

    protected override bool Dispose(bool disposing)
    {
        if (disposing)
        {
            var removedFromCache = observableCollectionQuery.QueryDisposed(this);
            if (removedFromCache)
            {
                if (select is not null)
                {
                    Unscoped(select).UnsubscribeDependent(selectSubscription);
                    select.Dispose();
                }
                RemovedFromCache();
            }
            return removedFromCache;
        }
        return true;
    }

    void Evaluate()
    {
        using var notificationDeferral = DeferNotificationsUntilMutationCompletes();
        heardNumber = Unscoped(select!).ContentsNumber;
        using (ObservedLock.Enter(access, this, LockKind.Access))
        {
            if (select!.OperationFault is { } selectFault)
                Evaluation = (selectFault, default!);
            else if (TryTotal(select, add!, out var total, out _, out var fault))
                Evaluation = (null, total);
            else
                Evaluation = (OwnFault(fault), default!);
        }
    }

    protected override void OnInitialization()
    {
        add = GenericAddition<TResult, TResult, TResult>.Instance;
        subtract = GenericSubtraction<TResult, TResult, TResult>.Instance;
        select = observableCollectionQuery.ObserveSelect(Selector);
        using var changeHold = HoldChangesOf(Unscoped(select));
        selectSubscription = Unscoped(select).SubscribeDependent(this, true);
        Evaluate();
        Unscoped(select).EndTakingUpWhole(selectSubscription);
    }

    void IObservableQueryDependent.OnDependencyCollectionChanged(ObservableQuerySubscription subscription, NotifyCollectionChangedEventArgs e)
    {
        using var changeHold = HoldOwnChanges();
        if (!PlaceSourceChange(Unscoped(select!), DeliveringNumber, ref heardNumber, ref e))
            return;
        switch (e.Action)
        {
            case NotifyCollectionChangedAction.Add:
            case NotifyCollectionChangedAction.Remove:
            case NotifyCollectionChangedAction.Replace:
                var (fault, total) = Evaluation;
                var values = 0;
                if (fault is null && TryChange(ref total, ref values, e, add!, subtract!))
                    Evaluation = (null, total);
                else
                    Evaluate();
                break;
            case NotifyCollectionChangedAction.Move:
                if (Evaluation.Fault is not null || !IsFinite(Evaluation.Result))
                    Evaluate();
                break;
            case NotifyCollectionChangedAction.Reset:
                Evaluate();
                break;
        }
    }

    void IObservableQueryDependent.OnDependencyPropertyChanged(ObservableQuerySubscription subscription, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(IObservableCollectionQuery<>.OperationFault))
        {
            using var changeHold = HoldOwnChanges();
            Evaluate();
        }
    }

    /// <summary>
    /// Determines whether a total is neither an infinity nor a value which is no number, from which nothing taken away brings it back; a type which can hold neither has no other, and the test costs it nothing
    /// </summary>
    internal static bool IsFinite(TResult total)
    {
        if (typeof(TResult) == typeof(double))
            return double.IsFinite((double)(object)total!);
        if (typeof(TResult) == typeof(float))
            return float.IsFinite((float)(object)total!);
        if (typeof(TResult) == typeof(Half))
            return Half.IsFinite((Half)(object)total!);
        if (typeof(TResult) == typeof(System.Numerics.Complex))
            return System.Numerics.Complex.IsFinite((System.Numerics.Complex)(object)total!);
        if (typeof(TResult) == typeof(double?))
            return double.IsFinite(Unsafe.As<TResult, double?>(ref total).GetValueOrDefault());
        if (typeof(TResult) == typeof(float?))
            return float.IsFinite(Unsafe.As<TResult, float?>(ref total).GetValueOrDefault());
        if (typeof(TResult) == typeof(Half?))
            return Half.IsFinite(Unsafe.As<TResult, Half?>(ref total).GetValueOrDefault());
        if (typeof(TResult) == typeof(System.Numerics.Complex?))
            return System.Numerics.Complex.IsFinite(Unsafe.As<TResult, System.Numerics.Complex?>(ref total).GetValueOrDefault());
        return true;
    }

    /// <summary>
    /// Takes an element into a total, counting it where it could have been null and is not
    /// </summary>
    static TResult Join(TResult total, TResult element, Func<TResult, TResult, TResult> add, ref int values)
    {
        if (IsNullable && element is not null)
            ++values;
        return Join(total, element, add);
    }

    /// <summary>
    /// Adds an element, or a total of some, to a total
    /// </summary>
    static TResult Join(TResult total, TResult element, Func<TResult, TResult, TResult> add)
    {
        if (IsNullable)
        {
            if (element is null)
                return total;
            if (total is null)
                return element;
        }
        return add(total, element);
    }

    /// <summary>
    /// Totals the elements an announcement carries, starting from the default as <see cref="Enumerable.Aggregate{TSource, TAccumulate}(IEnumerable{TSource}, TAccumulate, Func{TAccumulate, TSource, TAccumulate})"/> did, without the cast sequence and its enumerator, and counts those which are not null where they may be
    /// </summary>
    static TResult Total(IList? items, Func<TResult, TResult, TResult> add, out int values)
    {
        values = 0;
        var total = default(TResult)!;
        if (items is not null)
            for (int i = 0, ii = items.Count; i < ii; ++i)
                total = Join(total, (TResult)items[i]!, add, ref values);
        return total;
    }

    /// <summary>
    /// Takes an announced change into a total, and into the number of values in it where it may hold nulls, yielding <c>false</c>, with both as they were, where the total is or becomes other than finite, or the arithmetic throws, as it may on the way to a total which is within the range, so that the total is to be read whole
    /// </summary>
    internal static bool TryChange(ref TResult total, ref int values, NotifyCollectionChangedEventArgs e, Func<TResult, TResult, TResult> add, Func<TResult, TResult, TResult> subtract)
    {
        if (!IsFinite(total))
            return false;
        try
        {
            var left = Total(e.OldItems, add, out var valuesLeft);
            var changed = Join(IsNullable && left is null ? total : subtract(total, left), Total(e.NewItems, add, out var valuesArrived), add);
            if (!IsFinite(changed))
                return false;
            total = changed;
            values += valuesArrived - valuesLeft;
            return true;
        }
        catch (Exception ex) when (OwedInterrupts.IsFault(ex))
        {
            return false;
        }
    }

    /// <summary>
    /// Totals everything a query holds, with the number of values among it where it may hold nulls, yielding <c>false</c>, with what was thrown, where it cannot be totaled
    /// </summary>
    internal static bool TryTotal(IObservableCollectionQuery<TResult> query, Func<TResult, TResult, TResult> add, out TResult total, out int values, [NotNullWhen(false)] out Exception? fault)
    {
        values = 0;
        try
        {
            var joined = default(TResult)!;
            foreach (var element in (IEnumerable<TResult>)query)
                joined = Join(joined, element, add, ref values);
            total = IsNullable && joined is null ? (TResult)Nullable.GetUnderlyingType(typeof(TResult))!.FastDefault()! : joined;
            fault = null;
            return true;
        }
        catch (Exception ex) when (OwedInterrupts.IsFault(ex))
        {
            total = default!;
            fault = ex;
            return false;
        }
    }

    public override string ToString() =>
        select is null ? $"sum of {observableCollectionQuery}" : $"sum of {select}";
}
