namespace Epiforge.Extensions.Expressions.Observable;

/// <summary>
/// Refuses an expression the graph is to observe where a node of it is of a by-ref-like type, such as <see cref="ReadOnlySpan{T}"/>, whose value no node of the graph can hold, before any node is built, as the graph refuses every other part it cannot observe; a lambda the graph holds as a constant is not looked into
/// </summary>
sealed class ByRefLikeRefusal :
    ExpressionVisitor
{
    static readonly ByRefLikeRefusal refusal = new();

    /// <summary>
    /// Yields the expression specified, throwing <see cref="NotSupportedException"/> where a node of it is of a by-ref-like type
    /// </summary>
    internal static Expression? Refused(Expression? expression) =>
        refusal.Visit(expression);

    [return: NotNullIfNotNull(nameof(node))]
    public override Expression? Visit(Expression? node)
    {
        if (node is not null && node.Type.IsByRefLike)
            throw new NotSupportedException($"{node} is of the by-ref-like type {node.Type}, whose value no observation on the graph can hold; the shortcut, which observes a lambda of one argument, can observe an expression holding one where it can subscribe directly to the expression's change sources");
        return base.Visit(node);
    }

    protected override Expression VisitUnary(UnaryExpression node) =>
        node.NodeType is ExpressionType.Quote ? node : base.VisitUnary(node);
}
