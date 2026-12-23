namespace Epiforge.Extensions.Expressions.Observable.Query;

sealed class ObservableCollectionAppendQuery<TElement>(CollectionObserver collectionObserver, ObservableCollectionQuery<TElement> sequence, TElement append) :
    ObservableCollectionReadThroughQuery<TElement>(collectionObserver),
    IObservableQueryDependent
{
    OperandPosition sequencePosition;
    ObservableQuerySubscription? sequenceSubscription;

    internal readonly TElement Appended = append;

    public override TElement this[int index]
    {
        get
        {
            try
            {
                return index == (IsBehindWhatItReads ? sequence.ShownCount : Volatile.Read(ref sequencePosition.Count)) ? Appended : sequence[index];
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
        var enumerator = new ReadThroughEnumerator<TElement>(sequence.GetEnumerator(), ((IEnumerable<TElement>)[Appended]).GetEnumerator());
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
            if (TakeWithAccess(sequence, number, ref sequencePosition, 0, e) is { } announcement)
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
        var offset = IsBehindWhatItReads ? sequence.ShownCount : Volatile.Read(ref sequencePosition.Count);
        var isWhole = start >= offset || sequence.TryReadRange(start, Math.Min(end, offset), elements);
        if (start <= offset && end > offset)
            elements.Add(Appended);
        NoteShown(sequence, ref sequencePosition);
        return isWhole && end <= offset + 1;
    }

    public override string ToString() =>
        $"{sequence} appended with {Appended}";
}
