namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// An element which records the type of whatever subscribes to its property changes, so that a test can tell whether a query observes it itself or builds an observation of it, and which makes each value visible to every thread before raising
/// </summary>
public sealed class WatchedMember :
    INotifyPropertyChanged
{
    public WatchedMember(string? name, int rank)
    {
        this.name = name;
        this.rank = rank;
    }

    readonly object access = new();
    string? name;
    WatchedMember? partner;
    PropertyChangedEventHandler? propertyChanged;
    int rank;

    public string? Name
    {
        get => name;
        set
        {
            if (name == value)
                return;
            name = value;
            Raise(nameof(Name));
        }
    }

    public WatchedMember? Partner
    {
        get => partner;
        set
        {
            if (ReferenceEquals(partner, value))
                return;
            partner = value;
            Raise(nameof(Partner));
        }
    }

    public int Rank
    {
        get => rank;
        set
        {
            if (rank == value)
                return;
            rank = value;
            Raise(nameof(Rank));
        }
    }

    /// <summary>
    /// Gets the name of the type of the target of each handler added, in the order they were added
    /// </summary>
    public ConcurrentQueue<string> Subscribers { get; } = new();

    public event PropertyChangedEventHandler? PropertyChanged
    {
        add
        {
            Subscribers.Enqueue(value?.Target?.GetType().Name ?? string.Empty);
            lock (access)
                propertyChanged += value;
        }
        remove
        {
            lock (access)
                propertyChanged -= value;
        }
    }

    void Raise(string propertyName)
    {
        Interlocked.MemoryBarrier();
        Volatile.Read(ref propertyChanged)?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }

    public override string ToString() =>
        $"{name} ({rank})";
}

public static class ElementObservation
{
    /// <summary>
    /// Makes a collection observer whose queries observe their elements themselves where they can, or build an observation of each
    /// </summary>
    public static CollectionObserver Observer(bool observesElementsDirectly) =>
        new(ExpressionObserverHelpers.Create(new ExpressionObserverOptions { ObservesElementsDirectly = observesElementsDirectly }));

    /// <summary>
    /// Determines whether a query subscribed to the element itself, which it does where it observes its elements directly, rather than through the registration an observation of the element makes
    /// </summary>
    public static bool IsObservedDirectly(WatchedMember element) =>
        element.Subscribers.Any(subscriber => subscriber.StartsWith("ElementListener", StringComparison.Ordinal) || subscriber.StartsWith("ObservableCollectionElement", StringComparison.Ordinal));

    /// <summary>
    /// Asserts whether a query built over a source observes its elements itself, as the query the source built for it is of the kind which does, so that a row meant for one way of observing cannot pass by having fallen back to the other
    /// </summary>
    public static void AssertObserves(object query, bool directly)
    {
        var built = query.GetType().GetField("query", BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(query) ?? query;
        Assert.AreEqual(directly, built.GetType().Name.StartsWith("ObservableCollectionElement", StringComparison.Ordinal), directly ? $"the query built a {built.GetType().Name} rather than observing its elements itself, so the row does not try the path it is for" : $"the query built a {built.GetType().Name}, observing its elements itself where the row asks for an observation of each");
    }

    /// <summary>
    /// Describes a collection change as its action, where it happened and what it added or removed
    /// </summary>
    public static string Describe(NotifyCollectionChangedEventArgs e) =>
        $"{e.Action} new {e.NewStartingIndex} [{string.Join(", ", e.NewItems?.Cast<object?>() ?? [])}] old {e.OldStartingIndex} [{string.Join(", ", e.OldItems?.Cast<object?>() ?? [])}]";
}
