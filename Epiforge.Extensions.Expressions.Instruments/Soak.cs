namespace Epiforge.Extensions.Expressions.Instruments;

/// <summary>
/// Edits at random and has threads meet, in turn, until a set time is over, something is wrong, or the disk gets full
/// </summary>
/// <remarks>
/// It writes a line each ten minutes and one at the end, and ends itself even if something hangs.
/// </remarks>
static class Soak
{
    const long leastFree = 15L << 30;

    public static int Run(double minutes, string log)
    {
        System.Diagnostics.Process.GetCurrentProcess().PriorityClass = System.Diagnostics.ProcessPriorityClass.BelowNormal;
        var drive = new DriveInfo(Path.GetPathRoot(Path.GetFullPath(log))!);
        var output = Console.Out;
        void Note(string line)
        {
            line = $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {line}";
            File.AppendAllText(log, line + Environment.NewLine);
            output.WriteLine(line);
        }
        var seed = Environment.TickCount & 0xffffff;
        var first = seed;
        var end = DateTime.UtcNow.AddMinutes(minutes);
        var noted = DateTime.UtcNow;
        using var stuck = new Timer(_ =>
        {
            Note($"STUCK at seed {seed}: ended ten minutes after its time");
            Environment.Exit(4);
        }, null, TimeSpan.FromMinutes(minutes + 10), Timeout.InfiniteTimeSpan);
        Note($"begins at seed {first} for {minutes} minutes, {drive.AvailableFreeSpace >> 30} GB free");
        while (DateTime.UtcNow < end)
        {
            if (drive.AvailableFreeSpace < leastFree)
            {
                Note($"STOPPED at seed {seed}: less than 15 GB free");
                return 3;
            }
            using var said = new StringWriter();
            Console.SetOut(said);
            int result;
            try
            {
                result = RandomEdits.Run(seed, 10);
                if (result == 0)
                    result = ManyThreads.Run(20, seed);
            }
            catch (Exception ex)
            {
                said.WriteLine(ex);
                result = 1;
            }
            finally
            {
                Console.SetOut(output);
            }
            if (result != 0)
            {
                Note($"FAILED at seed {seed}: {said}");
                return result;
            }
            seed += 10;
            if (DateTime.UtcNow - noted > TimeSpan.FromMinutes(10))
            {
                noted = DateTime.UtcNow;
                Note($"holds up to seed {seed - 1}");
            }
        }
        Note($"HELD: seeds {first} to {seed - 1}, {(seed - first) * 200L:N0} edits and what was made inside them, {(seed - first) * 2L:N0} rounds of threads");
        return 0;
    }
}
