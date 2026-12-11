namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// A plain list kept by replaying every announcement a collection raises, from what it held when the list was made, noting the first announcement which disagreed with what the list held
/// </summary>
sealed class AnnouncementMirror<T>(IEnumerable<T> initial, Func<T, string> label)
{
    int announcements;

    /// <summary>
    /// What the announcements replayed so far leave the list holding
    /// </summary>
    public List<T> Items { get; } = [.. initial];

    /// <summary>
    /// Where the announcements first disagreed with what the list held, or null where they never did
    /// </summary>
    public string? Divergence { get; private set; }

    /// <summary>
    /// Labels for what the list holds, in order
    /// </summary>
    public string Held =>
        string.Join(",", Items.Select(label));

    /// <summary>
    /// Replays an announcement, reading <paramref name="current"/> only for a reset
    /// </summary>
    public void Apply(NotifyCollectionChangedEventArgs e, IEnumerable<T> current)
    {
        ++announcements;
        if (Divergence is not null)
            return;
        var oldItems = e.OldItems?.Cast<T>().ToList() ?? [];
        var newItems = e.NewItems?.Cast<T>().ToList() ?? [];
        switch (e.Action)
        {
            case NotifyCollectionChangedAction.Add:
                Insert(e.NewStartingIndex < 0 ? Items.Count : e.NewStartingIndex, newItems, e.Action);
                break;
            case NotifyCollectionChangedAction.Remove:
                if (Holds(e.OldStartingIndex, oldItems, e.Action))
                    Items.RemoveRange(e.OldStartingIndex, oldItems.Count);
                break;
            case NotifyCollectionChangedAction.Replace:
                if (Holds(e.OldStartingIndex, oldItems, e.Action))
                {
                    Items.RemoveRange(e.OldStartingIndex, oldItems.Count);
                    Insert(e.NewStartingIndex, newItems, e.Action);
                }
                break;
            case NotifyCollectionChangedAction.Move:
                if (Holds(e.OldStartingIndex, oldItems, e.Action))
                {
                    Items.RemoveRange(e.OldStartingIndex, oldItems.Count);
                    Insert(e.NewStartingIndex, newItems, e.Action);
                }
                break;
            case NotifyCollectionChangedAction.Reset:
                Items.Clear();
                Items.AddRange(current);
                break;
        }
    }

    bool Holds(int index, List<T> items, NotifyCollectionChangedAction action)
    {
        if (index < 0 || index + items.Count > Items.Count || !Items.Skip(index).Take(items.Count).SequenceEqual(items))
        {
            Divergence = $"announcement {announcements} ({action}) says it takes [{string.Join(",", items.Select(label))}] at {index}, but the mirror holds {Held}";
            return false;
        }
        return true;
    }

    void Insert(int index, List<T> items, NotifyCollectionChangedAction action)
    {
        if (index < 0 || index > Items.Count)
        {
            Divergence = $"announcement {announcements} ({action}) says it puts [{string.Join(",", items.Select(label))}] at {index}, but the mirror holds {Held}";
            return;
        }
        Items.InsertRange(index, items);
    }
}
