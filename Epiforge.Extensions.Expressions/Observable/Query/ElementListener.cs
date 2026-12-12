namespace Epiforge.Extensions.Expressions.Observable.Query;

/// <summary>
/// A listener of a query which observes its elements itself, as its observer knows it so as to give it a change it would otherwise not hear because a handler of another query threw as that query heard it
/// </summary>
interface IElementListener
{
    /// <summary>
    /// Hears a change an element announced again, as the listener hears one, except that a change of an object which is not an element of the owning query is let go of
    /// </summary>
    void HearAgain(object sender, PropertyChangedEventArgs e);
}

/// <summary>
/// What a query does when something its <see cref="ElementListener{TElement, TResult}"/> listens to changed, each called on the thread which raised the change, with none of the query's locks held
/// </summary>
interface IElementListenerOwner
{
    /// <summary>
    /// An element announced a change of a member the lambda reads; <paramref name="wanted"/> is what <see cref="ElementListener{TElement, TResult}.Heeds(object, long)"/> asks of each of the element's units. Yields <c>false</c> only where the query, not yet released, finds no element which is that object, among those it holds and those which have left it but which it could not stop listening to
    /// </summary>
    bool ElementChanged(object element, long wanted);

    /// <summary>
    /// An object which is not one of the query's elements announced a change of a member the lambda reads, as an element does which hands its handlers to another object that raises <see cref="INotifyPropertyChanged.PropertyChanged"/> with itself as the sender: the query cannot tell which element changed, so it evaluates every one again, and it warns its observer's logger the first time
    /// </summary>
    void ChangedByAnotherSender(object sender);

    /// <summary>
    /// Listening to an element succeeded after having thrown, so that every unit of it is to be evaluated again as a change of every member it has would have it evaluated, a change made while nothing listened having been announced to no one
    /// </summary>
    void ElementReheard(object element) =>
        ElementChanged(element, -1);

    /// <summary>
    /// A unit has come to be observed apart, with the owning query's lock held
    /// </summary>
    void ListenedApart(object unit)
    {
    }

    /// <summary>
    /// Takes a change of an element at once on the calling thread, where the query can with none of its locks, yielding whether it did
    /// </summary>
    bool TakenAtOnce(object element) =>
        false;

    /// <summary>
    /// Takes a change of an element at once as <see cref="TakenAtOnce(object)"/> does, where what each occurrence heeds is kept in its word; <paramref name="wanted"/> is what the change asks of it
    /// </summary>
    bool TakenAtOnce(object element, long wanted) =>
        false;

    /// <summary>
    /// Leaves a unit which the calling thread claimed to the thread which holds every unit for a change of what the lambda shares, letting the claim go, yielding whether it did, which it does not once that thread holds them no longer
    /// </summary>
    bool LeftToHolderOfAll(object unit) =>
        false;

    /// <summary>
    /// A subexpression which reads nothing of an element changed, once the propagation of that change has ended
    /// </summary>
    void SharedChanged();

    /// <summary>
    /// What one of the query's evaluations of the lambda, observed apart, evaluates to changed
    /// </summary>
    void UnitChanged(object unit);
}

/// <summary>
/// What ties an evaluation a thread is making for an element listener to the others under way on that thread, whatever the element and result types of the listener each is for
/// </summary>
abstract class ElementTaking
{
    /// <summary>
    /// The unit this taking is evaluating for on its thread, while it is, by which a change that evaluation causes of a unit any evaluation under way on the same thread holds is told apart from one made by another thread
    /// </summary>
    internal object? EvaluatingUnit;
    /// <summary>
    /// The evaluation under way on this thread when this one began, of any element listener
    /// </summary>
    internal ElementTaking? Outer;
    internal object? Owner;
}

/// <summary>
/// Where a test may act within a commit, which nothing but a test sets
/// </summary>
static class ElementListenerSeams
{
    /// <summary>
    /// Done with the element of a place committed by its hold alone, once its membership is taken and before it is let go
    /// </summary>
    internal static Action<object?>? CommittedByHold = null;
}

/// <summary>
/// What each thread keeps of the element listeners at work on it, kept apart from the listeners' own type, which is generic, so that reaching it is not a matter of the listener's type arguments
/// </summary>
static class ElementListenerThread
{
    /// <summary>
    /// The listener which is making an observation announce and reading it on this thread, so that the announcement is not taken as a change of its own
    /// </summary>
    [ThreadStatic]
    internal static object? Announcing;
    /// <summary>
    /// The innermost evaluation for a change under way on this thread, by any element listener, the others under way reached through <see cref="ElementTaking.Outer"/>, so that a change any of them causes of a unit one of them is evaluating for is told apart from one made by another thread
    /// </summary>
    [ThreadStatic]
    internal static ElementTaking? Evaluating;
}

/// <summary>
/// Evaluates a lambda for the elements of a query without an observation of each: it listens to each element's own property changes, observes once what reads nothing of the element, and gives an ordinary observation only to an evaluation which could not otherwise be what an observation of its own would make it
/// </summary>
/// <remarks>
/// <para>A unit is whatever the owning query keeps one evaluation of the lambda for: one occurrence of an element, or an element. An evaluation is observed apart, by an observation of its own, where it reached something which is neither of the element nor shared, where the element is itself a collection or a dictionary the lambda watches, or where a value the lambda reads which nothing announces a change to is no longer what it was when the evaluations sharing the states began, since an observation resolves such values as it is built. A unit of an element another unit of which is observed apart already arrives observed apart too, and so is one evaluated for a change while an earlier unit of its element is observed apart, so that every unit of the element after one observed apart is taken by its observation, and the units are taken in the order they arrived.</para>
/// <para>The evaluations made as elements arrive are made with the owning query's lock held, as it builds an observation with its lock held, and with a state of their own. The evaluations made as elements and what is shared change are made with no lock held, on the thread which raised the change and with a state that thread holds for as long as it is evaluating, so that no change waits on a lock while an element is being read and two threads changing two elements do not wait on each other. Only a change of a unit which another change of that same unit is being evaluated for, or held by a thread taking a change of what the lambda shares for many units at once, is left to that thread, which evaluates again before it lets the unit go, as an observation does.</para>
/// </remarks>
sealed class ElementListener<TElement, TResult>(CollectionObserver collectionObserver, ExpressionObserver expressionObserver, Expression<Func<TElement, TResult>> lambda, DirectEvaluator<TElement, TResult> evaluator, IElementListenerOwner owner) :
    IElementListener,
    IEvaluationAnnouncer,
    IObservableExpressionDependent
{
    /// <summary>
    /// What an evaluation made for a change carries from before it to after it
    /// </summary>
    internal struct Change
    {
        const long besideApart = long.MinValue;

        internal IObservableExpression<TElement, TResult>? Apart;
        internal IObservableExpression<TElement, TResult>? Built;
        long reached;

        /// <summary>
        /// Whether the unit is to be evaluated beside apart, by an observation built for it rather than directly, because an earlier unit of its element is observed apart; kept in the sign bit of what <see cref="Reached"/> keeps, which no operand's bit is, so that a change stays three words wide
        /// </summary>
        internal bool BesideApart
        {
            readonly get => reached < 0;
            set => reached = value ? reached | besideApart : reached & ~besideApart;
        }

        /// <summary>
        /// The operands not always evaluated which the evaluation entered, one bit each, never the sign bit, which is dropped from whatever is given
        /// </summary>
        internal long Reached
        {
            readonly get => reached & ~besideApart;
            set => reached = value & ~besideApart | reached & besideApart;
        }
    }

    sealed class ApartHandler(ElementListener<TElement, TResult> listener, object unit)
    {
        internal void Changed(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(IObservableExpression<,>.Evaluation) && !ReferenceEquals(ElementListenerThread.Announcing, listener))
                listener.Enter(unitChanged, unit, always);
        }
    }

    /// <summary>
    /// What a thread evaluating for a change holds while it does: a state to evaluate with, and whether ending an evaluation asked for another, which only that thread touches
    /// </summary>
    internal sealed class Taking :
        ElementTaking
    {
        /// <summary>
        /// Whether the evaluation under way asked for another from within itself, on this thread, as an element announcing as it is read does
        /// </summary>
        internal bool AskedByItself;
        internal object?[]? Based;
        /// <summary>
        /// Whether the thread holding this is taking a change of what the lambda shares with it, holding one unit after another, in which case it keeps this as it lets each unit go
        /// </summary>
        internal bool InRun;
        internal int Repeats;
        internal bool Requested;
        /// <summary>
        /// How many evaluations in a row since the unit was claimed were asked for again from within themselves and by nothing else
        /// </summary>
        internal int RoundsAskedByItself;
        internal object?[]? State;
    }

    const long always = -1;
    /// <summary>
    /// The bit of a unit's claim word by which a change the thread holding the unit by its own number raised itself, from within its evaluation, is noted for it
    /// </summary>
    const long askedByItselfByThread = 1L << 34;
    /// <summary>
    /// The bit of a unit's claim word which marks the unit as held by the thread whose number lies above the two lowest bits, which evaluates with nothing taken to hold the unit with
    /// </summary>
    const long heldByThread = long.MinValue;
    const long threadOfHolder = (long)uint.MaxValue << threadShift;
    const int threadShift = 2;
    const int elementChanged = 0;
    const int elementReheard = 3;
    /// <summary>
    /// Where the bits of a unit's word begin which the owning query marks while it takes changes at once, which the marks of the operands a unit's last evaluation entered must stay below for such a taking to read them
    /// </summary>
    const int ownersBits = 60;
    /// <summary>
    /// Where the marks of the operands a unit's last evaluation entered begin in the unit's own word, above the two bits by which it is claimed
    /// </summary>
    const int reachedShift = 2;
    /// <summary>
    /// How many operands not always evaluated a unit's own word has room for the marks of, between the two bits by which it is claimed and the two highest, which are the owning query's
    /// </summary>
    const int wordCapacity = 60;
    /// <summary>
    /// A change an element's handler heard, whose sender is to be found among the owning query's elements, and is not one of them where an element hands its handlers to another object
    /// </summary>
    const int senderChanged = 4;
    const int sharedChanged = 2;
    const int unitChanged = 1;

    static readonly bool isValueType = typeof(TElement).IsValueType;

    /// <summary>
    /// The bit of an operand not always evaluated, by its index, folded below the sign bit where there are more than sixty-three, the sign bit being what a change keeps for itself; operands which share a bit are each heeded where either is
    /// </summary>
    static long GroupBit(int group) =>
        1L << group % 63;

    static bool[] GroupsReachingBeyond(DirectEvaluator evaluator)
    {
        var groups = new bool[evaluator.DeferredGroupCount];
        var sites = evaluator.Sites!;
        for (var i = 0; i < sites.Length; ++i)
            if (!sites[i].IsOfArgumentAlone && sites[i].DeferredGroup > 0 && sites[i].DeferredGroup <= groups.Length)
                groups[sites[i].DeferredGroup - 1] = true;
        return groups;
    }

    /// <summary>
    /// Determines whether the lambda reads a member of its argument inside an operand which is not always evaluated, in which case a change of that member is heeded for a unit only where the last evaluation for the unit entered the operand, as an observation heeds it
    /// </summary>
    static bool ReadsWithinAnOperandNotAlwaysEvaluated(DirectEvaluator evaluator)
    {
        var sites = evaluator.Sites!;
        for (var i = 0; i < sites.Length; ++i)
            if (sites[i].IsMemberOfArgument && sites[i].DeferredGroup != 0)
                return true;
        return false;
    }

    static long[] GroupsReading(DirectEvaluator evaluator, string?[] names)
    {
        var sites = evaluator.Sites!;
        var groups = new long[names.Length];
        for (var i = 0; i < sites.Length; ++i)
            if (sites[i].IsMemberOfArgument)
                groups[Array.IndexOf(names, sites[i].PropertyName)] |= sites[i].DeferredGroup == 0 ? always : GroupBit(sites[i].DeferredGroup - 1);
        return groups;
    }

    static string?[] NamesRead(DirectEvaluator evaluator)
    {
        var sites = evaluator.Sites!;
        var names = new List<string?>(sites.Length);
        for (var i = 0; i < sites.Length; ++i)
            if (sites[i].IsMemberOfArgument && !names.Contains(sites[i].PropertyName))
                names.Add(sites[i].PropertyName);
        return [.. names];
    }

    static bool ReachesBeyond(DirectEvaluator evaluator)
    {
        if (evaluator.LinkCount != 0)
            return true;
        var sites = evaluator.Sites!;
        for (var i = 0; i < sites.Length; ++i)
            if (!sites[i].IsOfArgumentAlone)
                return true;
        return false;
    }

    static DirectSubscriptionSite[] SitesOfArgumentItself(DirectEvaluator evaluator)
    {
        var found = new List<DirectSubscriptionSite>();
        var sites = evaluator.Sites!;
        for (var i = 0; i < sites.Length; ++i)
            if (sites[i].IsArgumentAsCollection)
                found.Add(sites[i]);
        return [.. found];
    }

    /// <summary>
    /// The observation and its handler of each unit observed apart, made with the first of them
    /// </summary>
    Dictionary<object, (IObservableExpression<TElement, TResult> Observation, PropertyChangedEventHandler Handler)>? apart;
    long arrivals;
    /// <summary>
    /// The state the lambda is evaluated with as elements arrive, which only a thread holding the owning query's lock touches; an arrival within the evaluation of another is evaluated with one of <see cref="deeperArrivalStates"/>
    /// </summary>
    readonly object?[] arrivalState = evaluator.CreateState();
    /// <summary>
    /// The values the lambda reads which nothing announces a change to, as they were when the evaluations sharing the states began, replaced as a whole whenever none shares them and they are found to have moved
    /// </summary>
    object?[] based = [];
    /// <summary>
    /// How many arrivals the thread named by <see cref="arrivingThread"/> is within
    /// </summary>
    int arrivingDepth;
    /// <summary>
    /// The thread which is taking arrivals for the owning query, whose own changes meanwhile are left until it has finished
    /// </summary>
    int arrivingThread;
    readonly bool canReachBeyond = ReachesBeyond(evaluator);
    /// <summary>
    /// The states arrivals are evaluated with within the evaluation of another arrival, one to each depth past the first, made when that depth is first reached
    /// </summary>
    object?[]?[]? deeperArrivalStates;
    PropertyChangedEventHandler? elementPropertyChangedHandler;
    /// <summary>
    /// How many evaluations of arrivals the thread holding the owning query's lock is within, as where a getter one reads adds to the source
    /// </summary>
    int evaluatingArrivals;
    /// <summary>
    /// Whether this listener's observer knows it, as it does once it has listened to an element, so as to give it a change a handler of another query kept it from hearing
    /// </summary>
    bool heardPastThrow;
    /// <summary>
    /// The thread which holds every unit for a change of what the lambda shares, or nothing, and how many such changes it is within, which only that thread touches
    /// </summary>
    int holderOfAll;
    int holdsOfAll;
    int holdsByThread;
    int holdsWithMarks;
    readonly bool[] groupsReachingBeyond = GroupsReachingBeyond(evaluator);
    /// <summary>
    /// The changes the thread taking arrivals raised itself meanwhile, in the order it raised them
    /// </summary>
    List<(int Kind, object? Target, long Wanted)>? left;
    readonly string?[] namesRead = NamesRead(evaluator);
    /// <summary>
    /// For each name in <see cref="namesRead"/>, the operands not always evaluated within which the member is read, or <see cref="always"/> where it is read outside every one
    /// </summary>
    readonly long[] groupsReading = GroupsReading(evaluator, NamesRead(evaluator));
    bool prepared;
    /// <summary>
    /// The marks of every operand not always evaluated, as they lie in a unit's own word before they are shifted to their place in it, or nothing where the lambda has more such operands than a word has room for
    /// </summary>
    readonly long groupsInWord = evaluator.DeferredGroupCount <= wordCapacity ? (1L << evaluator.DeferredGroupCount) - 1 : 0;
    /// <summary>
    /// The operands not always evaluated which the last evaluation for each unit sharing the states entered, kept only where a member of the element is read within one and the unit has no word of its own with room for them, which only a thread holding the owning query's lock touches
    /// </summary>
    Dictionary<object, long>? reached;
    readonly bool recordsReached = ReadsWithinAnOperandNotAlwaysEvaluated(evaluator);
    bool reevaluationPending;
    int released;
    /// <summary>
    /// How many units share the states, rather than being observed apart
    /// </summary>
    int sharing;
    readonly DirectSubscriptionSite[] sitesOfArgumentItself = SitesOfArgumentItself(evaluator);
    /// <summary>
    /// What threads evaluating for changes held and let go of, each keeping its state for the next, taken and given back by exchange so that no thread waits for another; made with the listener, so that every one given back is where <see cref="Release"/> looks
    /// </summary>
    readonly Taking?[] spares = new Taking?[Math.Min(Environment.ProcessorCount, 8)];
    /// <summary>
    /// Whether a unit has been claimed with the owning query's lock held, which is when <see cref="spareWithAccess"/> comes to be kept
    /// </summary>
    bool claimsWithAccess;
    /// <summary>
    /// Whether the lambda shares nothing, so that what a thread held for an evaluation holds nothing to let go of and losing it loses nothing
    /// </summary>
    readonly bool sharesNothing = evaluator.Shared.Length == 0;
    /// <summary>
    /// What a thread evaluating for a change held and let go of, kept for the next claim made with the owning query's lock held, where the lambda shares nothing: only a thread holding that lock takes it, so it is taken by reading and clearing it, and it is given back by a write with no lock held, by which at worst one is lost to the other
    /// </summary>
    Taking? spareWithAccess;

    void AcquireShared(object?[] state, bool subscribing)
    {
        var shared = evaluator.Shared;
        for (var i = 0; i < shared.Length; ++i)
        {
            var slot = shared[i].Slot;
            var acquired = shared[i].Acquire(state);
            state[slot] = acquired;
            if (subscribing && acquired.CanChange)
                state[slot + 1] = acquired.SubscribeDependent(this);
        }
    }

    /// <summary>
    /// Lets go of an observation built for a change which was not taken after all
    /// </summary>
    internal static void Discard(ref Change change)
    {
        change.Built?.Dispose();
        change = default;
    }

    /// <summary>
    /// Makes an observation announce what it evaluates to now, if it has yet to, and reads what it announced, so that an evaluation observed apart is taken in its turn among those which are not, and is never taken as something its observation did not go on to announce
    /// </summary>
    internal TResult Announced(IObservableExpression<TElement, TResult> observation, out Exception? fault)
    {
        if (observation is IEvaluationAnnouncer announcer)
        {
            var outer = ElementListenerThread.Announcing;
            ElementListenerThread.Announcing = this;
            try
            {
                announcer.RaisePendingNotification();
            }
            finally
            {
                ElementListenerThread.Announcing = outer;
            }
        }
        var (observedFault, result) = observation.Evaluation;
        fault = observedFault;
        return result;
    }

    /// <summary>
    /// Determines whether the values the lambda reads which nothing announces a change to are still what the states were made with, which a reference is where it is the same object and anything else where it is equal, as the observations of a shared subexpression are told apart by what they were made with
    /// </summary>
    bool BaseHolds()
    {
        var fixedSubexpressions = evaluator.FixedSubexpressions;
        var values = based;
        for (var i = 0; i < fixedSubexpressions.Length; ++i)
        {
            object? fresh;
            try
            {
                fresh = DirectObservableExpression.Resolve(fixedSubexpressions[i], null);
            }
            catch (Exception)
            {
                return false;
            }
            if (!(fresh is ValueType || values[i] is ValueType ? Equals(fresh, values[i]) : ReferenceEquals(fresh, values[i])))
                return false;
        }
        return true;
    }

    /// <summary>
    /// Begins the taking of arrivals by the calling thread, with the owning query's lock held; until it ends, a change this thread raises itself, as an element may from within its own first read, is left to be taken once the arrivals have been, since the unit it is of may have no place yet
    /// </summary>
    internal void BeginArrival()
    {
        ++arrivingDepth;
        Volatile.Write(ref arrivingThread, Environment.CurrentManagedThreadId);
    }

    /// <summary>
    /// Begins an evaluation for a change of a unit, with the owning query's lock held
    /// </summary>
    internal Change Begin(object unit) =>
        new() { Apart = apart is { } observed && observed.TryGetValue(unit, out var one) ? one.Observation : null };

    void IEvaluationAnnouncer.ClearPendingNotification() =>
        Volatile.Write(ref reevaluationPending, false);

    /// <summary>
    /// Claims a unit for the calling thread to evaluate for a change of the specified key, by the unit's claim word, yielding what it holds meanwhile, or leaves the change to the thread which holds the unit already, which will evaluate again before it lets go
    /// </summary>
    /// <remarks>
    /// Each key has two bits of the word: the lower is set while a thread holds the unit for that key, and the upper while another change of it has been asked for. A change left to the thread holding the unit always sets the upper bit by an exchange, though it is set already, so that the member's change this thread made comes before that thread's taking up of the request, and is read by the evaluation which follows
    /// </remarks>
    internal bool Claim(ref long word, int key, object unit, [NotNullWhen(true)] out Taking? taking) =>
        Claim(ref word, key, unit, false, out taking);

    /// <summary>
    /// Claims a unit as <see cref="Claim(ref long, int, object, out Taking?)"/> does, with the owning query's lock held, so that what it holds meanwhile can be the one kept for such claims where the lambda shares nothing
    /// </summary>
    internal bool ClaimWithAccess(ref long word, int key, object unit, [NotNullWhen(true)] out Taking? taking) =>
        Claim(ref word, key, unit, true, out taking);

    bool Claim(ref long word, int key, object unit, bool withAccess, [NotNullWhen(true)] out Taking? taking)
    {
        taking = null;
        if (!Hold(ref word, key, unit))
            return false;
        taking = (withAccess ? TakeSpareWithAccess() : null) ?? TakeSpare() ?? new();
        taking.AskedByItself = false;
        taking.Repeats = 0;
        taking.Requested = false;
        taking.RoundsAskedByItself = 0;
        return true;
    }

    /// <summary>
    /// Keeps what a thread took to evaluate with for the next, or lets go of what its state shares, where the thread is done with it and holds no unit with it
    /// </summary>
    internal void GiveBackTaking(Taking taking) =>
        GiveBack(taking);

    /// <summary>
    /// Determines whether another change of a unit was asked for while the calling thread holds it for the first key
    /// </summary>
    internal static bool IsRequested(ref long word) =>
        (Volatile.Read(ref word) & 2) != 0;

    /// <summary>
    /// Takes up another change of a unit asked for while the calling thread holds it for the first key, clearing the request, for the thread to evaluate the unit again after it
    /// </summary>
    internal static void TakeRequest(ref long word)
    {
        long current;
        do
            current = Volatile.Read(ref word);
        while (Interlocked.CompareExchange(ref word, current & ~2L, current) != current);
    }

    /// <summary>
    /// Yields what a unit held in a run of a change of what the lambda shares is held with from then on, as any other is; where its evaluation in the run asked for another from within itself, that evaluation is counted toward the limit of rounds asked for so, as pending where it is handed on to be taken and as a round already made where the unit is to be evaluated again
    /// </summary>
    internal Taking TakingForRun(bool askedByItself, bool handedOn)
    {
        var taking = TakeSpare() ?? new();
        taking.AskedByItself = askedByItself && handedOn;
        taking.Repeats = 0;
        taking.Requested = false;
        taking.RoundsAskedByItself = askedByItself && !handedOn ? 1 : 0;
        return taking;
    }

    /// <summary>
    /// Begins the taking of a change of what the lambda shares, for which the calling thread holds one unit after another with <see cref="Hold"/> and evaluates for each with the one state this yields, which it keeps as it lets each go and gives back with <see cref="EndRun"/>
    /// </summary>
    internal Taking BeginRun()
    {
        var taking = TakeSpare() ?? new();
        taking.AskedByItself = false;
        taking.InRun = true;
        taking.Repeats = 0;
        taking.Requested = false;
        taking.RoundsAskedByItself = 0;
        return taking;
    }

    /// <summary>
    /// Gives back what <see cref="BeginRun"/> yielded, once the calling thread holds no unit with it
    /// </summary>
    internal void EndRun(Taking taking)
    {
        taking.InRun = false;
        GiveBack(taking);
    }

    /// <summary>
    /// Holds a unit for the calling thread for a change of the specified key, by the unit's claim word, or leaves the change to the thread which holds the unit already, which will evaluate again before it lets go; nothing is taken to hold it with, which is the caller's to have. Having claimed the word, a thread reads whether another holds every unit for a change of what the lambda shares, and if so leaves the unit to that thread, which takes it once it holds them no longer
    /// </summary>
    internal bool Hold(ref long word, int key, object unit)
    {
        if (Volatile.Read(ref released) != 0)
            return false;
        var held = 1L << 2 * key;
        var requested = held << 1;
        while (true)
        {
            var current = Volatile.Read(ref word);
            if ((current & held) == 0)
            {
                if (Interlocked.CompareExchange(ref word, current | held, current) == current)
                {
                    var holder = Volatile.Read(ref holderOfAll);
                    return holder == 0 || key != 0 || holder == Environment.CurrentManagedThreadId || !owner.LeftToHolderOfAll(unit);
                }
            }
            else if (EvaluatingOnThisThread(unit) is { } holding)
            {
                holding.AskedByItself = true;
                return false;
            }
            else if (HoldsWithMarks && ElementInside.OfThread is var inside && ReferenceEquals(inside.Unit, unit))
            {
                inside.Asked = true;
                return false;
            }
            else if (HoldsByThread && current < 0 && (int)(current >> threadShift) == Environment.CurrentManagedThreadId)
            {
                if (Interlocked.CompareExchange(ref word, current | askedByItselfByThread, current) == current)
                    return false;
            }
            else if (Interlocked.CompareExchange(ref word, current | requested, current) == current)
                return false;
        }
    }

    /// <summary>
    /// Determines whether a unit is observed apart, with the owning query's lock held
    /// </summary>
    internal bool IsObservedApart(object unit) =>
        apart is { } observed && observed.ContainsKey(unit);

    /// <summary>
    /// Gets whether any unit is observed apart, with the owning query's lock held
    /// </summary>
    internal bool ObservesAnyApart =>
        apart is { Count: > 0 };

    /// <summary>
    /// Has a thread which has let a unit go keep what it held it with for the next, where it is taking a change of what the lambda shares, or give it back
    /// </summary>
    void LetGo(Taking taking)
    {
        if (!taking.InRun)
        {
            GiveBack(taking);
            return;
        }
        taking.AskedByItself = false;
        taking.Repeats = 0;
        taking.Requested = false;
        taking.RoundsAskedByItself = 0;
    }

    void Dispatch(int kind, object? target, long wanted)
    {
        switch (kind)
        {
            case elementChanged:
                owner.ElementChanged(target!, wanted);
                break;
            case senderChanged:
                if (!owner.ElementChanged(target!, wanted))
                    owner.ChangedByAnotherSender(target!);
                break;
            case unitChanged:
                owner.UnitChanged(target!);
                break;
            case elementReheard:
                owner.ElementReheard(target!);
                break;
            default:
                owner.SharedChanged();
                break;
        }
    }

    /// <remarks>
    /// Where what this does for a change of an element throws, its observer gives the change to what the exception keeps the element from calling, at once where this thread holds no query's change lock and is neither letting go of a query nor finding an ordering's rank query, and otherwise once it is not, since giving it enters every query of the observer and a thread holding one query's lock is not to wait on another's; the exception is rethrown at once. A change raised with no sender is not given, and where an element's or a result's own equality, hash code or comparison raises a change as a query compares it, the change may be given while that query's lock is held
    /// </remarks>
    void ElementPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        var wanted = Wanted(e.PropertyName);
        if (wanted == 0)
            return;
        try
        {
            if (sender is null)
                Enter(sharedChanged, null, always);
            else if (Volatile.Read(ref arrivingThread) != 0 || !(HoldsByThread ? owner.TakenAtOnce(sender) : HoldsWithMarks && owner.TakenAtOnce(sender, wanted)))
                Enter(senderChanged, sender, wanted);
        }
        catch when (sender is not null)
        {
            HearPastThrowOnceQueryLocksReleased(sender, e);
            throw;
        }
    }

    /// <summary>
    /// Has this listener's observer give a change this listener heard, which a handler of its query threw for, to what the exception keeps the element from calling, once this thread holds no query's lock counted as one; kept apart from <see cref="ElementPropertyChanged"/> so that what the action captures is allocated only where a handler throws
    /// </summary>
    void HearPastThrowOnceQueryLocksReleased(object sender, PropertyChangedEventArgs e) =>
        ObservableQuery.DeferUntilQueryLocksReleased(() => expressionObserver.HearPastThrow(this, sender, e));

    void IElementListener.HearAgain(object sender, PropertyChangedEventArgs e)
    {
        var wanted = Wanted(e.PropertyName);
        if (wanted != 0 && (Volatile.Read(ref arrivingThread) != 0 || !(HoldsByThread ? owner.TakenAtOnce(sender) : HoldsWithMarks && owner.TakenAtOnce(sender, wanted))))
            Enter(elementChanged, sender, wanted);
    }

    /// <summary>
    /// Evaluates every unit of an element again, as a change of every member it has would, which the owning query asks for once listening to the element succeeds after having thrown, since a change made while nothing listened was announced to no one
    /// </summary>
    internal void Reheard(TElement element)
    {
        if (element is not null)
            Enter(elementReheard, element, always);
    }

    /// <summary>
    /// Ends an evaluation made for a change of a unit, with the owning query's lock held, before its result is taken: where the evaluation reached beyond the element, the observation built for it is listened to from here on and read again, so that a change to it made since it was built is not lost
    /// </summary>
    internal void End(object unit, Taking taking, ref Change change, ref TResult result, ref Exception? fault) =>
        End(unit, ref Unsafe.NullRef<long>(), taking, ref change, ref result, ref fault);

    /// <summary>
    /// Ends an evaluation made for a change of a unit as <see cref="End(object, Taking, ref Change, ref TResult, ref Exception?)"/> does, the operands the unit's last evaluation entered being kept in the unit's own word where that has room for them
    /// </summary>
    internal void End(object unit, ref long word, Taking taking, ref Change change, ref TResult result, ref Exception? fault)
    {
        if (change.Built is not { } built)
        {
            if (!recordsReached || change.Apart is not null)
                return;
            if (Record(unit, ref word, change.Reached) == 0)
                return;
            if (++taking.Repeats > 1)
                Record(unit, ref word, always);
            taking.Requested = true;
            return;
        }
        change.Built = null;
        if (apart is { } observed && observed.TryGetValue(unit, out var one))
        {
            built.Dispose();
            result = Announced(one.Observation, out fault);
            return;
        }
        ObserveApart(unit, ref word, built);
        result = Announced(built, out fault);
    }

    /// <summary>
    /// Ends the taking of arrivals by the calling thread, with the owning query's lock held, yielding the changes it raised itself meanwhile, which the owning query hands to <see cref="Take"/> once it has let go of its lock
    /// </summary>
    internal object? EndArrival()
    {
        if (--arrivingDepth != 0)
            return null;
        Volatile.Write(ref arrivingThread, 0);
        var raised = left;
        left = null;
        return raised;
    }

    /// <summary>
    /// Determines whether ending an evaluation made for a change would do nothing, which it would where the evaluation built no observation and the lambda reads no member of the element within an operand not always evaluated, so that there is nothing to record of what it read
    /// </summary>
    internal bool EndsAtOnce(in Change change) =>
        change.Built is null && !recordsReached;

    /// <summary>
    /// Determines whether ending an evaluation made for a change would do nothing, as <see cref="EndsAtOnce(in Change)"/> does, and also where the unit keeps in its own word the operands its last evaluation entered and this evaluation entered those same operands, so that there is nothing to record of what it read; only the thread which holds the unit writes those marks, so it reads them here with no lock held
    /// </summary>
    internal bool EndsAtOnce(in Change change, ref long word) =>
        change.Built is null && (!recordsReached || change.Apart is null && KeepsInWord(ref word) && (Volatile.Read(ref word) >> reachedShift & groupsInWord) == change.Reached);

    /// <summary>
    /// Has the owning query take a change on the calling thread, unless that thread is taking arrivals, in which case the change is left until it has
    /// </summary>
    void Enter(int kind, object? target, long wanted)
    {
        if (Volatile.Read(ref released) != 0)
            return;
        if (Volatile.Read(ref arrivingThread) == Environment.CurrentManagedThreadId)
        {
            (left ??= []).Add((kind, target, wanted));
            return;
        }
        Dispatch(kind, target, wanted);
    }

    /// <summary>
    /// Evaluates the lambda for a unit which has arrived, with the owning query's lock held, yielding the default of its type where it throws
    /// </summary>
    /// <remarks>
    /// Nothing the lambda reads is read before the first unit arrives, as nothing is where an observation of each is built. The values it reads which nothing announces a change to are resolved again for each arrival, as they are for each observation: where they are no longer what the states were made with, the unit is observed apart, unless nothing shares the states, which are then made again with the values as they are
    /// </remarks>
    internal TResult EvaluateArriving(TElement element, object unit, out Exception? fault) =>
        EvaluateArriving(element, unit, ref Unsafe.NullRef<long>(), out fault);

    /// <summary>
    /// Evaluates the lambda for a unit which has arrived as <see cref="EvaluateArriving(TElement, object, out Exception?)"/> does, the operands the evaluation entered being kept in the unit's own word where that has room for them, observing it apart where the owning query says another unit of its element is observed apart already
    /// </summary>
    internal TResult EvaluateArriving(TElement element, object unit, ref long word, out Exception? fault, bool besideApart = false)
    {
        var others = sharing++;
        if (!prepared)
        {
            Rebase();
            prepared = true;
        }
        else if (evaluator.FixedSubexpressions.Length != 0 && !BaseHolds())
        {
            if (others != 0)
                return ObserveApart(unit, ref word, element, out fault);
            Rebase();
        }
        if (besideApart || IsItselfFollowed(element))
            return ObserveApart(unit, ref word, element, out fault);
        var state = ArrivalStateAt(evaluatingArrivals, out var untaken);
        ++evaluatingArrivals;
        TResult result;
        bool reachedBeyond;
        try
        {
            result = EvaluateWith(state, element, out fault, out reachedBeyond);
        }
        finally
        {
            --evaluatingArrivals;
            if (untaken != 0)
                HandOverShared(state, untaken);
        }
        if (reachedBeyond)
            return ObserveApart(unit, ref word, element, out fault);
        if (recordsReached)
            Record(unit, ref word, Reached(state));
        return result;
    }

    /// <summary>
    /// Yields the state an arrival is evaluated with at a depth of evaluations of arrivals under way on the thread holding the owning query's lock: <see cref="arrivalState"/> at the first, and at a deeper one a state of its own, given what the first holds of the values and shared subexpressions, with the shared subexpressions the first holds nothing of, a bit to each, as where taking them failed as the states were made
    /// </summary>
    object?[] ArrivalStateAt(int depth, out long untaken)
    {
        untaken = 0;
        if (depth == 0)
            return arrivalState;
        var states = deeperArrivalStates;
        if (states is null || states.Length < depth)
        {
            Array.Resize(ref states, depth);
            deeperArrivalStates = states;
        }
        var state = states[depth - 1] ??= evaluator.CreateState();
        Array.Copy(arrivalState, evaluator.ValueOffset, state, evaluator.ValueOffset, evaluator.ValueCount);
        var shared = evaluator.Shared;
        for (var i = 0; i < shared.Length; ++i)
            if (state[shared[i].Slot] is not ObservableExpression && !ReferenceEquals(state[shared[i].Slot], SharedSubexpression.Retired))
                untaken |= 1L << i;
        return state;
    }

    /// <summary>
    /// Gives <see cref="arrivalState"/> what an evaluation at a deeper depth took of the shared subexpressions it held nothing of, or lets go of it where that has come to hold one meanwhile or has been let go of, so that only <see cref="arrivalState"/> holds anything of them and <see cref="Release"/> lets go of it
    /// </summary>
    void HandOverShared(object?[] state, long untaken)
    {
        var shared = evaluator.Shared;
        for (var i = 0; i < shared.Length; ++i)
        {
            var slot = shared[i].Slot;
            if ((untaken & 1L << i) == 0 || state[slot] is not ObservableExpression taken)
                continue;
            state[slot] = DirectObservableExpression.Unresolved;
            if (arrivalState[slot] is ObservableExpression || ReferenceEquals(arrivalState[slot], SharedSubexpression.Retired))
                shared[i].Release(taken);
            else
                arrivalState[slot] = taken;
        }
    }

    /// <summary>
    /// Evaluates the lambda for an element because it or what is shared changed, with no lock held, by the thread which holds the unit
    /// </summary>
    internal TResult EvaluateChange(TElement element, object unit, Taking taking, ref Change change, out Exception? fault)
    {
        taking.EvaluatingUnit = unit;
        taking.Owner = this;
        taking.Outer = ElementListenerThread.Evaluating;
        ElementListenerThread.Evaluating = taking;
        try
        {
            return EvaluateChange(element, taking, ref change, out fault);
        }
        finally
        {
            ElementListenerThread.Evaluating = taking.Outer;
            taking.EvaluatingUnit = null;
            taking.Outer = null;
        }
    }

    TResult EvaluateChange(TElement element, Taking taking, ref Change change, out Exception? fault)
    {
        if (change.Apart is { } observed)
            return Announced(observed, out fault);
        if (change.BesideApart)
        {
            change.Built = collectionObserver.ExpressionObserver.ObserveWithoutOptimization(lambda, element);
            var (besideFault, besideResult) = change.Built.Evaluation;
            fault = besideFault;
            return besideResult;
        }
        var values = Volatile.Read(ref based);
        if (!ReferenceEquals(values, taking.Based))
        {
            var stale = taking.State;
            taking.State = null;
            taking.Based = null;
            if (stale is not null)
                ReleaseShared(stale);
            var made = evaluator.CreateState();
            values.CopyTo(made, evaluator.ValueOffset);
            try
            {
                AcquireShared(made, false);
            }
            catch
            {
                try
                {
                    ReleaseShared(made);
                }
                catch (Exception)
                {
                }
                throw;
            }
            taking.State = made;
            taking.Based = values;
        }
        var result = EvaluateWith(taking.State!, element, out fault, out var reachedBeyond);
        if (!reachedBeyond)
        {
            if (recordsReached)
                change.Reached = Reached(taking.State!);
            return result;
        }
        change.Built = collectionObserver.ExpressionObserver.ObserveWithoutOptimization(lambda, element);
        var (builtFault, builtResult) = change.Built.Evaluation;
        fault = builtFault;
        return builtResult;
    }

    TResult EvaluateWith(object?[] state, TElement element, out Exception? fault, out bool reachedBeyond)
    {
        if (canReachBeyond)
            Array.Fill(state, DirectObservableExpression.Unresolved, evaluator.LinkOffset, evaluator.LinkCount);
        if (canReachBeyond || recordsReached)
            Array.Clear(state, evaluator.ReachedOffset, evaluator.DeferredGroupCount);
        TResult result;
        try
        {
            fault = null;
            result = evaluator.Evaluate(element, state);
        }
        catch (Exception ex)
        {
            fault = ex;
            result = default!;
        }
        reachedBeyond = canReachBeyond && ReachedBeyond(state);
        return result;
    }

    /// <summary>
    /// Lets go of what a unit which has left was observed apart by, or of its share of the states, with the owning query's lock held
    /// </summary>
    internal void Forget(object unit)
    {
        if (apart is { } observed && observed.Remove(unit, out var one))
        {
            try
            {
                one.Observation.PropertyChanged -= one.Handler;
            }
            finally
            {
                one.Observation.Dispose();
            }
        }
        else
        {
            --sharing;
            reached?.Remove(unit);
        }
    }

    /// <summary>
    /// Determines, with the owning query's lock held, whether a change of a member read within the specified operands is one a unit is evaluated for, which it is where the last evaluation for the unit entered one of them, where the member is read outside every operand not always evaluated, and where the unit is observed apart, whose observation decides as much for itself
    /// </summary>
    internal bool Heeds(object unit, long wanted) =>
        Heeds(unit, ref Unsafe.NullRef<long>(), wanted);

    /// <summary>
    /// Determines whether a change is one a unit is evaluated for as <see cref="Heeds(object, long)"/> does, reading the operands the unit's last evaluation entered from the unit's own word where they are kept there
    /// </summary>
    internal bool Heeds(object unit, ref long word, long wanted) =>
        wanted == always || !recordsReached || apart is { } observed && observed.ContainsKey(unit) || (KeepsInWord(ref word) ? (Volatile.Read(ref word) >> reachedShift & groupsInWord & wanted) != 0 : reached is { } entered && entered.TryGetValue(unit, out var groups) && (groups & wanted) != 0);

    bool IsItselfFollowed(TElement element)
    {
        var sites = sitesOfArgumentItself;
        for (var i = 0; i < sites.Length; ++i)
            if (sites[i].ResolveKind(element) is not DirectSubscriptionKind.None)
                return true;
        return false;
    }

    /// <summary>
    /// Determines whether an element announces changes the lambda is evaluated again for, in which case the owning query keeps it by the element itself
    /// </summary>
    internal bool IsListenedTo(TElement element) =>
        !isValueType && namesRead.Length > 0 && element is INotifyPropertyChanged;

    /// <summary>
    /// Listens to an element the owning query has just begun to keep by the element itself
    /// </summary>
    internal void Listen(TElement element)
    {
        if (!IsListenedTo(element))
            return;
        if (!heardPastThrow)
        {
            expressionObserver.AddElementListener(this);
            heardPastThrow = true;
        }
        ((INotifyPropertyChanged)element!).PropertyChanged += elementPropertyChangedHandler ??= ElementPropertyChanged;
    }

    /// <summary>
    /// Yields the next of the numbers by which the owning query knows the order its units were first evaluated in
    /// </summary>
    internal long NextArrival() =>
        ++arrivals;

    /// <summary>
    /// Determines whether the operands a unit's last evaluation entered are kept in the unit's own word, which they are where the owning query gives the unit one and the lambda has no more such operands than a word has room for
    /// </summary>
    bool KeepsInWord(ref long word) =>
        groupsInWord != 0 && !Unsafe.IsNullRef(ref word);

    TResult ObserveApart(object unit, ref long word, TElement element, out Exception? fault)
    {
        var observation = collectionObserver.ExpressionObserver.ObserveWithoutOptimization(lambda, element);
        ObserveApart(unit, ref word, observation);
        var (observedFault, result) = observation.Evaluation;
        fault = observedFault;
        return result;
    }

    /// <summary>
    /// Listens to an observation built for a unit evaluated beside apart, as the unit's own, with the owning query's lock held; nothing is evaluated
    /// </summary>
    internal void ListenApart(object unit, ref long word, IObservableExpression<TElement, TResult> observation) =>
        ObserveApart(unit, ref word, observation);

    void ObserveApart(object unit, ref long word, IObservableExpression<TElement, TResult> observation)
    {
        PropertyChangedEventHandler handler = new ApartHandler(this, unit).Changed;
        observation.PropertyChanged += handler;
        (apart ??= new(ReferenceEqualityComparer.Instance)).Add(unit, (observation, handler));
        --sharing;
        if (KeepsInWord(ref word))
            Record(unit, ref word, 0);
        else
            reached?.Remove(unit);
        owner.ListenedApart(unit);
    }

    void IObservableExpressionDependent.OnDependencyEvaluationChanged(ObservableExpression dependency)
    {
        if (!EvaluationAnnouncement.Enlisted(this, expressionObserver, ref reevaluationPending))
            Enter(sharedChanged, null, always);
    }

    void IEvaluationAnnouncer.RaiseEvaluationChanged()
    {
    }

    void IEvaluationAnnouncer.RaiseEvaluationChanging()
    {
    }

    void IEvaluationAnnouncer.RaisePendingNotification() =>
        Enter(sharedChanged, null, always);

    bool ReachedBeyond(object?[] state)
    {
        var unresolved = DirectObservableExpression.Unresolved;
        for (int i = evaluator.LinkOffset, ii = i + evaluator.LinkCount; i < ii; ++i)
            if (!ReferenceEquals(state[i], unresolved))
                return true;
        var groups = groupsReachingBeyond;
        for (var i = 0; i < groups.Length; ++i)
            if (groups[i] && state[evaluator.ReachedOffset + i] is not null)
                return true;
        return false;
    }

    long Reached(object?[] state)
    {
        var entered = 0L;
        for (int group = 0, groups = evaluator.DeferredGroupCount; group < groups; ++group)
            if (state[evaluator.ReachedOffset + group] is not null)
                entered |= GroupBit(group);
        return entered;
    }

    /// <summary>
    /// Keeps the operands the last evaluation for a unit entered, with the owning query's lock held, yielding those it entered which the evaluation before it had not
    /// </summary>
    long Record(object unit, ref long word, long entered)
    {
        if (KeepsInWord(ref word))
        {
            entered &= groupsInWord;
            while (true)
            {
                var current = Volatile.Read(ref word);
                var kept = current >> reachedShift & groupsInWord;
                if (kept == entered || Interlocked.CompareExchange(ref word, current & ~(groupsInWord << reachedShift) | entered << reachedShift, current) == current)
                    return entered & ~kept;
            }
        }
        var records = reached ??= new(ReferenceEqualityComparer.Instance);
        records.TryGetValue(unit, out var before);
        if (entered == 0)
            records.Remove(unit);
        else if (entered != before)
            records[unit] = entered;
        return entered & ~before;
    }

    /// <summary>
    /// Takes the values the lambda reads which nothing announces a change to as they are now, and takes and subscribes to what it shares by them, nothing sharing the states as they were, with the owning query's lock held; the state for changes follows when it is next evaluated with
    /// </summary>
    void Rebase()
    {
        ReleaseShared(arrivalState);
        var fixedSubexpressions = evaluator.FixedSubexpressions;
        var values = new object?[fixedSubexpressions.Length];
        for (var i = 0; i < values.Length; ++i)
            values[i] = DirectObservableExpression.Resolve(fixedSubexpressions[i], null);
        var shared = evaluator.Shared;
        for (var i = 0; i < shared.Length; ++i)
        {
            arrivalState[shared[i].Slot] = DirectObservableExpression.Unresolved;
            arrivalState[shared[i].Slot + 1] = DirectObservableExpression.Unresolved;
        }
        values.CopyTo(arrivalState, evaluator.ValueOffset);
        Volatile.Write(ref based, values);
        AcquireShared(arrivalState, true);
    }

    /// <summary>
    /// Lets go of what the lambda shares and of every evaluation observed apart, once the owning query has stopped listening to every element, with its lock held; a thread evaluating for a change lets go of what its state shares when it lets its unit go
    /// </summary>
    internal void Release()
    {
        Interlocked.Exchange(ref released, 1);
        if (heardPastThrow)
            expressionObserver.RemoveElementListener(this);
        ExceptionDispatchInfo? thrown = null;
        if (apart is { } observed)
        {
            foreach (var one in observed.Values)
                try
                {
                    try
                    {
                        one.Observation.PropertyChanged -= one.Handler;
                    }
                    finally
                    {
                        one.Observation.Dispose();
                    }
                }
                catch (Exception ex)
                {
                    thrown ??= ExceptionDispatchInfo.Capture(ex);
                }
            observed.Clear();
        }
        reached?.Clear();
        deeperArrivalStates = null;
        try
        {
            ReleaseShared(arrivalState);
        }
        catch (Exception ex)
        {
            thrown ??= ExceptionDispatchInfo.Capture(ex);
        }
        List<Taking>? swept = null;
        for (var i = 0; i < spares.Length; ++i)
            if (Interlocked.Exchange(ref spares[i], null) is { } spare)
                (swept ??= []).Add(spare);
        if (swept is not null)
            for (var i = 0; i < swept.Count; ++i)
                try
                {
                    Drop(swept[i]);
                }
                catch (Exception ex)
                {
                    thrown ??= ExceptionDispatchInfo.Capture(ex);
                }
        thrown?.Throw();
    }

    /// <summary>
    /// Lets a unit go once the evaluation it was claimed for has been taken, unless another change of it arrived meanwhile, in which case it is kept and <c>true</c> is yielded so that it is evaluated again
    /// </summary>
    internal bool Relinquish(ref long word, int key, Taking taking)
    {
        var isReleased = Volatile.Read(ref released) != 0;
        var held = 1L << 2 * key;
        var requested = held << 1;
        while (true)
        {
            var current = Volatile.Read(ref word);
            if ((current & requested) != 0 && !isReleased)
            {
                if (Interlocked.CompareExchange(ref word, current & ~requested, current) == current)
                {
                    taking.AskedByItself = false;
                    taking.Requested = false;
                    taking.RoundsAskedByItself = 0;
                    return true;
                }
            }
            else if (!isReleased && (taking.AskedByItself || taking.Requested))
            {
                if (taking.AskedByItself)
                    ++taking.RoundsAskedByItself;
                taking.AskedByItself = false;
                taking.Requested = false;
                return true;
            }
            else if (Interlocked.CompareExchange(ref word, current & ~(held | requested), current) == current)
                break;
        }
        LetGo(taking);
        return false;
    }

    /// <summary>
    /// Finds the evaluation under way on this thread, by this listener, for the specified unit, whether it is the innermost one or one a getter read within it led to, by which a cycle of units announcing one another on one thread counts against the unit it began with
    /// </summary>
    Taking? EvaluatingOnThisThread(object unit)
    {
        for (var taking = ElementListenerThread.Evaluating; taking is not null; taking = taking.Outer)
            if (ReferenceEquals(taking.Owner, this) && ReferenceEquals(taking.EvaluatingUnit, unit))
                return (Taking)taking;
        return null;
    }

    /// <summary>
    /// Determines whether an evaluation which built no observation is the last of <see cref="ObservableExpression.UnsettledEvaluationLimit"/> in a row each asked for again from within itself and by nothing else, in which case it is not asked for again, and its unit is to be held as faulted by <see cref="NeverSettled"/> instead
    /// </summary>
    internal bool NeverSettles(Taking taking, in Change change)
    {
        if (change.Built is not null || !taking.AskedByItself || taking.RoundsAskedByItself < ObservableExpression.UnsettledEvaluationLimit - 1)
            return false;
        taking.AskedByItself = false;
        return true;
    }

    /// <summary>
    /// Yields the fault an element is held with whose evaluation never settled, having warned the observer's logger
    /// </summary>
    internal Exception NeverSettled(TElement element)
    {
        var fault = new InvalidOperationException($"{element} announced a change to a member it read during every evaluation, so its evaluation never settled");
        expressionObserver.TraceLogger?.LogWarning(EventIds.Epiforge_Extensions_Expressions_EvaluationNeverSettled, fault, "{Element} is held as faulted by {Lambda} because it announced a change to a member it read during each of {Evaluations} evaluations in a row on the thread evaluating it, so its evaluation never settled", element, lambda, ObservableExpression.UnsettledEvaluationLimit);
        return fault;
    }

    /// <summary>
    /// Lets a unit go whatever arrived meanwhile, as when it has left the query
    /// </summary>
    internal void Abandon(ref long word, int key, Taking taking)
    {
        var mask = 3L << 2 * key;
        while (true)
        {
            var current = Volatile.Read(ref word);
            if (Interlocked.CompareExchange(ref word, current & ~mask, current) == current)
                break;
        }
        LetGo(taking);
    }

    /// <summary>
    /// Lets go of a unit held with nothing taken to hold it by, unless another change of it was asked for meanwhile, in which case it is kept and <c>false</c> is yielded
    /// </summary>
    internal bool LetGoHeld(ref long word)
    {
        var isReleased = Volatile.Read(ref released) != 0;
        while (true)
        {
            var current = Volatile.Read(ref word);
            if ((current & 2) != 0 && !isReleased)
                return false;
            if (Interlocked.CompareExchange(ref word, current & ~3L, current) == current)
                return true;
        }
    }

    /// <summary>
    /// Lets go of a unit held with nothing taken to hold it by, whatever arrived meanwhile, as when it has left the query or is left to another thread
    /// </summary>
    internal static void AbandonHeld(ref long word)
    {
        while (true)
        {
            var current = Volatile.Read(ref word);
            if (Interlocked.CompareExchange(ref word, current & ~3L, current) == current)
                return;
        }
    }

    /// <summary>
    /// Has the calling thread hold, for a change of what the lambda shares, every unit no thread holds, by one interlocked operation and with nothing written to any unit; a thread which holds a unit afterwards finds this and leaves the unit to it. Yields whether the thread holds them, which it does not while another thread does; a thread which holds them already holds them once more
    /// </summary>
    internal bool HoldAll()
    {
        var thread = Environment.CurrentManagedThreadId;
        if (Volatile.Read(ref holderOfAll) == thread)
        {
            ++holdsOfAll;
            return true;
        }
        if (Interlocked.CompareExchange(ref holderOfAll, thread, 0) != 0)
            return false;
        holdsOfAll = 1;
        return true;
    }

    /// <summary>
    /// Ends what <see cref="HoldAll"/> began, with the owning query's lock held, yielding whether the calling thread holds every unit no longer
    /// </summary>
    internal bool LetAllGoWithAccess()
    {
        if (--holdsOfAll != 0)
            return false;
        Volatile.Write(ref holderOfAll, 0);
        return true;
    }

    /// <summary>
    /// Gets whether a thread other than the calling one holds every unit, with the owning query's lock held
    /// </summary>
    internal bool AnotherHoldsAllWithAccess =>
        Volatile.Read(ref holderOfAll) is var holder && holder != 0 && holder != Environment.CurrentManagedThreadId;

    /// <summary>
    /// Gets whether a thread taking a change of what the lambda shares can hold every unit at once and evaluate each with nothing written to it, with the owning query's lock held: no unit is held but by <see cref="Hold"/>, the lambda cannot reach beyond an element and reads nothing of one within an operand not always evaluated, and no unit is observed apart
    /// </summary>
    internal bool HoldsAllWithAccess =>
        !TakesAtOnce && !canReachBeyond && !recordsReached && apart is not { Count: > 0 };

    /// <summary>
    /// Gets whether the owning query keeps whether a unit has a fault in the unit's own word, which it does where the listener takes changes at once, or where a thread taking a change of what the lambda shares may hold every unit at once and must read a unit's fault without the lock
    /// </summary>
    internal bool KeepsFaultsInWord =>
        TakesAtOnce || !canReachBeyond && !recordsReached;

    /// <summary>
    /// Evaluates the lambda for an element of a unit the calling thread holds by holding every unit, with no lock held, with the one state it took for the change, and with nothing taken to note what was entered, there being nothing to note
    /// </summary>
    internal TResult EvaluateWithAll(TElement element, Taking taking, out Exception? fault)
    {
        if (!ReferenceEquals(Volatile.Read(ref based), taking.Based))
        {
            var change = default(Change);
            return EvaluateChange(element, taking, ref change, out fault);
        }
        try
        {
            fault = null;
            return evaluator.Evaluate(element, taking.State!);
        }
        catch (Exception ex)
        {
            fault = ex;
            return default!;
        }
    }

    /// <summary>
    /// Lets go of what a state which no thread will evaluate with again shares
    /// </summary>
    void Drop(Taking taking)
    {
        var state = taking.State;
        taking.State = null;
        taking.Based = null;
        if (state is not null)
            ReleaseShared(state);
    }

    /// <summary>
    /// Keeps what a thread held for the next, where there is room and the listener has not been released, or lets go of what its state shares; one given back as <see cref="Release"/> runs is taken out again here or there, never both
    /// </summary>
    void GiveBack(Taking taking)
    {
        taking.Requested = false;
        if (claimsWithAccess && Volatile.Read(ref spareWithAccess) is null)
        {
            Volatile.Write(ref spareWithAccess, taking);
            return;
        }
        for (var i = 0; i < spares.Length; ++i)
            if (Interlocked.CompareExchange(ref spares[i], taking, null) is null)
            {
                if (Volatile.Read(ref released) != 0 && Interlocked.Exchange(ref spares[i], null) is { } swept)
                    Drop(swept);
                return;
            }
        Drop(taking);
    }

    /// <summary>
    /// Claims a unit which nothing holds for the calling thread, with the owning query's lock held, by marking the unit's word with the thread's own number, where the owning query keeps one word for each unit with one key and the lambda is evaluated with a state which is empty, so that every thread can evaluate with the same one; the thread then evaluates by <see cref="EvaluateHeldByThread"/> and lets go by <see cref="RelinquishHeldByThread"/>, and takes something to hold the unit with, by <see cref="HoldOrdinarily"/>, only where that evaluation is not the end of the change
    /// </summary>
    internal bool ClaimByThreadWithAccess(ref long word, in Change change) =>
        HoldsByThread && change.Apart is null && Volatile.Read(ref released) == 0 && Interlocked.CompareExchange(ref word, HeldByThisThread, 0) == 0;

    /// <summary>
    /// Claims a unit which nothing holds for the calling thread as <see cref="ClaimByThreadWithAccess"/> does, with no lock held, yielding what the unit's word holds while it is held so
    /// </summary>
    internal bool ClaimByThread(ref long word, out long held)
    {
        held = HeldByThisThread;
        return Volatile.Read(ref released) == 0 && Interlocked.CompareExchange(ref word, held, 0) == 0;
    }

    /// <summary>
    /// Claims a unit whose word holds nothing but what its last evaluation entered, with no lock held
    /// </summary>
    internal bool ClaimWithMarks(ref long word, long kept) =>
        Volatile.Read(ref released) == 0 && Interlocked.CompareExchange(ref word, kept | 1, kept) == kept;

    /// <summary>
    /// Lets go of a unit claimed by <see cref="ClaimWithMarks"/> whose evaluation entered what its word holds, yielding whether it did, which it does not where anything was asked of the unit meanwhile
    /// </summary>
    internal bool EndsWithMarks(ref long word, long kept, long entered) =>
        entered == (kept >> reachedShift & groupsInWord) && Interlocked.CompareExchange(ref word, kept, kept | 1) == (kept | 1);

    /// <summary>
    /// Evaluates the lambda for an element of the unit the calling thread is inside of, with the thread's own state, yielding what the evaluation entered; the unit is let go and the thread is inside of nothing once anything other than what the lambda throws is thrown through it
    /// </summary>
    internal TResult EvaluateInside(ElementInside inside, ref long word, TElement element, out Exception? fault, out long entered)
    {
        try
        {
            var state = inside.State;
            if (state.Length < evaluator.StateCount)
                inside.State = state = new object?[evaluator.StateCount];
            Array.Clear(state, evaluator.ReachedOffset, evaluator.DeferredGroupCount);
            TResult result;
            try
            {
                fault = null;
                result = evaluator.Evaluate(element, state);
            }
            catch (Exception ex)
            {
                fault = ex;
                result = default!;
            }
            entered = Reached(state);
            return result;
        }
        catch
        {
            inside.Unit = null;
            Relinquish(ref word, 0, TakingForHeld(inside));
            throw;
        }
    }

    /// <summary>
    /// Whether a word holds nothing but what its unit's last evaluation entered, and whether that heeds a change
    /// </summary>
    internal bool HoldsOnlyMarks(long kept, long wanted, out bool heeded)
    {
        heeded = wanted == always || (kept >> reachedShift & groupsInWord & wanted) != 0;
        return (kept & ~(groupsInWord << reachedShift)) == 0;
    }

    /// <summary>
    /// Whether what each unit heeds is kept in its word below the bits the owning query marks, and an evaluation writes nothing but what it entered
    /// </summary>
    bool HoldsWithMarks
    {
        get
        {
            var holds = holdsWithMarks;
            if (holds == 0)
                holdsWithMarks = holds = OwnerHoldsByThread && recordsReached && groupsInWord != 0 && (groupsInWord << reachedShift) >> ownersBits == 0 && !canReachBeyond && sharesNothing && evaluator.HeldCount == 0 && evaluator.LinkCount == 0 && evaluator.ValueCount == 0 ? 1 : -1;
            return holds > 0;
        }
    }

    /// <summary>
    /// The taking with which a unit claimed by <see cref="ClaimWithMarks"/> is held from then on as any other is
    /// </summary>
    internal Taking TakingForHeld(ElementInside inside)
    {
        var asked = inside.Asked;
        inside.Asked = false;
        var taking = TakeSpare() ?? new();
        taking.AskedByItself = asked;
        taking.Repeats = 0;
        taking.Requested = false;
        taking.RoundsAskedByItself = 0;
        return taking;
    }

    /// <summary>
    /// Evaluates the lambda for an element because it changed, with no lock held, by the thread which holds its unit by <see cref="ClaimByThreadWithAccess"/>; where the evaluation does not come back, as when the thread is aborted within it, the unit is let go as <see cref="Relinquish"/> lets one go, before what was thrown goes on
    /// </summary>
    internal TResult EvaluateHeldByThread(ref long word, TElement element, out Exception? fault)
    {
        try
        {
            TResult result;
            try
            {
                fault = null;
                result = evaluator.Evaluate(element, arrivalState);
            }
            catch (Exception ex)
            {
                fault = ex;
                result = default!;
            }
            return result;
        }
        catch
        {
            Relinquish(ref word, 0, HoldOrdinarily(ref word));
            throw;
        }
    }

    static long HeldByThisThread =>
        heldByThread | (long)Environment.CurrentManagedThreadId << threadShift | 1;

    /// <summary>
    /// Has the calling thread, which holds a unit by <see cref="ClaimByThreadWithAccess"/>, hold it from here on as <see cref="Claim(ref long, int, object, out Taking?)"/> would have it held, yielding what it holds meanwhile, on which a change the thread raised itself from within its evaluation is noted as one asked for by the evaluation itself
    /// </summary>
    internal Taking HoldOrdinarily(ref long word)
    {
        long current;
        do
            current = Volatile.Read(ref word);
        while (Interlocked.CompareExchange(ref word, current & ~(heldByThread | askedByItselfByThread | threadOfHolder), current) != current);
        var taking = TakeSpare() ?? new();
        taking.AskedByItself = (current & askedByItselfByThread) != 0;
        taking.Repeats = 0;
        taking.Requested = false;
        taking.RoundsAskedByItself = 0;
        return taking;
    }

    /// <summary>
    /// Gets whether a unit can be held by a thread's own number in the unit's word, which it can where the owning query says its words have room for one and the lambda is evaluated with a state which is empty, which no evaluation writes and every thread can therefore evaluate with at once
    /// </summary>
    bool HoldsByThread
    {
        get
        {
            var holds = holdsByThread;
            if (holds == 0)
                holdsByThread = holds = OwnerHoldsByThread && evaluator.StateCount == 0 && evaluator.DeferredGroupCount == 0 && !canReachBeyond && !recordsReached && sharesNothing ? 1 : -1;
            return holds > 0;
        }
    }

    /// <summary>
    /// Gets whether the owning query keeps a word for each unit which is claimed by one key alone and in which it marks no bit below the one <see cref="ownersBits"/> names, nor the highest, so that a thread's number has room in it above the two lowest bits; the filter and the projection mark the three bits from that one up, and an ordering by one key the third of them alone
    /// </summary>
    internal bool OwnerHoldsByThread { get; init; }

    /// <summary>
    /// Gets whether the calling thread, which holds the owning query's lock, is taking arrivals within arrivals it was already taking, as where a getter read for an arrival changes the source
    /// </summary>
    internal bool ArrivesWithinArrival =>
        arrivingDepth > 1;

    /// <summary>
    /// Gets whether a change of an element is offered to the owning query to take at once, with none of its locks, before it is taken the ordinary way, which it is where a unit can be held by a thread's own number, whose word then keeps no marks of operands, or where what each unit heeds is kept in its word below the sixtieth bit; either way the sixtieth and sixty-first bits are the owning query's to mark what such a taking must not run into
    /// </summary>
    internal bool TakesAtOnce =>
        HoldsByThread || HoldsWithMarks;

    /// <summary>
    /// Lets go of a unit the calling thread holds by <see cref="ClaimByThreadWithAccess"/>, where nothing was noted in the unit's word meanwhile: no other change of it arrived, the thread raised none itself, and it has not left
    /// </summary>
    internal bool RelinquishHeldByThread(ref long word)
    {
        var held = HeldByThisThread;
        return Interlocked.CompareExchange(ref word, 0, held) == held;
    }

    /// <summary>
    /// Takes the one kept for claims made with the owning query's lock held, with that lock held, where the lambda shares nothing and one is kept
    /// </summary>
    Taking? TakeSpareWithAccess()
    {
        if (!sharesNothing)
            return null;
        claimsWithAccess = true;
        if (Volatile.Read(ref spareWithAccess) is not { } spare)
            return null;
        Volatile.Write(ref spareWithAccess, null);
        return spare;
    }

    /// <summary>
    /// Takes what a thread held and let go of, where any is kept
    /// </summary>
    Taking? TakeSpare()
    {
        for (var i = 0; i < spares.Length; ++i)
            if (Volatile.Read(ref spares[i]) is not null && Interlocked.Exchange(ref spares[i], null) is { } spare)
                return spare;
        return null;
    }

    /// <summary>
    /// Lets go of what a state holds of each shared subexpression; one whose letting go throws does not keep the others from being let go of, and what it threw is thrown again once they have been
    /// </summary>
    void ReleaseShared(object?[] state)
    {
        var shared = evaluator.Shared;
        ExceptionDispatchInfo? thrown = null;
        for (var i = 0; i < shared.Length; ++i)
        {
            var slot = shared[i].Slot;
            var taken = state[slot];
            state[slot] = SharedSubexpression.Retired;
            if (taken is not ObservableExpression observation)
                continue;
            var subscription = state[slot + 1] as ObservableExpressionSubscription;
            state[slot + 1] = SharedSubexpression.Retired;
            try
            {
                try
                {
                    if (subscription is not null)
                        observation.UnsubscribeDependent(subscription);
                }
                finally
                {
                    shared[i].Release(observation);
                }
            }
            catch (Exception ex)
            {
                thrown ??= ExceptionDispatchInfo.Capture(ex);
            }
        }
        thrown?.Throw();
    }

    /// <summary>
    /// Has the owning query take the changes the calling thread raised itself while it was taking arrivals, which <see cref="EndArrival"/> yielded; one which throws does not keep those behind it from being taken, and what it threw is thrown again once they have been
    /// </summary>
    internal void Take(object? raised)
    {
        if (raised is not List<(int Kind, object? Target, long Wanted)> changes)
            return;
        ExceptionDispatchInfo? thrown = null;
        for (var i = 0; i < changes.Count; ++i)
            try
            {
                Enter(changes[i].Kind, changes[i].Target, changes[i].Wanted);
            }
            catch (Exception ex)
            {
                thrown ??= ExceptionDispatchInfo.Capture(ex);
            }
        thrown?.Throw();
    }

    bool IEvaluationAnnouncer.ResultEquals(object? x, object? y) =>
        false;

    /// <summary>
    /// Yields what a change reported under the specified name asks of a unit: nothing where the lambda reads no such member, <see cref="always"/> where it reads it outside every operand not always evaluated or the name is absent, and otherwise the operands within which it reads it
    /// </summary>
    long Wanted(string? reportedName)
    {
        if (string.IsNullOrEmpty(reportedName))
            return always;
        var names = namesRead;
        for (var i = 0; i < names.Length; ++i)
            if (ReferenceEquals(names[i], reportedName) || names[i] == reportedName)
                return groupsReading[i];
        return 0;
    }

    /// <summary>
    /// Stops listening to an element the owning query no longer keeps by the element itself
    /// </summary>
    internal void StopListening(TElement element)
    {
        if (IsListenedTo(element) && elementPropertyChangedHandler is { } handler)
            ((INotifyPropertyChanged)element!).PropertyChanged -= handler;
    }
}
