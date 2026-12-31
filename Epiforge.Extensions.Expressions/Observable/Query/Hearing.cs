namespace Epiforge.Extensions.Expressions.Observable.Query;

/// <summary>
/// One handler of an event of one of the app's objects, for all in an observer who want to hear it
/// </summary>
/// <remarks>
/// .NET copies an event's list of handlers whenever one is added or removed, so many who each added their own would take a square to leave.
/// Whoever joins while the event is told has read what is there already, and is told from the next on.
/// </remarks>
sealed class Hearing :
    IPassesOn,
    ILeaves
{
    internal Hearing(CollectionObserver observer, object source, HearingKind kind, IHears first)
    {
        if (source is ISteps read)
            observer.NoteReading(read.Observer);
        Kind = kind;
        this.observer = observer;
        Source = source;
        hearers.Add(first);
    }

    /// <summary>
    /// How often each of those who joined more than once did so beyond the first time
    /// </summary>
    Dictionary<IHears, int>? again;

    Delegate? handler;
    Several<IHears> hearers;
    readonly CollectionObserver observer;

    internal HearingKind Kind { get; }

    ILeaves? ILeaves.NextToLeave { get; set; }

    internal object Source { get; }

    internal void Add(IHears hearer)
    {
        lock (this)
            if (!hearers.Contains(hearer))
                hearers.Add(hearer);
            else
            {
                again ??= new(ReferenceEqualityComparer.Instance);
                again[hearer] = again.GetValueOrDefault(hearer) + 1;
            }
    }

    /// <summary>
    /// Adds the handler to the event or removes it, which runs the app's code, so nobody may hold a lock
    /// </summary>
    /// <param name="isBeginning">Whether to add it</param>
    /// <param name="isThrown">Whether what that code throws goes to the caller, and isn't reported</param>
    internal bool Listen(bool isBeginning, bool isThrown = false)
    {
        try
        {
            switch (Kind)
            {
                case HearingKind.Contents:
                    Listen((INotifyCollectionChanged)Source, isBeginning);
                    break;
                case HearingKind.Entries:
                    Listen((INotifyDictionaryChanged)Source, isBeginning);
                    break;
                default:
                    Listen((INotifyPropertyChanged)Source, isBeginning);
                    break;
            }
            return true;
        }
        catch (Exception ex) when (!isThrown)
        {
            observer.Report(ex, ObserverFaultKind.EventAccessor, Source);
            return false;
        }
    }

    void Listen(INotifyCollectionChanged source, bool isBeginning)
    {
        var tell = (NotifyCollectionChangedEventHandler)(handler ??= new NotifyCollectionChangedEventHandler(Tell));
        if (isBeginning)
            source.CollectionChanged += tell;
        else
            source.CollectionChanged -= tell;
    }

    void Listen(INotifyDictionaryChanged source, bool isBeginning)
    {
        var tell = (EventHandler<NotifyDictionaryChangedEventArgs<object?, object?>>)(handler ??= new EventHandler<NotifyDictionaryChangedEventArgs<object?, object?>>(Tell));
        if (isBeginning)
            source.DictionaryChanged += tell;
        else
            source.DictionaryChanged -= tell;
    }

    void Listen(INotifyPropertyChanged source, bool isBeginning)
    {
        var tell = (PropertyChangedEventHandler)(handler ??= new PropertyChangedEventHandler(Tell));
        if (isBeginning)
            source.PropertyChanged += tell;
        else
            source.PropertyChanged -= tell;
    }

    /// <summary>
    /// Takes somebody out, and yields whether nobody is left
    /// </summary>
    internal bool Remove(IHears hearer)
    {
        lock (this)
        {
            if (again is not null && again.Remove(hearer, out var times))
            {
                if (times > 1)
                    again.Add(hearer, times - 1);
            }
            else
                hearers.RemoveInLock(hearer);
            return hearers.Count == 0;
        }
    }

    void IFollowed.AddFollowersTo(Followers followers)
    {
        Several<IHears> now;
        lock (this)
            now = hearers.NowInLock();
        for (var i = 0; i < now.Count; ++i)
            followers.Add(now[i]);
    }

    void ILeaves.StopHearing() =>
        Listen(false);

    void Tell(object? sender, EventArgs e)
    {
        Several<IHears> now;
        lock (this)
            now = hearers.NowInLock();
        using var telling = Chain.Current.BeginTelling(Source is INotifyDictionaryChanged ? null : this);
        for (var i = 0; i < now.Count; ++i)
            now[i].Hear(sender, e);
    }
}

/// <summary>
/// Which event of an object is heard
/// </summary>
enum HearingKind
{
    Contents,
    Entries,
    Properties
}
