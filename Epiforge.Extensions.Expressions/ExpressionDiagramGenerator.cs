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
    sealed class IterationState
    {
        Dictionary<LabelTarget, int>? labels;
        List<LabelTarget>? labelsInOrder;
        Dictionary<ParameterExpression, (int set, int index)>? parameters;
        int parameterSet = -1;
        HashSet<LabelTarget>? placedLabels;
        List<(ParameterExpression parameter, (int set, int index)? position)>? replaced;

        /// <summary>
        /// Gives the parameters a node declares their places, yielding what <see cref="Leave(int)"/> is to be given once everything within the node has been diagrammed
        /// </summary>
        internal int Declare(IReadOnlyList<ParameterExpression> declared)
        {
            ++parameterSet;
            var alreadyReplaced = replaced?.Count ?? 0;
            for (int i = 0, ii = declared.Count; i < ii; ++i)
            {
                var parameter = declared[i];
                (replaced ??= []).Add((parameter, TryGetPosition(parameter, out var position) ? position : null));
                (parameters ??= [])[parameter] = (parameterSet, i);
            }
            return alreadyReplaced;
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

        internal void Leave(int alreadyReplaced)
        {
            if (replaced is null)
                return;
            for (var i = replaced.Count - 1; i >= alreadyReplaced; --i)
            {
                var (parameter, position) = replaced[i];
                if (position is { } outer)
                    parameters![parameter] = outer;
                else
                    parameters!.Remove(parameter);
            }
            replaced.RemoveRange(alreadyReplaced, replaced.Count - alreadyReplaced);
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
    static readonly object[] boxedNumbers = Observable.OwedInterrupts.Once(CreateBoxedNumbers);
    static readonly object[] boxedNodeTypes = Observable.OwedInterrupts.Once(CreateBoxedNodeTypes);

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
        Observable.OwedInterrupts.Leaf(constantExpression, static constantExpression => constantsSubstitutedForArguments.AddOrUpdate(constantExpression, constantSubstitutedForArgument));

    [ThreadStatic]
    static List<object?>? scratch;

    /// <summary>
    /// Records everything which tells an expression tree apart from another, so that two trees are equal where their diagrams are: what each node is, then each of its members and how many items each of its lists has, so that where one part ends and the next begins follows from what was recorded before
    /// </summary>
    public static IReadOnlyList<object?> GenerateDiagram(Expression? node)
    {
        var diagram = scratch ??= [];
        diagram.Clear();
        var iterationState = new IterationState();
        GenerateDiagram(node, iterationState, diagram);
        iterationState.RecordLabelsPlacedOutside(diagram);
        var elements = diagram.ToArray();
        diagram.Clear();
        return elements;
    }

    static void GenerateDiagram(MemberBinding binding, IterationState iterationState, List<object?> diagram)
    {
        diagram.Add(binding.BindingType);
        diagram.Add(binding.Member);
        if (binding is MemberAssignment memberAssignment)
            GenerateDiagram(memberAssignment.Expression, iterationState, diagram);
        else if (binding is MemberListBinding memberListBinding)
            GenerateDiagram(memberListBinding.Initializers, iterationState, diagram);
        else if (binding is MemberMemberBinding memberMemberBinding)
        {
            diagram.Add(Box(memberMemberBinding.Bindings.Count));
            foreach (var nestedBinding in memberMemberBinding.Bindings)
                GenerateDiagram(nestedBinding, iterationState, diagram);
        }
    }

    static void GenerateDiagram(IReadOnlyList<ElementInit> initializers, IterationState iterationState, List<object?> diagram)
    {
        diagram.Add(Box(initializers.Count));
        foreach (var initializer in initializers)
        {
            diagram.Add(initializer.AddMethod);
            GenerateDiagram(initializer.Arguments, iterationState, diagram);
        }
    }

    static void GenerateDiagram(IReadOnlyList<Expression> expressions, IterationState iterationState, List<object?> diagram)
    {
        var count = expressions.Count;
        diagram.Add(Box(count));
        for (var i = 0; i < count; ++i)
            GenerateDiagram(expressions[i], iterationState, diagram);
    }

    static void GenerateDiagram(LabelTarget? label, bool isPlaced, IterationState iterationState, List<object?> diagram)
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
    static void GenerateDiagram(Expression? node, IterationState iterationState, List<object?> diagram)
    {
        if (node is null)
        {
            diagram.Add(null);
            return;
        }
        diagram.Add(Box(node.CanReduce));
        diagram.Add(Box(node.NodeType));
        diagram.Add(node.Type);
        if (node is BinaryExpression binary)
        {
            diagram.Add(Box(binary.IsLifted));
            diagram.Add(Box(binary.IsLiftedToNull));
            diagram.Add(binary.Method);
            GenerateDiagram(binary.Left, iterationState, diagram);
            GenerateDiagram(binary.Right, iterationState, diagram);
            GenerateDiagram(binary.Conversion, iterationState, diagram);
            return;
        }
        if (node is BlockExpression block)
        {
            var alreadyReplaced = iterationState.Declare(block.Variables);
            GenerateDiagram(block.Expressions, iterationState, diagram);
            GenerateDiagram(block.Variables, iterationState, diagram);
            iterationState.Leave(alreadyReplaced);
            return;
        }
        if (node is ConditionalExpression conditional)
        {
            GenerateDiagram(conditional.Test, iterationState, diagram);
            GenerateDiagram(conditional.IfTrue, iterationState, diagram);
            GenerateDiagram(conditional.IfFalse, iterationState, diagram);
            return;
        }
        if (node is ConstantExpression constant)
        {
            if (constantsSubstitutedForArguments.TryGetValue(constant, out _))
                diagram.Add(new ObservedArgument(constant.Value));
            else
                diagram.Add(constant.Value);
            return;
        }
        if (node is DebugInfoExpression debugInfo)
        {
            diagram.Add(debugInfo.Document.DocumentType);
            diagram.Add(debugInfo.Document.FileName);
            diagram.Add(debugInfo.Document.Language);
            diagram.Add(debugInfo.Document.LanguageVendor);
            diagram.Add(debugInfo.EndColumn);
            diagram.Add(debugInfo.EndLine);
            diagram.Add(Box(debugInfo.IsClear));
            diagram.Add(debugInfo.StartColumn);
            diagram.Add(debugInfo.StartLine);
            return;
        }
        if (node is DynamicExpression dynamic)
        {
            diagram.Add(dynamic.Binder);
            diagram.Add(dynamic.DelegateType);
            GenerateDiagram(dynamic.Arguments, iterationState, diagram);
            return;
        }
        if (node is GotoExpression @goto)
        {
            diagram.Add(@goto.Kind);
            GenerateDiagram(@goto.Target, false, iterationState, diagram);
            GenerateDiagram(@goto.Value, iterationState, diagram);
            return;
        }
        if (node is IndexExpression index)
        {
            GenerateDiagram(index.Object, iterationState, diagram);
            diagram.Add(index.Indexer);
            GenerateDiagram(index.Arguments, iterationState, diagram);
            return;
        }
        if (node is InvocationExpression invocation)
        {
            GenerateDiagram(invocation.Expression, iterationState, diagram);
            GenerateDiagram(invocation.Arguments, iterationState, diagram);
            return;
        }
        if (node is LabelExpression label)
        {
            GenerateDiagram(label.Target, true, iterationState, diagram);
            GenerateDiagram(label.DefaultValue, iterationState, diagram);
            return;
        }
        if (node is LambdaExpression lambda)
        {
            var lambdaParameters = lambda.Parameters;
            var alreadyReplaced = iterationState.Declare(lambdaParameters);
            diagram.Add(lambda.Name);
            diagram.Add(lambda.ReturnType);
            diagram.Add(Box(lambda.TailCall));
            GenerateDiagram(lambda.Body, iterationState, diagram);
            GenerateDiagram(lambdaParameters, iterationState, diagram);
            iterationState.Leave(alreadyReplaced);
            return;
        }
        if (node is ListInitExpression listInit)
        {
            GenerateDiagram(listInit.NewExpression, iterationState, diagram);
            GenerateDiagram(listInit.Initializers, iterationState, diagram);
            return;
        }
        if (node is LoopExpression loop)
        {
            GenerateDiagram(loop.BreakLabel, true, iterationState, diagram);
            GenerateDiagram(loop.ContinueLabel, true, iterationState, diagram);
            GenerateDiagram(loop.Body, iterationState, diagram);
            return;
        }
        if (node is MemberExpression member)
        {
            GenerateDiagram(member.Expression, iterationState, diagram);
            diagram.Add(member.Member);
            return;
        }
        if (node is MemberInitExpression memberInit)
        {
            GenerateDiagram(memberInit.NewExpression, iterationState, diagram);
            diagram.Add(Box(memberInit.Bindings.Count));
            foreach (var binding in memberInit.Bindings)
                GenerateDiagram(binding, iterationState, diagram);
            return;
        }
        if (node is MethodCallExpression methodCall)
        {
            GenerateDiagram(methodCall.Object, iterationState, diagram);
            diagram.Add(methodCall.Method);
            GenerateDiagram(methodCall.Arguments, iterationState, diagram);
            return;
        }
        if (node is NewArrayExpression newArray)
        {
            GenerateDiagram(newArray.Expressions, iterationState, diagram);
            return;
        }
        if (node is NewExpression @new)
        {
            diagram.Add(@new.Constructor);
            GenerateDiagram(@new.Arguments, iterationState, diagram);
            diagram.Add(Box(@new.Members?.Count ?? 0));
            if (@new.Members is { } members)
                foreach (var newMember in members) // this line is not covered by tests
                    diagram.Add(newMember); // this line is not covered by tests
            return;
        }
        if (node is ParameterExpression parameter)
        {
            if (iterationState.TryGetPosition(parameter, out var parameterPosition))
            {
                diagram.Add(Box(parameterPosition.set));
                diagram.Add(Box(parameterPosition.index));
            }
            else
                diagram.Add(parameter);
            return;
        }
        if (node is RuntimeVariablesExpression runtimeVariables)
        {
            iterationState.DeclareUndeclared(runtimeVariables.Variables);
            GenerateDiagram(runtimeVariables.Variables, iterationState, diagram);
            return;
        }
        if (node is SwitchExpression @switch)
        {
            diagram.Add(@switch.Comparison);
            GenerateDiagram(@switch.SwitchValue, iterationState, diagram);
            diagram.Add(Box(@switch.Cases.Count));
            foreach (var switchCase in @switch.Cases)
            {
                GenerateDiagram(switchCase.TestValues, iterationState, diagram);
                GenerateDiagram(switchCase.Body, iterationState, diagram);
            }
            GenerateDiagram(@switch.DefaultBody, iterationState, diagram);
            return;
        }
        if (node is TryExpression @try)
        {
            GenerateDiagram(@try.Body, iterationState, diagram);
            diagram.Add(Box(@try.Handlers.Count));
            foreach (var handler in @try.Handlers)
            {
                diagram.Add(handler.Test);
                GenerateDiagram(handler.Filter, iterationState, diagram);
                GenerateDiagram(handler.Variable, iterationState, diagram);
                GenerateDiagram(handler.Body, iterationState, diagram);
            }
            GenerateDiagram(@try.Fault, iterationState, diagram);
            GenerateDiagram(@try.Finally, iterationState, diagram);
            return;
        }
        if (node is TypeBinaryExpression typeBinary)
        {
            GenerateDiagram(typeBinary.Expression, iterationState, diagram);
            diagram.Add(typeBinary.TypeOperand);
            return;
        }
        if (node is UnaryExpression unary)
        {
            diagram.Add(Box(unary.IsLifted));
            diagram.Add(Box(unary.IsLiftedToNull));
            diagram.Add(unary.Method);
            GenerateDiagram(unary.Operand, iterationState, diagram);
            return;
        }
        if (node is not DefaultExpression)
            diagram.Add(node);
    }
}
