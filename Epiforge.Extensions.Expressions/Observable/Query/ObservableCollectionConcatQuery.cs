namespace Epiforge.Extensions.Expressions.Observable.Query;

/// <summary>
/// The elements of two sequences, those of the first followed by those of the second, of which it keeps none, so that what it occupies doesn't grow with them
/// </summary>
sealed class ObservableCollectionConcatQuery<TElement>(CollectionObserver collectionObserver, ObservableCollectionQuery<TElement> first, IObservableCollectionQuery<TElement> second) :
    ObservableCollectionReadThroughQuery<TElement>(collectionObserver),
    IObservableQueryDependent
{
    int count;
    OperandPosition firstPosition;
    ObservableQuerySubscription? firstSubscription;
    ObservableCollectionQueryReadOnlyList<TElement>? observedSecond;
    bool released;
    OperandPosition secondPosition;
    ObservableQuerySubscription? secondSubscription;

    [SuppressMessage("Usage", "CA2213: Disposable fields should be disposed")]
    internal readonly IObservableCollectionQuery<TElement> Second = second;

    public override TElement this[int index]
    {
        get
        {
            var offset = IsBehindWhatItReads ? first.ShownCount : Volatile.Read(ref firstPosition.Count);
            try
            {
                return index < offset ? first[index] : SecondQuery[index - offset];
            }
            finally
            {
                NoteShown(first, ref firstPosition);
                NoteShown(SecondQuery, ref secondPosition);
            }
        }
    }

    private protected override int CurrentCount =>
        Volatile.Read(ref count);

    private protected override bool AreOperandsAtRest =>
        first.IsAtRest && SecondQuery.IsAtRest;

    private protected override bool HasShownMore =>
        firstPosition.HasShownMore || secondPosition.HasShownMore;

    internal override bool IsBehindWhatItReads =>
        IsBehind(first, ref firstPosition) || IsBehind(SecondQuery, ref secondPosition);

    private protected override long OperandChanges =>
        first.ChangesRead + SecondQuery.ChangesRead;

    /// <summary>
    /// Gets what this query reads of its second operand, which is its observation of that operand where the operand is not a query of this library
    /// </summary>
    ObservableCollectionQuery<TElement> SecondQuery =>
        Second as ObservableCollectionQuery<TElement> ?? observedSecond!;

    internal override int ShownCount =>
        IsBehindWhatItReads ? first.ShownCount + SecondQuery.ShownCount : CurrentCount;

    protected override bool Dispose(bool disposing)
    {
        if (disposing)
        {
            var removedFromCache = first.QueryDisposed(this);
            if (removedFromCache)
                TearDown();
            return removedFromCache;
        }
        return true;
    }

    public override IEnumerator<TElement> GetEnumerator()
    {
        var firstEnumerator = first.GetEnumerator();
        IEnumerator<TElement> secondEnumerator;
        try
        {
            secondEnumerator = SecondQuery.GetEnumerator();
        }
        catch
        {
            firstEnumerator.Dispose();
            throw;
        }
        var enumerator = new ReadThroughEnumerator<TElement>(firstEnumerator, secondEnumerator);
        NoteShown(first, ref firstPosition);
        NoteShown(SecondQuery, ref secondPosition);
        return enumerator;
    }

    private protected override void NoteAllShown()
    {
        NoteShown(first, ref firstPosition);
        NoteShown(SecondQuery, ref secondPosition);
    }

    void IObservableQueryDependent.OnDependencyCollectionChanged(ObservableQuerySubscription subscription, NotifyCollectionChangedEventArgs e)
    {
        var number = DeliveringNumber;
        using var notificationDeferral = DeferNotificationsUntilMutationCompletes();
        using (ObservedLock.Enter(access, this, LockKind.Access))
        {
            if (released)
                return;
            var announcement = subscription == firstSubscription ? TakeWithAccess(first, number, ref firstPosition, 0, e) : TakeWithAccess(SecondQuery, number, ref secondPosition, firstPosition.Count, e);
            if (announcement is null)
                return;
            Volatile.Write(ref count, firstPosition.Count + secondPosition.Count);
            ObservableQuerySeams.Numbering?.Invoke(this);
            OnCollectionChanged(announcement);
        }
    }

    void IObservableQueryDependent.OnDependencyPropertyChanged(ObservableQuerySubscription subscription, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(OperationFault))
        {
            using var changeHold = HoldOwnChanges();
            SetOperationFault();
        }
    }

    protected override void OnInitialization()
    {
        if (Second is not ObservableCollectionQuery<TElement>)
            observedSecond = collectionObserver.GetObservableCollectionQuery(Second);
        using var building = BuildWithoutHolding();
        TakeUp(first, ref firstSubscription, ref firstPosition);
        TakeUp(SecondQuery, ref secondSubscription, ref secondPosition);
        count = firstPosition.Count + secondPosition.Count;
        if (observedSecond is not null)
            Second.PropertyChanged += SecondPropertyChanged;
        using (HoldChangesOf(first))
            first.EndTakingUpWhole(firstSubscription);
        using (HoldChangesOf(SecondQuery))
            SecondQuery.EndTakingUpWhole(secondSubscription);
        using (HoldOwnChanges())
            SetOperationFault();
    }

    void SecondPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(IObservableCollectionQuery<>.OperationFault))
        {
            using var changeHold = HoldOwnChanges();
            SetOperationFault();
        }
    }

    void SetOperationFault()
    {
        var faultList = new FaultList();
        faultList.Check(first);
        faultList.Check(Second);
        OperationFault = faultList.Fault;
    }

    /// <summary>
    /// Takes up one operand with it alone held, what it announces from then on being kept, so that the thread building this query never waits for one operand while it holds the other
    /// </summary>
    void TakeUp(ObservableCollectionQuery<TElement> operand, [NotNull] ref ObservableQuerySubscription? subscription, ref OperandPosition position)
    {
        using var changeHold = HoldChangesOf(operand);
        subscription = operand.SubscribeDependent(this, true, true);
        Begin(operand, ref position);
    }

    internal override bool TryReadRange(int start, int end, List<TElement> elements)
    {
        var offset = IsBehindWhatItReads ? first.ShownCount : Volatile.Read(ref firstPosition.Count);
        var isWhole = (start >= offset || first.TryReadRange(start, Math.Min(end, offset), elements)) & (end <= offset || SecondQuery.TryReadRange(Math.Max(0, start - offset), end - offset, elements));
        NoteShown(first, ref firstPosition);
        NoteShown(SecondQuery, ref secondPosition);
        return isWhole;
    }

    /// <summary>
    /// Takes the query's handler off a second operand which is not a query of this library, going past what that throws, and owing it where an interrupt of the thread kept the operand from doing it
    /// </summary>
    void StopHearingSecond(ref ExceptionDispatchInfo? thrown)
    {
        var noted = HousekeepingFaults.Noted;
        try
        {
            Second.PropertyChanged -= SecondPropertyChanged;
        }
        catch (ThreadInterruptedException ex) when (OwedInterrupts.Owe(ex))
        {
            OweLettingGo(() => Second.PropertyChanged -= SecondPropertyChanged);
        }
        catch (Exception ex) when (HousekeepingFaults.Note(ex, ObserverFaultKind.EventAccessor, Second, noted))
        {
        }
        catch (Exception ex)
        {
            Keep(ref thrown, ex);
        }
    }

    private protected override void TearDown()
    {
        if (!TryEnterToTearDown(access, out var entered))
            return;
        using (entered)
        {
            released = true;
            first.UnsubscribeDependent(firstSubscription);
            SecondQuery.UnsubscribeDependent(secondSubscription);
        }
        ExceptionDispatchInfo? thrown = null;
        if (observedSecond is { } observed)
        {
            StopHearingSecond(ref thrown);
            observed.Dispose();
        }
        RemovedFromCache();
        thrown?.Throw();
    }

    public override string ToString() =>
        $"concatenation of {first} and {Second}";
}
