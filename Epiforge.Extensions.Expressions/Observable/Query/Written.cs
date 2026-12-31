namespace Epiforge.Extensions.Expressions.Observable.Query;

/// <summary>
/// The body of a lambda which captures nothing, equal to any other that was written the same
/// </summary>
/// <remarks>
/// It has one parameter, which is all it reads. It knows the nodes which most lambdas are made of, and compares all that tells one from another. A body with any other node, such as a lambda inside, isn't recognized, so it's read each time. Nothing of the app's is asked. The body is held, but not the lambda, and there's nothing in it but types, members and constants which were written there.
/// </remarks>
readonly struct Written :
    IEquatable<Written>
{
    readonly Expression body;
    readonly int hashCode;
    readonly Type reading;

    Written(Expression body, Type reading, int hashCode)
    {
        this.body = body;
        this.hashCode = hashCode;
        this.reading = reading;
    }

    /// <summary>
    /// Yields what a body is recognized by, or null if it can't be
    /// </summary>
    internal static Written? Of(ParameterExpression parameter, Expression body, Type reading)
    {
        var hash = new HashCode();
        hash.Add(reading);
        return TryAdd(ref hash, parameter, body) ? new(body, reading, hash.ToHashCode()) : null;
    }

    static bool AreAlike(Expression? one, Expression? another)
    {
        if (one is null || another is null)
            return ReferenceEquals(one, another);
        if (one.NodeType != another.NodeType || one.Type != another.Type || !RuntimeHelpers.TryEnsureSufficientExecutionStack())
            return false;
        return (one, another) switch
        {
            (ParameterExpression, ParameterExpression) => true,
            (ConstantExpression x, ConstantExpression y) => Equals(x.Value, y.Value),
            (MemberExpression x, MemberExpression y) => x.Member == y.Member && AreAlike(x.Expression, y.Expression),
            (UnaryExpression x, UnaryExpression y) => x.Method == y.Method && AreAlike(x.Operand, y.Operand),
            (BinaryExpression x, BinaryExpression y) => x.Method == y.Method && x.Conversion == y.Conversion && AreAlike(x.Left, y.Left) && AreAlike(x.Right, y.Right),
            (ConditionalExpression x, ConditionalExpression y) => AreAlike(x.Test, y.Test) && AreAlike(x.IfTrue, y.IfTrue) && AreAlike(x.IfFalse, y.IfFalse),
            (MethodCallExpression x, MethodCallExpression y) => x.Method == y.Method && AreAlike(x.Object, y.Object) && AreGivenAlike(x, y),
            (NewExpression x, NewExpression y) => x.Constructor == y.Constructor && AreGivenAlike(x, y),
            _ => false
        };
    }

    static bool AreGivenAlike(IArgumentProvider one, IArgumentProvider another)
    {
        for (var i = 0; i < one.ArgumentCount; ++i)
            if (!AreAlike(one.GetArgument(i), another.GetArgument(i)))
                return false;
        return true;
    }

    public bool Equals(Written other) =>
        hashCode == other.hashCode && reading == other.reading && AreAlike(body, other.body);

    public override bool Equals(object? obj) =>
        obj is Written other && Equals(other);

    public override int GetHashCode() =>
        hashCode;

    /// <summary>
    /// Whether a constant is part of what was written, and not one of the values a lambda captures
    /// </summary>
    internal static bool IsPlain(ConstantExpression node) =>
        node.Value is null or string || node.Type.IsEnum || node.Type.IsPrimitive && node.Type != typeof(double) && node.Type != typeof(float);

    static bool TryAdd(ref HashCode hash, ParameterExpression parameter, Expression? node)
    {
        if (node is null)
            return true;
        if (!RuntimeHelpers.TryEnsureSufficientExecutionStack())
            return false;
        hash.Add((int)node.NodeType);
        hash.Add(node.Type);
        switch (node)
        {
            case ParameterExpression:
                return node == parameter;
            case ConstantExpression constant:
                if (!IsPlain(constant))
                    return false;
                hash.Add(constant.Value);
                return true;
            case MemberExpression member:
                hash.Add(member.Member);
                return TryAdd(ref hash, parameter, member.Expression);
            case UnaryExpression unary:
                hash.Add(unary.Method);
                return TryAdd(ref hash, parameter, unary.Operand);
            case BinaryExpression { Conversion: null } binary:
                hash.Add(binary.Method);
                return TryAdd(ref hash, parameter, binary.Left) && TryAdd(ref hash, parameter, binary.Right);
            case ConditionalExpression conditional:
                return TryAdd(ref hash, parameter, conditional.Test) && TryAdd(ref hash, parameter, conditional.IfTrue) && TryAdd(ref hash, parameter, conditional.IfFalse);
            case MethodCallExpression call:
                hash.Add(call.Method);
                return TryAdd(ref hash, parameter, call.Object) && TryAddGiven(ref hash, parameter, call);
            case NewExpression { Members: null } made:
                hash.Add(made.Constructor);
                return TryAddGiven(ref hash, parameter, made);
            default:
                return false;
        }
    }

    static bool TryAddGiven(ref HashCode hash, ParameterExpression parameter, IArgumentProvider given)
    {
        for (var i = 0; i < given.ArgumentCount; ++i)
            if (!TryAdd(ref hash, parameter, given.GetArgument(i)))
                return false;
        return true;
    }
}
