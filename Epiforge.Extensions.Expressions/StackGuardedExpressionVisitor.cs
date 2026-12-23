namespace Epiforge.Extensions.Expressions;

/// <summary>
/// Visits an expression, refusing one nested too deeply for what is left of the thread's stack
/// </summary>
abstract class StackGuardedExpressionVisitor :
    ExpressionVisitor
{
    [return: NotNullIfNotNull(nameof(node))]
    public override Expression? Visit(Expression? node)
    {
        StackRoom.Ensure();
        return base.Visit(node);
    }

    /// <remarks>
    /// Bindings nested within others are visited without <see cref="Visit(Expression?)"/> being called between them
    /// </remarks>
    protected override MemberBinding VisitMemberBinding(MemberBinding node)
    {
        StackRoom.Ensure();
        return base.VisitMemberBinding(node);
    }
}
