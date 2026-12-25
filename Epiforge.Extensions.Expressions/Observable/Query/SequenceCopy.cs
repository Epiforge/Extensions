namespace Epiforge.Extensions.Expressions.Observable.Query;

/// <summary>
/// What a query keeps of a sequence it observes, which is its own lock, so that one thread reads it as another changes it, and which an enumeration reads where it is, so that enumerating copies nothing unless it changes while that is under way
/// </summary>
sealed class SequenceCopy<TElement>(ObservableQuery owner, IEnumerable sequence)
{
    sealed class Enumerator :
        IEnumerator<TElement>
    {
        internal Enumerator(SequenceCopy<TElement> copy, List<TElement> elements)
        {
            this.copy = copy;
            this.elements = elements;
            enumerator = elements.GetEnumerator();
        }

        readonly SequenceCopy<TElement> copy;
        readonly List<TElement> elements;
        List<TElement>.Enumerator enumerator;
        bool isDisposed;

        public TElement Current =>
            enumerator.Current;

        object? IEnumerator.Current =>
            enumerator.Current;

        public void Dispose()
        {
            if (isDisposed)
                return;
            isDisposed = true;
            enumerator.Dispose();
            Interlocked.Decrement(ref copy.liveEnumerations);
        }

        public bool MoveNext() =>
            enumerator.MoveNext();

        public void Reset() =>
            enumerator = elements.GetEnumerator();
    }

    /// <summary>
    /// How many changes of the sequence this has been told of, by which one is told to have been made while the sequence announcing another was being read
    /// </summary>
    long changesPlaced;
    /// <summary>
    /// The sequence, where it says how many elements it has other than as a collection of the type of this copy's
    /// </summary>
    readonly ICollection? counted = sequence is IEnumerable<TElement> ? null : sequence as ICollection;
    List<TElement>? elements;
    /// <summary>
    /// The number of the last change heard while the sequence was being read for the first time, the highest there is where the change had none, or zero where none was
    /// </summary>
    long heardEarly;
    /// <summary>
    /// Whether no change has been made to the copy since the sequence was read, so that the next may be one it holds already
    /// </summary>
    bool isAsRead;
    bool isLent;
    /// <summary>
    /// Whether something thrown, or the sequence as it was read again, kept a change the sequence announced from being made to the copy, so that the sequence is to be read again for the next
    /// </summary>
    volatile bool isStale;
    int liveEnumerations;
    readonly IEnumerable<TElement> sequence = sequence as IEnumerable<TElement> ?? sequence.Cast<TElement>();
    TakenUpSequence takenUp = new(sequence);

    internal bool IsStale =>
        isStale;

    internal int Count =>
        Volatile.Read(ref elements)!.Count;

    /// <summary>
    /// Reads the sequence for the first time, once its changes are heard, and again for as long as one is heard meanwhile which what was read may not hold
    /// </summary>
    /// <remarks>
    /// The change lock of the query is not held, since a thread changing a sequence of the consumer's may hold a lock of its own as it waits for that one, and reading the sequence may need that lock
    /// </remarks>
    internal void Take()
    {
        while (true)
        {
            var read = takenUp.Read(sequence);
            using (ObservedLock.Enter(this, owner, LockKind.Access))
            {
                if (heardEarly == 0 || takenUp.Holds(heardEarly))
                {
                    isAsRead = !takenUp.IsOfQuery;
                    Volatile.Write(ref elements, read);
                    return;
                }
                heardEarly = 0;
            }
        }
    }

    /// <summary>
    /// Places the change of the sequence being delivered, yielding <c>false</c> where there is nothing to do for it, and turning it into a reset where the sequence is to be read again for it
    /// </summary>
    internal bool Place(ref NotifyCollectionChangedEventArgs e)
    {
        if (Volatile.Read(ref elements) is null)
            using (ObservedLock.Enter(this, owner, LockKind.Access))
                if (elements is null)
                {
                    heardEarly = takenUp.Delivering is var number && number == 0 ? long.MaxValue : Math.Max(heardEarly, number);
                    return false;
                }
        if (!takenUp.Place(ref e))
            return false;
        var placed = ++changesPlaced;
        if (!isAsRead || isStale || e.Action is NotifyCollectionChangedAction.Reset)
            return true;
        isAsRead = false;
        var isHeld = HeldChange.IsIn(elements!, sequence, counted, e);
        if (changesPlaced != placed)
        {
            e = new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Reset);
            return true;
        }
        isAsRead = isHeld;
        return !isHeld;
    }

    /// <summary>
    /// Notes that a change was not made to the copy, yielding <c>true</c>, so that it is noted as an exception is filtered, before any lock held as it was thrown is let go of
    /// </summary>
    internal bool Outdate() =>
        isStale = true;

    /// <summary>
    /// Gets whether the sequence is a query of this library, which is read under its own locks and so may be read by any thread
    /// </summary>
    internal bool IsOfQuery =>
        takenUp.IsOfQuery;

    /// <summary>
    /// Reads the sequence again
    /// </summary>
    internal List<TElement> ReadAfresh() =>
        takenUp.Read(sequence);

    /// <summary>
    /// Yields a change the sequence announced with nothing of the consumer's left to be read of it, as <see cref="ChangeDescription.Read{TElement}(NotifyCollectionChangedEventArgs)"/> does, which nothing is of one a query of this library announced
    /// </summary>
    internal NotifyCollectionChangedEventArgs ReadDescription(NotifyCollectionChangedEventArgs e) =>
        takenUp.IsOfQuery ? e : ChangeDescription.Read<TElement>(e);

    /// <summary>
    /// Determines whether a change says precisely what it did to a sequence which held what this does, which only the thread which changes this may ask
    /// </summary>
    internal bool Describes(NotifyCollectionChangedEventArgs e) =>
        ChangeDescription.IsPrecise(e, Count);

    /// <summary>
    /// Reads an element, locking nothing where the calling thread holds the change lock of the query, without which the copy never changes
    /// </summary>
    internal TElement ElementAt(int index, bool holdsChanges)
    {
        if (holdsChanges)
            return elements![index];
        using (ObservedLock.Enter(this, owner, LockKind.Access))
            return elements![index];
    }

    /// <summary>
    /// Makes a change to the copy, or replaces it with the sequence read afresh where the change doesn't describe itself, in a copy of it where an enumeration which is still under way reads this one
    /// </summary>
    internal void FollowWithAccess(NotifyCollectionChangedEventArgs e, List<TElement>? afresh)
    {
        if (afresh is not null)
        {
            elements = afresh;
            isAsRead = !takenUp.IsOfQuery;
            isLent = false;
            isStale = false;
            return;
        }
        if (isLent)
        {
            if (Volatile.Read(ref liveEnumerations) > 0)
                elements = CopyCapacity.Copy(elements!, Math.Max(0, (e.NewItems?.Count ?? 0) - (e.OldItems?.Count ?? 0)));
            isLent = false;
        }
        var held = elements!;
        switch (e.Action)
        {
            case NotifyCollectionChangedAction.Add:
                CopyCapacity.Reserve(held, e.NewItems!.Count);
                ListEdits.InsertAll(held, e.NewStartingIndex, e.NewItems);
                break;
            case NotifyCollectionChangedAction.Remove:
                held.RemoveRange(e.OldStartingIndex, e.OldItems!.Count);
                break;
            case NotifyCollectionChangedAction.Replace when e.OldItems!.Count == e.NewItems!.Count:
                for (var i = 0; i < e.NewItems.Count; ++i)
                    held[e.OldStartingIndex + i] = (TElement)e.NewItems[i]!;
                break;
            case NotifyCollectionChangedAction.Replace:
                held.RemoveRange(e.OldStartingIndex, e.OldItems!.Count);
                CopyCapacity.Reserve(held, e.NewItems!.Count);
                ListEdits.InsertAll(held, e.OldStartingIndex, e.NewItems);
                break;
            default:
                ListEdits.MoveRange(held, e.OldStartingIndex, e.NewStartingIndex, e.OldItems!.Count);
                break;
        }
    }

    internal IEnumerator<TElement> GetEnumerator()
    {
        using (ObservedLock.Enter(this, owner, LockKind.Access))
        {
            isLent = true;
            Interlocked.Increment(ref liveEnumerations);
            return new Enumerator(this, elements!);
        }
    }

    internal bool TryCopyTo(TElement[] array, int arrayIndex)
    {
        using (ObservedLock.Enter(this, owner, LockKind.Access))
        {
            if (array.Length - arrayIndex < elements!.Count)
                return false;
            elements.CopyTo(array, arrayIndex);
            return true;
        }
    }
}
