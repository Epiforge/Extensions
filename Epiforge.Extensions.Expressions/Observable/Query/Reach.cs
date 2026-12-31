namespace Epiforge.Extensions.Expressions.Observable.Query;

/// <summary>
/// The query which a reach belongs to
/// </summary>
interface IOwner<T>
{
    /// <summary>
    /// Notes that a lambda here is read again only when a query has taken the last of its steps
    /// </summary>
    void Await(ISteps steps);

    Gate Gate { get; }

    CollectionObserver Observer { get; }

    void Discard(object? made);

    void Hear(Placed<T> node);

    void HearAll();
}

/// <summary>
/// An object a lambda gets to and reads something else of, or one it has made
/// </summary>
/// <param name="Names">The properties it reads of it</param>
/// <param name="ReadsContents">Whether it looks into it as a collection</param>
/// <param name="CountsContents">Whether it counts how often what is in it changed, for what the lambda makes from it</param>
/// <param name="Inputs">How many things the lambda makes it from, or less than none if it only gets to it</param>
/// <param name="Of">The step whose object is to announce the names, if this only counts how often it does, or else less than none</param>
/// <param name="IsToBeDisposedOf">Whether what the lambda makes there may have to be disposed of</param>
/// <param name="Made">The steps at which the lambda makes something for what it makes there</param>
sealed record Step(string[] Names, bool ReadsContents, bool CountsContents, int Inputs, int Of, bool IsToBeDisposedOf, int[] Made)
{
    /// <summary>
    /// The steps at which the lambda makes something which may be in what this is made from
    /// </summary>
    internal int[] From { get; init; } = [];

    /// <summary>
    /// The steps which may be made from what is made here
    /// </summary>
    internal int[] GivenTo { get; init; } = [];

    /// <summary>
    /// Whether some part of the lambda reads it whose outcome isn't compared for all elements
    /// </summary>
    internal bool IsReadForEach { get; init; }

    /// <summary>
    /// Whether it is heard while the lambda doesn't get to it, for what the lambda made from what is in it or asked a getter of it for
    /// </summary>
    internal bool IsHeardMeanwhile { get; init; }
}

/// <summary>
/// Hears the objects a lambda gets to and holds those it made: for one element, or, without a node, for what the lambda captured
/// </summary>
/// <remarks>
/// The lambda itself shows each object to this just before it reads it, and asks for what it made before it makes it again.
/// What it didn't get to any more is let go of.
/// </remarks>
class Reach<T>(IOwner<T> owner, Step[] steps, Placed<T>? node) :
    IPassesOn,
    IHears,
    ILeaves
{
    /// <summary>
    /// How often anything changed which is counted
    /// </summary>
    static long changes;

    readonly Place[] places = new Place[steps.Length];

    /// <summary>
    /// Whether anything the lambda made was replaced or let go of since it was last begun
    /// </summary>
    internal bool HasReplaced =>
        Array.Exists(places, static place => place.IsReplaced);

    internal IOwner<T> Owner =>
        owner;

    struct Place
    {
        /// <summary>
        /// How often an object announced what a getter reads, or the number of the last change of what is in it; or, for one the lambda made, the highest number which was counted for it
        /// </summary>
        internal long Changes;

        internal object?[]? Inputs;

        /// <summary>
        /// Whether what the lambda made was given to something else it made, which may have changed it
        /// </summary>
        internal bool IsGiven;

        internal bool IsMade;

        /// <summary>
        /// Whether the lambda began to make it and hasn't done so yet
        /// </summary>
        internal bool IsBeingMade;

        /// <summary>
        /// Whether something the lambda made it from was let go of since
        /// </summary>
        internal bool IsOutdated;

        /// <summary>
        /// Whether what the lambda had made there was replaced or let go of in this reading
        /// </summary>
        internal bool IsReplaced;

        internal bool IsSeen;
        internal object? Object;
    }

    /// <summary>
    /// Another number after each time an object announced what a getter reads, or was not listened to, which has the lambda ask that getter again
    /// </summary>
    public long Announcements(int index)
    {
        ref var place = ref places[index];
        place.IsSeen = true;
        return place.Changes == 0 ? place.Changes = Next() : place.Changes;
    }

    internal void Begin()
    {
        for (var i = 0; i < places.Length; ++i)
            places[i].IsSeen = places[i].IsReplaced = false;
    }

    /// <summary>
    /// The number of an object which the lambda gets to at another step as well, or one which was never used, since nobody counted before
    /// </summary>
    long ChangesOf(int index, object? target)
    {
        if (target is null)
            return 0;
        for (var i = 0; i < steps.Length; ++i)
            if (i != index && steps[i].CountsContents && ReferenceEquals(places[i].Object, target))
                return places[i].Changes;
        return Next();
    }

    void Changed()
    {
        if (node is null)
            owner.HearAll();
        else
            owner.Hear(node);
    }

    /// <summary>
    /// Runs once the steps are taken, by when the gate was left again
    /// </summary>
    void ChangedInSteps()
    {
        using var change = owner.Gate.Enter(false);
        Changed();
    }

    /// <summary>
    /// Has the lambda read again, but not between the steps of one change
    /// </summary>
    /// <param name="sender">The query which changed, or <c>null</c> for anything else</param>
    void ChangedBy(ISteps? sender)
    {
        using var change = owner.Gate.Enter(sender is null);
        if (sender is { AreBeingTaken: true })
        {
            owner.Await(sender);
            sender.WhenTaken(ChangedInSteps);
        }
        else
            Changed();
    }

    void ContentsChanged(object? sender, NotifyCollectionChangedEventArgs e) =>
        ContentsChanged(sender, inSteps: sender as ISteps);

    /// <summary>
    /// Whether something changed since this was last asked which not only compared parts of the lambda read
    /// </summary>
    /// <param name="asksMethods">Whether the lambda gives anything to methods, which may read whatever they like of an object which announced that all of it changed, also where an element shows it</param>
    internal bool TakeWhetherMoreThanPartsChanged(bool asksMethods) =>
        (Interlocked.Exchange(ref isMoreThanPartsChanged, 0) != 0) | (Interlocked.Exchange(ref isAllOfOneChanged, 0) != 0 && asksMethods);

    volatile int isAllOfOneChanged;
    volatile int isMoreThanPartsChanged;

    /// <summary>
    /// Another number after each change of what is in the object at a step, which has the lambda make again what it makes from that, or none if that announces no such thing
    /// </summary>
    public long ContentsChanges(int index) =>
        places[index].Object is INotifyCollectionChanged or INotifyDictionaryChanged ? places[index].Changes : 0;

    /// <summary>
    /// Counts a change of what is in a collection and has the lambda read again
    /// </summary>
    void ContentsChanged(object? sender, ISteps? inSteps)
    {
        if (node is null && Array.Exists(steps, static step => step is { IsReadForEach: true, ReadsContents: true }))
            isMoreThanPartsChanged = 1;
        CountContents(sender);
        ChangedBy(inSteps);
    }

    /// <summary>
    /// Lets go of what the lambda didn't get to but for what it made, which stays in case it comes back and gives that the same, and the collections it made that from, whose changes are counted meanwhile, or, if it threw, only of what it was about to make, with what it gave to that. If it caught that, what it gave may be what it shows, and stays. What was made from something which is gone goes as well.
    /// </summary>
    internal void End(bool hasThrown)
    {
        for (var i = places.Length - 1; i >= 0; --i)
            if (places[i].IsBeingMade)
            {
                Outdate(i, hasThrown);
                LetGo(i);
                if (hasThrown)
                    foreach (var given in steps[i].From)
                    {
                        Outdate(given, true);
                        LetGo(given);
                    }
            }
            else if (!places[i].IsSeen && !hasThrown && steps[i] is { Inputs: < 0, IsHeardMeanwhile: false })
                LetGo(i);
        for (var i = 0; i < places.Length; ++i)
            if (places[i].IsOutdated)
            {
                Outdate(i, hasThrown);
                LetGo(i);
                i = -1;
            }
    }

    /// <summary>
    /// Notes that what the lambda made from something which is let go of goes as well, unless the lambda gets to it once more
    /// </summary>
    /// <param name="index">The step at which that was made</param>
    /// <param name="isSeenToo">Whether that goes for what the lambda got to in this reading</param>
    void Outdate(int index, bool isSeenToo)
    {
        foreach (var one in steps[index].GivenTo)
            if (isSeenToo || !places[one].IsSeen)
                places[one].IsOutdated = true;
    }

    /// <summary>
    /// Counts the element in as one which shows what was made for all, until it shows something else or leaves
    /// </summary>
    public object? Hold(int index, object? shown)
    {
        ref var place = ref places[index];
        place.IsSeen = true;
        place.IsOutdated = false;
        var held = (Shared)shown!;
        if (!ReferenceEquals(place.Object, held))
        {
            ++held.Holders;
            var before = place.Object;
            place.Object = held;
            place.IsReplaced = before is not null;
            if (before is not null)
                Outdate(index, true);
            LetGo(steps[index], before);
        }
        return held.Made;
    }

    /// <summary>
    /// Whether what the lambda made is still there, made from what it would be made from now
    /// </summary>
    public bool IsMade(int index)
    {
        if (places[index].IsMade)
        {
            places[index].IsOutdated = false;
            return places[index].IsSeen = true;
        }
        foreach (var one in steps[index].Made)
            places[one].IsGiven = true;
        places[index].IsBeingMade = true;
        return false;
    }

    /// <summary>
    /// Whether an object can stay or be made from what is there. What was given to the one before may have been changed by that, so it is made anew first.
    /// </summary>
    public bool IsSettled(int index)
    {
        var isSettled = true;
        if (!places[index].IsMade)
            foreach (var one in steps[index].Made)
                if (places[one].IsGiven)
                    isSettled = places[one].IsMade = places[one].IsGiven = false;
        return isSettled;
    }

    /// <summary>
    /// Takes note of one thing the lambda makes an object from
    /// </summary>
    /// <param name="index">The step</param>
    /// <param name="input">Which of those things it is</param>
    /// <param name="value">The thing</param>
    /// <param name="mayEnd">Whether it, or something it holds, may be disposed of by a query</param>
    public void From<TInput>(int index, int input, TInput value, bool mayEnd)
    {
        ref var place = ref places[index];
        var inputs = place.Inputs ??= new object?[steps[index].Inputs];
        if (inputs[input] is TInput before ? Alike.Stays(before, value, mayEnd) || before is Expression one && value is Expression other && AreAsWritten(one, other) : inputs[input] is null && value is null)
            return;
        inputs[input] = value;
        place.IsMade = false;
    }

    /// <summary>
    /// Whether two expressions say the same, and read nothing of which <see cref="UnsaidFinder" /> knows that it may have changed without a word since the first was written
    /// </summary>
    static bool AreAsWritten(Expression one, Expression other) =>
        ExpressionEqualityComparer.Default.Equals(one, other) && !UnsaidFinder.IsIn(other);

    /// <summary>
    /// Forgets that an object was made if what is in a collection changed since, which the lambda got to on the way to it
    /// </summary>
    /// <remarks>
    /// Numbers only go up, so a change is a later one if its number is higher than all which were counted for the object.
    /// </remarks>
    /// <param name="index">The step</param>
    /// <param name="change">The number of the last change, or zero if the lambda didn't get there</param>
    public void Count(int index, long change)
    {
        ref var place = ref places[index];
        if (change <= place.Changes)
            return;
        place.Changes = change;
        place.IsMade = false;
    }

    /// <summary>
    /// Takes note of a value of any type, where there may be no code for its own
    /// </summary>
    public void FromAny(int index, int input, object? value, bool mayEnd) =>
        From(index, input, value, mayEnd);

    internal void LetGo()
    {
        for (var i = places.Length - 1; i >= 0; --i)
            LetGo(i);
    }

    void LetGo(int index)
    {
        var let = places[index];
        places[index] = new() { IsReplaced = let.IsReplaced || let.Object is not null && steps[index].Inputs >= 0 };
        LetGo(steps[index], let.Object);
    }

    void LetGo(Step step, object? target)
    {
        if (step.Inputs < 0)
            Listen(step, target, false);
        else if (step.IsToBeDisposedOf)
            LetGo(owner, target);
    }

    /// <summary>
    /// Has one place or key less hold what a lambda made
    /// </summary>
    internal static void LetGo(IOwner<T> owner, object? made)
    {
        if (made is not Shared held)
            owner.Discard(made);
        else if (--held.Holders == 0)
            owner.Discard(held.Made);
        else if (held.Holders == 1)
            held.LetGo?.Invoke(held);
    }

    /// <summary>
    /// Lets go of what was made for all once no element shows it, if it is still what the next would show
    /// </summary>
    internal void LetGoOf(int index, Shared held)
    {
        if (ReferenceEquals(places[index].Object, held))
            LetGo(index);
    }

    void Listen(Step step, object? target, bool isBeginning)
    {
        if (isBeginning && target is ISteps read)
            owner.Observer.NoteReading(read.Observer);
        try
        {
            switch (target)
            {
                case INotifyCollectionChanged query and ISteps steps when step.ReadsContents:
                    if (isBeginning)
                    {
                        query.CollectionChanged += ContentsChanged;
                        steps.Reordered += Reordered;
                    }
                    else
                    {
                        query.CollectionChanged -= ContentsChanged;
                        steps.Reordered -= Reordered;
                    }
                    break;
                case INotifyDictionaryChanged when step.ReadsContents:
                    Listen(target, HearingKind.Entries, isBeginning);
                    break;
                case INotifyCollectionChanged when step.ReadsContents:
                    Listen(target, HearingKind.Contents, isBeginning);
                    break;
            }
            if (step.Names.Length > 0 && target is INotifyPropertyChanged notifier && !AreAnnouncedWithContents(step.Names, target))
            {
                if (target is not ISteps)
                    Listen(target, HearingKind.Properties, isBeginning);
                else if (isBeginning)
                    notifier.PropertyChanged += QueryPropertyChanged;
                else
                    notifier.PropertyChanged -= QueryPropertyChanged;
            }
        }
        catch (Exception ex)
        {
            owner.Observer.Report(ex, ObserverFaultKind.EventAccessor, target);
        }
    }

    static bool AreAnnouncedWithContents(string[] names, object target)
    {
        foreach (var name in names)
            if (!Contents.AreAnnouncedWith(name, target))
                return false;
        return true;
    }

    void Listen(object target, HearingKind kind, bool isBeginning)
    {
        if (isBeginning)
            owner.Observer.Hearings.Begin(this, target, kind);
        else
            owner.Observer.Hearings.End(this, target, kind);
    }

    /// <summary>
    /// Has a key hold all that the last reading made as well, since its element may be gone before it
    /// </summary>
    internal Shared[] Pass()
    {
        var passed = new List<Shared>();
        for (var i = 0; i < steps.Length; ++i)
            if (places[i] is { IsSeen: true, Object: GraphObservation<T> observation })
                observation.Pass(passed);
            else if (steps[i].Inputs >= 0 && places[i] is { IsSeen: true, Object: var made })
            {
                if (made is IDisposable or IAsyncDisposable)
                    places[i].Object = made = new Shared(made, null);
                if (made is not Shared held)
                    continue;
                ++held.Holders;
                passed.Add(held);
            }
        return [.. passed];
    }

    /// <summary>
    /// What a place shows, which stands in a <see cref="Shared"/> once a key holds it too; one for all elements is handed on with its own
    /// </summary>
    static object? Thing(object? held) =>
        held is Shared { LetGo: null } passed ? passed.Made : held;

    /// <summary>
    /// Yields what the lambda made before
    /// </summary>
    public object? Made(int index) =>
        Thing(places[index].Object);

    /// <summary>
    /// Keeps what the lambda has just made, and lets go of what it replaces, or of itself if it equals that, which then stays
    /// </summary>
    /// <param name="index">The step</param>
    /// <param name="made">What was made</param>
    /// <param name="isForAll">Whether each element which shows it is counted</param>
    public object? Make(int index, object? made, bool isForAll)
    {
        ref var place = ref places[index];
        var before = place.Object;
        if (!isForAll && before is not null && IsEqualTo(steps[index], Thing(before), made))
        {
            LetGo(steps[index], made);
            made = Thing(before);
            before = null;
        }
        else
            place.Object = made = isForAll ? new Shared(made, held => LetGoOf(index, held)) : made;
        place.IsBeingMade = place.IsGiven = place.IsOutdated = false;
        place.IsMade = place.IsSeen = true;
        place.IsReplaced |= before is not null;
        if (before is not null)
            Outdate(index, true);
        LetGo(steps[index], before);
        return made;
    }

    /// <summary>
    /// Whether what was made equals what is there, or lets go of it if that can't be told
    /// </summary>
    bool IsEqualTo(Step step, object? before, object? made)
    {
        try
        {
            return Equals(before, made);
        }
        catch
        {
            LetGo(step, made);
            throw;
        }
    }

    /// <summary>
    /// Counts what was announced for the getters which read it: for those of the sender, or for all if none knows who that is
    /// </summary>
    void Count(object? sender, string? propertyName)
    {
        bool reads(int index) =>
            steps[index].Of >= 0 && (string.IsNullOrEmpty(propertyName) || Array.IndexOf(steps[index].Names, propertyName) >= 0);
        var isKnown = IsShown(sender);
        for (var i = 0; i < steps.Length; ++i)
            if (reads(i) && (!isKnown || ReferenceEquals(places[steps[i].Of].Object, sender)))
                places[i].Changes = Next();
    }

    /// <summary>
    /// The same for a change of what is in a collection
    /// </summary>
    void CountContents(object? sender)
    {
        var isKnown = IsShown(sender);
        var change = 0L;
        for (var i = 0; i < steps.Length; ++i)
            if (steps[i].CountsContents && places[i].Object is { } target && (!isKnown || ReferenceEquals(target, sender)))
                places[i].Changes = change = change == 0 ? Next() : change;
    }

    /// <summary>
    /// Whether the lambda gets to an object, so that what this announces is of nobody else
    /// </summary>
    bool IsShown(object? target)
    {
        for (var i = 0; target is not null && i < steps.Length; ++i)
            if (steps[i].Inputs < 0 && steps[i].Of < 0 && ReferenceEquals(places[i].Object, target))
                return true;
        return false;
    }

    bool IsRead(object? sender, string? propertyName, out bool isCounted)
    {
        isCounted = false;
        if (Contents.AreAnnouncedWith(propertyName, sender))
            return false;
        var isOfAll = string.IsNullOrEmpty(propertyName);
        var isRead = isOfAll;
        if (isOfAll && node is null)
            isAllOfOneChanged = 1;
        foreach (var step in steps)
            if (isOfAll || Array.IndexOf(step.Names, propertyName) >= 0)
            {
                isRead = true;
                isCounted = isCounted || step.Of >= 0;
                if (node is null && step.IsReadForEach)
                    isMoreThanPartsChanged = 1;
            }
        return isRead;
    }

    static long Next() =>
        Interlocked.Increment(ref changes);

    void PropertyChanged(object? sender, string? propertyName, ISteps? inSteps)
    {
        if (!IsRead(sender, propertyName, out var isCounted))
            return;
        if (isCounted)
            Count(sender, propertyName);
        ChangedBy(inSteps);
    }

    void QueryPropertyChanged(object? sender, PropertyChangedEventArgs e) =>
        PropertyChanged(sender, e.PropertyName, inSteps: sender as ISteps);

    void IHears.Hear(object? sender, EventArgs e)
    {
        if (e is PropertyChangedEventArgs { PropertyName: var propertyName })
            PropertyChanged(sender, propertyName, inSteps: null);
        else
            ContentsChanged(sender, inSteps: places is [{ Object: IEvaluationAnnouncer }] ? sender as ISteps : null);
    }

    void IFollowed.AddFollowersTo(Followers followers) =>
        followers.Add(owner);

    ILeaves? ILeaves.NextToLeave { get; set; }

    void ILeaves.StopHearing() =>
        LetGo();

    void Reordered(object? sender, EventArgs e) =>
        ContentsChanged(sender, inSteps: sender as ISteps);

    /// <summary>
    /// The same for the element itself, for which there may be nothing to hear
    /// </summary>
    public static object? See(Reach<T>? own, int index, object? element) =>
        own is null ? element : own.See(index, element);

    /// <summary>
    /// Takes note of the object at a step of the lambda
    /// </summary>
    public object? See(int index, object? target)
    {
        ref var place = ref places[index];
        place.IsSeen = true;
        var before = place.Object;
        if (ReferenceEquals(before, target))
            return target;
        place.Object = target;
        if (steps[index].CountsContents)
            place.Changes = ChangesOf(index, target);
        Listen(steps[index], before, false);
        Listen(steps[index], target, true);
        return target;
    }
}

/// <summary>
/// Something a lambda made which more than one place or key holds, with how many do: a query for all elements, which counts one more while it is what the next would show, or what was made for a key
/// </summary>
/// <param name="made">What the lambda made</param>
/// <param name="letGo">Runs once a single one is left, or null for what was made for a key</param>
sealed class Shared(object? made, Action<Shared>? letGo)
{
    internal int Holders = 1;

    internal object? Made =>
        made;

    internal Action<Shared>? LetGo =>
        letGo;
}
