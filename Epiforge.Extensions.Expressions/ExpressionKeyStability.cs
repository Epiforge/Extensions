namespace Epiforge.Extensions.Expressions;

static class ExpressionKeyStability
{
    sealed class ConstantVisitor :
        StackGuardedExpressionVisitor
    {
        internal bool Stable = true;

        protected override Expression VisitConstant(ConstantExpression node)
        {
            if (Stable && node.Value is { } value && !ConstantIdentity.IsIndependentOfInstances(value))
                Stable = false;
            return node;
        }
    }

    internal static bool IsStable(Expression expression)
    {
        var visitor = new ConstantVisitor();
        using var walk = StackRoom.BeginMake();
        visitor.Visit(expression);
        return visitor.Stable;
    }
}
