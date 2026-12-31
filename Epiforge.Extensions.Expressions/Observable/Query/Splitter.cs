namespace Epiforge.Extensions.Expressions.Observable.Query;

/// <summary>
/// Splits a large lambda into parts which are compiled each by itself, since all that one method calls takes place on the stack at once, whether or not it is reached
/// </summary>
sealed class Splitter(ParameterExpression[] parameters) :
    ExpressionVisitor
{
    /// <summary>
    /// How many expressions a part has before it is one
    /// </summary>
    const int enough = 1000;

    readonly Dictionary<ParameterExpression, int> depths = [];
    int depth;

    /// <summary>
    /// The outermost block which declares a variable that was read since this was last reset
    /// </summary>
    int outermost = int.MaxValue;

    int size;

    /// <summary>
    /// The parts, each after those it calls, and the variables which stand for them
    /// </summary>
    internal List<(ParameterExpression Variable, LambdaExpression Lambda)> Parts { get; } = [];

    /// <remarks>
    /// Only what yields a value of its own is split off, not what a method of a structure may be called on in place.
    /// </remarks>
    [UnconditionalSuppressMessage("AOT", "IL3050", Justification = "Called only where dynamic code is supported")]
    [return: NotNullIfNotNull(nameof(node))]
    public override Expression? Visit(Expression? node)
    {
        if (node is null)
            return null;
        var (sizeBefore, outermostBefore) = (size, outermost);
        (size, outermost) = (1, int.MaxValue);
        var visited = base.Visit(node);
        if (size >= enough && outermost > depth && node.Type != typeof(void) && node is BlockExpression or ConditionalExpression or BinaryExpression { NodeType: not ExpressionType.Assign })
        {
            var lambda = Expression.Lambda(visited, parameters);
            var variable = Expression.Variable(lambda.Type);
            Parts.Add((variable, lambda));
            visited = Expression.Invoke(variable, parameters);
            size = 1;
        }
        size += sizeBefore;
        outermost = Math.Min(outermost, outermostBefore);
        return visited;
    }

    protected override Expression VisitBlock(BlockExpression node)
    {
        ++depth;
        foreach (var variable in node.Variables)
            depths[variable] = depth;
        var visited = node.Update(node.Variables, Visit(node.Expressions));
        --depth;
        return visited;
    }

    /// <summary>
    /// Leaves a part which handles exceptions as it is, since what it caught has a name only there
    /// </summary>
    protected override Expression VisitTry(TryExpression node)
    {
        outermost = 0;
        return node;
    }

    /// <summary>
    /// Leaves a lambda inside as it is, which may be data, and which may have captured any variable
    /// </summary>
    protected override Expression VisitLambda<T>(Expression<T> node)
    {
        outermost = 0;
        return node;
    }

    protected override Expression VisitParameter(ParameterExpression node)
    {
        if (depths.TryGetValue(node, out var declared))
            outermost = Math.Min(outermost, declared);
        return node;
    }
}
