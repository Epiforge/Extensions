namespace Epiforge.Extensions.Expressions.Tests.Observable;

/// <summary>
/// An expression too deeply nested for the stack of the thread observing it is refused with an exception, which leaves nothing subscribed and nothing kept, so that the same observer goes on to observe what is not too deep, and the refused expression itself where there is stack enough for it; what a query accepted as it was made is not refused as a change is taken, on however small a thread
/// </summary>
/// <remarks>
/// The change is made on a thread with stack enough, since telling a graph of a change takes a level of the stack for each of its nodes, which nothing refuses. A stack which overflows ends its process, so each of these runs in a process of its own, which the test assembly's module initializer turns into the row named to it
/// </remarks>
[TestClass]
public class ObservingLongExpressions
{
    sealed class Queued :
        SynchronizationContext
    {
        readonly Queue<(SendOrPostCallback Callback, object? State)> posted = new();

        public override void Post(SendOrPostCallback d, object? state) =>
            posted.Enqueue((d, state));

        public void Run()
        {
            while (posted.TryDequeue(out var each))
                each.Callback(each.State);
        }

        public override void Send(SendOrPostCallback d, object? state) =>
            d(state);
    }

    public sealed class Source :
        INotifyPropertyChanged
    {
        int number = 1;
        PropertyChangedEventHandler? propertyChanged;

        public int Handlers =>
            propertyChanged?.GetInvocationList().Length ?? 0;

        public int? NumberIfAny =>
            number;

        public int Number
        {
            get => number;
            set
            {
                number = value;
                propertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Number)));
                propertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(NumberIfAny)));
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged
        {
            add => propertyChanged += value;
            remove => propertyChanged -= value;
        }
    }

    const int acceptedDepth = 35;
    const string rowVariable = "EPIFORGE_EXTENSIONS_EXPRESSIONS_TESTS_OBSERVING_ROW";
    const int starved = 128 * 1_024;
    const int small = 1_536 * 1_024;
    const int large = 256 * 1_024 * 1_024;

    static readonly MethodInfo larger = typeof(Math).GetMethod(nameof(Math.Max), [typeof(int), typeof(int)])!;

    static readonly SortedDictionary<string, Func<Expression, Expression, Expression>> shapes = new(StringComparer.Ordinal)
    {
        ["additions leaning left"] = static (inner, read) => Expression.Add(inner, read),
        ["additions leaning right"] = static (inner, read) => Expression.Add(read, inner),
        ["calls"] = static (inner, read) => Expression.Call(larger, inner, read),
        ["conditionals"] = static (inner, read) => Expression.Condition(Expression.GreaterThan(read, Expression.Constant(0)), inner, read),
        ["invocations"] = static (inner, read) =>
        {
            var parameter = Expression.Parameter(typeof(int));
            return Expression.Invoke(Expression.Lambda<Func<int, int>>(Expression.Add(parameter, read), parameter), inner);
        },
        ["negations"] = static (inner, read) => Expression.Negate(inner)
    };

    static readonly string[] ways = ["observing", "observing on the graph", "projecting", "projecting on the graph", "projecting directly"];

    static readonly SortedDictionary<string, Func<CollectionObserver, IObservableCollectionQuery<Source>, Queued, Func<IEnumerable<int>>>> queries = new(StringComparer.Ordinal)
    {
        ["filtering"] = static (collections, elements, context) =>
        {
            var lambda = Make("additions leaning left", acceptedDepth);
            var query = elements.ObserveWhere(Expression.Lambda<Func<Source, bool>>(Expression.GreaterThan(lambda.Body, Expression.Constant(0)), lambda.Parameters));
            return () => query.Select(Accepted);
        },
        ["finding the greatest"] = static (collections, elements, context) =>
        {
            var query = elements.ObserveMax(Make("additions leaning left", acceptedDepth));
            return () => [query.Evaluation.Result];
        },
        ["grouping"] = static (collections, elements, context) =>
        {
            var query = elements.ObserveGroupBy(Make("additions leaning left", acceptedDepth));
            return () => query.Select(static grouping => grouping.Key);
        },
        ["keying"] = static (collections, elements, context) =>
        {
            var query = elements.ObserveToDictionary(Make("additions leaning left", acceptedDepth));
            return () => query.Keys;
        },
        ["ordering"] = static (collections, elements, context) =>
        {
            var lambda = Make("additions leaning left", acceptedDepth);
            var query = elements.ObserveOrderBy(Expression.Lambda<Func<Source, IComparable>>(Expression.Convert(lambda.Body, typeof(IComparable)), lambda.Parameters));
            return () => query.Select(Accepted);
        },
        ["projecting"] = static (collections, elements, context) =>
        {
            var query = elements.ObserveSelect(Make("additions leaning left", acceptedDepth));
            return () => query;
        },
        ["projecting through a query of each element"] = static (collections, elements, context) =>
        {
            var query = elements.ObserveSelect(source => ThroughAQuery(collections, source, source.Number));
            return () => query;
        },
        ["projecting what a context is told later"] = static (collections, elements, context) =>
        {
            var query = elements.ObserveUsingSynchronizationContextEventually(context).ObserveSelect(Make("additions leaning left", acceptedDepth));
            return () => query;
        }
    };

    static int Accepted(Source source) =>
        source.Number * (acceptedDepth + 1);

    static int ThroughAQuery(CollectionObserver collections, Source source, int number)
    {
        using var elements = collections.ObserveReadOnlyList(new ObservableCollection<Source>([source]));
        using var query = elements.ObserveSelect(Make("additions leaning left", acceptedDepth));
        return query[0];
    }

    static readonly string[] kinds = ["accelerated", "directly", "on the graph"];

    public static IEnumerable<object[]> AcceptedRows =>
        from query in queries.Keys
        from kind in kinds
        select new object[] { query, kind };

    /// <remarks>
    /// A transform which converts what a coalescence yields is left out without dynamic code, where .NET's own interpreter refuses it at any length. Conditionals on the graph are left out below .NET 8, since a graph evaluates the branches a conditional defers through one another once it is built, which nothing refuses and which there takes more of the stack than building does
    /// </remarks>
    public static IEnumerable<object[]> Rows =>
        from way in ways.Append("transforming")
        from shape in way == "transforming" ? ["additions leaning left", "calls", "conversions"] : shapes.Keys.Append("conversions")
        where RuntimeFeature.IsDynamicCodeSupported || way != "transforming" || shape != "conversions"
#if !IS_NET_8_0_OR_GREATER
        where shape != "conditionals" || !way.EndsWith("on the graph", StringComparison.Ordinal)
#endif
        select new object[] { way, shape };

    static Expression<Func<Source, int>> Make(string shape, int depth)
    {
        var parameter = Expression.Parameter(typeof(Source));
        var read = Expression.Property(parameter, nameof(Source.Number));
        if (shape == "conversions")
        {
            var converted = Expression.Parameter(typeof(int));
            Expression conversion = converted;
            for (var i = 0; i < depth; ++i)
                conversion = Expression.Add(conversion, converted);
            return Expression.Lambda<Func<Source, int>>(Expression.Coalesce(Expression.Property(parameter, nameof(Source.NumberIfAny)), read, Expression.Lambda<Func<int, int>>(conversion, converted)), parameter);
        }
        Expression body = read;
        for (var i = 0; i < depth; ++i)
            body = shapes[shape](body, read);
        return Expression.Lambda<Func<Source, int>>(body, parameter);
    }

    static bool On<T>(int stack, Func<T> act, out T? result)
    {
        var acted = default(T);
        ExceptionDispatchInfo? thrown = null;
        var refused = false;
        var thread = new Thread(() =>
        {
            try
            {
                acted = act();
            }
            catch (InsufficientExecutionStackException)
            {
                refused = true;
            }
            catch (Exception ex)
            {
                thrown = ExceptionDispatchInfo.Capture(ex);
            }
        }, stack);
        thread.Start();
        thread.Join();
        thrown?.Throw();
        result = acted;
        return !refused;
    }

    static void Run(string way, string shape)
    {
        var observer = new ExpressionObserver(new ExpressionObserverOptions
        {
            ObservesElementsDirectly = way == "projecting directly",
            UseObservationAcceleration = !way.EndsWith("on the graph", StringComparison.Ordinal)
        });
        var collections = new CollectionObserver(observer);
        var source = new Source();
        void change() =>
            On(large, () => ++source.Number, out _);
        int[] observe(Expression<Func<Source, int>> lambda)
        {
            if (way.StartsWith("observing", StringComparison.Ordinal))
            {
                using var observation = observer.Observe(lambda, source);
                var first = observation.Evaluation.Result;
                change();
                return [first, observation.Evaluation.Result];
            }
            var items = new ObservableCollection<Source>([source]);
            using var elements = collections.ObserveReadOnlyList(items);
            if (way == "transforming")
            {
                using var element = elements.ObserveFirst();
                using var transformed = element.ObserveTransform(lambda);
                var firstTransformed = transformed.Evaluation.Result;
                change();
                On(large, () => items[0] = new Source { Number = source.Number }, out _);
                return [firstTransformed, transformed.Evaluation.Result];
            }
            using var query = elements.ObserveSelect(lambda);
            var firstProjected = query[0];
            change();
            return [firstProjected, query[0]];
        }
        int[] expected(string of, int depth)
        {
            var value = source.Number;
            int at(int number)
            {
                var result = number;
                for (var i = 0; i < depth; ++i)
                    result = of switch
                    {
                        "calls" => Math.Max(result, number),
                        "conditionals" => result,
                        "negations" => -result,
                        _ => result + number
                    };
                return result;
            }
            return [at(value), at(value + 1)];
        }
        void isClean(string when)
        {
            Assert.AreEqual(0, source.Handlers, $"a handler was left on the source {when}");
            Assert.AreEqual(0, observer.CachedObservableExpressions, $"a node was left cached {when}");
        }
        Assert.IsTrue(On(starved, () => observe(Make(shape, 3)), out _), "three terms were refused");
        isClean("on a very small thread");
        int? refusedAt = null;
        foreach (var depth in new[] { 100, 400, 700, 900, 1_000, 1_200, 1_500, 1_900, 2_100, 2_600, 3_500, 5_000, 8_000, 20_000 }.Concat(way == "transforming" || shape == "conversions" ? [100_000] : Array.Empty<int>()))
        {
            var lambda = Make(shape, depth);
            var expecting = expected(shape, depth);
            if (On(small, () => observe(lambda), out var shown))
                CollectionAssert.AreEqual(expecting, shown, $"{depth} deep");
            else
                refusedAt ??= depth;
            isClean($"by an expression {depth} deep");
        }
        Console.Error.WriteLine($"{way}, {shape}: first refused at {refusedAt}");
        Assert.IsNotNull(refusedAt, "nothing was refused, so this row tries nothing");
        Assert.IsTrue(refusedAt > 400, $"an expression {refusedAt} deep was refused");
        foreach (var depth in new[] { 100, refusedAt.Value })
        {
            var expecting = expected(shape, depth);
            Assert.IsTrue(On(large, () => observe(Make(shape, depth)), out var shown), $"an expression {depth} deep was refused though there was stack enough");
            CollectionAssert.AreEqual(expecting, shown, $"{depth} deep, with stack enough");
            isClean("where there was stack enough");
        }
    }

    static void TakeChanges(string name, string kind)
    {
        var observer = new ExpressionObserver(new ExpressionObserverOptions
        {
            ObservesElementsDirectly = kind == "directly",
            UseObservationAcceleration = kind != "on the graph"
        });
        var collections = new CollectionObserver(observer);
        var reported = new ConcurrentQueue<Exception>();
        observer.UnhandledException += (_, e) =>
        {
            reported.Enqueue(e.Exception);
            e.Handled = true;
        };
        collections.UnhandledException += (_, e) =>
        {
            reported.Enqueue(e.Exception);
            e.Handled = true;
        };
        var context = new Queued();
        var items = new ObservableCollection<Source>([new Source { Number = 2 }, new Source { Number = 4 }]);
        Assert.IsTrue(On(small, () => queries[name](collections, collections.ObserveReadOnlyList(items), context), out var read), "the query was refused");
        void shows(string when)
        {
            Assert.IsTrue(On(large, () => read!().OrderBy(static each => each).ToArray(), out var shown));
            Assert.AreEqual(0, reported.Count, $"{when}: {string.Join(", ", reported)}");
            CollectionAssert.AreEqual(items.Select(Accepted).OrderBy(static each => each).Skip(name == "finding the greatest" ? items.Count - 1 : 0).ToArray(), shown, when);
        }
        shows("as it was made");
        foreach (var (stack, on) in new[] { (starved, "a very small thread"), (large, "a thread with stack enough") })
            foreach (var (what, change) in new (string, Action)[]
            {
                ("an element added", () => items.Add(new Source { Number = 6 + items.Count * 10 })),
                ("an element replaced", () => items[0] = new Source { Number = 7 + items.Count * 10 }),
                ("an element's property changed", () => items[1].Number += 100),
                ("elements reset", () =>
                {
                    items.Clear();
                    items.Add(new Source { Number = 1 });
                    items.Add(new Source { Number = 3 });
                })
            })
            {
                Assert.IsTrue(On(stack, () =>
                {
                    change();
                    context.Run();
                    return true;
                }, out _), $"{what} on {on}: refused");
                shows($"{what} on {on}");
            }
    }

    /// <remarks>
    /// The row runs on a thread of its own, which is not waited for, since it waits for the module to be initialized; the process, whose entry point does nothing, ends when it does
    /// </remarks>
    [ModuleInitializer]
    [SuppressMessage("Usage", "CA2255: The 'ModuleInitializer' attribute should not be used in libraries")]
    internal static void BeTheRowNamed()
    {
        if (Environment.GetEnvironmentVariable(rowVariable)?.Split('|') is not { Length: 2 } row)
            return;
        new Thread(() =>
        {
            try
            {
                if (queries.ContainsKey(row[0]) && kinds.Contains(row[1]))
                    TakeChanges(row[0], row[1]);
                else
                    Run(row[0], row[1]);
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine(ex);
                Environment.Exit(1);
            }
            Environment.Exit(0);
        }).Start();
    }

    [TestMethod]
    [DynamicData(nameof(Rows))]
    public void AnExpressionTooDeepForTheStackIsRefusedLeavingNothing(string way, string shape) =>
        RunsInAProcessOfItsOwn(way, shape);

    [TestMethod]
    [DynamicData(nameof(AcceptedRows))]
    public void WhatAQueryAcceptedIsNotRefusedAsItTakesAChange(string query, string kind) =>
        RunsInAProcessOfItsOwn(query, kind);

    static void RunsInAProcessOfItsOwn(string way, string shape)
    {
        var host = Path.GetFullPath(Path.Combine(System.Runtime.InteropServices.RuntimeEnvironment.GetRuntimeDirectory(), "..", "..", "..", OperatingSystem.IsWindows() ? "dotnet.exe" : "dotnet"));
        var start = new System.Diagnostics.ProcessStartInfo(host)
        {
            CreateNoWindow = true,
            RedirectStandardError = true,
            UseShellExecute = false
        };
        start.ArgumentList.Add(typeof(ObservingLongExpressions).Assembly.Location);
        start.Environment[rowVariable] = $"{way}|{shape}";
        using var process = System.Diagnostics.Process.Start(start)!;
        var error = process.StandardError.ReadToEndAsync();
        if (!process.WaitForExit(120_000))
        {
            process.Kill(true);
            Assert.Fail("the process did not end");
        }
        Console.WriteLine(string.Concat(error.Result.Take(600)));
        Assert.AreEqual(0, process.ExitCode, string.Concat(error.Result.Take(600)));
    }
}
