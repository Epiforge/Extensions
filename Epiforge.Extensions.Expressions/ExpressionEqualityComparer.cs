namespace Epiforge.Extensions.Expressions;

/// <summary>
/// Defines methods to support the comparison of expression trees for equality
/// </summary>
public sealed class ExpressionEqualityComparer :
    IEqualityComparer<Expression>
{
    sealed class Diagram
    {
        internal Diagram(IReadOnlyList<object?> elements)
        {
            Elements = elements;
            var hashCode = new System.HashCode();
            for (int i = 0, ii = elements.Count; i < ii; ++i)
                hashCode.Add(elements[i]);
            HashCode = hashCode.ToHashCode();
        }

        internal readonly IReadOnlyList<object?> Elements;
        internal readonly int HashCode;
    }

    /// <summary>
    /// What is kept of an expression tree: its structural hash, composed from the hashes kept of its subtrees, and its diagram, generated only once the tree is compared with another tree whose hash is the same
    /// </summary>
    /// <remarks>
    /// The hash takes in everything the diagram takes in except where a parameter or a label stands, which the diagram records by its place among those of the tree being diagrammed and so differs between a subtree diagrammed alone and the same subtree within its parent; a parameter contributes only what every node contributes, and a label its name and type. Trees with equal diagrams therefore have equal hashes, and a hash is the same whether a subtree is hashed alone or within its parent, which is what lets a parent's hash be composed from those already kept of its children
    /// </remarks>
    sealed class Shape(int hashCode)
    {
        Diagram? diagram;

        internal readonly int HashCode = hashCode;

        internal Diagram GetDiagram(Expression expression) =>
            diagram ??= new Diagram(ExpressionDiagramGenerator.GenerateDiagram(expression));
    }

    static readonly ConditionalWeakTable<Expression, Shape> cachedShapes = [];

    static void AddHash(ref System.HashCode hashCode, Expression? expression) =>
        hashCode.Add(expression switch
        {
            null => 0,
            ConstantExpression or ParameterExpression => ComposeHash(expression),
            _ => GetShape(expression).HashCode
        });

    static void AddHash(ref System.HashCode hashCode, IReadOnlyList<Expression> expressions)
    {
        var count = expressions.Count;
        hashCode.Add(count);
        for (var i = 0; i < count; ++i)
            AddHash(ref hashCode, expressions[i]);
    }

    /// <summary>
    /// Adds what bindings record to a hash, those nested within others after every one of those others rather than within them, so that how deeply they are nested takes nothing from the thread's stack
    /// </summary>
    static void AddHash(ref System.HashCode hashCode, IReadOnlyList<MemberBinding> bindings)
    {
        List<IReadOnlyList<MemberBinding>>? nested = null;
        for (var i = -1; i < (nested?.Count ?? 0); ++i)
        {
            var added = i < 0 ? bindings : nested![i];
            hashCode.Add(added.Count);
            foreach (var binding in added)
            {
                hashCode.Add(binding.BindingType);
                hashCode.Add(binding.Member);
                switch (binding)
                {
                    case MemberAssignment memberAssignment:
                        AddHash(ref hashCode, memberAssignment.Expression);
                        break;
                    case MemberListBinding memberListBinding:
                        AddHash(ref hashCode, memberListBinding.Initializers);
                        break;
                    case MemberMemberBinding memberMemberBinding:
                        (nested ??= []).Add(memberMemberBinding.Bindings);
                        break;
                }
            }
        }
    }

    static void AddHash(ref System.HashCode hashCode, IReadOnlyList<ElementInit> initializers)
    {
        hashCode.Add(initializers.Count);
        foreach (var initializer in initializers)
        {
            hashCode.Add(initializer.AddMethod);
            AddHash(ref hashCode, initializer.Arguments);
        }
    }

    /// <summary>
    /// Composes the structural hash of an expression tree from what it records of its root and the hashes of its subtrees
    /// </summary>
    [SuppressMessage("Maintainability", "CA1502: Avoid excessive complexity")]
    [SuppressMessage("Code Analysis", "CA1506: Avoid excessive class coupling")]
    static int ComposeHash(Expression node)
    {
        var hashCode = new System.HashCode();
        hashCode.Add(node.CanReduce);
        hashCode.Add(node.NodeType);
        hashCode.Add(ExpressionDiagramGenerator.TypeOf(node));
        switch (node)
        {
            case BinaryExpression binary:
                hashCode.Add(binary.IsLifted);
                hashCode.Add(binary.IsLiftedToNull);
                hashCode.Add(binary.Method);
                AddHash(ref hashCode, binary.Left);
                AddHash(ref hashCode, binary.Right);
                AddHash(ref hashCode, binary.Conversion);
                break;
            case BlockExpression block:
                AddHash(ref hashCode, block.Expressions);
                AddHash(ref hashCode, block.Variables);
                break;
            case ConditionalExpression conditional:
                AddHash(ref hashCode, conditional.Test);
                AddHash(ref hashCode, conditional.IfTrue);
                AddHash(ref hashCode, conditional.IfFalse);
                break;
            case ConstantExpression constant:
                hashCode.Add(constant.Value is not { } value ? 0 : ExpressionDiagramGenerator.IsConstantSubstitutedForArgument(constant) ? RuntimeHelpers.GetHashCode(value) : value.GetHashCode());
                break;
            case DebugInfoExpression debugInfo:
                hashCode.Add(debugInfo.Document.DocumentType);
                hashCode.Add(debugInfo.Document.FileName);
                hashCode.Add(debugInfo.Document.Language);
                hashCode.Add(debugInfo.Document.LanguageVendor);
                hashCode.Add(debugInfo.EndColumn);
                hashCode.Add(debugInfo.EndLine);
                hashCode.Add(debugInfo.IsClear);
                hashCode.Add(debugInfo.StartColumn);
                hashCode.Add(debugInfo.StartLine);
                break;
            case DefaultExpression or ParameterExpression:
                break;
            case DynamicExpression dynamic:
                hashCode.Add(dynamic.Binder);
                hashCode.Add(dynamic.DelegateType);
                AddHash(ref hashCode, dynamic.Arguments);
                break;
            case GotoExpression @goto:
                hashCode.Add(@goto.Kind);
                hashCode.Add(@goto.Target.Name);
                hashCode.Add(@goto.Target.Type);
                AddHash(ref hashCode, @goto.Value);
                break;
            case IndexExpression index:
                AddHash(ref hashCode, index.Object);
                hashCode.Add(index.Indexer);
                AddHash(ref hashCode, index.Arguments);
                break;
            case InvocationExpression invocation:
                AddHash(ref hashCode, invocation.Expression);
                AddHash(ref hashCode, invocation.Arguments);
                break;
            case LabelExpression label:
                hashCode.Add(label.Target.Name);
                hashCode.Add(label.Target.Type);
                AddHash(ref hashCode, label.DefaultValue);
                break;
            case LambdaExpression lambda:
                hashCode.Add(lambda.Name);
                hashCode.Add(lambda.ReturnType);
                hashCode.Add(lambda.TailCall);
                AddHash(ref hashCode, lambda.Body);
                AddHash(ref hashCode, lambda.Parameters);
                break;
            case ListInitExpression listInit:
                AddHash(ref hashCode, listInit.NewExpression);
                AddHash(ref hashCode, listInit.Initializers);
                break;
            case LoopExpression loop:
                hashCode.Add(loop.BreakLabel?.Name);
                hashCode.Add(loop.BreakLabel?.Type);
                hashCode.Add(loop.ContinueLabel?.Name);
                hashCode.Add(loop.ContinueLabel?.Type);
                AddHash(ref hashCode, loop.Body);
                break;
            case MemberExpression member:
                AddHash(ref hashCode, member.Expression);
                hashCode.Add(member.Member);
                break;
            case MemberInitExpression memberInit:
                AddHash(ref hashCode, memberInit.NewExpression);
                AddHash(ref hashCode, memberInit.Bindings);
                break;
            case MethodCallExpression methodCall:
                AddHash(ref hashCode, methodCall.Object);
                hashCode.Add(methodCall.Method);
                AddHash(ref hashCode, methodCall.Arguments);
                break;
            case NewArrayExpression newArray:
                AddHash(ref hashCode, newArray.Expressions);
                break;
            case NewExpression @new:
                hashCode.Add(@new.Constructor);
                AddHash(ref hashCode, @new.Arguments);
                hashCode.Add(@new.Members?.Count ?? 0);
                if (@new.Members is { } members)
                    foreach (var newMember in members)
                        hashCode.Add(newMember);
                break;
            case RuntimeVariablesExpression runtimeVariables:
                AddHash(ref hashCode, runtimeVariables.Variables);
                break;
            case SwitchExpression @switch:
                hashCode.Add(@switch.Comparison);
                AddHash(ref hashCode, @switch.SwitchValue);
                hashCode.Add(@switch.Cases.Count);
                foreach (var switchCase in @switch.Cases)
                {
                    AddHash(ref hashCode, switchCase.TestValues);
                    AddHash(ref hashCode, switchCase.Body);
                }
                AddHash(ref hashCode, @switch.DefaultBody);
                break;
            case TryExpression @try:
                AddHash(ref hashCode, @try.Body);
                hashCode.Add(@try.Handlers.Count);
                foreach (var handler in @try.Handlers)
                {
                    hashCode.Add(handler.Test);
                    AddHash(ref hashCode, handler.Filter);
                    AddHash(ref hashCode, handler.Variable);
                    AddHash(ref hashCode, handler.Body);
                }
                AddHash(ref hashCode, @try.Fault);
                AddHash(ref hashCode, @try.Finally);
                break;
            case TypeBinaryExpression typeBinary:
                AddHash(ref hashCode, typeBinary.Expression);
                hashCode.Add(typeBinary.TypeOperand);
                break;
            case UnaryExpression unary:
                hashCode.Add(unary.IsLifted);
                hashCode.Add(unary.IsLiftedToNull);
                hashCode.Add(unary.Method);
                AddHash(ref hashCode, unary.Operand);
                break;
            default:
                hashCode.Add(node);
                break;
        }
        return hashCode.ToHashCode();
    }

    static Shape GetShape(Expression expression)
    {
        if (cachedShapes.TryGetValue(expression, out var cachedShape))
            return cachedShape;
        if (!RuntimeHelpers.TryEnsureSufficientExecutionStack())
            KeepShapesWithin(expression);
        return KeepShape(expression);
    }

    static Shape KeepShape(Expression expression)
    {
        var shape = new Shape(ComposeHash(expression));
        Observable.OwedInterrupts.Leaf((expression, shape), static caching => cachedShapes.AddOrUpdate(caching.expression, caching.shape));
        return shape;
    }

    /// <summary>
    /// Keeps what is kept of every subtree of an expression tree, each after those within it, so that the hash of the tree can be composed where the thread's stack has no room left to compose it by recursion
    /// </summary>
    static void KeepShapesWithin(Expression expression)
    {
        var diagram = new List<object?>();
        var iterationState = new ExpressionDiagramGenerator.IterationState();
        var parts = new List<object?> { expression };
        var met = new HashSet<Expression>(ReferenceEqualityComparer.Instance);
        while (parts.Count > 0)
        {
            var last = parts.Count - 1;
            var part = parts[last];
            if (part is Expression node)
            {
                if (node is ConstantExpression or ParameterExpression || cachedShapes.TryGetValue(node, out _))
                {
                    parts.RemoveAt(last);
                    continue;
                }
                if (!met.Add(node))
                {
                    parts.RemoveAt(last);
                    KeepShape(node);
                    continue;
                }
            }
            else
                parts.RemoveAt(last);
            ExpressionDiagramGenerator.Record(part, iterationState, diagram, parts);
            diagram.Clear();
        }
    }

    /// <summary>
    /// Gets the default instance of <see cref="ExpressionEqualityComparer"/>
    /// </summary>
    public static ExpressionEqualityComparer Default { get; } = new ExpressionEqualityComparer();

    /// <summary>
    /// Determines whether the specified expression trees are equal
    /// </summary>
    /// <param name="x">The first <see cref="Expression"/> to compare</param>
    /// <param name="y">The second <see cref="Expression"/> to compare</param>
    /// <returns><c>true</c> if the specified objects are equal; otherwise, <c>false</c></returns>
    public bool Equals(Expression? x, Expression? y)
    {
        if (ReferenceEquals(x, y))
            return true;
        if (x is null || y is null)
            return false;
        var xDiagram = GetShape(x).GetDiagram(x);
        var yDiagram = GetShape(y).GetDiagram(y);
        if (xDiagram.HashCode != yDiagram.HashCode)
            return false;
        var xElements = xDiagram.Elements;
        var yElements = yDiagram.Elements;
        if (xElements.Count != yElements.Count)
            return false;
        for (int i = 0, ii = xElements.Count; i < ii; ++i)
            if (!Equals(xElements[i], yElements[i]))
                return false;
        return true;
    }

    /// <summary>
    /// Returns a hash code for the specified expression tree
    /// </summary>
    /// <param name="obj">The expression tree for which a hash code is to be returned</param>
    /// <returns>A hash code for the specified expression tree</returns>
    public int GetHashCode(Expression? obj) =>
        obj is null ? 0 : GetShape(obj).HashCode;
}
