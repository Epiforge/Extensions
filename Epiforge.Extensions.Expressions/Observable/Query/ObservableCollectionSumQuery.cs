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
            Evaluation = select!.OperationFault is { } selectFault ? (selectFault, default)! : (null, select.Aggregate(default(TResult)!, add!));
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
                if (Evaluation.Fault is not null)
                    Evaluate();
                else
                {
                    var value = Evaluation.Result;
                    value = subtract!(value, Total(e.OldItems, add!));
                    value = add!(value, Total(e.NewItems, add!));
                    Evaluation = (null, value);
                }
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

    public override string ToString() =>
        select is null ? $"sum of {observableCollectionQuery}" : $"sum of {select}";
}
