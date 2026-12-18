namespace Epiforge.Extensions.Expressions.Observable;

/// <summary>
/// Writes to a logger and swallows whatever it throws, since a logger which fails, for instance while formatting a value another thread is changing, would otherwise become the fault of the evaluation it was tracing, save an interrupt of the thread, which is owed it as any interrupt met in the library is
/// </summary>
sealed class GuardedLogger(ILogger logger) :
    ILogger
{
    public IDisposable? BeginScope<TState>(TState state)
        where TState : notnull
    {
        try
        {
            using (OwedInterrupts.BeginConsumersCode())
                return logger.BeginScope(state);
        }
        catch (Exception ex)
        {
            OwedInterrupts.Owe(ex);
            return null;
        }
    }

    public bool IsEnabled(LogLevel logLevel)
    {
        try
        {
            using (OwedInterrupts.BeginConsumersCode())
                return logger.IsEnabled(logLevel);
        }
        catch (Exception ex)
        {
            OwedInterrupts.Owe(ex);
            return false;
        }
    }

    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
    {
        try
        {
            using (OwedInterrupts.BeginConsumersCode())
                logger.Log(logLevel, eventId, state, exception, formatter);
        }
        catch (Exception ex)
        {
            OwedInterrupts.Owe(ex);
        }
    }
}
