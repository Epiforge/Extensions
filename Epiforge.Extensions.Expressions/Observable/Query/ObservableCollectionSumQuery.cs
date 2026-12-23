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
            else if (TryTotal(select, add!, out var total, out var fault))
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
                if (fault is null && TryChange(ref total, e, add!, subtract!))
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
        return true;
    }

    /// <summary>
    /// Totals the elements an announcement carries, starting from the default as <see cref="Enumerable.Aggregate{TSource, TAccumulate}(IEnumerable{TSource}, TAccumulate, Func{TAccumulate, TSource, TAccumulate})"/> did, without the cast sequence and its enumerator
    /// </summary>
    internal static TResult Total(IList? items, Func<TResult, TResult, TResult> add)
    {
        var total = default(TResult)!;
        if (items is not null)
            for (int i = 0, ii = items.Count; i < ii; ++i)
                total = add(total, (TResult)items[i]!);
        return total;
    }

    /// <summary>
    /// Takes an announced change into a total, yielding <c>false</c>, with the total as it was, where that is or becomes other than finite, or the arithmetic throws, as it may on the way to a total which is within the range, so that the total is to be read whole
    /// </summary>
    internal static bool TryChange(ref TResult total, NotifyCollectionChangedEventArgs e, Func<TResult, TResult, TResult> add, Func<TResult, TResult, TResult> subtract)
    {
        if (!IsFinite(total))
            return false;
        try
        {
            var changed = add(subtract(total, Total(e.OldItems, add)), Total(e.NewItems, add));
            if (!IsFinite(changed))
                return false;
            total = changed;
            return true;
        }
        catch (Exception ex) when (OwedInterrupts.IsFault(ex))
        {
            return false;
        }
    }

    /// <summary>
    /// Totals everything a query holds, yielding <c>false</c>, with what was thrown, where it cannot be totaled
    /// </summary>
    internal static bool TryTotal(IObservableCollectionQuery<TResult> query, Func<TResult, TResult, TResult> add, out TResult total, [NotNullWhen(false)] out Exception? fault)
    {
        try
        {
            total = query.Aggregate(default(TResult)!, add);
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
