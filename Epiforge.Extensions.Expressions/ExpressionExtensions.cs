namespace Epiforge.Extensions.Expressions;

/// <summary>
/// Provides methods which make expression trees of others
/// </summary>
public static class ExpressionExtensions
{
    /// <summary>
    /// Makes an expression tree which calls other methods in the place of some
    /// </summary>
    /// <param name="expression">The expression tree, which stays as it is</param>
    /// <param name="substitutions">The methods to replace, each with the one to call instead</param>
    /// <returns>The tree with the other methods, or the same tree if it calls none of those to replace</returns>
    /// <remarks>
    /// Operators, conversions, comparisons of a <c>switch</c> and what adds elements to a new collection are methods as well. An expression which is a constant of another is looked through, too. If the other method belongs to a type which the target isn't known to be, the target is converted.
    /// </remarks>
    /// <exception cref="ArgumentException">A method takes or returns something else than the one it is to replace</exception>
    /// <exception cref="InsufficientExecutionStackException"><paramref name="expression"/> is nested too deeply for the stack of the calling thread</exception>
    public static Expression SubstituteMethods(this Expression expression, params (MethodInfo replace, MethodInfo substitution)[] substitutions)
    {
        ArgumentNullException.ThrowIfNull(expression);
        ArgumentNullException.ThrowIfNull(substitutions);
        foreach (var (replace, substitution) in substitutions)
            if (replace.ReturnType != substitution.ReturnType || !replace.GetParameters().Select(parameter => parameter.ParameterType).SequenceEqual(substitution.GetParameters().Select(parameter => parameter.ParameterType)))
                throw new ArgumentException($"{substitution} takes or returns something else than {replace}", nameof(substitutions));
        return new Substituter(substitutions).Visit(expression);
    }

    sealed class Substituter((MethodInfo Replace, MethodInfo Substitution)[] substitutions) :
        ExpressionVisitor
    {
        /// <summary>
        /// Whether two are the same method, by whichever type that inherits it they were reached
        /// </summary>
        static bool AreSame(MethodInfo one, MethodInfo other) =>
            one == other || one.DeclaringType == other.DeclaringType && one.ReflectedType != other.ReflectedType && one.HasSameMetadataDefinitionAs(other) && one.GetGenericArguments().SequenceEqual(other.GetGenericArguments());

        [return: NotNullIfNotNull(nameof(method))]
        MethodInfo? For(MethodInfo? method)
        {
            foreach (var (replace, substitution) in substitutions)
                if (method is not null && AreSame(replace, method))
                    return substitution;
            return method;
        }

        [return: NotNullIfNotNull(nameof(node))]
        public override Expression? Visit(Expression? node)
        {
            RuntimeHelpers.EnsureSufficientExecutionStack();
            return base.Visit(node);
        }

        protected override Expression VisitBinary(BinaryExpression node)
        {
            var visited = (BinaryExpression)base.VisitBinary(node);
            var method = For(node.Method);
            return method == node.Method ? visited : Expression.MakeBinary(visited.NodeType, visited.Left, visited.Right, visited.IsLiftedToNull, method, visited.Conversion);
        }

        protected override Expression VisitConstant(ConstantExpression node) =>
            node.Value is Expression held && Visit(held) is var other && other != held ? Expression.Constant(other, node.Type) : node;

        protected override ElementInit VisitElementInit(ElementInit node)
        {
            var visited = base.VisitElementInit(node);
            var method = For(node.AddMethod);
            return method == node.AddMethod ? visited : Expression.ElementInit(method, visited.Arguments);
        }

        protected override Expression VisitMethodCall(MethodCallExpression node)
        {
            var visited = (MethodCallExpression)base.VisitMethodCall(node);
            var method = For(node.Method);
            if (method == node.Method)
                return visited;
            var target = visited.Object is { } known && !method.DeclaringType!.IsAssignableFrom(known.Type) ? Expression.Convert(known, method.DeclaringType) : visited.Object;
            return Expression.Call(target, method, visited.Arguments);
        }

        [UnconditionalSuppressMessage("AOT", "IL3050", Justification = "It makes again what there is already, with the same types")]
        protected override Expression VisitSwitch(SwitchExpression node)
        {
            var visited = (SwitchExpression)base.VisitSwitch(node);
            var method = For(node.Comparison);
            return method == node.Comparison ? visited : Expression.Switch(visited.Type, visited.SwitchValue, visited.DefaultBody, method, visited.Cases);
        }

        protected override Expression VisitUnary(UnaryExpression node)
        {
            var visited = (UnaryExpression)base.VisitUnary(node);
            var method = For(node.Method);
            return method == node.Method ? visited : Expression.MakeUnary(visited.NodeType, visited.Operand, visited.Type, method);
        }
    }
}
