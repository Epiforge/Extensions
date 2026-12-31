namespace Epiforge.Extensions.Expressions.Observable.Query;

/// <summary>
/// Puts expressions in the place of parameters
/// </summary>
/// <remarks>
/// What is declared further inside gets a new name if its own is one of those parameters, or is used by what takes their place, so that neither is taken for the other.
/// </remarks>
sealed class Replacer(Dictionary<ParameterExpression, Expression> values) :
    ExpressionVisitor
{
    ParameterExpression Declared(ParameterExpression one)
    {
        if (!values.ContainsKey(one) && !values.Values.Any(value => Named(value) == one))
            return one;
        var other = Expression.Parameter(one.IsByRef ? one.Type.MakeByRefType() : one.Type, one.Name);
        values[one] = other;
        return other;
    }

    /// <summary>
    /// Yields the parameter which an argument at hand is, if it is one
    /// </summary>
    static Expression Named(Expression value) =>
        value is UnaryExpression { Operand: var operand } ? Named(operand) : value;

    internal CatchBlock Visited(CatchBlock node) =>
        VisitCatchBlock(node);

    protected override CatchBlock VisitCatchBlock(CatchBlock node)
    {
        if (node.Variable is not { } variable)
            return base.VisitCatchBlock(node);
        var isTaken = values.TryGetValue(variable, out var before);
        var visited = node.Update(Declared(variable), Visit(node.Filter), Visit(node.Body));
        Restore(variable, isTaken, before);
        return visited;
    }

    protected override Expression VisitLambda<TDelegate>(Expression<TDelegate> node)
    {
        var before = node.Parameters.Select(one => (one, isTaken: values.TryGetValue(one, out var value), value)).ToArray();
        var declared = node.Parameters.Select(Declared).ToArray();
        var visited = node.Update(Visit(node.Body), declared);
        foreach (var (one, isTaken, value) in before)
            Restore(one, isTaken, value);
        return visited;
    }

    protected override Expression VisitParameter(ParameterExpression node) =>
        values.TryGetValue(node, out var value) ? value : node;

    void Restore(ParameterExpression one, bool isTaken, Expression? before)
    {
        if (isTaken)
            values[one] = before!;
        else
            values.Remove(one);
    }
}
