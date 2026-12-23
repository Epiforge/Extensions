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

    Func<TResult, TResult, TResult>? add;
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
    /// The number of elements in the sum which are not null, kept only where they may be, since nulls are not averaged
    /// </summary>
    int values;
    Func<TResult, TResult, TResult>? subtract;

    internal readonly Expression<Func<TElement, TResult>> Selector = selector;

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
        add = GenericAddition<TResult, TResult, TResult>.Instance;
        _ = GenericDivision<TResult, TResult, TResult>.Instance;
        subtract = GenericSubtraction<TResult, TResult, TResult>.Instance;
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
            var count = ObservableCollectionSumQuery<TElement, TResult>.IsNullable ? values : ((ObservableCollectionQuery<TResult>)Unscoped(select)).HeldCount;
            if (count > 0)
                try
                {
                    average = GenericDivision<TResult, TResult, TResult>.Instance(sum, CountAsResult(count));
                }
                catch (OverflowException ex)
                {
                    fault = ex;
                }
            else if (!ObservableCollectionSumQuery<TElement, TResult>.IsNullable)
                fault = ExceptionHelper.SequenceContainsNoElements;
        }
        Evaluation = (fault is null ? null : OwnFault(fault), average);
    }

    /// <summary>
    /// Converts the count to the type of the average, directly for the types an average is commonly taken in, where the JIT removes the box the conversion appears to make, and through <see cref="Convert.ChangeType(object, Type)"/> otherwise, which keeps its overflow checking for the narrow types
    /// </summary>
    static TResult CountAsResult(int count)
    {
        if (typeof(TResult) == typeof(int))
            return (TResult)(object)count;
        if (typeof(TResult) == typeof(long))
            return (TResult)(object)(long)count;
        if (typeof(TResult) == typeof(double))
            return (TResult)(object)(double)count;
        if (typeof(TResult) == typeof(float))
            return (TResult)(object)(float)count;
        if (typeof(TResult) == typeof(decimal))
            return (TResult)(object)(decimal)count;
        if (typeof(TResult) == typeof(uint))
            return (TResult)(object)(uint)count;
        if (typeof(TResult) == typeof(ulong))
            return (TResult)(object)(ulong)count;
        if (typeof(TResult) == typeof(int?))
            return AsResult<int?>(count);
        if (typeof(TResult) == typeof(long?))
            return AsResult<long?>(count);
        if (typeof(TResult) == typeof(double?))
            return AsResult<double?>(count);
        if (typeof(TResult) == typeof(float?))
            return AsResult<float?>(count);
        if (typeof(TResult) == typeof(decimal?))
            return AsResult<decimal?>(count);
        if (typeof(TResult) == typeof(uint?))
            return AsResult<uint?>((uint)count);
        if (typeof(TResult) == typeof(ulong?))
            return AsResult<ulong?>((ulong)count);
        return (TResult)Convert.ChangeType(count, Nullable.GetUnderlyingType(typeof(TResult)) ?? typeof(TResult));
    }

    /// <summary>
    /// Yields a value as the type of the average, which is the same type, without a box
    /// </summary>
    static TResult AsResult<TValue>(TValue value) =>
        Unsafe.As<TValue, TResult>(ref value);

    void Recompute()
    {
        heardNumber = Unscoped(select!).ContentsNumber;
        isWithoutSum = !ObservableCollectionSumQuery<TElement, TResult>.TryTotal(select!, add!, out sum, out values, out var fault);
        Publish(fault);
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
                    if (!isWithoutSum && ObservableCollectionSumQuery<TElement, TResult>.TryChange(ref sum, ref values, e, add!, subtract!))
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
