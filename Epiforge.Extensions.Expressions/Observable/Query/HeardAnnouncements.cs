namespace Epiforge.Extensions.Expressions.Observable.Query;

/// <summary>
/// What a query announced while one built over it was taking it up, in order, each with the number of the change of contents it describes and its generation, which is one where the first read made it announce that and otherwise one more than that of what the dependent was taking as it did
/// </summary>
/// <remarks>
/// A dependent which evaluates what it first reads without holding the query has what other threads have the query announce meanwhile kept as well, and the observations they have evaluate to something else, so that none waits for the build; that is why these are touched under a lock, held for a few statements which run no code of the consumer's. What other threads made is of the first generation, is never counted toward the bound, and is no reason to read the query again
/// </remarks>
[SuppressMessage("Code Analysis", "CA2002: Do not lock on objects with weak identity", Justification = "nothing outside this class holds one of these, so nothing else locks it, and an object of its own to lock would cost every build another allocation")]
sealed class HeardAnnouncements(ObservableQuery source, bool hearsEveryThread = false)
{
    /// <summary>
    /// How many changes of generations past the first a build may always hear, before their number is held against how many elements the first brought
    /// </summary>
    const int laterChangeFloor = 1 << 20;
    /// <summary>
    /// How many changes of generations past the first a build may hear for each element the first brought
    /// </summary>
    const int laterChangesForEachElement = 16;

    Queue<(object EventArguments, long Number, int Generation, bool IsOwn)> announcements = new();
    readonly int builder = Environment.CurrentManagedThreadId;
    long firstElements;
    int generation;
#pragma warning disable CS9124 // Parameter is captured into the state of the enclosing type and its value is also used to initialize a field, property, or event.
    bool hearsObservations = hearsEveryThread;
    bool hearsOthers = hearsEveryThread;
#pragma warning restore CS9124 // Parameter is captured into the state of the enclosing type and its value is also used to initialize a field, property, or event.
    long laterChanges;
    Queue<object>? observations;
    /// <summary>
    /// The number of the last change of contents the dependent read as it took one of these, up to which it has every change, or zero where it has read none so
    /// </summary>
    long readNumber;

    /// <summary>
    /// Gets whether the thread building the dependent made any change of contents since the dependent last read them
    /// </summary>
    internal bool HasChanges { get; private set; }

    /// <summary>
    /// Gets whether what other threads have the query announce was ever to be kept
    /// </summary>
    internal bool HearsEveryThread =>
        hearsEveryThread;

    /// <summary>
    /// Gets whether so many changes, each made as the dependent took one before it, have been heard that the build is taken for one which would never end: a chain of more generations than the bound, or, since each generation may make a larger one, more changes than what the first generation brought accounts for
    /// </summary>
    internal bool IsPastBound =>
        generation > QueryTurnSeams.GenerationBound || laterChanges > Math.Max(laterChangeFloor, laterChangesForEachElement * firstElements);

    /// <summary>
    /// Adds what the query announced, yielding whether it is kept, as what another thread had it announce is only until <see cref="TryTake"/> has found nothing left
    /// </summary>
    internal bool TryAdd(object eventArguments, long number)
    {
        var isOwn = Environment.CurrentManagedThreadId == builder;
        lock (this)
        {
            if (!isOwn && !hearsOthers)
                return false;
            announcements.Enqueue((eventArguments, number, isOwn ? generation + 1 : 1, isOwn));
        }
        if (!isOwn || !IsChange(eventArguments))
            return true;
        HasChanges = true;
        if (generation == 0)
            firstElements += source.CountElementsBrought(eventArguments);
        else
            ++laterChanges;
        return true;
    }

    /// <summary>
    /// Adds an observation of an element which another thread had evaluate to something else, yielding whether it is kept, which it is until <see cref="StopHearingObservations"/>
    /// </summary>
    internal bool TryAddObservation(object observation)
    {
        lock (this)
        {
            if (hearsObservations)
                (observations ??= new()).Enqueue(observation);
            return hearsObservations;
        }
    }

    /// <summary>
    /// Has another thread which has an observation evaluate to something else wait for the dependent from now on, since the dependent has evaluated all it first read, yielding the observations kept
    /// </summary>
    internal Queue<object>? StopHearingObservations()
    {
        lock (this)
        {
            hearsObservations = false;
            return observations;
        }
    }

    /// <summary>
    /// Forgets the changes of contents, since the dependent has just read what they left, up to the change of the number specified; what else was announced describes no contents and is kept
    /// </summary>
    internal void ForgetChanges(long number)
    {
        if (!HasChanges && !hearsEveryThread)
            return;
        lock (this)
            announcements = new(announcements.Where(static announcement => !IsChange(announcement.EventArguments)));
        HasChanges = false;
        if (hearsEveryThread && generation > 0)
            readNumber = number;
    }

    static bool IsChange(object eventArguments) =>
        eventArguments is not (PropertyChangedEventArgs or PropertyChangingEventArgs);

    /// <summary>
    /// Forgets the changes of contents as <see cref="ForgetChanges"/> does, since the dependent is about to read again what they left, so that what that makes the query announce is of the next generation
    /// </summary>
    internal void StartOver(long number)
    {
        ForgetChanges(number);
        ++generation;
    }

    /// <summary>
    /// Takes the next of what was announced, passing by what another thread announced only after the dependent had read the change it describes, or, where there is none, has nothing another thread announces be kept from then on, so that nothing is kept which would not be taken
    /// </summary>
    internal bool TryTake(out object eventArguments, out long number)
    {
        lock (this)
        {
            while (announcements.TryDequeue(out var announcement))
            {
                (eventArguments, number, generation, var isOwn) = announcement;
                if (isOwn || number == 0 || number > readNumber || !IsChange(eventArguments))
                    return true;
            }
            hearsOthers = false;
            eventArguments = null!;
            number = 0;
            return false;
        }
    }

    /// <summary>
    /// Takes the number of the last change of contents the dependent read as it took one of these, yielding whether it read any since this was last asked
    /// </summary>
    internal bool TryTakeReadNumber(ref long number)
    {
        if (readNumber <= number)
            return false;
        number = readNumber;
        return true;
    }

    /// <summary>
    /// Takes everything there is at once, for the dependent to read the query again instead, yielding whether there was anything, or, where there was not, has nothing another thread announces be kept from then on, as <see cref="TryTake"/> does
    /// </summary>
    internal bool TryTakeAll()
    {
        var isOwn = false;
        lock (this)
        {
            if (announcements.Count == 0)
            {
                hearsOthers = false;
                return false;
            }
            foreach (var announcement in announcements)
                isOwn |= announcement.IsOwn;
            announcements.Clear();
        }
        HasChanges = false;
        if (isOwn)
            ++generation;
        return true;
    }
}
