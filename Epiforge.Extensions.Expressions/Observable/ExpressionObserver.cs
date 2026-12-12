namespace Epiforge.Extensions.Expressions.Observable;

/// <summary>
/// Represents an observer of expressions
/// </summary>
public class ExpressionObserver :
    IExpressionObserver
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
    static Expression ReplaceParameters(Dictionary<ParameterExpression, ConstantExpression> parameterTranslation, Expression expression)
    {
        switch (expression)
        {
            case BinaryExpression binaryExpression:
                var left = ReplaceParameters(parameterTranslation, binaryExpression.Left);
                var right = ReplaceParameters(parameterTranslation, binaryExpression.Right);
                return ReferenceEquals(left, binaryExpression.Left) && ReferenceEquals(right, binaryExpression.Right) ? binaryExpression : Expression.MakeBinary(binaryExpression.NodeType, left, right, binaryExpression.IsLiftedToNull, binaryExpression.Method, binaryExpression.Conversion);
            case ConditionalExpression conditionalExpression:
                var test = ReplaceParameters(parameterTranslation, conditionalExpression.Test);
                var ifTrue = ReplaceParameters(parameterTranslation, conditionalExpression.IfTrue);
                var ifFalse = ReplaceParameters(parameterTranslation, conditionalExpression.IfFalse);
                return ReferenceEquals(test, conditionalExpression.Test) && ReferenceEquals(ifTrue, conditionalExpression.IfTrue) && ReferenceEquals(ifFalse, conditionalExpression.IfFalse) ? conditionalExpression : Expression.Condition(test, ifTrue, ifFalse, conditionalExpression.Type);
            case ConstantExpression constantExpression:
                return constantExpression;
            case DefaultExpression defaultExpression when defaultExpression.Type != typeof(void):
                return InvocationReducer.Constant(defaultExpression);
            case InvocationExpression invocationExpression:
                var invoked = ReplaceParameters(parameterTranslation, invocationExpression.Expression);
                var invocationArguments = ReplaceParameters(parameterTranslation, invocationExpression.Arguments);
                return ReferenceEquals(invoked, invocationExpression.Expression) && invocationArguments is null ? invocationExpression : Expression.Invoke(invoked, invocationArguments ?? (IEnumerable<Expression>)invocationExpression.Arguments);
            case IndexExpression indexExpression:
                var indexed = ReplaceParameters(parameterTranslation, indexExpression.Object!);
                var indexArguments = ReplaceParameters(parameterTranslation, indexExpression.Arguments);
                return ReferenceEquals(indexed, indexExpression.Object) && indexArguments is null ? indexExpression : Expression.MakeIndex(indexed, indexExpression.Indexer, indexArguments ?? (IEnumerable<Expression>)indexExpression.Arguments);
            case LambdaExpression lambdaExpression:
                return ReplaceParametersInLambda(parameterTranslation, lambdaExpression);
            case MemberExpression memberExpression:
                var instance = memberExpression.Expression is { } instanceExpression ? ReplaceParameters(parameterTranslation, instanceExpression) : null;
                return ReferenceEquals(instance, memberExpression.Expression) ? memberExpression : Expression.MakeMemberAccess(instance, memberExpression.Member);
            case MemberInitExpression memberInitExpression:
                var initialized = (NewExpression)ReplaceParameters(parameterTranslation, memberInitExpression.NewExpression)!;
                var bindings = memberInitExpression.Bindings;
                MemberBinding[]? replacedBindings = null;
                for (int i = 0, ii = bindings.Count; i < ii; ++i)
                {
                    var memberAssignment = (MemberAssignment)bindings[i];
                    var assigned = ReplaceParameters(parameterTranslation, memberAssignment.Expression);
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
            case MethodCallExpression methodCallExpression:
                var callObject = methodCallExpression.Object is { } objectExpression ? ReplaceParameters(parameterTranslation, objectExpression) : null;
                var callArguments = ReplaceParameters(parameterTranslation, methodCallExpression.Arguments);
                if (ReferenceEquals(callObject, methodCallExpression.Object) && callArguments is null)
                    return methodCallExpression;
                return callObject is null ? Expression.Call(methodCallExpression.Method, callArguments ?? (IEnumerable<Expression>)methodCallExpression.Arguments) : Expression.Call(callObject, methodCallExpression.Method, callArguments ?? (IEnumerable<Expression>)methodCallExpression.Arguments);
            case NewArrayExpression newArrayInitExpression when newArrayInitExpression.NodeType == ExpressionType.NewArrayInit:
                var elements = ReplaceParameters(parameterTranslation, newArrayInitExpression.Expressions);
                return elements is null ? newArrayInitExpression : Expression.NewArrayInit(newArrayInitExpression.Type.GetElementType()!, elements);
            case NewExpression newExpression:
                if (newExpression.Constructor is null)
                    return newExpression;
                var newArguments = ReplaceParameters(parameterTranslation, newExpression.Arguments);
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
                    replacedCatchBlocks[i] = catchBlocks[i] is var catchBlock && IsRethrow(catchBlock.Body) ? catchBlock : catchBlock.Update(null, null, ReplaceParameters(parameterTranslation, catchBlock.Body));
                return tryExpression.Update(ReplaceParameters(parameterTranslation, tryExpression.Body), replacedCatchBlocks, null, null);
            case TypeBinaryExpression typeBinaryExpression:
                var typed = ReplaceParameters(parameterTranslation, typeBinaryExpression.Expression);
                return ReferenceEquals(typed, typeBinaryExpression.Expression) ? typeBinaryExpression : Expression.TypeIs(typed, typeBinaryExpression.TypeOperand);
            case UnaryExpression { NodeType: ExpressionType.Throw, Operand: null }:
                throw new NotSupportedException("A rethrow can be observed only as the whole body of a catch block");
            case UnaryExpression { NodeType: ExpressionType.Quote } quoteExpression:
                return quoteExpression;
            case UnaryExpression unaryExpression:
                var operand = ReplaceParameters(parameterTranslation, unaryExpression.Operand);
                return ReferenceEquals(operand, unaryExpression.Operand) ? unaryExpression : Expression.MakeUnary(unaryExpression.NodeType, operand, unaryExpression.Type, unaryExpression.Method);
            default:
                throw new NotSupportedException($"Cannot replace parameters in {expression?.GetType().Name ?? "null expression"}");
        }
    }

    /// <summary>
    /// Replaces parameters in each of a list of expressions, yielding <c>null</c> where none of them changed, so that a node none of whose operands read a replaced parameter is kept rather than rebuilt
    /// </summary>
    static Expression[]? ReplaceParameters(Dictionary<ParameterExpression, ConstantExpression> parameterTranslation, IReadOnlyList<Expression> expressions)
    {
        Expression[]? replaced = null;
        for (int i = 0, ii = expressions.Count; i < ii; ++i)
        {
            var expression = expressions[i];
            var replacement = ReplaceParameters(parameterTranslation, expression);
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
    static LambdaExpression ReplaceParametersInLambda(Dictionary<ParameterExpression, ConstantExpression> parameterTranslation, LambdaExpression lambdaExpression)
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
        var body = ReplaceParameters(translation, lambdaExpression.Body);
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

    internal static Expression? ReplaceParametersWithoutOptimization(LambdaExpression lambdaExpression, params object?[] arguments)
    {
        var parameterTranslation = new Dictionary<ParameterExpression, ConstantExpression>();
        for (var i = 0; i < lambdaExpression.Parameters.Count; ++i)
        {
            var parameter = lambdaExpression.Parameters[i];
            var constant = Expression.Constant(arguments[i], parameter.Type);
            ExpressionDiagramGenerator.NoteConstantSubstitutedForArgument(constant);
            parameterTranslation.Add(parameter, constant);
        }
        return ReplaceParameters(parameterTranslation, lambdaExpression.Body);
    }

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
        disposeMethodReturnValues = [..options.DisposeMethodReturnValues.Keys];
        ignoredPropertyChangeNotifications = [..options.IgnoredPropertyChangeNotifications.Keys];
        Logger = options.Logger;
        TraceLogger = options.Logger is { } logger ? new GuardedLogger(logger) : null;
    }

    readonly ConditionalWeakTable<LambdaExpression, DirectEvaluator> compiledLambdas = [];
    readonly ConditionalWeakTable<LambdaExpression, DirectEvaluator> compiledOptimizedLambdas = [];
    DirectSubscriptionAnalyzer? directSubscriptionAnalyzer;

    internal readonly DirectSubscriptionRegistry DirectSubscriptions = new();
    /// <summary>
    /// The listeners of the queries this observer made which observe their elements themselves and have listened to one, each held weakly so that a query let go of without being disposed is not kept alive by its observer
    /// </summary>
    readonly ConditionalWeakTable<Query.IElementListener, object> elementListeners = [];
    internal readonly SourceNotificationRegistry SourceNotifications = new();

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

    /// <inheritdoc/>
    public bool BlockOnAsyncDisposal { get; }

    /// <inheritdoc/>
    public int CachedObservableExpressions
    {
        get
        {
            var count = 0;
            lock (cachedObservableBinaryExpressionsAccess)
                count += cachedObservableBinaryExpressions.Count;
            lock (cachedObservableConditionalExpressionsAccess)
                count += cachedObservableConditionalExpressions.Count;
            lock (cachedObservableConstantExpressionsAccess)
            {
                count += cachedObservableConstantExpressionExpressions.Count;
                count += cachedObservableConstantExpressions.Count;
            }
            lock (cachedObservableIndexExpressionsAccess)
                count += cachedObservableIndexExpressions.Count;
            lock (cachedObservableInvocationExpressionsAccess)
                count += cachedObservableInvocationExpressions.Count;
            lock (cachedObservableMemberExpressionsAccess)
                count += cachedObservableMemberExpressions.Count;
            lock (cachedObservableMemberInitExpressionsAccess)
                count += cachedObservableMemberInitExpressions.Count;
            lock (cachedObservableMethodCallExpressionsAccess)
                count += cachedObservableMethodCallExpressions.Count;
            lock (cachedObservableNewArrayInitExpressionsAccess)
                count += cachedObservableNewArrayInitExpressions.Count;
            lock (cachedObservableNewExpressionsAccess)
                count += cachedObservableNewExpressions.Count;
            lock (cachedObservableTryExpressionsAccess)
                count += cachedObservableTryExpressions.Count;
            lock (cachedObservableTypeBinaryExpressionsAccess)
                count += cachedObservableTypeBinaryExpressions.Count;
            lock (cachedObservableUnaryExpressionsAccess)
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
            registration = cancellationToken.Register(cancellationTokenCancelled);
        return taskCompletionSource.Task;
    }

    /// <summary>
    /// Adds a listener of a query which observes its elements itself to those a change one of them hears past what a handler throws is given again
    /// </summary>
    internal void AddElementListener(Query.IElementListener listener) =>
        elementListeners.AddOrUpdate(listener, listener);

    /// <summary>
    /// Gives a change an element announced, which a listener of a query observing its elements itself heard and which a handler of that query threw for, to every other listener of this observer's queries and to this observer's registrations with the element, since the exception leaves the element's raising of the change before they are called; what they throw is let go of, the exception being thrown being the first, which the listener rethrows
    /// </summary>
    /// <remarks>
    /// What heard the change before the listener which threw hears it again, which finds nothing to have changed. A query which does not hold the element finds no element which is that object and does nothing more
    /// </remarks>
    internal void HearPastThrow(Query.IElementListener thrower, object sender, PropertyChangedEventArgs e)
    {
        foreach (var (listener, _) in elementListeners)
            if (!ReferenceEquals(listener, thrower))
                try
                {
                    listener.HearAgain(sender, e);
                }
                catch
                {
                }
        try
        {
            DirectSubscriptions.HearAgain(sender, e);
        }
        catch
        {
        }
        try
        {
            SourceNotifications.HearAgain(sender, e);
        }
        catch
        {
        }
    }

    /// <summary>
    /// Removes a listener of a query which observes its elements itself from those a change heard past what a handler throws is given again
    /// </summary>
    internal void RemoveElementListener(Query.IElementListener listener) =>
        elementListeners.Remove(listener);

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
                    cachedObservableMemberInitExpressions.Remove(observableMemberInitExpression.MemberInitExpression);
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

    internal ObservableExpression GetObservableExpression(Expression expression, bool deferEvaluation)
    {
        var observableExpression = expression switch
        {
            BinaryExpression binaryExpression => GetObservableExpression(binaryExpression, deferEvaluation),
            ConditionalExpression conditionalExpression => GetObservableExpression(conditionalExpression, deferEvaluation),
            ConstantExpression constantExpression => GetObservableExpression(constantExpression, deferEvaluation),
            IndexExpression indexExpression => GetObservableExpression(indexExpression, deferEvaluation),
            InvocationExpression invocationExpression => GetObservableExpression(invocationExpression, deferEvaluation),
            MemberExpression memberExpression => GetObservableExpression(memberExpression, deferEvaluation),
            MemberInitExpression memberInitExpression => GetObservableExpression(memberInitExpression, deferEvaluation),
            MethodCallExpression methodCallExpressionForPropertyGet when propertyGetMethodToProperty.GetOrAdd(methodCallExpressionForPropertyGet.Method, GetPropertyFromGetMethod) is { } property => GetObservableExpression(methodCallExpressionForPropertyGet.Arguments.Count > 0 ? Expression.MakeIndex(methodCallExpressionForPropertyGet.Object!, property, methodCallExpressionForPropertyGet.Arguments) : Expression.MakeMemberAccess(methodCallExpressionForPropertyGet.Object, property), deferEvaluation),
            MethodCallExpression methodCallExpression => GetObservableExpression(methodCallExpression, deferEvaluation),
            NewArrayExpression newArrayExpression when newArrayExpression.NodeType is ExpressionType.NewArrayInit => GetObservableExpression(newArrayExpression, deferEvaluation),
            NewExpression newExpression => GetObservableExpression(newExpression, deferEvaluation),
            TryExpression tryExpression => GetObservableExpression(tryExpression, deferEvaluation),
            TypeBinaryExpression typeBinaryExpression when typeBinaryExpression.NodeType is not ExpressionType.TypeAs => GetObservableExpression(typeBinaryExpression, deferEvaluation),
            UnaryExpression unaryExpression when unaryExpression.NodeType is ExpressionType.Quote => GetObservableExpression(Expression.Constant(unaryExpression.Operand), deferEvaluation),
            UnaryExpression unaryExpression => GetObservableExpression(unaryExpression, deferEvaluation),
            _ => throw new NotSupportedException($"expression type {expression.NodeType} is not supported")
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
        try
        {
            observableExpression.Initialize();
        }
        catch
        {
            observableExpression.Release();
            throw;
        }
    }

    ObservableBinaryExpression GetObservableExpression(BinaryExpression binaryExpression, bool deferEvaluation)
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
            ExpressionType.AndAlso => new ObservableAndAlsoExpression(this, binaryExpression, deferEvaluation),
            ExpressionType.Coalesce => new ObservableCoalesceExpression(this, binaryExpression, deferEvaluation),
            ExpressionType.OrElse => new ObservableOrElseExpression(this, binaryExpression, deferEvaluation),
            _ => new ObservableBinaryExpression(this, binaryExpression, deferEvaluation)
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

    ObservableConditionalExpression GetObservableExpression(ConditionalExpression conditionalExpression, bool deferEvaluation)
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
        var built = new ObservableConditionalExpression(this, conditionalExpression, deferEvaluation);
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

    ObservableConstantExpression GetObservableExpression(ConstantExpression constantExpression, bool deferEvaluation)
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
        var built = new ObservableConstantExpression(this, constantExpression, deferEvaluation);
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

    ObservableIndexExpression GetObservableExpression(IndexExpression indexExpression, bool deferEvaluation)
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
        var built = new ObservableIndexExpression(this, indexExpression, deferEvaluation);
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

    ObservableInvocationExpression GetObservableExpression(InvocationExpression invocationExpression, bool deferEvaluation)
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
        var built = new ObservableInvocationExpression(this, invocationExpression, deferEvaluation);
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

    ObservableMemberExpression GetObservableExpression(MemberExpression memberExpression, bool deferEvaluation)
    {
        ObservableMemberExpression? observableInvocationExpression;
        lock (cachedObservableMemberExpressionsAccess)
        {
            if (cachedObservableMemberExpressions.TryGetValue(memberExpression, out observableInvocationExpression))
            {
                ++observableInvocationExpression.Observations;
                return observableInvocationExpression;
            }
        }
        var built = new ObservableMemberExpression(this, memberExpression, deferEvaluation);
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
            observableInvocationExpression = cached!;
            ++observableInvocationExpression.Observations;
        }
        built.Release();
        return observableInvocationExpression;
    }

    ObservableMemberInitExpression GetObservableExpression(MemberInitExpression memberInitExpression, bool deferEvaluation)
    {
        ObservableMemberInitExpression? observableInvocationExpression;
        lock (cachedObservableMemberInitExpressionsAccess)
        {
            if (cachedObservableMemberInitExpressions.TryGetValue(memberInitExpression, out observableInvocationExpression))
            {
                ++observableInvocationExpression.Observations;
                return observableInvocationExpression;
            }
        }
        var built = new ObservableMemberInitExpression(this, memberInitExpression, deferEvaluation);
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
            observableInvocationExpression = cached!;
            ++observableInvocationExpression.Observations;
        }
        built.Release();
        return observableInvocationExpression;
    }

    ObservableMethodCallExpression GetObservableExpression(MethodCallExpression methodCallExpression, bool deferEvaluation)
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
        var built = new ObservableMethodCallExpression(this, methodCallExpression, deferEvaluation);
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

    ObservableNewArrayInitExpression GetObservableExpression(NewArrayExpression newArrayInitExpression, bool deferEvaluation)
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
        var built = new ObservableNewArrayInitExpression(this, newArrayInitExpression, deferEvaluation);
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

    ObservableNewExpression GetObservableExpression(NewExpression newExpression, bool deferEvaluation)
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
        var built = new ObservableNewExpression(this, newExpression, deferEvaluation);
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

    ObservableTryExpression GetObservableExpression(TryExpression tryExpression, bool deferEvaluation)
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
        var built = new ObservableTryExpression(this, tryExpression, deferEvaluation);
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

    ObservableTypeBinaryExpression GetObservableExpression(TypeBinaryExpression typeBinaryExpression, bool deferEvaluation)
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
        var built = new ObservableTypeBinaryExpression(this, typeBinaryExpression, deferEvaluation);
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

    ObservableUnaryExpression GetObservableExpression(UnaryExpression unaryExpression, bool deferEvaluation)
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
        var built = new ObservableUnaryExpression(this, unaryExpression, deferEvaluation);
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

    /// <summary>
    /// Begins disposing of a value asynchronously on a thread-pool thread without waiting for its disposal to finish, kept apart from the methods which choose how to dispose because the lambda capturing the value would otherwise be allocated on every call to them, including the ones which dispose of nothing
    /// </summary>
    internal static void DisposeOnThreadPool(IAsyncDisposable asyncDisposable) =>
        Task.Run(async () => await asyncDisposable.DisposeAsync().ConfigureAwait(false));

    /// <summary>
    /// Begins disposing of a value asynchronously on a thread-pool thread and waits for its disposal to finish, kept apart from <see cref="DisposeAndWait(IAsyncDisposable)"/> because the lambda capturing the value would otherwise be allocated on every call to that method, including the ones which dispose where they are
    /// </summary>
    static void DisposeOnThreadPoolAndWait(IAsyncDisposable asyncDisposable) =>
        Task.Run(() => asyncDisposable.DisposeAsync().AsTask()).Wait();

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

    ScopedObservableExpression<TResult> Observe<TResult>(object?[] arguments, Expression? parameterReplacedExpression) =>
        new(this, parameterReplacedExpression!, GetObservableExpression(parameterReplacedExpression!, false), arguments);

    /// <inheritdoc/>
    [return: DisposeWhenDiscarded]
    public IObservableExpression<TResult> Observe<TResult>(LambdaExpression lambdaExpression, params object?[] arguments)
    {
        ArgumentNullException.ThrowIfNull(lambdaExpression);
        ArgumentNullException.ThrowIfNull(arguments);
        var parameterReplacedExpression = ReplaceParameters(lambdaExpression, arguments);
        return Observe<TResult>(arguments, parameterReplacedExpression);
    }

    /// <inheritdoc/>
    [return: DisposeWhenDiscarded]
    public IObservableExpression<TResult> ObserveWithoutOptimization<TResult>(LambdaExpression lambdaExpression, params object?[] arguments)
    {
        ArgumentNullException.ThrowIfNull(lambdaExpression);
        ArgumentNullException.ThrowIfNull(arguments);
        var parameterReplacedExpression = ExpressionObserver.ReplaceParametersWithoutOptimization(lambdaExpression, arguments);
        return Observe<TResult>(arguments, parameterReplacedExpression);
    }

    /// <inheritdoc/>
    [return: DisposeWhenDiscarded]
    public IObservableExpression<TResult> Observe<TResult>(Expression<Func<TResult>> expression) =>
        Observe<TResult>((LambdaExpression)expression);

    /// <inheritdoc/>
    [return: DisposeWhenDiscarded]
    public IObservableExpression<TResult> ObserveWithoutOptimization<TResult>(Expression<Func<TResult>> expression) =>
        ObserveWithoutOptimization<TResult>((LambdaExpression)expression);

    /// <summary>
    /// Compiles a lambda for direct subscription, from the expression the optimizer produces where one is configured and the caller has not asked for it to be left alone, so that both mechanisms observe the same expression; the two forms are cached apart because one lambda can be observed either way
    /// </summary>
    /// <remarks>
    /// An expression which is not eligible is reported to the logger here rather than where it is observed, because this is where the analysis happens and every later observation of the same lambda is a cache hit; a query which observes one predicate for each of a thousand elements therefore reports once. A caller which rebuilds its expression tree for every observation is told every time, which is the honest answer, since it is also paying for an analysis and a compilation every time
    /// </remarks>
    DirectEvaluator CompiledLambda<TArgument, TResult>(Expression<Func<TArgument, TResult>> lambdaExpression, bool optimize)
    {
        var optimizing = optimize && Optimizer is not null;
        var compiled = optimizing ? compiledOptimizedLambdas : compiledLambdas;
        if (compiled.TryGetValue(lambdaExpression, out var evaluator))
            return evaluator;
        var observed = InvocationReducer.Reduce(optimizing ? (LambdaExpression)Optimizer!(lambdaExpression) : lambdaExpression);
        evaluator = Compile<TArgument, TResult>(lambdaExpression, observed, null);
        compiled.AddOrUpdate(lambdaExpression, evaluator);
        return evaluator;
    }

    /// <summary>
    /// Compiles an expression the optimizer and the invocation reducer have finished with, sharing each of its subexpressions which reads none of its parameters and can change, unless it is itself what is shared, which is what being given the shared subexpressions it is says
    /// </summary>
    DirectEvaluator Compile<TArgument, TResult>(LambdaExpression lambdaExpression, LambdaExpression observed, SharedSubexpression? sharing)
    {
        var analyzer = directSubscriptionAnalyzer ??= new DirectSubscriptionAnalyzer(this);
        var plan = analyzer.Plan(observed.Body);
        if (!plan.IsEligible)
        {
            TraceLogger?.LogDebug(EventIds.Epiforge_Extensions_Expressions_ExpressionNotEligibleForDirectSubscription, "{Expression} is not eligible to be observed by subscribing directly to its change sources and will be observed by a graph of observable expressions instead; {IneligibleExpression} is {Ineligibility}", observed, plan.Analysis.IneligibleExpression, plan.Analysis.Ineligibility);
            return DirectEvaluator.Ineligible;
        }
        var observedBody = observed.Body;
        var parameter = observed.Parameters[0];
        SharedSubexpression[] shared = [];
        if (sharing is null && SharedSubexpression.Find(analyzer, observed) is { } found)
        {
            if (analyzer.Plan(found.Body) is { IsEligible: true } sharingPlan && CompileShared(SharedSubexpression.Group(this, found.Components, sharingPlan.Shared)) is { } compiledShared)
            {
                observedBody = found.Body;
                plan = sharingPlan;
                shared = compiledShared;
                TraceLogger?.LogDebug(EventIds.Epiforge_Extensions_Expressions_SubexpressionsShared, "{Expression} shares {Subexpressions}, which read none of its parameters, across its observations", observed, Subexpressions(found.Components));
            }
            else
                TraceLogger?.LogDebug(EventIds.Epiforge_Extensions_Expressions_SubexpressionsNotShared, "{Expression} does not share {Subexpressions}, which read none of its parameters, and each of its observations will evaluate them itself, because with them shared it could not be observed directly", observed, Subexpressions(found.Components));
        }
        var state = Expression.Parameter(typeof(object[]), "state");
        var (linkOffset, reachedOffset, valueOffset) = DirectEvaluator.Offsets(plan.Held.Count + 2 * plan.Recaptured.Count, plan.Links.Count, plan.DeferredGroups.Count);
        var rewriter = new FixedSubexpressionRewriter(state, linkOffset, reachedOffset, valueOffset, plan.DeferredGroups, plan.Links, plan.Held, plan.Recaptured, shared);
        var body = rewriter.Visit(observedBody)!;
        if (sharing is not null)
            body = sharing.Collect(body);
        var fixedSubexpressions = rewriter.FixedSubexpressions;
        var subscriptions = plan.Subscriptions;
        var sites = new DirectSubscriptionSite[subscriptions.Count];
        for (var i = 0; i < sites.Length; ++i)
            sites[i] = Site(subscriptions[i], observedBody, parameter, fixedSubexpressions, valueOffset, plan.Links);
        Func<Delegate>? settlerFactory = null;
        if (plan.Links.Count > 0)
        {
            var linkGroups = new int[plan.Links.Count];
            Array.Fill(linkGroups, -1);
            for (var i = 0; i < sites.Length; ++i)
                if (sites[i].Link is var link && link >= 0 && linkGroups[link] < 0)
                    linkGroups[link] = sites[i].DeferredGroup;
            var settle = rewriter.Settle(observedBody, linkGroups);
            settlerFactory = () => CompileEvaluation<TArgument, object?>(settle, parameter, state);
        }
        for (var i = 0; i < shared.Length; ++i)
        {
            shared[i].ValueOffset = valueOffset + fixedSubexpressions.Count;
            fixedSubexpressions.AddRange(shared[i].Evaluator.FixedSubexpressions);
        }
        for (var i = 0; i < shared.Length; ++i)
            shared[i].Slot = valueOffset + fixedSubexpressions.Count + 2 * i;
        return new DirectEvaluator<TArgument, TResult>(lambdaExpression, CompileEvaluation<TArgument, TResult>(body, parameter, state), [.. fixedSubexpressions], sites, plan.DeferredGroups.Count, plan.Links.Count, settlerFactory, plan.Held, plan.Recaptured.Count, shared, sharing?.ResultType);
    }

    static string Subexpressions(SharedSubexpression.Component[] components) =>
        string.Join(", ", components.Select(component => component.Expression.ToString()));

    /// <summary>
    /// Compiles each shared observation as a lambda of a parameter it never reads, its value carried as an object so that one instantiation serves every type a subexpression can have, while what it is compared and defaulted by is its own type, yielding nothing where one of them cannot be observed directly
    /// </summary>
    SharedSubexpression[]? CompileShared(SharedSubexpression[] shared)
    {
        for (var i = 0; i < shared.Length; ++i)
        {
            if (shared[i].Body.Type.IsValueType)
            {
                if (CompileTypedShared(shared[i]) is not { Sites: not null } typedEvaluator)
                    return null;
                shared[i].Evaluator = typedEvaluator;
                continue;
            }
            var lambdaExpression = Expression.Lambda<Func<object?, object?>>(shared[i].Body, Expression.Parameter(typeof(object), "unread"));
            if (Compile<object?, object?>(lambdaExpression, lambdaExpression, shared[i]) is not { Sites: not null } evaluator)
                return null;
            shared[i].Evaluator = evaluator;
        }
        return shared;
    }

    /// <summary>
    /// Compiles the evaluation of a direct observation into a delegate which takes the observation's state as its second parameter: where the runtime can generate code, by compiling it; otherwise into closures, or, for what closures do not cover, into an interpreted delegate, two parameters being the most a runtime without dynamic code can give one without emitting a thunk
    /// </summary>
    static Func<TArgument, object?[], TResult> CompileEvaluation<TArgument, TResult>(Expression body, ParameterExpression argument, ParameterExpression state)
    {
#if IS_NET_8_0_OR_GREATER
        if (!RuntimeFeature.IsDynamicCodeSupported && ClosureCompiler.TryCompile(body, [argument, state]) is { } closures)
            return (evaluatedArgument, evaluatedState) => (TResult)closures.Invoke(evaluatedArgument, evaluatedState)!;
#endif
        return Expression.Lambda<Func<TArgument, object?[], TResult>>(body, argument, state).Compile();
    }

    static DirectSubscriptionSite Site(DirectSubscription subscription, Expression body, ParameterExpression parameter, List<Expression> fixedSubexpressions, int valueOffset, IReadOnlyList<Expression> links)
    {
        var source = subscription.Source!;
        var forcesNotification = ReferenceEquals(source, body);
        for (int i = 0, ii = links.Count; i < ii; ++i)
            if (ReferenceEquals(links[i], source))
                return new(subscription, DirectSubscriptionSite.Constant, null, forcesNotification, i);
        for (int i = 0, ii = fixedSubexpressions.Count; i < ii; ++i)
            if (ReferenceEquals(fixedSubexpressions[i], source))
                return new(subscription, valueOffset + i, null, forcesNotification, -1);
        return source switch
        {
            ParameterExpression parameterExpression when ReferenceEquals(parameterExpression, parameter) => new(subscription, DirectSubscriptionSite.Argument, null, forcesNotification, -1),
            ConstantExpression constantExpression => new(subscription, DirectSubscriptionSite.Constant, constantExpression.Value, forcesNotification, -1),
            UnaryExpression { NodeType: ExpressionType.Quote } unaryExpression => new(subscription, DirectSubscriptionSite.Constant, unaryExpression.Operand, forcesNotification, -1),
            MemberExpression or UnaryExpression when DirectSubscriptionAnalyzer.IsFixed(source) => Frozen(subscription, source, fixedSubexpressions, valueOffset, forcesNotification),
            _ => throw new NotSupportedException($"the analyzer planned a subscription to {source}, which the execution path cannot resolve once per observation")
        };
    }

    static DirectSubscriptionSite Frozen(DirectSubscription subscription, Expression fixedExpression, List<Expression> fixedSubexpressions, int valueOffset, bool forcesNotification)
    {
        fixedSubexpressions.Add(fixedExpression);
        return new(subscription, valueOffset + fixedSubexpressions.Count - 1, null, forcesNotification, -1);
    }

    DirectObservableExpression<TArgument, TResult> Build<TArgument, TResult>(DirectEvaluator evaluator, TArgument argument, object?[] state)
    {
        var typedEvaluator = (DirectEvaluator<TArgument, TResult>)evaluator;
        return evaluator.LinkCount > 0
            ? new LinkingDirectObservableExpression<TArgument, TResult>(this, typedEvaluator, argument, state)
            : evaluator.DeferredGroupCount > 0 || evaluator.DefersShared
            ? new DeferringDirectObservableExpression<TArgument, TResult>(this, typedEvaluator, argument, state)
            : new DirectObservableExpression<TArgument, TResult>(this, typedEvaluator, argument, state);
    }

    DirectObservableExpression<TArgument, TResult> BuildComparing<TArgument, TResult>(DirectEvaluator evaluator, TArgument argument, object?[] state)
    {
        var typedEvaluator = (DirectEvaluator<TArgument, TResult>)evaluator;
        return evaluator.LinkCount > 0
            ? new ComparingLinkingDirectObservableExpression<TArgument, TResult>(this, typedEvaluator, argument, state)
            : evaluator.DeferredGroupCount > 0 || evaluator.DefersShared
            ? new ComparingDeferringDirectObservableExpression<TArgument, TResult>(this, typedEvaluator, argument, state)
            : new ComparingDirectObservableExpression<TArgument, TResult>(this, typedEvaluator, argument, state);
    }

    /// <summary>
    /// Yields the state of the one observation of a shared subexpression for the inputs pinned, which is those inputs themselves where the observation keeps nothing else
    /// </summary>
    static object?[] SharedState(DirectEvaluator evaluator, object?[] pinned)
    {
        if (evaluator.StateCount == pinned.Length)
            return pinned;
        var state = evaluator.CreateState();
        Array.Copy(pinned, 0, state, evaluator.ValueOffset, pinned.Length);
        return state;
    }

    /// <summary>
    /// Builds the one observation of a shared subexpression for the inputs the observation taking it pinned
    /// </summary>
    [UnconditionalSuppressMessage("AOT", "IL3050", Justification = "Reached only where the runtime generates code")]
    [UnconditionalSuppressMessage("Trimming", "IL2060", Justification = "The generic methods are this type's own and kept by the references below")]
    DirectEvaluator? CompileTypedShared(SharedSubexpression shared)
    {
        var resultType = shared.Body.Type;
        var evaluator = (DirectEvaluator?)compileTypedSharedMethod.MakeGenericMethod(resultType).Invoke(this, [shared]);
        shared.TypedBuild = (Func<DirectEvaluator, object?[], ObservableExpression>)buildTypedSharedMethod.MakeGenericMethod(resultType).CreateDelegate(typeof(Func<DirectEvaluator, object?[], ObservableExpression>), this);
        return evaluator;
    }

    DirectEvaluator CompileTypedSharedOf<TResult>(SharedSubexpression shared)
    {
        var lambdaExpression = Expression.Lambda<Func<object?, TResult>>(shared.Body, Expression.Parameter(typeof(object), "unread"));
        return Compile<object?, TResult>(lambdaExpression, lambdaExpression, shared);
    }

    ObservableExpression BuildTypedShared<TResult>(DirectEvaluator evaluator, object?[] values)
    {
        var shared = Build<object?, TResult>(evaluator, null, SharedState(evaluator, values));
        shared.Initialize();
        return shared;
    }

    static readonly MethodInfo compileTypedSharedMethod = typeof(ExpressionObserver).GetMethod(nameof(CompileTypedSharedOf), BindingFlags.Instance | BindingFlags.NonPublic)!;
    static readonly MethodInfo buildTypedSharedMethod = typeof(ExpressionObserver).GetMethod(nameof(BuildTypedShared), BindingFlags.Instance | BindingFlags.NonPublic)!;

    internal ObservableExpression BuildShared(DirectEvaluator evaluator, object?[] values)
    {
        var shared = Build<object?, object?>(evaluator, null, SharedState(evaluator, values));
        shared.Initialize();
        return shared;
    }

    /// <summary>
    /// Yields what evaluates a lambda where nothing it reads can change but named members of its argument, announced by the argument's own property changes, and subexpressions reading nothing of the argument, which are shared, and where one state serves every argument, so that whoever listens to each argument and to what is shared, and evaluates again, observes the lambda without an observation of each argument; otherwise nothing
    /// </summary>
    /// <remarks>
    /// Whether a query observes its elements itself is its observer's to say, through <see cref="IExpressionObserver.ObservesElementsDirectly"/>, which an observer of any kind answers. What is asked here is something only this library's own observer has: a lambda compiled so that one state can serve every argument. A query asks the first of whatever observer it was given and the second only of this one, and observes its elements itself where both say it may
    /// </remarks>
    internal DirectEvaluator<TArgument, TResult>? ElementSourcedEvaluator<TArgument, TResult>(Expression<Func<TArgument, TResult>> lambdaExpression, out string? ineligibility)
    {
        ineligibility = null;
        if (!UseObservationAcceleration)
        {
            ineligibility = "its observer does not subscribe directly to change sources";
            return null;
        }
        var compiled = CompiledLambda(lambdaExpression, false);
        if (compiled is not DirectEvaluator<TArgument, TResult> { Sites: { } sites } evaluator)
        {
            ineligibility = $"{lambdaExpression} cannot be observed by subscribing directly to its change sources";
            return null;
        }
        if (evaluator.HeldCount != 0 || evaluator.DefersShared)
        {
            ineligibility = $"{lambdaExpression} makes values which must be held, or shares a subexpression it does not always evaluate";
            return null;
        }
        var observesApart = !typeof(TArgument).IsValueType;
        if (!observesApart && typeof(INotifyPropertyChanged).IsAssignableFrom(typeof(TArgument)))
        {
            ineligibility = "its elements are of a value type which announces its changes, which a query observing its elements itself does not listen to";
            return null;
        }
        if (!observesApart && (evaluator.LinkCount != 0 || evaluator.FixedSubexpressions.Length != 0 || evaluator.Shared.Length != 0))
        {
            ineligibility = $"its elements are of a value type and {lambdaExpression} follows a reference, reads a value nothing announces a change to, or shares a subexpression";
            return null;
        }
        for (var i = 0; i < sites.Length; ++i)
            if (!sites[i].IsOfArgumentAlone && !(observesApart && (sites[i].Link >= 0 || sites[i].DeferredGroup != 0)))
            {
                ineligibility = $"{lambdaExpression} reads something other than members of its element and subexpressions which read nothing of its element";
                return null;
            }
        var fixedSubexpressions = evaluator.FixedSubexpressions;
        for (var i = 0; i < fixedSubexpressions.Length; ++i)
            if (fixedSubexpressions[i] is MemberExpression && ReadsParameter(fixedSubexpressions[i]))
            {
                ineligibility = $"{lambdaExpression} reads a value nothing announces a change to through its element";
                return null;
            }
        return evaluator;
    }

    /// <summary>
    /// Warns that a query built while <see cref="ObservesElementsDirectly"/> is on builds an observation of each element instead, naming the query and why
    /// </summary>
    internal void WarnElementsNotObservedDirectly(string query, string ineligibility) =>
        TraceLogger?.LogWarning(EventIds.Epiforge_Extensions_Expressions_QueryNotObservingElementsDirectly, "{Query} builds an observation of each element rather than observing its elements itself, as its observer's ObservesElementsDirectly asks, because {Ineligibility}", query, ineligibility);

    /// <summary>
    /// Warns that a query observing its elements itself heard a change announced by an object which is not one of its elements, naming the query and the type of that object; the query evaluates every element again for each such change
    /// </summary>
    internal void WarnElementChangeAnnouncedByAnotherSender(string query, Type senderType) =>
        TraceLogger?.LogWarning(EventIds.Epiforge_Extensions_Expressions_ElementChangeAnnouncedByAnotherSender, "{Query} heard a change announced by an object of type {SenderType}, which is not one of its elements; its results stay right, since it evaluates every element again for each such change. The usual cause is an element raising PropertyChanged with another object as the sender, where it is to raise it with itself as the sender or with none; an element leaving the query while a change it announced is still on its way can also cause it", query, senderType);

    static bool ReadsParameter(Expression? expression) =>
        expression switch
        {
            ParameterExpression => true,
            MemberExpression memberExpression => ReadsParameter(memberExpression.Expression),
            UnaryExpression unaryExpression => ReadsParameter(unaryExpression.Operand),
            _ => false
        };

    DirectObservableExpression<TArgument, TResult>? DirectObservation<TArgument, TResult>(Expression<Func<TArgument, TResult>> lambdaExpression, TArgument argument, bool optimize)
    {
        if (!UseObservationAcceleration || CompiledLambda(lambdaExpression, optimize) is not { Sites: not null } evaluator)
            return null;
        var fixedSubexpressions = evaluator.FixedSubexpressions;
        var state = evaluator.CreateState();
        if (fixedSubexpressions.Length > 0)
        {
            var resolutionArgument = (object?)argument;
            var valueOffset = evaluator.ValueOffset;
            for (var i = 0; i < fixedSubexpressions.Length; ++i)
                state[valueOffset + i] = DirectObservableExpression.Resolve(fixedSubexpressions[i], resolutionArgument);
        }
        var directObservableExpression = Build<TArgument, TResult>(evaluator, argument, state);
        directObservableExpression.Initialize();
        directObservableExpression.TakeFirstEvaluation();
        return directObservableExpression;
    }

    /// <inheritdoc/>
    [return: DisposeWhenDiscarded]
    public IObservableExpression<TArgument, TResult> Observe<TArgument, TResult>(Expression<Func<TArgument, TResult>> expression, TArgument argument)
    {
        ArgumentNullException.ThrowIfNull(expression);
        if (DirectObservation<TArgument, TResult>(expression, argument, true) is { } direct)
            return direct;
        var parameterReplacedExpression = ReplaceParameters(expression, argument);
        return new ScopedObservableExpression<TArgument, TResult>(this, parameterReplacedExpression!, GetObservableExpression(parameterReplacedExpression!, false), argument);
    }

    /// <inheritdoc/>
    [return: DisposeWhenDiscarded]
    public IObservableExpression<TArgument, TResult> ObserveWithoutOptimization<TArgument, TResult>(Expression<Func<TArgument, TResult>> expression, TArgument argument)
    {
        ArgumentNullException.ThrowIfNull(expression);
        if (DirectObservation<TArgument, TResult>(expression, argument, false) is { } direct)
            return direct;
        var parameterReplacedExpression = ExpressionObserver.ReplaceParametersWithoutOptimization(expression, argument);
        return new ScopedObservableExpression<TArgument, TResult>(this, parameterReplacedExpression!, GetObservableExpression(parameterReplacedExpression!, false), argument);
    }

    /// <summary>
    /// Observes an expression, without optimizing it, for a consumer within the library which decides by a comparer of its own whether a result differs from the one before it, so that the observation announces every result the comparer tells apart from the last and none it holds equal to it. The consumer keeps what the observations of its expression share, which is made the first time it asks. An expression observed by a graph of observable expressions announces as it does for any consumer
    /// </summary>
    [return: DisposeWhenDiscarded]
    internal IObservableExpression<TArgument, TResult> ObserveComparingBy<TArgument, TResult>(Expression<Func<TArgument, TResult>> expression, TArgument argument, IEqualityComparer<TResult> resultComparer, ref DirectEvaluator? comparing)
    {
        if (!UseObservationAcceleration)
            return ObserveWithoutOptimization(expression, argument);
        comparing ??= CompiledLambda(expression, false) is DirectEvaluator<TArgument, TResult> { Sites: not null } compiled ? compiled.ComparingBy(resultComparer) : DirectEvaluator.Ineligible;
        if (comparing.Sites is null)
            return ObserveWithoutOptimization(expression, argument);
        var fixedSubexpressions = comparing.FixedSubexpressions;
        var state = comparing.CreateState();
        if (fixedSubexpressions.Length > 0)
        {
            var resolutionArgument = (object?)argument;
            var valueOffset = comparing.ValueOffset;
            for (var i = 0; i < fixedSubexpressions.Length; ++i)
                state[valueOffset + i] = DirectObservableExpression.Resolve(fixedSubexpressions[i], resolutionArgument);
        }
        var directObservableExpression = BuildComparing<TArgument, TResult>(comparing, argument, state);
        directObservableExpression.Initialize();
        directObservableExpression.TakeFirstEvaluation();
        return directObservableExpression;
    }

    ScopedObservableExpression<TArgument1, TArgument2, TResult> Observe<TArgument1, TArgument2, TResult>(TArgument1 argument1, TArgument2 argument2, Expression? parameterReplacedExpression) =>
        new(this, parameterReplacedExpression!, GetObservableExpression(parameterReplacedExpression!, false), argument1, argument2);

    /// <inheritdoc/>
    [return: DisposeWhenDiscarded]
    public IObservableExpression<TArgument1, TArgument2, TResult> Observe<TArgument1, TArgument2, TResult>(Expression<Func<TArgument1, TArgument2, TResult>> expression, TArgument1 argument1, TArgument2 argument2)
    {
        ArgumentNullException.ThrowIfNull(expression);
        var parameterReplacedExpression = ReplaceParameters(expression, argument1, argument2);
        return Observe<TArgument1, TArgument2, TResult>(argument1, argument2, parameterReplacedExpression);
    }

    /// <inheritdoc/>
    [return: DisposeWhenDiscarded]
    public IObservableExpression<TArgument1, TArgument2, TResult> ObserveWithoutOptimization<TArgument1, TArgument2, TResult>(Expression<Func<TArgument1, TArgument2, TResult>> expression, TArgument1 argument1, TArgument2 argument2)
    {
        ArgumentNullException.ThrowIfNull(expression);
        var parameterReplacedExpression = ExpressionObserver.ReplaceParametersWithoutOptimization(expression, argument1, argument2);
        return Observe<TArgument1, TArgument2, TResult>(argument1, argument2, parameterReplacedExpression);
    }

    ScopedObservableExpression<TArgument1, TArgument2, TArgument3, TResult> Observe<TArgument1, TArgument2, TArgument3, TResult>(TArgument1 argument1, TArgument2 argument2, TArgument3 argument3, Expression? parameterReplacedExpression) =>
        new(this, parameterReplacedExpression!, GetObservableExpression(parameterReplacedExpression!, false), argument1, argument2, argument3);

    /// <inheritdoc/>
    [return: DisposeWhenDiscarded]
    public IObservableExpression<TArgument1, TArgument2, TArgument3, TResult> Observe<TArgument1, TArgument2, TArgument3, TResult>(Expression<Func<TArgument1, TArgument2, TArgument3, TResult>> expression, TArgument1 argument1, TArgument2 argument2, TArgument3 argument3)
    {
        ArgumentNullException.ThrowIfNull(expression);
        var parameterReplacedExpression = ReplaceParameters(expression, argument1, argument2, argument3);
        return Observe<TArgument1, TArgument2, TArgument3, TResult>(argument1, argument2, argument3, parameterReplacedExpression);
    }

    /// <inheritdoc/>
    [return: DisposeWhenDiscarded]
    public IObservableExpression<TArgument1, TArgument2, TArgument3, TResult> ObserveWithoutOptimization<TArgument1, TArgument2, TArgument3, TResult>(Expression<Func<TArgument1, TArgument2, TArgument3, TResult>> expression, TArgument1 argument1, TArgument2 argument2, TArgument3 argument3)
    {
        ArgumentNullException.ThrowIfNull(expression);
        var parameterReplacedExpression = ExpressionObserver.ReplaceParametersWithoutOptimization(expression, argument1, argument2, argument3);
        return Observe<TArgument1, TArgument2, TArgument3, TResult>(argument1, argument2, argument3, parameterReplacedExpression);
    }

    internal Expression? ReplaceParameters(LambdaExpression lambdaExpression, params object?[] arguments)
    {
        lambdaExpression = (LambdaExpression)(Optimizer?.Invoke(lambdaExpression) ?? lambdaExpression);
        return ExpressionObserver.ReplaceParametersWithoutOptimization(lambdaExpression, arguments);
    }
}
