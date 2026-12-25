namespace Epiforge.Extensions.Collections;

/// <summary>
/// Extension methods to help with logging for collection operations
/// </summary>
public static class LoggingExtensions
{
    /// <summary>
    /// Describes items one after another, one which throws as it is asked for its description by that, since what is written to a log must not decide whether a change is announced
    /// </summary>
    static string Described(IList items) =>
        string.Join(", ", items.Cast<object?>().Select(TraceLogging.Described));

    /// <summary>
    /// Gets a string representation of <see cref="NotifyCollectionChangedEventArgs"/> for logging
    /// </summary>
    /// <param name="e">The <see cref="NotifyCollectionChangedEventArgs"/> instance</param>
    public static string ToStringForLogging(this NotifyCollectionChangedEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        return e.Action switch
        {
            NotifyCollectionChangedAction.Add when e.NewItems is { } newItems => $"added {Described(newItems)} at index {e.NewStartingIndex}",
            NotifyCollectionChangedAction.Move when e.OldItems is { } oldItems => $"moved {Described(oldItems)} from index {e.OldStartingIndex} to index {e.NewStartingIndex}",
            NotifyCollectionChangedAction.Remove when e.OldItems is { } oldItems => $"removed {Described(oldItems)} at index {e.OldStartingIndex}",
            NotifyCollectionChangedAction.Replace when e.OldItems is { } oldItems && e.NewItems is { } newItems && e.OldStartingIndex == e.NewStartingIndex => $"replaced {Described(oldItems)} at index {e.OldStartingIndex} with {Described(newItems)}",
            NotifyCollectionChangedAction.Reset => "reset",
            _ => throw new NotSupportedException()
        };
    }
}
