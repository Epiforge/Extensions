namespace Epiforge.Extensions.Expressions.Observable.Query;

/// <summary>
/// A dictionary of the app's, of which this keeps a copy, in the order in which its keys came
/// </summary>
sealed class DictionarySource<TKey, TValue> :
    Query<KeyValuePair<TKey, TValue>>,
    IHears,
    IIndex<TKey, KeyValuePair<TKey, TValue>>
    where TKey : notnull
{
    internal DictionarySource(CollectionObserver observer, IReadOnlyDictionary<TKey, TValue> dictionary) :
        base(observer, observer.Gate)
    {
        given = dictionary;
        lent = (dictionary as ILent)?.Another();
        this.dictionary = dictionary = lent as IReadOnlyDictionary<TKey, TValue> ?? dictionary;
        if (dictionary switch
        {
            ISortKeys<TKey> sorted => sorted.Comparer,
            SortedDictionary<TKey, TValue> sorted => sorted.Comparer,
            SortedList<TKey, TValue> sorted => sorted.Comparer,
            ImmutableSortedDictionary<TKey, TValue> sorted => sorted.KeyComparer,
            ImmutableSortedDictionary<TKey, TValue>.Builder sorted => sorted.KeyComparer,
            _ => null
        } is { } order)
            (Order, Comparer, areAlike, byKey) = (order, order as IEqualityComparer<TKey>, (x, y) => order.Compare(x, y) == 0, new SortedDictionary<TKey, Subject<KeyValuePair<TKey, TValue>>>(order));
        else
        {
            var comparer = dictionary switch
            {
                IHashKeys<TKey> hashed => hashed.Comparer,
                Dictionary<TKey, TValue> hashed => hashed.Comparer,
                ConcurrentDictionary<TKey, TValue> hashed => hashed.Comparer,
                ImmutableDictionary<TKey, TValue> hashed => hashed.KeyComparer,
                ImmutableDictionary<TKey, TValue>.Builder hashed => hashed.KeyComparer,
#if NET8_0_OR_GREATER
                FrozenDictionary<TKey, TValue> hashed => hashed.Comparer,
#endif
                _ => null
            } ?? EqualityComparer<TKey>.Default;
            (Comparer, areAlike, byKey) = (comparer, comparer.Equals, new Dictionary<TKey, Subject<KeyValuePair<TKey, TValue>>>(comparer));
        }
        Begin();
        try
        {
            Listen(true);
            try
            {
                Take(Read());
            }
            catch
            {
                Listen(false);
                lent?.Dispose();
                throw;
            }
        }
        catch
        {
            Abandon();
            throw;
        }
        End();
    }

    /// <summary>
    /// Whether two keys are one to the app's dictionary
    /// </summary>
    readonly Func<TKey, TKey, bool> areAlike;

    public IEqualityComparer<TKey>? Comparer { get; }

    public IComparer<TKey>? Order { get; }

    readonly IDictionary<TKey, Subject<KeyValuePair<TKey, TValue>>> byKey;
    readonly IReadOnlyDictionary<TKey, TValue> dictionary;
    readonly IReadOnlyDictionary<TKey, TValue> given;
    readonly Places<KeyValuePair<TKey, TValue>, Subject<KeyValuePair<TKey, TValue>>> held = new();
    readonly IDisposable? lent;
    Queue<NotifyDictionaryChangedEventArgs<TKey, TValue>>? missed;

    protected override int Waiting =>
        missed?.Count ?? 0;

    internal override int Count =>
        held.Count;

    internal override KeyValuePair<TKey, TValue> this[int index] =>
        (uint)index < (uint)Count ? held[index].Element : throw new ArgumentOutOfRangeException(nameof(index));

    public bool AreAlike(TKey x, TKey y) =>
        areAlike(x, y);

    internal override void CopyTo(Span<Link<KeyValuePair<TKey, TValue>>> links) =>
        held.CopyTo(links);

    void DictionaryChanged(object? sender, NotifyDictionaryChangedEventArgs<TKey, TValue> e)
    {
        using var telling = Chain.Current.BeginTelling(null);
        using var change = Gate.Enter();
        if (IsReleased)
            return;
        if (IsBusy)
        {
            (missed ??= []).Enqueue(e);
            Disturb();
            return;
        }
        Begin();
        try
        {
            Follow(e);
        }
        finally
        {
            End();
        }
    }

    public Link<KeyValuePair<TKey, TValue>>? Find(TKey key) =>
        byKey.TryGetValue(key, out var subject) ? subject : null;

    /// <summary>
    /// Whether what an event says left is what this holds, and, unless the dictionary has changed again since, what it says joined is what the dictionary holds
    /// </summary>
    bool Fits(NotifyDictionaryChangedEventArgs<TKey, TValue> e)
    {
        if (e.Action == NotifyDictionaryChangedAction.Reset || missed is not { Count: > 0 } && dictionary.Count != Count - e.OldItems.Count + e.NewItems.Count)
            return false;
        foreach (var (key, value) in e.OldItems)
            if (!byKey.TryGetValue(key, out var subject) || !EqualityComparer<TValue>.Default.Equals(subject.Element.Value, value))
                return false;
        foreach (var (key, value) in e.NewItems)
            if (e.Action == NotifyDictionaryChangedAction.Add && byKey.ContainsKey(key) || missed is not { Count: > 0 } && !(dictionary.TryGetValue(key, out var there) && EqualityComparer<TValue>.Default.Equals(there, value)))
                return false;
        return true;
    }

    void Follow(NotifyDictionaryChangedEventArgs<TKey, TValue> e)
    {
        BeginSteps();
        if (!IsFollowed(e))
        {
            missed?.Clear();
            if (e.Action == NotifyDictionaryChangedAction.Reset || !IsHeld())
                Reread();
        }
        EndSteps();
    }

    /// <summary>
    /// Does what an event says, unless that doesn't fit
    /// </summary>
    bool IsFollowed(NotifyDictionaryChangedEventArgs<TKey, TValue> e)
    {
        try
        {
            if (!Fits(e))
                return false;
        }
        catch
        {
            return false;
        }
        var leaving = new HashSet<Subject<KeyValuePair<TKey, TValue>>>();
        var joining = default(Few<Subject<KeyValuePair<TKey, TValue>>>);
        var old = e.OldItems;
        for (var i = 0; i < e.NewItems.Count; ++i)
        {
            var (key, value) = e.NewItems[i];
            if (e.Action != NotifyDictionaryChangedAction.Replace || i >= old.Count || !areAlike(old[i].Key, key))
            {
                joining.Add(new(new(key, value)));
                continue;
            }
            var before = byKey[key];
            var subject = new Subject<KeyValuePair<TKey, TValue>>(new(before.Element.Key, value));
            byKey[key] = subject;
            held.Replace(before, subject);
            Tell(Change<KeyValuePair<TKey, TValue>>.Spliced(held.PlaceOf(subject), new(before), new(subject)), false);
        }
        for (var i = 0; i < old.Count; ++i)
            if (e.Action != NotifyDictionaryChangedAction.Replace || i >= e.NewItems.Count || !areAlike(old[i].Key, e.NewItems[i].Key))
                if (byKey.TryGetValue(old[i].Key, out var subject))
                    leaving.Add(subject);
        Remove([.. leaving]);
        if (joining.Count == 0)
            return true;
        TellChanging();
        var at = Count;
        for (var i = 0; i < joining.Count; ++i)
            byKey[joining[i].Element.Key] = joining[i];
        held.InsertRange(at, joining);
        Tell(Change<KeyValuePair<TKey, TValue>>.Spliced(at, default, Links(joining)), true);
        return true;
    }

    internal override Link<KeyValuePair<TKey, TValue>> LinkAt(int index) =>
        held[index];

    static Few<Link<KeyValuePair<TKey, TValue>>> Links(in Few<Subject<KeyValuePair<TKey, TValue>>> subjects)
    {
        var links = default(Few<Link<KeyValuePair<TKey, TValue>>>);
        for (var i = 0; i < subjects.Count; ++i)
            links.Add(subjects[i]);
        return links;
    }

    /// <summary>
    /// Whether the dictionary holds just what this does, as it may where this was made after the change and before it was told
    /// </summary>
    bool IsHeld()
    {
        try
        {
            return dictionary.Count == Count && Enumerable.Range(0, Count).All(i => held[i].Element is var (key, value) && dictionary.TryGetValue(key, out var there) && Alike.Are(there, value));
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// Begins or ends to hear of changes, by the event which says most of those there are
    /// </summary>
    void Listen(bool isBeginning)
    {
        try
        {
            switch (dictionary)
            {
                case INotifyDictionaryChanged<TKey, TValue> notifier:
                    if (isBeginning)
                        notifier.DictionaryChanged += DictionaryChanged;
                    else
                        notifier.DictionaryChanged -= DictionaryChanged;
                    break;
                case INotifyDictionaryChanged:
                    Listen(HearingKind.Entries, isBeginning);
                    break;
                case INotifyCollectionChanged:
                    Listen(HearingKind.Contents, isBeginning);
                    break;
            }
        }
        catch (Exception ex) when (!isBeginning)
        {
            Observer.Report(ex, ObserverFaultKind.EventAccessor, dictionary);
        }
    }

    void Listen(HearingKind kind, bool isBeginning)
    {
        if (isBeginning)
            Observer.Hearings.Begin(this, dictionary, kind, true);
        else
            Observer.Hearings.End(this, dictionary, kind);
    }

    Subject<KeyValuePair<TKey, TValue>>[] Read() =>
        [.. dictionary.Select(static pair => new Subject<KeyValuePair<TKey, TValue>>(pair))];

    /// <summary>
    /// Takes some out, neighbors as one run
    /// </summary>
    void Remove(List<Subject<KeyValuePair<TKey, TValue>>> leaving)
    {
        if (leaving.Count > 1)
            leaving.Sort(static (x, y) => x.ComparePlaceTo(y));
        for (int last = leaving.Count, first; last > 0; last = first)
        {
            for (first = last - 1; first > 0 && held.Previous(leaving[first]) == leaving[first - 1]; --first)
            {
            }
            var at = held.PlaceOf(leaving[first]);
            TellChanging();
            var run = held.RemoveRange(at, last - first);
            for (var i = 0; i < run.Count; ++i)
                byKey.Remove(run[i].Element.Key);
            Tell(Change<KeyValuePair<TKey, TValue>>.Spliced(at, Links(run), default), true);
        }
    }

    void Reread()
    {
        Subject<KeyValuePair<TKey, TValue>>[] read;
        try
        {
            read = Read();
        }
        catch (Exception ex)
        {
            Observer.Report(ex, ObserverFaultKind.OwnerOutOfStep, dictionary);
            return;
        }
        var isCountChanging = read.Length != Count;
        if (isCountChanging)
            TellChanging();
        var old = Take(read);
        Tell(Change<KeyValuePair<TKey, TValue>>.Reset(Links(old)), isCountChanging);
    }

    void IHears.Hear(object? sender, EventArgs e) =>
        DictionaryChanged(sender, new(NotifyDictionaryChangedAction.Reset));

    /// <summary>
    /// Holds others than before, and yields those
    /// </summary>
    Few<Subject<KeyValuePair<TKey, TValue>>> Take(Subject<KeyValuePair<TKey, TValue>>[] read)
    {
        byKey.Clear();
        foreach (var subject in read)
            byKey[subject.Element.Key] = subject;
        var old = held.RemoveRange(0, Count);
        held.InsertRange(0, new(read));
        return old;
    }

    protected override bool TakeDisturbance()
    {
        if (missed is not { Count: > 0 })
            return false;
        Follow(missed.Dequeue());
        return true;
    }

    protected override void Unhook()
    {
        Observer.Forget(given, this);
        Discards.Run(() =>
        {
            Listen(false);
            lent?.Dispose();
        });
    }
}
