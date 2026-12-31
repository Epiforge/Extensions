namespace Epiforge.Extensions.Expressions.Tests;

/// <summary>
/// Keeps a copy of a query from its announcements alone, as a list on a screen does
/// </summary>
sealed class Follower<T>
{
    public Follower(IObservableCollectionQuery<T> query)
    {
        Copy = [.. query];
        query.CollectionChanged += (_, e) =>
        {
            if (e.Action == NotifyCollectionChangedAction.Reset)
            {
                ++Resets;
                Copy = [.. query];
                return;
            }
            if (e.OldItems is { } old)
            {
                CollectionAssert.AreEqual(old, Copy.GetRange(e.OldStartingIndex, old.Count));
                Copy.RemoveRange(e.OldStartingIndex, old.Count);
            }
            if (e.NewItems is not { } @new)
                return;
            Copy.InsertRange(e.NewStartingIndex, @new.Cast<T>());
            Joined += @new.Count;
        };
    }

    public List<T> Copy { get; private set; }

    /// <summary>
    /// How many elements were announced as new, resets aside
    /// </summary>
    public int Joined { get; private set; }

    public int Resets { get; private set; }
}
