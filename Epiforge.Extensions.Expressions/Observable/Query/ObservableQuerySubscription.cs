namespace Epiforge.Extensions.Expressions.Observable.Query;

sealed class ObservableQuerySubscription
{
    const int isHandle = 1, isRemoved = 2, observesChanges = 4, isCut = 8, hasPassed = 16, isTakingUp = 32;

    internal ObservableQuerySubscription(IObservableQueryDependent dependent, int sequence, bool isHandle)
    {
        Dependent = dependent;
        flags = isHandle ? ObservableQuerySubscription.isHandle : 0;
        Sequence = sequence;
    }

    /// <summary>
    /// Everything which is or is not so of the subscription, in one word, so that the marks an interrupt leaves cost a subscription none met nothing
    /// </summary>
    int flags;
    /// <summary>
    /// What the query has announced since the dependent began to take it up, made with the first of it, or with the subscription where what every thread has it announce is kept, or nothing where the dependent is not taking it up
    /// </summary>
    internal HeardAnnouncements? Heard;
    internal readonly IObservableQueryDependent Dependent;

    /// <summary>
    /// Gets whether the dependent has passed changes by which the query has still to deliver, having read what they left
    /// </summary>
    internal bool HasPassed
    {
        get => Is(hasPassed);
        set => Set(hasPassed, value);
    }

    /// <summary>
    /// Gets whether an interrupt of a thread cut short what the dependent was being told, so that it is to be told everything before it is told anything else (see <see cref="ObservableQuery.DeliverWhole"/>)
    /// </summary>
    internal bool IsCut =>
        Is(isCut);

    /// <summary>
    /// Whether the dependent is a reference to the query through which a consumer listens to it, which is told of a change once every query derived from the query has been
    /// </summary>
    internal bool IsHandle =>
        Is(isHandle);

    /// <summary>
    /// Gets whether a delivery has to look at the subscription before it delivers through it, which it has only after an interrupt or while the dependent is taking the query up
    /// </summary>
    internal bool IsMarked =>
        Is(isCut | hasPassed | isTakingUp);

    internal bool IsRemoved
    {
        get => Is(isRemoved);
        set => Set(isRemoved, value);
    }

    /// <summary>
    /// Whether the dependent is reading the query for the first time as it is built, so that what the query announces meanwhile is kept until the dependent has (see <see cref="ObservableQuery.EndTakingUp"/>)
    /// </summary>
    internal bool IsTakingUp
    {
        get => Is(isTakingUp);
        set => Set(isTakingUp, value);
    }

    internal volatile ObservableQuerySubscription? Next;

    /// <summary>
    /// Whether the dependent is told of the query's changes in order to follow them, which a query derived from it always is, and a reference through which a consumer listens is only while a handler of those changes is subscribed to it; a query describes its changes only while something is
    /// </summary>
    internal bool ObservesChanges
    {
        get => Is(observesChanges);
        set => Set(observesChanges, value);
    }

    internal ObservableQuerySubscription? Previous;
    internal readonly int Sequence;

    bool Is(int flag) =>
        (Volatile.Read(ref flags) & flag) != 0;

    /// <summary>
    /// Marks the subscription as cut short, which writes and does nothing else, so that nothing can keep it from being done, yielding whether it was not before
    /// </summary>
    internal bool Mark() =>
        (Interlocked.Or(ref flags, isCut) & isCut) == 0;

    void Set(int flag, bool value)
    {
        if (value)
            Interlocked.Or(ref flags, flag);
        else
            Interlocked.And(ref flags, ~flag);
    }

    /// <summary>
    /// Takes the mark of having been cut short off, yielding whether it was there
    /// </summary>
    internal bool Unmark() =>
        (Interlocked.And(ref flags, ~isCut) & isCut) != 0;
}
