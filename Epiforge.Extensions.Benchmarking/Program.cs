namespace Epiforge.Extensions.Benchmarking;

static class Program
{
    /// <summary>
    /// Three launches of ten 250 ms iterations each, after four warmup iterations, so that each figure carries the variance between processes as well as the variance within one
    /// </summary>
    internal static readonly Job CurrentJob = Job.Default.WithLaunchCount(3).WithWarmupCount(4).WithIterationCount(10).WithIterationTime(TimeInterval.FromMilliseconds(250)).WithId("current");

    static readonly IConfig configuration = DefaultConfig.Instance.AddJob(CurrentJob);

    static async Task Main(string[] args)
    {
        if (args.Length > 0 && args[0] == "--footprint")
        {
            QueryFootprintReport.Run();
            return;
        }
        if (args.Length > 0 && args[0] == "--stress")
        {
            await ConcurrencyStressReport.RunAsync(args.Length > 1 ? int.Parse(args[1], CultureInfo.InvariantCulture) : 200000).ConfigureAwait(false);
            return;
        }
#if !RELEASED_EXPRESSIONS
        if (args.Length > 0 && args[0] == "--soak")
        {
            await KeyedViewSoakReport.RunAsync(args.Length > 1 ? int.Parse(args[1], CultureInfo.InvariantCulture) : 20000, args.Length > 2 ? DateTime.Parse(args[2], CultureInfo.InvariantCulture) : null).ConfigureAwait(false);
            return;
        }
        if (args.Length > 1 && args[0] == "--soak-replay")
        {
            DirectPathSoak.Replay(int.Parse(args[1], CultureInfo.InvariantCulture));
            return;
        }
        if (args.Length > 0 && args[0] == "--oracle-soak")
        {
            var report = Epiforge.Extensions.Expressions.Tests.Observable.Query.OracleSoak.Run(args.Length > 1 ? int.Parse(args[1], CultureInfo.InvariantCulture) : 20000, args.Length > 2 ? DateTime.Parse(args[2], CultureInfo.InvariantCulture) : null, Console.WriteLine);
            var path = Path.Combine(AppContext.BaseDirectory, "oracle-soak-report.md");
            File.WriteAllText(path, report);
            Console.WriteLine(path);
            return;
        }
        if (args.Length > 0 && args[0] is "--oracle-chain-soak" or "--oracle-thread-soak")
        {
            var threaded = args[0] == "--oracle-thread-soak";
            var report = Epiforge.Extensions.Expressions.Tests.Observable.Query.OracleChains.Run(args.Length > 1 ? int.Parse(args[1], CultureInfo.InvariantCulture) : 20000, threaded ? (args.Length > 2 ? int.Parse(args[2], CultureInfo.InvariantCulture) : 3) : 1, args.Length > (threaded ? 3 : 2) ? DateTime.Parse(args[threaded ? 3 : 2], CultureInfo.InvariantCulture) : null, Console.WriteLine);
            var path = Path.Combine(AppContext.BaseDirectory, threaded ? "oracle-thread-soak-report.md" : "oracle-chain-soak-report.md");
            File.WriteAllText(path, report);
            Console.WriteLine(path);
            return;
        }
        if (args.Length > 1 && args[0] == "--oracle-chain-replay")
        {
            Console.WriteLine(Epiforge.Extensions.Expressions.Tests.Observable.Query.OracleChains.Replay(int.Parse(args[1], CultureInfo.InvariantCulture), args.Length > 2 && args[2] == "direct", args.Length > 3 && args[3] == "handlers"));
            return;
        }
        if (args.Length > 0 && args[0] == "--soaks")
        {
            Environment.ExitCode = SoakReport.Run(args.Length > 1 ? args[1] : null);
            return;
        }
        if (args.Length > 2 && args[0] == "--soak-row")
        {
            SoakReport.RunRow(int.Parse(args[1], CultureInfo.InvariantCulture), args.Length > 3 ? args[3] : null, args[2]);
            return;
        }
        if (args.Length > 1 && args[0] == "--oracle-replay")
        {
            Console.WriteLine(Epiforge.Extensions.Expressions.Tests.Observable.Query.OracleSoak.Replay(int.Parse(args[1], CultureInfo.InvariantCulture), args.Length > 2 && args[2] == "direct", args.Length > 3 && args[3] == "ends"));
            return;
        }
#endif
        BenchmarkSwitcher.FromAssembly(typeof(Program).Assembly).Run(args, configuration);
    }
}
