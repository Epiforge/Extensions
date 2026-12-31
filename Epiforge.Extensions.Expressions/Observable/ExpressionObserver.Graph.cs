namespace Epiforge.Extensions.Expressions.Observable;

public sealed partial class ExpressionObserver
{
    #region Cache Comparers

    class ConstantExpressionExpressionEqualityComparer :
        IEqualityComparer<ConstantExpression>
    {
        public static ConstantExpressionExpressionEqualityComparer Default { get; } = new();

        public bool Equals(ConstantExpression? x, ConstantExpression? y) =>
            ExpressionEqualityComparer.Default.Equals(x?.Value as Expression, y?.Value as Expression);

        public int GetHashCode(ConstantExpression obj) =>
            obj.Value is Expression expression ? ExpressionEqualityComparer.Default.GetHashCode(expression) : 0;
    }

    #endregion Cache Comparers

    static readonly ConcurrentDictionary<MethodInfo, PropertyInfo?> propertyGetMethodToProperty = new();

    [UnconditionalSuppressMessage("Trimming", "IL2075", Justification = "A get method reaches here from the caller's expression; were its property trimmed away, the call is observed as the method call it is, which re-evaluates when its object changes rather than when the property announces")]
    static PropertyInfo? GetPropertyFromGetMethod(MethodInfo getMethod) =>
        getMethod.DeclaringType?.GetProperties().FirstOrDefault(property => property.GetMethod == getMethod);

    [UnconditionalSuppressMessage("AOT", "IL3050", Justification = "Rebuilds a node the caller's expression already contains, with the same types and members, so whatever this needs the caller's own expression needed first")]
    [UnconditionalSuppressMessage("Trimming", "IL2026", Justification = "Rebuilds a node the caller's expression already contains, with the same types and members, so whatever this needs the caller's own expression needed first")]
    static Expression ReplaceParameters(Dictionary<ParameterExpression, ConstantExpression> parameterTranslation, bool refusesByRefLike, Expression expression)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        if (refusesByRefLike && expression is not null && expression.Type.IsByRefLike)
            throw new NotSupportedException($"{expression} is of the by-ref-like type {expression.Type}, whose value no observation on the graph can hold");
        switch (expression)
        {
            case BinaryExpression binaryExpression:
                var left = ReplaceParameters(parameterTranslation, refusesByRefLike, binaryExpression.Left);
                var right = ReplaceParameters(parameterTranslation, refusesByRefLike, binaryExpression.Right);
                var conversion = binaryExpression.Conversion is { } binaryExpressionConversion ? binaryExpressionConversion : null;
                return ReferenceEquals(left, binaryExpression.Left) && ReferenceEquals(right, binaryExpression.Right) && ReferenceEquals(conversion, binaryExpression.Conversion) ? binaryExpression : Expression.MakeBinary(binaryExpression.NodeType, left, right, binaryExpression.IsLiftedToNull, binaryExpression.Method, conversion);
            case ConditionalExpression conditionalExpression:
                var test = ReplaceParameters(parameterTranslation, refusesByRefLike, conditionalExpression.Test);
                var ifTrue = ReplaceParameters(parameterTranslation, refusesByRefLike, conditionalExpression.IfTrue);
                var ifFalse = ReplaceParameters(parameterTranslation, refusesByRefLike, conditionalExpression.IfFalse);
                return ReferenceEquals(test, conditionalExpression.Test) && ReferenceEquals(ifTrue, conditionalExpression.IfTrue) && ReferenceEquals(ifFalse, conditionalExpression.IfFalse) ? conditionalExpression : Expression.Condition(test, ifTrue, ifFalse, conditionalExpression.Type);
            case ConstantExpression constantExpression:
                return constantExpression;
            case DefaultExpression defaultExpression when defaultExpression.Type != typeof(void):
                return Constant(defaultExpression);
            case InvocationExpression invocationExpression:
                var invoked = ReplaceParameters(parameterTranslation, refusesByRefLike, invocationExpression.Expression);
                var invocationArguments = ReplaceParameters(parameterTranslation, refusesByRefLike, invocationExpression.Arguments);
                return ReferenceEquals(invoked, invocationExpression.Expression) && invocationArguments is null ? invocationExpression : Expression.Invoke(invoked, invocationArguments ?? (IEnumerable<Expression>)invocationExpression.Arguments);
            case IndexExpression indexExpression:
                var indexed = ReplaceParameters(parameterTranslation, refusesByRefLike, indexExpression.Object!);
                var indexArguments = ReplaceParameters(parameterTranslation, refusesByRefLike, indexExpression.Arguments);
                return ReferenceEquals(indexed, indexExpression.Object) && indexArguments is null ? indexExpression : Expression.MakeIndex(indexed, indexExpression.Indexer, indexArguments ?? (IEnumerable<Expression>)indexExpression.Arguments);
            case LambdaExpression lambdaExpression:
                return ReplaceParametersInLambda(parameterTranslation, refusesByRefLike, lambdaExpression);
            case MemberExpression memberExpression:
                var instance = memberExpression.Expression is { } instanceExpression ? ReplaceParameters(parameterTranslation, refusesByRefLike, instanceExpression) : null;
                return ReferenceEquals(instance, memberExpression.Expression) ? memberExpression : Expression.MakeMemberAccess(instance, memberExpression.Member);
            case MemberInitExpression memberInitExpression:
                var initialized = (NewExpression)ReplaceParameters(parameterTranslation, refusesByRefLike, memberInitExpression.NewExpression)!;
                return memberInitExpression.Update(initialized, memberInitExpression.Bindings.Select(binding => ReplaceParameters(parameterTranslation, refusesByRefLike, binding)));
            case ListInitExpression listInitExpression:
                return listInitExpression.Update((NewExpression)ReplaceParameters(parameterTranslation, refusesByRefLike, listInitExpression.NewExpression), listInitExpression.Initializers.Select(initializer => ReplaceParameters(parameterTranslation, refusesByRefLike, initializer)));
            case MethodCallExpression methodCallExpression when SpansOfArrays.Without(methodCallExpression) is { } overArrays:
                return ReplaceParameters(parameterTranslation, refusesByRefLike, overArrays);
            case MethodCallExpression methodCallExpression:
                var callObject = methodCallExpression.Object is { } objectExpression ? ReplaceParameters(parameterTranslation, refusesByRefLike, objectExpression) : null;
                var callArguments = ReplaceParameters(parameterTranslation, refusesByRefLike, methodCallExpression.Arguments);
                if (ReferenceEquals(callObject, methodCallExpression.Object) && callArguments is null)
                    return methodCallExpression;
                return callObject is null ? Expression.Call(methodCallExpression.Method, callArguments ?? (IEnumerable<Expression>)methodCallExpression.Arguments) : Expression.Call(callObject, methodCallExpression.Method, callArguments ?? (IEnumerable<Expression>)methodCallExpression.Arguments);
            case NewArrayExpression newArrayExpression:
                var elements = ReplaceParameters(parameterTranslation, refusesByRefLike, newArrayExpression.Expressions);
                return elements is null ? newArrayExpression : newArrayExpression.Update(elements);
            case NewExpression newExpression:
                if (newExpression.Constructor is null)
                    return newExpression;
                var newArguments = ReplaceParameters(parameterTranslation, refusesByRefLike, newExpression.Arguments);
                if (newArguments is null)
                    return newExpression;
                return newExpression.Members is null ? Expression.New(newExpression.Constructor, newArguments) : Expression.New(newExpression.Constructor, newArguments, newExpression.Members);
            case ParameterExpression parameterExpression:
                return parameterTranslation.TryGetValue(parameterExpression, out var replacement) ? replacement : parameterExpression;
            case TryExpression tryExpression:
                ThrowIfUnobservable(tryExpression);
                var catchBlocks = tryExpression.Handlers;
                var replacedCatchBlocks = new CatchBlock[catchBlocks.Count];
                for (int i = 0, ii = catchBlocks.Count; i < ii; ++i)
                    replacedCatchBlocks[i] = catchBlocks[i] is var catchBlock && IsRethrow(catchBlock.Body) ? catchBlock : catchBlock.Update(null, null, ReplaceParameters(parameterTranslation, refusesByRefLike, catchBlock.Body));
                return tryExpression.Update(ReplaceParameters(parameterTranslation, refusesByRefLike, tryExpression.Body), replacedCatchBlocks, null, null);
            case TypeBinaryExpression typeBinaryExpression:
                var typed = ReplaceParameters(parameterTranslation, refusesByRefLike, typeBinaryExpression.Expression);
                return ReferenceEquals(typed, typeBinaryExpression.Expression) ? typeBinaryExpression : Expression.TypeIs(typed, typeBinaryExpression.TypeOperand);
            case UnaryExpression { NodeType: ExpressionType.Throw, Operand: null }:
                throw new NotSupportedException("A rethrow can be observed only as the whole body of a catch block");
            case UnaryExpression { NodeType: ExpressionType.Quote } quoteExpression:
                return new ParametersInQuotes(parameterTranslation).Visit(quoteExpression);
            case UnaryExpression unaryExpression:
                var operand = ReplaceParameters(parameterTranslation, refusesByRefLike, unaryExpression.Operand);
                return ReferenceEquals(operand, unaryExpression.Operand) ? unaryExpression : Expression.MakeUnary(unaryExpression.NodeType, operand, unaryExpression.Type, unaryExpression.Method);
            default:
                throw new NotSupportedException($"Cannot replace parameters in {expression?.GetType().Name ?? "null expression"}");
        }
    }

    static MemberBinding ReplaceParameters(Dictionary<ParameterExpression, ConstantExpression> parameterTranslation, bool refusesByRefLike, MemberBinding binding) =>
        binding switch
        {
            MemberAssignment assignment => assignment.Update(ReplaceParameters(parameterTranslation, refusesByRefLike, assignment.Expression)),
            MemberMemberBinding inside => inside.Update(inside.Bindings.Select(one => ReplaceParameters(parameterTranslation, refusesByRefLike, one))),
            MemberListBinding list => list.Update(list.Initializers.Select(one => ReplaceParameters(parameterTranslation, refusesByRefLike, one))),
            _ => throw new NotSupportedException($"{binding} is not supported")
        };

    static ElementInit ReplaceParameters(Dictionary<ParameterExpression, ConstantExpression> parameterTranslation, bool refusesByRefLike, ElementInit initializer) =>
        initializer.Update(ReplaceParameters(parameterTranslation, refusesByRefLike, initializer.Arguments) ?? (IEnumerable<Expression>)initializer.Arguments);

    /// <summary>
    /// Replaces parameters in each of a list of expressions, yielding <c>null</c> where none of them changed, so that a node none of whose operands read a replaced parameter is kept rather than rebuilt
    /// </summary>
    static Expression[]? ReplaceParameters(Dictionary<ParameterExpression, ConstantExpression> parameterTranslation, bool refusesByRefLike, IReadOnlyList<Expression> expressions)
    {
        Expression[]? replaced = null;
        for (int i = 0, ii = expressions.Count; i < ii; ++i)
        {
            var expression = expressions[i];
            var replacement = ReplaceParameters(parameterTranslation, refusesByRefLike, expression);
            if (replaced is null && !ReferenceEquals(replacement, expression))
            {
                replaced = new Expression[ii];
                for (var j = 0; j < i; ++j)
                    replaced[j] = expressions[j];
            }
            if (replaced is not null)
                replaced[i] = replacement;
        }
        return replaced;
    }

    /// <summary>
    /// Replaces the parameters of an enclosing lambda which a nested lambda reads, leaving the nested lambda's own parameters to it, so that a lambda the graph invokes is built over the same arguments its enclosing lambda was
    /// </summary>
    [UnconditionalSuppressMessage("AOT", "IL3050", Justification = "Rebuilds a node the caller's expression already contains, with the same types and members, so whatever this needs the caller's own expression needed first")]
    static LambdaExpression ReplaceParametersInLambda(Dictionary<ParameterExpression, ConstantExpression> parameterTranslation, bool refusesByRefLike, LambdaExpression lambdaExpression)
    {
        var parameters = lambdaExpression.Parameters;
        var translation = parameterTranslation;
        for (int i = 0, ii = parameters.Count; i < ii; ++i)
            if (translation.ContainsKey(parameters[i]))
            {
                if (ReferenceEquals(translation, parameterTranslation))
                    translation = new(parameterTranslation);
                translation.Remove(parameters[i]);
            }
        var body = ReplaceParameters(translation, refusesByRefLike, lambdaExpression.Body);
        return ReferenceEquals(body, lambdaExpression.Body) ? lambdaExpression : Expression.Lambda(lambdaExpression.Type, body, lambdaExpression.Name, lambdaExpression.TailCall, parameters);
    }

    internal static bool IsRethrow(Expression expression) =>
        expression is UnaryExpression { NodeType: ExpressionType.Throw, Operand: null };

    internal static bool IsObservable(TryExpression tryExpression)
    {
        if (tryExpression.Finally is not null || tryExpression.Fault is not null)
            return false;
        foreach (var catchBlock in tryExpression.Handlers)
            if (catchBlock.Variable is not null || catchBlock.Filter is not null)
                return false;
        return true;
    }

    static void ThrowIfUnobservable(TryExpression tryExpression)
    {
        if (!IsObservable(tryExpression))
            throw new NotSupportedException("A try expression can be observed only when it has neither a finally nor a fault block and none of its catch blocks has a variable or a filter");
    }

    internal static Expression? ReplaceParametersWithoutOptimization(LambdaExpression lambdaExpression, params object?[] arguments) =>
        ReplaceParametersRefusing(lambdaExpression, false, arguments);

    /// <summary>
    /// Replaces the parameters of a lambda the graph is to observe, without optimizing it, throwing <see cref="NotSupportedException"/> where a node of it is of a by-ref-like type, such as <see cref="ReadOnlySpan{T}"/>, whose value no node of the graph can hold, before any node is built, as the graph refuses every other part it cannot observe; a lambda the graph holds as a constant is not looked into
    /// </summary>
    static Expression? ReplaceParametersOnTheGraph(LambdaExpression lambdaExpression, params object?[] arguments) =>
        ReplaceParametersRefusing(lambdaExpression, true, arguments);

    static Expression? ReplaceParametersRefusing(LambdaExpression lambdaExpression, bool refusesByRefLike, object?[] arguments)
    {
        var parameterTranslation = new Dictionary<ParameterExpression, ConstantExpression>();
        for (var i = 0; i < lambdaExpression.Parameters.Count; ++i)
        {
            var parameter = lambdaExpression.Parameters[i];
            var constant = Expression.Constant(arguments[i], parameter.Type);
            parameterTranslation.Add(parameter, constant);
        }
        return ReplaceParameters(parameterTranslation, refusesByRefLike, lambdaExpression.Body);
    }

    /// <summary>
    /// Throws what building an observation of a lambda throws where the observer refuses a part of it, whatever its arguments, so that a query can refuse a lambda as it is built rather than for each element: the lambda's parameters are replaced by placeholders as a build replaces them by arguments, and then each node is classified as a build classifies it, reaching what a build reaches, which is the operands each observation builds, both branches of a conditional, the body of every catch block but a rethrow, and the body of an invoked lambda over placeholders of its own, but not what a quote holds, which is observed as a constant
    /// </summary>
    internal static void ThrowIfUnobservable(LambdaExpression lambdaExpression, ObservableExpressionWithArms? holdingConstants = null)
    {
        var placeholders = new Dictionary<ParameterExpression, ConstantExpression>();
        foreach (var parameter in lambdaExpression.Parameters)
            placeholders.Add(parameter, Constant(Expression.Default(parameter.Type)));
        ThrowIfUnobservableNode(ReplaceParameters(placeholders, false, lambdaExpression.Body), holdingConstants);
    }

    /// <summary>
    /// Throws what building an observation of a node throws where the observer refuses a part of it, as <see cref="ThrowIfUnobservable(LambdaExpression, ObservableExpressionWithArms?)"/> does of a lambda, and has the node specified, if any, hold each constant reached which the observer listens to
    /// </summary>
    internal static void ThrowIfUnobservableNode(Expression expression, ObservableExpressionWithArms? holdingConstants)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        switch (ObservedAs(expression))
        {
            case BinaryExpression binaryExpression:
                ThrowIfUnobservableNode(binaryExpression.Left, holdingConstants);
                ThrowIfUnobservableNode(binaryExpression.Right, holdingConstants);
                break;
            case ConditionalExpression conditionalExpression:
                ThrowIfUnobservableNode(conditionalExpression.Test, holdingConstants);
                ThrowIfUnobservableNode(conditionalExpression.IfTrue, holdingConstants);
                ThrowIfUnobservableNode(conditionalExpression.IfFalse, holdingConstants);
                break;
            case ConstantExpression constantExpression:
                holdingConstants?.HoldIfListenedTo(constantExpression);
                break;
            case IndexExpression indexExpression:
                ThrowIfUnobservableNode(indexExpression.Object!, holdingConstants);
                ThrowIfUnobservableNodes(indexExpression.Arguments, holdingConstants);
                break;
            case InvocationExpression invocationExpression:
                ObservableInvocationExpression.ThrowIfUnobservable(invocationExpression);
                if (invocationExpression.Expression is LambdaExpression invoked)
                    ThrowIfUnobservable(invoked, holdingConstants);
                else
                    ThrowIfUnobservableNode(invocationExpression.Expression, holdingConstants);
                ThrowIfUnobservableNodes(invocationExpression.Arguments, holdingConstants);
                break;
            case MemberExpression { Expression: { } memberExpressionExpression }:
                ThrowIfUnobservableNode(memberExpressionExpression, holdingConstants);
                break;
            case MemberInitExpression memberInitExpression:
                ThrowIfUnobservableNode(memberInitExpression.NewExpression, holdingConstants);
                foreach (var given in ObservableMemberInitExpression.GivenTo(memberInitExpression))
                    ThrowIfUnobservableNode(given, holdingConstants);
                break;
            case ListInitExpression listInitExpression:
                ThrowIfUnobservableNode(listInitExpression.NewExpression, holdingConstants);
                foreach (var given in ObservableMemberInitExpression.GivenTo(listInitExpression))
                    ThrowIfUnobservableNode(given, holdingConstants);
                break;
            case MethodCallExpression methodCallExpression:
                if (methodCallExpression.Object is { } methodCallExpressionObject)
                    ThrowIfUnobservableNode(methodCallExpressionObject, holdingConstants);
                ThrowIfUnobservableNodes(methodCallExpression.Arguments, holdingConstants);
                break;
            case NewArrayExpression newArrayExpression:
                ThrowIfUnobservableNodes(newArrayExpression.Expressions, holdingConstants);
                break;
            case NewExpression newExpression:
                ThrowIfUnobservableNodes(newExpression.Arguments, holdingConstants);
                break;
            case TryExpression tryExpression:
                ThrowIfUnobservableNode(tryExpression.Body, holdingConstants);
                foreach (var catchBlock in tryExpression.Handlers)
                    if (!IsRethrow(catchBlock.Body))
                        ThrowIfUnobservableNode(catchBlock.Body, holdingConstants);
                break;
            case TypeBinaryExpression typeBinaryExpression:
                ThrowIfUnobservableNode(typeBinaryExpression.Expression, holdingConstants);
                break;
            case UnaryExpression { Operand: { } operand }:
                ThrowIfUnobservableNode(operand, holdingConstants);
                break;
        }
    }

    static void ThrowIfUnobservableNodes(IReadOnlyList<Expression> expressions, ObservableExpressionWithArms? holdingConstants)
    {
        for (int i = 0, ii = expressions.Count; i < ii; ++i)
            ThrowIfUnobservableNode(expressions[i], holdingConstants);
    }

    /// <summary>
    /// Classifies a node as the observer builds an observation of it, yielding the node that observation is of, which is the node given but where a call of a property's get method is observed as a read of the property and a quote as a constant holding what it quotes; a node of a kind the observer cannot observe is refused, as is an assignment, since an observation evaluates its operation over a conversion of each operand, which nothing can be assigned to
    /// </summary>
    static Expression ObservedAs(Expression expression) =>
        expression switch
        {
            BinaryExpression { NodeType: ExpressionType.Assign or ExpressionType.AddAssign or ExpressionType.AddAssignChecked or ExpressionType.AndAssign or ExpressionType.DivideAssign or ExpressionType.ExclusiveOrAssign or ExpressionType.LeftShiftAssign or ExpressionType.ModuloAssign or ExpressionType.MultiplyAssign or ExpressionType.MultiplyAssignChecked or ExpressionType.OrAssign or ExpressionType.PowerAssign or ExpressionType.RightShiftAssign or ExpressionType.SubtractAssign or ExpressionType.SubtractAssignChecked } or UnaryExpression { NodeType: ExpressionType.PreIncrementAssign or ExpressionType.PreDecrementAssign or ExpressionType.PostIncrementAssign or ExpressionType.PostDecrementAssign } => throw new NotSupportedException($"expression type {expression.NodeType} is not supported"),
            BinaryExpression or ConditionalExpression or ConstantExpression or IndexExpression or InvocationExpression or ListInitExpression or MemberExpression or MemberInitExpression or NewExpression or TryExpression => expression,
            MethodCallExpression methodCallExpressionForPropertyGet when propertyGetMethodToProperty.GetOrAdd(methodCallExpressionForPropertyGet.Method, GetPropertyFromGetMethod) is { } property => methodCallExpressionForPropertyGet.Arguments.Count > 0 ? Expression.MakeIndex(methodCallExpressionForPropertyGet.Object!, property, methodCallExpressionForPropertyGet.Arguments) : Expression.MakeMemberAccess(methodCallExpressionForPropertyGet.Object, property),
            MethodCallExpression => expression,
            NewArrayExpression => expression,
            TypeBinaryExpression { NodeType: not ExpressionType.TypeAs } => expression,
            UnaryExpression { NodeType: ExpressionType.Quote } quoteExpression => Expression.Constant(quoteExpression.Operand),
            UnaryExpression => expression,
            _ => throw new NotSupportedException($"expression type {expression.NodeType} is not supported")
        };

    internal readonly SourceNotificationRegistry SourceNotifications = new();

    readonly Dictionary<BinaryExpression, ObservableBinaryExpression> cachedObservableBinaryExpressions = new(ExpressionEqualityComparer.Default);
    readonly Dictionary<ConditionalExpression, ObservableConditionalExpression> cachedObservableConditionalExpressions = new(ExpressionEqualityComparer.Default);
    readonly Dictionary<ConstantExpression, ObservableConstantExpression> cachedObservableConstantExpressionExpressions = new(ConstantExpressionExpressionEqualityComparer.Default);
    readonly Dictionary<ConstantExpression, ObservableConstantExpression> cachedObservableConstantExpressions = new(ExpressionEqualityComparer.Default);
    readonly Dictionary<IndexExpression, ObservableIndexExpression> cachedObservableIndexExpressions = new(ExpressionEqualityComparer.Default);
    readonly Dictionary<InvocationExpression, ObservableInvocationExpression> cachedObservableInvocationExpressions = new(ExpressionEqualityComparer.Default);
    readonly Dictionary<MemberExpression, ObservableMemberExpression> cachedObservableMemberExpressions = new(ExpressionEqualityComparer.Default);
    readonly Dictionary<Expression, ObservableMemberInitExpression> cachedObservableMemberInitExpressions = new(ExpressionEqualityComparer.Default);
    readonly Dictionary<MethodCallExpression, ObservableMethodCallExpression> cachedObservableMethodCallExpressions = new(ExpressionEqualityComparer.Default);
    readonly Dictionary<NewArrayExpression, ObservableNewArrayInitExpression> cachedObservableNewArrayInitExpressions = new(ExpressionEqualityComparer.Default);
    readonly Dictionary<NewExpression, ObservableNewExpression> cachedObservableNewExpressions = new(ExpressionEqualityComparer.Default);
    readonly Dictionary<TryExpression, ObservableTryExpression> cachedObservableTryExpressions = new(ExpressionEqualityComparer.Default);
    readonly Dictionary<TypeBinaryExpression, ObservableTypeBinaryExpression> cachedObservableTypeBinaryExpressions = new(ExpressionEqualityComparer.Default);
    readonly Dictionary<UnaryExpression, ObservableUnaryExpression> cachedObservableUnaryExpressions = new(ExpressionEqualityComparer.Default);
#if IS_NET_9_0_OR_GREATER
    readonly Lock cachedObservableBinaryExpressionsAccess = new();
    readonly Lock cachedObservableConditionalExpressionsAccess = new();
    readonly Lock cachedObservableConstantExpressionsAccess = new();
    readonly Lock cachedObservableIndexExpressionsAccess = new();
    readonly Lock cachedObservableInvocationExpressionsAccess = new();
    readonly Lock cachedObservableMemberExpressionsAccess = new();
    readonly Lock cachedObservableMemberInitExpressionsAccess = new();
    readonly Lock cachedObservableMethodCallExpressionsAccess = new();
    readonly Lock cachedObservableNewArrayInitExpressionsAccess = new();
    readonly Lock cachedObservableNewExpressionsAccess = new();
    readonly Lock cachedObservableTryExpressionsAccess = new();
    readonly Lock cachedObservableTypeBinaryExpressionsAccess = new();
    readonly Lock cachedObservableUnaryExpressionsAccess = new();
#else
    readonly object cachedObservableBinaryExpressionsAccess = new();
    readonly object cachedObservableConditionalExpressionsAccess = new();
    readonly object cachedObservableConstantExpressionsAccess = new();
    readonly object cachedObservableIndexExpressionsAccess = new();
    readonly object cachedObservableInvocationExpressionsAccess = new();
    readonly object cachedObservableMemberExpressionsAccess = new();
    readonly object cachedObservableMemberInitExpressionsAccess = new();
    readonly object cachedObservableMethodCallExpressionsAccess = new();
    readonly object cachedObservableNewArrayInitExpressionsAccess = new();
    readonly object cachedObservableNewExpressionsAccess = new();
    readonly object cachedObservableTryExpressionsAccess = new();
    readonly object cachedObservableTypeBinaryExpressionsAccess = new();
    readonly object cachedObservableUnaryExpressionsAccess = new();
#endif
    /// <summary>
    /// Makes the observer whose graph observes the lambdas of queries which aren't to be observed by the accelerated way
    /// </summary>
    internal ExpressionObserver(CollectionObserver queries) =>
        this.queries = queries;

    [UnconditionalSuppressMessage("Trimming", "IL2072", Justification = "The default of a value type is its instance with every field zeroed, which no constructor makes")]
    static ConstantExpression Constant(DefaultExpression defaultExpression) =>
        Expression.Constant(defaultExpression.Type.IsValueType && Nullable.GetUnderlyingType(defaultExpression.Type) is null ? RuntimeHelpers.GetUninitializedObject(defaultExpression.Type) : null, defaultExpression.Type);

    internal bool IsMethodReturnValueDisposed(MethodInfo method) =>
        Options.IsMethodReturnValueDisposed(method);

    internal void Discard(object? value)
    {
        if (value is IDisposable or IAsyncDisposable)
            Discards.Add(queries, value);
    }

    internal void Report(Exception exception, ObserverFaultKind kind, object? subject) =>
        queries.Report(exception, kind, subject);

    /// <summary>
    /// Yields the node for the body of a lambda with an argument in the place of its parameter
    /// </summary>
    internal ObservableExpression GetObservableExpression(LambdaExpression lambdaExpression, object? argument) =>
        GetObservableExpression(ReplaceParametersOnTheGraph(lambdaExpression, argument)!);

    internal bool ExpressionDisposed(ObservableBinaryExpression observableBinaryExpression)
    {
        lock (cachedObservableBinaryExpressionsAccess)
        {
            var remaining = --observableBinaryExpression.Observations;
            if (remaining < 0)
                throw new InvalidOperationException($"an observation of {observableBinaryExpression.Expression} was released more times than it was acquired");
            if (remaining == 0)
            {
                if (observableBinaryExpression.IsCached)
                    cachedObservableBinaryExpressions.Remove(observableBinaryExpression.BinaryExpression);
                return true;
            }
        }
        return false;
    }

    internal bool ExpressionDisposed(ObservableConditionalExpression observableConditionalExpression)
    {
        lock (cachedObservableConditionalExpressionsAccess)
        {
            var remaining = --observableConditionalExpression.Observations;
            if (remaining < 0)
                throw new InvalidOperationException($"an observation of {observableConditionalExpression.Expression} was released more times than it was acquired");
            if (remaining == 0)
            {
                if (observableConditionalExpression.IsCached)
                    cachedObservableConditionalExpressions.Remove(observableConditionalExpression.ConditionalExpression);
                return true;
            }
        }
        return false;
    }

    internal bool ExpressionDisposed(ObservableConstantExpression observableConstantExpression)
    {
        var cachedExpressions = typeof(Expression).IsAssignableFrom(observableConstantExpression.ConstantExpression.Type) ? cachedObservableConstantExpressionExpressions : cachedObservableConstantExpressions;
        lock (cachedObservableConstantExpressionsAccess)
        {
            var remaining = --observableConstantExpression.Observations;
            if (remaining < 0)
                throw new InvalidOperationException($"an observation of {observableConstantExpression.Expression} was released more times than it was acquired");
            if (remaining == 0)
            {
                if (observableConstantExpression.IsCached)
                    cachedExpressions.Remove(observableConstantExpression.ConstantExpression);
                return true;
            }
        }
        return false;
    }

    internal bool ExpressionDisposed(ObservableIndexExpression observableIndexExpression)
    {
        lock (cachedObservableIndexExpressionsAccess)
        {
            var remaining = --observableIndexExpression.Observations;
            if (remaining < 0)
                throw new InvalidOperationException($"an observation of {observableIndexExpression.Expression} was released more times than it was acquired");
            if (remaining == 0)
            {
                if (observableIndexExpression.IsCached)
                    cachedObservableIndexExpressions.Remove(observableIndexExpression.IndexExpression);
                return true;
            }
        }
        return false;
    }

    internal bool ExpressionDisposed(ObservableInvocationExpression observableInvocationExpression)
    {
        lock (cachedObservableInvocationExpressionsAccess)
        {
            var remaining = --observableInvocationExpression.Observations;
            if (remaining < 0)
                throw new InvalidOperationException($"an observation of {observableInvocationExpression.Expression} was released more times than it was acquired");
            if (remaining == 0)
            {
                if (observableInvocationExpression.IsCached)
                    cachedObservableInvocationExpressions.Remove(observableInvocationExpression.InvocationExpression);
                return true;
            }
        }
        return false;
    }

    internal bool ExpressionDisposed(ObservableMemberExpression observableMemberExpression)
    {
        lock (cachedObservableMemberExpressionsAccess)
        {
            var remaining = --observableMemberExpression.Observations;
            if (remaining < 0)
                throw new InvalidOperationException($"an observation of {observableMemberExpression.Expression} was released more times than it was acquired");
            if (remaining == 0)
            {
                if (observableMemberExpression.IsCached)
                    cachedObservableMemberExpressions.Remove(observableMemberExpression.MemberExpression);
                return true;
            }
        }
        return false;
    }

    internal bool ExpressionDisposed(ObservableMemberInitExpression observableMemberInitExpression)
    {
        lock (cachedObservableMemberInitExpressionsAccess)
        {
            var remaining = --observableMemberInitExpression.Observations;
            if (remaining < 0)
                throw new InvalidOperationException($"an observation of {observableMemberInitExpression.Expression} was released more times than it was acquired");
            if (remaining == 0)
            {
                if (observableMemberInitExpression.IsCached)
                    cachedObservableMemberInitExpressions.Remove(observableMemberInitExpression.Expression);
                return true;
            }
        }
        return false;
    }

    internal bool ExpressionDisposed(ObservableMethodCallExpression observableMethodCallExpression)
    {
        lock (cachedObservableMethodCallExpressionsAccess)
        {
            var remaining = --observableMethodCallExpression.Observations;
            if (remaining < 0)
                throw new InvalidOperationException($"an observation of {observableMethodCallExpression.Expression} was released more times than it was acquired");
            if (remaining == 0)
            {
                if (observableMethodCallExpression.IsCached)
                    cachedObservableMethodCallExpressions.Remove(observableMethodCallExpression.MethodCallExpression);
                return true;
            }
        }
        return false;
    }

    internal bool ExpressionDisposed(ObservableNewArrayInitExpression observableNewArrayInitExpression)
    {
        lock (cachedObservableNewArrayInitExpressionsAccess)
        {
            var remaining = --observableNewArrayInitExpression.Observations;
            if (remaining < 0)
                throw new InvalidOperationException($"an observation of {observableNewArrayInitExpression.Expression} was released more times than it was acquired");
            if (remaining == 0)
            {
                if (observableNewArrayInitExpression.IsCached)
                    cachedObservableNewArrayInitExpressions.Remove(observableNewArrayInitExpression.NewArrayExpression);
                return true;
            }
        }
        return false;
    }

    internal bool ExpressionDisposed(ObservableNewExpression observableNewExpression)
    {
        lock (cachedObservableNewExpressionsAccess)
        {
            var remaining = --observableNewExpression.Observations;
            if (remaining < 0)
                throw new InvalidOperationException($"an observation of {observableNewExpression.Expression} was released more times than it was acquired");
            if (remaining == 0)
            {
                if (observableNewExpression.IsCached)
                    cachedObservableNewExpressions.Remove(observableNewExpression.NewExpression);
                return true;
            }
        }
        return false;
    }

    internal bool ExpressionDisposed(ObservableTryExpression observableTryExpression)
    {
        lock (cachedObservableTryExpressionsAccess)
        {
            var remaining = --observableTryExpression.Observations;
            if (remaining < 0)
                throw new InvalidOperationException($"an observation of {observableTryExpression.Expression} was released more times than it was acquired");
            if (remaining == 0)
            {
                if (observableTryExpression.IsCached)
                    cachedObservableTryExpressions.Remove(observableTryExpression.TryExpression);
                return true;
            }
        }
        return false;
    }

    internal bool ExpressionDisposed(ObservableTypeBinaryExpression observableTypeBinaryExpression)
    {
        lock (cachedObservableTypeBinaryExpressionsAccess)
        {
            var remaining = --observableTypeBinaryExpression.Observations;
            if (remaining < 0)
                throw new InvalidOperationException($"an observation of {observableTypeBinaryExpression.Expression} was released more times than it was acquired");
            if (remaining == 0)
            {
                if (observableTypeBinaryExpression.IsCached)
                    cachedObservableTypeBinaryExpressions.Remove(observableTypeBinaryExpression.TypeBinaryExpression);
                return true;
            }
        }
        return false;
    }

    internal bool ExpressionDisposed(ObservableUnaryExpression observableUnaryExpression)
    {
        lock (cachedObservableUnaryExpressionsAccess)
        {
            var remaining = --observableUnaryExpression.Observations;
            if (remaining < 0)
                throw new InvalidOperationException($"an observation of {observableUnaryExpression.Expression} was released more times than it was acquired");
            if (remaining == 0)
            {
                if (observableUnaryExpression.IsCached)
                    cachedObservableUnaryExpressions.Remove(observableUnaryExpression.UnaryExpression);
                return true;
            }
        }
        return false;
    }

    internal ObservableExpression GetObservableExpression(Expression expression)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        ObservableExpression observableExpression = ObservedAs(expression) switch
        {
            BinaryExpression binaryExpression => GetObservableExpression(binaryExpression),
            ConditionalExpression conditionalExpression => GetObservableExpression(conditionalExpression),
            ConstantExpression constantExpression => GetObservableExpression(constantExpression),
            IndexExpression indexExpression => GetObservableExpression(indexExpression),
            InvocationExpression invocationExpression => GetObservableExpression(invocationExpression),
            MemberExpression memberExpression => GetObservableExpression(memberExpression),
            ListInitExpression or MemberInitExpression => GetObservableInitExpression(expression),
            MethodCallExpression methodCallExpression => GetObservableExpression(methodCallExpression),
            NewArrayExpression newArrayExpression => GetObservableExpression(newArrayExpression),
            NewExpression newExpression => GetObservableExpression(newExpression),
            TryExpression tryExpression => GetObservableExpression(tryExpression),
            TypeBinaryExpression typeBinaryExpression => GetObservableExpression(typeBinaryExpression),
            UnaryExpression unaryExpression => GetObservableExpression(unaryExpression),
            var observed => throw new NotSupportedException($"expression type {observed.NodeType} is not supported")
        };
        return observableExpression;
    }

    /// <summary>
    /// Builds a node before the observer caches it, holding the observation it is built for, so that no thread is handed a node another thread is still building and none waits on one; a node which fails to build is released, tearing down what it built
    /// </summary>
    static void Build(ObservableExpression observableExpression)
    {
        observableExpression.Observations = 1;
        var isBuilt = false;
        try
        {
            observableExpression.Initialize();
            isBuilt = true;
        }
        finally
        {
            if (!isBuilt)
                observableExpression.ReleaseUnbuilt();
        }
    }

    ObservableBinaryExpression GetObservableExpression(BinaryExpression binaryExpression)
    {
        ObservableBinaryExpression? observableBinaryExpression;
        lock (cachedObservableBinaryExpressionsAccess)
        {
            if (cachedObservableBinaryExpressions.TryGetValue(binaryExpression, out observableBinaryExpression))
            {
                ++observableBinaryExpression.Observations;
                return observableBinaryExpression;
            }
        }
        var built = binaryExpression.NodeType switch
        {
            ExpressionType.AndAlso or ExpressionType.OrElse when binaryExpression.Method is not null => new ObservableConditionalLogicalExpression(this, binaryExpression),
            ExpressionType.AndAlso => new ObservableAndAlsoExpression(this, binaryExpression),
            ExpressionType.Coalesce => new ObservableCoalesceExpression(this, binaryExpression),
            ExpressionType.OrElse => new ObservableOrElseExpression(this, binaryExpression),
            _ => new ObservableBinaryExpression(this, binaryExpression)
        };
        Build(built);
        lock (cachedObservableBinaryExpressionsAccess)
        {
            ref var cached = ref CollectionsMarshal.GetValueRefOrAddDefault(cachedObservableBinaryExpressions, binaryExpression, out var exists);
            if (!exists)
            {
                cached = built;
                built.IsCached = true;
                return built;
            }
            observableBinaryExpression = cached!;
            ++observableBinaryExpression.Observations;
        }
        built.Release();
        return observableBinaryExpression;
    }

    ObservableConditionalExpression GetObservableExpression(ConditionalExpression conditionalExpression)
    {
        ObservableConditionalExpression? observableConditionalExpression;
        lock (cachedObservableConditionalExpressionsAccess)
        {
            if (cachedObservableConditionalExpressions.TryGetValue(conditionalExpression, out observableConditionalExpression))
            {
                ++observableConditionalExpression.Observations;
                return observableConditionalExpression;
            }
        }
        var built = new ObservableConditionalExpression(this, conditionalExpression);
        Build(built);
        lock (cachedObservableConditionalExpressionsAccess)
        {
            ref var cached = ref CollectionsMarshal.GetValueRefOrAddDefault(cachedObservableConditionalExpressions, conditionalExpression, out var exists);
            if (!exists)
            {
                cached = built;
                built.IsCached = true;
                return built;
            }
            observableConditionalExpression = cached!;
            ++observableConditionalExpression.Observations;
        }
        built.Release();
        return observableConditionalExpression;
    }

    ObservableConstantExpression GetObservableExpression(ConstantExpression constantExpression)
    {
        ObservableConstantExpression? observableConstantExpression;
        lock (cachedObservableConstantExpressionsAccess)
        {
            var cachedExpressions = typeof(Expression).IsAssignableFrom(constantExpression.Type) ? cachedObservableConstantExpressionExpressions : cachedObservableConstantExpressions;
            if (cachedExpressions.TryGetValue(constantExpression, out observableConstantExpression))
            {
                ++observableConstantExpression.Observations;
                return observableConstantExpression;
            }
        }
        var built = new ObservableConstantExpression(this, constantExpression);
        Build(built);
        lock (cachedObservableConstantExpressionsAccess)
        {
            var cachedExpressions = typeof(Expression).IsAssignableFrom(constantExpression.Type) ? cachedObservableConstantExpressionExpressions : cachedObservableConstantExpressions;
            ref var cached = ref CollectionsMarshal.GetValueRefOrAddDefault(cachedExpressions, constantExpression, out var exists);
            if (!exists)
            {
                cached = built;
                built.IsCached = true;
                return built;
            }
            observableConstantExpression = cached!;
            ++observableConstantExpression.Observations;
        }
        built.Release();
        return observableConstantExpression;
    }

    ObservableIndexExpression GetObservableExpression(IndexExpression indexExpression)
    {
        ObservableIndexExpression? observableIndexExpression;
        lock (cachedObservableIndexExpressionsAccess)
        {
            if (cachedObservableIndexExpressions.TryGetValue(indexExpression, out observableIndexExpression))
            {
                ++observableIndexExpression.Observations;
                return observableIndexExpression;
            }
        }
        var built = new ObservableIndexExpression(this, indexExpression);
        Build(built);
        lock (cachedObservableIndexExpressionsAccess)
        {
            ref var cached = ref CollectionsMarshal.GetValueRefOrAddDefault(cachedObservableIndexExpressions, indexExpression, out var exists);
            if (!exists)
            {
                cached = built;
                built.IsCached = true;
                return built;
            }
            observableIndexExpression = cached!;
            ++observableIndexExpression.Observations;
        }
        built.Release();
        return observableIndexExpression;
    }

    ObservableInvocationExpression GetObservableExpression(InvocationExpression invocationExpression)
    {
        ObservableInvocationExpression? observableInvocationExpression;
        lock (cachedObservableInvocationExpressionsAccess)
        {
            if (cachedObservableInvocationExpressions.TryGetValue(invocationExpression, out observableInvocationExpression))
            {
                ++observableInvocationExpression.Observations;
                return observableInvocationExpression;
            }
        }
        var built = new ObservableInvocationExpression(this, invocationExpression);
        Build(built);
        lock (cachedObservableInvocationExpressionsAccess)
        {
            ref var cached = ref CollectionsMarshal.GetValueRefOrAddDefault(cachedObservableInvocationExpressions, invocationExpression, out var exists);
            if (!exists)
            {
                cached = built;
                built.IsCached = true;
                return built;
            }
            observableInvocationExpression = cached!;
            ++observableInvocationExpression.Observations;
        }
        built.Release();
        return observableInvocationExpression;
    }

    ObservableMemberExpression GetObservableExpression(MemberExpression memberExpression)
    {
        ObservableMemberExpression? observableMemberExpression;
        lock (cachedObservableMemberExpressionsAccess)
        {
            if (cachedObservableMemberExpressions.TryGetValue(memberExpression, out observableMemberExpression))
            {
                ++observableMemberExpression.Observations;
                return observableMemberExpression;
            }
        }
        var built = new ObservableMemberExpression(this, memberExpression);
        Build(built);
        lock (cachedObservableMemberExpressionsAccess)
        {
            ref var cached = ref CollectionsMarshal.GetValueRefOrAddDefault(cachedObservableMemberExpressions, memberExpression, out var exists);
            if (!exists)
            {
                cached = built;
                built.IsCached = true;
                return built;
            }
            observableMemberExpression = cached!;
            ++observableMemberExpression.Observations;
        }
        built.Release();
        return observableMemberExpression;
    }

    ObservableMemberInitExpression GetObservableInitExpression(Expression memberInitExpression)
    {
        ObservableMemberInitExpression? observableInitExpression;
        lock (cachedObservableMemberInitExpressionsAccess)
        {
            if (cachedObservableMemberInitExpressions.TryGetValue(memberInitExpression, out observableInitExpression))
            {
                ++observableInitExpression.Observations;
                return observableInitExpression;
            }
        }
        var built = new ObservableMemberInitExpression(this, memberInitExpression);
        Build(built);
        lock (cachedObservableMemberInitExpressionsAccess)
        {
            ref var cached = ref CollectionsMarshal.GetValueRefOrAddDefault(cachedObservableMemberInitExpressions, memberInitExpression, out var exists);
            if (!exists)
            {
                cached = built;
                built.IsCached = true;
                return built;
            }
            observableInitExpression = cached!;
            ++observableInitExpression.Observations;
        }
        built.Release();
        return observableInitExpression;
    }

    ObservableMethodCallExpression GetObservableExpression(MethodCallExpression methodCallExpression)
    {
        ObservableMethodCallExpression? observableMethodCallExpression;
        lock (cachedObservableMethodCallExpressionsAccess)
        {
            if (cachedObservableMethodCallExpressions.TryGetValue(methodCallExpression, out observableMethodCallExpression))
            {
                ++observableMethodCallExpression.Observations;
                return observableMethodCallExpression;
            }
        }
        var built = new ObservableMethodCallExpression(this, methodCallExpression);
        Build(built);
        lock (cachedObservableMethodCallExpressionsAccess)
        {
            ref var cached = ref CollectionsMarshal.GetValueRefOrAddDefault(cachedObservableMethodCallExpressions, methodCallExpression, out var exists);
            if (!exists)
            {
                cached = built;
                built.IsCached = true;
                return built;
            }
            observableMethodCallExpression = cached!;
            ++observableMethodCallExpression.Observations;
        }
        built.Release();
        return observableMethodCallExpression;
    }

    ObservableNewArrayInitExpression GetObservableExpression(NewArrayExpression newArrayInitExpression)
    {
        ObservableNewArrayInitExpression? observableNewArrayInitExpression;
        lock (cachedObservableNewArrayInitExpressionsAccess)
        {
            if (cachedObservableNewArrayInitExpressions.TryGetValue(newArrayInitExpression, out observableNewArrayInitExpression))
            {
                ++observableNewArrayInitExpression.Observations;
                return observableNewArrayInitExpression;
            }
        }
        var built = new ObservableNewArrayInitExpression(this, newArrayInitExpression);
        Build(built);
        lock (cachedObservableNewArrayInitExpressionsAccess)
        {
            ref var cached = ref CollectionsMarshal.GetValueRefOrAddDefault(cachedObservableNewArrayInitExpressions, newArrayInitExpression, out var exists);
            if (!exists)
            {
                cached = built;
                built.IsCached = true;
                return built;
            }
            observableNewArrayInitExpression = cached!;
            ++observableNewArrayInitExpression.Observations;
        }
        built.Release();
        return observableNewArrayInitExpression;
    }

    ObservableNewExpression GetObservableExpression(NewExpression newExpression)
    {
        ObservableNewExpression? observableNewExpression;
        lock (cachedObservableNewExpressionsAccess)
        {
            if (cachedObservableNewExpressions.TryGetValue(newExpression, out observableNewExpression))
            {
                ++observableNewExpression.Observations;
                return observableNewExpression;
            }
        }
        var built = new ObservableNewExpression(this, newExpression);
        Build(built);
        lock (cachedObservableNewExpressionsAccess)
        {
            ref var cached = ref CollectionsMarshal.GetValueRefOrAddDefault(cachedObservableNewExpressions, newExpression, out var exists);
            if (!exists)
            {
                cached = built;
                built.IsCached = true;
                return built;
            }
            observableNewExpression = cached!;
            ++observableNewExpression.Observations;
        }
        built.Release();
        return observableNewExpression;
    }

    ObservableTryExpression GetObservableExpression(TryExpression tryExpression)
    {
        ThrowIfUnobservable(tryExpression);
        ObservableTryExpression? observableTryExpression;
        lock (cachedObservableTryExpressionsAccess)
        {
            if (cachedObservableTryExpressions.TryGetValue(tryExpression, out observableTryExpression))
            {
                ++observableTryExpression.Observations;
                return observableTryExpression;
            }
        }
        var built = new ObservableTryExpression(this, tryExpression);
        Build(built);
        lock (cachedObservableTryExpressionsAccess)
        {
            ref var cached = ref CollectionsMarshal.GetValueRefOrAddDefault(cachedObservableTryExpressions, tryExpression, out var exists);
            if (!exists)
            {
                cached = built;
                built.IsCached = true;
                return built;
            }
            observableTryExpression = cached!;
            ++observableTryExpression.Observations;
        }
        built.Release();
        return observableTryExpression;
    }

    ObservableTypeBinaryExpression GetObservableExpression(TypeBinaryExpression typeBinaryExpression)
    {
        ObservableTypeBinaryExpression? observableTypeBinaryExpression;
        lock (cachedObservableTypeBinaryExpressionsAccess)
        {
            if (cachedObservableTypeBinaryExpressions.TryGetValue(typeBinaryExpression, out observableTypeBinaryExpression))
            {
                ++observableTypeBinaryExpression.Observations;
                return observableTypeBinaryExpression;
            }
        }
        var built = new ObservableTypeBinaryExpression(this, typeBinaryExpression);
        Build(built);
        lock (cachedObservableTypeBinaryExpressionsAccess)
        {
            ref var cached = ref CollectionsMarshal.GetValueRefOrAddDefault(cachedObservableTypeBinaryExpressions, typeBinaryExpression, out var exists);
            if (!exists)
            {
                cached = built;
                built.IsCached = true;
                return built;
            }
            observableTypeBinaryExpression = cached!;
            ++observableTypeBinaryExpression.Observations;
        }
        built.Release();
        return observableTypeBinaryExpression;
    }

    ObservableUnaryExpression GetObservableExpression(UnaryExpression unaryExpression)
    {
        ObservableUnaryExpression? observableUnaryExpression;
        lock (cachedObservableUnaryExpressionsAccess)
        {
            if (cachedObservableUnaryExpressions.TryGetValue(unaryExpression, out observableUnaryExpression))
            {
                ++observableUnaryExpression.Observations;
                return observableUnaryExpression;
            }
        }
        var built = new ObservableUnaryExpression(this, unaryExpression);
        Build(built);
        lock (cachedObservableUnaryExpressionsAccess)
        {
            ref var cached = ref CollectionsMarshal.GetValueRefOrAddDefault(cachedObservableUnaryExpressions, unaryExpression, out var exists);
            if (!exists)
            {
                cached = built;
                built.IsCached = true;
                return built;
            }
            observableUnaryExpression = cached!;
            ++observableUnaryExpression.Observations;
        }
        built.Release();
        return observableUnaryExpression;
    }
}
