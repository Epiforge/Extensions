namespace Epiforge.Extensions.Expressions.Observable;

/// <summary>
/// Observes lambdas by subscribing directly to their change sources, for an expression observer's single observations and for the queries of every collection observer using it: compiles each lambda once, sharing across its observations the subexpressions which read none of its parameters, builds its observations, and holds the registrations with change sources those observations make and the listeners of the queries observing their elements themselves, so that what one of them compiled or registered serves the others and a change one of them hears past what a handler throws reaches the rest
/// </summary>
sealed class DirectEngine
{
    /// <summary>
    /// Instantiates the engine of this library's own expression observer, which reads its policy from that observer and builds observations that observer owns
    /// </summary>
    internal DirectEngine(ExpressionObserver observer)
    {
        this.observer = observer;
        Values = new(observer);
        IsThreadSafe = observer.IsThreadSafe;
        keptShapes = new(observer.CompiledLambdasKept);
        DirectSubscriptions = new(IsThreadSafe);
        SourceNotifications = new(IsThreadSafe);
        ObservesElementsDirectly = observer.ObservesElementsDirectly;
        optimizer = observer.Optimizer;
        TraceLogger = observer.Logger.Guarded();
        UseObservationAcceleration = observer.UseObservationAcceleration;
    }

    /// <summary>
    /// Instantiates an engine for a collection observer given an expression observer of another kind, which writes traces through that observer's logger but neither observes lambdas directly nor has queries observe their elements themselves, having no observer of this library to own what it would build, so that the queries build an observation of each element through the observer they were given
    /// </summary>
    internal DirectEngine(IExpressionObserver policy)
    {
        Values = new(null);
        keptShapes = new(0);
        DirectSubscriptions = new(policy.IsThreadSafe);
        SourceNotifications = new(policy.IsThreadSafe);
        TraceLogger = policy.Logger.Guarded();
    }

    readonly ConditionalWeakTable<LambdaExpression, DirectEvaluator> compiledLambdas = [];
    readonly ConditionalWeakTable<LambdaExpression, DirectEvaluator> compiledOptimizedLambdas = [];
    ConcurrentDictionary<Expression, Delegate>? compiledTransforms;
    DirectSubscriptionAnalyzer? directSubscriptionAnalyzer;
    readonly LambdaShape.Cache evaluationShapes = new();
    readonly LambdaShape.Kept keptShapes;
    ConcurrentDictionary<Expression, LambdaExpression>? stableKeySelectors;

    internal readonly DirectSubscriptionRegistry DirectSubscriptions;
    /// <summary>
    /// The listeners of the queries using this engine which observe their elements themselves and have listened to one, each held weakly so that a query let go of without being disposed is not kept alive by its engine
    /// </summary>
    /// <summary>
    /// The expression observer which owns the observations this engine builds, which is none for an engine reading the policy of an expression observer of another kind, since such an engine builds none
    /// </summary>
    readonly ExpressionObserver? observer;

    /// <summary>
    /// Disposes of the values what this engine built made, by the options of the expression observer which owns what it builds, once nothing using this engine can hold them
    /// </summary>
    internal readonly MadeValues Values;
    /// <summary>
    /// The expression observer's optimizer, memoized as that observer holds it, so that a lambda compiled here is the expression that observer's graph would observe
    /// </summary>
    readonly Func<Expression, Expression>? optimizer;
    internal readonly SourceNotificationRegistry SourceNotifications;

    /// <summary>
    /// Gets whether the observations built here are shared between threads, as the expression observer says
    /// </summary>
    internal bool IsThreadSafe { get; }

    /// <summary>
    /// Gets whether the queries using this engine observe their elements themselves where they can, as the expression observer's <see cref="IExpressionObserver.ObservesElementsDirectly"/> says where it is this library's own, and otherwise not
    /// </summary>
    internal bool ObservesElementsDirectly { get; }

    /// <summary>
    /// Gets the logger traces are written through, which is the expression observer's logger made unable to throw, so that whether a trace could be written never changes what an observation evaluates to
    /// </summary>
    internal ILogger? TraceLogger { get; }

    /// <summary>
    /// Gets whether lambdas are observed by subscribing directly to their change sources where they can be, as the expression observer's <see cref="IExpressionObserver.UseObservationAcceleration"/> says where it is this library's own, and otherwise not
    /// </summary>
    internal bool UseObservationAcceleration { get; }

    /// <summary>
    /// Yields a lambda a query is to observe for its elements, throwing <see cref="NotSupportedException"/>, or whatever else building an observation of it throws, where this library's expression observer refuses a part of it, so that the query refuses the lambda as it is built rather than for each element, as a single observation refuses it; an engine reading the policy of an expression observer of another kind refuses nothing, as what that observer refuses is its own to say
    /// </summary>
    internal TLambda Observable<TLambda>(TLambda lambdaExpression)
        where TLambda : LambdaExpression
    {
        if (observer is not null)
            ExpressionObserver.ThrowIfUnobservable(lambdaExpression);
        return lambdaExpression;
    }

    /// <summary>
    /// Yields one of the engine's caches of lambdas by structure, made the first time it is used; such a cache is the engine's, and never the process's, since what it keeps holds whatever the consumer's lambdas do, which is to be let go of as the observer is
    /// </summary>
    static ConcurrentDictionary<Expression, TValue> Cache<TValue>(ref ConcurrentDictionary<Expression, TValue>? cache) =>
        Volatile.Read(ref cache) ?? Interlocked.CompareExchange(ref cache, new(ExpressionEqualityComparer.Default), null) ?? cache;

    /// <summary>
    /// Yields the delegate compiled of a transform, one for every transform equal in structure where every constant it holds compares by value
    /// </summary>
    internal Func<TResult, TTransform> CompiledTransform<TResult, TTransform>(Expression<Func<TResult, TTransform>> transform, Func<Expression<Func<TResult, TTransform>>, Func<TResult, TTransform>> compile) =>
        ExpressionKeyStability.IsStable(transform) ? (Func<TResult, TTransform>)Cache(ref compiledTransforms).GetOrAdd(transform, static (each, compile) => compile((Expression<Func<TResult, TTransform>>)each), compile) : compile(transform);

    /// <summary>
    /// Yields one instance for every key selector equal in structure where every constant it holds compares by value, so that a caller writing a selector which captures nothing where it is used still shares one compilation, since the observer's caches of optimized and compiled lambdas match by reference; a selector holding a closure is used as it is and never retained
    /// </summary>
    internal Expression<Func<TElement, IComparable>> SharedKeySelector<TElement>(Expression<Func<TElement, IComparable>> keySelector) =>
        ExpressionKeyStability.IsStable(keySelector) ? (Expression<Func<TElement, IComparable>>)Cache(ref stableKeySelectors).GetOrAdd(keySelector, keySelector) : keySelector;

    /// <summary>
    /// Compiles a lambda for direct subscription, from the expression the optimizer produces where one is configured and the caller has not asked for it to be left alone, so that both mechanisms observe the same expression; the two forms are cached apart because one lambda can be observed either way
    /// </summary>
    /// <remarks>
    /// An expression which is not eligible is reported to the logger here rather than where it is observed, because this is where the analysis happens and every later observation of the same lambda is a cache hit; a query which observes one predicate for each of a thousand elements therefore reports once. A caller which rebuilds its expression tree for every observation is told every time, which is the honest answer, since it is also paying for an analysis and a compilation every time
    /// </remarks>
    internal DirectEvaluator CompiledLambda<TArgument, TResult>(Expression<Func<TArgument, TResult>> lambdaExpression, bool optimize)
    {
        var optimizing = optimize && optimizer is not null;
        var compiled = optimizing ? compiledOptimizedLambdas : compiledLambdas;
        if (compiled.TryGetValue(lambdaExpression, out var evaluator))
            return evaluator;
        var observed = InvocationReducer.Reduce(optimizing ? (LambdaExpression)optimizer!(lambdaExpression) : lambdaExpression);
        evaluator = Compile<TArgument, TResult>(lambdaExpression, observed, null);
        compiled.AddOrUpdate(lambdaExpression, evaluator);
        return evaluator;
    }

    /// <summary>
    /// Compiles an expression the optimizer and the invocation reducer have finished with, sharing each of its subexpressions which reads none of its parameters and can change, unless it is itself what is shared, which is what being given the shared subexpressions it is says
    /// </summary>
    DirectEvaluator Compile<TArgument, TResult>(LambdaExpression lambdaExpression, LambdaExpression observed, SharedSubexpression? sharing)
    {
        var analyzer = directSubscriptionAnalyzer ??= new DirectSubscriptionAnalyzer(observer!);
        var plan = analyzer.PlanWithinWalk(observed.Body);
        if (!plan.IsEligible)
        {
            TraceLogger?.LogDebug(EventIds.Epiforge_Extensions_Expressions_ExpressionNotEligibleForDirectSubscription, "{Expression} is not eligible to be observed by subscribing directly to its change sources and will be observed by a graph of observable expressions instead; {IneligibleExpression} is {Ineligibility}", observed, plan.Analysis.IneligibleExpression, plan.Analysis.Ineligibility);
            return DirectEvaluator.Ineligible;
        }
        var observedBody = observed.Body;
        var parameter = observed.Parameters[0];
        SharedSubexpression[] shared = [];
        if (sharing is null && SharedSubexpression.Find(analyzer, observed) is { } found)
        {
            if (analyzer.PlanWithinWalk(found.Body) is { IsEligible: true } sharingPlan && CompileShared(SharedSubexpression.Group(this, found.Components, sharingPlan.Shared)) is { } compiledShared)
            {
                observedBody = found.Body;
                plan = sharingPlan;
                shared = compiledShared;
                TraceLogger?.LogDebug(EventIds.Epiforge_Extensions_Expressions_SubexpressionsShared, "{Expression} shares {Subexpressions}, which read none of its parameters, across its observations", observed, Subexpressions(found.Components));
            }
            else
                TraceLogger?.LogDebug(EventIds.Epiforge_Extensions_Expressions_SubexpressionsNotShared, "{Expression} does not share {Subexpressions}, which read none of its parameters, and each of its observations will evaluate them itself, because with them shared it could not be observed directly", observed, Subexpressions(found.Components));
        }
        var state = Expression.Parameter(typeof(object[]), "state");
        var unitPins = FixedSubexpressionRewriter.UnitPinsOf(observedBody, parameter);
        var remakeSlots = RemakeSlotsOf(plan);
        var recordCount = plan.Held.Count + 2 * plan.Recaptured.Count + unitPins.Count + (remakeSlots.Length == 0 ? 0 : 1);
        var armCount = sharing is not null || recordCount == 0 && !FixedSubexpressionRewriter.ReadsFixedOrShared(observedBody) ? 0 : FixedSubexpressionRewriter.ArmsIn(observedBody);
        var (linkOffset, reachedOffset, armOffset, valueOffset) = DirectEvaluator.Offsets(recordCount, plan.Links.Count, plan.DeferredGroups.Count, armCount);
        var rewriter = new FixedSubexpressionRewriter(state, linkOffset, reachedOffset, valueOffset, plan.DeferredGroups, plan.Links, plan.Held, plan.Recaptured, unitPins, shared, armOffset, armCount, remakeSlots, remakeSlots.Length == 0 ? -1 : recordCount);
        var (body, releases, pinReleases, partReleases) = rewriter.PlaceArmMarks(rewriter.Visit(observedBody)!);
        if (sharing is not null)
            body = sharing.Collect(body);
        var fixedSubexpressions = rewriter.FixedSubexpressions;
        var subscriptions = plan.Subscriptions;
        var sites = new DirectSubscriptionSite[subscriptions.Count];
        for (var i = 0; i < sites.Length; ++i)
            sites[i] = Site(subscriptions[i], observedBody, parameter, fixedSubexpressions, valueOffset, plan.Links, rewriter.OwnEqualReads);
        if (remakeSlots.Length != 0)
            for (var i = 0; i < sites.Length; ++i)
                if (sites[i].IsOfContents && sites[i].Link < 0 && sites[i].Source is { } source && RemakeBitsOf(plan.Held, remakeSlots, source) is var bits && bits != 0)
                    sites[i] = sites[i] with { RemakeBits = bits };
        Func<DirectSettler>? settlerFactory = null;
        if (plan.Links.Count > 0)
        {
            var linkGroups = new int[plan.Links.Count];
            Array.Fill(linkGroups, -1);
            for (var i = 0; i < sites.Length; ++i)
                if (sites[i].Link is var link && link >= 0 && linkGroups[link] < 0)
                    linkGroups[link] = sites[i].DeferredGroup;
            var settling = rewriter.Settling(observedBody, linkGroups);
            settlerFactory = () =>
            {
                var (settle, settledConstants, settledShape) = CompileEvaluation<TArgument, object?>(settling(), parameter, state);
                return new DirectSettler<TArgument>(settle, settledConstants, settledShape);
            };
        }
        var ownValueCount = fixedSubexpressions.Count;
        for (var i = 0; i < shared.Length; ++i)
        {
            shared[i].ValueOffset = valueOffset + fixedSubexpressions.Count;
            fixedSubexpressions.AddRange(shared[i].Evaluator.FixedSubexpressions);
        }
        if (shared.Length > 0)
            LinkEqualReads(fixedSubexpressions, ownValueCount, shared, valueOffset, rewriter.OwnEqualReads);
        for (var i = 0; i < shared.Length; ++i)
            shared[i].Slot = valueOffset + fixedSubexpressions.Count + 2 * i;
        var (evaluate, constants, shape) = CompileEvaluation<TArgument, TResult>(body, parameter, state);
        var compiled = new DirectEvaluator<TArgument, TResult>(lambdaExpression, evaluate, [.. fixedSubexpressions], sites, plan.DeferredGroups.Count, plan.Links.Count, settlerFactory, plan.Held, plan.Recaptured.Count, unitPins.Count, !AreSettled(unitPins), shared, sharing?.ResultType, armCount, releases, pinReleases, partReleases, remakeSlots) { Constants = constants, Shape = shape, IgnoredSlots = IgnoredSlotsOf(plan), KeepsFieldsOfItsTargets = !AreSettled([.. plan.Recaptured.Where(read => read.Member is FieldInfo)]) };
        return compiled;
    }

    /// <summary>
    /// Finds the held slots of a record whose values the lambda makes from something whose contents the observation is attached to, which a change of those contents makes again
    /// </summary>
    static int[] RemakeSlotsOf(DirectSubscriptionPlan plan)
    {
        List<int>? slots = null;
        var held = plan.Held;
        var subscriptions = plan.Subscriptions;
        for (var i = 0; i < held.Count; ++i)
        {
            if (!held[i].Disposed)
                continue;
            for (var j = 0; j < subscriptions.Count; ++j)
                if (subscriptions[j].Kind is DirectSubscriptionKind.CollectionChanged or DirectSubscriptionKind.DictionaryChanged or DirectSubscriptionKind.DictionaryOrCollectionChanged && subscriptions[j].Source is { } source && Reads(held[i].Expression, source))
                {
                    (slots ??= []).Add(i + 1);
                    break;
                }
        }
        return slots is null ? [] : [.. slots];
    }

    /// <summary>
    /// Yields the bits of the held slots made again which a change of the contents of the specified expression's value makes again
    /// </summary>
    static long RemakeBitsOf(IReadOnlyList<(Expression Expression, bool Disposed)> held, int[] remakeSlots, Expression source)
    {
        var bits = 0L;
        for (var i = 0; i < remakeSlots.Length; ++i)
            if (Reads(held[remakeSlots[i] - 1].Expression, source))
                bits |= DirectRemake.BitOf(i);
        return bits;
    }

    /// <summary>
    /// Determines whether an expression contains one equal to the specified expression
    /// </summary>
    static bool Reads(Expression expression, Expression sought)
    {
        var finder = new ReadFinder(sought);
        finder.Visit(expression);
        return finder.Found;
    }

    sealed class ReadFinder(Expression sought) :
        StackGuardedExpressionVisitor
    {
        internal bool Found;

        [return: NotNullIfNotNull(nameof(node))]
        public override Expression? Visit(Expression? node)
        {
            if (Found || node is null)
                return node;
            if (ExpressionEqualityComparer.Default.Equals(node, sought))
            {
                Found = true;
                return node;
            }
            return base.Visit(node);
        }
    }

    /// <summary>
    /// Gives each read nothing announces, the lambda's own and each its shared subexpressions pin, the slots of the reads equal to it, so that whichever of them an evaluation reaches first pins the value for every other
    /// </summary>
    static void LinkEqualReads(List<Expression> reads, int ownValueCount, SharedSubexpression[] shared, int valueOffset, SharedSubexpression.OwnEqualReads ownEqualReads)
    {
        int[]? EqualTo(int index)
        {
            List<int>? equal = null;
            for (int i = 0, ii = reads.Count; i < ii; ++i)
                if (i != index && ExpressionEqualityComparer.Default.Equals(reads[i], reads[index]))
                    (equal ??= []).Add(valueOffset + i);
            return equal?.ToArray();
        }
        var own = new int[]?[ownValueCount];
        for (var i = 0; i < own.Length; ++i)
            own[i] = EqualTo(i);
        ownEqualReads.Slots = own;
        for (var i = 0; i < shared.Length; ++i)
        {
            var first = shared[i].ValueOffset - valueOffset;
            var inputs = new int[]?[shared[i].Evaluator.FixedSubexpressions.Length];
            for (var j = 0; j < inputs.Length; ++j)
                inputs[j] = EqualTo(first + j);
            shared[i].EqualReads = inputs;
        }
    }

    /// <summary>
    /// Determines whether every value read once and kept which the reads specified are is settled, as <see cref="IsSettled"/> has it
    /// </summary>
    static bool AreSettled(IReadOnlyList<MemberExpression> reads)
    {
        for (int i = 0, ii = reads.Count; i < ii; ++i)
            if (!IsSettled(reads[i]))
                return false;
        return true;
    }

    /// <summary>
    /// Determines whether a value read once and kept is a field set only as its object was constructed, each field it is read through being one too, so that reading it again through the same object yields it again
    /// </summary>
    internal static bool IsSettled(MemberExpression memberExpression) =>
        memberExpression.Member is FieldInfo { IsInitOnly: true } && (memberExpression.Expression is not MemberExpression { Member: FieldInfo } through || IsSettled(through));

    /// <summary>
    /// Yields the slots of a record which hold reads of members whose changes are ignored, the held reads first and then the two of each read through something which can change
    /// </summary>
    static int[] IgnoredSlotsOf(DirectSubscriptionPlan plan)
    {
        var slots = new List<int>();
        for (int i = 0, ii = plan.Held.Count; i < ii; ++i)
            if (!plan.Held[i].Disposed)
                slots.Add(i + 1);
        for (int i = 0, ii = plan.Recaptured.Count; i < ii; ++i)
            if (plan.Recaptured[i].Member is PropertyInfo)
                slots.AddRange([plan.Held.Count + 2 * i + 1, plan.Held.Count + 2 * i + 2]);
        return [.. slots];
    }

    static string Subexpressions(SharedSubexpression.Component[] components) =>
        string.Join(", ", components.Select(static component => TraceLogging.Described(component.Expression)));

    /// <summary>
    /// Compiles each shared observation as a lambda of a parameter it never reads, its value carried as an object so that one instantiation serves every type a subexpression can have, while what it is compared and defaulted by is its own type, yielding nothing where one of them cannot be observed directly
    /// </summary>
    SharedSubexpression[]? CompileShared(SharedSubexpression[] shared)
    {
        for (var i = 0; i < shared.Length; ++i)
        {
            if (shared[i].Body.Type.IsValueType)
            {
                if (CompileTypedShared(shared[i]) is not { Sites: not null } typedEvaluator)
                    return null;
                shared[i].Evaluator = typedEvaluator;
                continue;
            }
            var lambdaExpression = Expression.Lambda<Func<object?, object?>>(shared[i].Body, Expression.Parameter(typeof(object), "unread"));
            if (Compile<object?, object?>(lambdaExpression, lambdaExpression, shared[i]) is not { Sites: not null } evaluator)
                return null;
            shared[i].Evaluator = evaluator;
        }
        return shared;
    }

    /// <summary>
    /// Compiles the evaluation of a direct observation into a delegate which takes the observation's state as its second parameter and the instances its constants held as its third: where the runtime can generate code, by compiling it once for all alike; otherwise into closures, or, for what closures do not cover, into an interpreted delegate, two parameters being the most a runtime without dynamic code can give one without emitting a thunk
    /// </summary>
    (Func<TArgument, object?[], object[], TResult> Evaluate, object[] Constants, LambdaShape? Shape) CompileEvaluation<TArgument, TResult>(Expression body, ParameterExpression argument, ParameterExpression state)
    {
#if IS_NET_8_0_OR_GREATER
        if (!RuntimeFeature.IsDynamicCodeSupported && ClosureCompiler.TryCompile(body, [argument, state]) is { } closures)
            return ((evaluatedArgument, evaluatedState, _) => (TResult)closures.Invoke(evaluatedArgument, evaluatedState)!, [], null);
#endif
        if (RuntimeFeature.IsDynamicCodeSupported)
            return LambdaShape.Compile<TArgument, TResult>(evaluationShapes, keptShapes, body, argument, state);
        var interpreted = Expression.Lambda<Func<TArgument, object?[], TResult>>(body, argument, state).Compile();
        return ((evaluatedArgument, evaluatedState, _) => interpreted(evaluatedArgument, evaluatedState), [], null);
    }

    static DirectSubscriptionSite Site(DirectSubscription subscription, Expression body, ParameterExpression parameter, List<Expression> fixedSubexpressions, int valueOffset, IReadOnlyList<Expression> links, SharedSubexpression.OwnEqualReads? ownEqualReads = null)
    {
        var source = subscription.Source!;
        var forcesNotification = ReferenceEquals(source, body);
        for (int i = 0, ii = links.Count; i < ii; ++i)
            if (ReferenceEquals(links[i], source))
                return new(subscription, DirectSubscriptionSite.Constant, null, forcesNotification, i);
        for (int i = 0, ii = fixedSubexpressions.Count; i < ii; ++i)
            if (ExpressionEqualityComparer.Default.Equals(fixedSubexpressions[i], source))
                return new(subscription, valueOffset + i, fixedSubexpressions[i], forcesNotification, -1, ownEqualReads, i);
        return source switch
        {
            ParameterExpression parameterExpression when ReferenceEquals(parameterExpression, parameter) => new(subscription, DirectSubscriptionSite.Argument, null, forcesNotification, -1),
            ConstantExpression constantExpression => new(subscription, DirectSubscriptionSite.Constant, constantExpression.Value, forcesNotification, -1),
            UnaryExpression { NodeType: ExpressionType.Quote } unaryExpression => new(subscription, DirectSubscriptionSite.Constant, unaryExpression.Operand, forcesNotification, -1),
            MemberExpression or UnaryExpression when DirectSubscriptionAnalyzer.IsFixed(source) => Frozen(subscription, source, fixedSubexpressions, valueOffset, forcesNotification, ownEqualReads),
            _ => throw new NotSupportedException($"the analyzer planned a subscription to {source}, which the execution path cannot resolve once per observation")
        };
    }

    static DirectSubscriptionSite Frozen(DirectSubscription subscription, Expression fixedExpression, List<Expression> fixedSubexpressions, int valueOffset, bool forcesNotification, SharedSubexpression.OwnEqualReads? ownEqualReads)
    {
        fixedSubexpressions.Add(fixedExpression);
        return new(subscription, valueOffset + fixedSubexpressions.Count - 1, fixedExpression, forcesNotification, -1, ownEqualReads, fixedSubexpressions.Count - 1);
    }

    DirectObservableExpression<TArgument, TResult> Build<TArgument, TResult>(DirectEvaluator evaluator, TArgument argument, object?[] state)
    {
        var typedEvaluator = (DirectEvaluator<TArgument, TResult>)evaluator;
        return evaluator.LinkCount > 0
            ? new LinkingDirectObservableExpression<TArgument, TResult>(observer!, typedEvaluator, argument, state)
            : evaluator.DeferredGroupCount > 0 || evaluator.DefersShared
            ? new DeferringDirectObservableExpression<TArgument, TResult>(observer!, typedEvaluator, argument, state)
            : new DirectObservableExpression<TArgument, TResult>(observer!, typedEvaluator, argument, state);
    }

    DirectObservableExpression<TArgument, TResult> BuildComparing<TArgument, TResult>(DirectEvaluator evaluator, TArgument argument, object?[] state)
    {
        var typedEvaluator = (DirectEvaluator<TArgument, TResult>)evaluator;
        return evaluator.LinkCount > 0
            ? new ComparingLinkingDirectObservableExpression<TArgument, TResult>(observer!, typedEvaluator, argument, state)
            : evaluator.DeferredGroupCount > 0 || evaluator.DefersShared
            ? new ComparingDeferringDirectObservableExpression<TArgument, TResult>(observer!, typedEvaluator, argument, state)
            : new ComparingDirectObservableExpression<TArgument, TResult>(observer!, typedEvaluator, argument, state);
    }

    /// <summary>
    /// Yields the state of the one observation of a shared subexpression for the inputs pinned, which is those inputs themselves where the observation keeps nothing else
    /// </summary>
    static object?[] SharedState(DirectEvaluator evaluator, object?[] pinned)
    {
        if (evaluator.StateCount == pinned.Length)
            return pinned;
        var state = evaluator.CreateState();
        Array.Copy(pinned, 0, state, evaluator.ValueOffset, pinned.Length);
        return state;
    }

    /// <summary>
    /// Builds the one observation of a shared subexpression for the inputs the observation taking it pinned
    /// </summary>
    [UnconditionalSuppressMessage("AOT", "IL3050", Justification = "Reached only where the runtime generates code")]
    [UnconditionalSuppressMessage("Trimming", "IL2060", Justification = "The generic methods are this type's own and kept by the references below")]
    DirectEvaluator? CompileTypedShared(SharedSubexpression shared)
    {
        var resultType = shared.Body.Type;
        var evaluator = (DirectEvaluator?)compileTypedSharedMethod.MakeGenericMethod(resultType).Invoke(this, BindingFlags.DoNotWrapExceptions, null, [shared], null);
        shared.TypedBuild = (Func<DirectEvaluator, object?[], ObservableExpression>)buildTypedSharedMethod.MakeGenericMethod(resultType).CreateDelegate(typeof(Func<DirectEvaluator, object?[], ObservableExpression>), this);
        return evaluator;
    }

    DirectEvaluator CompileTypedSharedOf<TResult>(SharedSubexpression shared)
    {
        var lambdaExpression = Expression.Lambda<Func<object?, TResult>>(shared.Body, Expression.Parameter(typeof(object), "unread"));
        return Compile<object?, TResult>(lambdaExpression, lambdaExpression, shared);
    }

    ObservableExpression BuildTypedShared<TResult>(DirectEvaluator evaluator, object?[] values)
    {
        var shared = Build<object?, TResult>(evaluator, null, SharedState(evaluator, values));
        shared.Initialize();
        return shared;
    }

    static readonly MethodInfo compileTypedSharedMethod = typeof(DirectEngine).GetMethod(nameof(CompileTypedSharedOf), BindingFlags.Instance | BindingFlags.NonPublic)!;
    static readonly MethodInfo buildTypedSharedMethod = typeof(DirectEngine).GetMethod(nameof(BuildTypedShared), BindingFlags.Instance | BindingFlags.NonPublic)!;

    internal ObservableExpression BuildShared(DirectEvaluator evaluator, object?[] values)
    {
        var shared = Build<object?, object?>(evaluator, null, SharedState(evaluator, values));
        shared.Initialize();
        return shared;
    }

    /// <summary>
    /// Prepares the slots of a single observation's values which nothing announces, each left unresolved, to be read when an evaluation, an attachment or the taking of a shared subexpression first reaches it
    /// </summary>
    static void Pin(DirectEvaluator evaluator, object?[] state) =>
        Array.Fill(state, DirectObservableExpression.Unresolved, evaluator.ValueOffset, evaluator.FixedSubexpressions.Length);

    /// <summary>
    /// Observes a lambda for an argument by subscribing directly to its change sources, yielding nothing where this engine does not observe lambdas so or the lambda cannot be observed so
    /// </summary>
    internal DirectObservableExpression<TArgument, TResult>? DirectObservation<TArgument, TResult>(Expression<Func<TArgument, TResult>> lambdaExpression, TArgument argument, bool optimize)
    {
        if (!UseObservationAcceleration || CompiledLambda(lambdaExpression, optimize) is not { Sites: not null } evaluator)
            return null;
        var state = evaluator.CreateState();
        Pin(evaluator, state);
        var directObservableExpression = Build<TArgument, TResult>(evaluator, argument, state);
        directObservableExpression.Initialize();
        directObservableExpression.TakeFirstEvaluation();
        return directObservableExpression;
    }

    /// <summary>
    /// Builds an observation of an argument by a lambda compiled to compare its results by a comparer of its consumer's, which <see cref="Query.CollectionObserver.ObserveComparingBy{TArgument, TResult}(Expression{Func{TArgument, TResult}}, TArgument, IEqualityComparer{TResult}, ref DirectEvaluator?)"/> has compiled
    /// </summary>
    internal DirectObservableExpression<TArgument, TResult> ObserveComparing<TArgument, TResult>(DirectEvaluator comparing, TArgument argument)
    {
        var state = comparing.CreateState();
        Pin(comparing, state);
        var directObservableExpression = BuildComparing<TArgument, TResult>(comparing, argument, state);
        directObservableExpression.Initialize();
        directObservableExpression.TakeFirstEvaluation();
        return directObservableExpression;
    }
}
