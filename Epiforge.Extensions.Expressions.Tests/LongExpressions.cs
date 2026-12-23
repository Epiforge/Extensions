namespace Epiforge.Extensions.Expressions.Tests;

/// <summary>
/// Expressions far longer or more deeply nested than a thread's stack could be walked down, which are compared and hashed all the same, and which are refused with an exception where a tree is to be walked down
/// </summary>
/// <remarks>
/// A stack which overflows ends its process, so each of these runs in a process of its own, which the test assembly's module initializer turns into the row named to it
/// </remarks>
[TestClass]
public class LongExpressions
{
    public class Nested
    {
        public Nested Inner { get; } = null!;
        public int Number { get; set; }
    }

    const int depth = 20_000;
    const string small = "on a small thread";
    const string starved = "on a very small thread";
    const string rowVariable = "EPIFORGE_EXTENSIONS_EXPRESSIONS_TESTS_ROW";

    static readonly Expressions.ExpressionEqualityComparer comparer = Expressions.ExpressionEqualityComparer.Default;

    static readonly SortedDictionary<string, Action> rows = new(StringComparer.Ordinal)
    {
        ["analyzing"] = () => Refuses(Addition, static expression =>
        {
            Assert.IsTrue(new DirectSubscriptionAnalyzer().Analyze(expression).IsEligible);
            return expression;
        }),
        ["planning"] = () => Refuses(Addition, static expression =>
        {
            Assert.IsTrue(new DirectSubscriptionAnalyzer().Plan(expression).IsEligible);
            return expression;
        }),
        ["comparing additions leaning left"] = () => Compares(first => Chain(first, static (inner, number) => Expression.Add(inner, number))),
        ["comparing additions leaning right"] = () => Compares(first => Chain(first, static (inner, number) => Expression.Add(number, inner))),
        ["comparing calls"] = () => Compares(first => Chain(first, static (inner, number) => Expression.Call(typeof(Math).GetMethod(nameof(Math.Max), [typeof(int), typeof(int)])!, inner, number))),
        ["comparing conditionals"] = () => Compares(first => Chain(first, static (inner, number) => Expression.Condition(Expression.Constant(true), number, inner))),
        ["comparing lambdas"] = () => Compares(first => Chain(first, static (inner, number) =>
        {
            var parameter = Expression.Parameter(typeof(int));
            return Expression.Invoke(Expression.Lambda<Func<int, int>>(inner, parameter), number);
        })),
        ["comparing member initializers"] = () => Compares(first => Initialization(first)),
        ["comparing switches"] = () => Compares(first => Chain(first, static (inner, number) => Expression.Switch(number, inner, Expression.SwitchCase(Expression.Constant(1), Expression.Constant(2))))),
        ["duplicating"] = () => Refuses(Addition, static expression => expression.Duplicate()),
        ["duplicating member initializers"] = () => Refuses(Initialization, static expression => expression.Duplicate()),
        ["comparing blocks within blocks " + small] = () => ComparesWhatWasMadeElsewhere(static (inner, number) => Expression.Block(number, inner)),
        ["comparing conditionals within the first branch " + small] = () => ComparesWhatWasMadeElsewhere(static (inner, number) => Expression.Condition(Expression.Constant(true), inner, number)),
        ["comparing converted coalescences within coalescences " + small] = () => ComparesWhatWasMadeElsewhere(static (inner, number) =>
        {
            var parameter = Expression.Parameter(typeof(int));
            return Expression.Coalesce(Expression.Constant(null, typeof(int?)), inner, Expression.Lambda<Func<int, int>>(parameter, parameter));
        }),
        ["duplicating blocks within blocks"] = () => Refuses(Blocks, static expression => expression.Duplicate()),
        ["substituting methods in blocks within blocks"] = () => Refuses(Blocks, SubstituteMinimumForMaximum),
        ["hashing operands shared at every level"] = () =>
        {
            static Expression make()
            {
                Expression expression = Expression.Constant(1);
                for (var i = 0; i < depth; ++i)
                    expression = Expression.Add(expression, expression);
                return expression;
            }
            Assert.AreEqual(comparer.GetHashCode(make()), comparer.GetHashCode(make()));
        },
        ["looking for constants which could change"] = () => Refuses(Addition, LookForConstants),
        ["looking for constants which could change in member initializers"] = () => Refuses(Initialization, LookForConstants),
        ["duplicating a few terms " + starved] = () => Walks(static expression => expression.Duplicate(), 3),
        ["looking for constants in a few terms " + starved] = () => Walks(LookForConstants, 3),
        ["substituting methods in a few terms " + starved] = () => Walks(SubstituteMinimumForMaximum, 3),
        ["ordering by a few terms " + starved] = () =>
        {
            using var source = new CollectionObserver(new ExpressionObserver()).ObserveReadOnlyList(new ObservableCollection<int>([2, 1]));
            using var query = source.ObserveOrderBy(number => number + 1 + 2);
            CollectionAssert.AreEqual(new[] { 1, 2 }, query.ToArray());
        },
#if IS_NET_8_0_OR_GREATER
        ["duplicating hundreds of terms " + small] = () => Walks(static expression => expression.Duplicate(), 760),
        ["looking for constants in a thousand terms " + small] = () => Walks(LookForConstants, 1_020),
        ["substituting methods in dozens of terms " + small] = () => Walks(SubstituteMinimumForMaximum, 75),
#endif
        ["substituting methods"] = () => Refuses(Addition, SubstituteMinimumForMaximum),
        ["substituting methods in member initializers"] = () => Refuses(Initialization, SubstituteMinimumForMaximum)
    };

    public static IEnumerable<object[]> Rows =>
        rows.Keys.Select(name => new object[] { name });

    static Expression Addition(int first, int length) =>
        Chain(first, static (inner, number) => Expression.Add(inner, number), length);

    static Expression Blocks(int first, int length) =>
        MadeElsewhere(() => Chain(first, static (inner, number) => Expression.Block(inner), length));

    static Expression Chain(int first, Func<Expression, Expression, Expression> lengthen, int length = depth)
    {
        Expression expression = Expression.Constant(first);
        for (var i = 0; i < length; ++i)
            expression = lengthen(expression, Expression.Constant(i));
        return expression;
    }

    static void Compares(Func<int, Expression> make)
    {
        var one = make(1);
        Assert.AreEqual(comparer.GetHashCode(one), comparer.GetHashCode(make(1)), "two trees made alike hash differently");
        Assert.IsTrue(comparer.Equals(one, make(1)), "two trees made alike are unequal");
        Assert.IsFalse(comparer.Equals(one, make(2)), "two trees which differ in their innermost part are equal");
    }

    static void ComparesWhatWasMadeElsewhere(Func<Expression, Expression, Expression> lengthen)
    {
        var made = MadeElsewhere(() => new[] { 1, 1, 2 }.Select(first => Chain(first, lengthen, 3_000)).ToArray());
        Assert.AreEqual(comparer.GetHashCode(made[0]), comparer.GetHashCode(made[1]), "two trees made alike hash differently");
        Assert.IsTrue(comparer.Equals(made[0], made[1]), "two trees made alike are unequal");
        Assert.IsFalse(comparer.Equals(made[0], made[2]), "two trees which differ in their innermost part are equal");
    }

    static Expression Initialization(int first, int length = depth)
    {
        MemberBinding binding = Expression.Bind(typeof(Nested).GetProperty(nameof(Nested.Number))!, Expression.Constant(first));
        for (var i = 0; i < length; ++i)
            binding = Expression.MemberBind(typeof(Nested).GetProperty(nameof(Nested.Inner))!, binding);
        return Expression.MemberInit(Expression.New(typeof(Nested)), binding);
    }

    static void Refuses(Func<int, int, Expression> make, Func<Expression, Expression> walk)
    {
        Assert.IsTrue(comparer.Equals(make(1, 200), walk(make(1, 200))), "a tree of an ordinary length was not walked");
        try
        {
            walk(make(1, depth));
        }
        catch (InsufficientExecutionStackException)
        {
            return;
        }
        Assert.Fail("a tree too long for the stack was not refused");
    }

    /// <remarks>
    /// The runtime asks how what is nested is typed as it makes what nests it, going down as far as that is nested, so such expressions are made on a thread with stack enough
    /// </remarks>
    static T MadeElsewhere<T>(Func<T> make)
    {
        var made = default(T);
        var maker = new Thread(() => made = make(), 64 * 1_024 * 1_024);
        maker.Start();
        maker.Join();
        return made!;
    }

    static Expression SubstituteMinimumForMaximum(Expression expression) =>
        expression.SubstituteMethods((typeof(Math).GetMethod(nameof(Math.Max), [typeof(int), typeof(int)])!, typeof(Math).GetMethod(nameof(Math.Min), [typeof(int), typeof(int)])!));

    static Expression LookForConstants(Expression expression)
    {
        Assert.IsTrue(typeof(ExpressionObserver).Assembly.GetType("Epiforge.Extensions.Expressions.ExpressionKeyStability")!.GetMethod("IsStable", BindingFlags.NonPublic | BindingFlags.Static)!.CreateDelegate<Func<Expression, bool>>()(expression));
        return expression;
    }

    static void Walks(Func<Expression, Expression> walk, int length) =>
        Assert.IsTrue(comparer.Equals(Addition(1, length), walk(Addition(1, length))), "a tree there was stack enough for was not walked");

    /// <remarks>
    /// The row runs on a thread of its own, whose stack is as large on one platform as on another, and which is not waited for, since it waits for the module to be initialized; the process, whose entry point does nothing, ends when it does
    /// </remarks>
    [ModuleInitializer]
    [SuppressMessage("Usage", "CA2255: The 'ModuleInitializer' attribute should not be used in libraries")]
    internal static void BeTheRowNamed()
    {
        if (Environment.GetEnvironmentVariable(rowVariable) is not { } name)
            return;
        new Thread(() =>
        {
            try
            {
                rows[name]();
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine(ex);
                Environment.Exit(1);
            }
            Environment.Exit(0);
        }, name.Contains(starved) ? 128 * 1_024 : name.Contains(small) ? 256 * 1_024 : 1_024 * 1_024).Start();
    }

    [TestMethod]
    public void TheTypeABlockOrAConditionalIsGivenIsCompared()
    {
        static Expression block(Type type) =>
            Expression.Block(Expression.Block(type, [Expression.Parameter(typeof(int), "number")], Expression.Constant("")));
        static Expression conditional(Type type) =>
            Expression.Condition(Expression.Constant(true), Expression.Condition(Expression.Constant(true), Expression.Constant(""), Expression.Constant(""), type), Expression.Default(type));
        foreach (var make in new[] { block, conditional })
        {
            Assert.IsTrue(comparer.Equals(make(typeof(object)), make(typeof(object))), "two trees of one type are unequal");
            Assert.AreEqual(comparer.GetHashCode(make(typeof(object))), comparer.GetHashCode(make(typeof(object))));
            Assert.IsFalse(comparer.Equals(make(typeof(object)), make(typeof(IComparable))), "two trees given different types are equal");
        }
    }

    [TestMethod]
    [DynamicData(nameof(Rows))]
    public void AnExpressionTooDeepForTheStackDoesNotOverflowIt(string row)
    {
        var host = Path.GetFullPath(Path.Combine(System.Runtime.InteropServices.RuntimeEnvironment.GetRuntimeDirectory(), "..", "..", "..", OperatingSystem.IsWindows() ? "dotnet.exe" : "dotnet"));
        var start = new System.Diagnostics.ProcessStartInfo(host)
        {
            CreateNoWindow = true,
            RedirectStandardError = true,
            UseShellExecute = false
        };
        start.ArgumentList.Add(typeof(LongExpressions).Assembly.Location);
        start.Environment[rowVariable] = row;
        using var process = System.Diagnostics.Process.Start(start)!;
        var error = process.StandardError.ReadToEndAsync();
        if (!process.WaitForExit(120_000))
        {
            process.Kill(true);
            Assert.Fail("the process did not end");
        }
        Assert.AreEqual(0, process.ExitCode, string.Concat(error.Result.Take(600)));
    }
}
