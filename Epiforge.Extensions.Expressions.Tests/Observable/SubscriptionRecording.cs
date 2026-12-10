namespace Epiforge.Extensions.Expressions.Tests.Observable;

public sealed class SubscriptionLog
{
    readonly List<(object Target, string EventName, int Delta)> entries = [];
    readonly Dictionary<object, int> identities = new(ReferenceEqualityComparer.Instance);

    public int Outstanding
    {
        get
        {
            var outstanding = 0;
            for (int i = 0, ii = entries.Count; i < ii; ++i)
                outstanding += entries[i].Delta;
            return outstanding;
        }
    }

    public string Describe(object target, string eventName) =>
        $"{eventName}#{IdentityOf(target)}";

    public IReadOnlyList<string> Attachments()
    {
        var attachments = new List<string>();
        for (int i = 0, ii = entries.Count; i < ii; ++i)
            if (entries[i] is { Delta: > 0 } entry)
                attachments.Add(Describe(entry.Target, entry.EventName));
        attachments.Sort(StringComparer.Ordinal);
        return attachments;
    }

    internal void Record(object target, string eventName, int delta) =>
        entries.Add((target, eventName, delta));

    int IdentityOf(object target)
    {
        if (!identities.TryGetValue(target, out var identity))
        {
            identity = identities.Count;
            identities.Add(target, identity);
        }
        return identity;
    }
}

public class Recorded(SubscriptionLog log) :
    INotifyPropertyChanged
{
    int announced;
    Recorded? next;
    PropertyChangedEventHandler? propertyChanged;
    int rank;
    int score;
    string? tag;

    internal readonly SubscriptionLog Log = log;

    public Recorded? Linked;

    public Recorded? Next
    {
        get => next;
        set
        {
            next = value;
            propertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Next)));
        }
    }

    public string? Tag
    {
        get => tag;
        set
        {
            tag = value;
            propertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Tag)));
        }
    }

    public int Rank
    {
        get => rank;
        set
        {
            rank = value;
            propertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Rank)));
        }
    }

    public int Score
    {
        get => score;
        set
        {
            score = value;
            propertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Score)));
        }
    }

    /// <summary>
    /// Reads as a constant and announces that <see cref="Score" /> changed while being read, for its first few reads only
    /// </summary>
    /// <remarks>
    /// A getter which announces while it is being read re-enters the observation reading it, and the two mechanisms do not re-enter the same number of times: the graph reads such a getter once and the fast path once per re-entry. They owe each other the same value and the same fault all the same, which is what this exists to let the differential fuzz check, that region having been outside it until 10 September.
    /// The bound keeps it a source which settles: the evaluations its announcements ask for are made one after another in a loop, not one inside another, and a form announcing on every read is held as faulted after eight evaluations in a row, which is a different region from the one this lets the fuzz check.
    /// Reading as a constant is not a convenience either, and this returned <see cref="Rank" /> for one run before the fuzz refused it on three seeds at once. A property whose value moves while nothing announces that it moved is not observable by any means: one mechanism holds what it read before the move and the other reads again after it, and both are right. What is under test here is whether re-entry during an evaluation changes the answer, so the value has to be one that cannot change for any other reason
    /// </remarks>
    public int Announcing
    {
        get
        {
            if (announced < 3)
            {
                ++announced;
                propertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Score)));
            }
            return 1;
        }
    }

    /// <summary>
    /// Returns this object from an instance method whose return type is neither sealed nor disposable and which the observer has not been told to dispose of, which is the shape a formula function returning a domain object takes
    /// </summary>
    public Recorded Self() =>
        this;

    /// <summary>
    /// Returns this object from a method whose return value an observer disposes of, declared by the attribute rather than by registration
    /// </summary>
    [return: DisposeWhenDiscarded]
    public Recorded Held() =>
        this;

    /// <summary>
    /// The same method taking an argument, so that a caller can give it one which can change and make the call something neither mechanism may hold
    /// </summary>
    [return: DisposeWhenDiscarded]
    public Recorded HeldAt(int rank) =>
        this;

    public event PropertyChangedEventHandler? PropertyChanged
    {
        add
        {
            Log.Record(this, nameof(PropertyChanged), 1);
            propertyChanged += value;
        }
        remove
        {
            Log.Record(this, nameof(PropertyChanged), -1);
            propertyChanged -= value;
        }
    }
}

public sealed class RecordedCollection(SubscriptionLog log) :
    Collection<Recorded>,
    INotifyCollectionChanged,
    INotifyPropertyChanged
{
    NotifyCollectionChangedEventHandler? collectionChanged;
    PropertyChangedEventHandler? propertyChanged;

    public void Announce()
    {
        collectionChanged?.Invoke(this, new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Reset));
        propertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Count)));
    }

    public event NotifyCollectionChangedEventHandler? CollectionChanged
    {
        add
        {
            log.Record(this, nameof(CollectionChanged), 1);
            collectionChanged += value;
        }
        remove
        {
            log.Record(this, nameof(CollectionChanged), -1);
            collectionChanged -= value;
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged
    {
        add
        {
            log.Record(this, nameof(PropertyChanged), 1);
            propertyChanged += value;
        }
        remove
        {
            log.Record(this, nameof(PropertyChanged), -1);
            propertyChanged -= value;
        }
    }
}

public sealed class RecordedList(SubscriptionLog log) :
    INotifyCollectionChanged,
    INotifyPropertyChanged
{
    NotifyCollectionChangedEventHandler? collectionChanged;
    PropertyChangedEventHandler? propertyChanged;

    public int Count { get; private set; }

    public int this[int index] =>
        Count + index;

    public void Announce()
    {
        ++Count;
        collectionChanged?.Invoke(this, new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Reset));
        propertyChanged?.Invoke(this, new PropertyChangedEventArgs("Item[]"));
    }

    public event NotifyCollectionChangedEventHandler? CollectionChanged
    {
        add
        {
            log.Record(this, nameof(CollectionChanged), 1);
            collectionChanged += value;
        }
        remove
        {
            log.Record(this, nameof(CollectionChanged), -1);
            collectionChanged -= value;
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged
    {
        add
        {
            log.Record(this, nameof(PropertyChanged), 1);
            propertyChanged += value;
        }
        remove
        {
            log.Record(this, nameof(PropertyChanged), -1);
            propertyChanged -= value;
        }
    }
}

public sealed class RecordedTable(SubscriptionLog log) :
    INotifyCollectionChanged,
    INotifyDictionaryChanged,
    INotifyPropertyChanged
{
    NotifyCollectionChangedEventHandler? collectionChanged;
    EventHandler<NotifyDictionaryChangedEventArgs<object?, object?>>? dictionaryChanged;
    PropertyChangedEventHandler? propertyChanged;

    public int Count { get; private set; }

    public int this[int index] =>
        Count + index;

    public void Announce()
    {
        ++Count;
        collectionChanged?.Invoke(this, new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Reset));
        dictionaryChanged?.Invoke(this, new NotifyDictionaryChangedEventArgs<object?, object?>(NotifyDictionaryChangedAction.Reset));
        propertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Count)));
    }

    public event NotifyCollectionChangedEventHandler? CollectionChanged
    {
        add
        {
            log.Record(this, nameof(CollectionChanged), 1);
            collectionChanged += value;
        }
        remove
        {
            log.Record(this, nameof(CollectionChanged), -1);
            collectionChanged -= value;
        }
    }

    public event EventHandler<NotifyDictionaryChangedEventArgs<object?, object?>>? DictionaryChanged
    {
        add
        {
            log.Record(this, nameof(DictionaryChanged), 1);
            dictionaryChanged += value;
        }
        remove
        {
            log.Record(this, nameof(DictionaryChanged), -1);
            dictionaryChanged -= value;
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged
    {
        add
        {
            log.Record(this, nameof(PropertyChanged), 1);
            propertyChanged += value;
        }
        remove
        {
            log.Record(this, nameof(PropertyChanged), -1);
            propertyChanged -= value;
        }
    }
}
