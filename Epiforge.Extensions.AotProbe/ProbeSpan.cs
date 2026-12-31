namespace Epiforge.Extensions.AotProbe;

/// <summary>
/// Something a lambda makes of a value, which has to be disposed of
/// </summary>
sealed class ProbeSpan(TimeSpan span) :
    IDisposable
{
    public int Minutes { get; } = (int)span.TotalMinutes;

    public void Dispose()
    {
    }
}
