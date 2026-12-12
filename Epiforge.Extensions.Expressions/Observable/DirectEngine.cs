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
        IsThreadSafe = observer.IsThreadSafe;
        ObservesElementsDirectly = observer.ObservesElementsDirectly;
        optimizer = observer.Optimizer;
        TraceLogger = observer.Logger is { } logger ? new GuardedLogger(logger) : null;
        UseObservationAcceleration = observer.UseObservationAcceleration;
    }

    /// <summary>
    /// Instantiates an engine for a collection observer given an expression observer of another kind, which writes traces through that observer's logger but neither observes lambdas directly nor has queries observe their elements themselves, having no observer of this library to own what it would build, so that the queries build an observation of each element through the observer they were given
    /// </summary>
    internal DirectEngine(IExpressionObserver policy) =>
        TraceLogger = policy.Logger is { } logger ? new GuardedLogger(logger) : null;

    readonly ConditionalWeakTable<LambdaExpression, DirectEvaluator> compiledLambdas = [];
    readonly ConditionalWeakTable<LambdaExpression, DirectEvaluator> compiledOptimizedLambdas = [];
    DirectSubscriptionAnalyzer? directSubscriptionAnalyzer;

    internal readonly DirectSubscriptionRegistry DirectSubscriptions = new();
    /// <summary>
    /// The listeners of the queries using this engine which observe their elements themselves and have listened to one, each held weakly so that a query let go of without being disposed is not kept alive by its engine
    /// </summary>
    readonly ConditionalWeakTable<Query.IElementListener, object> elementListeners = [];
    /// <summary>
    /// The expression observer which owns the observations this engine builds, which is none for an engine reading the policy of an expression observer of another kind, since such an engine builds none
    /// </summary>
    readonly ExpressionObserver? observer;
    /// <summary>
    /// The expression observer's optimizer, memoized as that observer holds it, so that a lambda compiled here is the expression that observer's graph would observe
    /// </summary>
    readonly Func<Expression, Expression>? optimizer;
    internal readonly SourceNotificationRegistry SourceNotifications = new();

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
    /// Adds a listener of a query which observes its elements itself to those a change one of them hears past what a handler throws is given again
    /// </summary>
    internal void AddElementListener(Query.IElementListener listener) =>
        elementListeners.AddOrUpdate(listener, listener);

    /// <summary>
    /// Gives a change an element announced, which a listener of a query observing its elements itself heard and which a handler of that query threw for, to every other listener of the queries using this engine and to this engine's registrations with the element, since the exception leaves the element's raising of the change before they are called; what they throw is let go of, the exception being thrown being the first, which the listener rethrows
    /// </summary>
    /// <remarks>
    /// What heard the change before the listener which threw hears it again, which finds nothing to have changed. A query which does not hold the element finds no element which is that object and does nothing more
    /// </remarks>
    internal void HearPastThrow(Query.IElementListener thrower, object sender, PropertyChangedEventArgs e)
    {
        foreach (var (listener, _) in elementListeners)
            if (!ReferenceEquals(listener, thrower))
                try
                {
                    listener.HearAgain(sender, e);
                }
                catch
                {
                }
        try
        {
            DirectSubscriptions.HearAgain(sender, e);
        }
        catch
        {
        }
        try
        {
            SourceNotifications.HearAgain(sender, e);
        }
        catch
        {
        }
    }

    /// <summary>
    /// Removes a listener of a query which observes its elements itself from those a change heard past what a handler throws is given again
    /// </summary>
    internal void RemoveElementListener(Query.IElementListener listener) =>
        elementListeners.Remove(listener);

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
        var plan = analyzer.Plan(observed.Body);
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
            if (analyzer.Plan(found.Body) is { IsEligible: true } sharingPlan && CompileShared(SharedSubexpression.Group(this, found.Components, sharingPlan.Shared)) is { } compiledShared)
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
        var (linkOffset, reachedOffset, valueOffset) = DirectEvaluator.Offsets(plan.Held.Count + 2 * plan.Recaptured.Count, plan.Links.Count, plan.DeferredGroups.Count);
        var rewriter = new FixedSubexpressionRewriter(state, linkOffset, reachedOffset, valueOffset, plan.DeferredGroups, plan.Links, plan.Held, plan.Recaptured, shared);
        var body = rewriter.Visit(observedBody)!;
        if (sharing is not null)
            body = sharing.Collect(body);
        var fixedSubexpressions = rewriter.FixedSubexpressions;
        var subscriptions = plan.Subscriptions;
        var sites = new DirectSubscriptionSite[subscriptions.Count];
        for (var i = 0; i < sites.Length; ++i)
            sites[i] = Site(subscriptions[i], observedBody, parameter, fixedSubexpressions, valueOffset, plan.Links);
        Func<Delegate>? settlerFactory = null;
        if (plan.Links.Count > 0)
        {
            var linkGroups = new int[plan.Links.Count];
            Array.Fill(linkGroups, -1);
            for (var i = 0; i < sites.Length; ++i)
                if (sites[i].Link is var link && link >= 0 && linkGroups[link] < 0)
                    linkGroups[link] = sites[i].DeferredGroup;
            var settle = rewriter.Settle(observedBody, linkGroups);
            settlerFactory = () => CompileEvaluation<TArgument, object?>(settle, parameter, state);
        }
        for (var i = 0; i < shared.Length; ++i)
        {
            shared[i].ValueOffset = valueOffset + fixedSubexpressions.Count;
            fixedSubexpressions.AddRange(shared[i].Evaluator.FixedSubexpressions);
        }
        for (var i = 0; i < shared.Length; ++i)
            shared[i].Slot = valueOffset + fixedSubexpressions.Count + 2 * i;
        return new DirectEvaluator<TArgument, TResult>(lambdaExpression, CompileEvaluation<TArgument, TResult>(body, parameter, state), [.. fixedSubexpressions], sites, plan.DeferredGroups.Count, plan.Links.Count, settlerFactory, plan.Held, plan.Recaptured.Count, shared, sharing?.ResultType);
    }

    static string Subexpressions(SharedSubexpression.Component[] components) =>
        string.Join(", ", components.Select(component => component.Expression.ToString()));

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
    /// Compiles the evaluation of a direct observation into a delegate which takes the observation's state as its second parameter: where the runtime can generate code, by compiling it; otherwise into closures, or, for what closures do not cover, into an interpreted delegate, two parameters being the most a runtime without dynamic code can give one without emitting a thunk
    /// </summary>
    static Func<TArgument, object?[], TResult> CompileEvaluation<TArgument, TResult>(Expression body, ParameterExpression argument, ParameterExpression state)
    {
#if IS_NET_8_0_OR_GREATER
        if (!RuntimeFeature.IsDynamicCodeSupported && ClosureCompiler.TryCompile(body, [argument, state]) is { } closures)
            return (evaluatedArgument, evaluatedState) => (TResult)closures.Invoke(evaluatedArgument, evaluatedState)!;
#endif
        return Expression.Lambda<Func<TArgument, object?[], TResult>>(body, argument, state).Compile();
    }

    static DirectSubscriptionSite Site(DirectSubscription subscription, Expression body, ParameterExpression parameter, List<Expression> fixedSubexpressions, int valueOffset, IReadOnlyList<Expression> links)
    {
        var source = subscription.Source!;
        var forcesNotification = ReferenceEquals(source, body);
        for (int i = 0, ii = links.Count; i < ii; ++i)
            if (ReferenceEquals(links[i], source))
                return new(subscription, DirectSubscriptionSite.Constant, null, forcesNotification, i);
        for (int i = 0, ii = fixedSubexpressions.Count; i < ii; ++i)
            if (ReferenceEquals(fixedSubexpressions[i], source))
                return new(subscription, valueOffset + i, null, forcesNotification, -1);
        return source switch
        {
            ParameterExpression parameterExpression when ReferenceEquals(parameterExpression, parameter) => new(subscription, DirectSubscriptionSite.Argument, null, forcesNotification, -1),
            ConstantExpression constantExpression => new(subscription, DirectSubscriptionSite.Constant, constantExpression.Value, forcesNotification, -1),
            UnaryExpression { NodeType: ExpressionType.Quote } unaryExpression => new(subscription, DirectSubscriptionSite.Constant, unaryExpression.Operand, forcesNotification, -1),
            MemberExpression or UnaryExpression when DirectSubscriptionAnalyzer.IsFixed(source) => Frozen(subscription, source, fixedSubexpressions, valueOffset, forcesNotification),
            _ => throw new NotSupportedException($"the analyzer planned a subscription to {source}, which the execution path cannot resolve once per observation")
        };
    }

    static DirectSubscriptionSite Frozen(DirectSubscription subscription, Expression fixedExpression, List<Expression> fixedSubexpressions, int valueOffset, bool forcesNotification)
    {
        fixedSubexpressions.Add(fixedExpression);
        return new(subscription, valueOffset + fixedSubexpressions.Count - 1, null, forcesNotification, -1);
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
        var evaluator = (DirectEvaluator?)compileTypedSharedMethod.MakeGenericMethod(resultType).Invoke(this, [shared]);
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
    /// Observes a lambda for an argument by subscribing directly to its change sources, yielding nothing where this engine does not observe lambdas so or the lambda cannot be observed so
    /// </summary>
    internal DirectObservableExpression<TArgument, TResult>? DirectObservation<TArgument, TResult>(Expression<Func<TArgument, TResult>> lambdaExpression, TArgument argument, bool optimize)
    {
        if (!UseObservationAcceleration || CompiledLambda(lambdaExpression, optimize) is not { Sites: not null } evaluator)
            return null;
        var fixedSubexpressions = evaluator.FixedSubexpressions;
        var state = evaluator.CreateState();
        if (fixedSubexpressions.Length > 0)
        {
            var resolutionArgument = (object?)argument;
            var valueOffset = evaluator.ValueOffset;
            for (var i = 0; i < fixedSubexpressions.Length; ++i)
                state[valueOffset + i] = DirectObservableExpression.Resolve(fixedSubexpressions[i], resolutionArgument);
        }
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
        var fixedSubexpressions = comparing.FixedSubexpressions;
        var state = comparing.CreateState();
        if (fixedSubexpressions.Length > 0)
        {
            var resolutionArgument = (object?)argument;
            var valueOffset = comparing.ValueOffset;
            for (var i = 0; i < fixedSubexpressions.Length; ++i)
                state[valueOffset + i] = DirectObservableExpression.Resolve(fixedSubexpressions[i], resolutionArgument);
        }
        var directObservableExpression = BuildComparing<TArgument, TResult>(comparing, argument, state);
        directObservableExpression.Initialize();
        directObservableExpression.TakeFirstEvaluation();
        return directObservableExpression;
    }
}
