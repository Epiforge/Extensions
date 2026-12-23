namespace Epiforge.Extensions.Expressions.Observable.Query;

sealed class ObservableCollectionAggregateQuery<TElement, TAccumulate, TResult>(CollectionObserver collectionObserver, ObservableCollectionQuery<TElement> observableCollectionQuery, Func<TAccumulate> seedFactory, Func<TAccumulate, TElement, TAccumulate> func, Func<TAccumulate, TResult> resultSelector) :
    ObservableCollectionScalarQuery<TElement, TResult>(collectionObserver, observableCollectionQuery),
    IObservableQueryDependent
{
    ObservableQuerySubscription? observableCollectionQuerySubscription;

    internal readonly Func<TAccumulate, TElement, TAccumulate> Func = func;
    internal readonly Func<TAccumulate, TResult> ResultSelector = resultSelector;
    internal readonly Func<TAccumulate> SeedFactory = seedFactory;

    protected override bool Dispose(bool disposing)
    {
        if (disposing)
        {
            var removedFromCache = observableCollectionQuery.QueryDisposed(this);
            if (removedFromCache)
            {
                observableCollectionQuery.UnsubscribeDependent(observableCollectionQuerySubscription);
                RemovedFromCache();
            }
            return removedFromCache;
        }
        return true;
    }

    void Evaluate() =>
        Evaluate(observableCollectionQuery, observableCollectionQuery.OperationFault);

    void Evaluate(IEnumerable<TElement> elements, Exception? sourceFault)
    {
        if (sourceFault is { } fault)
            Evaluation = (fault, default!);
        else
        {
            try
            {
                Evaluation = (null, Enumerable.Aggregate(elements, SeedFactory(), Func, ResultSelector));
            }
            catch (Exception ex) when (OwedInterrupts.IsFault(ex))
            {
                Evaluation = (ex, default!);
            }
        }
    }

    void IObservableQueryDependent.OnDependencyCollectionChanged(ObservableQuerySubscription subscription, NotifyCollectionChangedEventArgs e)
    {
        using var changeHold = HoldOwnChanges();
        Evaluate();
    }

    void IObservableQueryDependent.OnDependencyPropertyChanged(ObservableQuerySubscription subscription, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ObservableCollectionQuery<>.OperationFault))
        {
            using var changeHold = HoldOwnChanges();
            Evaluate();
        }
    }

    protected override void OnInitialization()
    {
        using var building = BuildWithoutHolding();
        List<TElement> elements;
        Exception? fault;
        using (HoldChangesOf(observableCollectionQuery))
        {
            observableCollectionQuerySubscription = observableCollectionQuery.SubscribeDependent(this, true, true);
            elements = Read(out fault);
        }
        for (var round = 1; ; ++round)
        {
            Evaluate(elements, fault);
            using (HoldChangesOf(observableCollectionQuery))
            {
                if (!observableCollectionQuery.IsToBeReadAgain(observableCollectionQuerySubscription))
                    return;
                if (round == EvaluationsBeforeHolding)
                {
                    Evaluate();
                    observableCollectionQuery.EndTakingUpWhole(observableCollectionQuerySubscription);
                    return;
                }
                elements = Read(out fault);
            }
        }
    }

    /// <summary>
    /// Copies what the source holds, with the source held, for it to be evaluated without holding it, yielding what the evaluation is to fault with where the source is faulted or throws as it is read
    /// </summary>
    List<TElement> Read(out Exception? fault)
    {
        var elements = new List<TElement>();
        fault = observableCollectionQuery.OperationFault;
        if (fault is null)
        {
            try
            {
                foreach (var element in observableCollectionQuery)
                    elements.Add(element);
            }
            catch (Exception ex) when (OwedInterrupts.IsFault(ex))
            {
                fault = ex;
            }
        }
        return elements;
    }

    public override string ToString() =>
        $"aggregate of {observableCollectionQuery}";
}
