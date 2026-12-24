namespace Epiforge.Extensions.Expressions.Observable;

/// <summary>
/// Marks a slot which no evaluation has resolved yet, which a value of <c>null</c> cannot be mistaken for
/// </summary>
sealed class DirectSlotUnresolved
{
}

/// <summary>
/// Holds the fault a slot's resolution threw, so that what is behind the slot is done once whether it returned or threw
/// </summary>
sealed class DirectSlotFault(Exception exception)
{
    internal readonly ExceptionDispatchInfo Info = ExceptionDispatchInfo.Capture(exception);

    /// <summary>
    /// Yields what a slot whose resolution threw is to hold: the fault, or, where the resolution was interrupted, nothing, so that the next evaluation to reach the slot resolves it
    /// </summary>
    internal static object Of(Exception exception) =>
        exception is ThreadInterruptedException ? DirectObservableExpression.Unresolved : new DirectSlotFault(exception);
}

abstract class DirectObservableExpression(ExpressionObserver observer, Type type, bool hasSoleDependent) :
    ObservableExpression(observer, type, false, hasSoleDependent),
    IGathersRefused,
    IObservableExpressionDependent
{
    internal static readonly object Unresolved = new DirectSlotUnresolved();

    /// <summary>
    /// Subscribes to a shared subexpression the evaluation in progress took for the first time, before that evaluation reads its value, so that a change made after the read asks for an evaluation and the evaluation need not be made again
    /// </summary>
    internal abstract void SubscribeReached(SharedSubexpression part, ObservableExpression shared);

    /// <summary>
    /// Yields what a slot holds, throwing again the fault its resolution threw where that is what it holds
    /// </summary>
    internal static object? Unwrap(object? slot)
    {
        if (slot is DirectSlotFault fault)
            fault.Info.Throw();
        return slot;
    }

    internal static object? Resolve(Expression expression, object? argument) =>
        expression switch
        {
            ConstantExpression constantExpression => constantExpression.Value,
            ParameterExpression => argument,
            MemberExpression { Member: FieldInfo field, Expression: null } => field.GetValue(null),
            MemberExpression { Member: FieldInfo field } memberExpression => Resolve(memberExpression.Expression!, argument) is { } target ? field.GetValue(target) : null,
            MemberExpression { Member: PropertyInfo property, Expression: null } => property.GetValue(null, BindingFlags.DoNotWrapExceptions, null, null, null),
            UnaryExpression { NodeType: ExpressionType.Quote } unaryExpression => unaryExpression.Operand,
            UnaryExpression { NodeType: ExpressionType.Convert or ExpressionType.ConvertChecked } unaryExpression => Resolve(unaryExpression.Operand, argument) is { } operand && unaryExpression.Type.IsInstanceOfType(operand) ? operand : null,
            _ => throw new NotSupportedException($"the analyzer planned a subscription to {expression}, whose value the execution path cannot resolve without invoking something")
        };

    /// <summary>
    /// What the observation is attached to: nothing, one attachment held alone, or an array of attachments, so that an observation of one source needs no array
    /// </summary>
    object? attachments;
    /// <summary>
    /// Whether the observation is recorded to be evaluated when a propagation ends, so that it is recorded once however many shared subexpressions that propagation moves
    /// </summary>
    bool deferred;
    private protected int released;

    internal override bool CanChange =>
        attachments is not null;

    protected override bool DisposeCore()
    {
        if (Interlocked.Exchange(ref released, 1) != 0)
            return false;
        Retire();
        return true;
    }

    void IGathersRefused.GatherRefused(RefusedRecords gathered) =>
        GatherRefused(gathered);

    internal override void GatherRefused(RefusedRecords gathered)
    {
        switch (Volatile.Read(ref attachments))
        {
            case DirectSubscriptionAttachment attachment:
                gathered.Gather(attachment);
                break;
            case DirectSubscriptionAttachment[] attached:
                for (var i = 0; i < attached.Length; ++i)
                    gathered.Gather(attached[i]);
                break;
        }
    }

    private protected override void TearDown()
    {
        ExceptionDispatchInfo? thrown = null;
        switch (attachments)
        {
            case DirectSubscriptionAttachment attachment:
                Detach(attachment, ref thrown);
                break;
            case DirectSubscriptionAttachment[] attached:
                for (var i = 0; i < attached.Length; ++i)
                    Detach(attached[i], ref thrown);
                break;
        }
        DetachDeferred(ref thrown);
        RemovedFromCache();
        thrown?.Throw();
    }

    /// <summary>
    /// Detaches one attachment as the observation is torn down, going past what removing its handler throws, the first exception being kept to be thrown once every step of tearing down has run and each later one reported
    /// </summary>
    private protected void Detach(DirectSubscriptionAttachment attachment, ref ExceptionDispatchInfo? thrown)
    {
        try
        {
            observer.DirectSubscriptions.Detach(attachment);
        }
        catch (Exception ex)
        {
            Keep(ref thrown, ex);
        }
    }

    /// <summary>
    /// Detaches what the observation attached as deferred operands were first reached, of which an observation deferring nothing has none, and which is let go of with what it attached as it was built, before anything it holds is disposed of
    /// </summary>
    private protected virtual void DetachDeferred(ref ExceptionDispatchInfo? thrown)
    {
    }

    /// <summary>
    /// Counts the sites outside every deferred operand which resolve to something to attach to, which is done before anything is allocated so that the array of attachments is made once at the size it will keep
    /// </summary>
    static int Attaching(DirectSubscriptionSite[] sites, object? argument, object?[] state, int linkOffset)
    {
        var attaching = 0;
        for (var i = 0; i < sites.Length; ++i)
        {
            var site = sites[i];
            if (site.DeferredGroup != 0 || site.Link >= 0)
                continue;
            var source = site.ResolveSource(argument, state, linkOffset);
            if (source is not null && site.ResolveKind(source) is not DirectSubscriptionKind.None)
                ++attaching;
        }
        return attaching;
    }

    /// <summary>
    /// Attaches one site to whatever its source resolves to now, which is <c>null</c> where that value notifies of nothing the site wants
    /// </summary>
    /// <remarks>
    /// Where the value refuses the handler, its refusal is reported, the site is left unattached, and what the value announces is not followed, the evaluation keeping what it read; where no observation handed to a consumer depends on this one, the refusal is thrown as it was
    /// </remarks>
    private protected DirectSubscriptionAttachment? AttachSite(DirectSubscriptionSite site, object? argument, object?[] state, int linkOffset)
    {
        var source = site.ResolveSource(argument, state, linkOffset);
        if (source is null || site.ResolveKind(source) is var kind && kind is DirectSubscriptionKind.None)
            return null;
        try
        {
            return observer.DirectSubscriptions.AttachRemaking(source, kind, site.PropertyName, this, site.ForcesNotification, (byte)site.DeferredGroup, site.RemakeBits);
        }
        catch (SourceIdentityException identityThrew)
        {
            HoldIdentityFault(identityThrew.InnerException!);
            return null;
        }
        catch (Exception ex) when (ex is not ThreadAbortException && ReportsHousekeeping(ex))
        {
            return null;
        }
    }

    /// <summary>
    /// Attaches the sites outside every deferred operand, which an observation is attached to for as long as it lives, keeping only the attachments made, so that a site whose object refused its handler leaves no place behind
    /// </summary>
    private protected void Attach(DirectSubscriptionSite[] sites, object? argument, object?[] state, int linkOffset)
    {
        if (Attaching(sites, argument, state, linkOffset) is var attaching && attaching == 0)
            return;
        var attached = attaching == 1 ? null : new DirectSubscriptionAttachment[attaching];
        var index = 0;
        for (var i = 0; i < sites.Length; ++i)
        {
            var site = sites[i];
            if (site.DeferredGroup != 0 || site.Link >= 0)
                continue;
            if (AttachSite(site, argument, state, linkOffset) is not { } attachment)
                continue;
            if (attached is null)
            {
                attachments = attachment;
                return;
            }
            attached[index++] = attachment;
        }
        attachments = index switch
        {
            0 => null,
            1 when attached!.Length > 1 => attached[0],
            _ when index < attached!.Length => attached[..index],
            _ => attached
        };
    }

    internal void ClearDeferred() =>
        Volatile.Write(ref deferred, false);

    /// <summary>
    /// Evaluates the observation as the propagation which recorded it ends, no longer recorded from before the evaluation reads anything, so that a change made after that is recorded again
    /// </summary>
    internal void EvaluateDeferred()
    {
        Volatile.Write(ref deferred, false);
        if (observer.IsThreadSafe)
            Interlocked.MemoryBarrier();
        EvaluateOnce(true);
    }

    /// <summary>
    /// Marks the observation as recorded to be evaluated when the propagation ends, yielding whether it was not already
    /// </summary>
    /// <remarks>
    /// The mark may be another thread's, about to clear it and evaluate, so where observations are shared between threads one seen marked is looked at again behind a full fence, as that thread clears it behind one of its own before evaluating; either it is seen clear and recorded here as well, or that evaluation reads what this change wrote
    /// </remarks>
    internal bool MarkDeferred()
    {
        if (Volatile.Read(ref deferred))
        {
            if (!observer.IsThreadSafe)
                return false;
            Interlocked.MemoryBarrier();
            if (Volatile.Read(ref deferred))
                return false;
        }
        Volatile.Write(ref deferred, true);
        return true;
    }

    /// <summary>
    /// Evaluates again when a shared subexpression the observation reads changes, as it would have when a source of that subexpression announced
    /// </summary>
    void IObservableExpressionDependent.OnDependencyEvaluationChanged(ObservableExpression dependency) =>
        OnSharedChanged();

    void IObservableExpressionDependent.OnDependencyValueContentsChanged(ObservableExpression dependency) =>
        OnSharedChanged();

    private protected abstract void OnSharedChanged();

    /// <summary>
    /// Holds what a source of a value type threw as a site was attached to it as this observation's fault, for as long as it lives
    /// </summary>
    private protected abstract void HoldIdentityFault(Exception thrown);

    /// <summary>
    /// Determines whether the last evaluation entered the specified operand not always evaluated, and so read the members read within it; a change of a member it did not read is not heeded
    /// </summary>
    private protected virtual bool Heeds(int group) =>
        true;

    /// <summary>
    /// Lets go of whatever the observation is attached to through a value read only within an operand its last evaluation did not enter, which it does when told of a change it does not heed, since that value may no longer be the one read and nothing is read to find out; an evaluation which enters the operand again attaches afresh
    /// </summary>
    private protected virtual void ReleaseUnread()
    {
    }

    /// <summary>
    /// Notes the bits of the held slots a change of contents asks to be made again, for the evaluation asked for after it to mark
    /// </summary>
    private protected abstract void NoteRemakes(long remakeBits);

    internal void OnSourceChanged(bool forcesNotification, int group, long remakeBits)
    {
        if (remakeBits != 0)
            NoteRemakes(remakeBits);
        if (group != 0 && !Heeds(group))
        {
            ReleaseUnread();
            return;
        }
        EvaluateOnce(true);
        if (forcesNotification)
            NotifyDependentsOfValueContentsChanged();
    }
}

/// <summary>
/// An observation made by subscribing directly to its change sources, which belongs to one consumer and is never shared, and is therefore consumed as itself rather than through a wrapper, announcing its own evaluation
/// </summary>
class DirectObservableExpression<TArgument, TResult> :
    DirectObservableExpression,
    IEvaluationAnnouncer,
    IHandlerFaultReporter,
    IHousekeepingReporter,
    IObservableExpression<TArgument, TResult>,
    IRelinquishesMade
{
    static readonly bool sharesBooleanBoxes = typeof(TResult) == typeof(bool);
    static readonly TResult trueResult = typeof(TResult) == typeof(bool) ? (TResult)(object)true : default!;

    /// <summary>
    /// Instantiates an observation which evaluates by invoking a compiled delegate rather than by building a graph of observable expressions
    /// </summary>
    /// <remarks>
    /// Everything belonging to the lambda rather than to this observation of it is reached through the evaluator, which every observation of that lambda shares, so that an observation carries a reference to it instead of one to each. What remains here is what differs between two observations of one lambda: the argument and the state, one array the evaluator lays out, which holds the values resolved for the argument, the slots its held subexpressions resolve into and whatever else an observation of that lambda keeps
    /// </remarks>
    internal DirectObservableExpression(ExpressionObserver observer, DirectEvaluator<TArgument, TResult> evaluator, TArgument argument, object?[] state) :
        base(observer, evaluator.ResultType, !evaluator.IsShared)
    {
        this.argument = argument;
        comparesBeforeBoxing = typeof(TResult).IsValueType && evaluator.ResultType == typeof(TResult);
        this.evaluator = evaluator;
        this.state = state;
    }

    /// <summary>
    /// What the observation last announced, which is what its consumer reads, since a change is announced only once the propagation which made it has ended
    /// </summary>
    object? announcedState = EvaluationAnnouncement.Unread;
    private protected readonly TArgument argument;
    readonly bool comparesBeforeBoxing;
    /// <summary>
    /// Is set as disposal begins, so that the observation reports itself disposed and announces nothing from that moment, as the wrapper it is no longer consumed through did
    /// </summary>
    int disposing;
    private protected readonly DirectEvaluator<TArgument, TResult> evaluator;
    bool notificationForced;
    bool notificationPending;
    /// <summary>
    /// The handlers of <see cref="PropertyChanged"/>: nothing, one handler held as itself, or an array of two or more, so that an observation with one handler, which is what a query's observation of an element has, keeps no array
    /// </summary>
    object? propertyChanged;
    /// <summary>
    /// The handlers of <see cref="PropertyChanging"/>, kept as those of <see cref="PropertyChanged"/> are
    /// </summary>
    object? propertyChanging;
    private protected readonly object?[] state;

    public TArgument Argument =>
        argument;

    internal override bool CanChange =>
        base.CanChange || evaluator.Shared.Length > 0;

    /// <summary>
    /// Gets the arguments the expression is observed with, made when something asks for it, since one observation is made per element of a query and nothing within the library reads it
    /// </summary>
    public IReadOnlyList<object?> Arguments
    {
        get
        {
            var made = MakeRarely();
            if (Volatile.Read(ref made.Arguments) is { } arguments)
                return arguments;
            Interlocked.CompareExchange(ref made.Arguments, [argument], null);
            return made.Arguments!;
        }
    }

    (Exception? Fault, object? Result) IObservableExpression.Evaluation
    {
        get
        {
            using var call = OwedInterrupts.MayThrow(this, "a read");
            observer.Owed.TryAgainToRead();
            ObserverReports.Reads(observer.Engine.Values);
            return call.Done(Evaluation);
        }
    }

    (Exception? Fault, TResult Result) IObservableExpression<TResult>.Evaluation
    {
        get
        {
            using var call = OwedInterrupts.MayThrow(this, "a read");
            observer.Owed.TryAgainToRead();
            ObserverReports.Reads(observer.Engine.Values);
            var (fault, result) = Decode(Volatile.Read(ref announcedState));
            return call.Done((fault, (TResult)result!));
        }
    }

    bool IDisposalStatus.IsDisposed =>
        Volatile.Read(ref disposing) != 0;

    public IExpressionObserver Observer =>
        observer;

    public event PropertyChangedEventHandler? PropertyChanged
    {
        add
        {
            using var call = OwedInterrupts.ThrowFree(this, "adding a handler");
            observer.Owed.TryAgainToRead();
            EventHandlers.AddToLoneOrSeveral(ref propertyChanged, value);
        }
        remove
        {
            using var call = OwedInterrupts.MayThrow(this, "removing a handler");
            observer.Owed.TryAgainToRead();
            EventHandlers.RemoveFromLoneOrSeveral(ref propertyChanged, value);
            call.Done();
        }
    }

    public event PropertyChangingEventHandler? PropertyChanging
    {
        add
        {
            using var call = OwedInterrupts.ThrowFree(this, "adding a handler");
            observer.Owed.TryAgainToRead();
            EventHandlers.AddToLoneOrSeveral(ref propertyChanging, value);
        }
        remove
        {
            using var call = OwedInterrupts.MayThrow(this, "removing a handler");
            observer.Owed.TryAgainToRead();
            EventHandlers.RemoveFromLoneOrSeveral(ref propertyChanging, value);
            call.Done();
        }
    }

    internal override void GatherRefused(RefusedRecords gathered)
    {
        base.GatherRefused(gathered);
        var shared = evaluator.Shared;
        for (var i = 0; i < shared.Length; ++i)
            if (Volatile.Read(ref state[shared[i].Slot]) is ObservableExpression sharedSubexpression)
                sharedSubexpression.GatherRefused(gathered);
    }

    RelinquishedValues? IRelinquishesMade.Relinquish(object value)
    {
        List<object>? relinquished = null;
        var disposed = evaluator.DisposedHeldSlots;
        for (var i = 0; i < disposed.Length; ++i)
            if (DirectRemake.HeldIn(state[disposed[i]]) is { } held && !ReferenceEquals(held, Unresolved) && held is not DirectSlotFault && Holds(value, held))
            {
                state[disposed[i]] = Unresolved;
                (relinquished ??= []).Add(held);
            }
        if (relinquished is null)
            Adopt(value, ref relinquished);
        return relinquished is null ? null : new RelinquishedValues(observer, LastingReporter, relinquished);
    }

    /// <summary>
    /// Takes over the retiring values the value specified is, or which a part of it holds, which a disposal waiting for them will leave to the consumer, counting each as held by the consumer, so that whatever else holds it lets go of its own count alone
    /// </summary>
    static void Adopt(object value, ref List<object>? adopted)
    {
        if (value is ITuple tuple)
        {
            for (int i = 0, ii = tuple.Length; i < ii; ++i)
                if (tuple[i] is { } part)
                    Adopt(part, ref adopted);
        }
        else if (DirectRemake.Adopt(value) is { } taken)
        {
            HeldValues.Hold(taken);
            (adopted ??= []).Add(taken);
        }
    }

    bool IRelinquishesMade.Made(object value)
    {
        var disposed = evaluator.DisposedHeldSlots;
        for (var i = 0; i < disposed.Length; ++i)
            if (DirectRemake.HeldIn(state[disposed[i]]) is { } held && !ReferenceEquals(held, Unresolved) && held is not DirectSlotFault && DirectRemake.HoldsInstance(value, held))
                return true;
        return false;
    }

    void IRelinquishesMade.MarkRetiring(object value)
    {
        var disposed = evaluator.DisposedHeldSlots;
        for (var i = 0; i < disposed.Length; ++i)
            if (DirectRemake.HeldIn(state[disposed[i]]) is { } held && !ReferenceEquals(held, Unresolved) && held is not DirectSlotFault && Holds(value, held))
                DirectRemake.Retiring(held);
    }

    /// <summary>
    /// Determines whether a value is the very instance specified, or is a tuple a part of which holds it
    /// </summary>
    static bool Holds(object value, object held)
    {
        if (MadeInstance.IsSame(value, held))
            return true;
        if (value is not ITuple tuple)
            return false;
        for (int i = 0, ii = tuple.Length; i < ii; ++i)
            if (tuple[i] is { } part && Holds(part, held))
                return true;
        return false;
    }

    /// <summary>
    /// Disposes of what every held slot the observer disposes of resolved to, which is once each because a held value is resolved once and never replaced
    /// </summary>
    private protected override void TearDown()
    {
        ExceptionDispatchInfo? thrown = null;
        try
        {
            base.TearDown();
        }
        catch (Exception ex)
        {
            thrown = ExceptionDispatchInfo.Capture(ex);
        }
        var disposed = evaluator.DisposedHeldSlots;
        for (var i = 0; i < disposed.Length; ++i)
            if (DirectRemake.HeldIn(state[disposed[i]]) is { } value && !ReferenceEquals(value, Unresolved) && value is not DirectSlotFault)
                observer.Engine.Values.LetGoOf(value, LastingReporter);
        for (var waiting = DirectRemake.TakeWaiting(state, evaluator.WaitingSlot); waiting is not null; waiting = waiting.Next)
            observer.Engine.Values.LetGoOf(waiting.Value, LastingReporter, true);
        var shared = evaluator.Shared;
        for (var i = 0; i < shared.Length; ++i)
            try
            {
                ReleaseShared(shared[i]);
            }
            catch (Exception ex)
            {
                Keep(ref thrown, ex);
            }
        thrown?.Throw();
    }

    private protected override Expression Materialize() =>
        ExpressionObserver.ReplaceParametersWithoutOptimization(evaluator.LambdaExpression, argument)!;

    /// <summary>
    /// Takes, and subscribes to, each shared subexpression reached outside every deferred operand, before anything is evaluated, so that a change made while the observation is being built asks for an evaluation once it is built; one whose observation attached to nothing can never change and is not subscribed to
    /// </summary>
    void AcquireShared()
    {
        var shared = evaluator.Shared;
        for (var i = 0; i < shared.Length; ++i)
        {
            if (!shared[i].Eager)
                continue;
            var slot = shared[i].Slot;
            var acquired = shared[i].Acquire(state);
            state[slot] = acquired;
            if (acquired.CanChange)
                state[slot + 1] = acquired.SubscribeDependent(this);
        }
    }

    private protected static object? Box(TResult value) =>
        sharesBooleanBoxes ? BooleanBoxes.Box(EqualityComparer<TResult>.Default.Equals(value, trueResult)) : value;

    void IEvaluationAnnouncer.ClearPendingNotification() =>
        Volatile.Write(ref notificationPending, false);

    /// <summary>
    /// What few observations need: the handlers of <see cref="INotifyDisposing.Disposing"/> and <see cref="INotifyDisposed.Disposed"/>, the arguments made for whatever asked for them, the held slots to be made again, and what a source threw as a site was attached to it; made the first time one is needed, with what the observation was built for, so that an observation needing none of them costs one reference
    /// </summary>
    sealed class Rarely
    {
        internal IReadOnlyList<object?>? Arguments;
        internal EventHandler[]? Disposed;
        internal EventHandler[]? Disposing;
        /// <summary>
        /// The bits of the held slots changes of contents asked to be made again which no evaluation has marked yet, set by the thread told of the change before it asks for an evaluation and taken by the thread evaluating as it begins, so that whichever evaluates after the change marks them
        /// </summary>
        internal long PendingRemakes;
        internal IHousekeepingReporter? Reporter { get; init; }
        /// <summary>
        /// What a source of a value type threw as a site was attached to it, its hash code or its equality, which the observation holds as its fault for as long as it lives rather than evaluating; kept here, since only an observation whose source threw needs it
        /// </summary>
        internal Exception? IdentityFault;
    }

    /// <summary>
    /// Gets whether a source of a value type threw as a site was attached to it, so that the observation holds that as its fault rather than evaluating
    /// </summary>
    private protected bool IdentityFaulted =>
        NeededRarely?.IdentityFault is not null;

    private protected override void HoldIdentityFault(Exception thrown)
    {
        MakeRarely().IdentityFault = thrown;
        Evaluation = (thrown, defaultResult);
    }

    /// <summary>
    /// What a query, or the listener of one, built the observation for, or <c>null</c> where the consumer's own code did; or, once anything in <see cref="Rarely"/> is needed, that, which then holds the former, so that an observation a query builds costs no object for it
    /// </summary>
    object? reporterOrRarely = BuildingFor.Owner;

    Rarely? NeededRarely =>
        Volatile.Read(ref reporterOrRarely) as Rarely;

    /// <summary>
    /// Gets what a query, or the listener of one, built the observation for, or <c>null</c> where the consumer's own code did
    /// </summary>
    IHousekeepingReporter? BuiltFor =>
        Volatile.Read(ref reporterOrRarely) switch { Rarely made => made.Reporter, var held => (IHousekeepingReporter?)held };

    Rarely MakeRarely()
    {
        var held = Volatile.Read(ref reporterOrRarely);
        if (held is Rarely made)
            return made;
        var making = new Rarely { Reporter = (IHousekeepingReporter?)held };
        return ReferenceEquals(Interlocked.CompareExchange(ref reporterOrRarely, making, held), held) ? making : NeededRarely!;
    }

    event EventHandler? INotifyDisposed.Disposed
    {
        add => EventHandlers.Add(ref MakeRarely().Disposed, value);
        remove
        {
            if (NeededRarely is { } made)
                EventHandlers.Remove(ref made.Disposed, value);
        }
    }

    event EventHandler? INotifyDisposing.Disposing
    {
        add => EventHandlers.Add(ref MakeRarely().Disposing, value);
        remove
        {
            if (NeededRarely is { } made)
                EventHandlers.Remove(ref made.Disposing, value);
        }
    }

    /// <remarks>
    /// What a handler of <see cref="INotifyDisposing.Disposing"/> or <see cref="INotifyDisposed.Disposed"/> throws is reported, as what a handler of the evaluation's change throws is, and so is what tearing down throws, which disposal never throws (R2-7)
    /// </remarks>
    void IDisposable.Dispose()
    {
        if (Interlocked.Exchange(ref disposing, 1) != 0)
            return;
        using var call = OwedInterrupts.ThrowFree(this, "a disposal");
        using var reports = new ObserverReports(observer.Engine.Values);
        var e = EventArgs.Empty;
        if (NeededRarely is { } before)
            EventHandlers.Raise(Volatile.Read(ref before.Disposing), this, e, this);
        if (evaluator.IsShared)
            Dispose();
        else
            try
            {
                using (BuildingFor.Releasing(this))
                    Dispose();
            }
            catch (Exception ex) when (ex is not ThreadAbortException)
            {
                var (kind, subject) = HousekeepingFaults.RoleOf(ex, ObserverFaultKind.LibraryDefect);
                ReportsHousekeeping(ex, kind, subject);
            }
        if (IsDisposed && NeededRarely is { } after)
            EventHandlers.Raise(Volatile.Read(ref after.Disposed), this, e, this);
        call.Done();
    }

    protected override void Evaluate()
    {
        if (IdentityFaulted)
            return;
        try
        {
            MarkRemakes();
            var value = evaluator.Evaluate(argument, state);
            if (!IsCurrentResult(value))
                Evaluation = (null, Box(value));
            observer.TraceLogger.WhenTracing()?.LogTrace(EventIds.Epiforge_Extensions_Expressions_ExpressionEvaluated, "{Expression} evaluated directly: {Value}", Expression, value);
        }
        catch (Exception ex)
        {
            Evaluation = (ex, defaultResult);
            observer.TraceLogger.WhenTracing()?.LogTrace(EventIds.Epiforge_Extensions_Expressions_ExpressionFaulted, ex, "{Expression} faulted: {Fault}", Expression, ex);
        }
    }

    /// <summary>
    /// Announces the evaluation once the propagation ends, the observation being its own consumer's only point of contact where a graph node notifies the wrappers subscribed to it
    /// </summary>
    private protected override void NotifyDependentsChanged()
    {
        if (evaluator.IsShared)
        {
            base.NotifyDependentsChanged();
            return;
        }
        if (Volatile.Read(ref disposing) != 0 || EvaluationAnnouncement.Enlisted(this, observer.IsThreadSafe, ref notificationPending))
            return;
        RaiseIfEvaluationChanged();
    }

    private protected override void NotifyDependentsOfValueContentsChanged()
    {
        if (evaluator.IsShared)
        {
            base.NotifyDependentsOfValueContentsChanged();
            return;
        }
        if (Volatile.Read(ref disposing) != 0)
            return;
        notificationForced = true;
        if (EvaluationAnnouncement.Enlisted(this, observer.IsThreadSafe, ref notificationPending))
            return;
        RaiseIfEvaluationChanged();
    }

    /// <summary>
    /// Marks the held slots changes of contents asked to be made again since the last evaluation began, as an evaluation begins
    /// </summary>
    private protected void MarkRemakes()
    {
        if (evaluator.WaitingSlot >= 0 && NeededRarely is { } made && Volatile.Read(ref made.PendingRemakes) != 0)
            DirectRemake.Mark(state, evaluator.RemakeSlots, Interlocked.Exchange(ref made.PendingRemakes, 0));
    }

    private protected override void NoteRemakes(long remakeBits) =>
        Interlocked.Or(ref MakeRarely().PendingRemakes, remakeBits);

    private protected override void DisposeWaiting()
    {
        if (DirectRemake.TakeWaiting(state, evaluator.WaitingSlot) is not { } waiting)
            return;
        if (PropagationScope.IsPropagating)
            PropagationScope.Enlist(new WaitingDisposal(this, waiting));
        else
            DisposeOf(waiting);
    }

    /// <summary>
    /// Disposes of values held slots made again replaced or found equal, once nothing can hold them
    /// </summary>
    void DisposeOf(DirectWaiting? waiting)
    {
        for (; waiting is not null; waiting = waiting.Next)
            observer.Engine.Values.LetGoOf(waiting.Value, LastingReporter, true);
    }

    /// <summary>
    /// Disposes of the values an evaluation's held slots made again replaced or found equal once the propagation which announces the evaluation has announced it, enlisted after the observation's own announcement
    /// </summary>
    sealed class WaitingDisposal(DirectObservableExpression<TArgument, TResult> observation, DirectWaiting waiting) :
        IEvaluationAnnouncer
    {
        public void ClearPendingNotification()
        {
        }

        public void RaiseEvaluationChanged()
        {
        }

        public void RaiseEvaluationChanging()
        {
        }

        public void RaisePendingNotification() =>
            observation.DisposeOf(waiting);

        public void ReportHousekeeping(Exception exception, ObserverFaultKind kind, object? subject) =>
            observation.ReportsHousekeeping(exception, kind, subject);

        public bool ResultEquals(object? x, object? y) =>
            false;
    }

    void IEvaluationAnnouncer.RaiseEvaluationChanged() =>
        EventHandlers.RaiseLoneOrSeveral(Volatile.Read(ref propertyChanged), this, EvaluationPropertyChangedEventArgs, this);

    void IEvaluationAnnouncer.RaiseEvaluationChanging() =>
        EventHandlers.RaiseLoneOrSeveral(Volatile.Read(ref propertyChanging), this, EvaluationPropertyChangingEventArgs, this);

    void IHandlerFaultReporter.ReportHandlerFault(Exception exception, Delegate handler)
    {
        if (handler.Target is Query.ObservableQuery query && exception is not ThreadInterruptedException)
            query.ReportTakingFault(exception);
        else
            observer.Report(exception, ObserverFaultKind.ConsumerHandler, handler.Target, this);
    }

    void IHousekeepingReporter.ReportHousekeeping(Exception exception, ObserverFaultKind kind, object? subject) =>
        ReportsHousekeeping(exception, kind, subject);

    public override IHousekeepingReporter? HousekeepingReporter =>
        evaluator.IsShared ? base.HousekeepingReporter : BuiltFor ?? this;

    public override bool ReportsHousekeeping(Exception exception, ObserverFaultKind kind, object? subject)
    {
        if (evaluator.IsShared)
            return base.ReportsHousekeeping(exception, kind, subject);
        if (BuiltFor is { } building)
            building.ReportHousekeeping(exception, kind, subject);
        else
            observer.Report(exception, kind, subject, this);
        return true;
    }

    void RaiseIfEvaluationChanged() =>
        EvaluationAnnouncement.RaiseIfEvaluationChanged(this, observer, this, ref announcedState, ref notificationForced);

    void IEvaluationAnnouncer.RaisePendingNotification()
    {
        if (Volatile.Read(ref disposing) == 0)
            RaiseIfEvaluationChanged();
    }

    /// <summary>
    /// Lets go of a shared subexpression an evaluation took after the observation was let go of, as what reports for it, so that a teardown of the subexpression left to yet another thread reports what it meets to this observation, and what tearing it down here throws is reported as the housekeeping it is rather than becoming the fault of an observation no one holds (R5b's class at the observation's own release of what it shares)
    /// </summary>
    void ReleaseSharedTakenAfterRelease(SharedSubexpression part)
    {
        using (BuildingFor.Releasing(this))
            try
            {
                ReleaseShared(part);
            }
            catch (Exception ex) when (ex is not ThreadAbortException)
            {
                var (kind, subject) = HousekeepingFaults.RoleOf(ex, ObserverFaultKind.LibraryDefect);
                ReportsHousekeeping(ex, kind, subject);
            }
    }

    /// <summary>
    /// Lets go of a shared subexpression the observation took, leaving its slots retired so that nothing reaching them afterwards takes it again
    /// </summary>
    void ReleaseShared(SharedSubexpression part)
    {
        var slot = part.Slot;
        var taken = state[slot];
        state[slot] = SharedSubexpression.Retired;
        if (taken is not ObservableExpression shared)
            return;
        var subscription = state[slot + 1] as ObservableExpressionSubscription;
        state[slot + 1] = SharedSubexpression.Retired;
        try
        {
            part.Release(shared);
        }
        finally
        {
            if (subscription is not null)
                shared.UnsubscribeDependent(subscription);
        }
    }

    bool IEvaluationAnnouncer.ResultEquals(object? x, object? y) =>
        AnnouncedResults<TResult>.AreEqual(x, y);

    /// <summary>
    /// Subscribes to each shared subexpression an evaluation took for the first time, which is done once the evaluation has returned, as the subscriptions of a deferred operand are, after which the evaluation is repeated so that the result kept is one read after the subscription was in place
    /// </summary>
    private protected bool SubscribeShared()
    {
        if (!evaluator.DefersShared)
            return false;
        var shared = evaluator.Shared;
        var subscribed = false;
        for (var i = 0; i < shared.Length; ++i)
        {
            var slot = shared[i].Slot;
            if (shared[i].Eager || state[slot] is not ObservableExpression { CanChange: true } taken || !ReferenceEquals(state[slot + 1], Unresolved))
                continue;
            state[slot + 1] = taken.SubscribeDependent(this);
            subscribed = true;
            if (Volatile.Read(ref released) != 0)
                ReleaseSharedTakenAfterRelease(shared[i]);
        }
        return subscribed;
    }

    internal override void SubscribeReached(SharedSubexpression part, ObservableExpression shared)
    {
        state[part.Slot + 1] = shared.SubscribeDependent(this);
        if (Volatile.Read(ref released) != 0)
            ReleaseSharedTakenAfterRelease(part);
    }

    /// <summary>
    /// Reads the evaluation the observation was built to as the first one its consumer sees, unless an announcement since has read it already
    /// </summary>
    internal void TakeFirstEvaluation() =>
        EvaluationAnnouncement.TakeFirstEvaluation(observer, this, ref announcedState);

    private protected bool IsCurrentResult(TResult value)
    {
        if (!comparesBeforeBoxing)
            return false;
        var current = CurrentEvaluation;
        return current.Fault is null && current.Result is TResult result && !DirectRemake.IsRetiring(result, value) && EqualityComparer<TResult>.Default.Equals(result, value);
    }

    /// <summary>
    /// Takes a result where the consumer decides by a comparer of its own whether it changed: one the comparer holds equal to the result held is left, and any other is taken, whether or not the two are equal by default equality, as is the first, which is compared with nothing, and as is one replacing a result held slots made again let go of, which is retiring, compared by nothing
    /// </summary>
    private protected void TakeCompared(TResult value, IEqualityComparer<TResult> comparer)
    {
        var current = CurrentEvaluation;
        if (current.Fault is null && (current.Result is TResult held ? value is not null && !ReferenceEquals(current.Result, defaultResult) && !DirectRemake.IsRetiring(held, value) && comparer.Equals(held, value) : value is null))
            return;
        ReplaceResult(Box(value));
    }

    /// <summary>
    /// Determines whether a result is the one last announced, by the comparer of a consumer which decides that by one of its own, to which the result an observation holds before it has evaluated equals no other
    /// </summary>
    private protected bool ComparedResultEquals(object? x, object? y) =>
        ReferenceEquals(x, y) || x is TResult announced && y is TResult current && !ReferenceEquals(x, defaultResult) && evaluator.ResultComparer!.Equals(announced, current);

    protected override void OnInitialization()
    {
        try
        {
            AcquireShared();
            ObservationSeams.Attaching?.Invoke(this);
            Attach(evaluator.Sites!, argument, state, evaluator.LinkOffset);
            EvaluateIfNotDeferred();
        }
        catch (Exception ex)
        {
            DisposeCore();
            ExceptionDispatchInfo.Capture(ex).Throw();
        }
    }

    /// <summary>
    /// Evaluates now where the observation reads one shared subexpression, and otherwise once the propagation of the change has reached every shared subexpression it moves, so that the observation is evaluated once for one change however many of them it reads, and never against one which has yet to take that change
    /// </summary>
    private protected override void OnSharedChanged()
    {
        if (evaluator.Shared.Length == 1 || !PropagationScope.Defer(this))
            EvaluateOnce(true);
    }
}

/// <summary>
/// An observation of an expression which defers the evaluation of one or more of its operands, and which therefore attaches the subscriptions of an operand only once an evaluation has reached it
/// </summary>
/// <remarks>
/// The evaluation is repeated after a group is attached so that the result kept is one read after the subscription was in place, which is the order the graph's nodes observe
/// </remarks>
class DeferringDirectObservableExpression<TArgument, TResult> :
    DirectObservableExpression<TArgument, TResult>
{
    internal DeferringDirectObservableExpression(ExpressionObserver observer, DirectEvaluator<TArgument, TResult> evaluator, TArgument argument, object?[] state) :
        base(observer, evaluator, argument, state)
    {
    }

    long attachedGroups;
    /// <summary>
    /// The operands not always evaluated which the last evaluation entered
    /// </summary>
    long reachedGroups;

    internal override bool CanChange =>
        true;

    /// <summary>
    /// Moves the subscriptions of every link whose value is not the one they are attached to, of which an observation with no link has none
    /// </summary>
    private protected virtual bool AttachChangedLinks() =>
        false;

    /// <summary>
    /// Moves the subscriptions of every link the evaluation just made found changed, yielding whether the evaluation is to be made again, which it is where it was to be already
    /// </summary>
    /// <remarks>
    /// Links which move, and nothing else, have the evaluation made again as many times as the lambda has links, and its result is then taken as it is. What led to a link which moved is listened to before the next evaluation, so a further move is either heard, and asks for an evaluation of its own, or is of a link behind that one, of which there are no more than that; a link still moving by then, as one which leads to something made afresh at each read does, is followed to what was read last, and a change made there between that read and the listening is missed until the next change. Where comparing or following a link threw, the evaluation is told of as to be made again so that its result does not take the place of the fault held, and so is not made; one released meanwhile is not evaluated again for its links
    /// </remarks>
    bool FollowsAnotherLink(bool again, ref int moves) =>
        AttachChangedLinks() && !again ? moves++ < evaluator.LinkCount && Volatile.Read(ref released) == 0 || IdentityFaulted : again;

    /// <summary>
    /// Marks every link as one the evaluation about to begin has not reached, of which an observation with no link has none
    /// </summary>
    private protected virtual void MarkLinksUnreached()
    {
    }

    /// <summary>
    /// Settles every link the evaluation just made did not reach, of which an observation with no link has none
    /// </summary>
    private protected virtual void SettleUnreachedLinks()
    {
    }

    /// <summary>
    /// Attaches the subscriptions of a deferred group, which is done the first time the operand of that group is evaluated because that is when the graph attaches the nodes of that operand
    /// </summary>
    /// <remarks>
    /// Each attachment is kept in a slot of its own, which only the thread attaching the group writes, and is taken back out of it and detached where the observation was released in the meantime, so that whichever of this and the tearing down takes an attachment out of its slot is the one which detaches it
    /// </remarks>
    bool AttachDeferred(int group)
    {
        var attached = false;
        var sites = evaluator.Sites!;
        var deferredSites = evaluator.DeferredSites;
        for (var s = 0; s < deferredSites.Length; ++s)
        {
            var site = sites[deferredSites[s]];
            if (site.DeferredGroup != group || AttachSite(site, argument, state, evaluator.LinkOffset) is not { } attachment)
                continue;
            var slot = evaluator.DeferredAttachmentOffset + s;
            Interlocked.Exchange(ref state[slot], attachment);
            if (Volatile.Read(ref released) != 0 && Interlocked.Exchange(ref state[slot], null) is DirectSubscriptionAttachment releasing)
                observer.DirectSubscriptions.Detach(releasing);
            attached = true;
        }
        return attached;
    }

    bool AttachNewlyReached()
    {
        var attached = false;
        for (int group = 0, groups = evaluator.DeferredGroupCount; group < groups; ++group)
        {
            if (state[evaluator.ReachedOffset + group] is null)
                continue;
            var bit = 1L << group;
            var current = Interlocked.Read(ref attachedGroups);
            while ((current & bit) == 0)
            {
                var exchanged = Interlocked.CompareExchange(ref attachedGroups, current | bit, current);
                if (exchanged == current)
                {
                    attached |= AttachDeferred(group + 1);
                    break;
                }
                current = exchanged;
            }
        }
        return attached;
    }

    protected override void Evaluate()
    {
        var moves = 0;
        var owed = false;
        var repeats = 0;
        var interrupted = default(EvaluatingFor.Frame);
        while (true)
        {
            if (IdentityFaulted)
                return;
            try
            {
                owed = false;
                MarkLinksUnreached();
                Array.Clear(state, evaluator.ReachedOffset, evaluator.DeferredGroupCount);
                MarkRemakes();
                interrupted = EvaluatingFor.Begin(state, this);
                var value = evaluator.Evaluate(argument, state);
                EvaluatingFor.End(state, interrupted);
                SettleUnreachedLinks();
                var again = FollowsAnotherLink(AttachNewlyReached() | (owed |= RecordReached(ref repeats)) | SubscribeShared(), ref moves);
                if (again)
                    continue;
                if (!IsCurrentResult(value))
                    Evaluation = (null, Box(value));
                observer.TraceLogger.WhenTracing()?.LogTrace(EventIds.Epiforge_Extensions_Expressions_ExpressionEvaluated, "{Expression} evaluated directly: {Value}", Expression, value);
                return;
            }
            catch (Exception ex)
            {
                var isInterrupt = OwedInterrupts.Owe(ex);
                EvaluatingFor.End(state, interrupted);
                if (!isInterrupt)
                    SettleUnreachedLinks();
                var again = FollowsAnotherLink(AttachNewlyReached() | (owed |= RecordReached(ref repeats)) | SubscribeShared(), ref moves);
                if (again && !isInterrupt)
                    continue;
                Evaluation = (ex, defaultResult);
                observer.TraceLogger.WhenTracing()?.LogTrace(EventIds.Epiforge_Extensions_Expressions_ExpressionFaulted, ex, "{Expression} faulted: {Fault}", Expression, ex);
                return;
            }
        }
    }

    /// <summary>
    /// Evaluates as an observation which defers an operand does, taking the result by the comparer of a consumer which decides by one of its own whether it changed
    /// </summary>
    private protected void EvaluateComparing()
    {
        var moves = 0;
        var owed = false;
        var repeats = 0;
        var interrupted = default(EvaluatingFor.Frame);
        while (true)
        {
            if (IdentityFaulted)
                return;
            try
            {
                owed = false;
                MarkLinksUnreached();
                Array.Clear(state, evaluator.ReachedOffset, evaluator.DeferredGroupCount);
                MarkRemakes();
                interrupted = EvaluatingFor.Begin(state, this);
                var value = evaluator.Evaluate(argument, state);
                EvaluatingFor.End(state, interrupted);
                SettleUnreachedLinks();
                var again = FollowsAnotherLink(AttachNewlyReached() | (owed |= RecordReached(ref repeats)) | SubscribeShared(), ref moves);
                if (again)
                    continue;
                TakeCompared(value, evaluator.ResultComparer!);
                observer.TraceLogger.WhenTracing()?.LogTrace(EventIds.Epiforge_Extensions_Expressions_ExpressionEvaluated, "{Expression} evaluated directly: {Value}", Expression, value);
                return;
            }
            catch (Exception ex)
            {
                var isInterrupt = OwedInterrupts.Owe(ex);
                EvaluatingFor.End(state, interrupted);
                if (!isInterrupt)
                    SettleUnreachedLinks();
                var again = FollowsAnotherLink(AttachNewlyReached() | (owed |= RecordReached(ref repeats)) | SubscribeShared(), ref moves);
                if (again && !isInterrupt)
                    continue;
                Evaluation = (ex, defaultResult);
                observer.TraceLogger.WhenTracing()?.LogTrace(EventIds.Epiforge_Extensions_Expressions_ExpressionFaulted, ex, "{Expression} faulted: {Fault}", Expression, ex);
                return;
            }
        }
    }

    private protected override bool Heeds(int group) =>
        (Volatile.Read(ref reachedGroups) & 1L << group - 1) != 0;

    /// <summary>
    /// Publishes the operands the evaluation just made entered, yielding whether it entered one the record it was made under did not have, in which case the evaluation is to be made again
    /// </summary>
    /// <remarks>
    /// A change of a member read within such an operand, announced before this is published, is not heeded, though the evaluation may have read the member before the change was made. The source stored the value behind a full fence before announcing it, so an evaluation made after the publication reads it, which is why the evaluation is made again; a change announced after the publication is heeded. Where the evaluation made again enters yet another operand, every operand is published as entered for the one after it, so that whatever that one reads is heeded while it reads, and what it did enter is published once it has: a call therefore ends, whatever the source answers. Where what the evaluation entered is what is published already, nothing is published again: the record is written only by the thread making the observation's evaluation, one at a time, so what is read is what was last published, and a change announced meanwhile was heeded by that record as it stands
    /// </remarks>
    bool RecordReached(ref int repeats)
    {
        var reached = 0L;
        for (int group = 0, groups = evaluator.DeferredGroupCount; group < groups; ++group)
            if (state[evaluator.ReachedOffset + group] is not null)
                reached |= 1L << group;
        if (Volatile.Read(ref reachedGroups) == reached)
            return false;
        if ((reached & ~Interlocked.Exchange(ref reachedGroups, reached)) == 0)
            return false;
        if (++repeats > 1)
            Interlocked.Exchange(ref reachedGroups, -1);
        return true;
    }

    internal override void GatherRefused(RefusedRecords gathered)
    {
        base.GatherRefused(gathered);
        for (int slot = evaluator.DeferredAttachmentOffset, end = slot + evaluator.DeferredSites.Length; slot < end; ++slot)
            gathered.Gather(Volatile.Read(ref state[slot]));
    }

    private protected override void DetachDeferred(ref ExceptionDispatchInfo? thrown)
    {
        for (int slot = evaluator.DeferredAttachmentOffset, end = slot + evaluator.DeferredSites.Length; slot < end; ++slot)
            if (Interlocked.Exchange(ref state[slot], null) is DirectSubscriptionAttachment attachment)
                Detach(attachment, ref thrown);
    }
}

/// <summary>
/// An observation of an expression which reads a member through a value which can notify, and which therefore holds the state needed to move that subscription as the value is replaced
/// </summary>
/// <remarks>
/// That state is slots of the one the evaluator lays out: for each link what the evaluation last reached through it and what its subscriptions are attached to, and for each site which follows a link its attachment. An observation which defers an operand and follows nothing has none of them
/// </remarks>
class LinkingDirectObservableExpression<TArgument, TResult> :
    DeferringDirectObservableExpression<TArgument, TResult>
{
    internal LinkingDirectObservableExpression(ExpressionObserver observer, DirectEvaluator<TArgument, TResult> evaluator, TArgument argument, object?[] state) :
        base(observer, evaluator, argument, state)
    {
    }

    /// <summary>
    /// Moves the subscriptions of every link whose value is not the one they are attached to, which is what the graph's node does when the value it read last is not the value it reads now
    /// </summary>
    private protected override bool AttachChangedLinks()
    {
        var moved = false;
        var linkOffset = evaluator.LinkOffset;
        var attachedLinkOffset = evaluator.AttachedLinkOffset;
        for (int i = 0, links = evaluator.LinkCount; i < links; ++i)
        {
            var current = state[linkOffset + i];
            var attached = state[attachedLinkOffset + i];
            if (ReferenceEquals(current, attached) || ReferenceEquals(current, Unresolved) || current is ValueType && attached is ValueType && IsSameLink(current, attached, ref moved) || !ReferenceEquals(Interlocked.CompareExchange(ref state[attachedLinkOffset + i], current, attached), attached))
                continue;
            var sites = evaluator.Sites!;
            var linkSites = evaluator.LinkSites;
            for (var s = 0; s < linkSites.Length; ++s)
            {
                var site = sites[linkSites[s]];
                if (site.Link != i)
                    continue;
                MoveSite(site, evaluator.LinkAttachmentOffset + s, current, linkOffset);
                moved = true;
            }
        }
        return moved;
    }

    /// <summary>
    /// Determines whether a value of a value type is the link attached to, boxed afresh, which it is while it equals it and each of its fields holds the same, since an equality may leave out the very field its event is reached by; what its equality throws is held as the observation's fault, the link being left as it is and yet told of as moved, so that the evaluation under way does not put a value in place of the fault
    /// </summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    bool IsSameLink(object current, object attached, ref bool moved)
    {
        try
        {
            return DirectSubscriptionRegistry.IdentityEquals(current, attached) && MadeInstance.IsCopy(current, attached);
        }
        catch (SourceIdentityException identityThrew)
        {
            HoldIdentityFault(identityThrew.InnerException!);
            moved = true;
            return true;
        }
    }

    private protected override void MarkLinksUnreached() =>
        Array.Fill(state, Unresolved, evaluator.LinkOffset, evaluator.LinkCount);

    /// <summary>
    /// Moves the subscription of one site to what its link now reaches, kept out of line so that it is compiled apart from the pass over the links
    /// </summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    void MoveSite(DirectSubscriptionSite site, int slot, object? current, int linkOffset)
    {
        if (Interlocked.Exchange(ref state[slot], null) is DirectSubscriptionAttachment previous)
            observer.DirectSubscriptions.Detach(previous);
        if (current is not null && AttachSite(site, argument, state, linkOffset) is { } attachment)
        {
            Volatile.Write(ref state[slot], attachment);
            if (Volatile.Read(ref released) != 0 && Interlocked.Exchange(ref state[slot], null) is DirectSubscriptionAttachment releasing)
                observer.DirectSubscriptions.Detach(releasing);
        }
    }

    protected override void Evaluate()
    {
        base.Evaluate();
        LetGoOfLeft();
    }

    /// <summary>
    /// Lets go of whatever the observation is attached to within an operand the evaluation just made did not enter, where the change it was made for may have replaced it, which a change heeded outside that operand does without the observation being told of another it does not heed; what cannot have been replaced so stays attached, so that an operand entered again finds it there. What an accessor throws as it is let go of is reported, so that the change goes on
    /// </summary>
    private protected void LetGoOfLeft()
    {
        var left = evaluator.LinkSitesLeft;
        for (var i = 0; i < left.Length; ++i)
        {
            var site = evaluator.Sites![evaluator.LinkSites[left[i]]];
            if (state[evaluator.AttachedLinkOffset + site.Link] is not null && !Heeds(site.DeferredGroup))
            {
                try
                {
                    BetweenEvaluations();
                }
                catch (Exception ex) when (ex is not ThreadAbortException && ReportsHousekeeping(ex))
                {
                }
                return;
            }
        }
    }

    private protected override void ReleaseUnread() =>
        TryDoBetweenEvaluations();

    /// <remarks>
    /// Letting go is done as an evaluation is, by a thread which holds the observation, so that it is never done beside an evaluation which is entering the operand and attaching through the same value. Where an evaluation is under way nothing is let go of: what stays attached is let go of when the observation is next told of a change it does not heed, or attached afresh when the operand is next entered. A link which a site outside every operand not entered also follows is read by each evaluation, so what it reaches is known and nothing through it is let go of; letting go of it would have the next evaluation find it moved and attach every site following it again, the ones not heeded too, and a change announced to them would let go of it once more, without end
    /// </remarks>
    private protected override void BetweenEvaluations()
    {
        var sites = evaluator.Sites!;
        var linkSites = evaluator.LinkSites;
        ExceptionDispatchInfo? thrown = null;
        for (var s = 0; s < linkSites.Length; ++s)
        {
            var site = sites[linkSites[s]];
            if (site.DeferredGroup == 0 || Heeds(site.DeferredGroup) || IsLinkHeeded(sites, linkSites, site.Link))
                continue;
            Interlocked.Exchange(ref state[evaluator.AttachedLinkOffset + site.Link], null);
            Interlocked.Exchange(ref state[evaluator.LinkOffset + site.Link], Unresolved);
            if (Interlocked.Exchange(ref state[evaluator.LinkAttachmentOffset + s], null) is DirectSubscriptionAttachment attachment)
                Detach(attachment, ref thrown);
        }
        thrown?.Throw();
    }

    /// <summary>
    /// Determines whether a site outside every operand the last evaluation did not enter follows the specified link
    /// </summary>
    bool IsLinkHeeded(DirectSubscriptionSite[] sites, int[] linkSites, int link)
    {
        for (var s = 0; s < linkSites.Length; ++s)
        {
            var site = sites[linkSites[s]];
            if (site.Link == link && (site.DeferredGroup == 0 || Heeds(site.DeferredGroup)))
                return true;
        }
        return false;
    }

    /// <summary>
    /// Settles every link the evaluation just made did not reach as the graph's node for its target would have, which evaluates whatever operands beside it do, putting back what a link is attached to where settling it faulted or its deferred group has not been reached
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private protected override void SettleUnreachedLinks()
    {
        var linkOffset = evaluator.LinkOffset;
        for (int i = 0, links = evaluator.LinkCount; i < links; ++i)
            if (ReferenceEquals(state[linkOffset + i], Unresolved))
            {
                if (IsAnyToSettle(i))
                    ((Func<TArgument, object?[], object?>)evaluator.Settler)(argument, state);
                for (var j = i; j < links; ++j)
                    if (ReferenceEquals(state[linkOffset + j], Unresolved))
                        state[linkOffset + j] = Volatile.Read(ref state[evaluator.AttachedLinkOffset + j]);
                return;
            }
    }

    /// <summary>
    /// Determines whether the settler would settle any of the links the evaluation just made did not reach, the specified one being the first of them, as it settles only one it is asked to settle in an operand the evaluation entered, so that a lambda whose evaluations leave behind only links of operands they did not enter never compiles it
    /// </summary>
    bool IsAnyToSettle(int first)
    {
        for (int i = first, links = evaluator.LinkCount; i < links; ++i)
            if (ReferenceEquals(state[evaluator.LinkOffset + i], Unresolved) && IsReached(i))
                return true;
        return false;
    }

    /// <summary>
    /// Determines whether the evaluation just made entered the operand the specified link is settled in
    /// </summary>
    bool IsReached(int link)
    {
        var linkSites = evaluator.LinkSites;
        for (var s = 0; s < linkSites.Length; ++s)
        {
            var site = evaluator.Sites![linkSites[s]];
            if (site.Link == link)
                return site.DeferredGroup == 0 || state[evaluator.ReachedOffset + site.DeferredGroup - 1] is not null;
        }
        return false;
    }

    private protected override void TearDown()
    {
        ExceptionDispatchInfo? thrown = null;
        try
        {
            base.TearDown();
        }
        catch (Exception ex)
        {
            thrown = ExceptionDispatchInfo.Capture(ex);
        }
        for (int slot = evaluator.LinkAttachmentOffset, end = slot + evaluator.LinkSites.Length; slot < end; ++slot)
            if (Interlocked.Exchange(ref state[slot], null) is DirectSubscriptionAttachment attachment)
                Detach(attachment, ref thrown);
        thrown?.Throw();
    }

    internal override void GatherRefused(RefusedRecords gathered)
    {
        base.GatherRefused(gathered);
        for (int slot = evaluator.LinkAttachmentOffset, end = slot + evaluator.LinkSites.Length; slot < end; ++slot)
            gathered.Gather(Volatile.Read(ref state[slot]));
    }
}
