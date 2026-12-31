namespace Epiforge.Extensions.Expressions.Observable.Query;

/// <summary>
/// Tells whether a lambda which yields a sequence is a single call or property which is given nothing but its element, what that has, and constants
/// </summary>
/// <remarks>
/// Nothing is made or handed out on the way to it, so all it yields for one element is what that call yields, and may be yielded to several.
/// </remarks>
static class SoleCall
{
    internal static bool Is(Expression body, ExpressionObserverOptions options) =>
        body switch
        {
            UnaryExpression { NodeType: ExpressionType.Convert or ExpressionType.TypeAs, Method: null, Operand: var operand } => Is(operand, options),
            MethodCallExpression { Object: var target, Arguments: var arguments } => target is not { Type.IsArray: true } && (target is null || IsGiven(target, options)) && arguments.All(argument => IsGiven(argument, options)),
            MemberExpression { Member: PropertyInfo, Expression: { } from } => IsGiven(from, options),
            _ => false
        };

    static bool IsGiven(Expression node, ExpressionObserverOptions options) =>
        node switch
        {
            ParameterExpression => true,
            ConstantExpression { Value: var value } => value is not Expression,
            MemberExpression { Expression: { } from } => !options.IsDisposedOf(node) && IsGiven(from, options),
            UnaryExpression { NodeType: ExpressionType.Convert or ExpressionType.TypeAs, Method: null, Operand: var operand } => IsGiven(operand, options),
            _ => false
        };
}
