namespace Epiforge.Extensions.Components;

/// <summary>
/// Writes to a logger and swallows whatever it throws, since a logger which fails, for instance while formatting a value another thread is changing, would otherwise become the fault of what it was tracing; a sequence which is not a collection is written by its name
/// </summary>
sealed class GuardedLogger(ILogger logger) :
    ILogger
{
    public IDisposable? BeginScope<TState>(TState state)
        where TState : notnull
    {
        try
        {
            return logger.BeginScope(state);
        }
        catch
        {
            return null;
        }
    }

    public bool IsEnabled(LogLevel logLevel)
    {
        try
        {
            return logger.IsEnabled(logLevel);
        }
        catch
        {
            return false;
        }
    }

    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
    {
        try
        {
            if (state is IReadOnlyList<KeyValuePair<string, object?>> values && values.Any(IsReadByWriting) && values[values.Count - 1] is { Key: "{OriginalFormat}", Value: string message })
                LoggerExtensions.Log(logger, logLevel, eventId, exception, message, [.. values.Take(values.Count - 1).Select(static value => IsReadByWriting(value) ? TraceLogging.Described(value.Value) : value.Value)]);
            else
                logger.Log(logLevel, eventId, state, exception, formatter);
        }
        catch
        {
        }
    }

    /// <summary>
    /// Whether a value is a sequence which writing it would read, as loggers write what a sequence holds, though what it is read by may use it up or run the consumer's code
    /// </summary>
    static bool IsReadByWriting(KeyValuePair<string, object?> value) =>
        value.Value is IEnumerable and not (string or ICollection);
}
