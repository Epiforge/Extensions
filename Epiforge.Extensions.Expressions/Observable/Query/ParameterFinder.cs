namespace Epiforge.Extensions.Expressions.Observable.Query;

/// <summary>
/// Finds the parameters an expression depends on, but for those which are declared inside it
/// </summary>
sealed class ParameterFinder :
    ExpressionVisitor
{
    readonly HashSet<ParameterExpression> found = [];

    internal static HashSet<ParameterExpression> Find(Expression expression)
    {
        var finder = new ParameterFinder();
        finder.Visit(expression);
        return finder.found;
    }

    protected override Expression VisitBlock(BlockExpression node)
    {
        var before = found.ToArray();
        base.VisitBlock(node);
        found.ExceptWith(node.Variables.Except(before));
        return node;
    }

    protected override CatchBlock VisitCatchBlock(CatchBlock node)
    {
        var isKnown = node.Variable is null || found.Contains(node.Variable);
        base.VisitCatchBlock(node);
        if (!isKnown)
            found.Remove(node.Variable!);
        return node;
    }

    protected override Expression VisitLambda<TDelegate>(Expression<TDelegate> node)
    {
        var before = found.ToArray();
        Visit(node.Body);
        found.ExceptWith(node.Parameters.Except(before));
        return node;
    }

    protected override Expression VisitParameter(ParameterExpression node)
    {
        found.Add(node);
        return node;
    }
}
