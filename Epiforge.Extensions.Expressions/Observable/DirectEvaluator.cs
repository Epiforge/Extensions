namespace Epiforge.Extensions.Expressions.Observable;

class DirectEvaluator
{
    internal static readonly DirectEvaluator Ineligible = new();

    /// <summary>
    /// What an evaluation writes in the mark of an arm of a branch once the branch has decided which arm to take, which entering the arm overwrites, so that an arm whose mark holds this once the evaluation has returned or thrown was decided against
    /// </summary>
    internal static readonly object ArmDecided = new();

    /// <summary>
    /// What an evaluation writes in the mark of an arm of a branch as it enters the arm
    /// </summary>
    internal static readonly object ArmEntered = new();

    /// <summary>
    /// Where the state of an observation of a lambda which holds what it makes keeps the record those held slots are read from: the observation's own state, for a single observation, or a unit's record, for an element listener, which sets it before each evaluation
    /// </summary>
    internal const int RecordSlot = 0;

    /// <summary>
    /// Yields how many slots a record of what a lambda holds takes, the slot <see cref="RecordSlot"/> names first and then the held slots, or none where the lambda holds nothing
    /// </summary>
    internal static int RecordLength(int heldCount) =>
        heldCount == 0 ? 0 : heldCount + 1;

    /// <summary>
    /// Yields where the links, the marks of the deferred groups reached, the marks of the arms of branches and the resolved values begin in the state of an observation, which the record's run begins, so that the evaluation can be compiled against them before the resolved values have been counted
    /// </summary>
    internal static (int Link, int Reached, int Arm, int Value) Offsets(int heldCount, int linkCount, int deferredGroupCount, int armCount) =>
        (RecordLength(heldCount), RecordLength(heldCount) + 2 * linkCount, RecordLength(heldCount) + 2 * linkCount + deferredGroupCount, RecordLength(heldCount) + 2 * linkCount + deferredGroupCount + armCount);

    DirectEvaluator()
    {
        DeferredSites = [];
        DisposedHeldSlots = [];
        RemakeSlots = [];
        WaitingSlot = -1;
        FixedSubexpressions = [];
        LambdaExpression = null!;
        LinkSites = [];
        LinkSitesLeft = [];
        PartReleases = [];
        PinReleases = [];
        Releases = [];
        ResultType = null!;
        Shared = [];
    }

    private protected DirectEvaluator(LambdaExpression lambdaExpression, Expression[] fixedSubexpressions, DirectSubscriptionSite[] sites, int deferredGroupCount, int linkCount, Func<DirectSettler>? settlerFactory, IReadOnlyList<(Expression Expression, bool Disposed)> held, int recapturedCount, int unitPinCount, bool recordCanDrift, SharedSubexpression[] shared, Type? sharedType, int armCount, (int Slot, int Span, int[][] Paths)[] releases, (int Pin, int[][] Paths)[] pinReleases, (int Part, int[][] Paths)[] partReleases, int[] remakeSlots)
    {
        ArmCount = armCount;
        PartReleases = partReleases;
        PinReleases = pinReleases;
        DeferredGroupCount = deferredGroupCount;
        DefersShared = Array.Exists(shared, subexpressions => !subexpressions.Eager);
        LambdaExpression = lambdaExpression;
        FixedSubexpressions = fixedSubexpressions;
        HeldCount = held.Count + 2 * recapturedCount;
        RecordCount = HeldCount + unitPinCount + (remakeSlots.Length == 0 ? 0 : 1);
        RemakeSlots = remakeSlots;
        WaitingSlot = remakeSlots.Length == 0 ? -1 : RecordCount;
        RecordCanDrift = recordCanDrift;
        IsShared = sharedType is not null;
        ResultType = sharedType ?? lambdaExpression.Body.Type;
        var disposedHeldSlots = new List<int>();
        for (var i = 0; i < held.Count; ++i)
            if (held[i].Disposed)
                disposedHeldSlots.Add(i + 1);
        DisposedHeldSlots = [.. disposedHeldSlots];
        constructedSlots = [.. Enumerable.Range(0, held.Count).Where(i => !held[i].Disposed && held[i].Expression is NewExpression or MemberInitExpression).Select(static i => i + 1)];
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
        LinkSitesLeft = [.. Enumerable.Range(0, LinkSites.Length).Where(s => IsLeftBehind(sites, sites[LinkSites[s]]))];
        Releases = releases;
        settler = settlerFactory;
        Shared = shared;
        Sites = sites;
        ValueCount = fixedSubexpressions.Length + 2 * shared.Length;
        (LinkOffset, ReachedOffset, ArmOffset, ValueOffset) = Offsets(RecordCount, linkCount, deferredGroupCount, armCount);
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
    /// How many arms of branches the evaluation marks, each with a slot of the state from <see cref="ArmOffset"/>, which none is where the lambda holds nothing
    /// </summary>
    internal readonly int ArmCount;

    /// <summary>
    /// Where the marks of the arms of branches begin in the state of an observation
    /// </summary>
    internal readonly int ArmOffset;

    /// <summary>
    /// The slots of the record a unit lets go of once its evaluation decided against every branch they lie in: where each begins, how many slots it takes and, for each place the lambda reads it, the arms of branches that place lies in, from the outermost; a slot read in some place outside every branch is not here, since it is never let go of so
    /// </summary>
    internal readonly (int Slot, int Span, int[][] Paths)[] Releases;

    /// <summary>
    /// The shared subexpressions an element listener's unit lets go of once its evaluation decided against every branch they are read in, each by its index in <see cref="Shared"/>, with, for each place the lambda reads it, the arms of branches that place lies in; one read in some place outside every branch is not among them
    /// </summary>
    internal readonly (int Part, int[][] Paths)[] PartReleases;

    /// <summary>
    /// The lambda's own values nothing announces which an element listener's unit lets go of once its evaluation decided against every branch they are read in, each by its index in <see cref="FixedSubexpressions"/>, with, for each place the lambda reads it, the arms of branches that place lies in; one read in some place outside every branch is not among them
    /// </summary>
    internal readonly (int Pin, int[][] Paths)[] PinReleases;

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
    /// <summary>
    /// How many slots the record of one unit has after <see cref="RecordSlot"/>: the held slots, then the values nothing announces which the lambda reads through its parameter, each pinned for the unit when an evaluation of the unit first reaches it
    /// </summary>
    internal readonly int RecordCount;

    /// <summary>
    /// The held slots of the record whose values are made again when the contents of something they were made from announce a change, each standing for the bit <see cref="DirectRemake.BitOf"/> gives its place
    /// </summary>
    internal readonly int[] RemakeSlots;

    /// <summary>
    /// The slot of the record keeping the values held slots made again replaced or found equal until they are disposed of, the last of the record, or -1 where no slot is made again
    /// </summary>
    internal readonly int WaitingSlot;

    /// <summary>
    /// Whether the record of a unit holds something which a second occurrence of the unit's element, read afresh, could find otherwise without any announcement: a value read once and kept which is not a field set only as its object was constructed
    /// </summary>
    internal readonly bool RecordCanDrift;

    /// <summary>
    /// The slots of the record which hold reads of members whose changes are ignored, which a unit of an element listener reads again at each evaluation and so keeps nothing in between them, and which a single observation keeps
    /// </summary>
    /// <remarks>
    /// A slot holding an object the lambda constructed, which is left to the consumer to dispose of, holds no read of a member, and so is kept
    /// </remarks>
    internal int[] IgnoredSlots
    {
        get;
        init => field = Array.FindAll(value, slot => Array.IndexOf(constructedSlots, slot) < 0);
    } = [];

    /// <summary>
    /// Whether a record keeps a field which can be assigned, read through something which can change, which an observation of its own a unit came to have would read again
    /// </summary>
    internal bool KeepsFieldsOfItsTargets { get; init; }
    /// <summary>
    /// The held slots holding objects the lambda constructs which are left to the consumer to dispose of
    /// </summary>
    readonly int[] constructedSlots = [];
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
    /// <summary>
    /// Those of <see cref="LinkSites"/>, by their places in it, whose links read through something a site outside their own operand is attached to, so that what they follow can be replaced by a change which is heeded though the operand is not entered
    /// </summary>
    internal readonly int[] LinkSitesLeft;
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
    /// The instances the constants of its evaluation hold, which that takes
    /// </summary>
    internal object[] Constants { get; init; } = [];

    /// <summary>
    /// The shape its evaluation was compiled as, which lives for as long as an evaluator of it does; <c>null</c> where its evaluation was not made to be shared
    /// </summary>
    internal LambdaShape? Shape { get; init; }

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
        if (RecordCount != 0)
        {
            state[RecordSlot] = state;
            for (var i = 1; i <= RecordCount; ++i)
                state[i] = DirectObservableExpression.Unresolved;
        }
        for (int i = ValueOffset + FixedSubexpressions.Length, ii = ValueOffset + ValueCount; i < ii; ++i)
            state[i] = DirectObservableExpression.Unresolved;
        return state;
    }

    /// <summary>
    /// Makes a record of what a lambda holds for one unit of an element listener, every held slot unresolved
    /// </summary>
    internal object?[] CreateRecord()
    {
        var record = new object?[RecordLength(RecordCount)];
        for (var i = 1; i < record.Length; ++i)
            record[i] = DirectObservableExpression.Unresolved;
        return record;
    }

    /// <summary>
    /// Determines whether what the link of a site reads through is announced to a site outside the operand the site lies in, which stands for the ones within it naming the same event of the same source, or cannot be told from the link, as where it reads a let's variable
    /// </summary>
    static bool IsLeftBehind(DirectSubscriptionSite[] sites, DirectSubscriptionSite following)
    {
        if (following.DeferredGroup == 0)
            return false;
        for (var i = 0; i < sites.Length; ++i)
            if (sites[i].DeferredGroup != following.DeferredGroup && new ReadsThrough(sites[i]).IsIn(following.Source!))
                return true;
        return false;
    }

    /// <summary>
    /// Finds whether an expression reads from the source of a site what the site is told of
    /// </summary>
    sealed class ReadsThrough(DirectSubscriptionSite site) :
        ExpressionVisitor
    {
        bool found;

        internal bool IsIn(Expression expression)
        {
            Visit(expression);
            return found;
        }

        bool IsSource(Expression? expression) =>
            ExpressionEqualityComparer.Default.Equals(expression, site.Source);

        public override Expression? Visit(Expression? node)
        {
            if (found || node is null)
                return node;
            if (IsSource(node) || node is ParameterExpression variable && InvocationReducer.IsLetVariable(variable))
            {
                found = true;
                return node;
            }
            return base.Visit(node);
        }

        protected override Expression VisitMember(MemberExpression node)
        {
            if (!IsSource(node.Expression))
                return base.VisitMember(node);
            found = node.Member.Name == site.PropertyName;
            return node;
        }
    }

    /// <summary>
    /// Gets what settles the links an evaluation did not reach, compiling it the first time it is needed
    /// </summary>
    internal DirectSettler Settler
    {
        get
        {
            var current = Volatile.Read(ref settler);
            if (current is Func<DirectSettler> factory)
            {
                var compiled = factory();
                var exchanged = Interlocked.CompareExchange(ref settler, compiled, current);
                current = ReferenceEquals(exchanged, current) ? compiled : exchanged;
            }
            return (DirectSettler)current!;
        }
    }
}

/// <summary>
/// What every observation of one lambda shares, with the evaluation held at its own type so that an observation invokes it without holding it
/// </summary>
sealed class DirectEvaluator<TArgument, TResult> :
    DirectEvaluator
{
    internal DirectEvaluator(LambdaExpression lambdaExpression, Func<TArgument, object?[], object[], TResult> evaluate, Expression[] fixedSubexpressions, DirectSubscriptionSite[] sites, int deferredGroupCount, int linkCount, Func<DirectSettler>? settlerFactory, IReadOnlyList<(Expression Expression, bool Disposed)> held, int recapturedCount, int unitPinCount, bool recordCanDrift, SharedSubexpression[] shared, Type? sharedType, int armCount, (int Slot, int Span, int[][] Paths)[] releases, (int Pin, int[][] Paths)[] pinReleases, (int Part, int[][] Paths)[] partReleases, int[] remakeSlots) :
        base(lambdaExpression, fixedSubexpressions, sites, deferredGroupCount, linkCount, settlerFactory, held, recapturedCount, unitPinCount, recordCanDrift, shared, sharedType, armCount, releases, pinReleases, partReleases, remakeSlots) =>
        Evaluate = evaluate;

    internal readonly Func<TArgument, object?[], object[], TResult> Evaluate;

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
