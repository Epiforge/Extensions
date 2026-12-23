namespace Epiforge.Extensions.Expressions.Tests;

/// <summary>
/// A consumer's own recursion, each level of which has the library walk a short expression, is the consumer's: the library refuses no level of it, however little of the stack is left, so that one which ends ends with the right value and one which never does overflows the stack, as either would without the library
/// </summary>
/// <remarks>
/// A stack which overflows ends its process, so each of these runs in a process of its own, which the test assembly's module initializer turns into the row named to it
/// </remarks>
[TestClass]
public class RecursionOfTheConsumers
{
    /// <summary>
    /// A part of an expression which does something as a visitor visits its children
    /// </summary>
    sealed class Visited(Action visit) :
        Expression
    {
        public override ExpressionType NodeType =>
            ExpressionType.Extension;

        public override Type Type =>
            typeof(int);

        protected override Expression VisitChildren(ExpressionVisitor visitor)
        {
            visit();
            return this;
        }
    }

    /// <summary>
    /// A level whose total is one more than that of the level below it, which it reads through an observation of a short expression, once however often it is read itself
    /// </summary>
    public sealed class Level(string way)
    {
        static readonly Dictionary<string, CollectionObserver> observers = new(StringComparer.Ordinal)
        {
            ["observing"] = new(new ExpressionObserver()),
            ["observing on the graph"] = new(new ExpressionObserver(new ExpressionObserverOptions { UseObservationAcceleration = false })),
            ["observing through an arm"] = new(new ExpressionObserver()),
            ["projecting"] = new(new ExpressionObserver()),
            ["projecting on the graph"] = new(new ExpressionObserver(new ExpressionObserverOptions { UseObservationAcceleration = false }))
        };

        Level? below;
        int? total;

        public Level Below =>
            below ??= new(way);

        public bool IsNot =>
            false;

        public int One =>
            1;

        public int Total =>
            total ??= Read();

        int Read()
        {
            if (!Descends())
                return 0;
            var collections = observers[way];
            if (way.StartsWith("projecting", StringComparison.Ordinal))
            {
                using var elements = collections.ObserveReadOnlyList(new ObservableCollection<Level>([this]));
                using var query = elements.ObserveSelect(level => level.One + level.Below.Total);
                return query[0];
            }
            using var observation = way.EndsWith("arm", StringComparison.Ordinal)
                ? collections.ExpressionObserver.Observe(level => level.IsNot ? 0 : level.One + level.Below.Total, this)
                : collections.ExpressionObserver.Observe(level => level.One + level.Below.Total, this);
            var (fault, result) = observation.Evaluation;
            return fault is null ? result : throw new InvalidOperationException("the level below faulted", fault);
        }
    }

    const string rowVariable = "EPIFORGE_EXTENSIONS_EXPRESSIONS_TESTS_RECURSION_ROW";
    const string endless = "without end";
    const string starved = "a very small thread";
    const int stack = 1_024 * 1_024;
    const int left = 64 * 1_024;

    static readonly MethodInfo larger = typeof(Math).GetMethod(nameof(Math.Max), [typeof(int), typeof(int)])!;
    static readonly MethodInfo smaller = typeof(Math).GetMethod(nameof(Math.Min), [typeof(int), typeof(int)])!;
    static readonly Func<Expression, bool> isStable = typeof(ExpressionObserver).Assembly.GetType("Epiforge.Extensions.Expressions.ExpressionKeyStability")!.GetMethod("IsStable", BindingFlags.NonPublic | BindingFlags.Static)!.CreateDelegate<Func<Expression, bool>>();
    static readonly FieldInfo walkFrom = typeof(ExpressionObserver).Assembly.GetType("Epiforge.Extensions.Expressions.StackRoom")!.GetField("walkFrom", BindingFlags.NonPublic | BindingFlags.Static)!;

    [ThreadStatic]
    static nuint top;

    static int deepest;
    static int limit;

    static readonly SortedDictionary<string, Func<int>> ways = new(StringComparer.Ordinal)
    {
        ["duplicating"] = () => After(static () => Short(null).Duplicate()),
        ["duplicating, within the walk"] = () => Within(static expression => expression.Duplicate()),
        ["looking for constants"] = () => After(static () => isStable(Short(null))),
        ["substituting methods"] = () => After(static () => Short(null).SubstituteMethods((larger, smaller))),
        ["observing"] = () => new Level("observing").Total,
        ["observing on the graph"] = () => new Level("observing on the graph").Total,
        ["observing through an arm"] = () => new Level("observing through an arm").Total,
        ["projecting"] = () => new Level("projecting").Total,
        ["projecting on the graph"] = () => new Level("projecting on the graph").Total,
    };

    public static IEnumerable<object[]> Rows =>
        ways.Keys.Select(way => new object[] { way });

    static nuint Place()
    {
        byte here = 0;
        return (nuint)(nint)Unsafe.ByteOffset(ref Unsafe.NullRef<byte>(), ref here);
    }

    static bool Descends()
    {
        if (deepest >= limit || limit != int.MaxValue && top - Place() > stack - left)
            return false;
        ++deepest;
        return true;
    }

    static Expression Short(Action? visit)
    {
        Expression expression = visit is null ? Expression.Constant(1) : new Visited(visit);
        for (var i = 0; i < 3; ++i)
            expression = Expression.Call(larger, expression, Expression.Constant(i));
        return expression;
    }

    static int After(Action walk)
    {
        if (!Descends())
            return 0;
        walk();
        return 1 + After(walk);
    }

    static int Within(Action<Expression> walk)
    {
        if (!Descends())
            return 0;
        var below = 0;
        walk(Short(() => below = Within(walk)));
        return 1 + below;
    }

    static void Recurses(string way, bool ends)
    {
        top = Place();
        deepest = 0;
        limit = 3;
        Assert.AreEqual(3, ways[way](), "a shallow recursion is wrong");
        for (var i = 0; i < 2; ++i)
        {
            deepest = 0;
            limit = ends ? int.MaxValue - 1 : int.MaxValue;
            var read = ways[way]();
            Assert.IsTrue(deepest > 20, $"only {deepest} deep");
            Assert.AreEqual(deepest, read, "a deep recursion is wrong");
        }
    }

    static void IsLeftAsItWas()
    {
        Expression expression = Expression.Constant(1);
        for (var i = 0; i < 100_000; ++i)
            expression = Expression.Add(expression, Expression.Constant(i));
        foreach (var walk in new Action[] { () => expression.Duplicate(), () => isStable(expression), () => expression.SubstituteMethods((larger, smaller)), () => new Visited(static () => throw new InsufficientExecutionStackException()).Duplicate(), () => new ExpressionObserver().Observe(Expression.Lambda<Func<int>>(expression)).Dispose() })
        {
            try
            {
                walk();
            }
            catch (InsufficientExecutionStackException)
            {
                Assert.AreEqual(UIntPtr.Zero, walkFrom.GetValue(null), "the place a walk began was left noted");
                continue;
            }
            Assert.Fail("nothing was thrown");
        }
    }

    /// <remarks>
    /// The row runs on a thread of its own, or on one of the pool which that waits for, since threads of the pool don't keep the process, whose entry point does nothing, from ending; neither is waited for here, since they wait for the module to be initialized
    /// </remarks>
    [ModuleInitializer]
    [SuppressMessage("Usage", "CA2255: The 'ModuleInitializer' attribute should not be used in libraries")]
    internal static void BeTheRowNamed()
    {
        if (Environment.GetEnvironmentVariable(rowVariable)?.Split('|') is not { Length: 2 } row)
            return;
        void run()
        {
            try
            {
                if (row[1] == "thrown")
                    IsLeftAsItWas();
                else
                    Recurses(row[0], row[1] != endless);
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine(ex);
                Environment.Exit(1);
            }
            Environment.Exit(0);
        }
        new Thread(() =>
        {
            if (row[0] == "a thread of the pool")
            {
                ThreadPool.QueueUserWorkItem(_ => run());
                Thread.Sleep(Timeout.Infinite);
            }
            run();
        }, row[0] == starved ? 128 * 1_024 : stack).Start();
    }

    [TestMethod]
    [DynamicData(nameof(Rows))]
    public void ARecursionOfTheConsumersWhichEndsHasTheRightValue(string way) =>
        Assert.AreEqual(0, RunsInAProcessOfItsOwn(way, "ending", out var error), error);

    /// <remarks>
    /// The process ends with 0 where the recursion ends, and with 1 where an exception does; a stack which overflows ends it with neither, whatever the runtime writes of it, which on .NET 7 may be nothing
    /// </remarks>
    [TestMethod]
    [DynamicData(nameof(Rows))]
    public void ARecursionOfTheConsumersWithoutEndOverflowsTheStack(string way)
    {
        var exitCode = RunsInAProcessOfItsOwn(way, endless, out var error);
        Assert.AreNotEqual(0, exitCode, "the recursion ended");
        Assert.AreNotEqual(1, exitCode, $"the recursion was ended by an exception: {error}");
    }

    [TestMethod]
    [DataRow("a thread of its own")]
    [DataRow("a thread of the pool")]
    [DataRow(starved)]
    public void AWalkRefusedLeavesTheThreadAsItWas(string thread) =>
        Assert.AreEqual(0, RunsInAProcessOfItsOwn(thread, "thrown", out var error), error);

    static int RunsInAProcessOfItsOwn(string name, string how, out string error)
    {
        var host = Path.GetFullPath(Path.Combine(System.Runtime.InteropServices.RuntimeEnvironment.GetRuntimeDirectory(), "..", "..", "..", OperatingSystem.IsWindows() ? "dotnet.exe" : "dotnet"));
        var start = new System.Diagnostics.ProcessStartInfo(host)
        {
            CreateNoWindow = true,
            RedirectStandardError = true,
            UseShellExecute = false
        };
        start.ArgumentList.Add(typeof(RecursionOfTheConsumers).Assembly.Location);
        start.Environment[rowVariable] = $"{name}|{how}";
        using var process = System.Diagnostics.Process.Start(start)!;
        var written = process.StandardError.ReadToEndAsync();
        if (!process.WaitForExit(120_000))
        {
            process.Kill(true);
            Assert.Fail("the process did not end");
        }
        error = string.Concat(written.Result.Take(900));
        return process.ExitCode;
    }
}
