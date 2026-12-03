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
}

abstract class DirectObservableExpression(ExpressionObserver observer, Type type, bool hasSoleDependent) :
    ObservableExpression(observer, type, false, hasSoleDependent),
    IObservableExpressionDependent
{
    private protected static readonly bool[] noDeferredGroups = [];
    private protected static readonly object?[] noHeld = [];
    private protected static readonly object?[] noLinks = [];

    internal static readonly object Unresolved = new DirectSlotUnresolved();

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
            MemberExpression { Member: PropertyInfo property, Expression: null } => property.GetValue(null),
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

    private protected override void TearDown()
    {
        switch (attachments)
        {
            case DirectSubscriptionAttachment attachment:
                observer.DirectSubscriptions.Detach(attachment);
                break;
            case DirectSubscriptionAttachment[] attached:
                for (var i = 0; i < attached.Length; ++i)
                    observer.DirectSubscriptions.Detach(attached[i]);
                break;
        }
        RemovedFromCache();
    }

    static int CountAttachments(object? attached) =>
        attached switch
        {
            DirectSubscriptionAttachment => 1,
            DirectSubscriptionAttachment[] array => array.Length,
            _ => 0
        };

    /// <summary>
    /// Copies what the observation is attached to into the start of an array, yielding how many there were
    /// </summary>
    static int CopyAttachments(object? attached, DirectSubscriptionAttachment[] destination)
    {
        switch (attached)
        {
            case DirectSubscriptionAttachment attachment:
                destination[0] = attachment;
                return 1;
            case DirectSubscriptionAttachment[] array:
                Array.Copy(array, destination, array.Length);
                return array.Length;
            default:
                return 0;
        }
    }

    /// <summary>
    /// Counts the sites of a group which resolve to something to attach to, which is done before anything is allocated so that the array of attachments is made once at the size it will keep
    /// </summary>
    static int Attaching(DirectSubscriptionSite[] sites, int group, object? argument, object?[] values, object?[] links)
    {
        var attaching = 0;
        for (var i = 0; i < sites.Length; ++i)
        {
            var site = sites[i];
            if (site.DeferredGroup != group || site.Link >= 0)
                continue;
            var source = site.ResolveSource(argument, values, links);
            if (source is not null && site.ResolveKind(source) is not DirectSubscriptionKind.None)
                ++attaching;
        }
        return attaching;
    }

    /// <summary>
    /// Attaches one site to whatever its source resolves to now, which is <c>null</c> where that value notifies of nothing the site wants
    /// </summary>
    private protected DirectSubscriptionAttachment? AttachSite(DirectSubscriptionSite site, object? argument, object?[] values, object?[] links)
    {
        var source = site.ResolveSource(argument, values, links);
        return source is null || site.ResolveKind(source) is var kind && kind is DirectSubscriptionKind.None ? null : observer.DirectSubscriptions.Attach(source, kind, site.PropertyName, this, site.ForcesNotification);
    }

    private protected void Attach(DirectSubscriptionSite[] sites, object? argument, object?[] values, object?[] links)
    {
        if (Attaching(sites, 0, argument, values, links) is var attaching && attaching == 0)
            return;
        var attached = attaching == 1 ? null : new DirectSubscriptionAttachment[attaching];
        var index = 0;
        for (var i = 0; i < sites.Length; ++i)
        {
            var site = sites[i];
            if (site.DeferredGroup != 0 || site.Link >= 0)
                continue;
            if (AttachSite(site, argument, values, links) is not { } attachment)
                continue;
            if (attached is null)
            {
                attachments = attachment;
                return;
            }
            attached[index++] = attachment;
        }
        attachments = attached;
    }

    /// <summary>
    /// Attaches the subscriptions of a deferred group, which is done the first time the operand of that group is evaluated because that is when the graph attaches the nodes of that operand
    /// </summary>
    private protected bool AttachDeferred(DirectSubscriptionSite[] sites, int group, object? argument, object?[] values, object?[] links)
    {
        if (Attaching(sites, group, argument, values, links) is var attaching && attaching == 0)
            return false;
        var current = attachments;
        var updated = new DirectSubscriptionAttachment[CountAttachments(current) + attaching];
        var index = CopyAttachments(current, updated);
        for (var i = 0; i < sites.Length; ++i)
        {
            var site = sites[i];
            if (site.DeferredGroup != group || site.Link >= 0)
                continue;
            if (AttachSite(site, argument, values, links) is { } attachment)
                updated[index++] = attachment;
        }
        while (!ReferenceEquals(Interlocked.CompareExchange(ref attachments, updated, current), current))
        {
            var latest = attachments;
            var merged = new DirectSubscriptionAttachment[CountAttachments(latest) + attaching];
            Array.Copy(updated, updated.Length - attaching, merged, CopyAttachments(latest, merged), attaching);
            current = latest;
            updated = merged;
        }
        if (Volatile.Read(ref released) != 0)
            for (var i = updated.Length - attaching; i < updated.Length; ++i)
                observer.DirectSubscriptions.Detach(updated[i]);
        return true;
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

    internal void OnSourceChanged(bool forcesNotification)
    {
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
    IObservableExpression<TArgument, TResult>
{
    static readonly bool sharesBooleanBoxes = typeof(TResult) == typeof(bool);
    static readonly TResult trueResult = typeof(TResult) == typeof(bool) ? (TResult)(object)true : default!;

    /// <summary>
    /// Instantiates an observation which evaluates by invoking a compiled delegate rather than by building a graph of observable expressions
    /// </summary>
    /// <remarks>
    /// Everything belonging to the lambda rather than to this observation of it is reached through the evaluator, which every observation of that lambda shares, so that an observation carries a reference to it instead of one to each. What remains here is what differs between two observations of one lambda: the argument, the values resolved for it, and the slots its held subexpressions resolve into
    /// </remarks>
    internal DirectObservableExpression(ExpressionObserver observer, DirectEvaluator evaluator, Func<TArgument, object?[], bool[], object?[], object?[], TResult> evaluate, TArgument argument, object?[] values, object?[] held) :
        base(observer, evaluator.ResultType, !evaluator.IsShared)
    {
        this.argument = argument;
        comparesBeforeBoxing = typeof(TResult).IsValueType && evaluator.ResultType == typeof(TResult);
        this.evaluate = evaluate;
        this.evaluator = evaluator;
        this.held = held;
        this.values = values;
    }

    /// <summary>
    /// What the observation last announced, which is what its consumer reads, since a change is announced only once the propagation which made it has ended
    /// </summary>
    object? announcedState = EvaluationAnnouncement.Unread;
    private protected readonly TArgument argument;
    IReadOnlyList<object?>? arguments;
    readonly bool comparesBeforeBoxing;
    /// <summary>
    /// Is set as disposal begins, so that the observation reports itself disposed and announces nothing from that moment, as the wrapper it is no longer consumed through did
    /// </summary>
    int disposing;
    private protected readonly Func<TArgument, object?[], bool[], object?[], object?[], TResult> evaluate;
    private protected readonly DirectEvaluator evaluator;
    private protected readonly object?[] held;
    bool notificationForced;
    bool notificationPending;
    private protected readonly object?[] values;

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
            if (arguments is { } made)
                return made;
            Interlocked.CompareExchange(ref arguments, [argument], null);
            return arguments!;
        }
    }

    (Exception? Fault, TResult Result) IObservableExpression<TResult>.Evaluation
    {
        get
        {
            var (fault, result) = Decode(Volatile.Read(ref announcedState));
            return (fault, (TResult)result!);
        }
    }

    bool IDisposalStatus.IsDisposed =>
        Volatile.Read(ref disposing) != 0;

    public IExpressionObserver Observer =>
        observer;

    public event PropertyChangedEventHandler? PropertyChanged;

    public event PropertyChangingEventHandler? PropertyChanging;

    /// <summary>
    /// Disposes of what every held slot the observer disposes of resolved to, which is once each because a held value is resolved once and never replaced
    /// </summary>
    private protected override void TearDown()
    {
        base.TearDown();
        var disposed = evaluator.DisposedHeldSlots;
        for (var i = 0; i < disposed.Length; ++i)
            if (held[disposed[i]] is { } value && !ReferenceEquals(value, Unresolved) && value is not DirectSlotFault)
                observer.DisposeIfPossible(value);
        var shared = evaluator.Shared;
        for (var i = 0; i < shared.Length; ++i)
            ReleaseShared(i);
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
            var acquired = shared[i].Acquire(values);
            values[slot] = acquired;
            if (acquired.CanChange)
                values[slot + 1] = acquired.SubscribeDependent(this);
        }
    }

    private protected static object? Box(TResult value) =>
        sharesBooleanBoxes ? BooleanBoxes.Box(EqualityComparer<TResult>.Default.Equals(value, trueResult)) : value;

    void IEvaluationAnnouncer.ClearPendingNotification() =>
        Volatile.Write(ref notificationPending, false);

    void IDisposable.Dispose()
    {
        Volatile.Write(ref disposing, 1);
        Dispose();
    }

    protected override void Evaluate()
    {
        try
        {
            var value = evaluate(argument, values, noDeferredGroups, noLinks, held);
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
        if (Volatile.Read(ref disposing) != 0 || EvaluationAnnouncement.Enlisted(this, observer, ref notificationPending))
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
        if (EvaluationAnnouncement.Enlisted(this, observer, ref notificationPending))
            return;
        RaiseIfEvaluationChanged();
    }

    void IEvaluationAnnouncer.RaiseEvaluationChanged() =>
        PropertyChanged?.Invoke(this, EvaluationPropertyChangedEventArgs);

    void IEvaluationAnnouncer.RaiseEvaluationChanging() =>
        PropertyChanging?.Invoke(this, EvaluationPropertyChangingEventArgs);

    void RaiseIfEvaluationChanged() =>
        EvaluationAnnouncement.RaiseIfEvaluationChanged(this, observer, this, ref announcedState, ref notificationForced);

    void IEvaluationAnnouncer.RaisePendingNotification()
    {
        if (Volatile.Read(ref disposing) == 0)
            RaiseIfEvaluationChanged();
    }

    /// <summary>
    /// Lets go of a shared subexpression the observation took, leaving its slots retired so that nothing reaching them afterwards takes it again
    /// </summary>
    void ReleaseShared(int index)
    {
        var slot = evaluator.Shared[index].Slot;
        var taken = values[slot];
        values[slot] = SharedSubexpression.Retired;
        if (taken is not ObservableExpression shared)
            return;
        if (values[slot + 1] is ObservableExpressionSubscription subscription)
            shared.UnsubscribeDependent(subscription);
        values[slot + 1] = SharedSubexpression.Retired;
        evaluator.Shared[index].Release(shared);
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
            if (shared[i].Eager || values[slot] is not ObservableExpression { CanChange: true } taken || !ReferenceEquals(values[slot + 1], Unresolved))
                continue;
            values[slot + 1] = taken.SubscribeDependent(this);
            subscribed = true;
            if (Volatile.Read(ref released) != 0)
                ReleaseShared(i);
        }
        return subscribed;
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
        return current.Fault is null && current.Result is TResult result && EqualityComparer<TResult>.Default.Equals(result, value);
    }

    protected override void OnInitialization()
    {
        try
        {
            AcquireShared();
            Attach(evaluator.Sites!, argument, values, noLinks);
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
    internal DeferringDirectObservableExpression(ExpressionObserver observer, DirectEvaluator evaluator, Func<TArgument, object?[], bool[], object?[], object?[], TResult> evaluate, TArgument argument, object?[] values, object?[] held, bool[] reached) :
        base(observer, evaluator, evaluate, argument, values, held) =>
        this.reached = reached;

    long attachedGroups;
    readonly bool[] reached;

    internal override bool CanChange =>
        true;

    /// <summary>
    /// Gets the values the observation is following, of which an observation with no link has none
    /// </summary>
    private protected virtual object?[] Links =>
        noLinks;

    /// <summary>
    /// Moves the subscriptions of every link whose value is not the one they are attached to, of which an observation with no link has none
    /// </summary>
    private protected virtual bool AttachChangedLinks() =>
        false;

    /// <summary>
    /// Marks every link as one the evaluation about to begin has not reached, of which an observation with no link has none
    /// </summary>
    private protected virtual void MarkLinksUnreached()
    {
    }

    /// <summary>
    /// Settles every link the evaluation just made did not reach, of which an observation with no link has none
    /// </summary>
    private protected virtual void SettleUnreachedLinks(bool[] reached)
    {
    }

    bool AttachNewlyReached()
    {
        var attached = false;
        for (var group = 0; group < reached.Length; ++group)
        {
            if (!reached[group])
                continue;
            var bit = 1L << group;
            var current = Interlocked.Read(ref attachedGroups);
            while ((current & bit) == 0)
            {
                var exchanged = Interlocked.CompareExchange(ref attachedGroups, current | bit, current);
                if (exchanged == current)
                {
                    attached |= AttachDeferred(evaluator.Sites!, group + 1, argument, values, Links);
                    break;
                }
                current = exchanged;
            }
        }
        return attached;
    }

    protected override void Evaluate()
    {
        var moved = false;
        while (true)
        {
            try
            {
                MarkLinksUnreached();
                var value = evaluate(argument, values, reached, Links, held);
                SettleUnreachedLinks(reached);
                var again = AttachNewlyReached() | SubscribeShared();
                if (!moved && AttachChangedLinks())
                    again = moved = true;
                if (again)
                    continue;
                if (!IsCurrentResult(value))
                    Evaluation = (null, Box(value));
                observer.TraceLogger.WhenTracing()?.LogTrace(EventIds.Epiforge_Extensions_Expressions_ExpressionEvaluated, "{Expression} evaluated directly: {Value}", Expression, value);
                return;
            }
            catch (Exception ex)
            {
                SettleUnreachedLinks(reached);
                var again = AttachNewlyReached() | SubscribeShared();
                if (!moved && AttachChangedLinks())
                    again = moved = true;
                if (again)
                    continue;
                Evaluation = (ex, defaultResult);
                observer.TraceLogger.WhenTracing()?.LogTrace(EventIds.Epiforge_Extensions_Expressions_ExpressionFaulted, ex, "{Expression} faulted: {Fault}", Expression, ex);
                return;
            }
        }
    }
}

/// <summary>
/// An observation of an expression which reads a member through a value which can notify, and which therefore holds the state needed to move that subscription as the value is replaced
/// </summary>
/// <remarks>
/// This state is kept apart from the deferred group state above so that an observation which defers an operand and follows nothing pays nothing for the following
/// </remarks>
sealed class LinkingDirectObservableExpression<TArgument, TResult> :
    DeferringDirectObservableExpression<TArgument, TResult>
{
    internal LinkingDirectObservableExpression(ExpressionObserver observer, DirectEvaluator evaluator, Func<TArgument, object?[], bool[], object?[], object?[], TResult> evaluate, TArgument argument, object?[] values, object?[] held, bool[] reached, object?[] links) :
        base(observer, evaluator, evaluate, argument, values, held, reached)
    {
        attachedLinks = links.Length == 0 ? links : new object?[links.Length];
        linkAttachments = evaluator.LinkSites.Length == 0 ? [] : new DirectSubscriptionAttachment?[evaluator.LinkSites.Length];
        this.links = links;
    }

    readonly object?[] attachedLinks;
    readonly DirectSubscriptionAttachment?[] linkAttachments;
    readonly object?[] links;

    private protected override object?[] Links =>
        links;

    /// <summary>
    /// Moves the subscriptions of every link whose value is not the one they are attached to, which is what the graph's node does when the value it read last is not the value it reads now
    /// </summary>
    private protected override bool AttachChangedLinks()
    {
        var moved = false;
        for (var i = 0; i < links.Length; ++i)
        {
            var current = links[i];
            var attached = attachedLinks[i];
            if (ReferenceEquals(current, attached) || ReferenceEquals(current, Unresolved) || !ReferenceEquals(Interlocked.CompareExchange(ref attachedLinks[i], current, attached), attached))
                continue;
            var sites = evaluator.Sites!;
            var linkSites = evaluator.LinkSites;
            for (var s = 0; s < linkSites.Length; ++s)
            {
                var site = sites[linkSites[s]];
                if (site.Link != i)
                    continue;
                if (Interlocked.Exchange(ref linkAttachments[s], null) is { } previous)
                    observer.DirectSubscriptions.Detach(previous);
                if (current is not null && AttachSite(site, argument, values, links) is { } attachment)
                {
                    linkAttachments[s] = attachment;
                    if (Volatile.Read(ref released) != 0 && Interlocked.Exchange(ref linkAttachments[s], null) is { } releasing)
                        observer.DirectSubscriptions.Detach(releasing);
                }
                moved = true;
            }
        }
        return moved;
    }

    private protected override void MarkLinksUnreached() =>
        Array.Fill(links, Unresolved);

    /// <summary>
    /// Settles every link the evaluation just made did not reach as the graph's node for its target would have, which evaluates whatever operands beside it do, putting back what a link is attached to where settling it faulted or its deferred group has not been reached
    /// </summary>
    private protected override void SettleUnreachedLinks(bool[] reached)
    {
        for (var i = 0; i < links.Length; ++i)
            if (ReferenceEquals(links[i], Unresolved))
            {
                ((Func<TArgument, object?[], bool[], object?[], object?[], object?>)evaluator.Settler)(argument, values, reached, links, held);
                for (var j = i; j < links.Length; ++j)
                    if (ReferenceEquals(links[j], Unresolved))
                        links[j] = Volatile.Read(ref attachedLinks[j]);
                return;
            }
    }

    private protected override void TearDown()
    {
        base.TearDown();
        for (var s = 0; s < linkAttachments.Length; ++s)
            if (Interlocked.Exchange(ref linkAttachments[s], null) is { } attachment)
                observer.DirectSubscriptions.Detach(attachment);
    }
}
