namespace Epiforge.Extensions.Expressions.Observable.Query;

sealed class ObservableCollectionAverageQuery<TElement, TResult>(CollectionObserver collectionObserver, ObservableCollectionQuery<TElement> observableCollectionQuery, Expression<Func<TElement, TResult>> selector) :
    ObservableCollectionScalarQuery<TElement, TResult>(collectionObserver, observableCollectionQuery),
    IObservableQueryDependent
{
#if IS_NET_9_0_OR_GREATER
    readonly Lock access = new();
#else
    readonly object access = new();
#endif

    /// <summary>
    /// The number of the last change of contents of the projection this query has taken, which is that of the contents it read whole where it last read them whole, so that a change it has read already is not taken again as it is announced
    /// </summary>
    long heardNumber;
    /// <summary>
    /// Whether the projection could not be totaled as it was last read whole, so that there is no sum for a change to be taken into
    /// </summary>
    bool isWithoutSum;
    [SuppressMessage("Usage", "CA2213: Disposable fields should be disposed")]
    IObservableCollectionQuery<TResult>? select;
    ObservableQuerySubscription? selectSubscription;
    TResult sum = default!;
    /// <summary>
    /// The number of elements in the sum which are not null, kept only where they may be, since nulls are not averaged, and where the average is of an integral type, so that it is always the average of what is in the sum
    /// </summary>
    int values;
#if IS_NET_7_0_OR_GREATER
    ulong wideSumLower;
    ulong wideSumUpper;
#else
    decimal wideSum;
#endif

    internal readonly Expression<Func<TElement, TResult>> Selector = selector;

    /// <summary>
    /// Gets or sets the sum where the average is of an integral type, in a type no number of its values can overflow, kept as its two halves where a field of the type would be aligned at the cost of every other average
    /// </summary>
#if IS_NET_7_0_OR_GREATER
    Int128 WideSum
    {
        get => new(wideSumUpper, wideSumLower);
        set
        {
            wideSumLower = (ulong)value;
            wideSumUpper = (ulong)(value >> 64);
        }
    }
#else
    decimal WideSum
    {
        get => wideSum;
        set => wideSum = value;
    }
#endif

    /// <summary>
    /// Gets whether the average is of an integral type a <see cref="long"/> holds the sum of any number of values of
    /// </summary>
    static bool IsSummedAsLong =>
        typeof(TResult) == typeof(short) || typeof(TResult) == typeof(ushort) || typeof(TResult) == typeof(int) || typeof(TResult) == typeof(short?) || typeof(TResult) == typeof(ushort?) || typeof(TResult) == typeof(int?);

    /// <summary>
    /// Gets whether the average is of an integral type, whose sum is kept in one wider
    /// </summary>
    static bool IsSummedWider =>
        IsSummedAsLong || typeof(TResult) == typeof(uint) || typeof(TResult) == typeof(long) || typeof(TResult) == typeof(ulong) || typeof(TResult) == typeof(uint?) || typeof(TResult) == typeof(long?) || typeof(TResult) == typeof(ulong?);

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

    protected override void OnInitialization()
    {
        _ = GenericAddition<TResult, TResult, TResult>.Instance;
        _ = GenericDivision<TResult, TResult, TResult>.Instance;
        _ = GenericSubtraction<TResult, TResult, TResult>.Instance;
        select = observableCollectionQuery.ObserveSelect(Selector);
        using var changeHold = HoldChangesOf(Unscoped(select));
        using (ObservedLock.Enter(access, this, LockKind.Access))
            Recompute();
        selectSubscription = Unscoped(select).SubscribeDependent(this);
    }

    void Publish(Exception? fault = null)
    {
        if (select!.OperationFault is { } selectFault)
        {
            Evaluation = (selectFault, default!);
            return;
        }
        var average = default(TResult)!;
        if (fault is null)
        {
            var count = IsSummedWider || ObservableCollectionSumQuery<TElement, TResult>.IsNullable ? values : ((ObservableCollectionQuery<TResult>)Unscoped(select)).HeldCount;
            if (count > 0)
                average = IsSummedWider ? DivideWideSum(count) : GenericDivision<TResult, TResult, TResult>.Instance(sum, CountAsResult(count));
            else if (!ObservableCollectionSumQuery<TElement, TResult>.IsNullable)
                fault = ExceptionHelper.SequenceContainsNoElements;
        }
        Evaluation = (fault is null ? null : OwnFault(fault), average);
    }

    /// <summary>
    /// Converts the count to the type of the average, directly for the types an average is commonly taken in, where the JIT removes the box the conversion appears to make, and through <see cref="Convert.ChangeType(object, Type)"/> otherwise
    /// </summary>
    static TResult CountAsResult(int count)
    {
        if (typeof(TResult) == typeof(double))
            return (TResult)(object)(double)count;
        if (typeof(TResult) == typeof(float))
            return (TResult)(object)(float)count;
        if (typeof(TResult) == typeof(decimal))
            return (TResult)(object)(decimal)count;
        if (typeof(TResult) == typeof(double?))
            return AsResult<double?>(count);
        if (typeof(TResult) == typeof(float?))
            return AsResult<float?>(count);
        if (typeof(TResult) == typeof(decimal?))
            return AsResult<decimal?>(count);
        return (TResult)Convert.ChangeType(count, Nullable.GetUnderlyingType(typeof(TResult)) ?? typeof(TResult));
    }

    /// <summary>
    /// Yields a value as the type of the average, which is the same type, without a box
    /// </summary>
    static TResult AsResult<TValue>(TValue value) =>
        Unsafe.As<TValue, TResult>(ref value);

    /// <summary>
    /// Divides the sum of an average of an integral type, rounding toward zero
    /// </summary>
    TResult DivideWideSum(int count)
    {
        if (IsSummedAsLong || WideSum >= long.MinValue && WideSum <= long.MaxValue)
        {
            var average = (long)WideSum / count;
            if (typeof(TResult) == typeof(short))
                return AsResult((short)average);
            if (typeof(TResult) == typeof(ushort))
                return AsResult((ushort)average);
            if (typeof(TResult) == typeof(int))
                return AsResult((int)average);
            if (typeof(TResult) == typeof(uint))
                return AsResult((uint)average);
            if (typeof(TResult) == typeof(long))
                return AsResult(average);
            if (typeof(TResult) == typeof(ulong))
                return AsResult((ulong)average);
            if (typeof(TResult) == typeof(short?))
                return AsResult<short?>((short)average);
            if (typeof(TResult) == typeof(ushort?))
                return AsResult<ushort?>((ushort)average);
            if (typeof(TResult) == typeof(int?))
                return AsResult<int?>((int)average);
            if (typeof(TResult) == typeof(uint?))
                return AsResult<uint?>((uint)average);
            if (typeof(TResult) == typeof(long?))
                return AsResult<long?>(average);
            return AsResult<ulong?>((ulong)average);
        }
#if IS_NET_7_0_OR_GREATER
        var wideAverage = WideSum / count;
#else
        var wideAverage = (WideSum - WideSum % count) / count;
#endif
        if (typeof(TResult) == typeof(uint))
            return AsResult((uint)wideAverage);
        if (typeof(TResult) == typeof(long))
            return AsResult((long)wideAverage);
        if (typeof(TResult) == typeof(ulong))
            return AsResult((ulong)wideAverage);
        if (typeof(TResult) == typeof(uint?))
            return AsResult<uint?>((uint)wideAverage);
        if (typeof(TResult) == typeof(long?))
            return AsResult<long?>((long)wideAverage);
        return AsResult<ulong?>((ulong)wideAverage);
    }

    /// <summary>
    /// Takes an element, where it is not null, into the sum of an average of an integral type, or out of it
    /// </summary>
    void JoinWideSum(TResult element, bool isLeaving)
    {
        if (ObservableCollectionSumQuery<TElement, TResult>.IsNullable && element is null)
            return;
        values += isLeaving ? -1 : 1;
        if (IsSummedAsLong)
        {
            long value;
            if (typeof(TResult) == typeof(short))
                value = Unsafe.As<TResult, short>(ref element);
            else if (typeof(TResult) == typeof(ushort))
                value = Unsafe.As<TResult, ushort>(ref element);
            else if (typeof(TResult) == typeof(int))
                value = Unsafe.As<TResult, int>(ref element);
            else if (typeof(TResult) == typeof(short?))
                value = Unsafe.As<TResult, short?>(ref element).GetValueOrDefault();
            else if (typeof(TResult) == typeof(ushort?))
                value = Unsafe.As<TResult, ushort?>(ref element).GetValueOrDefault();
            else
                value = Unsafe.As<TResult, int?>(ref element).GetValueOrDefault();
            WideSum = isLeaving ? (long)WideSum - value : (long)WideSum + value;
            return;
        }
#if IS_NET_7_0_OR_GREATER
        Int128 wideValue;
#else
        decimal wideValue;
#endif
        if (typeof(TResult) == typeof(uint))
            wideValue = Unsafe.As<TResult, uint>(ref element);
        else if (typeof(TResult) == typeof(long))
            wideValue = Unsafe.As<TResult, long>(ref element);
        else if (typeof(TResult) == typeof(ulong))
            wideValue = Unsafe.As<TResult, ulong>(ref element);
        else if (typeof(TResult) == typeof(uint?))
            wideValue = Unsafe.As<TResult, uint?>(ref element).GetValueOrDefault();
        else if (typeof(TResult) == typeof(long?))
            wideValue = Unsafe.As<TResult, long?>(ref element).GetValueOrDefault();
        else
            wideValue = Unsafe.As<TResult, ulong?>(ref element).GetValueOrDefault();
        WideSum = isLeaving ? WideSum - wideValue : WideSum + wideValue;
    }

    /// <summary>
    /// Takes the elements an announcement carries into the sum of an average of an integral type, or out of it
    /// </summary>
    void JoinWideSum(IList? items, bool isLeaving)
    {
        if (items is not null)
            for (int i = 0, ii = items.Count; i < ii; ++i)
                JoinWideSum((TResult)items[i]!, isLeaving);
    }

    void Recompute()
    {
        heardNumber = Unscoped(select!).ContentsNumber;
        Exception? fault;
        if (IsSummedWider)
            isWithoutSum = !TryTotalWide(out fault);
        else
            isWithoutSum = !ObservableCollectionSumQuery<TElement, TResult>.TryTotal(select!, GenericAddition<TResult, TResult, TResult>.Instance, out sum, out values, out fault);
        Publish(fault);
    }

    /// <summary>
    /// Takes an announced change into the sum, yielding <c>false</c> where the sum is to be read whole
    /// </summary>
    bool TryChange(NotifyCollectionChangedEventArgs e)
    {
        if (isWithoutSum)
            return false;
        if (IsSummedWider)
        {
            JoinWideSum(e.OldItems, true);
            JoinWideSum(e.NewItems, false);
            return true;
        }
        return ObservableCollectionSumQuery<TElement, TResult>.TryChange(ref sum, ref values, e, GenericAddition<TResult, TResult, TResult>.Instance, GenericSubtraction<TResult, TResult, TResult>.Instance);
    }

    /// <summary>
    /// Totals everything the projection holds into the sum of an average of an integral type, yielding <c>false</c>, with what was thrown, where it could not be read
    /// </summary>
    bool TryTotalWide([NotNullWhen(false)] out Exception? fault)
    {
        values = 0;
        WideSum = 0;
        try
        {
            foreach (var element in (IEnumerable<TResult>)select!)
                JoinWideSum(element, false);
            fault = null;
            return true;
        }
        catch (Exception ex) when (OwedInterrupts.IsFault(ex))
        {
            fault = ex;
            return false;
        }
    }

    void IObservableQueryDependent.OnDependencyCollectionChanged(ObservableQuerySubscription subscription, NotifyCollectionChangedEventArgs e)
    {
        using var notificationDeferral = DeferNotificationsUntilMutationCompletes();
        if (!PlaceSourceChange(Unscoped(select!), DeliveringNumber, ref heardNumber, ref e))
            return;
        using (ObservedLock.Enter(access, this, LockKind.Access))
        {
            switch (e.Action)
            {
                case NotifyCollectionChangedAction.Add:
                case NotifyCollectionChangedAction.Remove:
                case NotifyCollectionChangedAction.Replace:
                    if (TryChange(e))
                        Publish();
                    else
                        Recompute();
                    break;
                case NotifyCollectionChangedAction.Move:
                    if (isWithoutSum || !ObservableCollectionSumQuery<TElement, TResult>.IsFinite(sum))
                        Recompute();
                    break;
                case NotifyCollectionChangedAction.Reset:
                    Recompute();
                    break;
            }
        }
    }

    void IObservableQueryDependent.OnDependencyPropertyChanged(ObservableQuerySubscription subscription, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(IObservableCollectionQuery<>.OperationFault))
        {
            using var notificationDeferral = DeferNotificationsUntilMutationCompletes();
            using (ObservedLock.Enter(access, this, LockKind.Access))
                Recompute();
        }
    }

    public override string ToString() =>
        $"average of {observableCollectionQuery}";
}
