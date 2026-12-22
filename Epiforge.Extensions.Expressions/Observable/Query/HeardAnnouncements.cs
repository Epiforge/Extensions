namespace Epiforge.Extensions.Expressions.Observable.Query;

/// <summary>
/// What a query announced while one built over it was taking it up, in order, each with the number of the change of contents it describes and its generation, which is one where the first read made it announce that and otherwise one more than that of what the dependent was taking as it did
/// </summary>
sealed class HeardAnnouncements
{
    /// <summary>
    /// How many changes may be made of generations past the first before the build is taken for one which would never end, which bounds those which multiply, as the bound on generations does those which do not
    /// </summary>
    const int laterChangeBound = 65536;

    Queue<(object EventArguments, long Number, int Generation)> announcements = new();
    int generation;
    int laterChanges;

    internal bool HasChanges { get; private set; }

    /// <summary>
    /// Gets whether so many changes, each made as the dependent took one before it, have been heard that the build is taken for one which would never end
    /// </summary>
    internal bool IsPastBound =>
        generation > QueryTurnSeams.GenerationBound || laterChanges > laterChangeBound;

    internal void Add(object eventArguments, long number)
    {
        announcements.Enqueue((eventArguments, number, generation + 1));
        if (!IsChange(eventArguments))
            return;
        HasChanges = true;
        if (generation > 0)
            ++laterChanges;
    }

    /// <summary>
    /// Forgets the changes of contents, since the dependent has just read what they left; what else was announced describes no contents and is kept
    /// </summary>
    internal void ForgetChanges()
    {
        if (!HasChanges)
            return;
        announcements = new(announcements.Where(static announcement => !IsChange(announcement.EventArguments)));
        HasChanges = false;
    }

    static bool IsChange(object eventArguments) =>
        eventArguments is not (PropertyChangedEventArgs or PropertyChangingEventArgs);

    /// <summary>
    /// Forgets the changes of contents as <see cref="ForgetChanges"/> does, since the dependent is about to read again what they left, so that what that makes the query announce is of the next generation
    /// </summary>
    internal void StartOver()
    {
        ForgetChanges();
        ++generation;
    }

    internal bool TryTake(out object eventArguments, out long number)
    {
        if (!announcements.TryDequeue(out var announcement))
        {
            eventArguments = null!;
            number = 0;
            return false;
        }
        (eventArguments, number, generation) = announcement;
        return true;
    }

    /// <summary>
    /// Takes everything there is at once, for the dependent to read the query again instead, yielding whether there was anything
    /// </summary>
    internal bool TryTakeAll()
    {
        if (announcements.Count == 0)
            return false;
        announcements.Clear();
        HasChanges = false;
        ++generation;
        return true;
    }
}
