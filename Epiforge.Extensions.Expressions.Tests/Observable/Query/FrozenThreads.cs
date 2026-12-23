namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// Runs threads which may come to wait for each other for good, which it finds by a wait with a bound, then letting go of them by interrupting one after another, so that a freeze fails the row which found it and holds nothing else up
/// </summary>
static class FrozenThreads
{
    /// <summary>
    /// One thread which begins another part way through what it does and waits a moment for it, going on whether or not the other has ended, since it may rightly have to wait
    /// </summary>
    internal sealed class Overlap(Action other)
    {
        Running? running;

        internal bool HasMet =>
            running is not null;

        internal void Meet()
        {
            if (running is not null)
                return;
            running = new(other);
            running.Thread.Join(overlap);
        }

        /// <summary>
        /// Runs what is to meet the other thread, yielding what went wrong, or nothing where both ended and nothing did
        /// </summary>
        internal string Run(Action action)
        {
            var first = new Running(action);
            first.Thread.Join(Bound);
            return running is not null ? Settle(first, running) : Settle(first) is { Length: > 0 } wrong ? wrong : "the threads never met";
        }
    }

    sealed class Running
    {
        internal Running(Action action)
        {
            Thread = new(() =>
            {
                try
                {
                    action();
                }
                catch (Exception ex)
                {
                    Thrown = ex;
                }
            })
            { IsBackground = true };
            Thread.Start();
        }

        internal readonly Thread Thread;
        internal Exception? Thrown;
    }

    /// <summary>
    /// How long threads may take before they are taken to wait for each other for good
    /// </summary>
    internal static readonly TimeSpan Bound = TimeSpan.FromSeconds(5);

    static readonly TimeSpan overlap = TimeSpan.FromSeconds(1);

    /// <summary>
    /// Runs each action on a thread of its own, yielding what went wrong, or nothing where every one ended and nothing did
    /// </summary>
    internal static string Run(params Action[] actions) =>
        Settle([.. actions.Select(action => new Running(action))]);

    static string Settle(params Running[] threads)
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        foreach (var thread in threads)
        {
            var left = Bound - clock.Elapsed;
            thread.Thread.Join(left > TimeSpan.Zero ? left : TimeSpan.Zero);
        }
        var frozen = threads.Count(thread => thread.Thread.IsAlive);
        if (frozen == 0)
            return threads.Select(thread => thread.Thrown).FirstOrDefault(thrown => thrown is not null) is { } first ? $"a thread threw {first.GetType().Name}: {first.Message}" : "";
        foreach (var thread in threads)
            if (thread.Thread.IsAlive)
            {
                thread.Thread.Interrupt();
                foreach (var other in threads)
                    other.Thread.Join(TimeSpan.FromSeconds(1));
            }
        return $"the threads wait for each other: {frozen} of {threads.Length} had not ended within {Bound.TotalSeconds:0} s{string.Concat(threads.Select(thread => thread.Thrown is { StackTrace: { } trace } thrown ? $"; {thrown.GetType().Name} {string.Join(" < ", trace.Split('\n').Select(line => line.Trim().Split('(')[0].Split('.')[^1]).Where(name => name.Length > 0).Take(8))}" : "; ended once let go"))}";
    }
}
