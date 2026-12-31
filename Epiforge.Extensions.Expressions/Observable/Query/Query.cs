namespace Epiforge.Extensions.Expressions.Observable.Query;

/// <summary>
/// What a query holds and whom it tells, whatever it is a query of
/// </summary>
/// <remarks>
/// Any number of threads may join, read and leave at once, for which it locks itself while it counts them, and never while the app's code runs.
/// Whoever lets go of it last while something changes has it taken down as that ends.
/// It takes one change at a time. What disturbs it meanwhile is noted, and looked at once everybody has heard of the change under way.
/// Whoever joins while a change is told finds it made already: they don't hear of that one, and hear of every one after it.
/// </remarks>
abstract class Query<T>(CollectionObserver observer, Gate gate) :
    IEnds,
    IFollowed
{
    const int FewestTurnsOfAChain = 1_000;
    const int LeastRoundsOfAChain = 1_000_000;
    const int MostTurnsOfARound = 2;

    Several<Hold<T>> handles;
    bool hasNewcomers;
    bool isDisturbed;
    bool isToTellChanging;

    /// <summary>
    /// Whether values which lambdas made may be waiting to be disposed of: its own, or those of queries which left it to this one since this was telling
    /// </summary>
    bool isToSweep;

    Several<IReader<T>> readers;

    /// <summary>
    /// How many ends of steps wait for what was missed, less than none
    /// </summary>
    int stepsEnding;

    int uses;

    /// <summary>
    /// The change which is being told or about to be, while there are queries over this one
    /// </summary>
    internal Change<T> ChangeTold { get; private set; }

    /// <summary>
    /// How many changes were told to queries over this one, or are about to be
    /// </summary>
    internal int ChangesTold { get; private set; }

    internal abstract int Count { get; }

    /// <summary>
    /// What the expressions of this query and of those below it threw and still would
    /// </summary>
    internal Exception? Fault { get; private set; }

    internal abstract T this[int index] { get; }

    /// <summary>
    /// What keeps this from being taken down while anything below it changes
    /// </summary>
    public Gate Gate { get; } = gate;

    protected bool IsBusy { get; private set; }

    /// <summary>
    /// The queries which lambdas read here and which were between the steps of a change when that was noted
    /// </summary>
    List<ISteps>? awaited;

    /// <summary>
    /// Notes that a lambda here is read again only when a query has taken the last of its steps
    /// </summary>
    public void Await(ISteps steps)
    {
        var those = awaited ??= [];
        lock (those)
        {
            if (those.Count > 0 && ReferenceEquals(those[^1], steps))
                return;
            if (those.Count == those.Capacity)
                those.RemoveAll(static one => !one.AreBeingTaken);
            those.Add(steps);
        }
    }

    bool IsAwaiting()
    {
        lock (awaited!)
        {
            while (awaited.Count > 0 && !awaited[^1].AreBeingTaken)
                awaited.RemoveAt(awaited.Count - 1);
            return awaited.Count > 0;
        }
    }

    /// <summary>
    /// Whether this is taking a change or is between the steps of one, so that a new query may show something else
    /// </summary>
    internal bool IsInTheMiddle =>
        IsBusy || Steps > 0 || awaited is not null && IsAwaiting();

    /// <summary>
    /// How many changes wait to be taken one at a time
    /// </summary>
    protected virtual int Waiting =>
        0;

    /// <summary>
    /// Whether anybody would hear of a change
    /// </summary>
    protected bool IsHeard
    {
        get
        {
            if (readers.Count > 0)
                return true;
            var heard = HandlesNow();
            for (var i = 0; i < heard.Count; ++i)
                if (heard[i].IsHeard)
                    return true;
            return false;
        }
    }

    internal bool IsReleased { get; private set; }

    /// <summary>
    /// Whether there are queries over this one
    /// </summary>
    protected bool IsRead =>
        readers.Count > 0;

    internal bool IsTelling { get; private set; }

    public CollectionObserver Observer { get; } = observer;

    /// <summary>
    /// How many changes this or a query below is telling of in several steps
    /// </summary>
    internal int Steps { get; private set; }

    /// <summary>
    /// How many queries this is made of as a concat, however deep down, and one if it isn't
    /// </summary>
    internal virtual int Leaves =>
        1;

    /// <summary>
    /// Whether one of those queries has changed already in a way this hasn't told of
    /// </summary>
    internal virtual bool IsAhead(int leaf) =>
        false;

    /// <summary>
    /// Adds how many elements each of those queries has here
    /// </summary>
    internal virtual void AddCounts(List<int> counts) =>
        counts.Add(Count);

    internal void Attach(IReader<T> reader)
    {
        CountIn();
        NoteFollowed();
        lock (this)
            readers.Add(reader);
    }

    /// <summary>
    /// Begins to tell of one change in several steps, between which this holds what it never should have
    /// </summary>
    protected void BeginSteps() =>
        TakeSteps(1);

    /// <summary>
    /// Ends what was begun for a query which couldn't be made, and which nobody gets
    /// </summary>
    protected static void Abandon() =>
        --Chain.Current.Changes;

    protected void Begin() =>
        Begin(Chain.Current);

    /// <summary>
    /// Begins to take a change in the chain of this thread
    /// </summary>
    protected void Begin(Chain chain)
    {
        IsBusy = true;
        ++chain.Changes;
    }

    /// <summary>
    /// Begins to be built, which is no change yet, since no other query falls behind by it, so that what the lambda makes meanwhile may be shared
    /// </summary>
    protected void BeginBuilding() =>
        IsBusy = true;

    void IFollowed.AddFollowersTo(Followers followers) =>
        AddFollowersTo(followers);

    /// <summary>
    /// Adds the queries over this one and those which follow what consumers hold of it
    /// </summary>
    protected virtual void AddFollowersTo(Followers followers)
    {
        var over = ReadersNow();
        for (var i = 0; i < over.Count; ++i)
            followers.Add(over[i]);
        var held = HandlesNow();
        for (var i = 0; i < held.Count; ++i)
            held[i].AddFollowersTo(followers);
    }

    /// <summary>
    /// Counts in a query over this one or a consumer, who hold this until they leave
    /// </summary>
    protected virtual void CountIn() =>
        Use();

    /// <summary>
    /// Writes the elements where whoever reads them wants them, for which there is room for all
    /// </summary>
    internal virtual void CopyTo(Span<T> elements) =>
        Write(Links(), elements);

    /// <summary>
    /// Writes what queries over this one hang their nodes on, in the same way
    /// </summary>
    internal abstract void CopyTo(Span<Link<T>> links);

    /// <summary>
    /// Has whatever was noted just now looked at once the change under way is over
    /// </summary>
    protected void Disturb() =>
        isDisturbed = true;

    /// <summary>
    /// Notes that somebody is about to follow this, which only a grouping has to know
    /// </summary>
    internal virtual void NoteFollowed()
    {
    }

    internal void Detach(IReader<T> reader)
    {
        lock (this)
            readers.Remove(reader);
        LetGo();
    }

    /// <summary>
    /// Keeps what this thread lets go of from being disposed of while handlers are called
    /// </summary>
    internal virtual void BeginTelling()
    {
        isToSweep = true;
        Discards.BeginTelling();
    }

    protected void EndSteps() =>
        TakeSteps(-1);

    /// <summary>
    /// Looks at what was disturbed during a change until nothing is left to look at
    /// </summary>
    protected void End() =>
        End(Chain.Current);

    /// <summary>
    /// Does so in the chain of this thread in which the change was begun
    /// </summary>
    protected void End(Chain chain)
    {
        try
        {
            for (var turns = 0; isDisturbed && !IsReleased; ++turns)
                if (turns < FewestTurnsOfAChain)
                    isDisturbed = TakeDisturbance();
                else
                {
                    EndOfChain();
                    break;
                }
        }
        finally
        {
            IsBusy = false;
            Sweep();
            --chain.Changes;
        }
    }

    /// <summary>
    /// Goes on with what looks like a chain of changes, each made by a handler of the one before it, unless it has no end
    /// </summary>
    void EndOfChain()
    {
        for (var turns = 0; isDisturbed && !IsReleased; ++turns)
        {
            if (turns == LeastRoundsOfAChain * MostTurnsOfARound)
            {
                Observer.Twins.Clear();
                Observer.Report(new InvalidOperationException($"A chain of changes was ended, in which handlers answered each change with another without end. It came back each time to a query of {typeof(T)} ({GetType().Name.Split('`')[0]}). The queries over this list may be out of date now."), ObserverFaultKind.HandlerLoop, null);
                return;
            }
            for (var left = Math.Max(1, Waiting); left > 0 && isDisturbed && !IsReleased; --left)
                isDisturbed = TakeDisturbance();
        }
    }

    /// <summary>
    /// Has something a lambda made disposed of as soon as no handler may still be using it
    /// </summary>
    public void Discard(object? made)
    {
        if (made is not (IDisposable or IAsyncDisposable))
            return;
        Discards.Add(Observer, made);
        isToSweep = true;
    }

    Several<Hold<T>> HandlesNow()
    {
        if (!handles.IsCrowd)
            return handles;
        lock (this)
            return handles.Now();
    }

    /// <summary>
    /// Counts in a consumer, who holds this until they dispose of what they were handed
    /// </summary>
    internal THold Hand<THold>(THold handle)
        where THold : Hold<T>
    {
        CountIn();
        NoteFollowed();
        lock (this)
            handles.Add(handle);
        handle.IsHandedOut = true;
        Observer.CountHeld(1);
        return handle;
    }

    Several<IReader<T>> ReadersNow()
    {
        if (!readers.IsCrowd)
            return readers;
        lock (this)
            return readers.Now();
    }

    internal virtual void Return(Hold<T> handle)
    {
        lock (this)
            handles.Remove(handle);
        LetGo();
    }

    /// <summary>
    /// Counts in a source of the observer's, which follows this by a handle and hears before any consumer, as a query over this does
    /// </summary>
    internal THold Lend<THold>(THold handle)
        where THold : Hold<T>
    {
        CountIn();
        NoteFollowed();
        lock (this)
            handles.AddFirst(handle);
        return handle;
    }

    /// <summary>
    /// Finds what queries over this one hang their nodes on, by its place
    /// </summary>
    internal abstract Link<T> LinkAt(int index);

    /// <summary>
    /// Uses this while something is made over it, unless it was let go of already
    /// </summary>
    internal virtual bool TryUse()
    {
        lock (this)
        {
            if (IsReleased)
                return false;
            ++uses;
            return true;
        }
    }

    /// <summary>
    /// Counts out whoever used this, and yields whether that was the last of them
    /// </summary>
    protected bool CountOut()
    {
        lock (this)
            return --uses == 0 && !IsReleased && (IsReleased = true);
    }

    void IEnds.End() =>
        Unhook();

    internal virtual void LetGo()
    {
        if (!CountOut())
            return;
        Observer.Twins.Forget(this);
        Gate.Leave(this);
    }

    /// <summary>
    /// Hears that a query below begins or ends to tell of one change in several steps, the end of which waits for what was missed
    /// </summary>
    public void HearSteps(int by)
    {
        if (IsReleased)
            return;
        if (by > 0 || !IsBusy)
        {
            TakeSteps(by);
            return;
        }
        stepsEnding += by;
        Disturb();
    }

    /// <summary>
    /// Notes that somebody wants to hear before a change is made, which few do
    /// </summary>
    internal void NoteChangingHeard() =>
        isToTellChanging = true;

    /// <summary>
    /// Gives a handler added while a change is told its place among the others once that is over, since it can see the change already
    /// </summary>
    internal void NoteNewcomer() =>
        hasNewcomers = true;

    /// <summary>
    /// Has queries which belong to this one count the steps too
    /// </summary>
    protected virtual void PassSteps(int by)
    {
    }

    /// <summary>
    /// Has a handle hear of changes which doesn't hold this
    /// </summary>
    protected void Show(Hold<T> handle) =>
        handles.Add(handle);

    /// <summary>
    /// Runs once this and all below have told the last step of what they are telling of
    /// </summary>
    protected virtual void StepsAreTaken()
    {
    }

    void Sweep()
    {
        if (!isToSweep)
            return;
        isToSweep = false;
        Discards.Sweep();
    }

    /// <summary>
    /// Takes one thing noted while this was busy, or yields <c>false</c> if there is none
    /// </summary>
    protected abstract bool TakeDisturbance();

    /// <summary>
    /// Counts the changes which this or a query below is telling of in several steps, and has those above count them
    /// </summary>
    protected void TakeSteps(int by)
    {
        if (by == 0)
            return;
        Steps += by;
        using var telling = Chain.Current.BeginTelling(this);
        PassSteps(by);
        var told = ReadersNow();
        for (var i = 0; i < told.Count; ++i)
            told[i].HearSteps(by);
        if (Steps > 0)
            return;
        StepsAreTaken();
        var waiting = HandlesNow();
        for (var i = 0; i < waiting.Count; ++i)
            waiting[i].StepsAreTaken();
    }

    /// <summary>
    /// Hears the ends of steps which waited, and yields whether there were any
    /// </summary>
    protected bool TakeEndsOfSteps()
    {
        if (stepsEnding == 0)
            return false;
        var ending = stepsEnding;
        stepsEnding = 0;
        TakeSteps(ending);
        return true;
    }

    /// <summary>
    /// Settles who is to hear of a change made just now, before any of the app's code runs: whoever joins later finds it made
    /// </summary>
    internal Audience<T> Settle(in Change<T> change)
    {
        IsTelling = true;
        if (readers.Count > 0)
        {
            ChangeTold = change;
            ++ChangesTold;
        }
        return new(ReadersNow(), HandlesNow());
    }

    /// <summary>
    /// Tells everybody of a change made just now: first the queries over this one, then its consumers
    /// </summary>
    protected void Tell(in Change<T> change, bool isCountChanged) =>
        Tell(change, isCountChanged, Settle(change));

    /// <summary>
    /// Tells of a change made before, whose audience was settled then
    /// </summary>
    protected void Tell(in Change<T> change, bool isCountChanged, in Audience<T> audience)
    {
        var (toldReaders, toldHandles) = audience;
        var telling = Chain.Current.BeginTelling(this);
        BeginTelling();
        try
        {
            for (var i = 0; i < toldReaders.Count; ++i)
                toldReaders[i].Hear(change);
            for (var i = 0; i < toldHandles.Count; ++i)
                toldHandles[i].Tell(change, isCountChanged);
        }
        finally
        {
            telling.Dispose();
            IsTelling = false;
            if (toldReaders.Count > 0)
                ChangeTold = default;
            Discards.EndTelling();
            if (hasNewcomers)
            {
                hasNewcomers = false;
                var allHandles = HandlesNow();
                for (var i = 0; i < allHandles.Count; ++i)
                    allHandles[i].WelcomeNewcomers();
            }
        }
    }

    protected void TellChanging()
    {
        if (!isToTellChanging)
            return;
        var told = HandlesNow();
        BeginTelling();
        for (var i = 0; i < told.Count; ++i)
            told[i].TellChanging();
        Discards.EndTelling();
    }

    /// <summary>
    /// Takes another fault without telling of it, which a value does with what it tells next
    /// </summary>
    protected void Take(Exception? fault) =>
        Fault = fault;

    /// <summary>
    /// Shows another fault than before
    /// </summary>
    protected void TellFault(Exception? fault)
    {
        if (AlikeFaults.Are(Fault, fault))
            return;
        var toldHandles = HandlesNow();
        using var telling = Chain.Current.BeginTelling(this);
        BeginTelling();
        try
        {
            for (var i = 0; i < toldHandles.Count; ++i)
                toldHandles[i].TellFaultChanging();
            Fault = fault;
            var toldReaders = ReadersNow();
            toldHandles = HandlesNow();
            for (var i = 0; i < toldReaders.Count; ++i)
                toldReaders[i].HearFault();
            for (var i = 0; i < toldHandles.Count; ++i)
                toldHandles[i].TellFaultChanged();
        }
        finally
        {
            Discards.EndTelling();
        }
    }

    internal Link<T>[] Links()
    {
        var links = new Link<T>[Count];
        CopyTo(links);
        return links;
    }

    /// <summary>
    /// Folds a copy of the elements, since what the app does with them may change the query
    /// </summary>
    internal TAccumulate Fold<TAccumulate>(Func<TAccumulate> seedFactory, Func<TAccumulate, T, TAccumulate> add)
    {
        var count = Count;
        var elements = ArrayPool<T>.Shared.Rent(count);
        try
        {
            CopyTo(elements.AsSpan(0, count));
            var folded = seedFactory();
            for (var i = 0; i < count; ++i)
                folded = add(folded, elements[i]);
            return folded;
        }
        finally
        {
            ArrayPool<T>.Shared.Return(elements, RuntimeHelpers.IsReferenceOrContainsReferences<T>());
        }
    }

    internal T[] ToArray()
    {
        var elements = new T[Count];
        CopyTo(elements);
        return elements;
    }

    /// <summary>
    /// Makes one exception of those of queries below and those of a query's own expressions
    /// </summary>
    protected static Exception? Together(Exception? below, IReadOnlyCollection<Exception>? own)
    {
        if (own is not { Count: > 0 })
            return below;
        return own.Count == 1 && below is null ? own.First() : new AggregateException(below is null ? own : own.Append(below)).Flatten();
    }

    protected abstract void Unhook();

    internal void Use()
    {
        if (!TryUse())
            throw new ObjectDisposedException(nameof(IObservableCollectionQuery<T>));
    }

    protected static void Write(Link<T>[] links, Span<T> elements)
    {
        for (var i = 0; i < links.Length; ++i)
            elements[i] = links[i].Root.Element;
    }
}
