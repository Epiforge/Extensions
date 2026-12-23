namespace Epiforge.Extensions.Expressions.Observable.Query;

sealed class ObservableCollectionPrependQuery<TElement>(CollectionObserver collectionObserver, ObservableCollectionQuery<TElement> sequence, TElement prepend) :
    ObservableCollectionReadThroughQuery<TElement>(collectionObserver),
    IObservableQueryDependent
{
    OperandPosition sequencePosition;
    ObservableQuerySubscription? sequenceSubscription;

    internal readonly TElement Prepended = prepend;

    public override TElement this[int index]
    {
        get
        {
            try
            {
                return index == 0 ? Prepended : sequence[index - 1];
            }
            finally
            {
                NoteShown(sequence, ref sequencePosition);
            }
        }
    }

    private protected override int CurrentCount =>
        Volatile.Read(ref sequencePosition.Count) + 1;

    private protected override bool AreOperandsAtRest =>
        sequence.IsAtRest;

    private protected override bool HasShownMore =>
        sequencePosition.HasShownMore;

    internal override bool IsBehindWhatItReads =>
        IsBehind(sequence, ref sequencePosition);

    internal override int ShownCount =>
        IsBehindWhatItReads ? sequence.ShownCount + 1 : CurrentCount;

    private protected override long OperandChanges =>
        sequence.ChangesRead;

    protected override bool Dispose(bool disposing)
    {
        if (disposing)
        {
            var removedFromCache = sequence.QueryDisposed(this);
            if (removedFromCache)
            {
                sequence.UnsubscribeDependent(sequenceSubscription);
                RemovedFromCache();
            }
            return removedFromCache;
        }
        return true;
    }

    public override IEnumerator<TElement> GetEnumerator()
    {
        var enumerator = new ReadThroughEnumerator<TElement>(((IEnumerable<TElement>)[Prepended]).GetEnumerator(), sequence.GetEnumerator());
        NoteShown(sequence, ref sequencePosition);
        return enumerator;
    }

    protected override void OnInitialization()
    {
        using var changeHold = HoldChangesOf(sequence);
        Begin(sequence, ref sequencePosition);
        sequenceSubscription = sequence.SubscribeDependent(this);
        SetOperationFault();
    }

    void SetOperationFault()
    {
        var faultList = new FaultList();
        faultList.Check(sequence);
        OperationFault = faultList.Fault;
    }

    void IObservableQueryDependent.OnDependencyCollectionChanged(ObservableQuerySubscription subscription, NotifyCollectionChangedEventArgs e)
    {
        var number = DeliveringNumber;
        using var notificationDeferral = DeferNotificationsUntilMutationCompletes();
        using (ObservedLock.Enter(access, this, LockKind.Access))
            if (TakeWithAccess(sequence, number, ref sequencePosition, 1, e) is { } announcement)
                OnCollectionChanged(announcement);
    }

    void IObservableQueryDependent.OnDependencyPropertyChanged(ObservableQuerySubscription subscription, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(IObservableCollectionQuery<>.OperationFault))
        {
            using var changeHold = HoldOwnChanges();
            SetOperationFault();
        }
    }

    internal override bool TryReadRange(int start, int end, List<TElement> elements)
    {
        if (start == 0 && end > 0)
            elements.Add(Prepended);
        var isWhole = end <= 1 || sequence.TryReadRange(Math.Max(0, start - 1), end - 1, elements);
        NoteShown(sequence, ref sequencePosition);
        return isWhole;
    }

    public override string ToString() =>
        $"{sequence} prepended with {Prepended}";
}
