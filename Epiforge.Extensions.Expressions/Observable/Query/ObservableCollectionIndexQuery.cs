namespace Epiforge.Extensions.Expressions.Observable.Query;

sealed class ObservableCollectionIndexQuery<TElement>(CollectionObserver collectionObserver, ObservableCollectionQuery<TElement> observableCollectionQuery, Index? index, bool outOfRangeIsDefault) :
    ObservableCollectionScalarQuery<TElement, TElement>(collectionObserver, observableCollectionQuery),
    IObservableQueryDependent
{
    ObservableQuerySubscription? observableCollectionQuerySubscription;

    internal readonly Index? Index = index;
    internal readonly bool OutOfRangeIsDefault = outOfRangeIsDefault;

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

    [SuppressMessage("Performance", "CA1826: Do not use Enumerable methods on indexable collections")]
    void Evaluate()
    {
        if (observableCollectionQuery.OperationFault is { } fault)
            Evaluation = (fault, default!);
        else
        {
            try
            {
                if (Index is { } index)
                {
                    if (observableCollectionQuery.HasIndexerPenalty && (!index.IsFromEnd || index.Value == 1))
                    {
                        var count = observableCollectionQuery.ShownCount;
                        if (index.IsFromEnd)
                            Evaluation = count == 0 ? (OutOfRangeIsDefault ? null : OwnFault(ExceptionHelper.SequenceContainsNoElements), default!) : (null, observableCollectionQuery[count - 1]);
                        else
                            Evaluation = index.Value >= count ? (OutOfRangeIsDefault ? null : OwnFault(ExceptionHelper.IndexArgumentWasOutOfRange), default!) : (null, observableCollectionQuery.ElementAt(index.Value));
                    }
                    else
                    {
                        var offset = index.GetOffset(observableCollectionQuery.ShownCount);
                        if (offset < 0 || offset >= observableCollectionQuery.ShownCount)
                            Evaluation = OutOfRangeIsDefault ? (null, default!) : (OwnFault(new IndexOutOfRangeException()), default!);
                        else
                            Evaluation = (null, observableCollectionQuery[offset]);
                    }
                }
                else
                    Evaluation = observableCollectionQuery.ShownCount switch
                    {
                        0 when OutOfRangeIsDefault => (null, default!),
                        0 => (OwnFault(ExceptionHelper.SequenceContainsNoElements), default!),
                        1 => (null, observableCollectionQuery[0]),
                        _ => (OwnFault(ExceptionHelper.SequenceContainsMoreThanOneElement), default!)
                    };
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
        if (e.PropertyName == nameof(IObservableCollectionQuery<>.OperationFault))
        {
            using var changeHold = HoldOwnChanges();
            Evaluate();
        }
    }

    protected override void OnInitialization()
    {
        using var changeHold = HoldChangesOf(observableCollectionQuery);
        observableCollectionQuerySubscription = observableCollectionQuery.SubscribeDependent(this, true);
        Evaluate();
        observableCollectionQuery.EndTakingUpWhole(observableCollectionQuerySubscription);
    }

    public override string ToString() =>
        $"{Index switch
        {
            { Value: 0, IsFromEnd: false } => "first",
            { IsFromEnd: true } => "last",
            null => "single",
            { Value: var indexOffset } => $"position {indexOffset}",
        }} in {observableCollectionQuery} or {(OutOfRangeIsDefault ? "default" : "fault")} if out of range";
}
