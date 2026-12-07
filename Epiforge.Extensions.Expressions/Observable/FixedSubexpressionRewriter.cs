namespace Epiforge.Extensions.Expressions.Observable;

/// <summary>
/// Replaces every closure field chain in a lambda with a read from the state of an observation of values resolved when it is constructed, so that a fast path evaluates the same frozen inputs the graph caches in its nodes rather than dereferencing the closure afresh every time
/// </summary>
/// <remarks>
/// Each operand whose evaluation the expression defers is also wrapped so that reaching it records the fact in that state, which the observation reads once the evaluation has returned, which is how the fast path learns to attach the subscriptions it planned for that operand. A property read on a value type other than a primitive, and an operator whose method takes its operands by reference, reads what contains a try from a temporary, whether the try is the expression's own or the one a held subexpression is resolved inside, because the compiler refuses to move such an operand into a temporary itself when one is evaluated after another
/// </remarks>
/// <remarks>
/// A let releases every link its body or its variables follow before it assigns its arguments and restores those of its body once they are assigned, so that an argument which faults leaves them released, which is what the graph's node does when it builds no body
/// </remarks>
sealed class FixedSubexpressionRewriter :
    ExpressionVisitor
{
    sealed class Containment(IReadOnlyList<Expression> candidates) :
        ExpressionVisitor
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
        ExpressionVisitor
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
        ExpressionVisitor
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

    static readonly ConstructorInfo slotFaultConstructor = typeof(DirectSlotFault).GetConstructor([typeof(Exception)])!;
    static readonly MethodInfo unwrapMethod = typeof(DirectObservableExpression).GetMethod(nameof(DirectObservableExpression.Unwrap), BindingFlags.NonPublic | BindingFlags.Static)!;
    static readonly ConstantExpression unresolved = Expression.Constant(DirectObservableExpression.Unresolved, typeof(object));

    /// <summary>
    /// Instantiates a rewriter over the state of an observation, whose held slots begin it and whose links, marks of deferred groups reached and resolved values begin where specified
    /// </summary>
    internal FixedSubexpressionRewriter(ParameterExpression state, int linkOffset, int reachedOffset, int valueOffset, IReadOnlyList<Expression> deferredGroups, IReadOnlyList<Expression> linkTargets, IReadOnlyList<(Expression Expression, bool Disposed)> heldSubexpressions, IReadOnlyList<MemberExpression> recaptured, IReadOnlyList<SharedSubexpression> shared)
    {
        this.deferredGroups = deferredGroups;
        this.heldSubexpressions = heldSubexpressions;
        this.linkOffset = linkOffset;
        this.linkTargets = linkTargets;
        this.reachedOffset = reachedOffset;
        this.recaptured = recaptured;
        this.shared = shared;
        this.state = state;
        this.valueOffset = valueOffset;
    }

    readonly IReadOnlyList<Expression> deferredGroups;
    readonly List<Expression> fixedSubexpressions = [];
    readonly IReadOnlyList<(Expression Expression, bool Disposed)> heldSubexpressions;
    readonly int linkOffset;
    readonly IReadOnlyList<Expression> linkTargets;
    readonly int reachedOffset;
    readonly IReadOnlyList<MemberExpression> recaptured;
    readonly IReadOnlyList<SharedSubexpression> shared;
    readonly ParameterExpression state;
    readonly int valueOffset;
    int tries;
    Expression? wrapping;

    internal List<Expression> FixedSubexpressions =>
        fixedSubexpressions;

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
    /// Yields the value of a subexpression the graph produces once and then holds, resolving it into a slot the first time an evaluation reads it and reading that slot on every evaluation after
    /// </summary>
    /// <remarks>
    /// Resolution waits for the first read rather than happening when the observation is constructed, so that a held subexpression sitting in a branch which is not taken is not evaluated at all, which is where the graph's node for it would first be evaluated. A fault is put in the slot and thrown again on every later read, so that what is behind the slot happens exactly once whether it returned or threw, which is also what the graph's node does with a fault it has no reason to re-evaluate
    /// </remarks>
    Expression Hold(int slot, Expression resolved, Type type)
    {
        ++tries;
        var index = Expression.Constant(slot);
        var fault = Expression.Parameter(typeof(Exception), "fault");
        var resolving = Expression.TryCatch
        (
            Expression.Assign(Expression.ArrayAccess(state, index), Expression.Convert(resolved, typeof(object))),
            Expression.Catch(fault, Expression.Block(typeof(object), Expression.Assign(Expression.ArrayAccess(state, index), Expression.New(slotFaultConstructor, fault)), Expression.Rethrow(typeof(object))))
        );
        return Expression.Convert(Expression.Call(unwrapMethod, Expression.Condition(Expression.ReferenceEqual(Expression.ArrayIndex(state, index), unresolved), resolving, Expression.ArrayIndex(state, index), typeof(object))), type);
    }

    /// <summary>
    /// Yields a read held for as long as what it is read through is the same object, which keeps that object in the slot after the read's own and reads again whenever an evaluation reaches it through another
    /// </summary>
    /// <remarks>
    /// The slots follow those of the held subexpressions, two to a read, both starting unresolved, which no object an evaluation reaches can be. A fault is kept as a held subexpression's is, and thrown again for as long as the read is reached through the object it was thrown reading
    /// </remarks>
    Expression Recapture(int read, MemberExpression memberExpression)
    {
        ++tries;
        var valueIndex = Expression.Constant(heldSubexpressions.Count + 2 * read);
        var targetIndex = Expression.Constant(heldSubexpressions.Count + 2 * read + 1);
        var target = Expression.Variable(memberExpression.Expression!.Type, "target");
        var fault = Expression.Parameter(typeof(Exception), "fault");
        var reading = Expression.Block
        (
            typeof(void),
            Expression.Assign(Expression.ArrayAccess(state, targetIndex), Expression.Convert(target, typeof(object))),
            Expression.TryCatch
            (
                Expression.Block(typeof(void), Expression.Assign(Expression.ArrayAccess(state, valueIndex), Expression.Convert(memberExpression.Update(target), typeof(object)))),
                Expression.Catch(fault, Expression.Block(typeof(void), Expression.Assign(Expression.ArrayAccess(state, valueIndex), Expression.New(slotFaultConstructor, fault)), Expression.Rethrow()))
            )
        );
        return Expression.Block
        (
            memberExpression.Type,
            [target],
            Expression.Assign(target, Visit(memberExpression.Expression)!),
            Expression.IfThen(Expression.OrElse(Expression.ReferenceEqual(Expression.ArrayIndex(state, valueIndex), unresolved), Expression.ReferenceNotEqual(Expression.ArrayIndex(state, targetIndex), Expression.Convert(target, typeof(object)))), reading),
            Expression.Convert(Expression.Call(unwrapMethod, Expression.ArrayIndex(state, valueIndex)), memberExpression.Type)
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
    /// Yields the recording of a deferred group as reached, which is written the first time an evaluation reaches the group and only read from then on, since a group reached is never forgotten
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
    /// </remarks>
    internal Expression Settle(Expression body, int[] linkGroups)
    {
        var arguments = new Dictionary<ParameterExpression, Expression>();
        new LetArguments(arguments).Visit(body);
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
            settling.Add(Expression.IfThen(unreached, Expression.TryCatch(Expression.Block(typeof(void), settle), Expression.Catch(typeof(Exception), Expression.Empty()))));
        }
        settling.Add(Expression.Constant(null, typeof(object)));
        return Expression.Block(typeof(object), settling);
    }

    Expression? Share(MethodCallExpression node)
    {
        for (int i = 0, ii = shared.Count; i < ii; ++i)
            if (shared[i].ReadFrom(state, node) is { } read)
                return read;
        return null;
    }

    UnaryExpression Substitute(MemberExpression memberExpression)
    {
        var index = fixedSubexpressions.Count;
        for (var i = 0; i < index; ++i)
            if (ReferenceEquals(fixedSubexpressions[i], memberExpression))
            {
                index = i;
                break;
            }
        if (index == fixedSubexpressions.Count)
            fixedSubexpressions.Add(memberExpression);
        return Expression.Convert(Expression.ArrayIndex(state, Expression.Constant(valueOffset + index)), memberExpression.Type);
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

    protected override Expression VisitTry(TryExpression node)
    {
        ++tries;
        return base.VisitTry(node);
    }

    protected override Expression VisitUnary(UnaryExpression node)
    {
        var tried = tries;
        var visited = base.VisitUnary(node);
        if (tries == tried || visited is not UnaryExpression { Method: { } method } unaryExpression || !HasParameterByReference(method))
            return visited;
        var operand = Expression.Variable(unaryExpression.Operand.Type);
        return Expression.Block(unaryExpression.Type, [operand], Expression.Assign(operand, unaryExpression.Operand), unaryExpression.Update(operand));
    }
}
