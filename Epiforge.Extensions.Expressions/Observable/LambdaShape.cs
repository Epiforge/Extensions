namespace Epiforge.Extensions.Expressions.Observable;

/// <summary>
/// The code compiled of evaluations alike but for the objects they captured, which holds nothing any of them captured and is found by the very expression compiled, so that nothing decided of one lambda is taken for another's
/// </summary>
sealed class LambdaShape
{
    /// <summary>
    /// Puts an expression in the place of each constant which has a place
    /// </summary>
    sealed class Lifter(CapturedConstants captured, Func<int, Expression> place) :
        StackGuardedExpressionVisitor
    {
        protected override Expression VisitConstant(ConstantExpression node) =>
            captured.PlaceOf(node) is var found && found >= 0 ? place(found) : node;
    }

    /// <summary>
    /// The shapes last used, up to a number, held though nothing uses them, since what was closed is often opened again
    /// </summary>
    internal sealed class Kept(int most)
    {
        readonly LinkedList<LambdaShape> shapes = [];

        /// <summary>
        /// Keeps a shape as the one used last, in the place of the one unused for longest where there are as many as may be, unless a type in it can be unloaded, which keeping it would prevent
        /// </summary>
        internal void Keep(LambdaShape shape)
        {
            if (most == 0 || shape.isCollectible)
                return;
            lock (shapes)
            {
                if (shape.kept is { } kept)
                {
                    shapes.Remove(kept);
                    shapes.AddLast(kept);
                    return;
                }
                if (shapes.Count == most)
                {
                    shapes.First!.Value.kept = null;
                    shapes.RemoveFirst();
                }
                shape.kept = shapes.AddLast(shape);
            }
        }
    }

    /// <summary>
    /// The shapes in use and those kept, each found by the outline of an evaluation alike
    /// </summary>
    internal sealed class Cache
    {
        int count;
        readonly Dictionary<int, List<WeakReference<LambdaShape>>> shapes = [];
        int sweepAt = 64;

        internal LambdaShape? Find(Key key)
        {
            lock (shapes)
            {
                if (!shapes.TryGetValue(key.HashCode, out var alike))
                    return null;
                for (var i = 0; i < alike.Count; ++i)
                    if (alike[i].TryGetTarget(out var shape) && shape.key.IsOf(key))
                        return shape;
                return null;
            }
        }

        internal LambdaShape Add(LambdaShape shape)
        {
            lock (shapes)
            {
                if (Find(shape.key) is { } earlier)
                    return earlier;
                if (!shapes.TryGetValue(shape.key.HashCode, out var alike))
                    shapes.Add(shape.key.HashCode, alike = []);
                alike.Add(new(shape));
                if (++count >= sweepAt)
                    Sweep();
                return shape;
            }
        }

        void Sweep()
        {
            count = 0;
            foreach (var (hashCode, alike) in shapes.ToArray())
            {
                alike.RemoveAll(static each => !each.TryGetTarget(out _));
                count += alike.Count;
                if (alike.Count == 0)
                    shapes.Remove(hashCode);
            }
            sweepAt = Math.Max(64, count * 2);
        }
    }

    /// <summary>
    /// What an evaluation is alike in with others of its shape, and the constants it is not
    /// </summary>
    internal sealed class Outline
    {
        /// <summary>
        /// Finds whether an expression quotes one, which evaluating gives as it is, and so with its constants
        /// </summary>
        sealed class QuoteFinder :
            StackGuardedExpressionVisitor
        {
            internal bool Found;

            [return: NotNullIfNotNull(nameof(node))]
            public override Expression? Visit(Expression? node) =>
                Found || (Found = node is UnaryExpression { NodeType: ExpressionType.Quote }) ? node : base.Visit(node);
        }

        Outline(object?[] diagram, CapturedConstants captured)
        {
            Captured = captured;
            this.diagram = diagram;
            var hash = new HashCode();
            for (var i = 0; i < diagram.Length; ++i)
                hash.Add(diagram[i]);
            hashCode = hash.ToHashCode();
        }

        readonly object?[] diagram;
        readonly int hashCode;

        internal readonly CapturedConstants Captured;

        internal static Outline? Of(LambdaExpression lambdaExpression)
        {
            var finder = new QuoteFinder();
            finder.Visit(lambdaExpression.Body);
            if (finder.Found)
                return null;
            var captured = new CapturedConstants();
            var diagram = ExpressionDiagramGenerator.GenerateDiagram(lambdaExpression, captured);
            return captured.AreAllPlaced ? new(diagram, captured) : null;
        }

        internal Key ToKey() =>
            new(diagram, hashCode);
    }

    /// <summary>
    /// What equal outlines have in common, which holds nothing any evaluation captured
    /// </summary>
    internal readonly struct Key(object?[] diagram, int hashCode)
    {
        readonly object?[] diagram = diagram;

        internal readonly int HashCode = hashCode;

        internal bool IsCollectible =>
            Array.Exists(diagram, static element => element is ConstructorInfo constructor ? constructor.DeclaringType!.IsCollectible : element is MemberInfo { IsCollectible: true });

        internal bool IsOf(Key other)
        {
            if (HashCode != other.HashCode || diagram.Length != other.diagram.Length)
                return false;
            for (var i = 0; i < diagram.Length; ++i)
                if (!Equals(diagram[i], other.diagram[i]))
                    return false;
            return true;
        }
    }

    internal LambdaShape(Key key, Delegate evaluation)
    {
        this.key = key;
        Evaluation = evaluation;
        isCollectible = key.IsCollectible;
    }

    readonly bool isCollectible;
    LinkedListNode<LambdaShape>? kept;
    readonly Key key;

    internal readonly Delegate Evaluation;

    /// <summary>
    /// Compiles an evaluation which takes the instances its constants held, or finds that of one alike
    /// </summary>
    internal static (Func<TArgument, object?[], object[], TResult> Evaluate, object[] Constants, LambdaShape? Shape) Compile<TArgument, TResult>(Cache cache, Kept kept, Expression body, ParameterExpression argument, ParameterExpression state)
    {
        var instances = Expression.Parameter(typeof(object[]), "instances");
        if (Outline.Of(Expression.Lambda<Func<TArgument, object?[], TResult>>(body, argument, state)) is not { Captured: var captured } outline)
            return (Compile(body), [], null);
        var constants = new object[captured.Count];
        for (var i = 0; i < constants.Length; ++i)
            constants[i] = captured[i].Value!;
        var shape = cache.Find(outline.ToKey()) ?? cache.Add(new(outline.ToKey(), Compile(new Lifter(captured, place => Expression.Convert(Expression.ArrayIndex(instances, Expression.Constant(place)), captured[place].Type)).Visit(body)!)));
        kept.Keep(shape);
        return ((Func<TArgument, object?[], object[], TResult>)shape.Evaluation, constants, shape);

        Func<TArgument, object?[], object[], TResult> Compile(Expression evaluation) =>
            Expression.Lambda<Func<TArgument, object?[], object[], TResult>>(evaluation, argument, state, instances).Compile();
    }
}
