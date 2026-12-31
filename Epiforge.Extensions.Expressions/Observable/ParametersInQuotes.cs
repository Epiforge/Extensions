namespace Epiforge.Extensions.Expressions.Observable;

/// <summary>
/// Puts constants in the place of parameters inside a quoted lambda
/// </summary>
sealed class ParametersInQuotes(Dictionary<ParameterExpression, ConstantExpression> translation) :
    ExpressionVisitor
{
    readonly Stack<ParameterExpression> hidden = new();

    protected override Expression VisitLambda<T>(Expression<T> node)
    {
        foreach (var parameter in node.Parameters)
            hidden.Push(parameter);
        var body = Visit(node.Body);
        foreach (var _ in node.Parameters)
            hidden.Pop();
        return node.Update(body, node.Parameters);
    }

    protected override Expression VisitParameter(ParameterExpression node) =>
        !hidden.Contains(node) && translation.TryGetValue(node, out var constant) ? constant : node;
}
