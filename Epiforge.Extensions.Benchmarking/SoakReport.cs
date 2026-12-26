namespace Epiforge.Extensions.Benchmarking;

/// <summary>
/// Runs every method marked with <see cref="SoakAttribute"/>, or those of one name, each data row in a process of its own, which is ended at the row's limit
/// </summary>
/// <remarks>
/// <c>-p:SoakFramework=net8.0</c> builds the soaks for another framework, and <c>-p:DynamicCodeSupport=false</c> for running without dynamic code
/// </remarks>
static class SoakReport
{
    /// <summary>
    /// How long a row may take where its method has no <see cref="TimeoutAttribute"/>
    /// </summary>
    static readonly TimeSpan defaultLimit = TimeSpan.FromMinutes(10);
    /// <summary>
    /// How much longer than its limit a row's process is given to start and to write what came of it
    /// </summary>
    static readonly TimeSpan grace = TimeSpan.FromSeconds(30);

    const string held = "held";
    const string notTried = "not tried: ";

    static IEnumerable<(string Name, MethodInfo Method, object?[] Arguments)> Rows(string? name) =>
        from type in typeof(SoakReport).Assembly.GetTypes()
        from method in type.GetMethods()
        where method.IsDefined(typeof(SoakAttribute)) && (name is null || method.Name == name || $"{type.Name}.{method.Name}" == name)
        orderby type.Name, method.Name
        let rows = method.GetCustomAttributes().OfType<ITestDataSource>().SelectMany(source => source.GetData(method)).ToArray()
        from arguments in rows.Length == 0 ? [[]] : rows
        select ($"{type.Name}.{method.Name}{(arguments.Length == 0 ? "" : $"({string.Join(", ", arguments.Select(argument => argument ?? "null"))})")}", method, arguments);

    /// <summary>
    /// What comes before the arguments where this process was started through the shared host
    /// </summary>
    static readonly string[] hostArguments = Path.GetFileNameWithoutExtension(Environment.ProcessPath) == "dotnet" ? [typeof(SoakReport).Assembly.Location] : [];

    static TimeSpan LimitOf(MethodInfo method) =>
        method.GetCustomAttribute<TimeoutAttribute>() is { } timeout ? TimeSpan.FromMilliseconds(timeout.Timeout) : defaultLimit;

    static void Call(MethodInfo method, object? instance, params object?[] arguments)
    {
        if (method.Invoke(instance, arguments) is Task task)
            task.GetAwaiter().GetResult();
    }

    static IEnumerable<MethodInfo> StaticMethodsMarked<TAttribute>()
        where TAttribute : Attribute =>
        typeof(SoakReport).Assembly.GetTypes().SelectMany(type => type.GetMethods(BindingFlags.Public | BindingFlags.Static)).Where(method => method.IsDefined(typeof(TAttribute)));

    /// <summary>
    /// Runs one row in this process, with what the test projects have done before and after each of their rows, and writes what came of it to the path specified
    /// </summary>
    internal static void RunRow(int index, string? name, string path)
    {
        var (row, method, arguments) = Rows(name).ElementAt(index);
        var type = method.DeclaringType!;
        var context = new SoakContext(row);
        var faults = new List<string>();
        var untried = default(string);
        void attempt(Action action)
        {
            try
            {
                action();
            }
            catch (Exception ex)
            {
                var thrown = (ex as TargetInvocationException)?.InnerException ?? ex;
                if (thrown is AssertInconclusiveException)
                    untried = thrown.Message;
                else
                    faults.Add($"{thrown}");
            }
        }
        void each<TAttribute>(object instance)
            where TAttribute : Attribute
        {
            foreach (var marked in type.GetMethods().Where(marked => marked.IsDefined(typeof(TAttribute))))
                attempt(() => Call(marked, instance));
        }
        foreach (var initialize in StaticMethodsMarked<AssemblyInitializeAttribute>().Concat(StaticMethodsMarked<GlobalTestInitializeAttribute>()))
            attempt(() => Call(initialize, null, context));
        attempt(() =>
        {
            var instance = Activator.CreateInstance(type)!;
            type.GetProperty(nameof(TestContext))?.SetValue(instance, context);
            each<TestInitializeAttribute>(instance);
            var clock = Stopwatch.StartNew();
            attempt(() => Call(method, instance, arguments));
            if (clock.Elapsed > LimitOf(method))
                faults.Add($"ended only after {clock.Elapsed.TotalSeconds:0} s, past its limit of {LimitOf(method).TotalSeconds:0} s");
            each<TestCleanupAttribute>(instance);
            (instance as IDisposable)?.Dispose();
        });
        foreach (var cleanup in StaticMethodsMarked<GlobalTestCleanupAttribute>())
            attempt(() => Call(cleanup, null, context));
        File.WriteAllText(path, faults.Count > 0 ? string.Join(Environment.NewLine, faults) : untried is null ? held : $"{notTried}{untried}");
        Environment.Exit(0);
    }

    /// <summary>
    /// Runs the soaks and writes their report, yielding the exit code: zero only where at least one row held and none failed
    /// </summary>
    internal static int Run(string? name)
    {
        var reportPath = Path.Combine(AppContext.BaseDirectory, "soak-report.md");
        File.Delete(reportPath);
        var rows = Rows(name).ToArray();
        if (rows.Length == 0)
        {
            Console.WriteLine($"no soak is named {name}");
            return 2;
        }
        var report = new StringBuilder();
        report.AppendLine($"# Soaks on {RuntimeInformation.FrameworkDescription}, {Environment.ProcessorCount} logical processors, dynamic code {(RuntimeFeature.IsDynamicCodeSupported ? "supported" : "not supported")}");
        report.AppendLine();
        report.AppendLine("| Soak | Seconds | Result |");
        report.AppendLine("| --- | ---: | --- |");
        var details = new StringBuilder();
        var failed = 0;
        var heldCount = 0;
        for (var i = 0; i < rows.Length; ++i)
        {
            var (row, method, _) = rows[i];
            var path = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():n}.txt");
            var clock = Stopwatch.StartNew();
            var start = new ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = false };
            foreach (var argument in (string?[])[.. hostArguments, "--soak-row", $"{i}", path, name])
                if (argument is not null)
                    start.ArgumentList.Add(argument);
            using var process = Process.Start(start)!;
            var ended = process.WaitForExit((int)(LimitOf(method) + grace).TotalMilliseconds);
            if (!ended)
            {
                process.Kill(true);
                process.WaitForExit();
            }
            var result = !ended ? $"did not end within {LimitOf(method).TotalSeconds:0} s" : process.ExitCode == 0 && File.Exists(path) ? File.ReadAllText(path) : $"ended with exit code {process.ExitCode}";
            File.Delete(path);
            var isUntried = result.StartsWith(notTried, StringComparison.Ordinal);
            if (result == held)
                ++heldCount;
            else if (!isUntried)
            {
                ++failed;
                details.AppendLine().AppendLine($"## {row}").AppendLine().AppendLine(result);
            }
            var line = $"| {row} | {clock.Elapsed.TotalSeconds.ToString("0.0", CultureInfo.InvariantCulture)} | {(result == held || isUntried ? result.ReplaceLineEndings(" ") : "**failed**")} |";
            report.AppendLine(line);
            Console.WriteLine(line);
        }
        var summary = $"{rows.Length} rows: {heldCount} held, {failed} failed, {rows.Length - heldCount - failed} not tried";
        report.AppendLine().AppendLine(summary).Append(details);
        File.WriteAllText(reportPath, $"{report}");
        Console.WriteLine(summary);
        Console.WriteLine(reportPath);
        return failed == 0 && heldCount > 0 ? 0 : 1;
    }
}
