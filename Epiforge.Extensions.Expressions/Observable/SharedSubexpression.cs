namespace Epiforge.Extensions.Expressions.Observable;

/// <summary>
/// One or more subexpressions of a lambda observed directly which read nothing of the lambda's parameters, and which are therefore observed once for every observation of that lambda reading them with the same inputs rather than once by each of them, as the graph shares the node it caches for such a subexpression
/// </summary>
/// <remarks>
/// An observation reads the shared observation where a subexpression appears, taking it the first time an evaluation reaches it, which is when it would have taken that subexpression's own subscriptions, and keeping it until the observation is disposed of. What a subexpression reads through something which cannot announce is still pinned by each observation when it is built, and two observations share only where what they pinned is the same, so an observation reports what it reported when it observed the subexpression itself
/// </remarks>
/// <remarks>
/// Every subexpression reached outside the operands whose evaluation the lambda defers is observed in one shared observation, whose value carries each of theirs, so that an observation is told of a change once however many of them it moves and is subscribed once however many of them it reads; each subexpression reached only inside such an operand is observed alone, so that it is taken only once an evaluation reaches it
/// </remarks>
sealed class SharedSubexpression
{
    /// <summary>
    /// A subexpression which is shared, and the placeholder standing for it in the lambda while the lambda is analyzed, which is never evaluated
    /// </summary>
    internal sealed class Component
    {
        internal Component(Expression expression)
        {
            Expression = expression;
            PlaceholderCall = Expression.Call(Expression.Constant(this), placeholderMethod);
            Placeholder = Expression.Convert(PlaceholderCall, expression.Type);
        }

        internal readonly Expression Expression;
        internal readonly UnaryExpression Placeholder;
        internal readonly MethodCallExpression PlaceholderCall;

        internal object? Unreplaced() =>
            throw new NotSupportedException("a placeholder for a shared subexpression was evaluated rather than replaced");
    }

    sealed class Finder(DirectSubscriptionAnalyzer analyzer, Expression root) :
        StackGuardedExpressionVisitor
    {
        internal readonly List<Component> Found = [];

        /// <summary>
        /// Determines whether a subexpression reads a field through something which can change, which each observation is to pin as it first reads it and so cannot take from one which read it before
        /// </summary>
        bool KeepsAFieldReadThroughWhatCanChange(Expression node) =>
            analyzer.PlanWithinWalk(node) is { IsEligible: true } plan && plan.Recaptured.Any(read => read.Member is FieldInfo && !DirectEngine.IsSettled(read));

        Component? Share(Expression node)
        {
            for (int i = 0, ii = Found.Count; i < ii; ++i)
                if (ExpressionEqualityComparer.Default.Equals(Found[i].Expression, node))
                    return Found[i];
            if (analyzer.PlanWithinWalk(node) is not { IsEligible: true, Subscriptions.Count: > 0 })
                return null;
            var component = new Component(node);
            Found.Add(component);
            return component;
        }

        public override Expression? Visit(Expression? node)
        {
            if (node is null or LambdaExpression or UnaryExpression { NodeType: ExpressionType.Quote })
                return node;
            if (ReferenceEquals(node, root) || !IsCandidate(node) || UnboundReader.Reads(node))
                return base.Visit(node);
            return KeepsAFieldReadThroughWhatCanChange(node) ? base.Visit(node) : Share(node) is { } component ? component.Placeholder : node;
        }

        /// <summary>
        /// Looks within a construction with an initializer without sharing the construction itself, whose value the initializer goes on to change
        /// </summary>
        protected override Expression VisitMemberInit(MemberInitExpression node) =>
            node.Update((NewExpression)VisitNew(node.NewExpression), Visit(node.Bindings, VisitMemberBinding));
    }

    sealed class UnboundReader :
        StackGuardedExpressionVisitor
    {
        readonly HashSet<ParameterExpression> bound = [];
        bool reads;

        internal static bool Reads(Expression expression)
        {
            var reader = new UnboundReader();
            reader.Visit(expression);
            return reader.reads;
        }

        public override Expression? Visit(Expression? node) =>
            reads ? node : base.Visit(node);

        protected override Expression VisitBlock(BlockExpression node)
        {
            bound.UnionWith(node.Variables);
            return base.VisitBlock(node);
        }

        protected override CatchBlock VisitCatchBlock(CatchBlock node)
        {
            if (node.Variable is { } variable)
                bound.Add(variable);
            return base.VisitCatchBlock(node);
        }

        protected override Expression VisitLambda<T>(Expression<T> node)
        {
            bound.UnionWith(node.Parameters);
            return base.VisitLambda(node);
        }

        protected override Expression VisitParameter(ParameterExpression node)
        {
            reads |= !bound.Contains(node);
            return node;
        }
    }

    /// <summary>
    /// What the subexpressions observed together evaluated to, each a value or the fault it raised, which is equal to another only where every value is equal by the equality of its own type and neither holds a fault, since a subexpression evaluated again while faulted raises a fault anew
    /// </summary>
    sealed class Values(object?[] components, FastEqualityComparer[] comparers) :
        IEquatable<Values>
    {
        internal readonly object?[] Components = components;

        public bool Equals(Values? other)
        {
            if (other is null)
                return false;
            for (var i = 0; i < Components.Length; ++i)
                if (Components[i] is DirectSlotFault || other.Components[i] is DirectSlotFault || !comparers[i].Equals(Components[i], other.Components[i]))
                    return false;
            return true;
        }

        public override bool Equals(object? obj) =>
            Equals(obj as Values);

        public override int GetHashCode() =>
            Components.Length;
    }

    static readonly MethodInfo placeholderMethod = OwedInterrupts.Once(static () => typeof(Component).GetMethod(nameof(Component.Unreplaced), BindingFlags.Instance | BindingFlags.NonPublic)!);
    static readonly MethodInfo readMethod = OwedInterrupts.Once(static () => typeof(SharedSubexpression).GetMethod(nameof(Read), BindingFlags.Instance | BindingFlags.NonPublic)!);
    static readonly ConstructorInfo slotFaultConstructor = OwedInterrupts.Once(static () => typeof(DirectSlotFault).GetConstructor(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public, [typeof(Exception)])!);
    static readonly ConstructorInfo valuesConstructor = OwedInterrupts.Once(static () => typeof(Values).GetConstructor(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public, [typeof(object[]), typeof(FastEqualityComparer[])])!);

    /// <summary>
    /// Marks a slot whose observation has been disposed of, so that an evaluation reaching it afterwards takes nothing which would outlive the observation
    /// </summary>
    internal static readonly object Retired = new DirectSlotUnresolved();

    /// <summary>
    /// Replaces each subexpression of a lambda's body which reads none of the lambda's parameters and can change with a placeholder, yielding nothing where there is none or where the body itself reads none of them
    /// </summary>
    /// <remarks>
    /// Only the largest such subexpressions are shared, and only those whose own analysis plans a subscription, since one which cannot change is held or read in place for less than sharing costs. A body which reads none of the parameters shares nothing, because the observation would then be nothing but a reading of what it shares
    /// </remarks>
    internal static (Expression Body, Component[] Components)? Find(DirectSubscriptionAnalyzer analyzer, LambdaExpression lambdaExpression)
    {
        var body = lambdaExpression.Body;
        if (!UnboundReader.Reads(body))
            return null;
        var finder = new Finder(analyzer, body);
        var visited = finder.Visit(body)!;
        return finder.Found.Count == 0 ? null : (visited, [.. finder.Found]);
    }

    /// <summary>
    /// Observes every component reached outside the operands whose evaluation is deferred together, and each other component alone
    /// </summary>
    internal static SharedSubexpression[] Group(DirectEngine engine, Component[] components, IReadOnlyList<(MethodCallExpression Placeholder, bool Eager)> resolved)
    {
        var eager = new List<Component>();
        var lazy = new List<Component>();
        for (var i = 0; i < components.Length; ++i)
        {
            var reachedEagerly = false;
            for (int j = 0, jj = resolved.Count; j < jj; ++j)
                if (ReferenceEquals(resolved[j].Placeholder, components[i].PlaceholderCall))
                    reachedEagerly = resolved[j].Eager;
            (reachedEagerly ? eager : lazy).Add(components[i]);
        }
        var grouped = new SharedSubexpression[(eager.Count > 0 ? 1 : 0) + lazy.Count];
        var index = 0;
        if (eager.Count > 0)
            grouped[index++] = new(engine, [.. eager], true);
        for (var i = 0; i < lazy.Count; ++i)
            grouped[index++] = new(engine, [lazy[i]], false);
        return grouped;
    }

    static bool IsCandidate(Expression expression) =>
        expression.Type != typeof(void) && !expression.Type.IsByRef && !expression.Type.IsPointer && expression is not (ParameterExpression or DefaultExpression) && !expression.CanReduce && !DirectSubscriptionAnalyzer.IsFixed(expression);

    internal static bool IsPlaceholder(MethodCallExpression methodCallExpression) =>
        methodCallExpression.Method == placeholderMethod;

    /// <summary>
    /// Yields the subexpression a placeholder stands for
    /// </summary>
    internal static Expression StandsFor(MethodCallExpression placeholderCall) =>
        ((Component)((ConstantExpression)placeholderCall.Object!).Value!).Expression;

    /// <summary>
    /// Whether a lone subexpression of the type is observed as that type, so that an evaluation yielding what it already holds is compared before it is boxed, which needs code generated at run time for a value type; a structure which could be disposed of is not, so that the box read here is the one it is held by
    /// </summary>
    static bool IsTyped(Type type) =>
        RuntimeFeature.IsDynamicCodeSupported && type.IsValueType && !MadeInstance.CouldBeStructure(type);

    /// <summary>
    /// Determines whether two pinned values are the same pin without running any code of the consumer's, for finding an observation to share and for deciding whether a unit agrees with its base alike: an object by reference, a string by ordinal comparison, and a value of a primitive type, an enum, or one of the runtime's own value types listed by IsEqualByTheRuntime by its default equality, which is the runtime's; a value of any other value type, or a fault, is taken as another
    /// </summary>
    internal static bool PinnedAlike(object? x, object? y) =>
        ReferenceEquals(x, y) || x is not null && y is not null && x.GetType() == y.GetType() && (x is string xString ? string.Equals(xString, (string)y, StringComparison.Ordinal) : IsEqualByTheRuntime(x.GetType()) && x.Equals(y));

    /// <summary>
    /// Determines whether a value of the type specified is told the same as another by an equality which runs none of the consumer's code: a primitive, an enum, or one of a fixed list of the runtime's own value types
    /// </summary>
    static bool IsEqualByTheRuntime(Type type) =>
        type.IsPrimitive || type.IsEnum || type == typeof(Guid) || type == typeof(decimal) || type == typeof(DateTime) || type == typeof(DateTimeOffset) || type == typeof(TimeSpan);

    [UnconditionalSuppressMessage("AOT", "IL3050", Justification = "The array is of object, whose array type every program already has")]
    SharedSubexpression(DirectEngine engine, Component[] components, bool eager)
    {
        this.engine = engine;
        Components = components;
        Eager = eager;
        if (components.Length == 1)
        {
            Body = components[0].Expression.Type == typeof(object) || IsTyped(components[0].Expression.Type) ? components[0].Expression : Expression.Convert(components[0].Expression, typeof(object));
            ResultType = components[0].Expression.Type;
            comparers = [];
            return;
        }
        var bodies = new Expression[components.Length];
        comparers = new FastEqualityComparer[components.Length];
        for (var i = 0; i < components.Length; ++i)
        {
            var expression = components[i].Expression;
            bodies[i] = expression.Type == typeof(object) ? expression : Expression.Convert(expression, typeof(object));
            comparers[i] = FastEqualityComparer.Get(expression.Type);
        }
        Body = Expression.NewArrayInit(typeof(object), bodies);
        ResultType = typeof(Values);
    }

#if IS_NET_9_0_OR_GREATER
    readonly Lock access = new();
#else
    readonly object access = new();
#endif
    /// <summary>
    /// What the shared observation evaluates, before its pinned inputs are substituted: the one subexpression, or an array of all of them
    /// </summary>
    internal readonly Expression Body;
    readonly FastEqualityComparer[] comparers;
    internal readonly Component[] Components;
    /// <summary>
    /// Whether the subexpressions are reached wherever the lambda is evaluated, outside every operand whose evaluation is deferred, in which case an observation takes them as it is built rather than when an evaluation first reaches them
    /// </summary>
    internal readonly bool Eager;
    readonly DirectEngine engine;
    internal DirectEvaluator Evaluator = DirectEvaluator.Ineligible;
    readonly List<(object?[] Pinned, ObservableExpression Observation, int Observations)> observations = [];
    /// <summary>
    /// The type the shared observation's value is compared and defaulted by: that of the one subexpression, or of the values of all of them
    /// </summary>
    internal readonly Type ResultType;
    /// <summary>
    /// Where in the state of an observation of the lambda the shared observation is kept, the subscription to it following
    /// </summary>
    internal int Slot;
    /// <summary>
    /// Builds the shared observation as one of the lone subexpression's own type, where it is observed as that type
    /// </summary>
    internal Func<DirectEvaluator, object?[], ObservableExpression>? TypedBuild;
    /// <summary>
    /// Where the inputs the subexpressions pin begin in the state of an observation of the lambda
    /// </summary>
    internal int ValueOffset;
    /// <summary>
    /// For each input the subexpressions pin, the slots in the state of an observation of the lambda holding reads equal to it, the lambda's own or another shared subexpression's, or null where none do
    /// </summary>
    internal int[]?[]? EqualReads;

    /// <summary>
    /// Takes the shared observation for the inputs an observation pinned, building it where no observation holding those inputs has one
    /// </summary>
    /// <remarks>
    /// It is built outside the lock, because building it evaluates what the caller wrote, and published under the lock unless another thread published one first, in which case the one built here is disposed of
    /// </remarks>
    internal ObservableExpression Acquire(object?[] values)
    {
        PinInputs(values);
        using (ObservedLock.Enter(access, null, LockKind.Access))
            if (Take(values) is { } taken)
                return taken;
        var pinned = new object?[Evaluator.FixedSubexpressions.Length];
        Array.Copy(values, ValueOffset, pinned, 0, pinned.Length);
        var built = TypedBuild is { } typedBuild ? typedBuild(Evaluator, pinned) : engine.BuildShared(Evaluator, pinned);
        using (ObservedLock.Enter(access, null, LockKind.Access))
        {
            if (Take(values) is not { } taken)
            {
                observations.Add((pinned, built, 1));
                return built;
            }
            built.Dispose();
            return taken;
        }
    }

    /// <summary>
    /// Copies into a slot the value a slot holding an equal read already holds, yielding whether one did, so that a value nothing announces is pinned once however many places of the lambda read it
    /// </summary>
    internal static bool TakeEqualRead(object?[] state, int[]? equalReads, int slot)
    {
        if (equalReads is null)
            return false;
        for (var i = 0; i < equalReads.Length; ++i)
            if (state[equalReads[i]] is var held && !ReferenceEquals(held, DirectObservableExpression.Unresolved))
            {
                state[slot] = held;
                return true;
            }
        return false;
    }

    /// <summary>
    /// The slots holding reads equal to each of a lambda's own reads nothing announces, made by the subexpressions it shares, laid out once all of the lambda's own are known
    /// </summary>
    internal sealed class OwnEqualReads
    {
        /// <summary>
        /// For each of the lambda's own reads, the slots holding reads equal to it, or null where none do
        /// </summary>
        internal int[]?[] Slots = [];

        /// <summary>
        /// Copies into the slot of one of the lambda's own reads the value a slot holding an equal read already holds, yielding whether one did
        /// </summary>
        internal bool Take(object?[] state, int read, int slot) =>
            read < Slots.Length && TakeEqualRead(state, Slots[read], slot);
    }

    /// <summary>
    /// Reads each input the subexpressions pin which no evaluation of the observation has read yet into its slot, as the subexpressions are taken, so that an input is pinned when an evaluation first reaches what reads it, taking instead the value an equal read the evaluation already reached holds; a read which throws keeps its fault there as its value, which faults the shared observation, and so each observation reading it
    /// </summary>
    void PinInputs(object?[] values)
    {
        var inputs = Evaluator.FixedSubexpressions;
        for (var i = 0; i < inputs.Length; ++i)
        {
            if (!ReferenceEquals(values[ValueOffset + i], DirectObservableExpression.Unresolved) || EqualReads is { } equalReads && TakeEqualRead(values, equalReads[i], ValueOffset + i))
                continue;
            object? value;
            try
            {
                value = DirectObservableExpression.Resolve(inputs[i], null);
            }
            catch (Exception ex) when (ex is not ThreadInterruptedException)
            {
                value = new DirectSlotFault(ex);
            }
            values[ValueOffset + i] = value;
        }
    }

    /// <summary>
    /// Wraps each subexpression of a compiled array of them so that a fault it raises is kept as its value, and the array in what compares it, so that one which faults faults only the observations reading it
    /// </summary>
    [UnconditionalSuppressMessage("AOT", "IL3050", Justification = "The array is of object, whose array type every program already has")]
    internal Expression Collect(Expression rewritten)
    {
        if (Components.Length == 1)
            return rewritten;
        if (rewritten is not NewArrayExpression { NodeType: ExpressionType.NewArrayInit } array || array.Expressions.Count != Components.Length)
            throw new NotSupportedException("the subexpressions observed together were not compiled into an array of them");
        var collected = new Expression[array.Expressions.Count];
        for (var i = 0; i < collected.Length; ++i)
        {
            var fault = Expression.Parameter(typeof(Exception), "fault");
            collected[i] = Expression.TryCatch(array.Expressions[i], Expression.Catch(fault, Expression.Convert(Expression.New(slotFaultConstructor, fault), typeof(object))));
        }
        return Expression.New(valuesConstructor, Expression.NewArrayInit(typeof(object), collected), Expression.Constant(comparers));
    }

    /// <summary>
    /// Yields the value of a subexpression where it appears, taking the shared observation the first time the evaluation of an observation reaches it and throwing the fault the subexpression raised where it raised one
    /// </summary>
    object? Read(object?[] values, int component)
    {
        if (values[Slot] is not ObservableExpression shared)
        {
            if (ReferenceEquals(values[Slot], Retired))
                throw new ObjectDisposedException(nameof(IObservableExpression<object?>));
            shared = Acquire(values);
            values[Slot] = shared;
        }
        if (!Eager && ReferenceEquals(values[Slot + 1], DirectObservableExpression.Unresolved) && shared.CanChange && EvaluatingFor.Of(values) is { } observation)
            observation.SubscribeReached(this, shared);
        var (fault, result) = shared.CurrentEvaluation;
        if (OwedInterrupts.IsInterrupt(fault))
        {
            shared.EvaluateIfInterrupted();
            (fault, result) = shared.CurrentEvaluation;
        }
        if (fault is not null)
            ExceptionDispatchInfo.Throw(fault);
        if (Components.Length == 1)
            return result;
        var value = ((Values)result!).Components[component];
        if (value is DirectSlotFault slotFault)
            slotFault.Info.Throw();
        return value;
    }

    /// <summary>
    /// Determines whether a call is the reading of a shared subexpression's value, which yields the value as the shared observation holds it
    /// </summary>
    internal static bool IsRead(MethodCallExpression methodCallExpression) =>
        methodCallExpression.Method == readMethod;

    internal Expression? ReadFrom(ParameterExpression values, MethodCallExpression placeholderCall)
    {
        for (var i = 0; i < Components.Length; ++i)
            if (ReferenceEquals(Components[i].PlaceholderCall, placeholderCall))
                return Expression.Call(Expression.Constant(this), readMethod, values, Expression.Constant(i));
        return null;
    }

    /// <summary>
    /// Releases one observation's hold on a shared observation, disposing of it once none holds it
    /// </summary>
    internal void Release(ObservableExpression shared)
    {
        using (ObservedLock.Enter(access, null, LockKind.Access))
            for (int i = 0, ii = observations.Count; i < ii; ++i)
            {
                var (pinned, observation, held) = observations[i];
                if (!ReferenceEquals(observation, shared))
                    continue;
                if (held > 1)
                {
                    observations[i] = (pinned, observation, held - 1);
                    return;
                }
                observations.RemoveAt(i);
                break;
            }
        shared.Dispose();
    }

    /// <summary>
    /// Takes one more hold of a shared observation which is already held, for another holder of the same inputs, comparing no inputs and so running none of the consumer's code
    /// </summary>
    internal void AddHold(ObservableExpression shared)
    {
        using (ObservedLock.Enter(access, null, LockKind.Access))
            for (int i = 0, ii = observations.Count; i < ii; ++i)
            {
                var (pinned, observation, held) = observations[i];
                if (!ReferenceEquals(observation, shared))
                    continue;
                observations[i] = (pinned, observation, held + 1);
                return;
            }
        throw new InvalidOperationException("a shared observation was to be held again which nothing holds");
    }

    ObservableExpression? Take(object?[] values)
    {
        for (int i = 0, ii = observations.Count; i < ii; ++i)
        {
            var (pinned, observation, held) = observations[i];
            var alike = true;
            for (var j = 0; alike && j < pinned.Length; ++j)
                alike = PinnedAlike(pinned[j], values[ValueOffset + j]);
            if (!alike)
                continue;
            observations[i] = (pinned, observation, held + 1);
            return observation;
        }
        return null;
    }
}
