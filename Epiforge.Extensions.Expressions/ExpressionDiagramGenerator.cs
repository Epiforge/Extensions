namespace Epiforge.Extensions.Expressions;

static class ExpressionDiagramGenerator
{
    sealed class ObservedArgument
    {
        internal ObservedArgument(object? value) =>
            this.value = value;

        readonly object? value;

        public override bool Equals(object? obj) =>
            obj is ObservedArgument other && ReferenceEquals(other.value, value);

        public override int GetHashCode() =>
            value is null ? 0 : RuntimeHelpers.GetHashCode(value);
    }

    /// <summary>
    /// What has been met of a tree while it is diagrammed: where each parameter in scope stands among those declared, and the labels in the order they were first met
    /// </summary>
    internal sealed class IterationState
    {
        Dictionary<LabelTarget, int>? labels;
        List<LabelTarget>? labelsInOrder;
        Dictionary<ParameterExpression, (int set, int index)>? parameters;
        int parameterSet = -1;
        HashSet<LabelTarget>? placedLabels;
        /// <summary>
        /// The parameters declared by the nodes around, each with the place it had before, those of a node after an entry with no parameter
        /// </summary>
        List<(ParameterExpression? parameter, (int set, int index)? position)>? replaced;

        internal CapturedConstants? Captured { get; init; }

        /// <summary>
        /// Gives the parameters a node declares their places, until <see cref="Leave"/> is called once everything within the node has been diagrammed
        /// </summary>
        internal void Declare(IReadOnlyList<ParameterExpression> declared)
        {
            ++parameterSet;
            (replaced ??= []).Add(default);
            for (int i = 0, ii = declared.Count; i < ii; ++i)
            {
                var parameter = declared[i];
                replaced.Add((parameter, TryGetPosition(parameter, out var position) ? position : null));
                (parameters ??= [])[parameter] = (parameterSet, i);
            }
        }

        /// <summary>
        /// Gives the parameters no node around has declared their places among those a node lists
        /// </summary>
        internal void DeclareUndeclared(IReadOnlyList<ParameterExpression> listed)
        {
            ++parameterSet;
            for (int i = 0, ii = listed.Count; i < ii; ++i)
                (parameters ??= []).TryAdd(listed[i], (parameterSet, i));
        }

        internal void Leave()
        {
            var last = replaced!.Count - 1;
            for (; replaced[last] is ({ } parameter, var position); --last)
                if (position is { } outer)
                    parameters![parameter] = outer;
                else
                    parameters!.Remove(parameter);
            replaced.RemoveRange(last, replaced.Count - last);
        }

        /// <summary>
        /// Gets the place of a label among those of the tree, in the order they were first met, noting whether it is placed by the node met
        /// </summary>
        internal int Meet(LabelTarget label, bool isPlaced)
        {
            if (isPlaced)
                (placedLabels ??= []).Add(label);
            labels ??= [];
            if (!labels.TryGetValue(label, out var index))
            {
                index = labels.Count;
                labels.Add(label, index);
                (labelsInOrder ??= []).Add(label);
            }
            return index;
        }

        /// <summary>
        /// Records which labels the tree jumps to without placing them, each of which is told apart by which label it is, as a parameter the tree reads without declaring it is
        /// </summary>
        internal void RecordLabelsPlacedOutside(List<object?> diagram)
        {
            if (labelsInOrder is null)
                return;
            foreach (var label in labelsInOrder)
                diagram.Add(placedLabels is not null && placedLabels.Contains(label) ? null : label);
        }

        internal bool TryGetPosition(ParameterExpression parameter, out (int set, int index) position)
        {
            if (parameters is not null)
                return parameters.TryGetValue(parameter, out position);
            position = default;
            return false;
        }
    }

    static readonly object boxedFalse = false;
    static readonly object boxedTrue = true;
    static readonly object[] boxedNumbers = CreateBoxedNumbers();
    static readonly object[] boxedNodeTypes = CreateBoxedNodeTypes();

    static object[] CreateBoxedNodeTypes()
    {
        var nodeTypes = Enum.GetValues<ExpressionType>();
        var largest = 0;
        for (int i = 0, ii = nodeTypes.Length; i < ii; ++i)
            largest = Math.Max(largest, (int)nodeTypes[i]);
        var boxes = new object[largest + 1];
        for (int i = 0, ii = nodeTypes.Length; i < ii; ++i)
            boxes[(int)nodeTypes[i]] = nodeTypes[i];
        return boxes;
    }

    static object[] CreateBoxedNumbers()
    {
        var boxes = new object[64];
        for (int i = 0, ii = boxes.Length; i < ii; ++i)
            boxes[i] = i;
        return boxes;
    }

    /// <summary>
    /// The classes of the runtime's whose nodes were each given the type of something else than what is nested in them, which they keep
    /// </summary>
    static readonly Type typedBlock = Expression.Block(typeof(object), [Expression.Parameter(typeof(int))], Expression.Constant("")).GetType();
    static readonly Type typedConditional = Expression.Condition(Expression.Constant(true), Expression.Constant(""), Expression.Constant(""), typeof(object)).GetType();

    /// <summary>
    /// Gets the type of a node, going down the blocks, the conditionals and the converted coalescences which are of the type of what is nested in them one after another, where the runtime's own property would go down them by recursion, however little of the thread's stack is left
    /// </summary>
    internal static Type TypeOf(Expression node)
    {
        while (true)
            switch (node)
            {
                case BinaryExpression { NodeType: ExpressionType.Coalesce, Conversion: not null } coalescence:
                    node = coalescence.Right;
                    break;
                case BlockExpression block when block.GetType() != typedBlock:
                    node = block.Result;
                    break;
                case ConditionalExpression conditional when conditional.GetType() != typedConditional:
                    node = conditional.IfTrue;
                    break;
                default:
                    return node.Type;
            }
    }

    static object Box(bool value) =>
        value ? boxedTrue : boxedFalse;

    static object Box(ExpressionType nodeType) =>
        boxedNodeTypes[(int)nodeType];

    static object Box(int number) =>
        (uint)number < (uint)boxedNumbers.Length ? boxedNumbers[number] : number;

    static readonly ConditionalWeakTable<ConstantExpression, object> constantsSubstitutedForArguments = [];
    static readonly object constantSubstitutedForArgument = new();

    internal static bool IsConstantSubstitutedForArgument(ConstantExpression constantExpression) =>
        constantsSubstitutedForArguments.TryGetValue(constantExpression, out _);

    internal static void NoteConstantSubstitutedForArgument(ConstantExpression constantExpression) =>
        constantsSubstitutedForArguments.AddOrUpdate(constantExpression, constantSubstitutedForArgument);

    /// <summary>
    /// Stands among the parts yet to be diagrammed where everything within a node which declares parameters has been
    /// </summary>
    static readonly object endOfDeclaration = new();

    [ThreadStatic]
    static List<object?>? scratch;
    [ThreadStatic]
    static List<object?>? scratchParts;

    /// <summary>
    /// Records everything which tells an expression tree apart from another, so that two trees are equal where their diagrams are: what each node is, then its members and how many items each of its lists has, then what is within it, so that where one part ends and the next begins follows from what was recorded before
    /// </summary>
    /// <remarks>
    /// What is yet to be diagrammed is kept in a list rather than on the thread's stack, so that no tree is too long or too deeply nested to be diagrammed
    /// </remarks>
    public static IReadOnlyList<object?> GenerateDiagram(Expression? node) =>
        GenerateDiagram(node, null);

    /// <summary>
    /// Generates a diagram which, given somewhere to put them, has the place of each constant holding an instance instead of the instance
    /// </summary>
    internal static object?[] GenerateDiagram(Expression? node, CapturedConstants? captured)
    {
        var diagram = scratch ??= [];
        diagram.Clear();
        var parts = scratchParts ??= [];
        parts.Clear();
        var iterationState = new IterationState { Captured = captured };
        parts.Add(node);
        while (parts.Count > 0)
        {
            var last = parts.Count - 1;
            var part = parts[last];
            parts.RemoveAt(last);
            Record(part, iterationState, diagram, parts);
        }
        iterationState.RecordLabelsPlacedOutside(diagram);
        var elements = diagram.ToArray();
        diagram.Clear();
        return elements;
    }

    /// <summary>
    /// Records what a part of a tree is, and adds the parts within it to those yet to be recorded, the first of them last
    /// </summary>
    internal static void Record(object? part, IterationState iterationState, List<object?> diagram, List<object?> parts)
    {
        switch (part)
        {
            case null:
                diagram.Add(null);
                break;
            case Expression node:
                Record(node, iterationState, diagram, parts);
                break;
            case MemberBinding binding:
                diagram.Add(binding.BindingType);
                diagram.Add(binding.Member);
                if (binding is MemberAssignment memberAssignment)
                    parts.Add(memberAssignment.Expression);
                else if (binding is MemberListBinding memberListBinding)
                    AddParts(memberListBinding.Initializers, diagram, parts);
                else if (binding is MemberMemberBinding memberMemberBinding)
                    AddParts(memberMemberBinding.Bindings, diagram, parts);
                break;
            case ElementInit initializer:
                diagram.Add(initializer.AddMethod);
                AddParts(initializer.Arguments, diagram, parts);
                break;
            case SwitchCase switchCase:
                parts.Add(switchCase.Body);
                AddParts(switchCase.TestValues, diagram, parts);
                break;
            case CatchBlock handler:
                if (handler.Variable is { } caught)
                {
                    iterationState.Declare([caught]);
                    parts.Add(endOfDeclaration);
                }
                diagram.Add(handler.Test);
                parts.Add(handler.Body);
                parts.Add(handler.Variable);
                parts.Add(handler.Filter);
                break;
            default:
                iterationState.Leave();
                break;
        }
    }

    static void AddParts<T>(ReadOnlyCollection<T> added, List<object?> diagram, List<object?> parts)
        where T : class
    {
        var count = added.Count;
        diagram.Add(Box(count));
        for (var i = count - 1; i >= 0; --i)
            parts.Add(added[i]);
    }

    static void Record(LabelTarget? label, bool isPlaced, IterationState iterationState, List<object?> diagram)
    {
        if (label is null)
        {
            diagram.Add(null);
            return;
        }
        diagram.Add(Box(iterationState.Meet(label, isPlaced)));
        diagram.Add(label.Name);
        diagram.Add(label.Type);
    }

    [SuppressMessage("Maintainability", "CA1502: Avoid excessive complexity")]
    [SuppressMessage("Code Analysis", "CA1506: Avoid excessive class coupling")]
    static void Record(Expression node, IterationState iterationState, List<object?> diagram, List<object?> parts)
    {
        diagram.Add(Box(node.CanReduce));
        diagram.Add(Box(node.NodeType));
        diagram.Add(TypeOf(node));
        switch (node)
        {
            case BinaryExpression binary:
                diagram.Add(Box(binary.IsLifted));
                diagram.Add(Box(binary.IsLiftedToNull));
                diagram.Add(binary.Method);
                parts.Add(binary.Conversion);
                parts.Add(binary.Right);
                parts.Add(binary.Left);
                break;
            case BlockExpression block:
                iterationState.Declare(block.Variables);
                parts.Add(endOfDeclaration);
                AddParts(block.Variables, diagram, parts);
                AddParts(block.Expressions, diagram, parts);
                break;
            case ConditionalExpression conditional:
                parts.Add(conditional.IfFalse);
                parts.Add(conditional.IfTrue);
                parts.Add(conditional.Test);
                break;
            case ConstantExpression constant:
                if (constantsSubstitutedForArguments.TryGetValue(constant, out _))
                    diagram.Add(new ObservedArgument(constant.Value));
                else if (iterationState.Captured is not { } captured || !captured.Record(constant, diagram))
                    diagram.Add(ConstantIdentity.Of(constant));
                break;
            case DebugInfoExpression debugInfo:
                diagram.Add(debugInfo.Document.DocumentType);
                diagram.Add(debugInfo.Document.FileName);
                diagram.Add(debugInfo.Document.Language);
                diagram.Add(debugInfo.Document.LanguageVendor);
                diagram.Add(debugInfo.EndColumn);
                diagram.Add(debugInfo.EndLine);
                diagram.Add(Box(debugInfo.IsClear));
                diagram.Add(debugInfo.StartColumn);
                diagram.Add(debugInfo.StartLine);
                break;
            case DefaultExpression:
                break;
            case DynamicExpression dynamic:
                diagram.Add(dynamic.Binder);
                diagram.Add(dynamic.DelegateType);
                AddParts(dynamic.Arguments, diagram, parts);
                break;
            case GotoExpression @goto:
                diagram.Add(@goto.Kind);
                Record(@goto.Target, false, iterationState, diagram);
                parts.Add(@goto.Value);
                break;
            case IndexExpression index:
                diagram.Add(index.Indexer);
                AddParts(index.Arguments, diagram, parts);
                parts.Add(index.Object);
                break;
            case InvocationExpression invocation:
                AddParts(invocation.Arguments, diagram, parts);
                parts.Add(invocation.Expression);
                break;
            case LabelExpression label:
                Record(label.Target, true, iterationState, diagram);
                parts.Add(label.DefaultValue);
                break;
            case LambdaExpression lambda:
                var lambdaParameters = lambda.Parameters;
                iterationState.Declare(lambdaParameters);
                diagram.Add(lambda.Name);
                diagram.Add(lambda.ReturnType);
                diagram.Add(Box(lambda.TailCall));
                parts.Add(endOfDeclaration);
                AddParts(lambdaParameters, diagram, parts);
                parts.Add(lambda.Body);
                break;
            case ListInitExpression listInit:
                AddParts(listInit.Initializers, diagram, parts);
                parts.Add(listInit.NewExpression);
                break;
            case LoopExpression loop:
                Record(loop.BreakLabel, true, iterationState, diagram);
                Record(loop.ContinueLabel, true, iterationState, diagram);
                parts.Add(loop.Body);
                break;
            case MemberExpression member:
                diagram.Add(member.Member);
                parts.Add(member.Expression);
                break;
            case MemberInitExpression memberInit:
                AddParts(memberInit.Bindings, diagram, parts);
                parts.Add(memberInit.NewExpression);
                break;
            case MethodCallExpression methodCall:
                diagram.Add(methodCall.Method);
                AddParts(methodCall.Arguments, diagram, parts);
                parts.Add(methodCall.Object);
                break;
            case NewArrayExpression newArray:
                AddParts(newArray.Expressions, diagram, parts);
                break;
            case NewExpression @new:
                diagram.Add(@new.Constructor);
                diagram.Add(Box(@new.Members?.Count ?? 0));
                if (@new.Members is { } members)
                    foreach (var newMember in members)
                        diagram.Add(newMember);
                AddParts(@new.Arguments, diagram, parts);
                break;
            case ParameterExpression parameter:
                if (iterationState.TryGetPosition(parameter, out var parameterPosition))
                {
                    diagram.Add(Box(parameterPosition.set));
                    diagram.Add(Box(parameterPosition.index));
                }
                else
                    diagram.Add(parameter);
                break;
            case RuntimeVariablesExpression runtimeVariables:
                iterationState.DeclareUndeclared(runtimeVariables.Variables);
                AddParts(runtimeVariables.Variables, diagram, parts);
                break;
            case SwitchExpression @switch:
                diagram.Add(@switch.Comparison);
                parts.Add(@switch.DefaultBody);
                AddParts(@switch.Cases, diagram, parts);
                parts.Add(@switch.SwitchValue);
                break;
            case TryExpression @try:
                parts.Add(@try.Finally);
                parts.Add(@try.Fault);
                AddParts(@try.Handlers, diagram, parts);
                parts.Add(@try.Body);
                break;
            case TypeBinaryExpression typeBinary:
                diagram.Add(typeBinary.TypeOperand);
                parts.Add(typeBinary.Expression);
                break;
            case UnaryExpression unary:
                diagram.Add(Box(unary.IsLifted));
                diagram.Add(Box(unary.IsLiftedToNull));
                diagram.Add(unary.Method);
                parts.Add(unary.Operand);
                break;
            default:
                diagram.Add(node);
                break;
        }
    }
}
