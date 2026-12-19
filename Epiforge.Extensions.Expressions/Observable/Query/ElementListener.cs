namespace Epiforge.Extensions.Expressions.Observable.Query;

/// <summary>
/// What a query does when something its <see cref="ElementListener{TElement, TResult}"/> listens to changed, each called on the thread which raised the change, with none of the query's locks held
/// </summary>
interface IElementListenerOwner :
    IHousekeepingReporter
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
    /// An element's handler heard a change of a member the lambda reads, whose sender is to be found among the query's elements and, where it is not one of them, was another sender
    /// </summary>
    void SenderChanged(object sender, long wanted)
    {
        if (!ElementChanged(sender, wanted))
            ChangedByAnotherSender(sender);
    }

    /// <summary>
    /// Listening to an element succeeded after having thrown, so that every unit of it is to be evaluated again as a change of every member it has would have it evaluated, a change made while nothing listened having been announced to no one
    /// </summary>
    void ElementReheard(object element) =>
        ElementChanged(element, -1);

    /// <summary>
    /// A subexpression which reads nothing of an element changed, once the propagation of that change has ended, or the contents of a value every unit shares which the lambda reads inside an operand not always evaluated changed; the change asks of the units what <paramref name="wanted"/> says, as an element's change does
    /// </summary>
    void SharedChanged(long wanted);

    /// <summary>
    /// What one of the query's evaluations of the lambda, observed apart, evaluates to changed
    /// </summary>
    void UnitChanged(object unit);

    /// <summary>
    /// Something the units read through their links announced a change; the query takes it in its turn by evaluating again each unit <see cref="ElementListener{TElement, TResult}.ReadersOf"/> yields for it then
    /// </summary>
    void TargetChanged(object target, long links);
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
    /// Done with the unit of an evaluation which built no observation, once it is evaluated and before what it reached is listened to
    /// </summary>
    internal static Action<object?>? EvaluatedBeforeListening = null;

    /// <summary>
    /// Done with the element of a unit as its evaluation begins, outside the lambda, which a test uses to stand for a defect of the library ending an evaluation with no answer
    /// </summary>
    internal static Action<object?>? Evaluating = null;

    /// <summary>
    /// Done with the element of a unit once the lambda has returned or thrown and before what it made is kept, outside the lambda, which a test uses to end an evaluation past the lambda
    /// </summary>
    internal static Action<object?>? Evaluated = null;

    /// <summary>
    /// Done with <c>true</c> as a listener begins to decide which base a unit is on after an evaluation, and with <c>false</c> as it ends, which a test uses to see what runs within a decision
    /// </summary>
    internal static Action<bool>? Deciding = null;

    /// <summary>
    /// Done with the unit about to be evaluated each time a listener copies a base into the state it evaluates with
    /// </summary>
    internal static Action<object?>? Mirrored = null;

    /// <summary>
    /// Done with each unit a query asks of while it takes a change of what its lambda shares
    /// </summary>
    internal static Action<object?>? Scanned = null;

    /// <summary>
    /// Done with the listener once each time a query begins to take a change of what its lambda shares
    /// </summary>
    internal static Action<object?>? Scanning = null;
}

/// <summary>
/// Where a test may see what a query's take of a change of what its lambda shares rented, which nothing but a test sets
/// </summary>
static class SharedChangeSeams
{
    /// <summary>
    /// Done with the query taking a change of what its lambda shares and the arrays it rented for the take, its units and their order, just after they are rented
    /// </summary>
    internal static Action<object, Array, Array>? Rented = null;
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
/// <para>A unit is whatever the owning query keeps one evaluation of the lambda for: one occurrence of an element, or an element. An evaluation is observed apart, by an observation of its own, where it reached something which is neither of the element nor shared, where the element is itself a collection or a dictionary the lambda watches, or where a value the lambda reads which nothing announces a change to is no longer what it was when the evaluations sharing the states began, since an observation resolves such values as it is built.</para>
/// <para>The evaluations made as elements arrive are made with the owning query's lock held, as it builds an observation with its lock held, and with a state of their own. The evaluations made as elements and what is shared change are made with no lock held, on the thread which raised the change and with a state that thread holds for as long as it is evaluating, so that no change waits on a lock while an element is being read and two threads changing two elements do not wait on each other. Only a change of a unit which another change of that same unit is being evaluated for, or held by a thread taking a change of what the lambda shares for many units at once, is left to that thread, which evaluates again before it lets the unit go, as an observation does.</para>
/// </remarks>
sealed class ElementListener<TElement, TResult>(CollectionObserver collectionObserver, DirectEngine engine, Expression<Func<TElement, TResult>> lambda, DirectEvaluator<TElement, TResult> evaluator, IElementListenerOwner owner) :
    IEvaluationAnnouncer,
    IObservableExpressionDependent
{
    /// <summary>
    /// What an evaluation made for a change carries from before it to after it
    /// </summary>
    internal struct Change
    {
        internal IObservableExpression<TElement, TResult>? Apart;
        internal IObservableExpression<TElement, TResult>? Built;
        /// <summary>
        /// The operands not always evaluated which the evaluation entered, one bit each
        /// </summary>
        internal long Reached;
    }

    /// <summary>
    /// Something units read through their links: the units reading it, each with the links by which it does, and the events the listener listens to it by, with handlers of its own, so that a change it raises through an object it hands its handlers to is still known as its own
    /// </summary>
    internal sealed class FollowedTarget(ElementListener<TElement, TResult> listener, object source)
    {
        internal bool ListensToCollectionChanged;
        internal bool ListensToDictionaryChanged;
        internal bool ListensToPropertyChanged;
        internal readonly Dictionary<object, long> Readers = new(ReferenceEqualityComparer.Instance);
        internal readonly object Source = source;

        internal void CollectionChanged(object? sender, NotifyCollectionChangedEventArgs e) =>
            listener.TargetChanged(this, DirectSubscriptionKind.CollectionChanged, null);

        internal void DictionaryChanged(object? sender, NotifyDictionaryChangedEventArgs<object?, object?> e) =>
            listener.TargetChanged(this, DirectSubscriptionKind.DictionaryChanged, null);

        internal void PropertyChanged(object? sender, PropertyChangedEventArgs e) =>
            listener.TargetChanged(this, DirectSubscriptionKind.MemberPropertyChanged, e.PropertyName);
    }

    /// <summary>
    /// What hears the contents of a value every unit shares which the lambda reads inside operands not always evaluated, a change of which asks of the units only that they entered those operands
    /// </summary>
    sealed class OperandTargetHandler(ElementListener<TElement, TResult> listener, long wanted)
    {
        internal long Wanted { get; } = wanted;

        internal void CollectionChanged(object? sender, NotifyCollectionChangedEventArgs e) =>
            listener.Enter(sharedChanged, null, Wanted);

        internal void DictionaryChanged(object? sender, NotifyDictionaryChangedEventArgs<object?, object?> e) =>
            listener.Enter(sharedChanged, null, Wanted);
    }

    /// <summary>
    /// What units read alike of the values nothing announces and of the shared parts: one slot to each value, a hole being unresolved, and one to each part, with how many of the base's units hold each value or part, a part being held through its inputs where it pins any
    /// </summary>
    /// <remarks>
    /// A value or part no unit holds is a hole, or, within the take in which the last unit holding it let go of it, dormant: it is kept until the take ends, for a unit which reads it alike to hold again, and compares as a hole
    /// </remarks>
    internal sealed class Base
    {
        internal Base(int valueCount, int partCount, int holdableCount, int ownValueCount)
        {
            Values = new object?[valueCount];
            Array.Fill(Values, DirectObservableExpression.Unresolved);
            Parts = new ObservableExpression?[partCount];
            PartHolderAt = new int[partCount];
            Readers = new int[holdableCount];
            Targets = new object?[ownValueCount];
            TargetHolderAt = new int[ownValueCount];
        }

        /// <summary>
        /// Whether the base has ended, and is no longer among the live bases
        /// </summary>
        internal bool Ended;
        /// <summary>
        /// The live base made after this one, while this one is live, or <c>null</c> where this one is the newest
        /// </summary>
        internal Base? Newer;
        /// <summary>
        /// The live base made before this one, while this one is live, or <c>null</c> where this one is the oldest
        /// </summary>
        internal Base? Older;
        /// <summary>
        /// Where the base stands among the holders of the part it holds at each index, so that it is taken out of them without a search
        /// </summary>
        internal readonly int[] PartHolderAt;
        internal readonly ObservableExpression?[] Parts;
        /// <summary>
        /// Whether a change the query is taking concerns a value or part the base holds, and which, with what each asks of the units holding it
        /// </summary>
        internal bool Pending;
        internal List<(int Holdable, long Wanted)>? PendingHoldables;
        internal readonly int[] Readers;
        /// <summary>
        /// The contents of each value of the lambda's own the base listens to, through the listener's one handler to each
        /// </summary>
        internal readonly object?[] Targets;
        /// <summary>
        /// Where the base stands among the holders of the contents of each value of the lambda's own it listens to, so that it is taken out of them without a search
        /// </summary>
        internal readonly int[] TargetHolderAt;
        /// <summary>
        /// Whether the base is among those whose values and parts no unit holds are let go of, or which ends where it has no unit, as the take under way ends
        /// </summary>
        internal bool Touched;
        internal int Units;
        internal readonly object?[] Values;
        /// <summary>
        /// Raised at every change to <see cref="Values"/> or <see cref="Parts"/>, so that a state copied from the base is known to be stale
        /// </summary>
        internal int Version;
    }

    /// <summary>
    /// Which base a unit is on and the values and parts of it the unit does not hold, kept for a unit not on the primary base or holding less than all of it
    /// </summary>
    sealed class Place
    {
        /// <summary>
        /// The base the unit is on, or <c>null</c> where its arrival's evaluation ended past the lambda before it was on any
        /// </summary>
        internal Base? Base;
        internal long Mask;
        internal long[]? WideMask;
    }

    /// <summary>
    /// The listener's one subscription to a shared part, and the bases holding it
    /// </summary>
    sealed class PartHold(int part)
    {
        internal readonly List<Base> Holders = [];
        internal readonly int Part = part;
        internal ObservableExpressionSubscription? Subscription;
    }

    /// <summary>
    /// The listener's one handler to the contents of a value of the lambda's own, and the bases holding that value, each with the index of the value
    /// </summary>
    sealed class PinTarget(ElementListener<TElement, TResult> listener, object target)
    {
        internal NotifyCollectionChangedEventHandler? CollectionHandler;
        internal EventHandler<NotifyDictionaryChangedEventArgs<object?, object?>>? DictionaryHandler;
        internal readonly List<(Base Base, int Pin)> Holders = [];
        internal readonly object Target = target;

        internal void CollectionChanged(object? sender, NotifyCollectionChangedEventArgs e) =>
            listener.PinTargetChanged(Target);

        internal void DictionaryChanged(object? sender, NotifyDictionaryChangedEventArgs<object?, object?> e) =>
            listener.PinTargetChanged(Target);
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
        /// <summary>
        /// The slots of the record of the unit this thread last evaluated which that evaluation decided against every branch of, which the unit lets go of only at its own commit of that evaluation, and not at all where nothing commits it
        /// </summary>
        internal List<(object?[] Record, int Slot, int Span)>? Decided;
        /// <summary>
        /// The values the evaluations of the unit this thread holds made again replaced or found equal, which the unit disposes of only after its own commit of those evaluations has been announced, or once it is clear nothing is committed
        /// </summary>
        internal List<object>? Replaced;
    }

    const long always = -1;
    const int elementChanged = 0;
    const int elementReheard = 3;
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
    /// <summary>
    /// A change of something units read through their links
    /// </summary>
    const int targetChanged = 5;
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
            if (!sites[i].IsOfArgumentAlone && sites[i].Link < 0 && !sites[i].IsContentsOfPin && !sites[i].IsContentsOfConstant && sites[i].DeferredGroup > 0 && sites[i].DeferredGroup <= groups.Length)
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

    static bool[] GroupsWithOperandTargets(DirectEvaluator evaluator)
    {
        var groups = new bool[evaluator.DeferredGroupCount];
        var sites = evaluator.Sites!;
        for (var i = 0; i < sites.Length; ++i)
            if ((sites[i].IsContentsOfPin || sites[i].IsContentsOfConstant) && sites[i].DeferredGroup > 0 && sites[i].DeferredGroup <= groups.Length)
                groups[sites[i].DeferredGroup - 1] = true;
        return groups;
    }

    static long ContentsWanted(DirectEvaluator evaluator)
    {
        var sites = evaluator.Sites!;
        var wanted = 0L;
        for (var i = 0; i < sites.Length; ++i)
            if (sites[i].IsArgumentAsCollection)
                wanted |= sites[i].DeferredGroup == 0 ? always : GroupBit(sites[i].DeferredGroup - 1);
        return wanted;
    }

    static int OwnValueCountOf(DirectEvaluator evaluator) =>
        evaluator.Shared.Length == 0 ? evaluator.FixedSubexpressions.Length : evaluator.Shared[0].ValueOffset - evaluator.ValueOffset;

    static int HoldableCountOf(DirectEvaluator evaluator) =>
        OwnValueCountOf(evaluator) + evaluator.Shared.Length;

    static int[][]?[] HoldableReleases(DirectEvaluator evaluator)
    {
        var own = OwnValueCountOf(evaluator);
        var releases = new int[][]?[HoldableCountOf(evaluator)];
        foreach (var (pin, paths) in evaluator.PinReleases)
            releases[pin] = paths;
        foreach (var (part, paths) in evaluator.PartReleases)
            releases[own + part] = paths;
        return releases;
    }

    static DirectSubscriptionSite[]?[] PinTargetSites(DirectEvaluator evaluator)
    {
        var own = OwnValueCountOf(evaluator);
        var found = new List<DirectSubscriptionSite>?[own];
        var sites = evaluator.Sites!;
        for (var i = 0; i < sites.Length; ++i)
            if (sites[i].IsContentsOfPin && sites[i].ValueIndex - evaluator.ValueOffset is var pin && pin >= 0 && pin < own)
                (found[pin] ??= []).Add(sites[i]);
        var pinSites = new DirectSubscriptionSite[]?[own];
        for (var pin = 0; pin < own; ++pin)
            pinSites[pin] = found[pin] is { } list ? [.. list] : null;
        return pinSites;
    }

    static long[] PinTargetWanted(DirectEvaluator evaluator)
    {
        var own = OwnValueCountOf(evaluator);
        var wanted = new long[own];
        var sites = evaluator.Sites!;
        for (var i = 0; i < sites.Length; ++i)
            if (sites[i].IsContentsOfPin && sites[i].ValueIndex - evaluator.ValueOffset is var pin && pin >= 0 && pin < own)
                wanted[pin] |= sites[i].DeferredGroup == 0 ? always : GroupBit(sites[i].DeferredGroup - 1);
        return wanted;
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
    /// The state every evaluation of the lambda for a unit is made with, one at a time, whose values and parts mirror the base of the unit being evaluated, as <see cref="mirrored"/> says
    /// </summary>
    readonly object?[] scratch = evaluator.CreateState();
    /// <summary>
    /// What the contents of the lambda's constants announce through, each with what it announces, listened to for every unit from the first arrival on and let go of as the listener is released
    /// </summary>
    List<(object Target, DirectSubscriptionKind Kind, Delegate Handler)>? baseTargets;
    /// <summary>
    /// The newest live base, which an arrival is evaluated on, the live bases being linked in the order they were made, so that one ends without a search
    /// </summary>
    Base? newest;
    readonly bool canReachBeyond = ReachesBeyond(evaluator);
    NotifyCollectionChangedEventHandler? elementCollectionChangedHandler;
    EventHandler<NotifyDictionaryChangedEventArgs<object?, object?>>? elementDictionaryChangedHandler;
    PropertyChangedEventHandler? elementPropertyChangedHandler;
    /// <summary>
    /// Whether an evaluation of the lambda is under way, within which no other may begin
    /// </summary>
    bool evaluating;
    /// <summary>
    /// The element whose arrival is being evaluated, while it is, so that a change it announces of a member the evaluation reads is told apart
    /// </summary>
    object? arriving;
    /// <summary>
    /// Whether the element whose arrival is being evaluated announced a change of a member the lambda reads during the evaluation
    /// </summary>
    bool arrivingChanged;
    readonly bool[] groupsReachingBeyond = GroupsReachingBeyond(evaluator);
    readonly string?[] namesRead = NamesRead(evaluator);
    /// <summary>
    /// For each name in <see cref="namesRead"/>, the operands not always evaluated within which the member is read, or <see cref="always"/> where it is read outside every one
    /// </summary>
    readonly long[] groupsReading = GroupsReading(evaluator, NamesRead(evaluator));
    /// <summary>
    /// The base the first arrival made, which a unit with no <see cref="Place"/> is on, holding all of it; <c>null</c> once it has ended, until an arrival makes another
    /// </summary>
    Base? primary;
    /// <summary>
    /// Whether the contents of the lambda's constants have been listened to, which they are from the first arrival on
    /// </summary>
    bool prepared;
    /// <summary>
    /// The marks of every operand not always evaluated, as they lie in a unit's own word before they are shifted to their place in it, or nothing where the lambda has more such operands than a word has room for
    /// </summary>
    readonly long groupsInWord = evaluator.DeferredGroupCount <= wordCapacity ? (1L << evaluator.DeferredGroupCount) - 1 : 0;
    /// <summary>
    /// The operands not always evaluated which the last evaluation for each unit sharing the states entered, kept only where a member of the element is read within one and the unit has no word of its own with room for them, which only a thread holding the owning query's lock touches
    /// </summary>
    Dictionary<object, long>? reached;
    /// <summary>
    /// What the units read through their links, each with its readers, which only the thread with the owning query's turn reads or writes
    /// </summary>
    Dictionary<object, FollowedTarget>? followed;
    /// <summary>
    /// For each unit which reads something through a link, what it is registered with as a reader, link by link, which only the thread with the owning query's turn reads or writes
    /// </summary>
    Dictionary<object, FollowedTarget?[]>? registered;
    /// <summary>
    /// The record of what the lambda holds for each unit, made by the first evaluation of the unit which holds something, which the evaluation reads and writes in place and which is disposed of once, when the unit is forgotten or the listener released
    /// </summary>
    Dictionary<object, object?[]>? records;

    /// <summary>
    /// The bits of the held slots a change of an element's own contents makes again, or none where the lambda makes no value from its element's contents
    /// </summary>
    readonly long argumentRemakes = ArgumentRemakes(evaluator);

    /// <summary>
    /// The elements which announced a change of their contents since the owning query last took a change of each, noted by the thread told of the change before it is handed to the turn, so that the take marks what the change makes again in the unit's record
    /// </summary>
    HashSet<object>? contentsAnnounced;
#if IS_NET_9_0_OR_GREATER
    readonly Lock contentsAnnouncedAccess = new();
#else
    readonly object contentsAnnouncedAccess = new();
#endif
    readonly object recordsAccess = new();
    readonly bool recordsReached = ReadsWithinAnOperandNotAlwaysEvaluated(evaluator) || Array.IndexOf(GroupsWithOperandTargets(evaluator), true) >= 0;
    readonly bool[] groupsWithOperandTargets = GroupsWithOperandTargets(evaluator);
    readonly bool hasOperandTargets = Array.IndexOf(GroupsWithOperandTargets(evaluator), true) >= 0;
    bool[]? operandGroupsHeard;
    bool reevaluationPending;
    int released;
    /// <summary>
    /// Which base each unit not on the primary base, or holding less than all of it, is on, and what of it the unit does not hold, which only the thread with the owning query's turn reads or writes
    /// </summary>
    Dictionary<object, Place>? places;
    /// <summary>
    /// The listener's one subscription to each shared part a base holds, with the bases holding it
    /// </summary>
    Dictionary<ObservableExpression, PartHold>? partHolds;
    /// <summary>
    /// The listener's one handler to the contents of each value of the lambda's own a base holds, with the bases holding it
    /// </summary>
    Dictionary<object, PinTarget>? pinTargets;
    /// <summary>
    /// The shared parts which announced a change, and the contents of values bases hold which announced one, since the owning query last took such a change, which any thread may add to
    /// </summary>
    HashSet<object>? pending;
    /// <summary>
    /// The set of what announced a change which the last take emptied, kept for the next to fill, so that taking such changes allocates nothing once the sets are made
    /// </summary>
    HashSet<object>? pendingSpare;
    readonly object pendingAccess = new();
    /// <summary>
    /// The bases holding something a change the owning query is taking concerns
    /// </summary>
    readonly List<Base> pendingBases = [];
    /// <summary>
    /// The parts which units joining their bases replaced within the take under way, each with the base which held it, let go of once the take has committed and announced what replaced them
    /// </summary>
    List<(Base On, int Index, ObservableExpression Part)>? replacedParts;
    /// <summary>
    /// What units which left within the take under way held, and the observations they were observed apart by, disposed of once the take has committed and announced their leaving
    /// </summary>
    List<(object?[]? Record, IObservableExpression<TElement, TResult>? Observation)>? retired;
    /// <summary>
    /// The bases whose units let go of something, or left, within the take under way
    /// </summary>
    readonly List<Base> touched = [];
    /// <summary>
    /// The base <see cref="scratch"/> mirrors, at <see cref="mirroredVersion"/>, unless <see cref="scratchDirty"/>; <c>null</c> with the scratch clean where it mirrors no base, every value and part a hole
    /// </summary>
    Base? mirrored;
    int mirroredVersion;
    bool scratchDirty = true;
    readonly int valueCount = evaluator.FixedSubexpressions.Length;
    /// <summary>
    /// How many values nothing announces the lambda reads itself, the parts' inputs following them in its state
    /// </summary>
    readonly int ownValueCount = OwnValueCountOf(evaluator);
    /// <summary>
    /// How many values and parts a unit may hold: each value of the lambda's own, then each shared part
    /// </summary>
    readonly int holdableCount = HoldableCountOf(evaluator);
    /// <summary>
    /// For each value and part a unit may hold, the paths of arms of the places the lambda reads it, where it reads it only inside branches; a unit lets go of it once its evaluation decided against every one
    /// </summary>
    readonly int[][]?[] holdableReleases = HoldableReleases(evaluator);
    /// <summary>
    /// For each value of the lambda's own, the sites attached to its contents, or <c>null</c> where there are none
    /// </summary>
    readonly DirectSubscriptionSite[]?[] pinTargetSites = PinTargetSites(evaluator);
    /// <summary>
    /// For each value of the lambda's own, what a change of its contents asks of the units holding it
    /// </summary>
    readonly long[] pinTargetWanted = PinTargetWanted(evaluator);
    readonly bool[] maskWork = new bool[HoldableCountOf(evaluator)];
    readonly bool[] filledWork = new bool[HoldableCountOf(evaluator)];
    readonly bool[] unresolvedPartsWork = new bool[evaluator.Shared.Length];
    readonly bool[] takenWork = new bool[evaluator.Shared.Length];
    /// <summary>
    /// A record with nothing in it, given to an evaluation of a unit which has none, so that an evaluation which makes nothing allocates nothing
    /// </summary>
    object?[]? spareRecord;
    readonly DirectSubscriptionSite[] sitesOfArgumentItself = SitesOfArgumentItself(evaluator);
    readonly long contentsWanted = ContentsWanted(evaluator);
    /// <summary>
    /// What threads evaluating for changes held and let go of, each keeping its state for the next, taken and given back by exchange so that no thread waits for another; made with the listener, so that every one given back is where <see cref="Release"/> looks
    /// </summary>
    readonly Taking?[] spares = new Taking?[Math.Min(Environment.ProcessorCount, 8)];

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
        if (observation is ObservableExpression interrupted)
            interrupted.EvaluateIfInterrupted();
        var (observedFault, result) = observation.Evaluation;
        fault = observedFault;
        return result;
    }

    /// <summary>
    /// Begins an evaluation for a change of a unit, with the owning query's lock held
    /// </summary>
    internal Change Begin(object unit) =>
        new() { Apart = apart is { } observed && observed.TryGetValue(unit, out var one) ? one.Observation : null };

    void IEvaluationAnnouncer.ClearPendingNotification() =>
        Volatile.Write(ref reevaluationPending, false);

    /// <summary>
    /// Keeps what a thread took to evaluate with for the next, or lets go of what its state shares, where the thread is done with it and holds no unit with it
    /// </summary>
    internal void GiveBackTaking(Taking taking) =>
        GiveBack(taking);

    /// <summary>
    /// Begins what the thread which has the owning query's turn evaluates for changes with: one state, which it keeps between evaluations and gives back with <see cref="EndRun"/>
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
    /// Determines whether a unit is observed apart, with the owning query's lock held
    /// </summary>
    internal bool IsObservedApart(object unit) =>
        apart is { } observed && observed.ContainsKey(unit);

    /// <summary>
    /// Determines whether the lambda's held slots made, for the unit specified, the value specified or a value a part or field of it holds, so that the observer will dispose of it, in the owning query's turn
    /// </summary>
    internal bool Made(object unit, object value)
    {
        var disposed = evaluator.DisposedHeldSlots;
        if (disposed.Length == 0)
            return false;
        object?[]? record;
        using (OwedInterrupts.EnterLeaf(recordsAccess))
            record = records is { } recorded && recorded.TryGetValue(unit, out var kept) ? kept : null;
        if (record is null)
            return apart is { } observed && observed.TryGetValue(unit, out var one) && one.Observation is IRelinquishesMade made && made.Made(value);
        for (var i = 0; i < disposed.Length; ++i)
            if (DirectRemake.HeldIn(record[disposed[i]]) is { } held && !ReferenceEquals(held, DirectObservableExpression.Unresolved) && held is not DirectSlotFault && DirectRemake.HoldsInstance(value, held))
                return true;
        return false;
    }

    void Dispatch(int kind, object? target, long wanted)
    {
        switch (kind)
        {
            case elementChanged:
                owner.ElementChanged(target!, wanted);
                break;
            case senderChanged:
                owner.SenderChanged(target!, wanted);
                break;
            case unitChanged:
                owner.UnitChanged(target!);
                break;
            case targetChanged:
                owner.TargetChanged(target!, wanted);
                break;
            case elementReheard:
                owner.ElementReheard(target!);
                break;
            default:
                owner.SharedChanged(wanted);
                break;
        }
    }

    void ElementCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e) =>
        ElementContentsChanged(sender);

    void ElementDictionaryChanged(object? sender, NotifyDictionaryChangedEventArgs<object?, object?> e) =>
        ElementContentsChanged(sender);

    void ElementContentsChanged(object? sender)
    {
        if (argumentRemakes != 0 && sender is not null)
            using (OwedInterrupts.EnterLeaf(contentsAnnouncedAccess))
                (contentsAnnounced ??= new(ReferenceEqualityComparer.Instance)).Add(sender);
        NoteArrivingChanged(sender);
        if (sender is null)
            Enter(sharedChanged, null, always);
        else
            Enter(senderChanged, sender, contentsWanted);
    }

    void ElementPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        var wanted = Wanted(e.PropertyName);
        if (wanted == 0)
            return;
        NoteArrivingChanged(sender);
        if (sender is null)
            Enter(sharedChanged, null, always);
        else
            Enter(senderChanged, sender, wanted);
    }

    /// <summary>
    /// Notes that the element whose arrival is being evaluated announced a change of a member the lambda reads during the evaluation, where it did
    /// </summary>
    void NoteArrivingChanged(object? sender)
    {
        if (evaluating && sender is not null && ReferenceEquals(sender, arriving))
            arrivingChanged = true;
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
            ElementListenerSeams.EvaluatedBeforeListening?.Invoke(unit);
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
    /// Has the owning query take a change on the calling thread, unless that thread is taking arrivals, in which case the change is left until it has
    /// </summary>
    void Enter(int kind, object? target, long wanted)
    {
        if (Volatile.Read(ref released) != 0)
            return;
        using var call = OwedInterrupts.ThrowFree(collectionObserver, "a change of an element");
        try
        {
            Dispatch(kind, target, wanted);
        }
        catch (ThreadInterruptedException ex)
        {
            OweChange(ex, kind, target, wanted);
        }
        call.Done();
    }

    /// <summary>
    /// Owes the owning query a change an interrupt of the thread kept from being entered, and the thread the interrupt; a change entered twice is taken twice, which costs an evaluation and nothing else
    /// </summary>
    void OweChange(ThreadInterruptedException interrupt, int kind, object? target, long wanted)
    {
        OwedInterrupts.Owe(interrupt);
        engine.Owed.Owe(this, () => Enter(kind, target, wanted));
    }

    /// <summary>
    /// Evaluates the lambda for a unit which has arrived, with the owning query's lock held, yielding the default of its type where it throws
    /// </summary>
    /// <remarks>
    /// Nothing the lambda reads is read before the first unit arrives, as nothing is where an observation of each is built. The values it reads which nothing announces a change to are resolved again for each arrival, as they are for each observation: where they are no longer what the states were made with, the unit is observed apart, unless nothing shares the states, which are then made again with the values as they are. Where the element announces a change of a member the lambda reads during the evaluation, the evaluation is made again before its result is yielded, as one for a change is, so that no result read across the change is held; where that goes on for <see cref="ObservableExpression.UnsettledEvaluationLimit"/> evaluations in a row, the unit is held as never having settled
    /// </remarks>
    internal TResult EvaluateArriving(TElement element, object unit, out Exception? fault) =>
        EvaluateArriving(element, unit, ref Unsafe.NullRef<long>(), out fault);

    /// <summary>
    /// Evaluates the lambda for a unit which has arrived as <see cref="EvaluateArriving(TElement, object, out Exception?)"/> does, the operands the evaluation entered being kept in the unit's own word where that has room for them
    /// </summary>
    internal TResult EvaluateArriving(TElement element, object unit, ref long word, out Exception? fault)
    {
        if (evaluating)
        {
            OnNoBase(unit);
            throw new InvalidOperationException("an element arrived within an evaluation of the lambda for another, which the owning query's turn is to have kept from happening");
        }
        if (!prepared)
        {
            prepared = true;
            ListenToBaseTargets();
        }
        if (isValueType && IsItselfFollowed(element))
            return ObserveApart(unit, ref word, element, false, out fault);
        TResult result;
        bool reachedBeyond;
        bool subscribed;
        var noted = EvaluationLine.Note(this, unit, 1);
        arriving = isValueType ? null : element;
        arrivingChanged = false;
        try
        {
            try
            {
                result = EvaluateUnit(element, unit, true, null, out fault, out reachedBeyond, out subscribed);
            }
            finally
            {
                EvaluationLine.Unnote(noted);
            }
            if (!reachedBeyond && evaluator.LinkCount != 0)
                subscribed |= SettleArriving(unit, scratch, ref result, ref fault);
            var rounds = 1;
            while ((subscribed || arrivingChanged) && !OwedInterrupts.IsInterrupt(fault))
            {
                arrivingChanged = false;
                if (++rounds > ObservableExpression.UnsettledEvaluationLimit)
                {
                    fault = NeverSettled(element);
                    result = default!;
                    break;
                }
                var renoted = EvaluationLine.Note(this, unit, 1);
                try
                {
                    result = EvaluateUnit(element, unit, false, null, out fault, out reachedBeyond, out subscribed);
                }
                finally
                {
                    EvaluationLine.Unnote(renoted);
                }
                if (!reachedBeyond && evaluator.LinkCount != 0)
                    subscribed |= SettleArriving(unit, scratch, ref result, ref fault);
            }
        }
        finally
        {
            arriving = null;
            arrivingChanged = false;
        }
        if (reachedBeyond)
            return ObserveApart(unit, ref word, element, true, out fault);
        if (recordsReached)
            Record(unit, ref word, Reached(scratch));
        return result;
    }

    /// <summary>
    /// Determines whether a value an arrival pinned is the one the base holds without running any code of the consumer's, since joining a base is the listener's own business: an object by reference, a string by ordinal comparison, and a value of a primitive type, an enum, or one of the runtime's own value types listed by IsEqualByTheRuntime by its default equality, which is the runtime's; a value of any other value type, or a fault pinned in the slot, is taken as another, so that the unit is observed apart or the base made again; the same notion by which a shared observation is found, so that a unit agreeing with its base finds the part the base holds
    /// </summary>
    /// <remarks>
    /// A unit reading another value than its base holds goes to a base of its own rather than apart
    /// </remarks>
    static bool IsSamePin(object? read, object? held) =>
        SharedSubexpression.PinnedAlike(read, held);

    /// <summary>
    /// Yields the base which was made last of those which have not ended, which an arrival is evaluated on, or <c>null</c> where none is live
    /// </summary>
    Base? Newest =>
        newest;

    /// <summary>
    /// Records, where the listener holds anything, that a unit whose arrival ended before it was placed is on no base and holds nothing, so that it is evaluated again as an arrival and its departure leaves every base as it was, where a unit with no place recorded is taken as being on the primary base; where the listener holds nothing, no unit is counted on any base and nothing is recorded
    /// </summary>
    void OnNoBase(object unit)
    {
        if (holdableCount != 0)
            (places ??= new(ReferenceEqualityComparer.Instance))[unit] = new Place();
    }

    Place? PlaceOf(object unit) =>
        places is { } kept && kept.TryGetValue(unit, out var place) ? place : null;

    (int First, int Count) ValuesOf(int holdable)
    {
        if (holdable < ownValueCount)
            return (holdable, 1);
        var part = evaluator.Shared[holdable - ownValueCount];
        return (part.ValueOffset - evaluator.ValueOffset, part.Evaluator.FixedSubexpressions.Length);
    }

    bool IsMasked(Place? place, int holdable) =>
        place is not null && (place.WideMask is { } wide ? (wide[holdable >> 6] & 1L << (holdable & 63)) != 0 : (place.Mask & 1L << holdable) != 0);

    /// <summary>
    /// Evaluates the lambda for a unit with <see cref="scratch"/> mirroring its base, less what the unit does not hold, and then decides which base it is on: an arrival, or a unit whose arrival's evaluation ended past the lambda, is evaluated on the newest base, holding none of it
    /// </summary>
    /// <remarks>
    /// The unit's eager shared parts which it does not hold are taken before the lambda is evaluated, as an observation takes them as it is built; one whose taking throws is the unit's fault, and the lambda is not evaluated. An evaluation which ends past the lambda lets go of what it took and leaves every base as it was
    /// </remarks>
    TResult EvaluateUnit(TElement element, object unit, bool arriving, Taking? taking, out Exception? fault, out bool reachedBeyond, out bool subscribed)
    {
        if (evaluating)
            throw new InvalidOperationException("an evaluation of the lambda began within another, which the owning query's turn is to have kept from happening");
        if (holdableCount == 0)
            return EvaluateWith(scratch, element, unit, out fault, out reachedBeyond, out subscribed, taking);
        var place = arriving ? null : PlaceOf(unit);
        if (place is { Base: null })
            arriving = true;
        var on = arriving ? Newest : place?.Base ?? primary;
        var mask = maskWork;
        for (var i = 0; i < mask.Length; ++i)
            mask[i] = arriving || IsMasked(place, i);
        Mirror(on, unit);
        var masked = false;
        for (var i = 0; i < mask.Length; ++i)
            if (mask[i])
            {
                masked = true;
                Clear(i);
            }
        if (masked)
            scratchDirty = true;
        var shared = evaluator.Shared;
        var unresolved = unresolvedPartsWork;
        for (var i = 0; i < shared.Length; ++i)
            unresolved[i] = scratch[shared[i].Slot] is not ObservableExpression;
        TResult result;
        var evaluated = true;
        try
        {
            Exception? eagerFault = null;
            for (var i = 0; i < shared.Length && eagerFault is null; ++i)
                if (shared[i].Eager && unresolved[i])
                    try
                    {
                        scratch[shared[i].Slot] = shared[i].Acquire(scratch);
                    }
                    catch (Exception ex) when (ex is not ThreadAbortException)
                    {
                        eagerFault = ex;
                    }
            if (eagerFault is null)
                result = EvaluateWith(scratch, element, unit, out fault, out reachedBeyond, out subscribed, taking);
            else
            {
                evaluated = false;
                BeginEvaluation(scratch, taking);
                fault = eagerFault;
                result = default!;
                reachedBeyond = false;
                subscribed = false;
            }
        }
        catch
        {
            LetGoOfTaken();
            if (arriving && place is null)
                OnNoBase(unit);
            throw;
        }
        Decide(unit, place, on, arriving, evaluated, ref subscribed);
        return result;
    }

    /// <summary>
    /// Makes <see cref="scratch"/> mirror a base, or no base, copying the base's values and parts unless it mirrors that base as it is now; a part is borrowed, the scratch holding nothing of it
    /// </summary>
    void Mirror(Base? on, object unit)
    {
        if (!scratchDirty && ReferenceEquals(mirrored, on) && (on is null || mirroredVersion == on.Version))
            return;
        var shared = evaluator.Shared;
        if (on is null)
        {
            Array.Fill(scratch, DirectObservableExpression.Unresolved, evaluator.ValueOffset, valueCount);
            for (var i = 0; i < shared.Length; ++i)
            {
                scratch[shared[i].Slot] = DirectObservableExpression.Unresolved;
                scratch[shared[i].Slot + 1] = DirectObservableExpression.Unresolved;
            }
            mirroredVersion = 0;
        }
        else
        {
            Array.Copy(on.Values, 0, scratch, evaluator.ValueOffset, valueCount);
            for (var i = 0; i < shared.Length; ++i)
            {
                scratch[shared[i].Slot] = (object?)on.Parts[i] ?? DirectObservableExpression.Unresolved;
                scratch[shared[i].Slot + 1] = DirectObservableExpression.Unresolved;
            }
            mirroredVersion = on.Version;
        }
        mirrored = on;
        scratchDirty = false;
        ElementListenerSeams.Mirrored?.Invoke(unit);
    }

    /// <summary>
    /// Makes a value or part a hole in <see cref="scratch"/>, a part's inputs with it
    /// </summary>
    void Clear(int holdable)
    {
        var (first, count) = ValuesOf(holdable);
        Array.Fill(scratch, DirectObservableExpression.Unresolved, evaluator.ValueOffset + first, count);
        if (holdable >= ownValueCount)
            scratch[evaluator.Shared[holdable - ownValueCount].Slot] = DirectObservableExpression.Unresolved;
    }

    bool IsFilled(int holdable) =>
        holdable < ownValueCount ? !ReferenceEquals(scratch[evaluator.ValueOffset + holdable], DirectObservableExpression.Unresolved) : scratch[evaluator.Shared[holdable - ownValueCount].Slot] is ObservableExpression;

    /// <summary>
    /// Determines whether what an evaluation read of a value or a part's inputs is what a base holds, a part which pins nothing being the same for every base
    /// </summary>
    bool Agrees(Base on, int holdable)
    {
        var (first, count) = ValuesOf(holdable);
        for (var i = 0; i < count; ++i)
            if (!IsSamePin(scratch[evaluator.ValueOffset + first + i], on.Values[first + i]))
                return false;
        return true;
    }

    /// <summary>
    /// Puts what an evaluation read of a value or a part's inputs in a base, yielding whether that changed anything
    /// </summary>
    bool Fill(Base on, int holdable)
    {
        var (first, count) = ValuesOf(holdable);
        var changed = false;
        for (var i = first; i < first + count; ++i)
        {
            var read = scratch[evaluator.ValueOffset + i];
            if (!IsSamePin(read, on.Values[i]))
                changed = true;
            on.Values[i] = read;
        }
        return changed;
    }

    /// <summary>
    /// Lets go of every part an evaluation took for itself, which no base holds, where the evaluation ended past the lambda
    /// </summary>
    void LetGoOfTaken()
    {
        scratchDirty = true;
        var shared = evaluator.Shared;
        for (var i = 0; i < shared.Length; ++i)
            if (unresolvedPartsWork[i] && scratch[shared[i].Slot] is ObservableExpression taken)
            {
                scratch[shared[i].Slot] = DirectObservableExpression.Unresolved;
                ReleaseHold(i, taken);
            }
    }

    /// <summary>
    /// Decides, after an evaluation of a unit, which base the unit is on and what of it the unit holds: it lets go of what the evaluation decided against every place of; where what it read anew agrees with its base, it joins the base, filling its holes, and otherwise it goes to a new base holding what it holds, which becomes the newest, leaving the base it was on; a part the evaluation took is kept by the base the unit is on, or let go of where that base holds it already
    /// </summary>
    /// <remarks>
    /// No consumer code runs here but what letting go of a part runs, whose throw is reported by its role and goes no further, so that the counts, the masks and the holds end consistent and the unit's result stands
    /// </remarks>
    void Decide(object unit, Place? place, Base? on, bool arriving, bool evaluated, ref bool subscribed)
    {
        ElementListenerSeams.Deciding?.Invoke(true);
        try
        {
            var mask = maskWork;
            var filled = filledWork;
            var taken = takenWork;
            var shared = evaluator.Shared;
            for (var i = 0; i < mask.Length; ++i)
                filled[i] = mask[i] && IsFilled(i);
            for (var i = 0; i < shared.Length; ++i)
                if (taken[i] = unresolvedPartsWork[i] && scratch[shared[i].Slot] is ObservableExpression)
                    scratchDirty = true;
            if (!arriving && on is not null && evaluated && evaluator.ArmCount != 0)
                for (var i = 0; i < mask.Length; ++i)
                    if (!mask[i] && holdableReleases[i] is { } paths && IsDecidedAgainst(paths, scratch))
                    {
                        mask[i] = true;
                        if (--on.Readers[i] == 0)
                            Touch(on);
                    }
            var differs = on is null;
            for (var i = 0; i < mask.Length && !differs; ++i)
                differs = filled[i] && on!.Readers[i] != 0 && !Agrees(on, i);
            var after = differs ? Split(on, arriving, ref subscribed) : Join(on!, arriving, ref subscribed);
            SetPlace(unit, place, after);
        }
        finally
        {
            ElementListenerSeams.Deciding?.Invoke(false);
        }
    }

    /// <summary>
    /// Joins a unit to the base it agrees with: what it read anew fills the base's holes and replaces what is dormant, and each part the evaluation took is kept by the base, or let go of where the base holds that very part; a dormant part replaced is let go of once the take has committed
    /// </summary>
    Base Join(Base on, bool arriving, ref bool subscribed)
    {
        var mask = maskWork;
        var filled = filledWork;
        var taken = takenWork;
        var shared = evaluator.Shared;
        var changed = false;
        for (var i = 0; i < mask.Length; ++i)
        {
            if (!filled[i])
                continue;
            if (on.Readers[i] == 0)
                changed |= Fill(on, i);
            ++on.Readers[i];
            mask[i] = false;
        }
        for (var i = 0; i < shared.Length; ++i)
        {
            if (!taken[i])
                continue;
            var part = (ObservableExpression)scratch[shared[i].Slot]!;
            if (ReferenceEquals(on.Parts[i], part))
            {
                ReleaseHold(i, part);
                continue;
            }
            if (on.Parts[i] is { } dormant)
                (replacedParts ??= []).Add((on, i, dormant));
            on.Parts[i] = part;
            subscribed |= HoldPart(on, i, part);
            changed = true;
        }
        if (changed)
            ++on.Version;
        if (arriving)
            ++on.Units;
        for (var i = 0; i < ownValueCount; ++i)
            if (filled[i])
                subscribed |= RefreshPinTargets(on, i);
        return on;
    }

    /// <summary>
    /// Puts a unit on a new base, the newest, holding what the unit holds and nothing else: the values it kept from its base and those it read anew, the parts the evaluation took, and a further hold of each part of its base it holds, taken before the unit leaves that base, which it does only where it was on it
    /// </summary>
    Base Split(Base? on, bool arriving, ref bool subscribed)
    {
        var mask = maskWork;
        var filled = filledWork;
        var taken = takenWork;
        var shared = evaluator.Shared;
        var made = new Base(valueCount, shared.Length, holdableCount, ownValueCount);
        if (newest is { } older)
        {
            older.Newer = made;
            made.Older = older;
        }
        newest = made;
        if (arriving && primary is null)
            primary = made;
        for (var i = 0; i < mask.Length; ++i)
        {
            if (mask[i] && !filled[i])
                continue;
            var (first, count) = ValuesOf(i);
            if (filled[i])
                Fill(made, i);
            else
                Array.Copy(on!.Values, first, made.Values, first, count);
            made.Readers[i] = 1;
            if (i < ownValueCount)
                continue;
            var p = i - ownValueCount;
            if (taken[p])
            {
                taken[p] = false;
                var part = (ObservableExpression)scratch[shared[p].Slot]!;
                made.Parts[p] = part;
                subscribed |= HoldPart(made, p, part);
            }
            else if (on?.Parts[p] is { } borrowed)
                try
                {
                    shared[p].AddHold(borrowed);
                    made.Parts[p] = borrowed;
                    subscribed |= HoldPart(made, p, borrowed);
                }
                catch (Exception ex) when (ex is not ThreadAbortException)
                {
                    Report(ex);
                }
        }
        for (var p = 0; p < shared.Length; ++p)
            if (taken[p] && scratch[shared[p].Slot] is ObservableExpression unkept)
                ReleaseHold(p, unkept);
        made.Units = 1;
        for (var i = 0; i < ownValueCount; ++i)
            if (made.Readers[i] != 0)
                subscribed |= RefreshPinTargets(made, i);
        if (!arriving && on is not null)
        {
            for (var i = 0; i < mask.Length; ++i)
                if (!mask[i] && --on.Readers[i] == 0)
                    Touch(on);
            --on.Units;
            Touch(on);
        }
        for (var i = 0; i < mask.Length; ++i)
            mask[i] = made.Readers[i] == 0;
        return made;
    }

    /// <summary>
    /// Keeps which base a unit is on and what of it the unit does not hold, as <see cref="maskWork"/> says, keeping nothing for a unit on the primary base holding all of it
    /// </summary>
    void SetPlace(object unit, Place? place, Base on)
    {
        var mask = maskWork;
        var empty = Array.IndexOf(mask, true) < 0;
        if (ReferenceEquals(on, primary) && empty)
        {
            if (place is not null || places is { Count: > 0 })
                places?.Remove(unit);
            return;
        }
        place ??= PlaceOf(unit) ?? new Place();
        (places ??= new(ReferenceEqualityComparer.Instance))[unit] = place;
        place.Base = on;
        if (mask.Length > 64)
        {
            var wide = place.WideMask ??= new long[(mask.Length + 63) >> 6];
            Array.Clear(wide);
            for (var i = 0; i < mask.Length; ++i)
                if (mask[i])
                    wide[i >> 6] |= 1L << (i & 63);
            return;
        }
        var bits = 0L;
        for (var i = 0; i < mask.Length; ++i)
            if (mask[i])
                bits |= 1L << i;
        place.Mask = bits;
    }

    void Touch(Base on)
    {
        if (on.Touched)
            return;
        on.Touched = true;
        touched.Add(on);
    }

    /// <summary>
    /// Makes a unit leave the base it is on, letting go of what it holds of it, as it is forgotten or observed apart
    /// </summary>
    void LeaveBase(object unit)
    {
        if (holdableCount == 0)
            return;
        Place? place = null;
        var on = places is { } kept && kept.Remove(unit, out place) ? place.Base : primary;
        if (on is null || on.Units == 0)
            return;
        for (var i = 0; i < holdableCount; ++i)
            if (!IsMasked(place, i) && --on.Readers[i] == 0)
                Touch(on);
        --on.Units;
        Touch(on);
    }

    /// <summary>
    /// Ends the take under way: what units which left held and were observed apart by is disposed of, every part a unit replaced and every part no unit holds any more is let go of, every value no unit holds any more becomes a hole, and every base no unit is on ends, with the owning query's turn held, once the take has committed
    /// </summary>
    internal void EndTake()
    {
        ExceptionDispatchInfo? thrown = null;
        DisposeRetired(ref thrown);
        if (thrown is not null)
            Report(thrown.SourceException);
        LetGoOfReplacedParts();
        if (touched.Count == 0)
            return;
        var shared = evaluator.Shared;
        for (var t = 0; t < touched.Count; ++t)
        {
            var on = touched[t];
            on.Touched = false;
            if (on.Units == 0)
            {
                EndBase(on);
                continue;
            }
            var changed = false;
            for (var i = 0; i < holdableCount; ++i)
            {
                if (on.Readers[i] != 0)
                    continue;
                var (first, count) = ValuesOf(i);
                for (var j = first; j < first + count; ++j)
                    if (!ReferenceEquals(on.Values[j], DirectObservableExpression.Unresolved))
                    {
                        on.Values[j] = DirectObservableExpression.Unresolved;
                        changed = true;
                    }
                if (i < ownValueCount)
                    RefreshPinTargets(on, i);
                else if (on.Parts[i - ownValueCount] is { } part)
                {
                    LetGoOfPart(on, i - ownValueCount, part);
                    changed = true;
                }
            }
            if (changed)
                ++on.Version;
        }
        touched.Clear();
    }

    /// <summary>
    /// Ends a base: it is no longer live, it stops being the primary base where it was, and it lets go of its parts and of the contents of its values
    /// </summary>
    void EndBase(Base on)
    {
        if (!on.Ended)
        {
            on.Ended = true;
            if (on.Older is { } older)
                older.Newer = on.Newer;
            if (on.Newer is { } newer)
                newer.Older = on.Older;
            else
                newest = on.Older;
            on.Older = null;
            on.Newer = null;
        }
        if (ReferenceEquals(primary, on))
            primary = null;
        if (ReferenceEquals(mirrored, on))
            scratchDirty = true;
        for (var i = 0; i < on.Parts.Length; ++i)
            if (on.Parts[i] is { } part)
                LetGoOfPart(on, i, part);
        for (var i = 0; i < on.Targets.Length; ++i)
            if (on.Targets[i] is { } target)
            {
                on.Targets[i] = null;
                UnholdTarget(target, on, i);
            }
        ++on.Version;
    }

    /// <summary>
    /// Makes a base a holder of a part, subscribing to the part where the base is its first holder, which yields <c>true</c> where the part can change, since a change made before the subscription was heard by no one
    /// </summary>
    bool HoldPart(Base on, int index, ObservableExpression part)
    {
        var holds = partHolds ??= new(ReferenceEqualityComparer.Instance);
        if (holds.TryGetValue(part, out var hold))
        {
            on.PartHolderAt[index] = hold.Holders.Count;
            hold.Holders.Add(on);
            return false;
        }
        hold = new PartHold(index);
        on.PartHolderAt[index] = 0;
        hold.Holders.Add(on);
        holds[part] = hold;
        if (!part.CanChange)
            return false;
        hold.Subscription = part.SubscribeDependent(this);
        return true;
    }

    /// <summary>
    /// Lets go of a base's hold of a part, the last holder letting go of it before it unsubscribes from it, so that what the part's teardown meets is reported through the owner; a throw is reported by its role and goes no further; a part a unit replaced leaves the base's slot as it is, which a unit joining later in the take may have given that part again
    /// </summary>
    void LetGoOfPart(Base on, int index, ObservableExpression part, bool replaced = false)
    {
        if (!replaced)
            on.Parts[index] = null;
        ObservableExpressionSubscription? subscription = null;
        if (partHolds is { } holds && holds.TryGetValue(part, out var hold))
        {
            TakeOut(hold.Holders, on, on.PartHolderAt[index], static (moved, at, index) => moved.PartHolderAt[index] = at, index);
            if (hold.Holders.Count == 0)
            {
                holds.Remove(part);
                subscription = hold.Subscription;
            }
        }
        using var releasing = BuildingFor.Releasing(owner);
        try
        {
            try
            {
                evaluator.Shared[index].Release(part);
            }
            finally
            {
                if (subscription is not null)
                    part.UnsubscribeDependent(subscription);
            }
        }
        catch (Exception ex)
        {
            Report(ex);
        }
    }

    /// <summary>
    /// Takes a holder out of a list of holders whose order nothing relies on, by moving the last holder into its place, where the place it was given when added is where it stands; a holder standing elsewhere, as a base holding two parts at one index within a take does, is searched for
    /// </summary>
    static void TakeOut<THolder>(List<THolder> holders, THolder holder, int at, Action<THolder, int, int> standsAt, int index)
    {
        var comparer = EqualityComparer<THolder>.Default;
        if (at >= holders.Count || !comparer.Equals(holders[at], holder))
        {
            at = holders.IndexOf(holder);
            if (at < 0)
                return;
        }
        var last = holders.Count - 1;
        if (at != last)
        {
            var moved = holders[last];
            holders[at] = moved;
            standsAt(moved, at, index);
        }
        holders.RemoveAt(last);
    }

    /// <summary>
    /// Disposes of what units which left held and the observations they were observed apart by, each past what disposing of another threw, the first throw being kept and each later one reported
    /// </summary>
    void DisposeRetired(ref ExceptionDispatchInfo? thrown)
    {
        while (retired is { Count: > 0 } leaving)
        {
            retired = null;
            DisposeLeft(leaving, ref thrown);
        }
    }

    /// <summary>
    /// Disposes of what the specified units which left held and the observations they were observed apart by, each past what disposing of another threw, the first throw being kept and each later one reported
    /// </summary>
    void DisposeLeft(List<(object?[]? Record, IObservableExpression<TElement, TResult>? Observation)> leaving, ref ExceptionDispatchInfo? thrown)
    {
        for (var r = 0; r < leaving.Count; ++r)
        {
            var (record, observation) = leaving[r];
            if (record is not null)
                DisposeRecord(record, ref thrown);
            if (observation is not null)
                try
                {
                    observation.Dispose();
                }
                catch (Exception ex) when (ex is not ThreadAbortException)
                {
                    Keep(ref thrown, ex);
                }
        }
    }

    /// <summary>
    /// Lets go of every part units replaced within the take under way
    /// </summary>
    void LetGoOfReplacedParts()
    {
        while (replacedParts is { Count: > 0 } replaced)
        {
            replacedParts = null;
            for (var r = 0; r < replaced.Count; ++r)
            {
                var (on, index, part) = replaced[r];
                LetGoOfPart(on, index, part, true);
            }
        }
    }

    /// <summary>
    /// Lets go of a hold of a part which no base keeps; a throw is reported by its role and goes no further
    /// </summary>
    void ReleaseHold(int index, ObservableExpression part)
    {
        using var releasing = BuildingFor.Releasing(owner);
        try
        {
            evaluator.Shared[index].Release(part);
        }
        catch (Exception ex)
        {
            Report(ex);
        }
    }

    /// <summary>
    /// Reports something letting go threw, by the role noted for it, through the owner
    /// </summary>
    void Report(Exception exception)
    {
        var (kind, subject) = HousekeepingFaults.RoleOf(exception, ObserverFaultKind.LibraryDefect);
        owner.ReportHousekeeping(exception, kind, subject);
    }

    /// <summary>
    /// Has a base listen to the contents of a value of the lambda's own it holds, as it holds it now, or to nothing where it holds no value there or holds a fault, through the listener's one handler to each, yielding whether a handler was added, since a change made before it was heard by no one
    /// </summary>
    bool RefreshPinTargets(Base on, int pin)
    {
        if (pinTargetSites[pin] is not { } sites)
            return false;
        var value = on.Values[pin];
        var wanted = value is null || ReferenceEquals(value, DirectObservableExpression.Unresolved) || value is DirectSlotFault ? null : value;
        var current = on.Targets[pin];
        if (ReferenceEquals(current, wanted))
            return false;
        if (current is not null)
        {
            on.Targets[pin] = null;
            UnholdTarget(current, on, pin);
        }
        if (wanted is null)
            return false;
        on.Targets[pin] = wanted;
        return HoldTarget(wanted, on, pin, sites);
    }

    bool HoldTarget(object target, Base on, int pin, DirectSubscriptionSite[] sites)
    {
        var targets = pinTargets ??= new(ReferenceEqualityComparer.Instance);
        var added = false;
        if (!targets.TryGetValue(target, out var held))
        {
            held = new PinTarget(this, target);
            targets[target] = held;
            for (var i = 0; i < sites.Length; ++i)
            {
                var kind = sites[i].ResolveKind(target);
                try
                {
                    if (kind is DirectSubscriptionKind.DictionaryChanged && held.DictionaryHandler is null)
                    {
                        EventHandler<NotifyDictionaryChangedEventArgs<object?, object?>> handler = held.DictionaryChanged;
                        added |= Add(target, DirectSubscriptionRegistration.DictionaryChanged, handler, sharedChanged, null);
                        held.DictionaryHandler = handler;
                    }
                    else if (kind is DirectSubscriptionKind.CollectionChanged && held.CollectionHandler is null)
                    {
                        NotifyCollectionChangedEventHandler handler = held.CollectionChanged;
                        added |= Add(target, DirectSubscriptionRegistration.CollectionChanged, handler, sharedChanged, null);
                        held.CollectionHandler = handler;
                    }
                }
                catch (Exception ex) when (ex is not ThreadAbortException)
                {
                    HousekeepingFaults.Note(ex, ObserverFaultKind.EventAccessor, target);
                    owner.ReportHousekeeping(ex, ObserverFaultKind.EventAccessor, target);
                }
            }
            if (added && engine.IsThreadSafe)
                FirstListening.Added(null);
        }
        on.TargetHolderAt[pin] = held.Holders.Count;
        held.Holders.Add((on, pin));
        return added;
    }

    void UnholdTarget(object target, Base on, int pin)
    {
        if (pinTargets is not { } targets || !targets.TryGetValue(target, out var held))
            return;
        TakeOut<(Base Base, int Pin)>(held.Holders, (on, pin), on.TargetHolderAt[pin], static (moved, at, _) => moved.Base.TargetHolderAt[moved.Pin] = at, 0);
        if (held.Holders.Count != 0)
            return;
        targets.Remove(target);
        try
        {
            if (held.CollectionHandler is { } collectionHandler)
                Remove(target, DirectSubscriptionRegistration.CollectionChanged, collectionHandler);
        }
        catch (Exception ex) when (ex is not ThreadAbortException)
        {
            HousekeepingFaults.Note(ex, ObserverFaultKind.EventAccessor, target);
            owner.ReportHousekeeping(ex, ObserverFaultKind.EventAccessor, target);
        }
        try
        {
            if (held.DictionaryHandler is { } dictionaryHandler)
                Remove(target, DirectSubscriptionRegistration.DictionaryChanged, dictionaryHandler);
        }
        catch (Exception ex) when (ex is not ThreadAbortException)
        {
            HousekeepingFaults.Note(ex, ObserverFaultKind.EventAccessor, target);
            owner.ReportHousekeeping(ex, ObserverFaultKind.EventAccessor, target);
        }
    }

    void PinTargetChanged(object target)
    {
        using (OwedInterrupts.EnterLeaf(pendingAccess))
            (pending ??= Interlocked.Exchange(ref pendingSpare, null) ?? new(ReferenceEqualityComparer.Instance)).Add(target);
        Enter(sharedChanged, null, 0);
    }

    /// <summary>
    /// Begins the owning query's take of a change of what the lambda shares, with its turn held: each part and contents which announced a change since the last take marks the bases holding it at the time of this take, yielding whether there is anything to take, which there is not for a change of parts and contents alone where none is pending
    /// </summary>
    internal bool BeginScan(long wanted)
    {
        HashSet<object>? changed;
        using (OwedInterrupts.EnterLeaf(pendingAccess))
        {
            changed = pending;
            pending = null;
        }
        if (changed is not null)
            foreach (var one in changed)
                if (one is ObservableExpression part && partHolds is { } holds && holds.TryGetValue(part, out var hold))
                {
                    foreach (var on in hold.Holders)
                        MarkPending(on, ownValueCount + hold.Part, always);
                }
                else if (pinTargets is { } targets && targets.TryGetValue(one, out var held))
                    foreach (var (on, pin) in held.Holders)
                        MarkPending(on, pin, pinTargetWanted[pin]);
        if (changed is not null)
        {
            changed.Clear();
            Volatile.Write(ref pendingSpare, changed);
        }
        if (wanted == 0 && pendingBases.Count == 0)
            return false;
        ElementListenerSeams.Scanning?.Invoke(this);
        return true;
    }

    void MarkPending(Base on, int holdable, long wanted)
    {
        if (!on.Pending)
        {
            on.Pending = true;
            pendingBases.Add(on);
        }
        (on.PendingHoldables ??= []).Add((holdable, wanted));
    }

    /// <summary>
    /// Determines, within a take <see cref="BeginScan"/> began, whether a unit is to be evaluated for the change: one any change asks of, one observed apart, whose observation is read in its turn among the others, or one holding a part or contents which announced a change, of a base marked as holding it
    /// </summary>
    internal bool Wants(object unit, long wanted) =>
        Wants(unit, ref Unsafe.NullRef<long>(), wanted);

    /// <summary>
    /// Determines whether a unit is to be evaluated for a change of what the lambda shares as <see cref="Wants(object, long)"/> does, reading the operands the unit's last evaluation entered from the unit's own word where they are kept there
    /// </summary>
    internal bool Wants(object unit, ref long word, long wanted)
    {
        ElementListenerSeams.Scanned?.Invoke(unit);
        if (wanted == always)
            return true;
        if (apart is { } observed && observed.ContainsKey(unit))
            return true;
        if (wanted != 0 && Heeds(unit, ref word, wanted))
            return true;
        if (pendingBases.Count == 0)
            return false;
        var place = PlaceOf(unit);
        var on = place is null ? primary : place.Base;
        if (on is not { Pending: true, PendingHoldables: { } holdables })
            return false;
        for (var i = 0; i < holdables.Count; ++i)
        {
            var (holdable, asked) = holdables[i];
            if (!IsMasked(place, holdable) && (asked == always || Heeds(unit, ref word, asked)))
                return true;
        }
        return false;
    }

    /// <summary>
    /// Ends a take <see cref="BeginScan"/> began
    /// </summary>
    internal void EndScan()
    {
        for (var i = 0; i < pendingBases.Count; ++i)
        {
            pendingBases[i].Pending = false;
            pendingBases[i].PendingHoldables?.Clear();
        }
        pendingBases.Clear();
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
        var noted = EvaluationLine.Note(this, unit, taking.RoundsAskedByItself + 1);
        try
        {
            return EvaluateChange(element, taking, ref change, out fault);
        }
        finally
        {
            EvaluationLine.Unnote(noted);
            ElementListenerThread.Evaluating = taking.Outer;
            taking.EvaluatingUnit = null;
            taking.Outer = null;
        }
    }

    TResult EvaluateChange(TElement element, Taking taking, ref Change change, out Exception? fault)
    {
        if (change.Apart is { } observed)
            return Announced(observed, out fault);
        var result = EvaluateUnit(element, taking.EvaluatingUnit!, false, taking, out fault, out var reachedBeyond, out var subscribed);
        if (subscribed)
            taking.Requested = true;
        if (evaluator.LinkCount != 0 && !reachedBeyond)
        {
            if (Settle(taking.EvaluatingUnit!, scratch, out var again) is { } linkFault)
            {
                fault = linkFault;
                result = default!;
            }
            else if (again)
                taking.AskedByItself = true;
        }
        if (!reachedBeyond)
        {
            if (recordsReached)
                change.Reached = Reached(scratch);
            return result;
        }
        using (new BuildingFor(owner))
            change.Built = collectionObserver.ExpressionObserver.ObserveWithoutOptimization(lambda, element);
        var (builtFault, builtResult) = change.Built.Evaluation;
        fault = builtFault;
        return builtResult;
    }

    /// <summary>
    /// Readies a state for an evaluation: what the last one resolved through links, entered and decided is cleared
    /// </summary>
    void BeginEvaluation(object?[] state, Taking? releasing)
    {
        if (canReachBeyond)
            Array.Fill(state, DirectObservableExpression.Unresolved, evaluator.LinkOffset, evaluator.LinkCount);
        if (canReachBeyond || recordsReached)
            Array.Clear(state, evaluator.ReachedOffset, evaluator.DeferredGroupCount);
        if (evaluator.ArmCount != 0)
        {
            Array.Clear(state, evaluator.ArmOffset, evaluator.ArmCount);
            releasing?.Decided?.Clear();
        }
    }

    TResult EvaluateWith(object?[] state, TElement element, object unit, out Exception? fault, out bool reachedBeyond, out bool subscribed, Taking? releasing)
    {
        if (evaluating)
            throw new InvalidOperationException("an evaluation of the lambda began within another, which the owning query's turn is to have kept from happening");
        evaluating = true;
        try
        {
            return EvaluateWithin(state, element, unit, out fault, out reachedBeyond, out subscribed, releasing);
        }
        finally
        {
            evaluating = false;
        }
    }

    TResult EvaluateWithin(object?[] state, TElement element, object unit, out Exception? fault, out bool reachedBeyond, out bool subscribed, Taking? releasing)
    {
        ElementListenerSeams.Evaluating?.Invoke(element);
        FirstListening.Settle();
        BeginEvaluation(state, releasing);
        var kept = true;
        var record = evaluator.RecordCount == 0 ? null : RecordOf(unit, out kept);
        if (record is not null)
        {
            state[DirectEvaluator.RecordSlot] = record;
            if (argumentRemakes != 0 && TookContentsNote(element))
                DirectRemake.Mark(record, evaluator.RemakeSlots, argumentRemakes);
        }
        TResult result;
        try
        {
            try
            {
                fault = null;
                result = evaluator.Evaluate(element, state);
            }
            catch (Exception ex)
            {
                OwedInterrupts.Owe(ex);
                fault = ex;
                result = default!;
            }
            ElementListenerSeams.Evaluated?.Invoke(element);
            subscribed = hasOperandTargets && ListenToReachedOperandTargets(state);
            reachedBeyond = canReachBeyond && ReachedBeyond(state);
        }
        finally
        {
            if (record is not null)
            {
                foreach (var slot in evaluator.IgnoredSlots)
                    record[slot] = DirectObservableExpression.Unresolved;
                if (releasing is not null && evaluator.Releases.Length != 0)
                    NoteDecidedAgainst(record, state, releasing);
                if (DirectRemake.TakeWaiting(record, evaluator.WaitingSlot) is { } waiting)
                    TakeReplaced(waiting, releasing);
                state[DirectEvaluator.RecordSlot] = state;
                if (!kept)
                    Adopt(unit, record);
            }
        }
        return result;
    }

    /// <summary>
    /// Notes each slot of a unit's record whose every place the evaluation just made decided against a branch it lies in, whether the evaluation then returned or threw, for the unit to let go of at its own commit; a slot the evaluation did not reach because something threw before it is not noted
    /// </summary>
    void NoteDecidedAgainst(object?[] record, object?[] state, Taking taking)
    {
        var releases = evaluator.Releases;
        for (var i = 0; i < releases.Length; ++i)
        {
            var (slot, span, paths) = releases[i];
            if (!ReferenceEquals(record[slot], DirectObservableExpression.Unresolved) && IsDecidedAgainst(paths, state))
                (taking.Decided ??= []).Add((record, slot, span));
        }
    }

    /// <summary>
    /// Determines whether an evaluation decided against every place specified, each by an arm on its path which the evaluation's branch decided and did not enter
    /// </summary>
    bool IsDecidedAgainst(int[][] paths, object?[] state)
    {
        for (var i = 0; i < paths.Length; ++i)
        {
            var path = paths[i];
            var against = false;
            for (var j = 0; j < path.Length && !against; ++j)
                against = ReferenceEquals(state[evaluator.ArmOffset + path[j]], DirectEvaluator.ArmDecided);
            if (!against)
                return false;
        }
        return true;
    }

    /// <summary>
    /// Determines whether the evaluation this thread last made decided against a branch the unit holds something in
    /// </summary>
    internal static bool HasDecided(Taking taking) =>
        taking.Decided is { Count: > 0 } || taking.Replaced is { Count: > 0 };

    /// <summary>
    /// Yields the bits of the held slots a change of an element's own contents makes again
    /// </summary>
    static long ArgumentRemakes(DirectEvaluator evaluator)
    {
        var bits = 0L;
        var sites = evaluator.Sites!;
        for (var i = 0; i < sites.Length; ++i)
            if (sites[i].IsArgumentAsCollection)
                bits |= sites[i].RemakeBits;
        return bits;
    }

    /// <summary>
    /// Marks what a change of an element's own contents makes again in the record of its unit, where the element announced one since the owning query last took a change of it, with the owning query's turn held; the unit is given as <see langword="null"/> where the query no longer has one for the element, which only forgets the note
    /// </summary>
    internal void MarkRemakes(object element, object? unit)
    {
        if (argumentRemakes == 0 || !TookContentsNote(element) || unit is null)
            return;
        object?[]? record;
        using (OwedInterrupts.EnterLeaf(recordsAccess))
            record = records is { } recorded && recorded.TryGetValue(unit, out var kept) ? kept : null;
        if (record is not null)
            DirectRemake.Mark(record, evaluator.RemakeSlots, argumentRemakes);
    }

    /// <summary>
    /// Forgets the note that an element announced a change of its own contents, yielding whether there was one
    /// </summary>
    bool TookContentsNote(object? element)
    {
        if (element is null)
            return false;
        using (OwedInterrupts.EnterLeaf(contentsAnnouncedAccess))
            return contentsAnnounced is not null && contentsAnnounced.Remove(element);
    }

    /// <summary>
    /// Takes what an evaluation's held slots made again replaced or found equal for the unit to dispose of after its commit, or, for an evaluation made outside a take, disposes of it once the thread holds no query's change lock
    /// </summary>
    void TakeReplaced(DirectWaiting waiting, Taking? releasing)
    {
        List<object> replaced = releasing is null ? [] : releasing.Replaced ??= [];
        for (DirectWaiting? each = waiting; each is not null; each = each.Next)
            replaced.Add(each.Value);
        if (releasing is null)
            ObservableQuery.DeferUntilChangeLocksReleased(engine.Values, this, () => DisposeReleased(replaced));
    }

    /// <summary>
    /// Lets go of what the unit's last evaluation decided against, once the owning query's commit section for that evaluation has ended, so after what the commit announces is raised: each slot so decided which still holds what the evaluation found there is made unresolved, so that the next evaluation which reaches it makes or reads it afresh, except one holding what the query still publishes for the unit, as where the result the evaluation made compared equal to the one published and nothing was committed; a made value the observer disposes of is disposed of once the thread holds no query's change lock, and what the unit's evaluations made again replaced or found equal is disposed of then, whether or not anything was committed
    /// </summary>
    internal void ReleaseDecidedAfterCommit(Taking taking, object unit, object? published)
    {
        List<object>? disposing = null;
        if (taking.Replaced is { Count: > 0 } replaced)
        {
            disposing = [.. replaced];
            replaced.Clear();
        }
        if (taking.Decided is not { Count: > 0 } decided)
        {
            if (disposing is not null)
                ObservableQuery.DeferUntilChangeLocksReleased(engine.Values, this, () => DisposeReleased(disposing));
            return;
        }
        object?[]? current;
        using (OwedInterrupts.EnterLeaf(recordsAccess))
            current = records is { } recorded && recorded.TryGetValue(unit, out var record) ? record : null;
        for (var i = 0; i < decided.Count; ++i)
        {
            var (record, slot, span) = decided[i];
            var value = DirectRemake.HeldIn(record[slot]);
            if (!ReferenceEquals(record, current) || ReferenceEquals(value, DirectObservableExpression.Unresolved) || published is not null && ReferenceEquals(value, published))
                continue;
            for (var k = 0; k < span; ++k)
                record[slot + k] = DirectObservableExpression.Unresolved;
            if (value is not DirectSlotFault && Array.IndexOf(evaluator.DisposedHeldSlots, slot) >= 0)
                (disposing ??= []).Add(value!);
        }
        decided.Clear();
        if (disposing is not null)
            ObservableQuery.DeferUntilChangeLocksReleased(engine.Values, this, () => DisposeReleased(disposing));
    }

    /// <summary>
    /// Disposes of values units let go of, once nothing can hold them
    /// </summary>
    void DisposeReleased(List<object> released)
    {
        var done = 0;
        try
        {
            for (; done < released.Count; ++done)
                engine.Values.LetGoOf(released[done], this, true);
        }
        finally
        {
            released.RemoveRange(0, done);
        }
    }

    /// <summary>
    /// Yields the record of what the lambda holds for a unit, or, where the unit has none, a record with nothing in it, which the evaluation it is given to makes the unit's once it holds something
    /// </summary>
    object?[] RecordOf(object unit, out bool kept)
    {
        using (OwedInterrupts.EnterLeaf(recordsAccess))
            if (records is { } recorded && recorded.TryGetValue(unit, out var record))
            {
                kept = true;
                return record;
            }
        kept = false;
        return Interlocked.Exchange(ref spareRecord, null) ?? evaluator.CreateRecord();
    }

    /// <summary>
    /// Makes the record an evaluation of a unit with none was given the unit's where the evaluation made or read something into it, whether the evaluation returned or ended past the lambda, and otherwise keeps it for the next such evaluation; where the listener was released meanwhile, what it holds is disposed of at once, as an arrival which does not stay
    /// </summary>
    void Adopt(object unit, object?[] record)
    {
        var holds = false;
        for (var i = 1; i < record.Length; ++i)
            if (!ReferenceEquals(record[i], DirectObservableExpression.Unresolved))
            {
                holds = true;
                break;
            }
        if (!holds)
        {
            Volatile.Write(ref spareRecord, record);
            return;
        }
        using (OwedInterrupts.EnterLeaf(recordsAccess))
            if (Volatile.Read(ref released) == 0)
            {
                (records ??= new(ReferenceEqualityComparer.Instance))[unit] = record;
                return;
            }
        ExceptionDispatchInfo? thrown = null;
        DisposeRecord(record, ref thrown);
        thrown?.Throw();
    }

    /// <summary>
    /// Takes the record of what the lambda holds for a unit out of the table, where it has one
    /// </summary>
    object?[]? TakeRecord(object unit)
    {
        using (OwedInterrupts.EnterLeaf(recordsAccess))
            return records is { } recorded && recorded.Remove(unit, out var record) ? record : null;
    }

    /// <summary>
    /// Disposes of what a record holds which the observer disposes of, each past what disposing of another threw, the first throw being kept in the place specified and each later one reported
    /// </summary>
    void DisposeRecord(object?[] record, ref ExceptionDispatchInfo? thrown)
    {
        var disposed = evaluator.DisposedHeldSlots;
        for (var i = 0; i < disposed.Length; ++i)
            if (DirectRemake.HeldIn(record[disposed[i]]) is { } value && !ReferenceEquals(value, DirectObservableExpression.Unresolved) && value is not DirectSlotFault)
                engine.Values.LetGoOf(value, this);
        for (var waiting = DirectRemake.TakeWaiting(record, evaluator.WaitingSlot); waiting is not null; waiting = waiting.Next)
            engine.Values.LetGoOf(waiting.Value, this, true);
    }

    /// <summary>
    /// Lets go of what a unit which has left was observed apart by, or of its share of the states, with the owning query's lock held, what it held and the observation it was observed apart by being disposed of once the take has committed and announced its leaving; every step is taken past what an earlier one threw, the first throw being thrown once all are taken and each later one reported
    /// </summary>
    internal void Forget(object unit)
    {
        ExceptionDispatchInfo? thrown = null;
        LeaveAll(unit, ref thrown);
        if (TakeRecord(unit) is { } record)
            (retired ??= []).Add((record, null));
        if (apart is { } observed && observed.Remove(unit, out var one))
        {
            try
            {
                one.Observation.PropertyChanged -= one.Handler;
            }
            catch (Exception ex) when (ex is not ThreadAbortException)
            {
                Keep(ref thrown, ex);
            }
            (retired ??= []).Add((null, one.Observation));
        }
        else
        {
            LeaveBase(unit);
            reached?.Remove(unit);
        }
        thrown?.Throw();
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

    bool IsItselfFollowed(TElement element) =>
        ContentsKind(element) is not DirectSubscriptionKind.None;

    /// <summary>
    /// Yields the event by which an element which is itself a collection or a dictionary the lambda watches announces a change of its contents, and <see cref="DirectSubscriptionKind.None"/> for an element which is neither
    /// </summary>
    DirectSubscriptionKind ContentsKind(TElement element)
    {
        var sites = sitesOfArgumentItself;
        for (var i = 0; i < sites.Length; ++i)
            if (sites[i].ResolveKind(element) is var kind and (DirectSubscriptionKind.CollectionChanged or DirectSubscriptionKind.DictionaryChanged))
                return kind;
        return DirectSubscriptionKind.None;
    }

    bool ListensToMembers(TElement element) =>
        namesRead.Length > 0 && element is INotifyPropertyChanged;

    /// <summary>
    /// Determines whether an element announces changes the lambda is evaluated again for, of its members or, where it is itself a collection or a dictionary the lambda watches, of its contents, in which case the owning query keeps it by the element itself
    /// </summary>
    internal bool IsListenedTo(TElement element) =>
        !isValueType && (ListensToMembers(element) || IsItselfFollowed(element));

    /// <summary>
    /// Listens to an element the owning query has just begun to keep by the element itself: to its members' changes, and to its contents where it is itself a collection or a dictionary the lambda watches, by a handler of its own; where adding either handler throws, the other is taken off again before the exception leaves, so that the element is heard either wholly or not at all
    /// </summary>
    internal void Listen(TElement element)
    {
        if (!IsListenedTo(element))
            return;
        var listensToMembers = ListensToMembers(element);
        if (listensToMembers)
            try
            {
                Add(element!, DirectSubscriptionRegistration.PropertyChanged, elementPropertyChangedHandler ??= ElementPropertyChanged, senderChanged, element);
            }
            catch (Exception ex) when (HousekeepingFaults.Note(ex, ObserverFaultKind.EventAccessor, element))
            {
                throw;
            }
        if (ContentsKind(element) is var contents and not DirectSubscriptionKind.None)
            try
            {
                if (contents is DirectSubscriptionKind.DictionaryChanged)
                    Add(element!, DirectSubscriptionRegistration.DictionaryChanged, elementDictionaryChangedHandler ??= ElementDictionaryChanged, senderChanged, element);
                else
                    Add(element!, DirectSubscriptionRegistration.CollectionChanged, elementCollectionChangedHandler ??= ElementCollectionChanged, senderChanged, element);
            }
            catch (Exception ex) when (ex is not ThreadAbortException)
            {
                HousekeepingFaults.Note(ex, ObserverFaultKind.EventAccessor, element);
                if (listensToMembers)
                    try
                    {
                        Remove(element!, DirectSubscriptionRegistration.PropertyChanged, elementPropertyChangedHandler!);
                    }
                    catch (Exception undoing) when (undoing is not ThreadAbortException)
                    {
                        HousekeepingFaults.Note(undoing, ObserverFaultKind.EventAccessor, element);
                        owner.ReportHousekeeping(undoing, ObserverFaultKind.EventAccessor, element);
                    }
                throw;
            }
        if (engine.IsThreadSafe)
            FirstListening.Added(null);
    }

    /// <summary>
    /// Yields the next of the numbers by which the owning query knows the order its units were first evaluated in
    /// </summary>
    internal long NextArrival() =>
        ++arrivals;

    /// <summary>
    /// Yields the first of the specified number of the next numbers by which the owning query knows the order its units were first evaluated in, the rest following it one by one
    /// </summary>
    internal long ReserveArrivals(int count)
    {
        var first = arrivals + 1;
        arrivals += count;
        return first;
    }

    /// <summary>
    /// Determines whether the operands a unit's last evaluation entered are kept in the unit's own word, which they are where the owning query gives the unit one and the lambda has no more such operands than a word has room for
    /// </summary>
    bool KeepsInWord(ref long word) =>
        groupsInWord != 0 && !Unsafe.IsNullRef(ref word);

    TResult ObserveApart(object unit, ref long word, TElement element, bool leaving, out Exception? fault)
    {
        IObservableExpression<TElement, TResult> observation;
        using (new BuildingFor(owner))
            observation = collectionObserver.ExpressionObserver.ObserveWithoutOptimization(lambda, element);
        ObserveApart(unit, ref word, observation, leaving);
        var (observedFault, result) = observation.Evaluation;
        fault = observedFault;
        return result;
    }

    /// <summary>
    /// Observes a unit apart by the observation specified, taking the unit out of the readers of its links, out of its base where it is <paramref name="leaving"/> one, and disposing of its record, each past what another threw, the first throw being thrown once all are taken and each later one reported
    /// </summary>
    void ObserveApart(object unit, ref long word, IObservableExpression<TElement, TResult> observation, bool leaving = true)
    {
        PropertyChangedEventHandler handler = new ApartHandler(this, unit).Changed;
        observation.PropertyChanged += handler;
        (apart ??= new(ReferenceEqualityComparer.Instance)).Add(unit, (observation, handler));
        ExceptionDispatchInfo? thrown = null;
        LeaveAll(unit, ref thrown);
        if (leaving)
            LeaveBase(unit);
        if (KeepsInWord(ref word))
            Record(unit, ref word, 0);
        else
            reached?.Remove(unit);
        if (TakeRecord(unit) is { } record)
            DisposeRecord(record, ref thrown);
        thrown?.Throw();
    }

    IHousekeepingReporter IObservableExpressionDependent.HousekeepingReporter =>
        owner;

    bool IObservableExpressionDependent.ReportsHousekeeping(Exception exception, ObserverFaultKind kind, object? subject)
    {
        owner.ReportHousekeeping(exception, kind, subject);
        return true;
    }

    void IHousekeepingReporter.ReportHousekeeping(Exception exception, ObserverFaultKind kind, object? subject) =>
        owner.ReportHousekeeping(exception, kind, subject);

    void IObservableExpressionDependent.OnDependencyEvaluationChanged(ObservableExpression dependency)
    {
        using (OwedInterrupts.EnterLeaf(pendingAccess))
            (pending ??= Interlocked.Exchange(ref pendingSpare, null) ?? new(ReferenceEqualityComparer.Instance)).Add(dependency);
        if (!EvaluationAnnouncement.Enlisted(this, engine.IsThreadSafe, ref reevaluationPending))
            Enter(sharedChanged, null, 0);
    }

    void IEvaluationAnnouncer.RaiseEvaluationChanged()
    {
    }

    void IEvaluationAnnouncer.RaiseEvaluationChanging()
    {
    }

    void IEvaluationAnnouncer.RaisePendingNotification() =>
        Enter(sharedChanged, null, 0);

    /// <summary>
    /// Settles what an arrival's evaluation read through its links, yielding whether the unit is to be evaluated again, the fault of comparing a link standing for the evaluation's where comparing it threw
    /// </summary>
    bool SettleArriving(object unit, object?[] state, ref TResult result, ref Exception? fault)
    {
        if (Settle(unit, state, out var again) is not { } linkFault)
            return again;
        fault = linkFault;
        result = default!;
        return false;
    }

    static long LinkBit(int link) =>
        1L << link % 63;

    /// <summary>
    /// Compares what an evaluation just resolved through each link with what the unit is registered with, in the turn, before its result is taken: a link the same as before costs nothing more; one that moved has the unit leave the readers of what it led to and join those of what it leads to now, the first reader of something being where the listener begins to listen to it, after which the unit is to be evaluated again, since a change made between the read and the listening was heard by no one; a link the evaluation did not resolve is followed no longer. A link of a value type is the same while its new value equals the one followed, which is asked of the value's own equality, whose throw is the unit's fault, the link staying as it was
    /// </summary>
    Exception? Settle(object unit, object?[] state, out bool again)
    {
        again = false;
        var links = evaluator.LinkCount;
        var run = registered is { } runs && runs.TryGetValue(unit, out var held) ? held : null;
        Exception? fault = null;
        for (var link = 0; link < links; ++link)
        {
            var now = state[evaluator.LinkOffset + link];
            if (ReferenceEquals(now, DirectObservableExpression.Unresolved))
                now = null;
            var was = run?[link];
            if (was is null && now is null)
                continue;
            if (was is not null && now is not null)
            {
                if (ReferenceEquals(was.Source, now))
                    continue;
                if (now.GetType().IsValueType && was.Source.GetType() == now.GetType())
                {
                    bool equal;
                    try
                    {
                        equal = was.Source.Equals(now);
                    }
                    catch (Exception ex) when (ex is not ThreadAbortException)
                    {
                        fault ??= ex;
                        continue;
                    }
                    if (equal)
                        continue;
                }
            }
            if (was is not null)
            {
                Leave(unit, link, was);
                run![link] = null;
            }
            if (now is not null && Join(unit, link, now, out var first) is { } joined)
            {
                (run ??= MakeRun(unit))[link] = joined;
                again |= first;
            }
        }
        if (run is not null && Array.TrueForAll(run, one => one is null))
            registered!.Remove(unit);
        return fault;
    }

    FollowedTarget?[] MakeRun(object unit)
    {
        var run = new FollowedTarget?[evaluator.LinkCount];
        (registered ??= new(ReferenceEqualityComparer.Instance))[unit] = run;
        return run;
    }

    /// <summary>
    /// Makes a unit a reader of what one of its links leads to, listening to that with no lock held where the unit is its first reader for an event it announces, which <paramref name="first"/> says; something which announces nothing the lambda reads through the link is not followed, and a handler refused is reported, the units then hearing nothing of that event, as a refusal is
    /// </summary>
    FollowedTarget? Join(object unit, int link, object source, out bool first)
    {
        first = false;
        var sites = evaluator.Sites!;
        var property = false;
        var collection = false;
        var dictionary = false;
        for (var i = 0; i < sites.Length; ++i)
        {
            if (sites[i].Link != link)
                continue;
            switch (sites[i].ResolveKind(source))
            {
                case DirectSubscriptionKind.MemberPropertyChanged:
                case DirectSubscriptionKind.IndexerPropertyChanged:
                    property = true;
                    break;
                case DirectSubscriptionKind.CollectionChanged:
                    collection = true;
                    break;
                case DirectSubscriptionKind.DictionaryChanged:
                    dictionary = true;
                    break;
            }
        }
        if (!property && !collection && !dictionary)
            return null;
        var targets = followed ??= new(ReferenceEqualityComparer.Instance);
        if (!targets.TryGetValue(source, out var target))
            targets.Add(source, target = new(this, source));
        target.Readers.TryGetValue(unit, out var readingLinks);
        target.Readers[unit] = readingLinks | LinkBit(link);
        if (property && !target.ListensToPropertyChanged)
        {
            target.ListensToPropertyChanged = true;
            first |= ListenToTarget(target, DirectSubscriptionRegistration.PropertyChanged, (PropertyChangedEventHandler)target.PropertyChanged);
        }
        if (collection && !target.ListensToCollectionChanged)
        {
            target.ListensToCollectionChanged = true;
            first |= ListenToTarget(target, DirectSubscriptionRegistration.CollectionChanged, (NotifyCollectionChangedEventHandler)target.CollectionChanged);
        }
        if (dictionary && !target.ListensToDictionaryChanged)
        {
            target.ListensToDictionaryChanged = true;
            first |= ListenToTarget(target, DirectSubscriptionRegistration.DictionaryChanged, (EventHandler<NotifyDictionaryChangedEventArgs<object?, object?>>)target.DictionaryChanged);
        }
        return target;
    }

    bool ListenToTarget(FollowedTarget target, DirectSubscriptionRegistration registration, Delegate handler)
    {
        try
        {
            if (!Add(target.Source, registration, handler, targetChanged, target))
                return false;
        }
        catch (Exception ex) when (ex is not ThreadAbortException)
        {
            HousekeepingFaults.Note(ex, ObserverFaultKind.EventAccessor, target.Source);
            owner.ReportHousekeeping(ex, ObserverFaultKind.EventAccessor, target.Source);
            return false;
        }
        if (engine.IsThreadSafe)
            FirstListening.Added(null);
        return true;
    }

    /// <summary>
    /// Takes a unit out of the readers of what one of its links led to, the listener no longer listening to it once it has no reader, identified by reference
    /// </summary>
    void Leave(object unit, int link, FollowedTarget target)
    {
        if (!target.Readers.TryGetValue(unit, out var readingLinks))
            return;
        readingLinks &= ~LinkBit(link);
        if (readingLinks != 0)
        {
            target.Readers[unit] = readingLinks;
            return;
        }
        target.Readers.Remove(unit);
        if (target.Readers.Count != 0)
            return;
        followed!.Remove(target.Source);
        ExceptionDispatchInfo? thrown = null;
        StopListeningToTarget(target, ref thrown);
        thrown?.Throw();
    }

    /// <summary>
    /// Takes a unit out of the readers of everything it reads through its links, as it is forgotten or observed apart, each past what leaving another threw, keeping the first throw for the caller and reporting each later one
    /// </summary>
    void LeaveAll(object unit, ref ExceptionDispatchInfo? thrown)
    {
        if (registered is not { } runs || !runs.Remove(unit, out var run))
            return;
        for (var link = 0; link < run.Length; ++link)
            if (run[link] is { } target)
                try
                {
                    Leave(unit, link, target);
                }
                catch (Exception ex) when (ex is not ThreadAbortException)
                {
                    Keep(ref thrown, ex);
                }
    }

    void StopListeningToTarget(FollowedTarget target, ref ExceptionDispatchInfo? thrown)
    {
        var source = target.Source;
        try
        {
            if (target.ListensToPropertyChanged)
                Remove(source, DirectSubscriptionRegistration.PropertyChanged, (PropertyChangedEventHandler)target.PropertyChanged);
            if (target.ListensToCollectionChanged)
                Remove(source, DirectSubscriptionRegistration.CollectionChanged, (NotifyCollectionChangedEventHandler)target.CollectionChanged);
            if (target.ListensToDictionaryChanged)
                Remove(source, DirectSubscriptionRegistration.DictionaryChanged, (EventHandler<NotifyDictionaryChangedEventArgs<object?, object?>>)target.DictionaryChanged);
        }
        catch (Exception ex) when (HousekeepingFaults.Note(ex, ObserverFaultKind.EventAccessor, source))
        {
        }
        catch (Exception ex)
        {
            Keep(ref thrown, ex);
        }
    }

    /// <summary>
    /// Has the owning query take a change something its units follow announced, where the lambda reads through some link what the change concerns
    /// </summary>
    void TargetChanged(FollowedTarget target, DirectSubscriptionKind kind, string? propertyName)
    {
        var sites = evaluator.Sites!;
        var links = 0L;
        for (var i = 0; i < sites.Length; ++i)
        {
            if (sites[i].Link < 0)
                continue;
            var siteKind = sites[i].ResolveKind(target.Source);
            if (kind is DirectSubscriptionKind.MemberPropertyChanged ? siteKind is DirectSubscriptionKind.MemberPropertyChanged or DirectSubscriptionKind.IndexerPropertyChanged && (string.IsNullOrEmpty(propertyName) || sites[i].PropertyName == propertyName || siteKind is DirectSubscriptionKind.IndexerPropertyChanged && propertyName == "Item[]") : siteKind == kind)
                links |= LinkBit(sites[i].Link);
        }
        if (links != 0)
            Enter(targetChanged, target, links);
    }

    /// <summary>
    /// Yields the units which read the specified followed target through any of the specified links, in the owning query's turn, as they stand when it takes the change; nothing where the target is no longer followed
    /// </summary>
    internal object[] ReadersOf(object target, long links)
    {
        if (target is not FollowedTarget followedTarget || followed is not { } targets || !targets.TryGetValue(followedTarget.Source, out var current) || !ReferenceEquals(current, followedTarget))
            return [];
        var readers = new List<object>(followedTarget.Readers.Count);
        foreach (var (unit, readingLinks) in followedTarget.Readers)
            if ((readingLinks & links) != 0)
                readers.Add(unit);
        return [.. readers];
    }

    bool ReachedBeyond(object?[] state)
    {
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
    /// Listens, for every unit on the base, to the contents of each value the base pinned which the lambda reads the contents of outside every operand not always evaluated, a change of which evaluates every unit again; a value which refuses the handler is reported, the units then hearing nothing of it, as a refusal is
    /// </summary>
    /// <remarks>
    /// Only the contents of the lambda's constants are listened to here, from the first arrival on; the contents of a value of the lambda's own are listened to by the bases holding it, through <see cref="RefreshPinTargets"/>
    /// </remarks>
    void ListenToBaseTargets()
    {
        var sites = evaluator.Sites!;
        for (var i = 0; i < sites.Length; ++i)
        {
            if (!sites[i].IsContentsOfConstant || sites[i].DeferredGroup != 0 || sites[i].ResolveSource(null, scratch, evaluator.LinkOffset) is not { } target)
                continue;
            ListenToBaseTarget(target, sites[i].ResolveKind(target), always);
        }
    }

    /// <summary>
    /// Listens, once, to the contents of a value every unit shares, a change of which asks of the units what <paramref name="wanted"/> says, yielding whether a handler was added; something which is neither a collection nor a dictionary, or is already listened to for every unit or for the same operands, is not listened to again, and a value which refuses the handler is reported, the units then hearing nothing of it, as a refusal is
    /// </summary>
    bool ListenToBaseTarget(object target, DirectSubscriptionKind kind, long wanted)
    {
        if (kind is not (DirectSubscriptionKind.CollectionChanged or DirectSubscriptionKind.DictionaryChanged) || baseTargets is { } listened && listened.Exists(one => ReferenceEquals(one.Target, target) && one.Kind == kind && (one.Handler.Target is not OperandTargetHandler handler || handler.Wanted == wanted)))
            return false;
        Delegate added;
        try
        {
            if (wanted == always)
            {
                if (kind is DirectSubscriptionKind.DictionaryChanged)
                {
                    EventHandler<NotifyDictionaryChangedEventArgs<object?, object?>> handler = BaseTargetDictionaryChanged;
                    Add(target, DirectSubscriptionRegistration.DictionaryChanged, handler, sharedChanged, null);
                    added = handler;
                }
                else
                {
                    NotifyCollectionChangedEventHandler handler = BaseTargetCollectionChanged;
                    Add(target, DirectSubscriptionRegistration.CollectionChanged, handler, sharedChanged, null);
                    added = handler;
                }
            }
            else
            {
                var operandHandler = new OperandTargetHandler(this, wanted);
                if (kind is DirectSubscriptionKind.DictionaryChanged)
                {
                    EventHandler<NotifyDictionaryChangedEventArgs<object?, object?>> handler = operandHandler.DictionaryChanged;
                    Add(target, DirectSubscriptionRegistration.DictionaryChanged, handler, sharedChanged, null);
                    added = handler;
                }
                else
                {
                    NotifyCollectionChangedEventHandler handler = operandHandler.CollectionChanged;
                    Add(target, DirectSubscriptionRegistration.CollectionChanged, handler, sharedChanged, null);
                    added = handler;
                }
            }
        }
        catch (Exception ex) when (ex is not ThreadAbortException)
        {
            HousekeepingFaults.Note(ex, ObserverFaultKind.EventAccessor, target);
            owner.ReportHousekeeping(ex, ObserverFaultKind.EventAccessor, target);
            return false;
        }
        (baseTargets ??= []).Add((target, kind, added));
        if (engine.IsThreadSafe)
            FirstListening.Added(null);
        return true;
    }

    /// <summary>
    /// Listens, for the units which enter it, to the contents of each value every unit shares which the lambda reads inside an operand not always evaluated, once the first evaluation of a unit on the base since the base began enters that operand, yielding whether a handler was added, in which case the unit is evaluated again, since a change made between its read and the handler's being added was heard by no one; a change of such a value is taken only for the units whose last evaluation entered the operand
    /// </summary>
    bool ListenToReachedOperandTargets(object?[] state)
    {
        var groups = groupsWithOperandTargets;
        var heard = operandGroupsHeard ??= new bool[groups.Length];
        var added = false;
        for (var group = 0; group < groups.Length; ++group)
        {
            if (!groups[group] || heard[group] || state[evaluator.ReachedOffset + group] is null)
                continue;
            heard[group] = true;
            var sites = evaluator.Sites!;
            for (var i = 0; i < sites.Length; ++i)
                if (sites[i].IsContentsOfConstant && sites[i].DeferredGroup == group + 1 && sites[i].ResolveSource(null, state, evaluator.LinkOffset) is { } target && !ReferenceEquals(target, DirectObservableExpression.Unresolved))
                    added |= ListenToBaseTarget(target, sites[i].ResolveKind(target), GroupBit(group));
        }
        return added;
    }

    /// <summary>
    /// Stops listening to what the base pinned, each past what another's removal threw, the first throw being kept in the place specified and each later one reported
    /// </summary>
    void StopListeningToBaseTargets(ref ExceptionDispatchInfo? thrown)
    {
        if (operandGroupsHeard is { } heard)
            Array.Clear(heard);
        if (baseTargets is not { } listened)
            return;
        baseTargets = null;
        foreach (var (target, kind, handler) in listened)
            try
            {
                if (kind is DirectSubscriptionKind.DictionaryChanged)
                    Remove(target, DirectSubscriptionRegistration.DictionaryChanged, handler);
                else
                    Remove(target, DirectSubscriptionRegistration.CollectionChanged, handler);
            }
            catch (Exception ex) when (HousekeepingFaults.Note(ex, ObserverFaultKind.EventAccessor, target))
            {
            }
            catch (Exception ex)
            {
                Keep(ref thrown, ex);
            }
    }

    void BaseTargetCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e) =>
        Enter(sharedChanged, null, always);

    void BaseTargetDictionaryChanged(object? sender, NotifyDictionaryChangedEventArgs<object?, object?> e) =>
        Enter(sharedChanged, null, always);

    /// <summary>
    /// Lets go of what the lambda shares and of every evaluation observed apart, once the owning query has stopped listening to every element, with its lock held; a thread evaluating for a change lets go of what its state shares when it lets its unit go
    /// </summary>
    internal void Release()
    {
        Interlocked.Exchange(ref released, 1);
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
                    Keep(ref thrown, ex);
                }
            observed.Clear();
        }
        reached?.Clear();
        registered = null;
        if (followed is { } targets)
        {
            followed = null;
            foreach (var target in targets.Values)
                StopListeningToTarget(target, ref thrown);
        }
        StopListeningToBaseTargets(ref thrown);
        Dictionary<object, object?[]>? recorded;
        using (OwedInterrupts.EnterLeaf(recordsAccess))
        {
            recorded = records;
            records = null;
        }
        if (recorded is not null)
            foreach (var record in recorded.Values)
                DisposeRecord(record, ref thrown);
        touched.Clear();
        DisposeRetired(ref thrown);
        LetGoOfReplacedParts();
        EndScan();
        while (newest is { } last)
            EndBase(last);
        primary = null;
        places = null;
        using (OwedInterrupts.EnterLeaf(pendingAccess))
            pending = null;
        var shared = evaluator.Shared;
        for (var i = 0; i < shared.Length; ++i)
        {
            scratch[shared[i].Slot] = SharedSubexpression.Retired;
            scratch[shared[i].Slot + 1] = SharedSubexpression.Retired;
        }
        mirrored = null;
        scratchDirty = false;
        for (var i = 0; i < spares.Length; ++i)
            Interlocked.Exchange(ref spares[i], null);
        engine.Owed.TryAgain();
        thrown?.Throw();
    }

    /// <summary>
    /// Adds a handler to an object the units read, yielding whether it did; where an interrupt of the thread kept the object from taking it, the engine owes it (see <see cref="OwedHandler"/>), and once it is on, what the units read of the object is taken as changed, as by a change of the specified kind and target
    /// </summary>
    bool Add(object source, DirectSubscriptionRegistration registration, Delegate handler, int kind, object? target)
    {
        if (OwedFor(source, handler) is { } outstanding && outstanding.Want(true, kind, target))
            return false;
        try
        {
            DirectSubscriptionRegistry.Register(source, registration, handler);
            return true;
        }
        catch (ThreadInterruptedException ex) when (OwedInterrupts.Owe(ex))
        {
            Owe(new(this, source, registration, handler, true, kind, target));
            return false;
        }
    }

    /// <summary>
    /// Takes a handler off an object the units read no longer; where an interrupt of the thread kept the object from doing it, the engine owes it (see <see cref="OwedHandler"/>)
    /// </summary>
    void Remove(object source, DirectSubscriptionRegistration registration, Delegate handler)
    {
        if (OwedFor(source, handler) is { } outstanding && outstanding.Want(false, 0, null))
            return;
        try
        {
            DirectSubscriptionRegistry.Unregister(source, registration, handler);
        }
        catch (ThreadInterruptedException ex) when (OwedInterrupts.Owe(ex))
        {
            Owe(new(this, source, registration, handler, false, 0, null));
        }
    }

    DirectEngine Engine =>
        engine;

    IElementListenerOwner Owner =>
        owner;

    void Owe(OwedHandler one)
    {
        (owedHandlers ??= []).Add(one);
        engine.Owed.Owe(this, one.TryAgain);
    }

    /// <summary>
    /// Yields what is owed of a handler of an object, or <c>null</c> where nothing is, forgetting what has been done
    /// </summary>
    OwedHandler? OwedFor(object source, Delegate handler)
    {
        if (owedHandlers is not { } owed)
            return null;
        OwedHandler? found = null;
        for (var i = owed.Count - 1; i >= 0; --i)
            if (owed[i].IsDone)
                owed.RemoveAt(i);
            else if (ReferenceEquals(owed[i].Source, source) && owed[i].Handler.Equals(handler))
                found = owed[i];
        if (owed.Count == 0)
            owedHandlers = null;
        return found;
    }

    /// <summary>
    /// A handler an interrupt of a thread kept an object from adding or removing, which the object may have or not, and which the engine has the next thread to use it add or remove, outside every lock of the library and outside the owning query's turn, as the query wants it by then
    /// </summary>
    sealed class OwedHandler(ElementListener<TElement, TResult> listener, object source, DirectSubscriptionRegistration registration, Delegate handler, bool wanted, int kind, object? target)
    {
        readonly object access = new();
        bool done;

        internal Delegate Handler { get; } = handler;

        internal bool IsDone
        {
            get
            {
                using (OwedInterrupts.EnterLeaf(access))
                    return done;
            }
        }

        internal object Source { get; } = source;

        /// <summary>
        /// Has the object given the handler, or have it taken off, once what is owed is done, yielding <c>false</c> where it has been done already
        /// </summary>
        internal bool Want(bool adds, int changeKind, object? changeTarget)
        {
            using (OwedInterrupts.EnterLeaf(access))
            {
                if (done)
                    return false;
                wanted = adds;
                kind = changeKind;
                target = changeTarget;
                return true;
            }
        }

        /// <summary>
        /// Takes the handler off, since the object may have it, and adds it where the query wants it, which then takes what it would have heard, as a change it may have missed
        /// </summary>
        internal void TryAgain()
        {
            while (true)
            {
                bool adds;
                using (OwedInterrupts.EnterLeaf(access))
                    adds = wanted;
                try
                {
                    DirectSubscriptionRegistry.Unregister(Source, registration, Handler);
                    if (adds)
                        DirectSubscriptionRegistry.Register(Source, registration, Handler);
                }
                catch (ThreadInterruptedException ex) when (OwedInterrupts.Owe(ex))
                {
                    listener.Engine.Owed.Owe(listener, TryAgain);
                    return;
                }
                catch (Exception ex) when (ex is not ThreadAbortException)
                {
                    listener.Owner.ReportHousekeeping(ex, ObserverFaultKind.EventAccessor, Source);
                }
                int changeKind;
                object? changeTarget;
                using (OwedInterrupts.EnterLeaf(access))
                {
                    if (wanted != adds)
                        continue;
                    done = true;
                    changeKind = kind;
                    changeTarget = target;
                }
                if (!adds)
                    return;
                if (listener.Engine.IsThreadSafe)
                    FirstListening.Added(null);
                listener.Enter(changeKind, changeTarget, always);
                return;
            }
        }
    }

    /// <summary>
    /// What is owed of the handlers interrupts of threads kept objects from adding or removing, read and written in the owning query's turn
    /// </summary>
    List<OwedHandler>? owedHandlers;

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
        engine.TraceLogger?.LogWarning(EventIds.Epiforge_Extensions_Expressions_EvaluationNeverSettled, fault, "{Element} is held as faulted by {Lambda} because it announced a change to a member it read during each of {Evaluations} evaluations in a row on the thread evaluating it, so its evaluation never settled", element, lambda, ObservableExpression.UnsettledEvaluationLimit);
        return fault;
    }

    /// <summary>
    /// Keeps what a thread held for the next, where there is room and the listener has not been released
    /// </summary>
    void GiveBack(Taking taking)
    {
        if (taking.Replaced is { Count: > 0 } replaced)
        {
            List<object> disposing = [.. replaced];
            replaced.Clear();
            ObservableQuery.DeferUntilChangeLocksReleased(engine.Values, this, () => DisposeReleased(disposing));
        }
        taking.Decided?.Clear();
        taking.Requested = false;
        if (Volatile.Read(ref released) != 0)
            return;
        for (var i = 0; i < spares.Length; ++i)
            if (Interlocked.CompareExchange(ref spares[i], taking, null) is null)
                return;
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
    /// <summary>
    /// Keeps an exception in the place specified where none is kept there, and otherwise reports it, by the role noted for it, through the owner, so that past the first one kept to be thrown, none is lost (R2-4)
    /// </summary>
    void Keep(ref ExceptionDispatchInfo? thrown, Exception exception)
    {
        if (thrown is null)
        {
            thrown = ExceptionDispatchInfo.Capture(exception);
            return;
        }
        var (kind, subject) = HousekeepingFaults.RoleOf(exception, ObserverFaultKind.LibraryDefect);
        owner.ReportHousekeeping(exception, kind, subject);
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
        if (!IsListenedTo(element))
            return;
        ExceptionDispatchInfo? thrown = null;
        if (ListensToMembers(element) && elementPropertyChangedHandler is { } handler)
            try
            {
                Remove(element!, DirectSubscriptionRegistration.PropertyChanged, handler);
            }
            catch (Exception ex) when (ex is not ThreadAbortException)
            {
                HousekeepingFaults.Note(ex, ObserverFaultKind.EventAccessor, element);
                thrown = ExceptionDispatchInfo.Capture(ex);
            }
        if (ContentsKind(element) is var contents and not DirectSubscriptionKind.None)
            try
            {
                if (contents is DirectSubscriptionKind.DictionaryChanged)
                {
                    if (elementDictionaryChangedHandler is { } dictionaryHandler)
                        Remove(element!, DirectSubscriptionRegistration.DictionaryChanged, dictionaryHandler);
                }
                else if (elementCollectionChangedHandler is { } collectionHandler)
                    Remove(element!, DirectSubscriptionRegistration.CollectionChanged, collectionHandler);
            }
            catch (Exception ex) when (ex is not ThreadAbortException)
            {
                HousekeepingFaults.Note(ex, ObserverFaultKind.EventAccessor, element);
                if (thrown is null)
                    thrown = ExceptionDispatchInfo.Capture(ex);
                else
                    owner.ReportHousekeeping(ex, ObserverFaultKind.EventAccessor, element);
            }
        thrown?.Throw();
    }
}
