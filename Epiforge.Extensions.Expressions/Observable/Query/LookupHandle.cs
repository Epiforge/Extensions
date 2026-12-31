namespace Epiforge.Extensions.Expressions.Observable.Query;

/// <summary>
/// What a consumer holds of a lookup, which is a list of groupings and a dictionary of them
/// </summary>
sealed class LookupHandle<TKey, T>(Groups<T, TKey> groups) :
    Handle<IObservableGrouping<TKey, T>>(groups),
    IObservableLookupQuery<TKey, T>
    where TKey : notnull
{
    EventHandler<NotifyDictionaryChangedEventArgs<object?, object?>>? boxedChanged;
    EventHandler<NotifyDictionaryChangedEventArgs<TKey, IObservableGrouping<TKey, T>>>? dictionaryChanged;
    EventHandler<NotifyDictionaryChangedEventArgs<object?, object?>>? newBoxedChanged;
    EventHandler<NotifyDictionaryChangedEventArgs<TKey, IObservableGrouping<TKey, T>>>? newDictionaryChanged;

    event EventHandler<NotifyDictionaryChangedEventArgs<object?, object?>>? INotifyDictionaryChanged.DictionaryChanged
    {
        add => Add(ref boxedChanged, ref newBoxedChanged, value);
        remove => Remove(ref boxedChanged, ref newBoxedChanged, value);
    }

    public event EventHandler<NotifyDictionaryChangedEventArgs<TKey, IObservableGrouping<TKey, T>>>? DictionaryChanged
    {
        add => Add(ref dictionaryChanged, ref newDictionaryChanged, value);
        remove => Remove(ref dictionaryChanged, ref newDictionaryChanged, value);
    }

    internal override bool IsHeard =>
        dictionaryChanged is not null || boxedChanged is not null || base.IsHeard;

    public IEnumerable<TKey> Keys =>
        Array.ConvertAll(Query.ToArray(), static grouping => grouping.Key);

    public IEnumerable<IObservableGrouping<TKey, T>> Values =>
        Query.ToArray();

    public IObservableGrouping<TKey, T> this[TKey key] =>
        groups.Ask(key);

    public override IDisposable? Another() =>
        Lend(() => new LookupHandle<TKey, T>(groups));

    public bool ContainsKey(TKey key) =>
        groups.TryGet(key, out _);

    public IReadOnlyList<KeyValuePair<TKey, IObservableGrouping<TKey, T>>> GetRange(IEnumerable<TKey> keys)
    {
        ArgumentNullException.ThrowIfNull(keys);
        return [.. keys.Select(key => new KeyValuePair<TKey, IObservableGrouping<TKey, T>>(key, this[key]))];
    }

    static KeyValuePair<TKey, IObservableGrouping<TKey, T>>[] Pairs(in Few<Link<IObservableGrouping<TKey, T>>> links)
    {
        var pairs = new KeyValuePair<TKey, IObservableGrouping<TKey, T>>[links.Count];
        for (var i = 0; i < pairs.Length; ++i)
            pairs[i] = new(links[i].Root.Element.Key, links[i].Root.Element);
        return pairs;
    }

    KeyValuePair<TKey, IObservableGrouping<TKey, T>>[] Pairs() =>
        Array.ConvertAll(Query.ToArray(), static grouping => new KeyValuePair<TKey, IObservableGrouping<TKey, T>>(grouping.Key, grouping));

    internal override void Tell(in Change<IObservableGrouping<TKey, T>> change, bool isCountChanged)
    {
        base.Tell(change, isCountChanged);
        if (IsDisposed || change.Action == NotifyCollectionChangedAction.Move)
            return;
        if (dictionaryChanged is { } handlers)
            Query.Observer.Call(handlers, this, ToEventArgs<TKey, IObservableGrouping<TKey, T>>(change, static pair => pair), static (handler, sender, e) => handler(sender, e));
        if (boxedChanged is { } boxedHandlers)
            Query.Observer.Call(boxedHandlers, this, ToEventArgs<object?, object?>(change, static pair => new(pair.Key, pair.Value)), static (handler, sender, e) => handler(sender, e));
    }

    static NotifyDictionaryChangedEventArgs<TToldKey, TToldValue> ToEventArgs<TToldKey, TToldValue>(in Change<IObservableGrouping<TKey, T>> change, Converter<KeyValuePair<TKey, IObservableGrouping<TKey, T>>, KeyValuePair<TToldKey, TToldValue>> convert) =>
        change.Action switch
        {
            NotifyCollectionChangedAction.Add => new(NotifyDictionaryChangedAction.Add, Array.ConvertAll(Pairs(change.New), convert)),
            NotifyCollectionChangedAction.Remove => new(NotifyDictionaryChangedAction.Remove, Array.ConvertAll(Pairs(change.Old), convert)),
            _ => new(NotifyDictionaryChangedAction.Reset)
        };

    public bool TryGetValue(TKey key, out IObservableGrouping<TKey, T> value) =>
        groups.TryGet(key, out value!);

    internal override void WelcomeNewcomers()
    {
        base.WelcomeNewcomers();
        boxedChanged += newBoxedChanged;
        dictionaryChanged += newDictionaryChanged;
        (newBoxedChanged, newDictionaryChanged) = (null, null);
    }

    ICollection<TKey> IDictionary<TKey, IObservableGrouping<TKey, T>>.Keys =>
        Array.ConvertAll(Query.ToArray(), static grouping => grouping.Key);

    ICollection<IObservableGrouping<TKey, T>> IDictionary<TKey, IObservableGrouping<TKey, T>>.Values =>
        Query.ToArray();

    bool ICollection<KeyValuePair<TKey, IObservableGrouping<TKey, T>>>.IsReadOnly =>
        true;

    IObservableGrouping<TKey, T> IDictionary<TKey, IObservableGrouping<TKey, T>>.this[TKey key]
    {
        get => this[key];
        set => throw new NotSupportedException();
    }

    void IDictionary<TKey, IObservableGrouping<TKey, T>>.Add(TKey key, IObservableGrouping<TKey, T> value) =>
        throw new NotSupportedException();

    void ICollection<KeyValuePair<TKey, IObservableGrouping<TKey, T>>>.Add(KeyValuePair<TKey, IObservableGrouping<TKey, T>> item) =>
        throw new NotSupportedException();

    void ICollection<KeyValuePair<TKey, IObservableGrouping<TKey, T>>>.Clear() =>
        throw new NotSupportedException();

    bool ICollection<KeyValuePair<TKey, IObservableGrouping<TKey, T>>>.Contains(KeyValuePair<TKey, IObservableGrouping<TKey, T>> item) =>
        groups.TryGet(item.Key, out var grouping) && grouping == item.Value;

    void ICollection<KeyValuePair<TKey, IObservableGrouping<TKey, T>>>.CopyTo(KeyValuePair<TKey, IObservableGrouping<TKey, T>>[] array, int arrayIndex) =>
        Pairs().CopyTo(array, arrayIndex);

    IEnumerator<KeyValuePair<TKey, IObservableGrouping<TKey, T>>> IEnumerable<KeyValuePair<TKey, IObservableGrouping<TKey, T>>>.GetEnumerator() =>
        ((IEnumerable<KeyValuePair<TKey, IObservableGrouping<TKey, T>>>)Pairs()).GetEnumerator();

    bool IDictionary<TKey, IObservableGrouping<TKey, T>>.Remove(TKey key) =>
        throw new NotSupportedException();

    bool ICollection<KeyValuePair<TKey, IObservableGrouping<TKey, T>>>.Remove(KeyValuePair<TKey, IObservableGrouping<TKey, T>> item) =>
        throw new NotSupportedException();
}
