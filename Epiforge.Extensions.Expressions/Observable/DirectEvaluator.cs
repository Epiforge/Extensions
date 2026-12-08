namespace Epiforge.Extensions.Expressions.Observable;

class DirectEvaluator
{
    internal static readonly DirectEvaluator Ineligible = new();

    /// <summary>
    /// Yields where the links, the marks of the deferred groups reached and the resolved values begin in the state of an observation, which the held slots begin, so that the evaluation can be compiled against them before the resolved values have been counted
    /// </summary>
    internal static (int Link, int Reached, int Value) Offsets(int heldCount, int linkCount, int deferredGroupCount) =>
        (heldCount, heldCount + 2 * linkCount, heldCount + 2 * linkCount + deferredGroupCount);

    DirectEvaluator()
    {
        DeferredSites = [];
        DisposedHeldSlots = [];
        FixedSubexpressions = [];
        LambdaExpression = null!;
        LinkSites = [];
        ResultType = null!;
        Shared = [];
    }

    private protected DirectEvaluator(LambdaExpression lambdaExpression, Expression[] fixedSubexpressions, DirectSubscriptionSite[] sites, int deferredGroupCount, int linkCount, Func<Delegate>? settlerFactory, IReadOnlyList<(Expression Expression, bool Disposed)> held, int recapturedCount, SharedSubexpression[] shared, Type? sharedType)
    {
        DeferredGroupCount = deferredGroupCount;
        DefersShared = Array.Exists(shared, subexpressions => !subexpressions.Eager);
        LambdaExpression = lambdaExpression;
        FixedSubexpressions = fixedSubexpressions;
        HeldCount = held.Count + 2 * recapturedCount;
        IsShared = sharedType is not null;
        ResultType = sharedType ?? lambdaExpression.Body.Type;
        var disposedHeldSlots = new List<int>();
        for (var i = 0; i < held.Count; ++i)
            if (held[i].Disposed)
                disposedHeldSlots.Add(i);
        DisposedHeldSlots = [.. disposedHeldSlots];
        LinkCount = linkCount;
        var deferredSites = new List<int>();
        var linkSites = new List<int>();
        for (var i = 0; i < sites.Length; ++i)
            if (sites[i].Link >= 0)
                linkSites.Add(i);
            else if (sites[i].DeferredGroup != 0)
                deferredSites.Add(i);
        DeferredSites = [.. deferredSites];
        LinkSites = [.. linkSites];
        settler = settlerFactory;
        Shared = shared;
        Sites = sites;
        ValueCount = fixedSubexpressions.Length + 2 * shared.Length;
        (LinkOffset, ReachedOffset, ValueOffset) = Offsets(HeldCount, linkCount, deferredGroupCount);
        AttachedLinkOffset = LinkOffset + linkCount;
        LinkAttachmentOffset = ValueOffset + ValueCount;
        DeferredAttachmentOffset = LinkAttachmentOffset + LinkSites.Length;
        StateCount = DeferredAttachmentOffset + DeferredSites.Length;
    }

    /// <summary>
    /// What settles the links an evaluation did not reach, or until it is first needed what compiles it, so that a lambda none of whose evaluations leaves a link behind never compiles it
    /// </summary>
    object? settler;

    /// <summary>
    /// Where what each link is attached to begins in the state of an observation, one slot to a link
    /// </summary>
    internal readonly int AttachedLinkOffset;
    /// <summary>
    /// Where the attachments of the sites of deferred groups begin in the state of an observation, one slot to each of <see cref="DeferredSites"/>
    /// </summary>
    internal readonly int DeferredAttachmentOffset;
    internal readonly int DeferredGroupCount;
    /// <summary>
    /// The sites which attach when the deferred group they belong to is first reached and which follow no link
    /// </summary>
    internal readonly int[] DeferredSites;
    /// <summary>
    /// Whether a shared subexpression is reached only inside an operand whose evaluation is deferred, so that an observation takes it when an evaluation first reaches it
    /// </summary>
    internal readonly bool DefersShared;
    internal readonly int HeldCount;
    internal readonly int[] DisposedHeldSlots;
    /// <summary>
    /// Whether the lambda is a shared subexpression, whose one observation notifies every observation reading it rather than announcing to a consumer
    /// </summary>
    internal readonly bool IsShared;
    /// <summary>
    /// Where the attachments of the sites which follow a link begin in the state of an observation, one slot to each of <see cref="LinkSites"/>
    /// </summary>
    internal readonly int LinkAttachmentOffset;
    internal readonly int LinkCount;
    /// <summary>
    /// Where the links begin in the state of an observation, one slot to a link, each holding what the evaluation last reached through it
    /// </summary>
    internal readonly int LinkOffset;
    internal readonly int[] LinkSites;
    internal readonly Expression[] FixedSubexpressions;
    internal readonly LambdaExpression LambdaExpression;
    /// <summary>
    /// Where the marks of the deferred groups reached begin in the state of an observation, one slot to a group, each holding nothing until an evaluation reaches the group
    /// </summary>
    internal readonly int ReachedOffset;
    /// <summary>
    /// The type of what the lambda produces, which for a shared subexpression is the subexpression's own type rather than the object its value is carried as
    /// </summary>
    internal readonly Type ResultType;
    /// <summary>
    /// The subexpressions read through a shared observation, each taking two of an observation's values after those it resolves as it is built: what is shared and the subscription to it
    /// </summary>
    internal readonly SharedSubexpression[] Shared;
    internal readonly DirectSubscriptionSite[]? Sites;
    /// <summary>
    /// How many slots the state of an observation has: its held slots, its links and what each is attached to, the marks of its deferred groups, its resolved values and shared subexpressions, and the attachments of the sites which follow a link or belong to a deferred group
    /// </summary>
    internal readonly int StateCount;
    internal readonly int ValueCount;
    /// <summary>
    /// Where the values an observation resolves as it is built begin in its state, those of its shared subexpressions following
    /// </summary>
    internal readonly int ValueOffset;

    /// <summary>
    /// Makes the state of an observation, of which every held slot and every slot of a shared subexpression is unresolved and every other is empty
    /// </summary>
    internal object?[] CreateState()
    {
        if (StateCount == 0)
            return [];
        var state = new object?[StateCount];
        for (var i = 0; i < HeldCount; ++i)
            state[i] = DirectObservableExpression.Unresolved;
        for (int i = ValueOffset + FixedSubexpressions.Length, ii = ValueOffset + ValueCount; i < ii; ++i)
            state[i] = DirectObservableExpression.Unresolved;
        return state;
    }

    /// <summary>
    /// Gets what settles the links an evaluation did not reach, compiling it the first time it is needed
    /// </summary>
    internal Delegate Settler
    {
        get
        {
            var current = Volatile.Read(ref settler);
            if (current is Func<Delegate> factory)
            {
                var compiled = factory();
                var exchanged = Interlocked.CompareExchange(ref settler, compiled, current);
                current = ReferenceEquals(exchanged, current) ? compiled : exchanged;
            }
            return (Delegate)current!;
        }
    }
}

/// <summary>
/// What every observation of one lambda shares, with the evaluation held at its own type so that an observation invokes it without holding it
/// </summary>
sealed class DirectEvaluator<TArgument, TResult> :
    DirectEvaluator
{
    internal DirectEvaluator(LambdaExpression lambdaExpression, Func<TArgument, object?[], TResult> evaluate, Expression[] fixedSubexpressions, DirectSubscriptionSite[] sites, int deferredGroupCount, int linkCount, Func<Delegate>? settlerFactory, IReadOnlyList<(Expression Expression, bool Disposed)> held, int recapturedCount, SharedSubexpression[] shared, Type? sharedType) :
        base(lambdaExpression, fixedSubexpressions, sites, deferredGroupCount, linkCount, settlerFactory, held, recapturedCount, shared, sharedType) =>
        Evaluate = evaluate;

    internal readonly Func<TArgument, object?[], TResult> Evaluate;

    /// <summary>
    /// What decides whether a result differs from the one before it where the consumer of the observations decides that by a comparer of its own, which only a copy made for that consumer has; the evaluator a lambda is compiled to has none, and its observations compare results by default equality
    /// </summary>
    internal IEqualityComparer<TResult>? ResultComparer;

    /// <summary>
    /// Makes a copy of the evaluator whose observations decide by a comparer whether a result differs from the one before it
    /// </summary>
    internal DirectEvaluator<TArgument, TResult> ComparingBy(IEqualityComparer<TResult> resultComparer)
    {
        var comparing = (DirectEvaluator<TArgument, TResult>)MemberwiseClone();
        comparing.ResultComparer = resultComparer;
        return comparing;
    }
}
