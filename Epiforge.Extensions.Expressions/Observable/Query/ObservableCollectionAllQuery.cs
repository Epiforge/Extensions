namespace Epiforge.Extensions.Expressions.Observable.Query;

sealed class ObservableCollectionAllQuery<TElement>(CollectionObserver collectionObserver, ObservableCollectionQuery<TElement> observableCollectionQuery, Expression<Func<TElement, bool>> predicate) :
    ObservableCollectionScalarQuery<TElement, bool>(collectionObserver, observableCollectionQuery),
    IObservableQueryDependent
{
    static readonly ConditionalWeakTable<Expression<Func<TElement, bool>>, Expression<Func<TElement, bool>>> negatedPredicates = [];

    [SuppressMessage("Usage", "CA2213: Disposable fields should be disposed")]
    IObservableCollectionQuery<TElement>? unmatched;
    ObservableQuerySubscription? unmatchedSubscription;

    internal readonly Expression<Func<TElement, bool>> Predicate = predicate;

    protected override bool Dispose(bool disposing)
    {
        if (disposing)
        {
            var removedFromCache = observableCollectionQuery.QueryDisposed(this);
            if (removedFromCache)
            {
                if (unmatched is not null)
                {
                    Unscoped(unmatched).UnsubscribeDependent(unmatchedSubscription);
                    unmatched.Dispose();
                }
                RemovedFromCache();
            }
            return removedFromCache;
        }
        return true;
    }

    void Evaluate() =>
        Evaluation = unmatched!.OperationFault is { } unmatchedFault ? (unmatchedFault, default) : (null, ((ObservableCollectionQuery<TElement>)Unscoped(unmatched)).HeldCount == 0);

    protected override void OnInitialization()
    {
        unmatched = observableCollectionQuery.ObserveWhere(negatedPredicates.GetValue(Predicate, static source => Expression.Lambda<Func<TElement, bool>>(Expression.Not(source.Body), source.Parameters)));
        using var changeHold = HoldChangesOf(Unscoped(unmatched));
        unmatchedSubscription = Unscoped(unmatched).SubscribeDependent(this);
        Evaluate();
    }

    public override string ToString() =>
        $"all {observableCollectionQuery} matching {Predicate}";

    void IObservableQueryDependent.OnDependencyCollectionChanged(ObservableQuerySubscription subscription, NotifyCollectionChangedEventArgs e)
    {
        using var changeHold = HoldOwnChanges();
        Evaluate();
    }

    void IObservableQueryDependent.OnDependencyPropertyChanged(ObservableQuerySubscription subscription, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(IObservableCollectionQuery<>.OperationFault))
        {
            using var changeHold = HoldOwnChanges();
            Evaluate();
        }
    }
}
