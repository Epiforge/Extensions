namespace Epiforge.Extensions.Expressions.Observable;

/// <summary>
/// Values an observation made and handed to a consumer, disposed of as the observer disposes of what it made once the consumer lets go of them, once nothing of the library can hold them either, what that throws being reported through the reporter specified
/// </summary>
sealed class RelinquishedValues(ExpressionObserver observer, IHousekeepingReporter reporter, List<object> values) :
    IDisposable
{
    /// <summary>
    /// Marks the values retiring, as the consumer lets go of them, until they are disposed of
    /// </summary>
    internal void Retire()
    {
        for (int i = 0, ii = values.Count; i < ii; ++i)
            DirectRemake.Retiring(values[i]);
    }

    public void Dispose()
    {
        for (int i = 0, ii = values.Count; i < ii; ++i)
            observer.Engine.Values.LetGoOf(values[i], reporter);
        values.Clear();
    }
}
