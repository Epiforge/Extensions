namespace Epiforge.Extensions.Expressions.Observable.Query;

/// <summary>
/// A query which keeps no elements of its own, but reads those of one or two others as it is read, and so shows either exactly what it has announced or more, as where one of the others has made a change this has yet to hear of
/// </summary>
/// <remarks>
/// Once it has shown more than it has announced, it announces every change as a reset until it has announced all it has shown, so that whatever read it reads it again rather than take a change it holds already. What it reads is read before its number is, so that a change made between the two is taken to have been shown. Its count and what it holds are read apart, as a list filled from it does, so where another thread changes what it reads meanwhile the two may disagree and the copy fail; enumerating it is how to copy it as others change it
/// </remarks>
abstract class ObservableCollectionReadThroughQuery<TElement>(CollectionObserver collectionObserver) :
    ObservableCollectionQuery<TElement>(collectionObserver)
{
#if IS_NET_9_0_OR_GREATER
    private protected readonly Lock access = new();
#else
    private protected readonly object access = new();
#endif

    /// <summary>
    /// Gets how many elements reading this query now shows, which is how many it has announced unless it is behind what it reads
    /// </summary>
    internal abstract override int ShownCount { get; }

    private protected override int CountAsAnnounced =>
        IsAnnouncingCount ? base.CountAsAnnounced : ShownCount;

    /// <remarks>
    /// What it reads may change between one read of it by index and the next, though the thread reading it holds its changes back
    /// </remarks>
    internal sealed override bool HasIndexerPenalty =>
        true;

    /// <summary>
    /// Gets whether this query has shown more than it has announced
    /// </summary>
    private protected abstract bool HasShownMore { get; }

    /// <summary>
    /// Gets whether no other thread is changing anything this query reads through (see <see cref="ObservableQuery.IsAtRest"/>)
    /// </summary>
    private protected abstract bool AreOperandsAtRest { get; }

    /// <summary>
    /// Gets how many changes of contents what this query reads through has made (see <see cref="ObservableQuery.ChangesRead"/>)
    /// </summary>
    private protected abstract long OperandChanges { get; }

    internal sealed override long ChangesRead =>
        base.ChangesRead + OperandChanges;

    internal sealed override bool IsAtRest =>
        base.IsAtRest && AreOperandsAtRest;

    /// <remarks>
    /// Whoever reads this query while it is behind what it reads has been shown more, though it read no element, since how many there are decided which those were
    /// </remarks>
    internal sealed override (long Number, bool HasShownMore) ReadPosition()
    {
        using (ObservedLock.Enter(access, this, LockKind.Access))
            return (ContentsNumber, HasShownMore || IsBehindWhatItReads);
    }

    /// <summary>
    /// Gets whether an operand has changed since what this query has announced of it
    /// </summary>
    private protected static bool IsBehind(ObservableCollectionQuery<TElement> operand, ref OperandPosition position) =>
        Volatile.Read(ref position.Heard) != operand.ContentsNumber || operand.IsBehindWhatItReads;

    /// <summary>
    /// Notes that what an operand held has been read through this query, which is to be called once it has been
    /// </summary>
    private protected static void NoteShown(ObservableCollectionQuery<TElement> operand, ref OperandPosition position)
    {
        var (number, hasShownMore) = operand.ReadPosition();
        var heard = Volatile.Read(ref position.Heard);
        if (hasShownMore && number <= heard)
            number = heard + 1;
        if (number <= heard)
            return;
        var shown = Volatile.Read(ref position.Shown);
        while (number > shown)
        {
            var found = Interlocked.CompareExchange(ref position.Shown, number, shown);
            if (found == shown)
                return;
            shown = found;
        }
    }

    /// <summary>
    /// Notes that whoever hears a reset of this query has been shown everything it reads, which is to be called before the reset is raised and after, since one who finds the count to be zero reads nothing else and what it reads may change as the reset is heard
    /// </summary>
    private protected virtual void NoteAllShown()
    {
    }

    /// <summary>
    /// Takes up an operand as this query is built, when the thread building it holds the changes of the operand back
    /// </summary>
    private protected static void Begin(ObservableCollectionQuery<TElement> operand, ref OperandPosition position)
    {
        position.Count = operand.HeldCount;
        position.Heard = operand.ContentsNumber;
    }

    /// <summary>
    /// Takes a change of an operand, yielding what this query is to announce of it, its indices being those of the operand moved on by the offset specified, or nothing where it has announced the change already
    /// </summary>
    private protected NotifyCollectionChangedEventArgs? TakeWithAccess(ObservableCollectionQuery<TElement> operand, long number, ref OperandPosition position, int offset, NotifyCollectionChangedEventArgs e)
    {
        var hadShownMore = HasShownMore;
        if (e.Action is not NotifyCollectionChangedAction.Reset && !Fits(e, position.Count))
            e = new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Reset);
        if (!PlaceSourceChange(operand, number, ref position.Heard, ref e))
            return null;
        if (e.Action is NotifyCollectionChangedAction.Reset)
            position.Count = operand.HeldCount;
        else if (e.Action is not NotifyCollectionChangedAction.Move)
            position.Count += (e.NewItems?.Count ?? 0) - (e.OldItems?.Count ?? 0);
        if (hadShownMore || HasShownMore || e.Action is NotifyCollectionChangedAction.Reset)
            return new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Reset);
        return offset == 0 ? e : e.Action switch
        {
            NotifyCollectionChangedAction.Add => new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Add, e.NewItems, offset + e.NewStartingIndex),
            NotifyCollectionChangedAction.Move => new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Move, e.OldItems, offset + e.NewStartingIndex, offset + e.OldStartingIndex),
            NotifyCollectionChangedAction.Remove => new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Remove, e.OldItems, offset + e.OldStartingIndex),
            _ => new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Replace, e.NewItems!, e.OldItems!, offset + e.OldStartingIndex)
        };
    }

    /// <summary>
    /// Determines whether a change names its indices and describes elements a sequence of the specified length holds
    /// </summary>
    static bool Fits(NotifyCollectionChangedEventArgs e, int operandCount) =>
        NamesItsIndices(e) && e.Action switch
        {
            NotifyCollectionChangedAction.Add => e.NewItems is not null && e.NewStartingIndex <= operandCount,
            NotifyCollectionChangedAction.Move => e.OldItems is { } movedItems && e.OldStartingIndex + movedItems.Count <= operandCount && e.NewStartingIndex + movedItems.Count <= operandCount,
            NotifyCollectionChangedAction.Remove => e.OldItems is { } oldItems && e.OldStartingIndex + oldItems.Count <= operandCount,
            _ => e.OldItems is { } replacedItems && e.NewItems is not null && e.OldStartingIndex + replacedItems.Count <= operandCount
        };

    private protected sealed override void RaiseNotification(object eventArguments)
    {
        if (eventArguments is not NotifyCollectionChangedEventArgs { Action: NotifyCollectionChangedAction.Reset })
        {
            base.RaiseNotification(eventArguments);
            return;
        }
        NoteAllShown();
        try
        {
            base.RaiseNotification(eventArguments);
        }
        finally
        {
            NoteAllShown();
        }
    }

    internal abstract override bool TryReadRange(int start, int end, List<TElement> elements);

    private protected override bool TryCopyTo(TElement[] array, int arrayIndex)
    {
        var elements = ReadHeld();
        if (array.Length - arrayIndex < elements.Count)
            return false;
        elements.CopyTo(array, arrayIndex);
        return true;
    }
}
