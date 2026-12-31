namespace Epiforge.Extensions.Expressions.Observable.Query;

/// <summary>
/// Knows where what an expression yields comes from, and so whether anybody can announce that it is another
/// </summary>
static class Origins
{
    /// <summary>
    /// Whether an expression is a constant or a captured variable, for which nobody can announce that it is another
    /// </summary>
    internal static bool IsCaptured(Expression node) =>
        node is ConstantExpression { Value: not null } || node is MemberExpression { Expression: { } of, Member: FieldInfo { DeclaringType: { } type } } && (type.IsDefined(typeof(CompilerGeneratedAttribute), false) || typeof(IStrongBox).IsAssignableFrom(type)) && IsCaptured(of);

    /// <summary>
    /// Whether a member is the keys or the values of a dictionary, which change with what is in it, and which it doesn't announce as a property
    /// </summary>
    internal static bool IsOfContents(MemberExpression node) =>
        node.Member.Name is nameof(IDictionary.Keys) or nameof(IDictionary.Values) && typeof(IEnumerable).IsAssignableFrom(node.Expression!.Type);

    /// <summary>
    /// Whether an expression yields a query, which follows what it is made from itself
    /// </summary>
    internal static bool IsQuery(Expression node) =>
        typeof(IObservableQuery).IsAssignableFrom(node.Type);

    /// <summary>
    /// What an entry of an array or a part of a structure belongs to, or the expression itself if it is neither
    /// </summary>
    internal static Expression Of(Expression node) =>
        node switch
        {
            BinaryExpression { NodeType: ExpressionType.ArrayIndex, Left: var whole } => Of(whole),
            IndexExpression { Indexer: null, Object: { } whole } => Of(whole),
            MemberExpression { Expression: { Type.IsValueType: true } whole } => Of(whole),
            MethodCallExpression { Object: { Type.IsArray: true } whole, Method.Name: "Get" } => Of(whole),
            _ => node
        };
}
