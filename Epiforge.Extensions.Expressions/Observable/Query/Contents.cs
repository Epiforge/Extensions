namespace Epiforge.Extensions.Expressions.Observable.Query;

/// <summary>
/// Tells of a property which only says that what is in a collection changed
/// </summary>
static class Contents
{
    /// <summary>
    /// Whether an object announces a change of its indexer only together with what is in it, which all collections of .NET, of this library and of its packages do, but which somebody else's may do alone
    /// </summary>
    internal static bool AreAnnouncedWith(string? propertyName, object? sender) =>
        propertyName is "Item" or "Item[]" && sender is INotifyCollectionChanged or INotifyDictionaryChanged && sender.GetType().Assembly is var assembly && (assembly == typeof(ObservableCollection<>).Assembly || assembly == typeof(ObservableRangeCollection<>).Assembly || assembly == typeof(Contents).Assembly);
}
