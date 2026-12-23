namespace Epiforge.Extensions.Expressions.Observable;

/// <summary>
/// Replaces every closure field chain in a lambda with a read from the state of an observation of values resolved when an evaluation first reaches them, so that a fast path evaluates the same frozen inputs the graph caches in its nodes rather than dereferencing the closure afresh every time, and reads none of them before the graph would
/// </summary>
/// <remarks>
/// Each operand whose evaluation the expression defers is also wrapped so that reaching it records the fact in that state, which the observation reads once the evaluation has returned, which is how the fast path learns to attach the subscriptions it planned for that operand. A property read on a value type other than a primitive, and an operator whose method takes its operands by reference, reads what contains a try from a temporary, whether the try is the expression's own or the one a held subexpression is resolved inside, because the compiler refuses to move such an operand into a temporary itself when one is evaluated after another
/// </remarks>
/// <remarks>
/// A let releases every link its body or its variables follow before it assigns its arguments and restores those of its body once they are assigned, so that an argument which faults leaves them released, which is what the graph's node does when it builds no body
/// </remarks>
sealed class FixedSubexpressionRewriter :
    StackGuardedExpressionVisitor
{
    /// <summary>
    /// Counts the arms of the branches of an expression: two for a conditional, one for the right operand of a short-circuiting operator or a coalescence, and one for each handler of a try
    /// </summary>
    sealed class ArmCounter :
        StackGuardedExpressionVisitor
    {
        internal int Count;

        protected override Expression VisitBinary(BinaryExpression node)
        {
            if (node.NodeType is ExpressionType.AndAlso or ExpressionType.OrElse or ExpressionType.Coalesce)
                ++Count;
            return base.VisitBinary(node);
        }

        protected override Expression VisitConditional(ConditionalExpression node)
        {
            Count += 2;
            return base.VisitConditional(node);
        }

        protected override Expression VisitTry(TryExpression node)
        {
            Count += node.Handlers.Count;
            return base.VisitTry(node);
        }
    }

    /// <summary>
    /// Takes out the marks of the arms which no slot of the record lies in, leaving what each mark wrapped as it was
    /// </summary>
    sealed class ArmMarkRemover(Dictionary<Expression, (Expression Inner, int[] Arms)> wrappers, HashSet<int> used) :
        StackGuardedExpressionVisitor
    {
        public override Expression? Visit(Expression? node)
        {
            if (node is not null && wrappers.TryGetValue(node, out var wrapper) && !Array.Exists(wrapper.Arms, used.Contains))
                return Visit(wrapper.Inner);
            return base.Visit(node);
        }
    }

    /// <summary>
    /// Finds whether an expression reads anything nothing announces or anything shared, without which no slot of an evaluation's state lies in a branch for a mark of an arm to say anything of
    /// </summary>
    sealed class FixedReadFinder :
        StackGuardedExpressionVisitor
    {
        bool found;

        internal bool Finds(Expression body)
        {
            Visit(body);
            return found;
        }

        public override Expression? Visit(Expression? node)
        {
            if (found || node is null)
                return node;
            if (node is MemberExpression memberExpression && DirectSubscriptionAnalyzer.IsFixed(memberExpression) || node is MethodCallExpression methodCallExpression && SharedSubexpression.IsPlaceholder(methodCallExpression))
            {
                found = true;
                return node;
            }
            return base.Visit(node);
        }
    }

    sealed class Containment(IReadOnlyList<Expression> candidates) :
        StackGuardedExpressionVisitor
    {
        internal readonly HashSet<int> Contained = [];

        public override Expression? Visit(Expression? node)
        {
            if (node is not null)
                for (int i = 0, ii = candidates.Count; i < ii; ++i)
                    if (ReferenceEquals(candidates[i], node))
                        Contained.Add(i);
            return base.Visit(node);
        }
    }

    /// <summary>
    /// Finds the argument assigned to each variable of every let in an expression
    /// </summary>
    sealed class LetArguments(Dictionary<ParameterExpression, Expression> arguments) :
        StackGuardedExpressionVisitor
    {
        public override Expression? Visit(Expression? node) =>
            node is UnaryExpression { NodeType: ExpressionType.Quote } ? node : base.Visit(node);

        protected override Expression VisitBlock(BlockExpression node)
        {
            if (DirectSubscriptionAnalyzer.IsLet(node))
                for (int i = 0, ii = node.Expressions.Count - 1; i < ii; ++i)
                    if (node.Expressions[i] is BinaryExpression { Left: ParameterExpression variable } assignment)
                        arguments[variable] = assignment.Right;
            return base.VisitBlock(node);
        }
    }

    /// <summary>
    /// Replaces each read of a let's variable outside that let with the argument assigned to it, leaving a let it contains whole
    /// </summary>
    sealed class LetSubstitution(Dictionary<ParameterExpression, Expression> arguments) :
        StackGuardedExpressionVisitor
    {
        readonly HashSet<ParameterExpression> bound = [];

        public override Expression? Visit(Expression? node) =>
            node is UnaryExpression { NodeType: ExpressionType.Quote } ? node : base.Visit(node);

        protected override Expression VisitBlock(BlockExpression node)
        {
            var binding = new List<ParameterExpression>();
            foreach (var variable in node.Variables)
                if (bound.Add(variable))
                    binding.Add(variable);
            var visited = base.VisitBlock(node);
            foreach (var variable in binding)
                bound.Remove(variable);
            return visited;
        }

        protected override Expression VisitParameter(ParameterExpression node) =>
            !bound.Contains(node) && arguments.TryGetValue(node, out var argument) ? Visit(argument)! : node;
    }

    static readonly MethodInfo oweMethod = OwedInterrupts.Once(static () => typeof(OwedInterrupts).GetMethod(nameof(OwedInterrupts.Owe), BindingFlags.NonPublic | BindingFlags.Static, [typeof(Exception)])!);
    static readonly MethodInfo slotFaultOfMethod = OwedInterrupts.Once(static () => typeof(DirectSlotFault).GetMethod(nameof(DirectSlotFault.Of), BindingFlags.NonPublic | BindingFlags.Static)!);
    static readonly MethodInfo handedBackMethod = OwedInterrupts.Once(static () => typeof(MadeInstance).GetMethod(nameof(MadeInstance.HandedBack), BindingFlags.NonPublic | BindingFlags.Static, [typeof(object), typeof(object)])!);
    static readonly MethodInfo holdMethod = OwedInterrupts.Once(static () => typeof(HeldValues).GetMethod(nameof(HeldValues.Hold), BindingFlags.NonPublic | BindingFlags.Static)!);
    static readonly MethodInfo faultLeavingMethod = OwedInterrupts.Once(static () => typeof(DirectRemake).GetMethod(nameof(DirectRemake.FaultLeaving), BindingFlags.NonPublic | BindingFlags.Static)!);
    static readonly MethodInfo judgeDisposedMethod = OwedInterrupts.Once(static () => typeof(DirectRemake).GetMethod(nameof(DirectRemake.JudgeDisposed), BindingFlags.NonPublic | BindingFlags.Static)!);
    static readonly MethodInfo judgeMethod = OwedInterrupts.Once(static () => typeof(DirectRemake).GetMethod(nameof(DirectRemake.Judge), BindingFlags.NonPublic | BindingFlags.Static)!);
    static readonly MethodInfo makeFaultedMethod = OwedInterrupts.Once(static () => typeof(DirectRemake).GetMethod(nameof(DirectRemake.Faulted), BindingFlags.NonPublic | BindingFlags.Static)!);
    static readonly MethodInfo takeEqualReadMethod = OwedInterrupts.Once(static () => typeof(SharedSubexpression.OwnEqualReads).GetMethod(nameof(SharedSubexpression.OwnEqualReads.Take), BindingFlags.NonPublic | BindingFlags.Instance)!);
    static readonly MethodInfo unwrapMethod = OwedInterrupts.Once(static () => typeof(DirectObservableExpression).GetMethod(nameof(DirectObservableExpression.Unwrap), BindingFlags.NonPublic | BindingFlags.Static)!);
    static readonly ConstantExpression unresolved = OwedInterrupts.Once(static () => Expression.Constant(DirectObservableExpression.Unresolved, typeof(object)));

    /// <summary>
    /// Instantiates a rewriter over the state of an observation, whose held slots begin it and whose links, marks of deferred groups reached and resolved values begin where specified
    /// </summary>
    internal FixedSubexpressionRewriter(ParameterExpression state, int linkOffset, int reachedOffset, int valueOffset, IReadOnlyList<Expression> deferredGroups, IReadOnlyList<Expression> linkTargets, IReadOnlyList<(Expression Expression, bool Disposed)> heldSubexpressions, IReadOnlyList<MemberExpression> recaptured, IReadOnlyList<MemberExpression> unitPins, IReadOnlyList<SharedSubexpression> shared, int armOffset, int armCount, int[] remakeSlots, int waitingSlot)
    {
        this.remakeSlots = remakeSlots;
        this.waitingSlot = waitingSlot;
        this.armCount = armCount;
        this.armOffset = armOffset;
        this.deferredGroups = deferredGroups;
        this.heldSubexpressions = heldSubexpressions;
        this.linkOffset = linkOffset;
        this.linkTargets = linkTargets;
        this.reachedOffset = reachedOffset;
        this.recaptured = recaptured;
        this.shared = shared;
        this.state = state;
        this.unitPins = unitPins;
        this.valueOffset = valueOffset;
        held = heldSubexpressions.Count + recaptured.Count + unitPins.Count == 0 ? state : Expression.Convert(Expression.ArrayIndex(state, Expression.Constant(DirectEvaluator.RecordSlot)), typeof(object[]));
    }

    /// <summary>
    /// Instantiates a rewriter which settles the links of a body another has rewritten, beside any other doing so, finding each read nothing announces in the slot that one gave it, and knowing nothing of the arms of its branches
    /// </summary>
    FixedSubexpressionRewriter(FixedSubexpressionRewriter rewritten)
    {
        deferredGroups = rewritten.deferredGroups;
        fixedSubexpressions = [.. rewritten.fixedSubexpressions];
        held = rewritten.held;
        heldSubexpressions = rewritten.heldSubexpressions;
        linkOffset = rewritten.linkOffset;
        linkTargets = rewritten.linkTargets;
        OwnEqualReads = rewritten.OwnEqualReads;
        reachedOffset = rewritten.reachedOffset;
        recaptured = rewritten.recaptured;
        remakeSlots = rewritten.remakeSlots;
        settling = true;
        shared = rewritten.shared;
        state = rewritten.state;
        unitPins = rewritten.unitPins;
        valueOffset = rewritten.valueOffset;
        waitingSlot = rewritten.waitingSlot;
    }

    readonly int armCount;
    readonly int armOffset;
    /// <summary>
    /// The held slots of the record made again when the contents of something they were made from announce a change, and the slot keeping what they replaced until it is disposed of
    /// </summary>
    readonly int[] remakeSlots;
    readonly int waitingSlot;
    /// <summary>
    /// The arms of branches the expression being visited lies in, from the outermost
    /// </summary>
    readonly List<int> armPath = [];
    /// <summary>
    /// Each place a slot of the record is read: where the slot begins, how many slots it takes, and the arms of branches the place lies in
    /// </summary>
    readonly List<(int Slot, int Span, int[] Path)> armPositions = [];
    /// <summary>
    /// What each mark of an arm wraps, and the arms it marks, so that marks no slot needs can be taken out once every place a slot is read is known
    /// </summary>
    readonly Dictionary<Expression, (Expression Inner, int[] Arms)> armWrappers = new(ReferenceEqualityComparer.Instance);
    int nextArm;
    /// <summary>
    /// Each place a shared subexpression is read: which one, and the arms of branches the place lies in
    /// </summary>
    readonly List<(int Part, int[] Path)> partPositions = [];
    /// <summary>
    /// Each place a value nothing announces which the lambda reads outside its parameter is read: which of the lambda's own pinned values it is, and the arms of branches the place lies in
    /// </summary>
    readonly List<(int Pin, int[] Path)> pinPositions = [];
    bool settling;
    readonly IReadOnlyList<Expression> deferredGroups;
    readonly List<Expression> fixedSubexpressions = [];
    /// <summary>
    /// What the held slots are read from and written to: the record the state names in <see cref="DirectEvaluator.RecordSlot"/>, which is the state itself for a single observation and a unit's record for an element listener
    /// </summary>
    readonly Expression held;
    readonly IReadOnlyList<(Expression Expression, bool Disposed)> heldSubexpressions;
    readonly int linkOffset;
    readonly IReadOnlyList<Expression> linkTargets;
    readonly int reachedOffset;
    readonly IReadOnlyList<MemberExpression> recaptured;
    readonly IReadOnlyList<SharedSubexpression> shared;
    readonly ParameterExpression state;
    /// <summary>
    /// The values nothing announces which the lambda reads through its parameter, each pinned in the record after the held slots, so that each unit of an element listener pins its own
    /// </summary>
    readonly IReadOnlyList<MemberExpression> unitPins;
    readonly int valueOffset;
    int tries;
    Expression? wrapping;

    internal List<Expression> FixedSubexpressions =>
        fixedSubexpressions;

    /// <summary>
    /// The slots holding reads equal to each of the lambda's own reads nothing announces, made by the subexpressions it shares, for whoever lays those out to fill
    /// </summary>
    internal SharedSubexpression.OwnEqualReads OwnEqualReads { get; } = new();

    int GroupOf(Expression node)
    {
        for (int i = 0, ii = deferredGroups.Count; i < ii; ++i)
            if (ReferenceEquals(deferredGroups[i], node))
                return i;
        return -1;
    }

    static bool HasParameterByReference(MethodInfo method)
    {
        foreach (var parameter in method.GetParameters())
            if (parameter.ParameterType.IsByRef)
                return true;
        return false;
    }

    int HeldOf(Expression node)
    {
        for (int i = 0, ii = heldSubexpressions.Count; i < ii; ++i)
            if (ExpressionEqualityComparer.Default.Equals(heldSubexpressions[i].Expression, node))
                return i;
        return -1;
    }

    /// <summary>
    /// Yields, where an expression unboxes a structure which could be disposed of from where the evaluation holds it, that very box
    /// </summary>
    static Expression? BoxOf(Expression expression) =>
        expression switch
        {
            MethodCallExpression read when read.Method == unwrapMethod || SharedSubexpression.IsRead(read) => read,
            UnaryExpression { NodeType: ExpressionType.Convert, Method: null } conversion when MadeInstance.CouldBeStructure(conversion.Type) && MadeInstance.CouldBeStructure(conversion.Operand.Type) && (conversion.Operand.Type == typeof(object) || conversion.Operand.Type.IsValueType && Nullable.GetUnderlyingType(conversion.Operand.Type) is null) => BoxOf(conversion.Operand),
            _ => null
        };

    /// <summary>
    /// Determines whether an operand passed by reference names a place the call could write to, which is then passed as it is
    /// </summary>
    static bool IsPlace(ParameterInfo parameter, Expression operand) =>
        parameter.ParameterType.IsByRef && operand is ParameterExpression or MemberExpression or IndexExpression or BinaryExpression { NodeType: ExpressionType.ArrayIndex };

    /// <summary>
    /// Yields the value of a subexpression to be held and disposed of, boxed, which is, where the subexpression is a call which handed back a structure it was given, the box the evaluation holds that structure by
    /// </summary>
    /// <remarks>
    /// What the call is given is put in variables ahead of it, but a place is passed as it is, so whatever is given after one is put in its variable as it is passed, which keeps the order the call has it evaluated in
    /// </remarks>
    static Expression HandingBack(Expression resolved)
    {
        if (resolved is not MethodCallExpression call || !MadeInstance.CouldHandBack(call))
            return Expression.Convert(resolved, typeof(object));
        var variables = new List<ParameterExpression>();
        var statements = new List<Expression>();
        var boxes = new List<ParameterExpression>();
        var followsPlace = false;
        Expression pass(Expression operand)
        {
            var box = BoxOf(operand);
            var variable = Expression.Variable(box is null ? operand.Type : typeof(object));
            variables.Add(variable);
            var assigning = Expression.Assign(variable, box ?? operand);
            if (!followsPlace)
                statements.Add(assigning);
            if (box is not null || !operand.Type.IsValueType && MadeInstance.CouldBeStructure(operand.Type))
                boxes.Add(variable);
            var passed = followsPlace ? (Expression)assigning : variable;
            return variable.Type == operand.Type ? passed : Expression.Convert(passed, operand.Type);
        }
        var parameters = call.Method.GetParameters();
        var target = call.Object is { } instance ? pass(instance) : null;
        var arguments = new Expression[parameters.Length];
        for (var i = 0; i < arguments.Length; ++i)
        {
            var argument = call.Arguments[i];
            if (IsPlace(parameters[i], argument))
            {
                followsPlace = true;
                arguments[i] = argument;
            }
            else
                arguments[i] = pass(argument);
        }
        if (boxes.Count == 0)
            return Expression.Convert(resolved, typeof(object));
        Expression made = Expression.Convert(call.Update(target, arguments), typeof(object));
        foreach (var box in boxes)
            made = Expression.Call(handedBackMethod, made, box.Type == typeof(object) ? box : Expression.Convert(box, typeof(object)));
        statements.Add(made);
        return Expression.Block(typeof(object), variables, statements);
    }

    /// <summary>
    /// Yields a construction with an initializer which evaluates every value it assigns once it has constructed the object and before it assigns any, as the graph does, keeping the object in the variable specified meanwhile, so that where a value throws the object can be kept to be disposed of
    /// </summary>
    static BlockExpression KeptUntilAssigned(MemberInitExpression node, ParameterExpression unassigned)
    {
        var constructed = Expression.Variable(node.Type);
        var variables = new List<ParameterExpression> { constructed };
        var statements = new List<Expression> { Expression.Assign(constructed, node.NewExpression), Expression.Assign(unassigned, constructed) };
        var assignments = new List<Expression>();
        foreach (var binding in node.Bindings)
        {
            var assigned = ((MemberAssignment)binding).Expression;
            var value = Expression.Variable(assigned.Type);
            variables.Add(value);
            statements.Add(Expression.Assign(value, assigned));
            assignments.Add(Expression.Assign(Expression.MakeMemberAccess(constructed, binding.Member), value));
        }
        return Expression.Block(node.Type, variables, [.. statements, Expression.Assign(unassigned, Expression.Constant(null, typeof(object))), .. assignments, constructed]);
    }

    /// <summary>
    /// Yields the value of a subexpression the graph produces once and then holds, resolving it into a slot the first time an evaluation reads it and reading that slot on every evaluation after; a slot the contents of something it was made from make again, once marked, is made again where an evaluation next reaches it and judged against the value it holds by <see cref="DirectRemake.Judge"/>
    /// </summary>
    /// <remarks>
    /// Resolution waits for the first read rather than happening when the observation is constructed, so that a held subexpression sitting in a branch which is not taken is not evaluated at all, which is where the graph's node for it would first be evaluated. A fault is put in the slot and thrown again on every later read, so that what is behind the slot happens exactly once whether it returned or threw, which is also what the graph's node does with a fault it has no reason to re-evaluate. A slot which can be made again is made first and made again by the same code, so that the subexpression is compiled once
    /// </remarks>
    Expression Hold(int slot, Expression resolved, Type type)
    {
        NoteArmPosition(slot + 1, 1);
        ++tries;
        var index = Expression.Constant(slot + 1);
        var fault = Expression.Parameter(typeof(Exception), "fault");
        var isDisposed = heldSubexpressions[slot].Disposed;
        var unassigned = isDisposed && resolved is MemberInitExpression ? Expression.Variable(typeof(object), "unassigned") : null;
        if (unassigned is not null)
            resolved = KeptUntilAssigned((MemberInitExpression)resolved, unassigned);
        Expression left = unassigned is null ? Expression.Constant(null, typeof(object)) : unassigned;
        var making = isDisposed ? HandingBack(resolved) : Expression.Convert(resolved, typeof(object));
        if (Array.IndexOf(remakeSlots, slot + 1) >= 0)
        {
            var was = Expression.Variable(typeof(object), "was");
            var made = Expression.Variable(typeof(object), "made");
            var remaking = Expression.Block
            (
                typeof(object),
                Expression.Assign(made, Expression.TryCatch(making, Expression.Catch(fault, Expression.Block(typeof(object), Expression.Call(makeFaultedMethod, held, index, was, fault, left, Expression.Constant(waitingSlot)), Expression.Rethrow(typeof(object)))))),
                Expression.Call(isDisposed ? judgeDisposedMethod : judgeMethod, held, index, was, made, Expression.Constant(FastEqualityComparer.Get(type)), Expression.Constant(waitingSlot))
            );
            return Expression.Convert(Expression.Call(unwrapMethod, Expression.Block
            (
                typeof(object),
                unassigned is null ? [was, made] : [was, made, unassigned],
                Expression.Assign(was, Expression.ArrayIndex(held, index)),
                Expression.Condition(Expression.OrElse(Expression.ReferenceEqual(was, unresolved), Expression.TypeIs(was, typeof(DirectRemake))), remaking, was, typeof(object))
            )), type);
        }
        var resolving = Expression.TryCatch
        (
            Expression.Assign(Expression.ArrayAccess(held, index), isDisposed ? Expression.Call(holdMethod, making) : making),
            Expression.Catch(fault, Expression.Block(typeof(object), Expression.Assign(Expression.ArrayAccess(held, index), unassigned is null ? Expression.Call(slotFaultOfMethod, fault) : Expression.Call(faultLeavingMethod, fault, left)), Expression.Rethrow(typeof(object))))
        );
        return Expression.Convert(Expression.Call(unwrapMethod, Expression.Condition(Expression.ReferenceEqual(Expression.ArrayIndex(held, index), unresolved), unassigned is null ? resolving : Expression.Block(typeof(object), [unassigned], resolving), Expression.ArrayIndex(held, index), typeof(object))), type);
    }

    /// <summary>
    /// Yields a read held for as long as what it is read through is the same object, which keeps that object in the slot after the read's own and reads again whenever an evaluation reaches it through another
    /// </summary>
    /// <remarks>
    /// The slots follow those of the held subexpressions, two to a read, both starting unresolved, which no object an evaluation reaches can be. A fault is kept as a held subexpression's is, and thrown again for as long as the read is reached through the object it was thrown reading
    /// </remarks>
    Expression Recapture(int read, MemberExpression memberExpression)
    {
        NoteArmPosition(heldSubexpressions.Count + 2 * read + 1, 2);
        ++tries;
        var valueIndex = Expression.Constant(heldSubexpressions.Count + 2 * read + 1);
        var targetIndex = Expression.Constant(heldSubexpressions.Count + 2 * read + 2);
        var target = Expression.Variable(memberExpression.Expression!.Type, "target");
        var fault = Expression.Parameter(typeof(Exception), "fault");
        var reading = Expression.Block
        (
            typeof(void),
            Expression.Assign(Expression.ArrayAccess(held, targetIndex), Expression.Convert(target, typeof(object))),
            Expression.TryCatch
            (
                Expression.Block(typeof(void), Expression.Assign(Expression.ArrayAccess(held, valueIndex), Expression.Convert(memberExpression.Update(target), typeof(object)))),
                Expression.Catch(fault, Expression.Block(typeof(void), Expression.Assign(Expression.ArrayAccess(held, valueIndex), Expression.Call(slotFaultOfMethod, fault)), Expression.Rethrow()))
            )
        );
        return Expression.Block
        (
            memberExpression.Type,
            [target],
            Expression.Assign(target, Visit(memberExpression.Expression)!),
            Expression.IfThen(Expression.OrElse(Expression.ReferenceEqual(Expression.ArrayIndex(held, valueIndex), unresolved), Expression.ReferenceNotEqual(Expression.ArrayIndex(held, targetIndex), Expression.Convert(target, typeof(object)))), reading),
            Expression.Convert(Expression.Call(unwrapMethod, Expression.ArrayIndex(held, valueIndex)), memberExpression.Type)
        );
    }

    int RecapturedOf(MemberExpression memberExpression)
    {
        for (int i = 0, ii = recaptured.Count; i < ii; ++i)
            if (ExpressionEqualityComparer.Default.Equals(recaptured[i], memberExpression))
                return i;
        return -1;
    }

    /// <summary>
    /// Yields a call to a property's get method as the read of that property the analyzer rewrote it into, so that a recaptured read is found however the caller wrote it
    /// </summary>
    static MemberExpression? AsRead(Expression node) =>
        node switch
        {
            MemberExpression memberExpression => memberExpression,
            MethodCallExpression { Object: { } target, Arguments.Count: 0 } methodCallExpression when ExpressionObserverOptions.PropertyGetMethodToProperty.GetOrAdd(methodCallExpression.Method, ExpressionObserverOptions.GetPropertyFromGetMethod) is { } property => Expression.MakeMemberAccess(target, property),
            _ => null
        };

    /// <summary>
    /// Whether a property read on an instance of a type is made on the instance itself rather than on a copy of it, which primitives are exempt from because nothing can change them
    /// </summary>
    static bool IsReadInPlace(Type type) =>
        type.IsValueType && Type.GetTypeCode(type) == TypeCode.Object;

    static bool IsAssignmentIn(ReadOnlyCollection<Expression> expressions, Expression node)
    {
        for (int i = 0, ii = expressions.Count - 1; i < ii; ++i)
            if (ReferenceEquals(expressions[i], node))
                return true;
        return false;
    }

    int LinkOf(Expression node)
    {
        for (int i = 0, ii = linkTargets.Count; i < ii; ++i)
            if (ReferenceEquals(linkTargets[i], node))
                return i;
        return -1;
    }

    /// <summary>
    /// Yields the value of a target the observation must follow, recording it in the state the observation reads once the evaluation has returned, which is how the fast path learns which object a chain now reaches
    /// </summary>
    BlockExpression Record(int link, Expression target)
    {
        var held = Expression.Variable(target.Type);
        return Expression.Block(target.Type, [held], Expression.Assign(held, target), Expression.Assign(LinkAccess(link), Expression.Convert(held, typeof(object))), held);
    }

    IndexExpression LinkAccess(int link) =>
        Expression.ArrayAccess(state, Expression.Constant(linkOffset + link));

    BinaryExpression LinkRead(int link) =>
        Expression.ArrayIndex(state, Expression.Constant(linkOffset + link));

    /// <summary>
    /// Yields the recording of a deferred group as reached by the evaluation being made, which whoever evaluates clears before each evaluation where it tells by it what the evaluation read
    /// </summary>
    ConditionalExpression MarkReached(int group)
    {
        var index = Expression.Constant(reachedOffset + group);
        return Expression.IfThen(Expression.ReferenceEqual(Expression.ArrayIndex(state, index), Expression.Constant(null, typeof(object))), Expression.Assign(Expression.ArrayAccess(state, index), unresolved));
    }

    /// <summary>
    /// Yields what settles every link an evaluation did not reach, each evaluated as the graph's node for its target evaluates, by itself, where its deferred group, if it has one, has been reached, so that a link stays on what its target reaches now while an operand evaluated before it faults or while the operand it is in is not taken
    /// </summary>
    /// <remarks>
    /// A link an evaluation did not reach holds <see cref="DirectObservableExpression.Unresolved"/>. A target which reads a let's variable reads the argument assigned to it instead, which is what the graph builds the let's body over. A target which faults leaves its link unresolved, for the observation to put back what it is attached to, since the graph's node keeps the subscription it had when what it reads through faults
    /// It is built when it is asked for, since few lambdas need it, by a rewriter of its own each time, so that threads can ask at once, and what is kept until then is a copy of this one without what it noted of the arms of branches. Where the lambda has a let it is built here instead, because an argument read in place of its variable can be a read nothing announces which the evaluation does not make by itself, whose slot has to be known before the state is laid out; without one every link is a part of the body this has rewritten already, whose reads all have their slots
    /// </remarks>
    internal Func<Expression> Settling(Expression body, int[] linkGroups)
    {
        var arguments = new Dictionary<ParameterExpression, Expression>();
        new LetArguments(arguments).Visit(body);
        if (arguments.Count == 0)
        {
            var rewritten = new FixedSubexpressionRewriter(this);
            return () => new FixedSubexpressionRewriter(rewritten).SettleLinks(arguments, linkGroups);
        }
        settling = true;
        try
        {
            var settle = SettleLinks(arguments, linkGroups);
            return () => settle;
        }
        finally
        {
            settling = false;
        }
    }

    Expression SettleLinks(Dictionary<ParameterExpression, Expression> arguments, int[] linkGroups)
    {
        var substitution = new LetSubstitution(arguments);
        var settling = new List<Expression>();
        for (var i = linkTargets.Count - 1; i >= 0; --i)
        {
            var group = linkGroups[i];
            if (group < 0)
                continue;
            var target = linkTargets[i] is BinaryExpression { NodeType: ExpressionType.Assign } assignment ? assignment.Right : linkTargets[i];
            var isolated = substitution.Visit(target)!;
            var settle = ReferenceEquals(isolated, linkTargets[i]) ? Visit(isolated)! : Record(i, Visit(isolated)!);
            Expression unreached = Expression.ReferenceEqual(LinkRead(i), unresolved);
            if (group > 0)
                unreached = Expression.AndAlso(unreached, Expression.ReferenceNotEqual(Expression.ArrayIndex(state, Expression.Constant(reachedOffset + group - 1)), Expression.Constant(null, typeof(object))));
            var fault = Expression.Parameter(typeof(Exception), "fault");
            settling.Add(Expression.IfThen(unreached, Expression.TryCatch(Expression.Block(typeof(void), settle), Expression.Catch(fault, Expression.Block(typeof(void), Expression.Call(oweMethod, fault))))));
        }
        settling.Add(Expression.Constant(null, typeof(object)));
        return Expression.Block(typeof(object), settling);
    }

    /// <summary>
    /// Yields how many arms of branches an expression has, which is how many marks of arms its evaluation can make
    /// </summary>
    internal static int ArmsIn(Expression body)
    {
        var counter = new ArmCounter();
        counter.Visit(body);
        return counter.Count;
    }

    /// <summary>
    /// Determines whether an expression reads anything nothing announces or anything shared, which an element listener's unit may let go of where it lies in a branch
    /// </summary>
    internal static bool ReadsFixedOrShared(Expression body) =>
        new FixedReadFinder().Finds(body);

    bool MarksArms =>
        armCount > 0 && !settling;

    int NextArm() =>
        nextArm < armCount ? nextArm++ : -1;

    void NoteArmPosition(int slot, int span)
    {
        if (MarksArms)
            armPositions.Add((slot, span, [.. armPath]));
    }

    BinaryExpression MarkArm(int arm, object mark) =>
        Expression.Assign(Expression.ArrayAccess(state, Expression.Constant(armOffset + arm)), Expression.Constant(mark, typeof(object)));

    /// <summary>
    /// Yields the evaluation of what a branch decides by, followed, once it has returned, by marking each of the branch's arms as decided, which entering one of them overwrites
    /// </summary>
    Expression DecideArms(Expression operand, int[] arms)
    {
        var visited = Visit(operand)!;
        var statements = new List<Expression>();
        BlockExpression decided;
        if (visited.Type == typeof(void))
        {
            statements.Add(visited);
            foreach (var arm in arms)
                statements.Add(MarkArm(arm, DirectEvaluator.ArmDecided));
            decided = Expression.Block(typeof(void), statements);
        }
        else
        {
            var value = Expression.Variable(visited.Type);
            statements.Add(Expression.Assign(value, visited));
            foreach (var arm in arms)
                statements.Add(MarkArm(arm, DirectEvaluator.ArmDecided));
            statements.Add(value);
            decided = Expression.Block(visited.Type, [value], statements);
        }
        armWrappers[decided] = (visited, arms);
        return decided;
    }

    /// <summary>
    /// Yields an arm of a branch, marked as entered as the evaluation enters it, every place a slot of the record is read inside it lying in it
    /// </summary>
    Expression EnterArm(Expression operand, int arm)
    {
        armPath.Add(arm);
        Expression visited;
        try
        {
            visited = Visit(operand)!;
        }
        finally
        {
            armPath.RemoveAt(armPath.Count - 1);
        }
        var entered = Expression.Block(visited.Type, MarkArm(arm, DirectEvaluator.ArmEntered), visited);
        armWrappers[entered] = (visited, [arm]);
        return entered;
    }

    /// <summary>
    /// Yields, of the places each of a set of things is read, the paths of arms of those read only inside branches, each path once, a thing read in some place outside every branch being kept for good and left out, and gathers the arms those paths name
    /// </summary>
    static (int Index, int[][] Paths)[] ReleasesOf(List<(int Index, int[] Path)> positions, HashSet<int> used)
    {
        var byIndex = new SortedDictionary<int, (List<int[]> Paths, bool Kept)>();
        foreach (var (index, path) in positions)
        {
            var entry = byIndex.TryGetValue(index, out var found) ? found : ([], false);
            if (path.Length == 0)
                entry.Kept = true;
            else if (!entry.Paths.Exists(one => one.AsSpan().SequenceEqual(path)))
                entry.Paths.Add(path);
            byIndex[index] = entry;
        }
        var releases = new List<(int Index, int[][] Paths)>();
        foreach (var (index, entry) in byIndex)
        {
            if (entry.Kept)
                continue;
            releases.Add((index, [.. entry.Paths]));
            foreach (var path in entry.Paths)
                used.UnionWith(path);
        }
        return [.. releases];
    }

    /// <summary>
    /// Takes the marks of the arms no slot of the record, pinned value or shared subexpression lies in out of the visited body, and yields with it the slots a unit lets go of once its evaluation decided against every branch they lie in, and likewise the lambda's own pinned values and its shared subexpressions an element listener's unit lets go of, each by its index; what is read in some place outside every branch is kept for good
    /// </summary>
    internal (Expression Body, (int Slot, int Span, int[][] Paths)[] Releases, (int Pin, int[][] Paths)[] PinReleases, (int Part, int[][] Paths)[] PartReleases) PlaceArmMarks(Expression body)
    {
        if (armCount == 0)
            return (body, [], [], []);
        var bySlot = new SortedDictionary<int, (int Span, List<int[]> Paths, bool Kept)>();
        foreach (var (slot, span, path) in armPositions)
        {
            var entry = bySlot.TryGetValue(slot, out var found) ? found : (span, [], false);
            if (path.Length == 0)
                entry.Kept = true;
            else if (!entry.Paths.Exists(one => one.AsSpan().SequenceEqual(path)))
                entry.Paths.Add(path);
            bySlot[slot] = entry;
        }
        var used = new HashSet<int>();
        var releases = new List<(int Slot, int Span, int[][] Paths)>();
        foreach (var (slot, entry) in bySlot)
        {
            if (entry.Kept)
                continue;
            releases.Add((slot, entry.Span, [.. entry.Paths]));
            foreach (var path in entry.Paths)
                used.UnionWith(path);
        }
        var pinReleases = ReleasesOf(pinPositions, used);
        var partReleases = ReleasesOf(partPositions, used);
        return (new ArmMarkRemover(armWrappers, used).Visit(body)!, [.. releases], pinReleases, partReleases);
    }

    protected override Expression VisitConditional(ConditionalExpression node)
    {
        if (!MarksArms)
            return base.VisitConditional(node);
        var whenTrue = NextArm();
        var whenFalse = NextArm();
        if (whenFalse < 0)
            return base.VisitConditional(node);
        return node.Update(DecideArms(node.Test, [whenTrue, whenFalse]), EnterArm(node.IfTrue, whenTrue), EnterArm(node.IfFalse, whenFalse));
    }

    Expression? Share(MethodCallExpression node)
    {
        for (int i = 0, ii = shared.Count; i < ii; ++i)
            if (shared[i].ReadFrom(state, node) is { } read)
            {
                if (MarksArms)
                    partPositions.Add((i, [.. armPath]));
                return read;
            }
        return null;
    }

    /// <summary>
    /// Yields a read nothing announces, made when an evaluation first reaches it and kept in its slot from then on, so that it is pinned at its first read rather than when the observation is built, and a read the lambda never reaches is never made; a fault is kept in the slot as a held subexpression's is, and thrown again at every later read
    /// </summary>
    /// <remarks>
    /// Equal reads share one slot, as the graph gives one node to an expression however many places name it, so that a read an evaluation first reaches after the value moved is not pinned apart from an equal one pinned before; a read equal to one a shared subexpression pins takes the value it holds, for the same reason. Whoever evaluates with a state that has the value already, as an element listener's base does, finds the slot resolved and reads it without the read. A field read from an object at hand is not guarded, since it throws only without dynamic code, where the static constructor of a structure which is the field's type or declares the field throws; that fault is not kept, and is thrown again at each evaluation
    /// </remarks>
    UnaryExpression Substitute(MemberExpression memberExpression)
    {
        var array = (Expression)state;
        Expression slot;
        Expression unresolvedTest;
        var unitPin = -1;
        for (int i = 0, ii = unitPins.Count; i < ii; ++i)
            if (ExpressionEqualityComparer.Default.Equals(unitPins[i], memberExpression))
            {
                unitPin = i;
                break;
            }
        if (unitPin >= 0)
        {
            array = held;
            NoteArmPosition(1 + heldSubexpressions.Count + 2 * recaptured.Count + unitPin, 1);
            slot = Expression.Constant(1 + heldSubexpressions.Count + 2 * recaptured.Count + unitPin);
            unresolvedTest = Expression.ReferenceEqual(Expression.ArrayIndex(array, slot), unresolved);
        }
        else
        {
            var pin = FixedIndexOf(memberExpression);
            if (MarksArms)
                pinPositions.Add((pin, [.. armPath]));
            slot = Expression.Constant(valueOffset + pin);
            unresolvedTest = Expression.ReferenceEqual(Expression.ArrayIndex(array, slot), unresolved);
            if (shared.Count > 0)
                unresolvedTest = Expression.AndAlso(unresolvedTest, Expression.Not(Expression.Call(Expression.Constant(OwnEqualReads), takeEqualReadMethod, state, Expression.Constant(pin), slot)));
        }
        Expression reading = Expression.Assign(Expression.ArrayAccess(array, slot), Expression.Convert(memberExpression, typeof(object)));
        if (memberExpression is not { Member: FieldInfo, Expression: ConstantExpression { Value: not null } })
        {
            ++tries;
            var fault = Expression.Parameter(typeof(Exception), "fault");
            reading = Expression.TryCatch(reading, Expression.Catch(fault, Expression.Block(typeof(object), Expression.Assign(Expression.ArrayAccess(array, slot), Expression.Call(slotFaultOfMethod, fault)), Expression.Rethrow(typeof(object)))));
        }
        return Expression.Convert(Expression.Call(unwrapMethod, Expression.Condition(unresolvedTest, reading, Expression.ArrayIndex(array, slot), typeof(object))), memberExpression.Type);
    }

    int FixedIndexOf(MemberExpression memberExpression)
    {
        var index = fixedSubexpressions.Count;
        for (var i = 0; i < index; ++i)
            if (ExpressionEqualityComparer.Default.Equals(fixedSubexpressions[i], memberExpression))
            {
                index = i;
                break;
            }
        if (index == fixedSubexpressions.Count)
            fixedSubexpressions.Add(memberExpression);
        return index;
    }

    /// <summary>
    /// Finds the reads nothing announces which a lambda makes through its parameter, each once however many places name it, as the rewriter reaches them, so that the record can be laid out before the lambda is rewritten; a read it finds which the rewriter does not reach leaves a slot unused, and none is missed, since the same test picks both
    /// </summary>
    internal static List<MemberExpression> UnitPinsOf(Expression body, ParameterExpression parameter)
    {
        var finder = new UnitPinFinder(parameter);
        finder.Visit(body);
        return finder.Found;
    }

    sealed class UnitPinFinder(ParameterExpression parameter) :
        StackGuardedExpressionVisitor
    {
        internal readonly List<MemberExpression> Found = [];

        static Expression? RootOf(Expression? expression) =>
            expression switch
            {
                MemberExpression memberExpression => RootOf(memberExpression.Expression),
                UnaryExpression { NodeType: ExpressionType.Convert or ExpressionType.ConvertChecked } unaryExpression => RootOf(unaryExpression.Operand),
                _ => expression
            };

        public override Expression? Visit(Expression? node)
        {
            switch (node)
            {
                case null:
                    return null;
                case UnaryExpression { NodeType: ExpressionType.Quote }:
                    return node;
                case MemberExpression memberExpression when DirectSubscriptionAnalyzer.IsFixed(memberExpression):
                    if (ReferenceEquals(RootOf(memberExpression), parameter) && !Found.Exists(found => ExpressionEqualityComparer.Default.Equals(found, memberExpression)))
                        Found.Add(memberExpression);
                    return node;
                default:
                    return base.Visit(node);
            }
        }
    }

    public override Expression? Visit(Expression? node)
    {
        if (node is null)
            return null;
        if (!ReferenceEquals(node, wrapping) && GroupOf(node) is var group && group >= 0)
        {
            var enclosing = wrapping;
            wrapping = node;
            var operand = Visit(node)!;
            wrapping = enclosing;
            return Expression.Block(operand.Type, MarkReached(group), operand);
        }
        var visited = node switch
        {
            MemberExpression or MethodCallExpression when recaptured.Count > 0 && AsRead(node) is { } read && RecapturedOf(read) is var recapturedRead && recapturedRead >= 0 => Recapture(recapturedRead, read),
            MemberExpression memberExpression when DirectSubscriptionAnalyzer.IsFixed(memberExpression) => Substitute(memberExpression),
            MethodCallExpression methodCallExpression when shared.Count > 0 && Share(methodCallExpression) is { } sharedRead => sharedRead,
            UnaryExpression { NodeType: ExpressionType.Quote } => node,
            _ => base.Visit(node)!
        };
        if (HeldOf(node) is var slot && slot >= 0)
            visited = Hold(slot, visited, node.Type);
        var link = LinkOf(node);
        return link < 0 ? visited : Record(link, visited);
    }

    protected override Expression VisitBinary(BinaryExpression node)
    {
        if (MarksArms && node.NodeType is ExpressionType.AndAlso or ExpressionType.OrElse or ExpressionType.Coalesce && NextArm() is var arm && arm >= 0)
            return node.Update(DecideArms(node.Left, [arm]), VisitAndConvert(node.Conversion, nameof(VisitBinary)), EnterArm(node.Right, arm));
        var tried = tries;
        var visited = base.VisitBinary(node);
        if (tries == tried || visited is not BinaryExpression { Method: { } method, NodeType: not (ExpressionType.AndAlso or ExpressionType.OrElse or ExpressionType.Coalesce) } binaryExpression || !HasParameterByReference(method))
            return visited;
        var left = Expression.Variable(binaryExpression.Left.Type);
        var right = Expression.Variable(binaryExpression.Right.Type);
        return Expression.Block(binaryExpression.Type, [left, right], Expression.Assign(left, binaryExpression.Left), Expression.Assign(right, binaryExpression.Right), binaryExpression.Update(left, binaryExpression.Conversion, right));
    }

    protected override Expression VisitBlock(BlockExpression node)
    {
        if (!DirectSubscriptionAnalyzer.IsLet(node))
            return base.VisitBlock(node);
        var expressions = node.Expressions;
        var body = expressions[^1];
        var containment = new Containment(linkTargets);
        if (linkTargets.Count > 0)
            containment.Visit(body);
        var variables = new List<ParameterExpression>(node.Variables);
        var rewritten = new List<Expression>();
        var restored = new List<(int Link, ParameterExpression Saved)>();
        for (int i = 0, ii = linkTargets.Count; i < ii; ++i)
            if (containment.Contained.Contains(i))
            {
                var saved = Expression.Variable(typeof(object));
                variables.Add(saved);
                restored.Add((i, saved));
                rewritten.Add(Expression.Assign(saved, LinkRead(i)));
            }
        for (int i = 0, ii = linkTargets.Count; i < ii; ++i)
            if (containment.Contained.Contains(i) || IsAssignmentIn(expressions, linkTargets[i]))
                rewritten.Add(Expression.Assign(LinkAccess(i), Expression.Constant(null, typeof(object))));
        for (int i = 0, ii = expressions.Count - 1; i < ii; ++i)
        {
            var assignment = (BinaryExpression)expressions[i];
            var assigned = assignment.Update(assignment.Left, null, Visit(assignment.Right)!);
            rewritten.Add(LinkOf(assignment) is var link && link >= 0 ? Record(link, assigned) : assigned);
        }
        for (int i = 0, ii = restored.Count; i < ii; ++i)
            rewritten.Add(Expression.Assign(LinkAccess(restored[i].Link), restored[i].Saved));
        rewritten.Add(Visit(body)!);
        return Expression.Block(node.Type, variables, rewritten);
    }

    protected override Expression VisitMember(MemberExpression node)
    {
        var tried = tries;
        var visited = base.VisitMember(node);
        if (tries == tried || visited is not MemberExpression { Member: PropertyInfo, Expression: { } instance } memberExpression || !IsReadInPlace(instance.Type))
            return visited;
        var copy = Expression.Variable(instance.Type);
        return Expression.Block(memberExpression.Type, [copy], Expression.Assign(copy, instance), memberExpression.Update(copy));
    }

    /// <summary>
    /// Rewrites a construction with an initializer, whose own construction is part of it rather than a value the evaluation reads, and so is never read from a slot, even where the lambda holds one equal to it
    /// </summary>
    protected override Expression VisitMemberInit(MemberInitExpression node) =>
        node.Update((NewExpression)VisitNew(node.NewExpression), Visit(node.Bindings, VisitMemberBinding));

    protected override Expression VisitTry(TryExpression node)
    {
        ++tries;
        if (!MarksArms || node.Handlers.Count == 0)
            return base.VisitTry(node);
        var arms = new int[node.Handlers.Count];
        for (var i = 0; i < arms.Length; ++i)
            if ((arms[i] = NextArm()) < 0)
                return base.VisitTry(node);
        var body = DecideArms(node.Body, arms);
        var handlers = new CatchBlock[arms.Length];
        for (var i = 0; i < arms.Length; ++i)
        {
            var handler = node.Handlers[i];
            handlers[i] = handler.Update(VisitAndConvert(handler.Variable, nameof(VisitTry)), Visit(handler.Filter), EnterArm(handler.Body, arms[i]));
        }
        return node.Update(body, handlers, Visit(node.Finally), Visit(node.Fault));
    }

    protected override Expression VisitUnary(UnaryExpression node)
    {
        var tried = tries;
        var visited = base.VisitUnary(node);
        if (!visited.Type.IsValueType && visited is UnaryExpression { NodeType: ExpressionType.Convert, Operand.Type.IsValueType: true } && BoxOf(visited) is { } box)
            return visited.Type == typeof(object) ? box : Expression.Convert(box, visited.Type);
        if (tries == tried || visited is not UnaryExpression { Method: { } method } unaryExpression || !HasParameterByReference(method))
            return visited;
        var operand = Expression.Variable(unaryExpression.Operand.Type);
        return Expression.Block(unaryExpression.Type, [operand], Expression.Assign(operand, unaryExpression.Operand), unaryExpression.Update(operand));
    }
}
