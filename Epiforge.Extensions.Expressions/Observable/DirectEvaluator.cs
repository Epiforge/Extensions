namespace Epiforge.Extensions.Expressions.Observable;

sealed class DirectEvaluator
{
    internal static readonly DirectEvaluator Ineligible = new();

    DirectEvaluator()
    {
        DisposedHeldSlots = [];
        Evaluate = null!;
        FixedSubexpressions = [];
        LambdaExpression = null!;
        LinkSites = [];
        ResultType = null!;
        Shared = [];
    }

    internal DirectEvaluator(LambdaExpression lambdaExpression, Delegate evaluate, Expression[] fixedSubexpressions, DirectSubscriptionSite[] sites, int deferredGroupCount, int linkCount, Func<Delegate>? settlerFactory, IReadOnlyList<(Expression Expression, bool Disposed)> held, int recapturedCount, SharedSubexpression[] shared, Type? sharedType)
    {
        DeferredGroupCount = deferredGroupCount;
        DefersShared = Array.Exists(shared, subexpressions => !subexpressions.Eager);
        Evaluate = evaluate;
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
        var linkSites = new List<int>();
        for (var i = 0; i < sites.Length; ++i)
            if (sites[i].Link >= 0)
                linkSites.Add(i);
        LinkSites = [.. linkSites];
        settler = settlerFactory;
        Shared = shared;
        Sites = sites;
        ValueCount = fixedSubexpressions.Length + 2 * shared.Length;
    }

    /// <summary>
    /// What settles the links an evaluation did not reach, or until it is first needed what compiles it, so that a lambda none of whose evaluations leaves a link behind never compiles it
    /// </summary>
    object? settler;

    internal readonly int DeferredGroupCount;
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
    internal readonly int LinkCount;
    internal readonly int[] LinkSites;
    internal readonly Delegate Evaluate;
    internal readonly Expression[] FixedSubexpressions;
    internal readonly LambdaExpression LambdaExpression;
    /// <summary>
    /// The type of what the lambda produces, which for a shared subexpression is the subexpression's own type rather than the object its value is carried as
    /// </summary>
    internal readonly Type ResultType;
    /// <summary>
    /// The subexpressions read through a shared observation, each taking two of an observation's values after those it resolves as it is built: what is shared and the subscription to it
    /// </summary>
    internal readonly SharedSubexpression[] Shared;
    internal readonly DirectSubscriptionSite[]? Sites;
    internal readonly int ValueCount;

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
