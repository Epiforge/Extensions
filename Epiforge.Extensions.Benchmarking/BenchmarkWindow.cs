namespace Epiforge.Extensions.Benchmarking;

/// <summary>
/// A span of time an element is compared against, with value equality, which is how an observation reading it decides whether a new one is a change
/// </summary>
public readonly record struct BenchmarkWindow(long From, long To)
{
    /// <summary>
    /// Yields the ticks at which the day containing the specified time began, in that time's own offset
    /// </summary>
    public static long StartOfDay(DateTimeOffset time) =>
        time.Date.Ticks;

    public bool Overlaps(long start, long end) =>
        start < To && end > From;
}
