namespace Epiforge.Extensions.Expressions.Observable.Query;

/// <summary>
/// What a query does when something its <see cref="ElementListener{TElement, TResult}"/> listens to changed, each called on the thread which raised the change, with none of the query's locks held
/// </summary>
interface IElementListenerOwner
{
    /// <summary>
    /// An element announced a change of a member the lambda reads; <paramref name="wanted"/> is what <see cref="ElementListener{TElement, TResult}.Heeds"/> asks of each of the element's units
    /// </summary>
    void ElementChanged(object element, long wanted);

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
/// Evaluates a lambda for the elements of a query without an observation of each: it listens to each element's own property changes, observes once what reads nothing of the element, and gives an ordinary observation only to an evaluation which could not otherwise be what an observation of its own would make it
/// </summary>
/// <remarks>
/// <para>A unit is whatever the owning query keeps one evaluation of the lambda for: one occurrence of an element, or an element. An evaluation is observed apart, by an observation of its own, where it reached something which is neither of the element nor shared, where the element is itself a collection or a dictionary the lambda watches, or where a value the lambda reads which nothing announces a change to is no longer what it was when the evaluations sharing the states began, since an observation resolves such values as it is built.</para>
/// <para>The evaluations made as elements arrive are made with the owning query's lock held, as it builds an observation with its lock held, and with a state of their own. The evaluations made as elements and what is shared change are made with no lock held, on the thread which raised the change and with a state that thread holds for as long as it is evaluating, so that no change waits on a lock while an element is being read and two threads changing two elements do not wait on each other. Only a change of a unit which another change of that same unit is being evaluated for is left to the thread evaluating, which evaluates again before it lets the unit go, as an observation does.</para>
/// </remarks>
sealed class ElementListener<TElement, TResult>(CollectionObserver collectionObserver, ExpressionObserver expressionObserver, Expression<Func<TElement, TResult>> lambda, DirectEvaluator<TElement, TResult> evaluator, IElementListenerOwner owner) :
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
        internal long Reached;
    }

    sealed class ApartHandler(ElementListener<TElement, TResult> listener, object unit)
    {
        internal void Changed(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(IObservableExpression<,>.Evaluation) && !ReferenceEquals(announcing, listener))
                listener.Enter(unitChanged, unit, always);
        }
    }

    /// <summary>
    /// What a thread evaluating for a change holds while it does: a state to evaluate with, and whether ending an evaluation asked for another, which only that thread touches
    /// </summary>
    internal sealed class Taking
    {
        /// <summary>
        /// Whether the evaluation under way asked for another from within itself, on this thread, as an element announcing as it is read does
        /// </summary>
        internal bool AskedByItself;
        internal object?[]? Based;
        /// <summary>
        /// The unit this taking is evaluating for on its thread, while it is, by which a change that evaluation causes of a unit any evaluation under way on the same thread holds is told apart from one made by another thread
        /// </summary>
        internal object? EvaluatingUnit;
        /// <summary>
        /// The evaluation under way on this thread when this one began, of a listener of the same element and result types
        /// </summary>
        internal Taking? Outer;
        internal ElementListener<TElement, TResult>? Owner;
        internal int Repeats;
        internal bool Requested;
        /// <summary>
        /// How many evaluations in a row since the unit was claimed were asked for again from within themselves and by nothing else
        /// </summary>
        internal int RoundsAskedByItself;
        internal object?[]? State;
    }

    const long always = -1;
    const int elementChanged = 0;
    const int sharedChanged = 2;
    const int unitChanged = 1;

    /// <summary>
    /// The listener which is making an observation announce and reading it on this thread, so that the announcement is not taken as a change of its own
    /// </summary>
    [ThreadStatic]
    static object? announcing;
    /// <summary>
    /// The innermost evaluation for a change under way on this thread, by a listener of these element and result types, the others under way reached through <see cref="Taking.Outer"/>, so that a change any of them causes of a unit one of them is evaluating for is told apart from one made by another thread
    /// </summary>
    [ThreadStatic]
    static Taking? evaluatingTaking;
    static readonly bool isValueType = typeof(TElement).IsValueType;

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
                groups[Array.IndexOf(names, sites[i].PropertyName)] |= sites[i].DeferredGroup == 0 ? always : 1L << sites[i].DeferredGroup - 1;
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
    /// The state the lambda is evaluated with as elements arrive, which only a thread holding the owning query's lock touches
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
    PropertyChangedEventHandler? elementPropertyChangedHandler;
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
    /// The operands not always evaluated which the last evaluation for each unit sharing the states entered, kept only where a member of the element is read within one, which only a thread holding the owning query's lock touches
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
    TResult Announced(IObservableExpression<TElement, TResult> observation, out Exception? fault)
    {
        if (observation is IEvaluationAnnouncer announcer)
        {
            var outer = announcing;
            announcing = this;
            try
            {
                announcer.RaisePendingNotification();
            }
            finally
            {
                announcing = outer;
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
    internal bool Claim(ref long word, int key, object unit, [NotNullWhen(true)] out Taking? taking)
    {
        taking = null;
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
                    break;
            }
            else if (EvaluatingOnThisThread(unit) is { } holding)
            {
                holding.AskedByItself = true;
                return false;
            }
            else if (Interlocked.CompareExchange(ref word, current | requested, current) == current)
                return false;
        }
        taking = TakeSpare() ?? new();
        taking.AskedByItself = false;
        taking.Repeats = 0;
        taking.Requested = false;
        taking.RoundsAskedByItself = 0;
        return true;
    }

    void Dispatch(int kind, object? target, long wanted)
    {
        switch (kind)
        {
            case elementChanged:
                owner.ElementChanged(target!, wanted);
                break;
            case unitChanged:
                owner.UnitChanged(target!);
                break;
            default:
                owner.SharedChanged();
                break;
        }
    }

    void ElementPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        var wanted = Wanted(e.PropertyName);
        if (wanted == 0)
            return;
        if (sender is null)
            Enter(sharedChanged, null, always);
        else
            Enter(elementChanged, sender, wanted);
    }

    /// <summary>
    /// Evaluates every unit of an element again, as a change of every member it has would, which the owning query asks for once listening to the element succeeds after having thrown, since a change made while nothing listened was announced to no one
    /// </summary>
    internal void Reheard(TElement element)
    {
        if (element is not null)
            Enter(elementChanged, element, always);
    }

    /// <summary>
    /// Ends an evaluation made for a change of a unit, with the owning query's lock held, before its result is taken: where the evaluation reached beyond the element, the observation built for it is listened to from here on and read again, so that a change to it made since it was built is not lost
    /// </summary>
    internal void End(object unit, Taking taking, ref Change change, ref TResult result, ref Exception? fault)
    {
        if (change.Built is not { } built)
        {
            if (!recordsReached || change.Apart is not null)
                return;
            if (Record(unit, change.Reached) == 0)
                return;
            if (++taking.Repeats > 1)
                reached![unit] = always;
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
        ObserveApart(unit, built);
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
    internal TResult EvaluateArriving(TElement element, object unit, out Exception? fault)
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
                return ObserveApart(unit, element, out fault);
            Rebase();
        }
        if (IsItselfFollowed(element))
            return ObserveApart(unit, element, out fault);
        var result = EvaluateWith(arrivalState, element, out fault, out var reachedBeyond);
        if (reachedBeyond)
            return ObserveApart(unit, element, out fault);
        if (recordsReached)
            Record(unit, Reached(arrivalState));
        return result;
    }

    /// <summary>
    /// Evaluates the lambda for an element because it or what is shared changed, with no lock held, by the thread which holds the unit
    /// </summary>
    internal TResult EvaluateChange(TElement element, object unit, Taking taking, ref Change change, out Exception? fault)
    {
        taking.EvaluatingUnit = unit;
        taking.Owner = this;
        taking.Outer = evaluatingTaking;
        evaluatingTaking = taking;
        try
        {
            return EvaluateChange(element, taking, ref change, out fault);
        }
        finally
        {
            evaluatingTaking = taking.Outer;
            taking.EvaluatingUnit = null;
            taking.Outer = null;
        }
    }

    TResult EvaluateChange(TElement element, Taking taking, ref Change change, out Exception? fault)
    {
        if (change.Apart is { } observed)
            return Announced(observed, out fault);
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
        wanted == always || !recordsReached || apart is { } observed && observed.ContainsKey(unit) || reached is { } entered && entered.TryGetValue(unit, out var groups) && (groups & wanted) != 0;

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
        if (IsListenedTo(element))
            ((INotifyPropertyChanged)element!).PropertyChanged += elementPropertyChangedHandler ??= ElementPropertyChanged;
    }

    /// <summary>
    /// Yields the next of the numbers by which the owning query knows the order its units were first evaluated in
    /// </summary>
    internal long NextArrival() =>
        ++arrivals;

    TResult ObserveApart(object unit, TElement element, out Exception? fault)
    {
        var observation = collectionObserver.ExpressionObserver.ObserveWithoutOptimization(lambda, element);
        ObserveApart(unit, observation);
        var (observedFault, result) = observation.Evaluation;
        fault = observedFault;
        return result;
    }

    void ObserveApart(object unit, IObservableExpression<TElement, TResult> observation)
    {
        PropertyChangedEventHandler handler = new ApartHandler(this, unit).Changed;
        observation.PropertyChanged += handler;
        (apart ??= new(ReferenceEqualityComparer.Instance)).Add(unit, (observation, handler));
        --sharing;
        reached?.Remove(unit);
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
                entered |= 1L << group;
        return entered;
    }

    /// <summary>
    /// Keeps the operands the last evaluation for a unit entered, with the owning query's lock held, yielding those it entered which the evaluation before it had not
    /// </summary>
    long Record(object unit, long entered)
    {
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
        GiveBack(taking);
        return false;
    }

    /// <summary>
    /// Finds the evaluation under way on this thread, by this listener, for the specified unit, whether it is the innermost one or one a getter read within it led to, by which a cycle of units announcing one another on one thread counts against the unit it began with
    /// </summary>
    Taking? EvaluatingOnThisThread(object unit)
    {
        for (var taking = evaluatingTaking; taking is not null; taking = taking.Outer)
            if (ReferenceEquals(taking.Owner, this) && ReferenceEquals(taking.EvaluatingUnit, unit))
                return taking;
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
        GiveBack(taking);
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
