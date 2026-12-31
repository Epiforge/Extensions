namespace Epiforge.Extensions.Expressions;

/// <summary>
/// Tells whether expression trees are equal: of the same nodes in the same places, with the same types and members, whatever their parameters and labels are called
/// </summary>
/// <remarks>
/// Constants are the same only where evaluating them could not tell one from the other. Text and types are compared by value and numbers bit by bit, so that <c>1.0m</c> isn't <c>1.00m</c>. Structures are compared field by field, unless they are boxed and can be changed or the program was compiled ahead of time. Everything else is the same only if it is the same instance.
/// </remarks>
public sealed class ExpressionEqualityComparer :
    IEqualityComparer<Expression>
{
    static readonly ConditionalWeakTable<Expression, Shape> shapes = [];

    /// <summary>
    /// Initializes a new instance of the <see cref="ExpressionEqualityComparer"/> class, which compares just as <see cref="Default"/> does
    /// </summary>
    public ExpressionEqualityComparer()
    {
    }

    /// <summary>
    /// Gets the comparer
    /// </summary>
    public static ExpressionEqualityComparer Default { get; } = new();

    /// <inheritdoc/>
    /// <exception cref="InsufficientExecutionStackException">An expression is nested too deeply for the stack of the calling thread</exception>
    public bool Equals(Expression? x, Expression? y) =>
        ReferenceEquals(x, y) || x is not null && y is not null && ShapeOf(x).Equals(ShapeOf(y));

    /// <summary>
    /// Yields the same for expressions which are equal
    /// </summary>
    /// <exception cref="InsufficientExecutionStackException">The expression is nested too deeply for the stack of the calling thread</exception>
    public int GetHashCode(Expression? obj) =>
        obj is null ? 0 : ShapeOf(obj).GetHashCode();

    static Shape ShapeOf(Expression expression) =>
        shapes.GetValue(expression, static expression => new(ConstantDescriber.Describe(expression)));
}
