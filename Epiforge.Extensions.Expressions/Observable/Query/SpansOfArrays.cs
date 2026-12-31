namespace Epiforge.Extensions.Expressions.Observable.Query;

/// <summary>
/// Puts methods which take arrays in the place of those which take spans of them
/// </summary>
/// <remarks>
/// C# writes <c>names.Contains(name)</c> with a span where <c>names</c> is an array. Without dynamic code expressions are interpreted, and the interpreter can't hold a span.
/// </remarks>
static class SpansOfArrays
{
    static readonly MethodInfo areEqual = typeof(SpansOfArrays).GetMethod(nameof(AreEqual), BindingFlags.NonPublic | BindingFlags.Static)!;
    static readonly MethodInfo contains = typeof(SpansOfArrays).GetMethod(nameof(Contains), BindingFlags.NonPublic | BindingFlags.Static)!;

    static bool AreEqual(Array? first, Array? second, object? comparer)
    {
        var (count, those) = (first?.Length ?? 0, ComparerFor(comparer));
        if (count != (second?.Length ?? 0))
            return false;
        for (var i = 0; i < count; ++i)
            if (!those.Equals(first!.GetValue(i), second!.GetValue(i)))
                return false;
        return true;
    }

    /// <summary>
    /// Yields the array which an expression makes a span of, if it does
    /// </summary>
    static Expression? ArrayOf(Expression span) =>
        span switch
        {
            MethodCallExpression { Object: null, Arguments: [{ Type: { IsArray: true } } array], Method.Name: "op_Implicit" } => array,
            UnaryExpression { Method.Name: "op_Implicit", Operand: { Type: { IsArray: true } } array } => array,
            _ => null
        };

    static IEqualityComparer ComparerFor(object? comparer) =>
        comparer switch
        {
            null => EqualityComparer<object>.Default,
            IEqualityComparer those => those,
            _ => throw new NotSupportedException($"{comparer.GetType()} can't compare the elements of an array in an expression where there is no dynamic code; have it implement {typeof(IEqualityComparer)} as well")
        };

    static bool Contains(Array? array, object? value, object? comparer)
    {
        var those = ComparerFor(comparer);
        for (var i = 0; i < (array?.Length ?? 0); ++i)
            if (those.Equals(array!.GetValue(i), value))
                return true;
        return false;
    }

    /// <summary>
    /// Yields the same call without spans, or <c>null</c> if it has none or isn't one of those which LINQ has, too
    /// </summary>
    internal static Expression? Without(MethodCallExpression node)
    {
        if (node.Method.DeclaringType != typeof(MemoryExtensions) || node.Arguments.Count is < 2 or > 3 || ArrayOf(node.Arguments[0]) is not { } first)
            return null;
        var comparer = node.Arguments.Count == 3 ? Expression.Convert(node.Arguments[2], typeof(object)) : (Expression)Expression.Constant(null);
        return node.Method.Name switch
        {
            nameof(MemoryExtensions.Contains) => Expression.Call(contains, Expression.Convert(first, typeof(Array)), Expression.Convert(node.Arguments[1], typeof(object)), comparer),
            nameof(MemoryExtensions.SequenceEqual) when ArrayOf(node.Arguments[1]) is { } second => Expression.Call(areEqual, Expression.Convert(first, typeof(Array)), Expression.Convert(second, typeof(Array)), comparer),
            _ => null
        };
    }
}
