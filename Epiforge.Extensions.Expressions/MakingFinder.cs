namespace Epiforge.Extensions.Expressions.Observable.Query;

/// <summary>
/// Finds whether a lambda makes an object with <c>new</c>, which is for one consumer alone, since what one does to it another would see
/// </summary>
/// <remarks>
/// A structure is copied for each, and what a method makes can't be seen from outside.
/// </remarks>
sealed class MakingFinder :
    ExpressionVisitor
{
    bool isFound;

    internal static bool IsIn(Expression expression)
    {
        var finder = new MakingFinder();
        finder.Visit(expression);
        return finder.isFound;
    }

    [return: NotNullIfNotNull(nameof(node))]
    public override Expression? Visit(Expression? node) =>
        isFound ? node : base.Visit(node);

    protected override Expression VisitNew(NewExpression node)
    {
        isFound |= !node.Type.IsValueType;
        return base.VisitNew(node);
    }

    protected override Expression VisitNewArray(NewArrayExpression node)
    {
        isFound = true;
        return node;
    }
}
