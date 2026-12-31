namespace Epiforge.Extensions.Expressions.Observable.Query;

/// <summary>
/// Evaluates a lambda for an element, showing what it gets to on the way
/// </summary>
delegate TResult Evaluator<T, TResult>(T element, Reach<T>? own, SharedReach<T>? shared);

/// <summary>
/// What a lambda reads, whatever it yields
/// </summary>
/// <param name="Names">The properties it reads of its element</param>
/// <param name="Own">What it gets to from its element</param>
/// <param name="Shared">What it gets to from what it captured, which is the same for every element</param>
sealed record Plan<T>(string[] Names, Step[] Own, Step[] Shared)
{
    /// <summary>
    /// That of a query which places elements and reads nothing of them
    /// </summary>
    internal static readonly Plan<T> Deaf = new([], [], []) { Listens = false };

    readonly string? name = Names.Length == 1 ? Names[0] : null;

    /// <summary>
    /// Whether nothing which announces changes has a part in what the lambda yields
    /// </summary>
    internal bool IsFixed =>
        (!Listens || !LambdaReader<T>.MayAnnounce(typeof(T))) && Names.Length == 0 && Own.Length == 0 && Shared.Length == 0;

    /// <summary>
    /// Which of the parts read or compared for all elements stand within another, by which they are judged
    /// </summary>
    internal bool[] AreWithinOthers { get; init; } = [];

    /// <summary>
    /// Whether methods are asked, which may read anything of an element, so that they are asked again when it announces that all of it changed
    /// </summary>
    internal bool AsksMethods { get; init; }

    /// <summary>
    /// Whether elements are listened to at all
    /// </summary>
    internal bool Listens { get; init; } = true;

    /// <summary>
    /// Whether all the lambda gets to from its element is what is in the element itself, so that there is nothing to hear for one which doesn't announce that
    /// </summary>
    internal bool LooksIntoElementOnly { get; init; }

    /// <summary>
    /// Whether an element may show anything the lambda makes which is to be disposed of
    /// </summary>
    internal bool Makes { get; } = Array.Exists(Own, step => step.IsToBeDisposedOf);

    /// <summary>
    /// Whether something may be disposed of which the lambda yielded or made something from, since it makes it or gets it from a query
    /// </summary>
    internal bool MayEnd { get; init; }

    /// <summary>
    /// What it has in common with every lambda it is the plan of, or null if it is of one alone
    /// </summary>
    internal Shape? Shape { get; init; }

    internal bool Reads(string? propertyName) =>
        string.IsNullOrEmpty(propertyName) ? Names.Length > 0 || AsksMethods : ReferenceEquals(propertyName, name) || Array.IndexOf(Names, propertyName) >= 0;
}

/// <summary>
/// A lambda ready to be evaluated: its plan, and its code bound to what it captured
/// </summary>
readonly record struct Reading<T, TResult>(Plan<T> Plan, Evaluator<T, TResult> Evaluate);

/// <summary>
/// Compiles each shape of lambda once, whatever it captured
/// </summary>
sealed class Plans(ExpressionObserverOptions options, CollectionObserver observer)
{
    const int kept = 1024;

    readonly ExpressionObserver? graph = options.UseObservationAcceleration ? null : new(observer);
    readonly ConditionalWeakTable<LambdaExpression, LambdaExpression> optimized = [];
    readonly Dictionary<Shape, object> plans = [];
    readonly ConditionalWeakTable<LambdaExpression, object> read = [];
    readonly ConditionalWeakTable<Expression, object> readings = [];
    readonly Dictionary<Written, object> written = [];

    /// <summary>
    /// Yields what the app's own method makes of a lambda, or the lambda if there is no such method
    /// </summary>
    internal TLambda Optimized<TLambda>(TLambda lambda)
        where TLambda : LambdaExpression =>
        options.Optimizer is { } optimizer ? (TLambda)optimized.GetValue(lambda, lambda => (LambdaExpression?)optimizer(lambda) ?? lambda) : lambda;

    internal Reading<T, TResult> Read<T, TResult>(ParameterExpression parameter, Expression body) =>
        Read<T, TResult>(parameter, body, out _);

    /// <summary>
    /// Reads a lambda, unless this very one was read before, or one which was written the same and captures nothing
    /// </summary>
    internal Reading<T, TResult> Read<T, TResult>(ParameterExpression parameter, Expression body, out object?[] captured) =>
        Read<T, TResult>(parameter, body, true, out captured);

    Reading<T, TResult> Read<T, TResult>(ParameterExpression parameter, Expression body, bool mayComeAgain, out object?[] captured)
    {
        if (graph is not null)
            return ReadAnew<T, TResult>(parameter, body, out captured);
        if (Written.Of(parameter, body, typeof(Reading<T, TResult>)) is { } like)
        {
            captured = [];
            object? before;
            lock (written)
                written.TryGetValue(like, out before);
            if (before is Reading<T, TResult> known)
                return known;
            var first = ReadAnew<T, TResult>(parameter, body, out captured);
            lock (written)
            {
                if (written.Count == kept)
                    written.Clear();
                written[like] = first;
            }
            return first;
        }
        if (mayComeAgain && readings.TryGetValue(body, out var same) && same is (ParameterExpression given, Reading<T, TResult> read, object?[] values) && given == parameter)
        {
            captured = values;
            return read;
        }
        var reading = ReadAnew<T, TResult>(parameter, body, out captured);
        if (mayComeAgain)
            readings.AddOrUpdate(body, (parameter, reading, captured));
        return reading;
    }

    Reading<T, TResult> ReadAnew<T, TResult>(ParameterExpression parameter, Expression body, out object?[] captured)
    {
        var reader = new LambdaReader<T>(parameter, options);
        var rewritten = reader.Visit(body);
        var shape = reader.Shape;
        if (graph is not null)
            return GraphObservation<T>.Read<TResult>(graph, reader, parameter, body, out captured);
        object? found = null;
        if (shape is not null)
            lock (plans)
                plans.TryGetValue(shape, out found);
        if (found is not (Plan<T> plan, Func<object?[], Evaluator<T, TResult>> bind))
        {
            plan = reader.Plan with { Shape = shape };
            bind = reader.Compile<TResult>(rewritten);
            if (shape is not null)
                lock (plans)
                {
                    if (plans.Count == kept)
                        plans.Clear();
                    plans[shape] = (plan, bind);
                }
        }
        captured = reader.Captured;
        return new(plan, bind(captured));
    }

    /// <summary>
    /// Reads a lambda which may well be given again, for something else, only the first time it is taken in this way
    /// </summary>
    /// <param name="lambda">The lambda, which this remembers for as long as somebody else holds it</param>
    /// <param name="take">Yields what stands for all it is given, and its body as it reads that</param>
    internal Reading<T, TResult> ReadOnce<T, TResult>(LambdaExpression lambda, Func<LambdaExpression, (ParameterExpression Parameter, Expression Body)> take)
    {
        if (read.TryGetValue(lambda, out var before) && before is (Delegate way, Reading<T, TResult> known) && way.Equals(take))
            return known;
        var (parameter, body) = take(lambda);
        var reading = Read<T, TResult>(parameter, body, false, out _);
        read.AddOrUpdate(lambda, (way: (Delegate)take, reading));
        return reading;
    }
}
