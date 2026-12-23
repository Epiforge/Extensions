namespace Epiforge.Extensions.Expressions.Observable;

/// <summary>
/// Represents an observer of expressions
/// </summary>
public class ExpressionObserver :
    IExpressionObserver,
    ILockOwner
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

    static Func<Expression, Expression>? Memoizing(Func<Expression, Expression>? optimizer)
    {
        if (optimizer is null)
            return null;
        var optimized = new ConditionalWeakTable<Expression, Expression>();
        var optimize = new ConditionalWeakTable<Expression, Expression>.CreateValueCallback(optimizer);
        return expression => optimized.GetValue(expression, optimize);
    }

    [UnconditionalSuppressMessage("Trimming", "IL2075", Justification = "A get method reaches here from the caller's expression; were its property trimmed away, the call is observed as the method call it is, which re-evaluates when its object changes rather than when the property announces")]
    static PropertyInfo? GetPropertyFromGetMethod(MethodInfo getMethod) =>
        getMethod.DeclaringType?.GetProperties().FirstOrDefault(property => property.GetMethod == getMethod);

    [UnconditionalSuppressMessage("AOT", "IL3050", Justification = "Rebuilds a node the caller's expression already contains, with the same types and members, so whatever this needs the caller's own expression needed first")]
    [UnconditionalSuppressMessage("Trimming", "IL2026", Justification = "Rebuilds a node the caller's expression already contains, with the same types and members, so whatever this needs the caller's own expression needed first")]
    static Expression ReplaceParameters(Dictionary<ParameterExpression, ConstantExpression> parameterTranslation, bool refusesByRefLike, Expression expression)
    {
        StackRoom.Ensure();
        if (refusesByRefLike && expression is not null && expression.Type.IsByRefLike)
            throw new NotSupportedException($"{expression} is of the by-ref-like type {expression.Type}, whose value no observation on the graph can hold; the shortcut, which observes a lambda of one argument, can observe an expression holding one where it can subscribe directly to the expression's change sources");
        switch (expression)
        {
            case BinaryExpression binaryExpression:
                var left = ReplaceParameters(parameterTranslation, refusesByRefLike, binaryExpression.Left);
                var right = ReplaceParameters(parameterTranslation, refusesByRefLike, binaryExpression.Right);
                var conversion = binaryExpression.Conversion is { } binaryExpressionConversion ? SpanCallsOverArrays.InConversion(binaryExpressionConversion) : null;
                return ReferenceEquals(left, binaryExpression.Left) && ReferenceEquals(right, binaryExpression.Right) && ReferenceEquals(conversion, binaryExpression.Conversion) ? binaryExpression : Expression.MakeBinary(binaryExpression.NodeType, left, right, binaryExpression.IsLiftedToNull, binaryExpression.Method, conversion);
            case ConditionalExpression conditionalExpression:
                var test = ReplaceParameters(parameterTranslation, refusesByRefLike, conditionalExpression.Test);
                var ifTrue = ReplaceParameters(parameterTranslation, refusesByRefLike, conditionalExpression.IfTrue);
                var ifFalse = ReplaceParameters(parameterTranslation, refusesByRefLike, conditionalExpression.IfFalse);
                return ReferenceEquals(test, conditionalExpression.Test) && ReferenceEquals(ifTrue, conditionalExpression.IfTrue) && ReferenceEquals(ifFalse, conditionalExpression.IfFalse) ? conditionalExpression : Expression.Condition(test, ifTrue, ifFalse, conditionalExpression.Type);
            case ConstantExpression constantExpression:
                return constantExpression;
            case DefaultExpression defaultExpression when defaultExpression.Type != typeof(void):
                return InvocationReducer.Constant(defaultExpression);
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
                ObservableMemberInitExpression.ThrowIfUnobservable(memberInitExpression);
                var initialized = (NewExpression)ReplaceParameters(parameterTranslation, refusesByRefLike, memberInitExpression.NewExpression)!;
                var bindings = memberInitExpression.Bindings;
                MemberBinding[]? replacedBindings = null;
                for (int i = 0, ii = bindings.Count; i < ii; ++i)
                {
                    var memberAssignment = (MemberAssignment)bindings[i];
                    var assigned = ReplaceParameters(parameterTranslation, refusesByRefLike, memberAssignment.Expression);
                    if (replacedBindings is null && !ReferenceEquals(assigned, memberAssignment.Expression))
                    {
                        replacedBindings = new MemberBinding[ii];
                        for (var j = 0; j < i; ++j)
                            replacedBindings[j] = bindings[j];
                    }
                    if (replacedBindings is not null)
                        replacedBindings[i] = memberAssignment.Update(assigned);
                }
                return ReferenceEquals(initialized, memberInitExpression.NewExpression) && replacedBindings is null ? memberInitExpression : Expression.MemberInit(initialized, replacedBindings ?? (IEnumerable<MemberBinding>)bindings);
            case MethodCallExpression methodCallExpression when SpanCallsOverArrays.OverArrays(methodCallExpression) is { } overArrays:
                return ReplaceParameters(parameterTranslation, refusesByRefLike, overArrays);
            case MethodCallExpression methodCallExpression:
                var callObject = methodCallExpression.Object is { } objectExpression ? ReplaceParameters(parameterTranslation, refusesByRefLike, objectExpression) : null;
                var callArguments = ReplaceParameters(parameterTranslation, refusesByRefLike, methodCallExpression.Arguments);
                if (ReferenceEquals(callObject, methodCallExpression.Object) && callArguments is null)
                    return methodCallExpression;
                return callObject is null ? Expression.Call(methodCallExpression.Method, callArguments ?? (IEnumerable<Expression>)methodCallExpression.Arguments) : Expression.Call(callObject, methodCallExpression.Method, callArguments ?? (IEnumerable<Expression>)methodCallExpression.Arguments);
            case NewArrayExpression newArrayInitExpression when newArrayInitExpression.NodeType == ExpressionType.NewArrayInit:
                var elements = ReplaceParameters(parameterTranslation, refusesByRefLike, newArrayInitExpression.Expressions);
                return elements is null ? newArrayInitExpression : Expression.NewArrayInit(newArrayInitExpression.Type.GetElementType()!, elements);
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
                return quoteExpression;
            case UnaryExpression unaryExpression:
                var operand = ReplaceParameters(parameterTranslation, refusesByRefLike, unaryExpression.Operand);
                return ReferenceEquals(operand, unaryExpression.Operand) ? unaryExpression : Expression.MakeUnary(unaryExpression.NodeType, operand, unaryExpression.Type, unaryExpression.Method);
            default:
                throw new NotSupportedException($"Cannot replace parameters in {expression?.GetType().Name ?? "null expression"}");
        }
    }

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
            ExpressionDiagramGenerator.NoteConstantSubstitutedForArgument(constant);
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
            placeholders.Add(parameter, InvocationReducer.Constant(Expression.Default(parameter.Type)));
        ThrowIfUnobservableNode(ReplaceParameters(placeholders, false, lambdaExpression.Body), holdingConstants);
    }

    /// <summary>
    /// Throws what building an observation of a node throws where the observer refuses a part of it, as <see cref="ThrowIfUnobservable(LambdaExpression, ObservableExpressionWithArms?)"/> does of a lambda, and has the node specified, if any, hold each constant reached which the observer listens to
    /// </summary>
    internal static void ThrowIfUnobservableNode(Expression expression, ObservableExpressionWithArms? holdingConstants)
    {
        StackRoom.Ensure();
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
                ObservableMemberInitExpression.ThrowIfUnobservable(memberInitExpression);
                ThrowIfUnobservableNode(memberInitExpression.NewExpression, holdingConstants);
                foreach (var binding in memberInitExpression.Bindings)
                    ThrowIfUnobservableNode(((MemberAssignment)binding).Expression, holdingConstants);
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
            BinaryExpression or ConditionalExpression or ConstantExpression or IndexExpression or InvocationExpression or MemberExpression or MemberInitExpression or NewExpression or TryExpression => expression,
            MethodCallExpression methodCallExpressionForPropertyGet when propertyGetMethodToProperty.GetOrAdd(methodCallExpressionForPropertyGet.Method, GetPropertyFromGetMethod) is { } property => methodCallExpressionForPropertyGet.Arguments.Count > 0 ? Expression.MakeIndex(methodCallExpressionForPropertyGet.Object!, property, methodCallExpressionForPropertyGet.Arguments) : Expression.MakeMemberAccess(methodCallExpressionForPropertyGet.Object, property),
            MethodCallExpression => expression,
            NewArrayExpression { NodeType: ExpressionType.NewArrayInit } => expression,
            TypeBinaryExpression { NodeType: not ExpressionType.TypeAs } => expression,
            UnaryExpression { NodeType: ExpressionType.Quote } quoteExpression => Expression.Constant(quoteExpression.Operand),
            UnaryExpression => expression,
            _ => throw new NotSupportedException($"expression type {expression.NodeType} is not supported")
        };

    /// <summary>
    /// Instantiates an expression observer with the default options
    /// </summary>
    public ExpressionObserver() :
        this(new ExpressionObserverOptions())
    {
    }

    /// <summary>
    /// Instantiates an expression observer with the specified options
    /// </summary>
    /// <param name="options">The options</param>
    public ExpressionObserver(ExpressionObserverOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        BlockOnAsyncDisposal = options.BlockOnAsyncDisposal;
        ConstantExpressionsListenForCollectionChanged = options.ConstantExpressionsListenForCollectionChanged;
        ConstantExpressionsListenForDictionaryChanged = options.ConstantExpressionsListenForDictionaryChanged;
        DisposeConstructedObjects = options.DisposeConstructedObjects;
        DisposeStaticMethodReturnValues = options.DisposeStaticMethodReturnValues;
        IsThreadSafe = options.IsThreadSafe;
        MemberExpressionsListenToGeneratedTypesFieldValuesForCollectionChanged = options.MemberExpressionsListenToGeneratedTypesFieldValuesForCollectionChanged;
        MemberExpressionsListenToGeneratedTypesFieldValuesForDictionaryChanged = options.MemberExpressionsListenToGeneratedTypesFieldValuesForDictionaryChanged;
        ObservesElementsDirectly = options.ObservesElementsDirectly;
        Optimizer = Memoizing(options.Optimizer);
        PreferAsyncDisposal = options.PreferAsyncDisposal;
        UseObservationAcceleration = options.UseObservationAcceleration;
        disposeConstructedTypes = [..options.DisposeConstructedTypes.Keys];
        disposeMethodReturnValues = [..SpanCallsOverArrays.WithThosePutInPlace(options.DisposeMethodReturnValues.Keys)];
        ignoredPropertyChangeNotifications = [..options.IgnoredPropertyChangeNotifications.Keys];
        Logger = options.Logger;
        Engine = new(this);
        DirectSubscriptions = Engine.DirectSubscriptions;
        Owed = Engine.Owed;
        SourceNotifications = Engine.SourceNotifications;
        TraceLogger = Engine.TraceLogger;
    }

    internal readonly DirectSubscriptionRegistry DirectSubscriptions;
    /// <summary>
    /// The engine which compiles and builds what this observer observes by subscribing directly to its change sources, holds the registrations with change sources its observations make, and serves the queries of every collection observer using this observer, so that those queries and this observer's own observations share what either compiled and registered
    /// </summary>
    internal readonly DirectEngine Engine;
    /// <summary>
    /// What interrupts of threads kept the engine's observations from doing, which the next thread to use one does again
    /// </summary>
    internal readonly OwedWork Owed;
    internal readonly SourceNotificationRegistry SourceNotifications;

    readonly Dictionary<BinaryExpression, ObservableBinaryExpression> cachedObservableBinaryExpressions = new(ExpressionEqualityComparer.Default);
    readonly Dictionary<ConditionalExpression, ObservableConditionalExpression> cachedObservableConditionalExpressions = new(ExpressionEqualityComparer.Default);
    readonly Dictionary<ConstantExpression, ObservableConstantExpression> cachedObservableConstantExpressionExpressions = new(ConstantExpressionExpressionEqualityComparer.Default);
    readonly Dictionary<ConstantExpression, ObservableConstantExpression> cachedObservableConstantExpressions = new(ExpressionEqualityComparer.Default);
    readonly Dictionary<IndexExpression, ObservableIndexExpression> cachedObservableIndexExpressions = new(ExpressionEqualityComparer.Default);
    readonly Dictionary<InvocationExpression, ObservableInvocationExpression> cachedObservableInvocationExpressions = new(ExpressionEqualityComparer.Default);
    readonly Dictionary<MemberExpression, ObservableMemberExpression> cachedObservableMemberExpressions = new(ExpressionEqualityComparer.Default);
    readonly Dictionary<MemberInitExpression, ObservableMemberInitExpression> cachedObservableMemberInitExpressions = new(ExpressionEqualityComparer.Default);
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
    readonly ImmutableHashSet<(Type type, EquatableList<Type> constuctorParameterTypes)> disposeConstructedTypes;
    readonly ImmutableHashSet<MethodInfo> disposeMethodReturnValues;
    readonly ImmutableHashSet<PropertyInfo> ignoredPropertyChangeNotifications;

    /// <summary>
    /// Occurs when an observation this observer made catches an exception rather than let it leave a change: a handler of its events which threw, the disposal of a value it let go of, an event accessor of an object it listens to, or a defect of the library; it is raised once for each exception, once the call into the library on which it arose has returned and no lock of the library is held, naming the first observation handed out which the work was for, and an exception no handler marks as handled is thrown on the thread pool
    /// </summary>
    public event EventHandler<ExpressionObserverUnhandledExceptionEventArgs>? UnhandledException;

    internal void OnUnhandledException(ExpressionObserverUnhandledExceptionEventArgs e) =>
        UnhandledException?.Invoke(this, e);

    /// <summary>
    /// Reports an exception an observation of this observer caught rather than let it leave a change
    /// </summary>
    internal void Report(Exception exception, ObserverFaultKind kind, object? subject, IObservableExpression observation)
    {
        HousekeepingFaults.Reported(exception, kind, subject);
        ObserverReports.Report(new ExpressionObserverUnhandledExceptionEventArgs(this, exception, kind, subject, observation));
    }

    /// <inheritdoc/>
    public bool BlockOnAsyncDisposal { get; }

    /// <inheritdoc/>
    public int CachedObservableExpressions
    {
        get
        {
            var count = 0;
            using (ObservedLock.Enter(cachedObservableBinaryExpressionsAccess, this, LockKind.Cache))
                count += cachedObservableBinaryExpressions.Count;
            using (ObservedLock.Enter(cachedObservableConditionalExpressionsAccess, this, LockKind.Cache))
                count += cachedObservableConditionalExpressions.Count;
            using (ObservedLock.Enter(cachedObservableConstantExpressionsAccess, this, LockKind.Cache))
            {
                count += cachedObservableConstantExpressionExpressions.Count;
                count += cachedObservableConstantExpressions.Count;
            }
            using (ObservedLock.Enter(cachedObservableIndexExpressionsAccess, this, LockKind.Cache))
                count += cachedObservableIndexExpressions.Count;
            using (ObservedLock.Enter(cachedObservableInvocationExpressionsAccess, this, LockKind.Cache))
                count += cachedObservableInvocationExpressions.Count;
            using (ObservedLock.Enter(cachedObservableMemberExpressionsAccess, this, LockKind.Cache))
                count += cachedObservableMemberExpressions.Count;
            using (ObservedLock.Enter(cachedObservableMemberInitExpressionsAccess, this, LockKind.Cache))
                count += cachedObservableMemberInitExpressions.Count;
            using (ObservedLock.Enter(cachedObservableMethodCallExpressionsAccess, this, LockKind.Cache))
                count += cachedObservableMethodCallExpressions.Count;
            using (ObservedLock.Enter(cachedObservableNewArrayInitExpressionsAccess, this, LockKind.Cache))
                count += cachedObservableNewArrayInitExpressions.Count;
            using (ObservedLock.Enter(cachedObservableNewExpressionsAccess, this, LockKind.Cache))
                count += cachedObservableNewExpressions.Count;
            using (ObservedLock.Enter(cachedObservableTryExpressionsAccess, this, LockKind.Cache))
                count += cachedObservableTryExpressions.Count;
            using (ObservedLock.Enter(cachedObservableTypeBinaryExpressionsAccess, this, LockKind.Cache))
                count += cachedObservableTypeBinaryExpressions.Count;
            using (ObservedLock.Enter(cachedObservableUnaryExpressionsAccess, this, LockKind.Cache))
                count += cachedObservableUnaryExpressions.Count;
            return count;
        }
    }

    /// <inheritdoc/>
    public bool ConstantExpressionsListenForCollectionChanged { get; }

    /// <inheritdoc/>
    public bool ConstantExpressionsListenForDictionaryChanged { get; }

    /// <inheritdoc/>
    public bool DisposeConstructedObjects { get; }

    /// <inheritdoc/>
    public bool DisposeStaticMethodReturnValues { get; }

    /// <inheritdoc/>
    public bool IsThreadSafe { get; }

    /// <inheritdoc/>
    public ILogger? Logger { get; }

    /// <summary>
    /// Gets the logger the observer's own traces are written through, which is <see cref="Logger"/> made unable to throw, so that whether a trace could be written never changes what an observation evaluates to
    /// </summary>
    internal ILogger? TraceLogger { get; }

    ILogger? ILockOwner.DeadlockLogger =>
        TraceLogger;

    bool ILockOwner.WaitsPastInterrupts =>
        true;

    /// <inheritdoc/>
    public bool MemberExpressionsListenToGeneratedTypesFieldValuesForCollectionChanged { get; }

    /// <inheritdoc/>
    public bool MemberExpressionsListenToGeneratedTypesFieldValuesForDictionaryChanged { get; }

    /// <inheritdoc/>
    public bool ObservesElementsDirectly { get; }

    /// <inheritdoc/>
    /// <remarks>
    /// This is the method supplied by the options wrapped in a memoization of its result per expression instance, so that an expression optimized once is not optimized again; it is therefore not reference equal to the method supplied
    /// </remarks>
    public Func<Expression, Expression>? Optimizer { get; }

    /// <inheritdoc/>
    public bool PreferAsyncDisposal { get; }

    /// <inheritdoc/>
    [Obsolete("Use the UseObservationAcceleration property")]
    public bool UseDirectSubscription =>
        UseObservationAcceleration;

    /// <inheritdoc/>
    public bool UseObservationAcceleration { get; }

    /// <inheritdoc/>
    public Task ConditionAsync(Expression<Func<bool>> condition) =>
        ConditionAsync(condition, CancellationToken.None);

    /// <inheritdoc/>
    public Task ConditionAsync(Expression<Func<bool>> condition, CancellationToken cancellationToken)
    {
        var taskCompletionSource = new TaskCompletionSource<object?>(TaskCreationOptions.RunContinuationsAsynchronously);
        IObservableExpression<bool>? observableExpression = null;
        CancellationTokenRegistration registration = default;
        void cancellationTokenCancelled()
        {
            observableExpression.PropertyChanged -= propertyChangedHandler;
            observableExpression.Dispose();
            taskCompletionSource.TrySetCanceled(cancellationToken);
            registration.Dispose();
        }
        void propertyChangedHandler(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(IObservableExpression<>.Evaluation))
            {
                if (observableExpression!.Evaluation.Fault is { } fault)
                {
                    observableExpression.PropertyChanged -= propertyChangedHandler;
                    observableExpression.Dispose();
                    taskCompletionSource!.TrySetException(fault);
                    registration.Dispose();
                }
                else if (observableExpression!.Evaluation.Result)
                {
                    observableExpression.PropertyChanged -= propertyChangedHandler;
                    observableExpression.Dispose();
                    taskCompletionSource!.TrySetResult(null);
                    registration.Dispose();
                }
            }
        }
        if (cancellationToken.CanBeCanceled && cancellationToken.IsCancellationRequested)
            return Task.FromCanceled(cancellationToken);
        observableExpression = Observe(condition);
        observableExpression.PropertyChanged += propertyChangedHandler;
        var (observableExpressionFault, observableExpressionResult) = observableExpression.Evaluation;
        if (observableExpressionFault is not null)
        {
            observableExpression.Dispose();
            return Task.FromException(observableExpressionFault);
        }
        else if (observableExpressionResult)
        {
            observableExpression.Dispose();
            return Task.CompletedTask;
        }
        if (cancellationToken.CanBeCanceled)
            registration = cancellationToken.Register(static state =>
            {
                var (cancelled, reporter) = ((Action, IHousekeepingReporter?))state!;
                OwedInterrupts.HandedOff(cancelled, static cancelled => cancelled(), true, reporter);
            }, ((Action)cancellationTokenCancelled, observableExpression as IHousekeepingReporter));
        return taskCompletionSource.Task;
    }

    internal bool ExpressionDisposed(ObservableBinaryExpression observableBinaryExpression)
    {
        using (ObservedLock.Enter(cachedObservableBinaryExpressionsAccess, this, LockKind.Cache))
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
        using (ObservedLock.Enter(cachedObservableConditionalExpressionsAccess, this, LockKind.Cache))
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
        using (ObservedLock.Enter(cachedObservableConstantExpressionsAccess, this, LockKind.Cache))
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
        using (ObservedLock.Enter(cachedObservableIndexExpressionsAccess, this, LockKind.Cache))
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
        using (ObservedLock.Enter(cachedObservableInvocationExpressionsAccess, this, LockKind.Cache))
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
        using (ObservedLock.Enter(cachedObservableMemberExpressionsAccess, this, LockKind.Cache))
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
        using (ObservedLock.Enter(cachedObservableMemberInitExpressionsAccess, this, LockKind.Cache))
        {
            var remaining = --observableMemberInitExpression.Observations;
            if (remaining < 0)
                throw new InvalidOperationException($"an observation of {observableMemberInitExpression.Expression} was released more times than it was acquired");
            if (remaining == 0)
            {
                if (observableMemberInitExpression.IsCached)
                    cachedObservableMemberInitExpressions.Remove(observableMemberInitExpression.MemberInitExpression);
                return true;
            }
        }
        return false;
    }

    internal bool ExpressionDisposed(ObservableMethodCallExpression observableMethodCallExpression)
    {
        using (ObservedLock.Enter(cachedObservableMethodCallExpressionsAccess, this, LockKind.Cache))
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
        using (ObservedLock.Enter(cachedObservableNewArrayInitExpressionsAccess, this, LockKind.Cache))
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
        using (ObservedLock.Enter(cachedObservableNewExpressionsAccess, this, LockKind.Cache))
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
        using (ObservedLock.Enter(cachedObservableTryExpressionsAccess, this, LockKind.Cache))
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
        using (ObservedLock.Enter(cachedObservableTypeBinaryExpressionsAccess, this, LockKind.Cache))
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
        using (ObservedLock.Enter(cachedObservableUnaryExpressionsAccess, this, LockKind.Cache))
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

    internal ObservableExpression GetObservableExpression(Expression expression, bool deferEvaluation)
    {
        StackRoom.Ensure();
        ObservableExpression observableExpression = ObservedAs(expression) switch
        {
            BinaryExpression binaryExpression => GetObservableExpression(binaryExpression, deferEvaluation),
            ConditionalExpression conditionalExpression => GetObservableExpression(conditionalExpression, deferEvaluation),
            ConstantExpression constantExpression => GetObservableExpression(constantExpression, deferEvaluation),
            IndexExpression indexExpression => GetObservableExpression(indexExpression, deferEvaluation),
            InvocationExpression invocationExpression => GetObservableExpression(invocationExpression, deferEvaluation),
            MemberExpression memberExpression => GetObservableExpression(memberExpression, deferEvaluation),
            MemberInitExpression memberInitExpression => GetObservableExpression(memberInitExpression, deferEvaluation),
            MethodCallExpression methodCallExpression => GetObservableExpression(methodCallExpression, deferEvaluation),
            NewArrayExpression newArrayExpression => GetObservableExpression(newArrayExpression, deferEvaluation),
            NewExpression newExpression => GetObservableExpression(newExpression, deferEvaluation),
            TryExpression tryExpression => GetObservableExpression(tryExpression, deferEvaluation),
            TypeBinaryExpression typeBinaryExpression => GetObservableExpression(typeBinaryExpression, deferEvaluation),
            UnaryExpression unaryExpression => GetObservableExpression(unaryExpression, deferEvaluation),
            var observed => throw new NotSupportedException($"expression type {observed.NodeType} is not supported")
        };
        if (!deferEvaluation)
            observableExpression.EvaluateIfDeferred();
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

    ObservableBinaryExpression GetObservableExpression(BinaryExpression binaryExpression, bool deferEvaluation)
    {
        ObservableBinaryExpression? observableBinaryExpression;
        using (ObservedLock.Enter(cachedObservableBinaryExpressionsAccess, this, LockKind.Cache))
        {
            if (cachedObservableBinaryExpressions.TryGetValue(binaryExpression, out observableBinaryExpression))
            {
                ++observableBinaryExpression.Observations;
                return observableBinaryExpression;
            }
        }
        var built = binaryExpression.NodeType switch
        {
            ExpressionType.AndAlso or ExpressionType.OrElse when binaryExpression.Method is not null => new ObservableConditionalLogicalExpression(this, binaryExpression, deferEvaluation),
            ExpressionType.AndAlso => new ObservableAndAlsoExpression(this, binaryExpression, deferEvaluation),
            ExpressionType.Coalesce => new ObservableCoalesceExpression(this, binaryExpression, deferEvaluation),
            ExpressionType.OrElse => new ObservableOrElseExpression(this, binaryExpression, deferEvaluation),
            _ => new ObservableBinaryExpression(this, binaryExpression, deferEvaluation)
        };
        Build(built);
        using (ObservedLock.Enter(cachedObservableBinaryExpressionsAccess, this, LockKind.Cache))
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

    ObservableConditionalExpression GetObservableExpression(ConditionalExpression conditionalExpression, bool deferEvaluation)
    {
        ObservableConditionalExpression? observableConditionalExpression;
        using (ObservedLock.Enter(cachedObservableConditionalExpressionsAccess, this, LockKind.Cache))
        {
            if (cachedObservableConditionalExpressions.TryGetValue(conditionalExpression, out observableConditionalExpression))
            {
                ++observableConditionalExpression.Observations;
                return observableConditionalExpression;
            }
        }
        var built = new ObservableConditionalExpression(this, conditionalExpression, deferEvaluation);
        Build(built);
        using (ObservedLock.Enter(cachedObservableConditionalExpressionsAccess, this, LockKind.Cache))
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

    ObservableConstantExpression GetObservableExpression(ConstantExpression constantExpression, bool deferEvaluation)
    {
        ObservableConstantExpression? observableConstantExpression;
        using (ObservedLock.Enter(cachedObservableConstantExpressionsAccess, this, LockKind.Cache))
        {
            var cachedExpressions = typeof(Expression).IsAssignableFrom(constantExpression.Type) ? cachedObservableConstantExpressionExpressions : cachedObservableConstantExpressions;
            if (cachedExpressions.TryGetValue(constantExpression, out observableConstantExpression))
            {
                ++observableConstantExpression.Observations;
                return observableConstantExpression;
            }
        }
        var built = new ObservableConstantExpression(this, constantExpression, deferEvaluation);
        Build(built);
        using (ObservedLock.Enter(cachedObservableConstantExpressionsAccess, this, LockKind.Cache))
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

    ObservableIndexExpression GetObservableExpression(IndexExpression indexExpression, bool deferEvaluation)
    {
        ObservableIndexExpression? observableIndexExpression;
        using (ObservedLock.Enter(cachedObservableIndexExpressionsAccess, this, LockKind.Cache))
        {
            if (cachedObservableIndexExpressions.TryGetValue(indexExpression, out observableIndexExpression))
            {
                ++observableIndexExpression.Observations;
                return observableIndexExpression;
            }
        }
        var built = new ObservableIndexExpression(this, indexExpression, deferEvaluation);
        Build(built);
        using (ObservedLock.Enter(cachedObservableIndexExpressionsAccess, this, LockKind.Cache))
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

    ObservableInvocationExpression GetObservableExpression(InvocationExpression invocationExpression, bool deferEvaluation)
    {
        ObservableInvocationExpression? observableInvocationExpression;
        using (ObservedLock.Enter(cachedObservableInvocationExpressionsAccess, this, LockKind.Cache))
        {
            if (cachedObservableInvocationExpressions.TryGetValue(invocationExpression, out observableInvocationExpression))
            {
                ++observableInvocationExpression.Observations;
                return observableInvocationExpression;
            }
        }
        var built = new ObservableInvocationExpression(this, invocationExpression, deferEvaluation);
        Build(built);
        using (ObservedLock.Enter(cachedObservableInvocationExpressionsAccess, this, LockKind.Cache))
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

    ObservableMemberExpression GetObservableExpression(MemberExpression memberExpression, bool deferEvaluation)
    {
        ObservableMemberExpression? observableInvocationExpression;
        using (ObservedLock.Enter(cachedObservableMemberExpressionsAccess, this, LockKind.Cache))
        {
            if (cachedObservableMemberExpressions.TryGetValue(memberExpression, out observableInvocationExpression))
            {
                ++observableInvocationExpression.Observations;
                return observableInvocationExpression;
            }
        }
        var built = new ObservableMemberExpression(this, memberExpression, deferEvaluation);
        Build(built);
        using (ObservedLock.Enter(cachedObservableMemberExpressionsAccess, this, LockKind.Cache))
        {
            ref var cached = ref CollectionsMarshal.GetValueRefOrAddDefault(cachedObservableMemberExpressions, memberExpression, out var exists);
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

    ObservableMemberInitExpression GetObservableExpression(MemberInitExpression memberInitExpression, bool deferEvaluation)
    {
        ObservableMemberInitExpression? observableInvocationExpression;
        using (ObservedLock.Enter(cachedObservableMemberInitExpressionsAccess, this, LockKind.Cache))
        {
            if (cachedObservableMemberInitExpressions.TryGetValue(memberInitExpression, out observableInvocationExpression))
            {
                ++observableInvocationExpression.Observations;
                return observableInvocationExpression;
            }
        }
        var built = new ObservableMemberInitExpression(this, memberInitExpression, deferEvaluation);
        Build(built);
        using (ObservedLock.Enter(cachedObservableMemberInitExpressionsAccess, this, LockKind.Cache))
        {
            ref var cached = ref CollectionsMarshal.GetValueRefOrAddDefault(cachedObservableMemberInitExpressions, memberInitExpression, out var exists);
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

    ObservableMethodCallExpression GetObservableExpression(MethodCallExpression methodCallExpression, bool deferEvaluation)
    {
        ObservableMethodCallExpression? observableMethodCallExpression;
        using (ObservedLock.Enter(cachedObservableMethodCallExpressionsAccess, this, LockKind.Cache))
        {
            if (cachedObservableMethodCallExpressions.TryGetValue(methodCallExpression, out observableMethodCallExpression))
            {
                ++observableMethodCallExpression.Observations;
                return observableMethodCallExpression;
            }
        }
        var built = new ObservableMethodCallExpression(this, methodCallExpression, deferEvaluation);
        Build(built);
        using (ObservedLock.Enter(cachedObservableMethodCallExpressionsAccess, this, LockKind.Cache))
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

    ObservableNewArrayInitExpression GetObservableExpression(NewArrayExpression newArrayInitExpression, bool deferEvaluation)
    {
        ObservableNewArrayInitExpression? observableNewArrayInitExpression;
        using (ObservedLock.Enter(cachedObservableNewArrayInitExpressionsAccess, this, LockKind.Cache))
        {
            if (cachedObservableNewArrayInitExpressions.TryGetValue(newArrayInitExpression, out observableNewArrayInitExpression))
            {
                ++observableNewArrayInitExpression.Observations;
                return observableNewArrayInitExpression;
            }
        }
        var built = new ObservableNewArrayInitExpression(this, newArrayInitExpression, deferEvaluation);
        Build(built);
        using (ObservedLock.Enter(cachedObservableNewArrayInitExpressionsAccess, this, LockKind.Cache))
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

    ObservableNewExpression GetObservableExpression(NewExpression newExpression, bool deferEvaluation)
    {
        ObservableNewExpression? observableNewExpression;
        using (ObservedLock.Enter(cachedObservableNewExpressionsAccess, this, LockKind.Cache))
        {
            if (cachedObservableNewExpressions.TryGetValue(newExpression, out observableNewExpression))
            {
                ++observableNewExpression.Observations;
                return observableNewExpression;
            }
        }
        var built = new ObservableNewExpression(this, newExpression, deferEvaluation);
        Build(built);
        using (ObservedLock.Enter(cachedObservableNewExpressionsAccess, this, LockKind.Cache))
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

    ObservableTryExpression GetObservableExpression(TryExpression tryExpression, bool deferEvaluation)
    {
        ThrowIfUnobservable(tryExpression);
        ObservableTryExpression? observableTryExpression;
        using (ObservedLock.Enter(cachedObservableTryExpressionsAccess, this, LockKind.Cache))
        {
            if (cachedObservableTryExpressions.TryGetValue(tryExpression, out observableTryExpression))
            {
                ++observableTryExpression.Observations;
                return observableTryExpression;
            }
        }
        var built = new ObservableTryExpression(this, tryExpression, deferEvaluation);
        Build(built);
        using (ObservedLock.Enter(cachedObservableTryExpressionsAccess, this, LockKind.Cache))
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

    ObservableTypeBinaryExpression GetObservableExpression(TypeBinaryExpression typeBinaryExpression, bool deferEvaluation)
    {
        ObservableTypeBinaryExpression? observableTypeBinaryExpression;
        using (ObservedLock.Enter(cachedObservableTypeBinaryExpressionsAccess, this, LockKind.Cache))
        {
            if (cachedObservableTypeBinaryExpressions.TryGetValue(typeBinaryExpression, out observableTypeBinaryExpression))
            {
                ++observableTypeBinaryExpression.Observations;
                return observableTypeBinaryExpression;
            }
        }
        var built = new ObservableTypeBinaryExpression(this, typeBinaryExpression, deferEvaluation);
        Build(built);
        using (ObservedLock.Enter(cachedObservableTypeBinaryExpressionsAccess, this, LockKind.Cache))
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

    ObservableUnaryExpression GetObservableExpression(UnaryExpression unaryExpression, bool deferEvaluation)
    {
        ObservableUnaryExpression? observableUnaryExpression;
        using (ObservedLock.Enter(cachedObservableUnaryExpressionsAccess, this, LockKind.Cache))
        {
            if (cachedObservableUnaryExpressions.TryGetValue(unaryExpression, out observableUnaryExpression))
            {
                ++observableUnaryExpression.Observations;
                return observableUnaryExpression;
            }
        }
        var built = new ObservableUnaryExpression(this, unaryExpression, deferEvaluation);
        Build(built);
        using (ObservedLock.Enter(cachedObservableUnaryExpressionsAccess, this, LockKind.Cache))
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

    internal bool IsConstructedTypeDisposed(Type type, EquatableList<Type> constructorParameterTypes) =>
        DisposeConstructedObjects || disposeConstructedTypes.Contains((type, constructorParameterTypes));

    /// <inheritdoc/>
    public bool IsConstructedTypeDisposed(Type type, params Type[] constructorParameterTypes) =>
        IsConstructedTypeDisposed(type, new EquatableList<Type>(constructorParameterTypes));

    /// <inheritdoc/>
    public bool IsConstructedTypeDisposed(ConstructorInfo constructor)
    {
        ArgumentNullException.ThrowIfNull(constructor);
        if (constructor.DeclaringType is not { } declaringType)
            throw new ArgumentException("the constructor specified does not have a declaring type", nameof(constructor));
        return disposeConstructedTypes.Contains((declaringType, new EquatableList<Type>([..constructor.GetParameters().Select(parameterInfo => parameterInfo.ParameterType)])));
    }

    /// <inheritdoc/>
    public bool IsExpressionValueDisposed<T>(Expression<Func<T>> lambda)
    {
        ArgumentNullException.ThrowIfNull(lambda);
        return lambda.Body switch
        {
            BinaryExpression binary when binary.Method is { } method => IsMethodReturnValueDisposed(method),
            IndexExpression index when index.Indexer is { } indexer => IsPropertyValueDisposed(indexer),
            NewExpression @new when @new.Constructor is { } constructor => IsConstructedTypeDisposed(constructor),
            MemberExpression member when member.Member is PropertyInfo property => IsPropertyValueDisposed(property),
            MethodCallExpression methodCallExpressionForPropertyGet when methodCallExpressionForPropertyGet.Method is { } method && ExpressionObserverOptions.PropertyGetMethodToProperty.GetOrAdd(method, ExpressionObserverOptions.GetPropertyFromGetMethod) is { } property => IsPropertyValueDisposed(property),
            MethodCallExpression methodCall when methodCall.Method is { } method => IsMethodReturnValueDisposed(method),
            UnaryExpression unary when unary.Method is { } method => IsMethodReturnValueDisposed(method),
            _ => throw new NotSupportedException($"lambda expression body type {lambda.Body.GetType().Name} is not supported"),
        };
    }

    /// <summary>
    /// Disposes of a value asynchronously and waits for its disposal to finish, on the calling thread when nothing the disposal might resume on belongs to that thread, and otherwise beginning the disposal on a thread-pool thread, since a disposal which resumes on the calling thread's context or scheduler could never finish while that thread waits for it
    /// </summary>
    internal static void DisposeAndWait(IAsyncDisposable asyncDisposable)
    {
        if (SynchronizationContext.Current is null && TaskScheduler.Current == TaskScheduler.Default)
        {
            var disposal = asyncDisposable.DisposeAsync();
            if (disposal.IsCompletedSuccessfully)
                disposal.GetAwaiter().GetResult();
            else
                disposal.AsTask().Wait();
            return;
        }
        DisposeOnThreadPoolAndWait(asyncDisposable);
    }

    /// <summary>
    /// Disposes of a value by whichever disposal interface it implements and these options prefer, without asking whether it ought to be disposed of, which its caller has already decided
    /// </summary>
    internal void DisposeIfPossible(object? value)
    {
        var noted = HousekeepingFaults.Noted;
        try
        {
            if (!PreferAsyncDisposal && value is IDisposable preferredDisposable)
                preferredDisposable.Dispose();
            else if (value is IAsyncDisposable asyncDisposable)
            {
                if (BlockOnAsyncDisposal)
                    DisposeAndWait(asyncDisposable);
                else
                    DisposeOnThreadPool(asyncDisposable);
            }
            else if (value is IDisposable disposable)
                disposable.Dispose();
        }
        catch (Exception ex) when (HousekeepingFaults.Note(ex, ObserverFaultKind.ValueDisposal, value, noted))
        {
            throw;
        }
    }

    /// <summary>
    /// Begins disposing of a value asynchronously on a thread-pool thread without waiting for its disposal to finish, kept apart from the methods which choose how to dispose because the lambda capturing the value would otherwise be allocated on every call to them, including the ones which dispose of nothing
    /// </summary>
    internal static void DisposeOnThreadPool(IAsyncDisposable asyncDisposable) =>
        Task.Run(() => BeginDisposal(asyncDisposable));

    /// <summary>
    /// Begins disposing of a value asynchronously on a thread-pool thread and waits for its disposal to finish, kept apart from <see cref="DisposeAndWait(IAsyncDisposable)"/> because the lambda capturing the value would otherwise be allocated on every call to that method, including the ones which dispose where they are
    /// </summary>
    static void DisposeOnThreadPoolAndWait(IAsyncDisposable asyncDisposable) =>
        Task.Run(() => BeginDisposal(asyncDisposable)).Wait();

    /// <summary>
    /// Begins disposing of a value asynchronously on the thread of the pool it was handed, as work of the library's own there (see <see cref="OwedInterrupts.HandedOff{TState}(TState, Action{TState}, bool, IHousekeepingReporter?)"/>), yielding the rest of its disposal, which an interrupt that ends its beginning leaves undone, faulting the disposal with the interrupt, as the disposal's own task would have been, since the value's disposal is not to be begun twice
    /// </summary>
    static Task BeginDisposal(IAsyncDisposable asyncDisposable)
    {
        var disposal = new StrongBox<(IAsyncDisposable Disposable, Task Remaining)>((asyncDisposable, Task.CompletedTask));
        OwedInterrupts.HandedOff(disposal, static disposal =>
        {
            try
            {
                using (OwedInterrupts.BeginConsumersCode())
                    disposal.Value.Remaining = disposal.Value.Disposable.DisposeAsync().AsTask();
            }
            catch (ThreadInterruptedException interrupt)
            {
                disposal.Value.Remaining = Task.FromException(interrupt);
            }
        }, false, null);
        return disposal.Value.Remaining;
    }

    /// <inheritdoc/>
    public bool IsIgnoredPropertyChangeNotification(PropertyInfo property)
    {
        ArgumentNullException.ThrowIfNull(property);
        return ignoredPropertyChangeNotifications.Contains(property);
    }

    /// <inheritdoc/>
    public bool IsMethodReturnValueDisposed(MethodInfo method)
    {
        ArgumentNullException.ThrowIfNull(method);
        return method.IsStatic && DisposeStaticMethodReturnValues || disposeMethodReturnValues.Contains(method) || method.IsGenericMethod && disposeMethodReturnValues.Contains(ExpressionObserverOptions.GenericMethodToGenericMethodDefinition.GetOrAdd(method, ExpressionObserverOptions.GetGenericMethodDefinitionFromGenericMethod)) || ExpressionObserverOptions.DisposeWhenDiscardedAttributeExistsByMethodInfo.GetOrAdd(method, ExpressionObserverOptions.DisposeWhenDiscardedAttributeExistsByMethodInfoValueFactory);
    }

    /// <inheritdoc/>
    public bool IsPropertyValueDisposed(PropertyInfo property)
    {
        ArgumentNullException.ThrowIfNull(property);
        if (property.GetMethod is not { } getMethod)
            throw new ArgumentException("the property specified does not have a getter", nameof(property));
        return IsMethodReturnValueDisposed(getMethod);
    }

    ScopedObservableExpression<TResult> Observe<TResult>(object?[] arguments, Expression? parameterReplacedExpression, in BuildingObservation building) =>
        building.Reported(this, new ScopedObservableExpression<TResult>(this, parameterReplacedExpression!, GetObservableExpression(parameterReplacedExpression!, false), arguments));

    /// <inheritdoc/>
    [return: DisposeWhenDiscarded]
    public IObservableExpression<TResult> Observe<TResult>(LambdaExpression lambdaExpression, params object?[] arguments)
    {
        ArgumentNullException.ThrowIfNull(lambdaExpression);
        ArgumentNullException.ThrowIfNull(arguments);
        using var call = OwedInterrupts.ThrowFree(null, "a make");
        Owed.TryAgainToRead();
        using var building = new BuildingObservation();
        var parameterReplacedExpression = ReplaceParameters(lambdaExpression, arguments);
        return Observe<TResult>(arguments, parameterReplacedExpression, building);
    }

    /// <inheritdoc/>
    [return: DisposeWhenDiscarded]
    public IObservableExpression<TResult> ObserveWithoutOptimization<TResult>(LambdaExpression lambdaExpression, params object?[] arguments)
    {
        ArgumentNullException.ThrowIfNull(lambdaExpression);
        ArgumentNullException.ThrowIfNull(arguments);
        using var call = OwedInterrupts.ThrowFree(null, "a make");
        Owed.TryAgainToRead();
        using var building = new BuildingObservation();
        var parameterReplacedExpression = ReplaceParametersOnTheGraph(lambdaExpression, arguments);
        return Observe<TResult>(arguments, parameterReplacedExpression, building);
    }

    /// <inheritdoc/>
    [return: DisposeWhenDiscarded]
    public IObservableExpression<TResult> Observe<TResult>(Expression<Func<TResult>> expression) =>
        Observe<TResult>((LambdaExpression)expression);

    /// <inheritdoc/>
    [return: DisposeWhenDiscarded]
    public IObservableExpression<TResult> ObserveWithoutOptimization<TResult>(Expression<Func<TResult>> expression) =>
        ObserveWithoutOptimization<TResult>((LambdaExpression)expression);

    /// <inheritdoc/>
    [return: DisposeWhenDiscarded]
    public IObservableExpression<TArgument, TResult> Observe<TArgument, TResult>(Expression<Func<TArgument, TResult>> expression, TArgument argument)
    {
        ArgumentNullException.ThrowIfNull(expression);
        using var call = OwedInterrupts.ThrowFree(null, "a make");
        Owed.TryAgainToRead();
        using var building = new BuildingObservation();
        if (Engine.DirectObservation<TArgument, TResult>(expression, argument, true) is { } direct)
            return building.Reported(this, direct);
        var parameterReplacedExpression = ReplaceParameters(expression, argument);
        return building.Reported(this, new ScopedObservableExpression<TArgument, TResult>(this, parameterReplacedExpression!, GetObservableExpression(parameterReplacedExpression!, false), argument));
    }

    /// <inheritdoc/>
    [return: DisposeWhenDiscarded]
    public IObservableExpression<TArgument, TResult> ObserveWithoutOptimization<TArgument, TResult>(Expression<Func<TArgument, TResult>> expression, TArgument argument)
    {
        ArgumentNullException.ThrowIfNull(expression);
        using var call = OwedInterrupts.ThrowFree(null, "a make");
        Owed.TryAgainToRead();
        using var building = new BuildingObservation();
        if (Engine.DirectObservation<TArgument, TResult>(expression, argument, false) is { } direct)
            return building.Reported(this, direct);
        var parameterReplacedExpression = ReplaceParametersOnTheGraph(expression, argument);
        return building.Reported(this, new ScopedObservableExpression<TArgument, TResult>(this, parameterReplacedExpression!, GetObservableExpression(parameterReplacedExpression!, false), argument));
    }

    ScopedObservableExpression<TArgument1, TArgument2, TResult> Observe<TArgument1, TArgument2, TResult>(TArgument1 argument1, TArgument2 argument2, Expression? parameterReplacedExpression, in BuildingObservation building) =>
        building.Reported(this, new ScopedObservableExpression<TArgument1, TArgument2, TResult>(this, parameterReplacedExpression!, GetObservableExpression(parameterReplacedExpression!, false), argument1, argument2));

    /// <inheritdoc/>
    [return: DisposeWhenDiscarded]
    public IObservableExpression<TArgument1, TArgument2, TResult> Observe<TArgument1, TArgument2, TResult>(Expression<Func<TArgument1, TArgument2, TResult>> expression, TArgument1 argument1, TArgument2 argument2)
    {
        ArgumentNullException.ThrowIfNull(expression);
        using var call = OwedInterrupts.ThrowFree(null, "a make");
        Owed.TryAgainToRead();
        using var building = new BuildingObservation();
        var parameterReplacedExpression = ReplaceParameters(expression, argument1, argument2);
        return Observe<TArgument1, TArgument2, TResult>(argument1, argument2, parameterReplacedExpression, building);
    }

    /// <inheritdoc/>
    [return: DisposeWhenDiscarded]
    public IObservableExpression<TArgument1, TArgument2, TResult> ObserveWithoutOptimization<TArgument1, TArgument2, TResult>(Expression<Func<TArgument1, TArgument2, TResult>> expression, TArgument1 argument1, TArgument2 argument2)
    {
        ArgumentNullException.ThrowIfNull(expression);
        using var call = OwedInterrupts.ThrowFree(null, "a make");
        Owed.TryAgainToRead();
        using var building = new BuildingObservation();
        var parameterReplacedExpression = ReplaceParametersOnTheGraph(expression, argument1, argument2);
        return Observe<TArgument1, TArgument2, TResult>(argument1, argument2, parameterReplacedExpression, building);
    }

    ScopedObservableExpression<TArgument1, TArgument2, TArgument3, TResult> Observe<TArgument1, TArgument2, TArgument3, TResult>(TArgument1 argument1, TArgument2 argument2, TArgument3 argument3, Expression? parameterReplacedExpression, in BuildingObservation building) =>
        building.Reported(this, new ScopedObservableExpression<TArgument1, TArgument2, TArgument3, TResult>(this, parameterReplacedExpression!, GetObservableExpression(parameterReplacedExpression!, false), argument1, argument2, argument3));

    /// <inheritdoc/>
    [return: DisposeWhenDiscarded]
    public IObservableExpression<TArgument1, TArgument2, TArgument3, TResult> Observe<TArgument1, TArgument2, TArgument3, TResult>(Expression<Func<TArgument1, TArgument2, TArgument3, TResult>> expression, TArgument1 argument1, TArgument2 argument2, TArgument3 argument3)
    {
        ArgumentNullException.ThrowIfNull(expression);
        using var call = OwedInterrupts.ThrowFree(null, "a make");
        Owed.TryAgainToRead();
        using var building = new BuildingObservation();
        var parameterReplacedExpression = ReplaceParameters(expression, argument1, argument2, argument3);
        return Observe<TArgument1, TArgument2, TArgument3, TResult>(argument1, argument2, argument3, parameterReplacedExpression, building);
    }

    /// <inheritdoc/>
    [return: DisposeWhenDiscarded]
    public IObservableExpression<TArgument1, TArgument2, TArgument3, TResult> ObserveWithoutOptimization<TArgument1, TArgument2, TArgument3, TResult>(Expression<Func<TArgument1, TArgument2, TArgument3, TResult>> expression, TArgument1 argument1, TArgument2 argument2, TArgument3 argument3)
    {
        ArgumentNullException.ThrowIfNull(expression);
        using var call = OwedInterrupts.ThrowFree(null, "a make");
        Owed.TryAgainToRead();
        using var building = new BuildingObservation();
        var parameterReplacedExpression = ReplaceParametersOnTheGraph(expression, argument1, argument2, argument3);
        return Observe<TArgument1, TArgument2, TArgument3, TResult>(argument1, argument2, argument3, parameterReplacedExpression, building);
    }

    internal Expression? ReplaceParameters(LambdaExpression lambdaExpression, params object?[] arguments)
    {
        lambdaExpression = (LambdaExpression)(Optimizer?.Invoke(lambdaExpression) ?? lambdaExpression);
        return ReplaceParametersOnTheGraph(lambdaExpression, arguments);
    }
}
