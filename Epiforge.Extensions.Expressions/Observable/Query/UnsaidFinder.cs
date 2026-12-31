namespace Epiforge.Extensions.Expressions.Observable.Query;

/// <summary>
/// Finds whether a lambda reads something which can be seen to change without a word, also in lambdas inside it
/// </summary>
sealed class UnsaidFinder :
    ExpressionVisitor
{
    bool isFound;

    internal static bool IsIn(Expression expression)
    {
        var finder = new UnsaidFinder();
        finder.Visit(expression);
        return finder.isFound;
    }

    [return: NotNullIfNotNull(nameof(node))]
    public override Expression? Visit(Expression? node) =>
        isFound ? node : base.Visit(node);

    protected override Expression VisitBinary(BinaryExpression node)
    {
        isFound |= node.NodeType == ExpressionType.ArrayIndex;
        return base.VisitBinary(node);
    }

    protected override Expression VisitConstant(ConstantExpression node)
    {
        if (node.Value is Expression inside)
            Visit(inside);
        return node;
    }

    protected override Expression VisitIndex(IndexExpression node)
    {
        isFound |= node.Indexer is null;
        return base.VisitIndex(node);
    }

    /// <remarks>
    /// A field of a structure counts by where the structure is from.
    /// </remarks>
    protected override Expression VisitMember(MemberExpression node)
    {
        isFound |= node.Member is FieldInfo field
            ? field is { IsInitOnly: false, IsLiteral: false } && (field.IsStatic || !field.DeclaringType!.IsValueType)
            : node.Expression is null;
        return base.VisitMember(node);
    }
}
