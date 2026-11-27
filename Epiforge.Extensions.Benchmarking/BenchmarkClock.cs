namespace Epiforge.Extensions.Benchmarking;

/// <summary>
/// Stands in for an application's clock, a single object read by every observation that compares against the time, which announces its local and universal times, each as changing and changed, whenever it is set, and passes pre-allocated arguments so that a raise allocates nothing
/// </summary>
public sealed class BenchmarkClock :
    PropertyChangeNotifier
{
    static readonly PropertyChangedEventArgs nowChanged = new(nameof(Now));
    static readonly PropertyChangingEventArgs nowChanging = new(nameof(Now));
    static readonly PropertyChangedEventArgs utcNowChanged = new(nameof(UtcNow));
    static readonly PropertyChangingEventArgs utcNowChanging = new(nameof(UtcNow));

    DateTimeOffset now;
    DateTimeOffset utcNow;

    public DateTimeOffset Now =>
        now;

    public DateTimeOffset UtcNow =>
        utcNow;

    /// <summary>
    /// Moves the clock to the specified time, announcing both of the properties a tick changes
    /// </summary>
    public void Set(DateTimeOffset time)
    {
        SetBackedProperty(ref now, in time, nowChanging, nowChanged);
        var universal = time.ToUniversalTime();
        SetBackedProperty(ref utcNow, in universal, utcNowChanging, utcNowChanged);
    }
}
