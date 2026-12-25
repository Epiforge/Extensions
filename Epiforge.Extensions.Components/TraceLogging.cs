namespace Epiforge.Extensions.Components;

/// <summary>
/// Writes to loggers so that nothing done only to write a log throws into the work it is about or changes what it yields
/// </summary>
static class TraceLogging
{
    /// <summary>
    /// Describes something by what describing it threw where it throws, as it may where it runs the consumer's code
    /// </summary>
    public static string Described(object? described)
    {
        try
        {
            return described?.ToString() ?? string.Empty;
        }
        catch (Exception ex)
        {
            return $"an object whose description threw {ex.GetType().Name}";
        }
    }

    /// <summary>
    /// Gets a logger which writes to <paramref name="logger"/> and swallows what it throws, or null where there is none
    /// </summary>
    public static ILogger? Guarded(this ILogger? logger) =>
        logger is null or GuardedLogger ? logger : new GuardedLogger(logger);

    /// <summary>
    /// Gets <paramref name="logger"/>, guarded, when it will write traces, or null otherwise, so that a trace written as <c>logger.WhenTracing()?.LogTrace(...)</c> asks the logger at the moment of writing and, when tracing is off, neither allocates an array for its arguments nor boxes them
    /// </summary>
    public static ILogger? WhenTracing(this ILogger? logger) =>
        logger is null ? null : GuardedWhenTracing(logger);

    static ILogger? GuardedWhenTracing(ILogger logger)
    {
        try
        {
            return logger.IsEnabled(LogLevel.Trace) ? logger.Guarded() : null;
        }
        catch
        {
            return null;
        }
    }
}
