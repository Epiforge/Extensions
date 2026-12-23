namespace Epiforge.Extensions.Expressions.Observable;

/// <summary>
/// Determines whether an expression can be observed by subscribing directly to its change sources instead of by building a graph of observable expressions
/// </summary>
/// <remarks>
/// The answer is a property of the options as well as of the expression, since they decide which change sources are subscribed to at all; an expression eligible under one configuration may not be under another
/// </remarks>
/// <remarks>
/// A parameter is analyzed as the argument which will replace it, so that a lambda body and the parameter-replaced expression derived from it yield the same answer and the same subscriptions
/// </remarks>
/// <remarks>
/// A field is a fixed target whatever declares it and whether it is static or an instance field, because a field raises no change notification and is therefore read once and held by either mechanism; only the contents of a field of a compiler-generated type are watched, which is what the graph does
/// </remarks>
/// <remarks>
/// An operator, property or indexer backed by a method is admitted when its return type is sealed and implements neither disposal interface, because the graph's disposal of such a value is a runtime type test which cannot succeed; a registration of such a member for disposal is refused by the options, so only the blanket disposal of static method return values reaches this rule
/// </remarks>
/// <remarks>
/// A static property is a fixed target, because the graph gives it a node with no dependency which is therefore evaluated once and held; reading it afresh on every evaluation would make the two mechanisms disagree the moment it changed
/// </remarks>
/// <remarks>
/// A method call is admitted when its return type is sealed and implements neither disposal interface, decided by the return type alone rather than by whether the call is registered for disposal, so that the rule holds whatever the options say; it contributes only the subscriptions its object and its arguments contribute, the graph's node for a call subscribing to nothing itself and re-evaluating when one of those changes
/// </remarks>
/// <remarks>
/// A call to the get method of a property or an indexer is rewritten into the member or index access it stands for and analyzed as that, exactly as the graph rewrites it, so that an indexer written in C# — which reaches this analysis as a call — plans the subscriptions the rewritten form plans rather than none of them
/// </remarks>
/// <remarks>
/// A short-circuiting operator and a conditional expression are admitted whatever their deferred operands reach, the subscriptions of each deferred operand being attached the first time an evaluation reaches that operand rather than when the observation is constructed, which is where the graph attaches the nodes of that operand and after which it never detaches them
/// </remarks>
/// <remarks>
/// A try is admitted on the same terms, its body being evaluated at once and each catch block which does not rethrow being a deferred operand reached when a fault first selects it. The compiled evaluation catches what the graph's node for the try matches, because both see the fault the body raised, a held subexpression's fault included, and test it against the catch blocks in order; a try with a finally or a fault block, or a catch block with a variable or a filter, is refused, as the graph refuses it
/// </remarks>
/// <remarks>
/// A subscription belongs to the nearest operand enclosing every use of the node which plans it, because the graph gives one node to an expression however many operands name it and attaches that node the first time any of them is evaluated; the contents of a constant or of the argument are the exception, the graph attaching those when the node is constructed whether or not its evaluation is deferred
/// </remarks>
/// <remarks>
/// A property read through a target which is not fixed contributes no subscription of its own when no value the target could hold raises a change notification, which is decided by its type being sealed and implementing none of the notification interfaces, exactly as the graph's node for it subscribes to nothing. A target which could notify becomes a link: the target's value is recorded by the evaluation which produces it, and the subscription naming that link attaches to whatever it holds and moves when it changes, which is what the graph's node does when the value it read last is not the value it reads now
/// </remarks>
/// <remarks>
/// A let in which the invocation reducer bound arguments is admitted on the terms of its parts. Each argument is analyzed where the let is, because it is evaluated before the body whatever the body defers, and the body is analyzed as any expression is, reading each variable as a target which is not fixed: a member read through one is a link which moves when its argument does. The contents of a variable the body reads are followed the same way, because the graph's body holds the argument's value as a constant whose contents it watches, and every link the body or its variables follow is released while an argument has faulted, because the graph builds no body then. The graph also builds the body again whenever an argument changes, detaching what the old body attached and attaching what the new one reaches, so a let is admitted only where that cannot differ from what the fast path does: its body may subscribe to a source which could notify only through one of its variables and outside any operand it defers, and then only in a let binding a single variable, whose change is the only one which rebuilds the body and which moves the link exactly as the rebuild would
/// </remarks>
public sealed class DirectSubscriptionAnalyzer
{
    sealed class ExpressionIdentityComparer :
        IEqualityComparer<Expression>
    {
        internal static readonly ExpressionIdentityComparer Default = new();

        public bool Equals(Expression? x, Expression? y) =>
            ReferenceEquals(x, y);

        public int GetHashCode(Expression obj) =>
            RuntimeHelpers.GetHashCode(obj);
    }

    /// <summary>
    /// Finds the shared subexpressions an evaluation reaches, at their first position, past only nodes which cannot throw, visiting in .NET's order of evaluation: a parameter, a constant, a field of a closure the compiler made, unchecked arithmetic other than division and remainder, comparisons of primitives, the boolean operators, and conversions which cannot fail; reading a shared subexpression can throw, as it throws what it faulted with
    /// </summary>
    sealed class ThrowFreeReach :
        StackGuardedExpressionVisitor
    {
        ThrowFreeReach(List<MethodCallExpression> shared) =>
            this.shared = new(shared, ReferenceEqualityComparer.Instance);

        bool canHaveThrown;
        readonly HashSet<object> reachedSafely = new(ReferenceEqualityComparer.Instance);
        readonly HashSet<object> seen = new(ReferenceEqualityComparer.Instance);
        readonly HashSet<object> shared;

        internal static HashSet<object> Of(Expression expression, List<MethodCallExpression> shared)
        {
            var reach = new ThrowFreeReach(shared);
            reach.Visit(expression);
            return reach.reachedSafely;
        }

        static bool CannotThrow(Expression node) =>
            node switch
            {
                ParameterExpression or ConstantExpression or DefaultExpression => true,
                MemberExpression { Member: FieldInfo, Expression: ConstantExpression { Value: { } closure } } => closure.GetType().IsDefined(typeof(CompilerGeneratedAttribute), false),
                BinaryExpression { Method: null, NodeType: ExpressionType.Add or ExpressionType.Subtract or ExpressionType.Multiply or ExpressionType.And or ExpressionType.Or or ExpressionType.ExclusiveOr or ExpressionType.LeftShift or ExpressionType.RightShift } binary => binary.Left.Type.IsPrimitive,
                BinaryExpression { Method: null, NodeType: ExpressionType.Equal or ExpressionType.NotEqual or ExpressionType.LessThan or ExpressionType.LessThanOrEqual or ExpressionType.GreaterThan or ExpressionType.GreaterThanOrEqual } comparison => comparison.Left.Type.IsPrimitive && comparison.Right.Type.IsPrimitive,
                BinaryExpression { Method: null, NodeType: ExpressionType.AndAlso or ExpressionType.OrElse } => true,
                UnaryExpression { Method: null, NodeType: ExpressionType.Not } not => not.Operand.Type.IsPrimitive,
                UnaryExpression { Method: null, NodeType: ExpressionType.Convert } conversion => !conversion.Type.IsValueType && conversion.Type.IsAssignableFrom(conversion.Operand.Type),
                _ => false
            };

        public override Expression? Visit(Expression? node)
        {
            if (node is null or LambdaExpression || node is UnaryExpression { NodeType: ExpressionType.Quote })
                return node;
            if (shared.Contains(node))
            {
                if (seen.Add(node) && !canHaveThrown)
                    reachedSafely.Add(node);
                canHaveThrown = true;
                return node;
            }
            var visited = base.Visit(node);
            if (!CannotThrow(node))
                canHaveThrown = true;
            return visited;
        }
    }

    /// <summary>
    /// Finds whether an expression reads one equal to another
    /// </summary>
    sealed class ReadFinder(Expression sought) :
        ExpressionVisitor
    {
        bool found;

        internal static bool Finds(Expression expression, Expression sought)
        {
            var finder = new ReadFinder(sought);
            finder.Visit(expression);
            return finder.found;
        }

        [return: NotNullIfNotNull(nameof(node))]
        public override Expression? Visit(Expression? node) =>
            (found |= node is not null && ExpressionEqualityComparer.Default.Equals(node, sought)) ? node : base.Visit(node);
    }

    sealed class Planner
    {
        sealed class GroupLowering(Planner planner, int group) :
            StackGuardedExpressionVisitor
        {
            public override Expression? Visit(Expression? node)
            {
                if (node is UnaryExpression { NodeType: ExpressionType.Quote })
                    return node;
                if (node is not null)
                    planner.Lower(node, group);
                return base.Visit(node);
            }
        }

        readonly Dictionary<Expression, int> groups = new(ExpressionIdentityComparer.Default);
        readonly List<Expression> owners = [];
        readonly List<int> parents = [];

        internal readonly List<Expression> DeferredGroups = [];
        internal readonly List<(Expression Expression, bool Disposed)> Held = [];
        internal readonly List<Expression> Links = [];
        internal readonly List<MemberExpression> Recaptured = [];
        internal readonly List<MethodCallExpression> Shared = [];
        internal readonly List<DirectSubscription> Subscriptions = [];

        internal int CurrentGroup;

        internal void Add(Expression owner, DirectSubscription subscription)
        {
            owners.Add(owner);
            Subscriptions.Add(subscription);
        }

        /// <summary>
        /// Records a subexpression the observation is to resolve once and then hold, sameness being expression equality rather than node identity so that a formula reading one thing twice holds it once, as the graph's cache of nodes does
        /// </summary>
        internal void AddHeld(Expression expression, bool disposed)
        {
            for (int i = 0, ii = Held.Count; i < ii; ++i)
                if (ExpressionEqualityComparer.Default.Equals(Held[i].Expression, expression))
                    return;
            Held.Add((expression, disposed));
        }

        /// <summary>
        /// Yields a construction to be held and left to the consumer to dispose of which reads something whose contents the observation is told of changes to, which the graph makes again for such a change and holding would not, only a value the observation disposes of being made again
        /// </summary>
        internal Expression? ConstructionMadeAgain() =>
            Held.Find(held => !held.Disposed && held.Expression is NewExpression or MemberInitExpression && Subscriptions.Exists(subscription => subscription.Kind is DirectSubscriptionKind.CollectionChanged or DirectSubscriptionKind.DictionaryChanged or DirectSubscriptionKind.DictionaryOrCollectionChanged && subscription.Source is { } source && ReadFinder.Finds(held.Expression, source))).Expression;

        /// <summary>
        /// Records a read the observation is to hold for as long as what it is read through stays the same object and to read again when that moves, sameness being expression equality as it is for a held subexpression
        /// </summary>
        internal void AddRecaptured(MemberExpression memberExpression)
        {
            for (int i = 0, ii = Recaptured.Count; i < ii; ++i)
                if (ExpressionEqualityComparer.Default.Equals(Recaptured[i], memberExpression))
                    return;
            Recaptured.Add(memberExpression);
        }

        internal void AddLink(Expression target)
        {
            for (int i = 0, ii = Links.Count; i < ii; ++i)
                if (ReferenceEquals(Links[i], target))
                    return;
            Links.Add(target);
        }

        internal void AddLinked(Expression owner, Expression target, string propertyName)
        {
            for (int i = 0, ii = Links.Count; i < ii; ++i)
                if (ReferenceEquals(Links[i], target))
                {
                    Add(owner, new(target, DirectSubscriptionKind.MemberPropertyChanged, propertyName, 0));
                    return;
                }
            Links.Add(target);
            Add(owner, new(target, DirectSubscriptionKind.MemberPropertyChanged, propertyName, 0));
        }

        internal void BeginDeferredGroup(Expression operand)
        {
            DeferredGroups.Add(operand);
            parents.Add(CurrentGroup);
            CurrentGroup = DeferredGroups.Count;
        }

        int DepthOf(int group)
        {
            var depth = 0;
            while (group != 0)
            {
                group = parents[group - 1];
                ++depth;
            }
            return depth;
        }

        internal void EndDeferredGroup(int enclosing) =>
            CurrentGroup = enclosing;

        /// <summary>
        /// Determines why the subscriptions planned since the specified number of subscriptions, to sources which could notify, are not all made through the specified variables outside the deferred groups begun since the specified number of them, yielding <see cref="DirectSubscriptionIneligibility.None"/> where they are and noting whether there were any
        /// </summary>
        internal DirectSubscriptionIneligibility FollowsOnly(int subscriptions, int deferredGroups, ReadOnlyCollection<ParameterExpression> variables, out bool following)
        {
            following = false;
            for (int i = subscriptions, ii = Subscriptions.Count; i < ii; ++i)
            {
                var source = Subscriptions[i].Source!;
                if (CannotNotify(source.Type))
                    continue;
                if (groups[owners[i]] > deferredGroups)
                    return DirectSubscriptionIneligibility.DeferredBranch;
                if (source is not ParameterExpression variable || !variables.Contains(variable))
                    return DirectSubscriptionIneligibility.UnsupportedExpressionKind;
                following = true;
            }
            return DirectSubscriptionIneligibility.None;
        }

        bool IsAncestorOrSelf(int candidate, int group) =>
            NearestCommonAncestor(candidate, group) == candidate;

        void Lower(Expression expression, int group)
        {
            if (groups.TryGetValue(expression, out var reached) && NearestCommonAncestor(reached, group) is var lowered && lowered != reached)
                groups[expression] = lowered;
        }

        int NearestCommonAncestor(int first, int second)
        {
            if (first == 0 || second == 0)
                return 0;
            while (DepthOf(first) > DepthOf(second))
                first = parents[first - 1];
            while (DepthOf(second) > DepthOf(first))
                second = parents[second - 1];
            while (first != second)
            {
                first = parents[first - 1];
                second = parents[second - 1];
            }
            return first;
        }

        /// <summary>
        /// Discards a subscription which another names the same event of the same source for, from a group attached no later and never released, since the graph gives one node to an expression however many places name it and attaches that node once; sameness of source is expression equality and not node identity, because two occurrences of one captured or static value are two nodes naming one object; sibling groups keep theirs, neither being attached when the other is
        /// </summary>
        void DiscardRedundant()
        {
            for (var i = Subscriptions.Count - 1; i >= 0; --i)
            {
                var subscription = Subscriptions[i];
                for (var j = 0; j < Subscriptions.Count; ++j)
                {
                    if (j == i)
                        continue;
                    var other = Subscriptions[j];
                    if (!ExpressionEqualityComparer.Default.Equals(other.Source, subscription.Source) || other.Kind != subscription.Kind || other.PropertyName != subscription.PropertyName || !IsAncestorOrSelf(other.DeferredGroup, subscription.DeferredGroup) || other.DeferredGroup == subscription.DeferredGroup && j > i)
                        continue;
                    Subscriptions.RemoveAt(i);
                    owners.RemoveAt(i);
                    break;
                }
            }
        }

        /// <summary>
        /// Yields each shared subexpression the expression reads, with whether it can be taken before the expression is evaluated: where it is reached outside every operand whose evaluation is deferred, and nothing evaluated before its first position, in .NET's order, can throw, so that taking it early reads nothing an evaluation would not reach
        /// </summary>
        internal (MethodCallExpression Placeholder, bool Eager)[] ResolveShared(Expression expression)
        {
            var reachedSafely = Shared.Count == 0 ? null : ThrowFreeReach.Of(expression, Shared);
            var resolved = new (MethodCallExpression Placeholder, bool Eager)[Shared.Count];
            for (var i = 0; i < resolved.Length; ++i)
                resolved[i] = (Shared[i], groups[Shared[i]] == 0 && reachedSafely!.Contains(Shared[i]));
            return resolved;
        }

        internal bool Reached(Expression expression)
        {
            var group = expression is ConstantExpression or ParameterExpression ? 0 : CurrentGroup;
            if (!groups.TryGetValue(expression, out var reached))
            {
                groups.Add(expression, group);
                return false;
            }
            if (NearestCommonAncestor(reached, group) is var lowered && lowered != reached)
                new GroupLowering(this, lowered).Visit(expression);
            return true;
        }

        internal void Resolve()
        {
            for (int i = 0, ii = Subscriptions.Count; i < ii; ++i)
                if (Subscriptions[i] is var subscription && groups[owners[i]] is var owned && owned != subscription.DeferredGroup)
                    Subscriptions[i] = new(subscription.Source!, subscription.Kind, subscription.PropertyName, owned);
            DiscardRedundant();
            var used = new bool[DeferredGroups.Count];
            for (int i = 0, ii = Subscriptions.Count; i < ii; ++i)
                if (Subscriptions[i].DeferredGroup is var group && group > 0)
                    used[group - 1] = true;
            var renumbered = new int[DeferredGroups.Count + 1];
            var kept = new List<Expression>();
            for (var group = 0; group < used.Length; ++group)
                if (used[group])
                {
                    kept.Add(DeferredGroups[group]);
                    renumbered[group + 1] = kept.Count;
                }
            if (kept.Count == DeferredGroups.Count)
                return;
            for (int i = 0, ii = Subscriptions.Count; i < ii; ++i)
                if (Subscriptions[i] is var subscription && renumbered[subscription.DeferredGroup] is var group && group != subscription.DeferredGroup)
                    Subscriptions[i] = new(subscription.Source!, subscription.Kind, subscription.PropertyName, group);
            DeferredGroups.Clear();
            DeferredGroups.AddRange(kept);
        }
    }

    static void AddContentsSubscription(Planner planner, Expression owner, Expression source, bool dictionaryPermitted, bool collectionPermitted)
    {
        if (source is ConstantExpression constantExpression)
        {
            var value = constantExpression.Value;
            if (dictionaryPermitted && value is INotifyDictionaryChanged)
                planner.Add(owner, new(source, DirectSubscriptionKind.DictionaryChanged, null, 0));
            else if (collectionPermitted && value is INotifyCollectionChanged)
                planner.Add(owner, new(source, DirectSubscriptionKind.CollectionChanged, null, 0));
            return;
        }
        dictionaryPermitted &= CanHold(source.Type, typeof(INotifyDictionaryChanged));
        collectionPermitted &= CanHold(source.Type, typeof(INotifyCollectionChanged));
        if (dictionaryPermitted && collectionPermitted)
            planner.Add(owner, new(source, DirectSubscriptionKind.DictionaryOrCollectionChanged, null, 0));
        else if (dictionaryPermitted)
            planner.Add(owner, new(source, DirectSubscriptionKind.DictionaryChanged, null, 0));
        else if (collectionPermitted)
            planner.Add(owner, new(source, DirectSubscriptionKind.CollectionChanged, null, 0));
    }

    /// <summary>
    /// Determines whether a value of the specified static type can be of a type implementing the specified interface, which a sealed type, a value type among them, can be only where it implements the interface itself, since no type derives from it to add one; a contents subscription is planned only where it can, so that a captured number, say, plans none
    /// </summary>
    static bool CanHold(Type type, Type contentsInterface) =>
        !type.IsSealed || contentsInterface.IsAssignableFrom(type);

    static void AddPropertyChangedSubscription(Planner planner, Expression owner, Expression source, DirectSubscriptionKind kind, string propertyName)
    {
        if (source is ConstantExpression constantExpression && constantExpression.Value is not INotifyPropertyChanged)
            return;
        planner.Add(owner, new(source, kind, propertyName, 0));
    }

    /// <summary>
    /// Determines whether the value of an expression is resolved once when an observation is built, without invoking anything, and cannot change afterwards
    /// </summary>
    /// <remarks>
    /// A cast which invokes nothing and keeps the object it casts, being identity or between reference types, neither changes what it casts nor whether that can change, so it is fixed where what it casts is. What it casts is what is resolved when an observation is built; the cast itself is still made wherever an evaluation reaches it, so a cast which fails still faults the evaluation, as the graph's node for it does
    /// </remarks>
    internal static bool IsFixed(Expression expression) =>
        expression is UnaryExpression { NodeType: ExpressionType.Convert or ExpressionType.ConvertChecked, Method: null } unaryExpression && IsReferenceKeeping(unaryExpression) ? IsFixed(unaryExpression.Operand) : IsFixedRead(expression);

    /// <summary>
    /// Determines whether a cast yields the object it was given, which an identity cast and a cast between reference types do, and a boxing, unboxing or numeric conversion does not
    /// </summary>
    static bool IsReferenceKeeping(UnaryExpression unaryExpression) =>
        unaryExpression.Type == unaryExpression.Operand.Type || !unaryExpression.Type.IsValueType && !unaryExpression.Operand.Type.IsValueType;

    static bool IsFixedRead(Expression expression) =>
        expression switch
        {
            ConstantExpression => true,
            ParameterExpression parameterExpression => !InvocationReducer.IsLetVariable(parameterExpression),
            MemberExpression { Member: FieldInfo } memberExpression => memberExpression.Expression is not { } target || IsFixedRead(target),
            MemberExpression { Member: PropertyInfo, Expression: null } => true,
            UnaryExpression unaryExpression when unaryExpression.NodeType is ExpressionType.Quote => true,
            _ => false
        };

    /// <summary>
    /// Determines whether the value of an expression is one the graph produces once and then holds for the life of an observation
    /// </summary>
    /// <remarks>
    /// The graph gives every subexpression a node holding its last evaluation and re-evaluates that node only when something it depends on announces. A call whose object and arguments cannot change is therefore made exactly once, however many times the observation is re-evaluated, and its value is disposed of exactly once. Such a call is not fixed, because it cannot be resolved without invoking something, but it is a value the fast path may hold rather than recompute, and holding it is what lets the two mechanisms agree about how many of those values are made
    /// </remarks>
    /// <remarks>
    /// A constructor is the same case with nothing left to qualify. What it produces is decided by its arguments and by nothing else, so arguments which cannot change mean a value which is constructed once however often the observation is re-evaluated, which is again what the graph's node for it does. A constructor taking no arguments is invariant for the same reason rather than in spite of it
    /// </remarks>
    /// <remarks>
    /// A property whose change notifications are ignored is the same case reached by another road. The graph's node for one subscribes to nothing, so it reads the property when it is first evaluated and keeps what it read for the life of the observation, however often the property changes afterwards. Reading it afresh on every evaluation is what the fast path would otherwise do and is what the refusal of these existed to prevent; holding it reads it once, which is what the graph does
    /// </remarks>
    /// <remarks>
    /// So is a property read on something which cannot change and whose type cannot notify. The graph's node for it attaches to nothing, the value it is read on being of a sealed type implementing none of the notification interfaces, and what it is read on never announces, so it is read once and kept
    /// </remarks>
    /// <remarks>
    /// A shared subexpression is as invariant as what it stands for: the shared observation holds a value which cannot change exactly as the observation would have, so an observation may hold what it makes from that value
    /// </remarks>
    bool IsInvariant(Expression expression) =>
        IsFixed(expression) || expression switch
        {
            MethodCallExpression sharedRead when SharedSubexpression.IsPlaceholder(sharedRead) => IsInvariant(SharedSubexpression.StandsFor(sharedRead)),
            MethodCallExpression methodCallExpression => (methodCallExpression.Object is not { } target || IsInvariant(target)) && AreInvariant(methodCallExpression.Arguments),
            MemberExpression { Member: PropertyInfo property } memberExpression when isIgnoredPropertyChangeNotification(property) => memberExpression.Expression is not { } target || IsInvariant(target),
            MemberExpression { Member: PropertyInfo, Expression: { } target } when CannotNotify(target.Type) => IsInvariant(target),
            NewExpression newExpression => AreInvariant(newExpression.Arguments),
            MemberInitExpression memberInitExpression => AreInvariant(memberInitExpression.NewExpression.Arguments) && AreAssignmentsInvariant(memberInitExpression.Bindings),
            UnaryExpression unaryExpression when unaryExpression.Method is null && unaryExpression.NodeType is ExpressionType.Convert or ExpressionType.ConvertChecked => IsInvariant(unaryExpression.Operand),
            _ => false
        };

    bool AreAssignmentsInvariant(ReadOnlyCollection<MemberBinding> bindings)
    {
        for (int i = 0, ii = bindings.Count; i < ii; ++i)
            if (bindings[i] is not MemberAssignment memberAssignment || !IsInvariant(memberAssignment.Expression))
                return false;
        return true;
    }

    bool AreInvariant(ReadOnlyCollection<Expression> expressions)
    {
        for (int i = 0, ii = expressions.Count; i < ii; ++i)
            if (!IsInvariant(expressions[i]))
                return false;
        return true;
    }

    /// <summary>
    /// Determines whether a block is a let the invocation reducer made, whose every expression but the last assigns an argument to one of its variables, in the order of those variables
    /// </summary>
    internal static bool IsLet(BlockExpression blockExpression)
    {
        var variables = blockExpression.Variables;
        var expressions = blockExpression.Expressions;
        if (variables.Count == 0 || expressions.Count != variables.Count + 1)
            return false;
        for (int i = 0, ii = variables.Count; i < ii; ++i)
            if (!InvocationReducer.IsLetVariable(variables[i]) || expressions[i] is not BinaryExpression { NodeType: ExpressionType.Assign } assignment || !ReferenceEquals(assignment.Left, variables[i]))
                return false;
        return true;
    }

    static bool CannotNotify(Type type) =>
        type.IsSealed && !typeof(INotifyPropertyChanged).IsAssignableFrom(type) && !typeof(INotifyCollectionChanged).IsAssignableFrom(type) && !typeof(INotifyDictionaryChanged).IsAssignableFrom(type);

    static bool IsShortCircuiting(BinaryExpression binaryExpression) =>
        binaryExpression.NodeType is ExpressionType.Coalesce || binaryExpression.NodeType is ExpressionType.AndAlso or ExpressionType.OrElse && binaryExpression.Type == typeof(bool);

    static bool IsCompilerGenerated(Expression? expression) =>
        expression?.Type.Name.StartsWith('<') ?? false;

    bool ContentsCanBeWatched(Type type) =>
        (constantsListenForCollectionChanged || constantsListenForDictionaryChanged) && (!type.IsSealed || constantsListenForCollectionChanged && typeof(INotifyCollectionChanged).IsAssignableFrom(type) || constantsListenForDictionaryChanged && typeof(INotifyDictionaryChanged).IsAssignableFrom(type));

    static ExpressionObserverOptions Validated(ExpressionObserverOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        return options;
    }

    /// <summary>
    /// Instantiates a direct subscription analyzer with the default options
    /// </summary>
    public DirectSubscriptionAnalyzer() :
        this(new ExpressionObserverOptions())
    {
    }

    /// <summary>
    /// Instantiates a direct subscription analyzer with the specified options
    /// </summary>
    /// <param name="options">The options which decide which change sources are subscribed to</param>
    public DirectSubscriptionAnalyzer(ExpressionObserverOptions options) :
        this(Validated(options).ConstantExpressionsListenForCollectionChanged, options.ConstantExpressionsListenForDictionaryChanged, options.MemberExpressionsListenToGeneratedTypesFieldValuesForCollectionChanged, options.MemberExpressionsListenToGeneratedTypesFieldValuesForDictionaryChanged, options.IsConstructedTypeDisposed, options.IsIgnoredPropertyChangeNotification, options.IsMethodReturnValueDisposed, options.IsPropertyValueDisposed)
    {
    }

    internal DirectSubscriptionAnalyzer(ExpressionObserver observer) :
        this(observer.ConstantExpressionsListenForCollectionChanged, observer.ConstantExpressionsListenForDictionaryChanged, observer.MemberExpressionsListenToGeneratedTypesFieldValuesForCollectionChanged, observer.MemberExpressionsListenToGeneratedTypesFieldValuesForDictionaryChanged, observer.IsConstructedTypeDisposed, observer.IsIgnoredPropertyChangeNotification, observer.IsMethodReturnValueDisposed, observer.IsPropertyValueDisposed)
    {
    }

    DirectSubscriptionAnalyzer(bool constantsListenForCollectionChanged, bool constantsListenForDictionaryChanged, bool generatedTypeFieldsListenForCollectionChanged, bool generatedTypeFieldsListenForDictionaryChanged, Func<Type, Type[], bool> isConstructedTypeDisposed, Func<PropertyInfo, bool> isIgnoredPropertyChangeNotification, Func<MethodInfo, bool> isMethodReturnValueDisposed, Func<PropertyInfo, bool> isPropertyValueDisposed)
    {
        this.constantsListenForCollectionChanged = constantsListenForCollectionChanged;
        this.constantsListenForDictionaryChanged = constantsListenForDictionaryChanged;
        this.generatedTypeFieldsListenForCollectionChanged = generatedTypeFieldsListenForCollectionChanged;
        this.generatedTypeFieldsListenForDictionaryChanged = generatedTypeFieldsListenForDictionaryChanged;
        this.isConstructedTypeDisposed = isConstructedTypeDisposed;
        this.isIgnoredPropertyChangeNotification = isIgnoredPropertyChangeNotification;
        this.isMethodReturnValueDisposed = isMethodReturnValueDisposed;
        this.isPropertyValueDisposed = isPropertyValueDisposed;
    }

    readonly bool constantsListenForCollectionChanged;
    readonly bool constantsListenForDictionaryChanged;
    readonly bool generatedTypeFieldsListenForCollectionChanged;
    readonly bool generatedTypeFieldsListenForDictionaryChanged;
    readonly Func<Type, Type[], bool> isConstructedTypeDisposed;
    readonly Func<PropertyInfo, bool> isIgnoredPropertyChangeNotification;
    readonly Func<MethodInfo, bool> isMethodReturnValueDisposed;
    readonly Func<PropertyInfo, bool> isPropertyValueDisposed;

    /// <summary>
    /// Determines whether the specified expression can be observed by subscribing directly to its change sources
    /// </summary>
    /// <param name="expression">The expression, which may be a lambda body or the parameter-replaced expression derived from one</param>
    /// <exception cref="InsufficientExecutionStackException"><paramref name="expression"/> is nested too deeply for the stack of the calling thread</exception>
    public DirectSubscriptionAnalysis Analyze(Expression expression)
    {
        ArgumentNullException.ThrowIfNull(expression);
        using var walk = StackRoom.BeginWalk();
        return Resolved(expression, new Planner());
    }

    DirectSubscriptionAnalysis AnalyzeConditional(ConditionalExpression conditionalExpression, Planner? planner)
    {
        if (planner is null)
            return new(conditionalExpression, DirectSubscriptionIneligibility.DeferredBranch);
        var testAnalysis = AnalyzeNode(conditionalExpression.Test, planner);
        if (!testAnalysis.IsEligible)
            return testAnalysis;
        var ifTrueAnalysis = AnalyzeDeferredOperand(conditionalExpression.IfTrue, planner);
        return ifTrueAnalysis.IsEligible ? AnalyzeDeferredOperand(conditionalExpression.IfFalse, planner) : ifTrueAnalysis;
    }

    DirectSubscriptionAnalysis AnalyzeConstant(ConstantExpression constantExpression, Planner? planner)
    {
        if (planner is not null)
            AddContentsSubscription(planner, constantExpression, constantExpression, constantsListenForDictionaryChanged, constantsListenForCollectionChanged);
        return DirectSubscriptionAnalysis.Eligible;
    }

    DirectSubscriptionAnalysis AnalyzeDeferredOperand(Expression operand, Planner planner)
    {
        var enclosing = planner.CurrentGroup;
        planner.BeginDeferredGroup(operand);
        var analysis = AnalyzeNode(operand, planner);
        planner.EndDeferredGroup(enclosing);
        return analysis;
    }

    DirectSubscriptionAnalysis AnalyzeIndex(IndexExpression indexExpression, Planner? planner)
    {
        if (indexExpression.Indexer is not { } indexer)
            return new(indexExpression, DirectSubscriptionIneligibility.UnsupportedExpressionKind);
        if (isPropertyValueDisposed(indexer) && !ExpressionObserverOptions.CannotBeDisposed(indexer.PropertyType))
            return new(indexExpression, DirectSubscriptionIneligibility.ValueRequiresDisposal);
        if (indexExpression.Object is not { } target)
            return new(indexExpression, DirectSubscriptionIneligibility.UnsupportedExpressionKind);
        if (!IsFixed(target))
            return new(indexExpression, DirectSubscriptionIneligibility.ChangeableIndexTarget);
        var targetAnalysis = AnalyzeNode(target, planner);
        if (!targetAnalysis.IsEligible)
            return targetAnalysis;
        for (int i = 0, ii = indexExpression.Arguments.Count; i < ii; ++i)
        {
            var argumentAnalysis = AnalyzeNode(indexExpression.Arguments[i], planner);
            if (!argumentAnalysis.IsEligible)
                return argumentAnalysis;
        }
        if (planner is not null)
        {
            AddContentsSubscription(planner, indexExpression, target, true, true);
            AddPropertyChangedSubscription(planner, indexExpression, target, DirectSubscriptionKind.IndexerPropertyChanged, indexer.Name);
        }
        return DirectSubscriptionAnalysis.Eligible;
    }

    DirectSubscriptionAnalysis AnalyzeLet(BlockExpression blockExpression, Planner? planner)
    {
        var expressions = blockExpression.Expressions;
        var following = false;
        for (int i = 0, ii = expressions.Count - 1; i < ii; ++i)
        {
            var assignment = (BinaryExpression)expressions[i];
            var argumentAnalysis = AnalyzeNode(assignment.Right, planner);
            if (!argumentAnalysis.IsEligible)
                return argumentAnalysis;
            if (planner is not null && InvocationReducer.IsReadLetVariable((ParameterExpression)assignment.Left) && ContentsCanBeWatched(assignment.Left.Type))
            {
                planner.Reached(assignment);
                planner.AddLink(assignment);
                AddContentsSubscription(planner, assignment, assignment, constantsListenForDictionaryChanged, constantsListenForCollectionChanged);
                following = true;
            }
        }
        if (planner is null)
            return AnalyzeNode(expressions[^1], planner);
        var subscriptions = planner.Subscriptions.Count;
        var deferredGroups = planner.DeferredGroups.Count;
        var bodyAnalysis = AnalyzeNode(expressions[^1], planner);
        if (!bodyAnalysis.IsEligible)
            return bodyAnalysis;
        var ineligibility = planner.FollowsOnly(subscriptions, deferredGroups, blockExpression.Variables, out var followingInBody);
        if (ineligibility is DirectSubscriptionIneligibility.None && (following || followingInBody) && blockExpression.Variables.Count > 1)
            ineligibility = DirectSubscriptionIneligibility.UnsupportedExpressionKind;
        return ineligibility is DirectSubscriptionIneligibility.None ? bodyAnalysis : new(blockExpression, ineligibility);
    }

    /// <summary>
    /// Determines whether an expression reading a member can be observed by subscribing directly to its change sources, and when it can, plans the subscription that read takes
    /// </summary>
    /// <remarks>
    /// A field read through a target which can change is read once for each target, kept for as long as the target is the same object and read again when an evaluation reaches it through another, as a field nothing announces is pinned at its first read; a field read through a value type is read at every evaluation, since a value read again is never the same object. A read of a property whose change notifications are ignored is treated as a static property is, as something nothing announces a change to, and so is captured and kept rather than followed. Where nothing it is read through can change, it is held: the observation reads it when an evaluation first reaches it and keeps what it read, which is what the graph's node for it does, and it plans no subscription of its own, which is what the graph's node attaches. Where what it is read through can change, it is held for as long as that is the same object and read again when an evaluation reaches it through another, the subscriptions of what it is read through being planned as they would be for any read. The graph re-reads it when its node for what it is read through announces, which can be at a different moment, but a moment of capture is not promised by either mechanism for a value nothing announces, and the two never differ about a value which announced. A read through a value type is refused, because a value read again is never the same object
    /// </remarks>
    DirectSubscriptionAnalysis AnalyzeMember(MemberExpression memberExpression, Planner? planner)
    {
        if (memberExpression.Member is PropertyInfo disposedProperty && isPropertyValueDisposed(disposedProperty) && !ExpressionObserverOptions.CannotBeDisposed(disposedProperty.PropertyType))
            return new(memberExpression, DirectSubscriptionIneligibility.ValueRequiresDisposal);
        if (memberExpression.Member is PropertyInfo ignoredProperty && isIgnoredPropertyChangeNotification(ignoredProperty))
        {
            if (!IsInvariant(memberExpression))
            {
                if (memberExpression.Expression!.Type.IsValueType)
                    return new(memberExpression, DirectSubscriptionIneligibility.IgnoredChangeNotification);
                planner?.AddRecaptured(memberExpression);
                return AnalyzeNode(memberExpression.Expression, planner);
            }
            planner?.AddHeld(memberExpression, false);
            return memberExpression.Expression is { } ignoredTarget ? AnalyzeNode(ignoredTarget, planner) : DirectSubscriptionAnalysis.Eligible;
        }
        if (memberExpression.Expression is not { } target)
            return DirectSubscriptionAnalysis.Eligible;
        if (!IsFixed(target))
        {
            if (target.Type.IsValueType && !CannotNotify(target.Type))
                return new(memberExpression, DirectSubscriptionIneligibility.ChangeableMemberTarget);
            var linkAnalysis = AnalyzeNode(target, planner);
            if (linkAnalysis.IsEligible && memberExpression.Member is FieldInfo && !target.Type.IsValueType)
                planner?.AddRecaptured(memberExpression);
            if (!linkAnalysis.IsEligible || planner is null || CannotNotify(target.Type))
                return linkAnalysis;
            if (memberExpression.Member is PropertyInfo linkedProperty)
                planner.AddLinked(memberExpression, target, linkedProperty.Name);
            return linkAnalysis;
        }
        var targetAnalysis = AnalyzeNode(target, planner);
        if (!targetAnalysis.IsEligible || planner is null)
            return targetAnalysis;
        if (memberExpression.Member is PropertyInfo property)
            AddPropertyChangedSubscription(planner, memberExpression, target, DirectSubscriptionKind.MemberPropertyChanged, property.Name);
        else if (memberExpression.Member is FieldInfo && IsCompilerGenerated(target))
            AddContentsSubscription(planner, memberExpression, memberExpression, generatedTypeFieldsListenForDictionaryChanged, generatedTypeFieldsListenForCollectionChanged);
        return targetAnalysis;
    }

    /// <summary>
    /// Determines whether an expression constructing an object and then assigning its members can be observed by subscribing directly to its change sources, and when it can, plans the subscriptions its arguments and assignments take
    /// </summary>
    /// <remarks>
    /// The limits here are the expression graph's limits, deliberately: <c>ObservableMemberInitExpression</c> supports assignment bindings over a reference type and throws for anything else, so admitting more here would make a shape which works one way and throws the other. Where the graph grows, this grows with it
    /// </remarks>
    /// <remarks>
    /// The construction and its assignments make one value, decided by the arguments and by what is assigned alike, so that where its type is disposable it is admitted, and then held, on the terms <see cref="AnalyzeNew"/> has for a construction alone, asked of all of them together; the construction within it is never held apart from it
    /// </remarks>
    DirectSubscriptionAnalysis AnalyzeMemberInit(MemberInitExpression memberInitExpression, Planner? planner)
    {
        if (memberInitExpression.Type.IsValueType)
            return new(memberInitExpression, DirectSubscriptionIneligibility.UnsupportedExpressionKind);
        var newAnalysis = AnalyzeConstruction(memberInitExpression, memberInitExpression.NewExpression, planner);
        if (!newAnalysis.IsEligible)
            return newAnalysis;
        var bindings = memberInitExpression.Bindings;
        for (int i = 0, ii = bindings.Count; i < ii; ++i)
        {
            if (bindings[i] is not MemberAssignment memberAssignment)
                return new(memberInitExpression, DirectSubscriptionIneligibility.UnsupportedExpressionKind);
            var bindingAnalysis = AnalyzeNode(memberAssignment.Expression, planner);
            if (!bindingAnalysis.IsEligible)
                return bindingAnalysis;
        }
        return DirectSubscriptionAnalysis.Eligible;
    }

    /// <summary>
    /// Determines whether an expression invoking a method can be observed by subscribing directly to its change sources, and when it can, plans the subscriptions its target and arguments take
    /// </summary>
    /// <remarks>
    /// A method is refused when the graph would dispose of what it returned, which is the same question asked of a property read: what only the graph does, only the graph may be asked to do. Both terms are needed. A return type sealed and implementing neither disposal interface can never be disposed by anyone, whatever the options say, and a return type which could be disposed is only ever disposed of when the observer has been told to dispose of that method's return values, whether by registration or by <c>DisposeWhenDiscardedAttribute</c> on the return parameter. Note that the observer disposes of every static method's return value unless told otherwise, so a static method returning an unsealed type stays refused under the default options
    /// </remarks>
    /// <remarks>
    /// A call whose value is disposed of is admitted when nothing it reads can change, because the observation then holds what the call produced instead of making it again, which is what the graph's node for that call does, and disposes of that one value when it is discarded. What stays refused is a call whose value is disposed of and whose operands can change, since matching the graph there means disposing of each value as the next replaces it, which holding alone does not do
    /// </remarks>
    DirectSubscriptionAnalysis AnalyzeMethodCall(MethodCallExpression methodCallExpression, Planner? planner)
    {
        if (!ExpressionObserverOptions.CannotBeDisposed(methodCallExpression.Method.ReturnType) && isMethodReturnValueDisposed(methodCallExpression.Method))
        {
            if (!IsInvariant(methodCallExpression))
                return new(methodCallExpression, DirectSubscriptionIneligibility.ValueRequiresDisposal);
            planner?.AddHeld(methodCallExpression, true);
        }
        if (methodCallExpression.Object is { } target)
        {
            var targetAnalysis = AnalyzeNode(target, planner);
            if (!targetAnalysis.IsEligible)
                return targetAnalysis;
        }
        for (int i = 0, ii = methodCallExpression.Arguments.Count; i < ii; ++i)
        {
            var argumentAnalysis = AnalyzeNode(methodCallExpression.Arguments[i], planner);
            if (!argumentAnalysis.IsEligible)
                return argumentAnalysis;
        }
        return DirectSubscriptionAnalysis.Eligible;
    }

    /// <summary>
    /// Determines whether an expression constructing an object can be observed by subscribing directly to its change sources, and when it can, plans the subscriptions its arguments take
    /// </summary>
    /// <remarks>
    /// A constructor is not a method: its value is of the constructed type exactly and never of a type derived from it, so the sealed test which a method's declared return type requires does not apply. What is left is whether the type implements either disposal interface, because the options can be told to dispose what an expression constructed and a value of a type implementing neither cannot be disposed by anyone, whatever the options say
    /// </remarks>
    /// <remarks>
    /// Where the type is disposable the construction is admitted if it is invariant, and is then held: constructed when an evaluation first reaches it, kept for the life of the observation and disposed once with it, which is how many times the graph constructs and disposes it. A construction over an argument which can change stays refused, because there the graph constructs a new value when that argument moves and disposes the one it replaced, and a slot filled once would hold the first value forever
    /// </remarks>
    /// <remarks>
    /// What the options say is not to be disposed of is held on the same terms, and is left to the consumer as the graph leaves it
    /// </remarks>
    DirectSubscriptionAnalysis AnalyzeNew(NewExpression newExpression, Planner? planner) =>
        AnalyzeConstruction(newExpression, newExpression, planner);

    /// <summary>
    /// Analyzes a construction for the expression whose value it makes, which is the construction itself or what assigns members of what it constructs
    /// </summary>
    DirectSubscriptionAnalysis AnalyzeConstruction(Expression making, NewExpression newExpression, Planner? planner)
    {
        if (ExpressionObserverOptions.IsDisposable(newExpression.Type))
        {
            if (!IsInvariant(making))
                return new(making, DirectSubscriptionIneligibility.ValueRequiresDisposal);
            planner?.AddHeld(making, isConstructedTypeDisposed(newExpression.Type, [.. newExpression.Arguments.Select(argument => argument.Type)]));
        }
        for (int i = 0, ii = newExpression.Arguments.Count; i < ii; ++i)
        {
            var argumentAnalysis = AnalyzeNode(newExpression.Arguments[i], planner);
            if (!argumentAnalysis.IsEligible)
                return argumentAnalysis;
        }
        return DirectSubscriptionAnalysis.Eligible;
    }

    /// <summary>
    /// Determines whether an expression building an array from its elements can be observed by subscribing directly to its change sources, and when it can, plans the subscriptions those elements take
    /// </summary>
    /// <remarks>
    /// An array built from bounds rather than from elements is left ineligible, because the graph names its node for initialization alone and a shape neither mechanism is known to share is not parity
    /// </remarks>
    DirectSubscriptionAnalysis AnalyzeNewArray(NewArrayExpression newArrayExpression, Planner? planner)
    {
        if (newArrayExpression.NodeType is not ExpressionType.NewArrayInit)
            return new(newArrayExpression, DirectSubscriptionIneligibility.UnsupportedExpressionKind);
        var expressions = newArrayExpression.Expressions;
        for (int i = 0, ii = expressions.Count; i < ii; ++i)
        {
            var elementAnalysis = AnalyzeNode(expressions[i], planner);
            if (!elementAnalysis.IsEligible)
                return elementAnalysis;
        }
        return DirectSubscriptionAnalysis.Eligible;
    }

    DirectSubscriptionAnalysis AnalyzeParameter(ParameterExpression parameterExpression, Planner? planner)
    {
        if (planner is not null && !InvocationReducer.IsLetVariable(parameterExpression))
            AddContentsSubscription(planner, parameterExpression, parameterExpression, constantsListenForDictionaryChanged, constantsListenForCollectionChanged);
        return DirectSubscriptionAnalysis.Eligible;
    }

    /// <summary>
    /// Admits the reading of a shared subexpression, which plans no subscription of its own, the shared observation taking the subscriptions of what it reads, and which is never invariant, since what is shared is shared because it can change
    /// </summary>
    static DirectSubscriptionAnalysis AnalyzeShared(MethodCallExpression sharedRead, Planner? planner)
    {
        planner?.Shared.Add(sharedRead);
        return DirectSubscriptionAnalysis.Eligible;
    }

    DirectSubscriptionAnalysis AnalyzeShortCircuiting(BinaryExpression binaryExpression, Planner? planner)
    {
        if (binaryExpression.Conversion is not null)
            return new(binaryExpression, DirectSubscriptionIneligibility.UnsupportedExpressionKind);
        if (planner is null)
            return new(binaryExpression, DirectSubscriptionIneligibility.DeferredBranch);
        var leftAnalysis = AnalyzeNode(binaryExpression.Left, planner);
        return leftAnalysis.IsEligible ? AnalyzeDeferredOperand(binaryExpression.Right, planner) : leftAnalysis;
    }

    DirectSubscriptionAnalysis AnalyzeTry(TryExpression tryExpression, Planner? planner)
    {
        if (!ExpressionObserver.IsObservable(tryExpression))
            return new(tryExpression, DirectSubscriptionIneligibility.UnsupportedExpressionKind);
        if (planner is null)
            return new(tryExpression, DirectSubscriptionIneligibility.DeferredBranch);
        var bodyAnalysis = AnalyzeNode(tryExpression.Body, planner);
        if (!bodyAnalysis.IsEligible)
            return bodyAnalysis;
        var catchBlocks = tryExpression.Handlers;
        for (int i = 0, ii = catchBlocks.Count; i < ii; ++i)
        {
            if (ExpressionObserver.IsRethrow(catchBlocks[i].Body))
                continue;
            var handlerAnalysis = AnalyzeDeferredOperand(catchBlocks[i].Body, planner);
            if (!handlerAnalysis.IsEligible)
                return handlerAnalysis;
        }
        return DirectSubscriptionAnalysis.Eligible;
    }

    DirectSubscriptionAnalysis AnalyzeNode(Expression expression, Planner? planner)
    {
        StackRoom.Ensure();
        return planner is not null && planner.Reached(expression) ? DirectSubscriptionAnalysis.Eligible : expression switch
        {
            ConstantExpression constantExpression => AnalyzeConstant(constantExpression, planner),
            ParameterExpression parameterExpression => AnalyzeParameter(parameterExpression, planner),
            MemberExpression memberExpression => AnalyzeMember(memberExpression, planner),
            MemberInitExpression memberInitExpression => AnalyzeMemberInit(memberInitExpression, planner),
            IndexExpression indexExpression => AnalyzeIndex(indexExpression, planner),
            MethodCallExpression sharedRead when SharedSubexpression.IsPlaceholder(sharedRead) => AnalyzeShared(sharedRead, planner),
            MethodCallExpression methodCallExpressionForPropertyGet when ExpressionObserverOptions.PropertyGetMethodToProperty.GetOrAdd(methodCallExpressionForPropertyGet.Method, ExpressionObserverOptions.GetPropertyFromGetMethod) is { } property => AnalyzeNode(methodCallExpressionForPropertyGet.Arguments.Count > 0 ? Expression.MakeIndex(methodCallExpressionForPropertyGet.Object!, property, methodCallExpressionForPropertyGet.Arguments) : Expression.MakeMemberAccess(methodCallExpressionForPropertyGet.Object, property), planner),
            MethodCallExpression methodCallExpression => AnalyzeMethodCall(methodCallExpression, planner),
            NewExpression newExpression => AnalyzeNew(newExpression, planner),
            NewArrayExpression newArrayExpression => AnalyzeNewArray(newArrayExpression, planner),
            BinaryExpression binaryExpression when binaryExpression.Method is { } binaryOperator && !ExpressionObserverOptions.CannotBeDisposed(binaryOperator.ReturnType) && isMethodReturnValueDisposed(binaryOperator) => new(binaryExpression, DirectSubscriptionIneligibility.UserDefinedOperator),
            BinaryExpression binaryExpression when IsShortCircuiting(binaryExpression) => AnalyzeShortCircuiting(binaryExpression, planner),
            BinaryExpression binaryExpression when binaryExpression.Conversion is not null => new(binaryExpression, DirectSubscriptionIneligibility.UnsupportedExpressionKind),
            BinaryExpression binaryExpression => AnalyzeNode(binaryExpression.Left, planner) is { IsEligible: false } left ? left : AnalyzeNode(binaryExpression.Right, planner),
            ConditionalExpression conditionalExpression => AnalyzeConditional(conditionalExpression, planner),
            TryExpression tryExpression => AnalyzeTry(tryExpression, planner),
            BlockExpression blockExpression when IsLet(blockExpression) => AnalyzeLet(blockExpression, planner),
            TypeBinaryExpression typeBinaryExpression when typeBinaryExpression.NodeType is not ExpressionType.TypeAs => AnalyzeNode(typeBinaryExpression.Expression, planner),
            UnaryExpression unaryExpression when unaryExpression.NodeType is ExpressionType.Quote => DirectSubscriptionAnalysis.Eligible,
            UnaryExpression unaryExpression when ExpressionObserver.IsRethrow(unaryExpression) => new(unaryExpression, DirectSubscriptionIneligibility.UnsupportedExpressionKind),
            UnaryExpression unaryExpression when unaryExpression.Method is { } unaryOperator && !ExpressionObserverOptions.CannotBeDisposed(unaryOperator.ReturnType) && isMethodReturnValueDisposed(unaryOperator) => new(unaryExpression, DirectSubscriptionIneligibility.UserDefinedOperator),
            UnaryExpression unaryExpression => AnalyzeNode(unaryExpression.Operand, planner),
            _ => new(expression, DirectSubscriptionIneligibility.UnsupportedExpressionKind)
        };
    }

    /// <summary>
    /// Determines whether the specified expression can be observed by subscribing directly to its change sources and, when it can, which subscriptions that would take
    /// </summary>
    /// <param name="expression">The expression, which may be a lambda body or the parameter-replaced expression derived from one</param>
    /// <exception cref="InsufficientExecutionStackException"><paramref name="expression"/> is nested too deeply for the stack of the calling thread</exception>
    public DirectSubscriptionPlan Plan(Expression expression)
    {
        ArgumentNullException.ThrowIfNull(expression);
        using var walk = StackRoom.BeginWalk();
        return PlanWithinWalk(expression);
    }

    /// <summary>
    /// Does what <see cref="Plan"/> does as a part of the walk under way, if any, which is how the library asks it of what it is walking
    /// </summary>
    internal DirectSubscriptionPlan PlanWithinWalk(Expression expression)
    {
        var planner = new Planner();
        var analysis = Resolved(expression, planner);
        return analysis.IsEligible ? new(analysis, planner.Subscriptions.ToArray(), planner.DeferredGroups.ToArray(), planner.Links.ToArray(), planner.Held.ToArray(), planner.Recaptured.ToArray(), planner.ResolveShared(expression)) : new(analysis, null, null, null, null, null, null);
    }

    DirectSubscriptionAnalysis Resolved(Expression expression, Planner planner)
    {
        var analysis = AnalyzeNode(expression, planner);
        if (!analysis.IsEligible)
            return analysis;
        if (planner.ConstructionMadeAgain() is { } madeAgain)
            return new(madeAgain, DirectSubscriptionIneligibility.ValueRequiresDisposal);
        planner.Resolve();
        return planner.DeferredGroups.Count > 64 ? new(expression, DirectSubscriptionIneligibility.DeferredBranch) : analysis;
    }
}
