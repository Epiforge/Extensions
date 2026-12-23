namespace Epiforge.Extensions.Expressions.Observable.Query;

/// <summary>
/// What a query building an observation of each occurrence makes of its lambda once, with the first occurrence it holds by an <see cref="UnheardObservation{TArgument, TResult}"/>: the lambda compiled, to evaluate an element it cannot hear, and the lambda with each first read of the element, which the query cannot hear, made a slot to be filled with what that read yields for an element, so that an observation of the lambda so filled hears what an observation of the element would but the element itself
/// </summary>
/// <remarks>
/// Filled with what an element reads now, the lambda takes the branches the element takes, so that only what those read is heard, reads an index or a key the element yields as the element yields it, so that the contents there are heard as an observation of the element hears them, and reads beyond what the element yields, so that an object the element links to is heard. Each first read of the element is read again whenever the element is evaluated, beside the evaluation itself, including those in branches the element does not take. Where reading one throws, its slot is filled with the default of its type, so that what is heard while the element's evaluation is faulted may be what another branch reads. Where the lambda reaches a member of the element otherwise than by reading it directly, as through a coalescence, a conditional choosing the element, or a method yielding it, what is heard includes the element itself, so that hearing fails where the element refuses a handler. What is heard has the element evaluated again only where the lambda so filled yields something else, so that where what the element reads changed unheard, as a link the element came to follow, a change heard which leaves what the lambda filled with what was read before yields as it was, as a condition it keeps false, does not have the element evaluated again until something heard changes what that yields.
/// </remarks>
sealed class UnheardLambda<TArgument, TResult>
{
    /// <summary>
    /// Makes a slot of each first read of the element, a member, an index or a call of the element itself, and of the element where it is read as a whole, so that what is read beyond them stays in the lambda to be heard; the arguments of an index or a call of the element are kept beside its slot, to be heard though the read is not; a read which cannot fill a slot, as one of no value or of a type which cannot be boxed, or which reads a parameter of a lambda within the lambda, leaves nothing to be heard
    /// </summary>
    sealed class Freezer(ParameterExpression parameter) :
        StackGuardedExpressionVisitor
    {
        internal readonly List<Expression> Parts = [];
        internal readonly List<ParameterExpression> Slots = [];
        internal bool Unfreezable;

        sealed class OtherParameterFinder(ParameterExpression parameter) :
            StackGuardedExpressionVisitor
        {
            internal bool Found;

            protected override Expression VisitParameter(ParameterExpression node)
            {
                if (node != parameter)
                    Found = true;
                return node;
            }
        }

        bool ReadsAnotherParameter(Expression expression)
        {
            var finder = new OtherParameterFinder(parameter);
            finder.Visit(expression);
            return finder.Found;
        }

        static bool CanBeFilled(Type type) =>
            type != typeof(void) && !type.IsByRef && !type.IsPointer && !type.IsByRefLike;

        bool IsTheElement(Expression? node) =>
            node switch
            {
                ParameterExpression readParameter => readParameter == parameter,
                UnaryExpression { NodeType: ExpressionType.Convert or ExpressionType.ConvertChecked or ExpressionType.TypeAs } conversion => IsTheElement(conversion.Operand),
                _ => false
            };

        bool IsFirstRead(Expression node) =>
            node switch
            {
                MemberExpression member => member.Expression is { } instance && IsTheElement(instance),
                IndexExpression index => index.Object is { } indexed && IsTheElement(indexed),
                MethodCallExpression call => call.Object is { } instance && IsTheElement(instance),
                _ => false
            };

        static Expression Boxed(Expression expression) =>
            expression.Type == typeof(object) ? expression : Expression.Convert(expression, typeof(object));

        [return: NotNullIfNotNull(nameof(node))]
        public override Expression? Visit(Expression? node)
        {
            if (node is null || !IsTheElement(node) && !IsFirstRead(node))
                return base.Visit(node);
            if (!CanBeFilled(node.Type) || ReadsAnotherParameter(node))
            {
                Unfreezable = true;
                return node;
            }
            var slot = Expression.Parameter(node.Type);
            Parts.Add(node);
            Slots.Add(slot);
            var arguments = node switch
            {
                IndexExpression index => index.Arguments,
                MethodCallExpression call => call.Arguments,
                _ => null
            };
            if (arguments is not { Count: > 0 })
                return slot;
            var kept = new Expression[arguments.Count + 1];
            kept[0] = Boxed(slot);
            for (var i = 0; i < arguments.Count; ++i)
            {
                if (!CanBeFilled(arguments[i].Type))
                {
                    Unfreezable = true;
                    return node;
                }
                kept[i + 1] = Boxed(Visit(arguments[i]));
            }
            return Expression.Convert(Expression.Call(keptBesideMethod, ArrayOfObjects(kept)), node.Type);
        }
    }

    /// <summary>
    /// Makes an array of objects, whose type is known where this is compiled
    /// </summary>
    [UnconditionalSuppressMessage("AOT", "IL3050", Justification = "The array is of object, whose array type every program already has")]
    static NewArrayExpression ArrayOfObjects(Expression[] objects) =>
        Expression.NewArrayInit(typeof(object), objects);

    /// <summary>
    /// Stands, in the lambda before it is observed, for the slot of a read of the element whose arguments are kept beside it, the first of what it is given; never called, as <see cref="Hoister"/> takes it out
    /// </summary>
    static object? KeptBeside(object?[] slotAndArguments) =>
        throw new NotSupportedException("a read kept beside its arguments was evaluated rather than taken apart");

    static readonly MethodInfo keptBesideMethod = OwedInterrupts.Once(static () => typeof(UnheardLambda<TArgument, TResult>).GetMethod(nameof(KeptBeside), BindingFlags.NonPublic | BindingFlags.Static)!);

    /// <summary>
    /// Takes the arguments kept beside each read of the element out of the lambda, once its branches have been pruned, leaving the read's slot where it stood, so that an observation of the lambda and of the arguments of reads its branches reach hears them
    /// </summary>
    sealed class Hoister :
        StackGuardedExpressionVisitor
    {
        internal readonly List<Expression> Arguments = [];

        protected override Expression VisitMethodCall(MethodCallExpression node)
        {
            if (node.Method != keptBesideMethod || node.Arguments[0] is not NewArrayExpression kept)
                return base.VisitMethodCall(node);
            for (var i = 1; i < kept.Expressions.Count; ++i)
                Arguments.Add(Visit(kept.Expressions[i]));
            return Visit(kept.Expressions[0]);
        }
    }

    sealed class Filler(IReadOnlyList<ParameterExpression> slots, IReadOnlyList<Expression> values) :
        StackGuardedExpressionVisitor
    {
        protected override Expression VisitParameter(ParameterExpression node)
        {
            for (var i = 0; i < slots.Count; ++i)
                if (slots[i] == node)
                    return values[i];
            return node;
        }
    }

    /// <summary>
    /// Keeps of each conditional, and of each logical and or or, only what the element's evaluation reaches, where what decides it reads nothing but what was filled in, so that only what the element's branches read is heard however the observer evaluates the others
    /// </summary>
    sealed class Pruner :
        StackGuardedExpressionVisitor
    {
        static bool? Decided(Expression test)
        {
            if (Reads(test))
                return null;
            try
            {
                return Expression.Lambda<Func<bool>>(test).Compile(true)();
            }
            catch (Exception)
            {
                return null;
            }
        }

        protected override Expression VisitBinary(BinaryExpression node)
        {
            if (node.NodeType is ExpressionType.AndAlso or ExpressionType.OrElse && node.Method is null && node.Left.Type == typeof(bool))
            {
                var left = Visit(node.Left);
                if (Decided(left) is { } decided)
                    return decided == (node.NodeType == ExpressionType.AndAlso) ? Visit(node.Right) : left;
                return node.Update(left, node.Conversion, Visit(node.Right));
            }
            return base.VisitBinary(node);
        }

        protected override Expression VisitConditional(ConditionalExpression node)
        {
            var test = Visit(node.Test);
            if (Decided(test) is { } decided)
            {
                var taken = Visit(decided ? node.IfTrue : node.IfFalse);
                return taken.Type == node.Type ? taken : node.Type == typeof(void) ? Expression.Block(typeof(void), taken) : Expression.Convert(taken, node.Type);
            }
            return node.Update(test, Visit(node.IfTrue), Visit(node.IfFalse));
        }
    }

    static bool Reads(Expression expression)
    {
        var liveFinder = new LiveFinder();
        liveFinder.Visit(expression);
        return liveFinder.ReadsAnything;
    }

    sealed class LiveFinder :
        StackGuardedExpressionVisitor
    {
        internal bool ReadsAnything;

        [return: NotNullIfNotNull(nameof(node))]
        public override Expression? Visit(Expression? node)
        {
            if (node is MemberExpression or IndexExpression or MethodCallExpression or InvocationExpression or NewExpression or MemberInitExpression or ListInitExpression && !(node is MethodCallExpression { Method: var method } && method == keptBesideMethod))
                ReadsAnything = true;
            return ReadsAnything ? node : base.Visit(node);
        }

    }

    UnheardLambda(Func<TArgument, TResult> evaluate, Expression? hearingBody, ParameterExpression[] slots, Func<TArgument, object?>[] parts, Type[] partTypes)
    {
        Evaluate = evaluate;
        this.hearingBody = hearingBody;
        this.slots = slots;
        this.parts = parts;
        this.partTypes = partTypes;
    }

    internal readonly Func<TArgument, TResult> Evaluate;
    readonly Expression? hearingBody;
    readonly Func<TArgument, object?>[] parts;
    readonly Type[] partTypes;
    readonly ParameterExpression[] slots;

    /// <summary>
    /// Gets whether the lambda reads anything but what it reads through the element, so that there is something to hear
    /// </summary>
    internal bool Hears =>
        hearingBody is not null;

    /// <summary>
    /// Reads every part of the lambda read through an element, keeping what reading one throws as the part's default
    /// </summary>
    internal object?[] ReadParts(TArgument argument)
    {
        var read = new object?[parts.Length];
        for (var i = 0; i < parts.Length; ++i)
            try
            {
                read[i] = parts[i](argument);
            }
            catch (Exception)
            {
                read[i] = null;
            }
        return read;
    }

    /// <summary>
    /// Makes the lambda an observation of which hears what the lambda reads for an element but the element itself, its parts read through the element filled with what was read of them
    /// </summary>
    internal Expression<Func<object?>> Hearing(object?[] read)
    {
        var values = new Expression[slots.Length];
        for (var i = 0; i < values.Length; ++i)
            values[i] = read[i] is { } value ? Expression.Constant(value, partTypes[i]) : Expression.Default(partTypes[i]);
        var hoister = new Hoister();
        var filled = hoister.Visit(new Pruner().Visit(new Filler(slots, values).Visit(hearingBody!)));
        var boxed = filled.Type == typeof(object) ? filled : Expression.Convert(filled, typeof(object));
        if (hoister.Arguments.Count == 0)
            return Expression.Lambda<Func<object?>>(boxed);
        var heard = new Expression[hoister.Arguments.Count + 1];
        heard[0] = boxed;
        for (var i = 0; i < hoister.Arguments.Count; ++i)
            heard[i + 1] = hoister.Arguments[i].Type == typeof(object) ? hoister.Arguments[i] : Expression.Convert(hoister.Arguments[i], typeof(object));
        return Expression.Lambda<Func<object?>>(ArrayOfObjects(heard));
    }

    internal static UnheardLambda<TArgument, TResult> Of(Expression<Func<TArgument, TResult>> lambda)
    {
        var evaluate = lambda.Compile();
        var parameter = lambda.Parameters[0];
        var freezer = new Freezer(parameter);
        var body = freezer.Visit(lambda.Body);
        if (freezer.Unfreezable)
            return new(evaluate, null, [], [], []);
        var partCount = freezer.Parts.Count;
        var parts = new Func<TArgument, object?>[partCount];
        var partTypes = new Type[partCount];
        for (var i = 0; i < partCount; ++i)
        {
            var part = freezer.Parts[i];
            partTypes[i] = part.Type;
            parts[i] = Expression.Lambda<Func<TArgument, object?>>(part.Type == typeof(object) ? part : Expression.Convert(part, typeof(object)), parameter).Compile();
        }
        var liveFinder = new LiveFinder();
        liveFinder.Visit(body);
        return new(evaluate, liveFinder.ReadsAnything && body.Type != typeof(void) ? body : null, [.. freezer.Slots], parts, partTypes);
    }
}
