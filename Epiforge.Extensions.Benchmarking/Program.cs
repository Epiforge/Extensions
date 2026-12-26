namespace Epiforge.Extensions.Benchmarking;

static class Program
{
    /// <summary>
    /// Three launches of ten 250 ms iterations each, after four warmup iterations, so that each figure carries the variance between processes as well as the variance within one
    /// </summary>
    internal static readonly Job CurrentJob = Job.Default.WithLaunchCount(3).WithWarmupCount(4).WithIterationCount(10).WithIterationTime(TimeInterval.FromMilliseconds(250)).WithId("current");

    static readonly IConfig configuration = DefaultConfig.Instance.AddJob(CurrentJob);

    static void Main(string[] args)
    {
        if (args.Length > 0 && args[0] == "--footprint")
        {
            QueryFootprintReport.Run();
            return;
        }
#if !RELEASED_EXPRESSIONS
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
#endif
        BenchmarkSwitcher.FromAssembly(typeof(Program).Assembly).Run(args, configuration);
    }
}
