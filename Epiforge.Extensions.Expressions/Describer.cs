namespace Epiforge.Extensions.Expressions;

/// <summary>
/// Lists what an expression tree is made of, in an order which only an equal tree has
/// </summary>
class Describer(params ParameterExpression[] parameters) :
    ExpressionVisitor
{
    /// <summary>
    /// Says where a node ends within which there may be any number of others, so that no other nesting lists the same
    /// </summary>
    static readonly object end = new();

    List<LabelTarget>? labels;
    readonly List<ParameterExpression> parameters = [.. parameters];

    protected List<object?> Parts { get; } = [];

    protected void Name(ParameterExpression parameter) =>
        parameters.Add(parameter);

    [return: NotNullIfNotNull(nameof(node))]
    public override Expression? Visit(Expression? node)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        Parts.Add(node?.NodeType);
        if (node is null)
            return null;
        Parts.Add(node.Type);
        var visited = node is DynamicExpression dynamic ? VisitDynamic(dynamic) : base.Visit(node);
        if (node is BlockExpression or ListInitExpression or NewArrayExpression or RuntimeVariablesExpression)
            Parts.Add(end);
        return visited;
    }

    protected override Expression VisitBinary(BinaryExpression node)
    {
        Parts.Add(node.Method);
        return base.VisitBinary(node);
    }

    protected override Expression VisitBlock(BlockExpression node)
    {
        Parts.Add(node.Variables.Count);
        return base.VisitBlock(node);
    }

    protected override CatchBlock VisitCatchBlock(CatchBlock node)
    {
        Parts.Add(node.Test);
        return base.VisitCatchBlock(node);
    }

    protected override Expression VisitDebugInfo(DebugInfoExpression node)
    {
        Parts.AddRange([node.Document.FileName, node.Document.Language, node.Document.LanguageVendor, node.Document.DocumentType, node.IsClear, node.StartLine, node.StartColumn, node.EndLine, node.EndColumn]);
        return node;
    }

    protected override Expression VisitDynamic(DynamicExpression node)
    {
        Parts.Add(node.Binder);
        return base.VisitDynamic(node);
    }

    protected override ElementInit VisitElementInit(ElementInit node)
    {
        Parts.Add(node.AddMethod);
        return base.VisitElementInit(node);
    }

    protected override Expression VisitExtension(Expression node)
    {
        Parts.Add(node);
        return node;
    }

    protected override Expression VisitGoto(GotoExpression node)
    {
        Parts.Add(node.Kind);
        return base.VisitGoto(node);
    }

    protected override Expression VisitIndex(IndexExpression node)
    {
        Parts.Add(node.Indexer);
        return base.VisitIndex(node);
    }

    protected override LabelTarget? VisitLabelTarget(LabelTarget? node)
    {
        Parts.Add(node is null ? null : PlaceIn(labels ??= [], node));
        return node;
    }

    protected override Expression VisitLambda<TDelegate>(Expression<TDelegate> node)
    {
        Parts.Add(node.Name);
        Parts.Add(node.TailCall);
        foreach (var parameter in node.Parameters)
            Visit(parameter);
        return base.VisitLambda(node);
    }

    protected override Expression VisitMember(MemberExpression node)
    {
        Parts.Add(node.Member);
        return base.VisitMember(node);
    }

    protected override MemberBinding VisitMemberBinding(MemberBinding node)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        Parts.Add(node.Member);
        var visited = base.VisitMemberBinding(node);
        Parts.Add(end);
        return visited;
    }

    protected override Expression VisitMethodCall(MethodCallExpression node)
    {
        Parts.Add(node.Method);
        return base.VisitMethodCall(node);
    }

    protected override Expression VisitNew(NewExpression node)
    {
        Parts.Add(node.Constructor);
        if (node.Members is { } members)
            Parts.AddRange(members);
        return base.VisitNew(node);
    }

    protected override Expression VisitParameter(ParameterExpression node)
    {
        Parts.Add(PlaceIn(parameters, node));
        Parts.Add(node.IsByRef);
        return node;
    }

    protected override Expression VisitSwitch(SwitchExpression node)
    {
        Parts.Add(node.Comparison);
        return base.VisitSwitch(node);
    }

    protected override SwitchCase VisitSwitchCase(SwitchCase node)
    {
        Parts.Add(node.TestValues.Count);
        return base.VisitSwitchCase(node);
    }

    protected override Expression VisitTypeBinary(TypeBinaryExpression node)
    {
        Parts.Add(node.TypeOperand);
        return base.VisitTypeBinary(node);
    }

    protected override Expression VisitUnary(UnaryExpression node)
    {
        Parts.Add(node.Method);
        return base.VisitUnary(node);
    }

    static int PlaceIn<T>(List<T> those, T one)
        where T : class
    {
        var index = those.IndexOf(one);
        if (index >= 0)
            return index;
        those.Add(one);
        return those.Count - 1;
    }
}
