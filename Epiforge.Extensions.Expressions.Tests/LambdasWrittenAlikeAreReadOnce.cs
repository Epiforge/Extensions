namespace Epiforge.Extensions.Expressions.Tests;

/// <summary>
/// C# makes a new expression tree each time it comes to a lambda, so an app which builds a query often hands in many that are equal
/// </summary>
[TestClass]
public class LambdasWrittenAlikeAreReadOnce
{
    const int limit = 3;

    static readonly ParameterExpression number = Expression.Parameter(typeof(int));
    static int atRest = 1;

    readonly ExpressionObserver observer = new();

    static readonly Dictionary<string, (LambdaExpression One, LambdaExpression Other)> pairs = new()
    {
        ["another constant"] = (Lambda<int>(x => x + 1), Lambda<int>(x => x + 2)),
        ["a constant of another type"] = (Lambda<object>(x => Boxed(x, 1)), Lambda<object>(x => Boxed(x, 1L))),
        ["another text"] = (Lambda<string>(x => x + "a"), Lambda<string>(x => x + "A")),
        ["another entry of an enumeration"] = (Lambda<string>(x => On(x, DayOfWeek.Friday)), Lambda<string>(x => On(x, DayOfWeek.Monday))),
        ["nothing of another type"] = (Of<string>(typeof(EqualityComparer<object>), null), Of<string>(typeof(EqualityComparer<string>), null)),
        ["another overload"] = (Lambda<string>(x => Name(x)), Lambda<string>(x => Name((long)x))),
        ["another type argument"] = (Lambda<string>(x => TypeOf<int>()), Lambda<string>(x => TypeOf<long>())),
        ["another method of an operator"] = (Added(nameof(Sum)), Added(nameof(Difference))),
        ["an operator with a method and one without"] = (Added(null), Added(nameof(Difference))),
        ["another method of a conversion"] = (Converted(nameof(Sixty)), Converted(nameof(Seventy))),
        ["another method of a unary operator"] = (Negated(nameof(Sixty)), Negated(nameof(Seventy))),
        ["checked or not"] = (Lambda<int>(x => unchecked(x * int.MaxValue)), Lambda<int>(x => checked(x * int.MaxValue))),
        ["a conversion which is checked or not"] = (Lambda<byte>(x => unchecked((byte)(x + 300))), Lambda<byte>(x => checked((byte)(x + 300)))),
        ["a conversion to another type"] = (Lambda<string>(x => Boxed(x, (short)x)), Lambda<string>(x => Boxed(x, (long)x))),
        ["another operator"] = (Lambda<bool>(x => x < limit), Lambda<bool>(x => x <= limit)),
        ["the other way round"] = (Lambda<int>(x => x - 1), Lambda<int>(x => 1 - x)),
        ["another left side"] = (Lambda<int>(x => x * 2 + 1), Lambda<int>(x => x * 3 + 1)),
        ["another condition"] = (Lambda<int>(x => x > 1 ? 1 : 2), Lambda<int>(x => x > 9 ? 1 : 2)),
        ["another value if it is met"] = (Lambda<int>(x => x > 1 ? 1 : 2), Lambda<int>(x => x > 1 ? 3 : 2)),
        ["another value if it isn't"] = (Lambda<int>(x => x > 9 ? 1 : 2), Lambda<int>(x => x > 9 ? 1 : 3)),
        ["another conversion of what isn't null"] = (Followed("a"), Followed("b")),
        ["another object a method is called on"] = (Lambda<string>(x => x.ToString()), Lambda<string>(x => (x + 1).ToString())),
        ["another constructor which is given the same"] = (Made(typeof(string)), Made(typeof(object))),
        ["another member"] = (Lambda<int>(x => new Pair(x, 7).One), Lambda<int>(x => new Pair(x, 7).Other)),
        ["another constructor"] = (Lambda<int>(x => new Pair(x).Other), Lambda<int>(x => new Pair((long)x).Other)),
        ["another type which is asked for"] = (Lambda<bool>(x => (object)x is int), Lambda<bool>(x => (object)x is long)),
        ["another place in a lambda inside"] = (Lambda<int>(x => Two((a, b) => a, x)), Lambda<int>(x => Two((a, b) => b, x))),
        ["a parameter around a lambda inside"] = (Lambda<int>(x => Two((a, b) => x, 5)), Lambda<int>(x => Two((a, b) => a, 5))),
        ["static or captured"] = Statics(5)
    };

    public static IEnumerable<object[]> Kinds =>
        pairs.Keys.Select(static kind => new object[] { kind });

    static LambdaExpression Lambda<TResult>(Expression<Func<int, TResult>> lambda) =>
        lambda;

    static LambdaExpression Added(string? method) =>
        Expression.Lambda(Expression.Add(number, Expression.Constant(2), method is null ? null : Method(method)), number);

    static LambdaExpression Converted(string method) =>
        Expression.Lambda(Expression.Convert(number, typeof(int), Method(method)), number);

    static LambdaExpression Negated(string method) =>
        Expression.Lambda(Expression.Negate(number, Method(method)), number);

    static LambdaExpression Of<T>(Type comparer, object? nothing) =>
        Expression.Lambda(Expression.Call(typeof(LambdasWrittenAlikeAreReadOnce), nameof(Named), [comparer], Expression.Constant(nothing, comparer), number), number);

    static (LambdaExpression, LambdaExpression) Statics(int captured) =>
        (Lambda<int>(x => x + atRest), Lambda<int>(x => x + captured));

    static LambdaExpression Followed(string by)
    {
        var some = Expression.Parameter(typeof(string));
        var both = typeof(string).GetMethod(nameof(string.Concat), [typeof(string), typeof(string)])!;
        return Expression.Lambda(Expression.Coalesce(Expression.Call(number, nameof(int.ToString), null), Expression.Constant("none"), Expression.Lambda(Expression.Call(both, some, Expression.Constant(by)), some)), number);
    }

    static LambdaExpression Made(Type given) =>
        Expression.Lambda(Expression.Property(Expression.New(typeof(Pair).GetConstructor(BindingFlags.Instance | BindingFlags.NonPublic, null, [given], null)!, Expression.Constant("a")), nameof(Pair.Other)), number);

    static MethodInfo Method(string name) =>
        typeof(LambdasWrittenAlikeAreReadOnce).GetMethod(name, BindingFlags.NonPublic | BindingFlags.Static)!;

    static string Boxed(int number, object other) =>
        $"{number} {other.GetType()}";

    static int Difference(int one, int other) =>
        one - other;

    static string Name(int number) =>
        $"int {number}";

    static string Name(long number) =>
        $"long {number}";

    static string Named<T>(T? nothing, int number) =>
        $"{typeof(T)} {number} {nothing}";

    static string On(int number, DayOfWeek day) =>
        $"{number} {day}";

    static int Seventy(int number) =>
        70 + number;

    static int Sixty(int number) =>
        60 + number;

    static int Sum(int one, int other) =>
        one + other;

    static int Two(Expression<Func<int, int, int>> of, int number) =>
        of.Compile()(number, 9);

    static string TypeOf<T>() =>
        $"{typeof(T)}";

    readonly struct Pair
    {
        internal Pair(int one, int other = 1) =>
            (One, Other) = (one, other);

        internal Pair(object _) =>
            (One, Other) = (0, 3);

        internal Pair(string _) =>
            (One, Other) = (0, 4);

        internal Pair(long one) =>
            (One, Other) = ((int)one, 2);

        internal int One { get; }

        internal int Other { get; }
    }

    static string Said(LambdaExpression lambda)
    {
        try
        {
            return $"{lambda.Compile().DynamicInvoke(limit)}";
        }
        catch (TargetInvocationException ex)
        {
            return ex.InnerException!.GetType().Name;
        }
    }

    [DynamicData(nameof(Kinds))]
    [TestMethod]
    public void ButNotIfTheyDifferIn(string kind)
    {
        atRest = 1;
        var (one, other) = pairs[kind];
        observer.UnhandledException += (_, e) => e.Handled = true;
        Assert.AreNotEqual(Said(one), Said(other));
        foreach (var lambda in new[] { one, other, one })
            Assert.AreEqual(Said(lambda), ((string)GetType().GetMethod(nameof(Shown), BindingFlags.Instance | BindingFlags.NonPublic)!.MakeGenericMethod(lambda.ReturnType).Invoke(this, [lambda])!));
    }

    /// <summary>
    /// Their hash codes only make it quick, so what is written must tell them apart by itself
    /// </summary>
    [DynamicData(nameof(Kinds))]
    [TestMethod]
    public void AlsoIfTheirHashCodesWereTheSame(string kind)
    {
        var written = typeof(CollectionObserver).Assembly.GetType($"{typeof(CollectionObserver).Namespace}.Written")!;
        var areAlike = written.GetMethod("AreAlike", BindingFlags.NonPublic | BindingFlags.Static)!;
        var of = written.GetMethod("Of", BindingFlags.NonPublic | BindingFlags.Static)!;
        var (one, other) = pairs[kind];
        Assert.IsTrue(of.Invoke(null, [one.Parameters[0], one.Body, typeof(int)]) is null || areAlike.Invoke(null, [one.Body, one.Body]) is true);
        Assert.AreEqual(false, areAlike.Invoke(null, [one.Body, other.Body]));
        var make = written.GetConstructors(BindingFlags.NonPublic | BindingFlags.Instance).Single();
        Assert.AreNotEqual(make.Invoke([one.Body, typeof(int), 0]), make.Invoke([other.Body, typeof(int), 0]));
        Assert.AreEqual(make.Invoke([number, typeof(int), 0]), make.Invoke([Expression.Parameter(typeof(int)), typeof(int), 0]));
    }

    string Shown<TResult>(Expression<Func<int, TResult>> lambda)
    {
        var elements = new CollectionObserver(new ExpressionObserverOptions());
        elements.UnhandledException += (_, e) => e.Handled = true;
        using var all = elements.ObserveReadOnlyList(new ObservableCollection<int> { limit });
        var (first, second) = (pairs.Values.First(pair => pair.One == lambda || pair.Other == lambda), observer.Observe(lambda, limit).Evaluation);
        using var one = all.ObserveSelect((Expression<Func<int, TResult>>)first.One);
        using var other = all.ObserveSelect((Expression<Func<int, TResult>>)first.Other);
        var query = first.One == lambda ? one : other;
        var ofQuery = Text(query.OperationFault, query[0]);
        Assert.AreEqual(Text(second.Fault, second.Result), ofQuery);
        return ofQuery;

        static string Text(Exception? fault, TResult? result) =>
            fault is null ? $"{result}" : (fault as EvaluationFaultException ?? fault).GetBaseException().GetType().Name;
    }

    /// <summary>
    /// The value of the one which was read first must not take the place of the other's
    /// </summary>
    [TestMethod]
    public void AndEachReadsWhatItCaptured()
    {
        var (one, two) = (new Runner("one", 1), new Runner("two", 2));
        IObservableExpression<int, int> with(Runner runner) =>
            observer.Observe(x => x + runner.Minutes, 10);
        using var first = with(one);
        using var second = with(two);
        two.Minutes = 5;
        Assert.AreEqual((11, 15), (first.Evaluation.Result, second.Evaluation.Result));
    }

    [NotByTheGraph("The graph doesn't tell a parameter of another lambda from the lambda's own")]
    [TestMethod]
    public void NorIsAParameterOfAnotherLambdaTakenForItsOwn()
    {
        var elements = new CollectionObserver();
        using var all = elements.ObserveReadOnlyList(new ObservableCollection<int> { 1 });
        var other = Expression.Parameter(typeof(int));
        foreach (var body in new Expression[] { number, Expression.Add(number, Expression.Property(Expression.Constant(new Runner("one", 0)), nameof(Runner.Minutes))) })
        {
            using var own = all.ObserveSum(Expression.Lambda<Func<int, int>>(body, number));
            Assert.AreEqual(1, own.Evaluation.Result);
            Assert.Throws<Exception>(() => all.ObserveSum(Expression.Lambda<Func<int, int>>(body, other)));
        }
    }

#if NET10_0_OR_GREATER
    [NotByTheGraph("The graph keeps no plans of lambdas")]
    [TestMethod]
    public void SoOneMoreNeedsNoReading()
    {
        var elements = new CollectionObserver();
        using var all = elements.ObserveReadOnlyList(new ObservableCollection<int>());
        var totals = Enumerable.Range(0, 64).Select(_ => all.ObserveSum(x => x * 2 + 1)).ToList();
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 16; ++i)
            totals.Add(all.ObserveSum(x => x * 2 + 1));
        Assert.IsLessThan(2000, (GC.GetAllocatedBytesForCurrentThread() - before) / 16);
        totals.ForEach(static total => total.Dispose());
    }

    [NotByTheGraph("The graph keeps no plans of lambdas")]
    [TestMethod]
    public void NorDoesTheSameOneAgainThatCaptures()
    {
        var elements = new CollectionObserver();
        using var all = elements.ObserveReadOnlyList(new ObservableCollection<int>());
        var runner = new Runner("one", 1);
        Expression<Func<int, int>> lambda = x => x + runner.Minutes;
        var totals = Enumerable.Range(0, 64).Select(_ => all.ObserveSum(lambda)).ToList();
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 16; ++i)
            totals.Add(all.ObserveSum(lambda));
        Assert.IsLessThan(1500, (GC.GetAllocatedBytesForCurrentThread() - before) / 16);
        totals.ForEach(static total => total.Dispose());
    }

#endif
    /// <summary>
    /// What a lambda captured, or yielded, goes with whoever holds the lambda
    /// </summary>
    [TestMethod]
    public void AndNothingOfTheAppsIsKept()
    {
        var elements = new CollectionObserver();
        using var all = elements.ObserveReadOnlyList(new ObservableCollection<int> { 1 });
        var gone = Use(all);
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        Assert.IsFalse(gone.Runner.IsAlive);
        Assert.IsFalse(gone.Made.IsAlive);
        Assert.IsFalse(gone.Lambda.IsAlive);
    }

    /// <summary>
    /// What was read long ago goes once there are a thousand others
    /// </summary>
    [NotByTheGraph("The graph keeps no plans of lambdas")]
    [TestMethod]
    public void NorAreMoreThanAThousandRemembered()
    {
        var elements = new CollectionObserver();
        using var all = elements.ObserveReadOnlyList(new ObservableCollection<int>());
        var first = Ask(0);
        for (var i = 1; i <= 1024; ++i)
            Ask(i);
        GC.Collect();
        Assert.IsFalse(first.IsAlive);

        [MethodImpl(MethodImplOptions.NoInlining)]
        WeakReference Ask(int added)
        {
            var lambda = Expression.Lambda<Func<int, int>>(Expression.Add(number, Expression.Constant(added)), number);
            all.ObserveSum(lambda).Dispose();
            return new(lambda.Body);
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    static (WeakReference Runner, WeakReference Made, WeakReference Lambda) Use(IObservableCollectionQuery<int> all)
    {
        var runner = new Runner("one", 1);
        Expression<Func<int, int>> lambda = x => x + runner.Minutes;
        using var total = all.ObserveSum(lambda);
        using var again = all.ObserveSum(lambda);
        using var made = all.ObserveSelect(x => new Runner("made", x));
        return (new(runner), new(made[0]), new(lambda));
    }
}
