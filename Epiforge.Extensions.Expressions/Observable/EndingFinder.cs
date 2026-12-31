namespace Epiforge.Extensions.Expressions.Observable;

/// <summary>
/// Finds whether part of an expression makes what is disposed of later or is a query, so that what the expression yields may hold something which ends
/// </summary>
sealed class EndingFinder(ExpressionObserverOptions options) :
    ExpressionVisitor
{
    bool isFound;

    internal static bool IsIn(Expression expression, ExpressionObserverOptions options)
    {
        var finder = new EndingFinder(options);
        finder.Visit(expression);
        return finder.isFound;
    }

    [return: NotNullIfNotNull(nameof(node))]
    public override Expression? Visit(Expression? node)
    {
        if (isFound || node is null || Alike.CarriesNothing(node.Type))
            return node;
        isFound = options.IsDisposedOf(node) || typeof(IObservableExpression).IsAssignableFrom(node.Type) || typeof(IObservableQuery).IsAssignableFrom(node.Type);
        return base.Visit(node);
    }
}
