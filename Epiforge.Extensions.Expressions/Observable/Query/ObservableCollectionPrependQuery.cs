namespace Epiforge.Extensions.Expressions.Observable.Query;

sealed class ObservableCollectionPrependQuery<TElement>(CollectionObserver collectionObserver, ObservableCollectionQuery<TElement> sequence, TElement prepend) :
    ObservableCollectionQuery<TElement>(collectionObserver),
    IObservableQueryDependent
{
    int sequenceCount;
    ObservableQuerySubscription? sequenceSubscription;

    internal readonly TElement Prepended = prepend;

    public override TElement this[int index] =>
        index == 0 ? Prepended : sequence[index - 1];

    private protected override int CurrentCount =>
        sequenceCount + 1;

    internal override bool ChangesThroughOthers =>
        true;

    internal override bool HasIndexerPenalty =>
        sequence.HasIndexerPenalty;

    internal override void CollectChangeLocks(List<ObservableQuery> queries)
    {
        sequence.CollectChangeLocks(queries);
        queries.Add(this);
    }

    protected override bool Dispose(bool disposing)
    {
        if (disposing)
        {
            var removedFromCache = sequence.QueryDisposed(this);
            if (removedFromCache)
            {
                sequence.UnsubscribeDependent(sequenceSubscription!);
                RemovedFromCache();
            }
            return removedFromCache;
        }
        return true;
    }

    public override IEnumerator<TElement> GetEnumerator() =>
        sequence.Prepend(Prepended).GetEnumerator();

    protected override void OnInitialization()
    {
        using var changeHold = HoldChangesOf(sequence);
        sequenceCount = sequence.Count;
        sequenceSubscription = sequence.SubscribeDependent(this);
    }

    void SetOperationFault()
    {
        var faultList = new FaultList();
        faultList.Check(sequence);
        OperationFault = faultList.Fault;
    }

    void IObservableQueryDependent.OnDependencyCollectionChanged(ObservableQuerySubscription subscription, NotifyCollectionChangedEventArgs e)
    {
        using var changeHold = HoldOwnChanges();
        if (e.Action == NotifyCollectionChangedAction.Reset)
            sequenceCount = sequence.Count;
        else
            sequenceCount += (e.NewItems?.Count ?? 0) - (e.OldItems?.Count ?? 0);
        OnCollectionChanged(e.Action switch
        {
            NotifyCollectionChangedAction.Add => new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Add, e.NewItems, e.NewStartingIndex + 1),
            NotifyCollectionChangedAction.Move => new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Move, e.NewItems, e.NewStartingIndex + 1, e.OldStartingIndex + 1),
            NotifyCollectionChangedAction.Remove => new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Remove, e.OldItems, e.OldStartingIndex + 1),
            NotifyCollectionChangedAction.Replace => new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Replace, e.NewItems!, e.OldItems!, e.NewStartingIndex + 1),
            NotifyCollectionChangedAction.Reset => new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Reset),
            _ => throw new NotSupportedException($"collection changed action {e.Action} is not supported"),
        });
    }

    void IObservableQueryDependent.OnDependencyPropertyChanged(ObservableQuerySubscription subscription, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(IObservableCollectionQuery<>.OperationFault))
        {
            using var changeHold = HoldOwnChanges();
            SetOperationFault();
        }
    }

    public override string ToString() =>
        $"{sequence} prepended with {Prepended}";
}
