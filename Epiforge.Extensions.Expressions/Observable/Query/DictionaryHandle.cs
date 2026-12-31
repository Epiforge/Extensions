namespace Epiforge.Extensions.Expressions.Observable.Query;

/// <summary>
/// What a consumer holds of a query which yields a dictionary
/// </summary>
sealed class DictionaryHandle<TKey, TValue> :
    Hold<KeyValuePair<TKey, TValue>>,
    ILent,
    IObservableDictionaryQuery<TKey, TValue>
    where TKey : notnull
{
    DictionaryHandle(Query<KeyValuePair<TKey, TValue>> query, IIndex<TKey, KeyValuePair<TKey, TValue>> index) :
        base(query)
    {
        Alike.Know<TKey, TValue>();
        this.index = index;
    }

    static readonly PropertyChangedEventArgs countChanged = new(nameof(Count));
    static readonly PropertyChangingEventArgs countChanging = new(nameof(Count));
    static readonly PropertyChangedEventArgs faultChanged = new(nameof(OperationFault));
    static readonly PropertyChangedEventArgs indexerChanged = new("Item[]");
    static readonly PropertyChangingEventArgs faultChanging = new(nameof(OperationFault));

    EventHandler<NotifyDictionaryChangedEventArgs<object?, object?>>? boxedChanged;
    NotifyCollectionChangedEventHandler? collectionChanged;
    EventHandler<NotifyDictionaryChangedEventArgs<TKey, TValue>>? dictionaryChanged;
    readonly IIndex<TKey, KeyValuePair<TKey, TValue>> index;
    EventHandler<NotifyDictionaryChangedEventArgs<object?, object?>>? newBoxedChanged;
    NotifyCollectionChangedEventHandler? newCollectionChanged;
    EventHandler<NotifyDictionaryChangedEventArgs<TKey, TValue>>? newDictionaryChanged;

    internal override void AddFollowersTo(Followers followers)
    {
        base.AddFollowersTo(followers);
        foreach (var handlers in (ReadOnlySpan<Delegate?>)[collectionChanged, newCollectionChanged, dictionaryChanged, newDictionaryChanged, boxedChanged, newBoxedChanged])
            followers.AddOf(handlers);
    }

    public event NotifyCollectionChangedEventHandler? CollectionChanged
    {
        add => Add(ref collectionChanged, ref newCollectionChanged, value);
        remove => Remove(ref collectionChanged, ref newCollectionChanged, value);
    }

    event EventHandler<NotifyDictionaryChangedEventArgs<object?, object?>>? INotifyDictionaryChanged.DictionaryChanged
    {
        add => Add(ref boxedChanged, ref newBoxedChanged, value);
        remove => Remove(ref boxedChanged, ref newBoxedChanged, value);
    }

    public event EventHandler<NotifyDictionaryChangedEventArgs<TKey, TValue>>? DictionaryChanged
    {
        add => Add(ref dictionaryChanged, ref newDictionaryChanged, value);
        remove => Remove(ref dictionaryChanged, ref newDictionaryChanged, value);
    }

    public int Count =>
        Query.Count;

    internal override bool IsHeard =>
        collectionChanged is not null || dictionaryChanged is not null || boxedChanged is not null || base.IsHeard;

    public IEnumerable<TKey> Keys =>
        Array.ConvertAll(Query.ToArray(), static pair => pair.Key);

    public Exception? OperationFault =>
        Query.Fault;

    public TValue this[TKey key] =>
        TryGetValue(key, out var value) ? value : throw new KeyNotFoundException($"The given key '{key}' was not present in the dictionary");

    IEqualityComparer<TKey> IObservableDictionaryQuery<TKey, TValue>.KeyComparer =>
        index.Comparer ?? EqualityComparer<TKey>.Default;

    IComparer<TKey>? IObservableDictionaryQuery<TKey, TValue>.KeyOrder =>
        index.Order;

    Query<KeyValuePair<TKey, TValue>> Usable =>
        IsDisposed ? throw new ObjectDisposedException(nameof(IObservableDictionaryQuery<TKey, TValue>)) : Query;

    public IEnumerable<TValue> Values =>
        Array.ConvertAll(Query.ToArray(), static pair => pair.Value);

    /// <summary>
    /// Yields another handle of the same query
    /// </summary>
    internal DictionaryHandle<TKey, TValue> Another() =>
        For(Usable, index);

    IDisposable? ILent.Another() =>
        Lend(() => new DictionaryHandle<TKey, TValue>(Query, index));

    public bool ContainsKey(TKey key) =>
        index.Find(key) is not null;

    internal static DictionaryHandle<TKey, TValue> For(Query<KeyValuePair<TKey, TValue>> query, IIndex<TKey, KeyValuePair<TKey, TValue>> index) =>
        query.Hand(new DictionaryHandle<TKey, TValue>(query, index));

    public IReadOnlyList<KeyValuePair<TKey, TValue>> GetRange(IEnumerable<TKey> keys)
    {
        ArgumentNullException.ThrowIfNull(keys);
        return [.. keys.Select(key => new KeyValuePair<TKey, TValue>(key, this[key]))];
    }

    IObservableCollectionQuery<KeyValuePair<TKey, TValue>> IObservableDictionaryQuery<TKey, TValue>.ObservePairs() =>
        Handle<KeyValuePair<TKey, TValue>>.For(Usable);

    public IObservableDictionaryQuery<TResultKey, TResultValue> ObserveSelect<TResultKey, TResultValue>(Expression<Func<TKey, TValue, TResultKey>> keySelector, Expression<Func<TKey, TValue, TResultValue>> valueSelector)
        where TResultKey : notnull =>
        Select(keySelector, valueSelector, null);

    public IObservableDictionaryQuery<TResultKey, TResultValue> ObserveSelect<TResultKey, TResultValue>(Expression<Func<TKey, TValue, TResultKey>> keySelector, Expression<Func<TKey, TValue, TResultValue>> valueSelector, IEqualityComparer<TResultKey> equalityComparer)
        where TResultKey : notnull
    {
        ArgumentNullException.ThrowIfNull(equalityComparer);
        return Select(keySelector, valueSelector, equalityComparer);
    }

    public IObservableCollectionQuery<TValue> ObserveToCollection()
    {
        var over = Usable;
        return Handle<TValue>.ForUsed(over.Observer.Twins.One(new(over, typeof(Projection<KeyValuePair<TKey, TValue>, TValue>), "values", null, []), () =>
        {
            var values = new Projection<KeyValuePair<TKey, TValue>, TValue>(over, new(Plan<KeyValuePair<TKey, TValue>>.Deaf, static (pair, _, _) => pair.Value));
            values.Start();
            values.TryUse();
            return values;
        }));
    }

    public IObservableCollectionQuery<TElement> ObserveToCollection<TElement>(Expression<Func<TKey, TValue, TElement>> selector)
    {
        ArgumentNullException.ThrowIfNull(selector);
        var ofPair = Query.Observer.Plans.Optimized(Forwards.OverPair(selector));
        var elements = new Projection<KeyValuePair<TKey, TValue>, TElement>(Usable, Query.Observer.Plans.Read<KeyValuePair<TKey, TValue>, TElement>(ofPair.Parameters[0], ofPair.Body));
        elements.Start();
        return Handle<TElement>.For(elements);
    }

    public IObservableScalarQuery<TValue> ObserveValueFor(TKey key) =>
        ValueFor(key, false);

    public IObservableScalarQuery<TValue?> ObserveValueForOrDefault(TKey key) =>
        ValueFor(key, true)!;

    public IObservableDictionaryQuery<TKey, TValue> ObserveWhere(Expression<Func<TKey, TValue, bool>> predicate)
    {
        var those = (Filter<KeyValuePair<TKey, TValue>>)Handle<KeyValuePair<TKey, TValue>>.Those(Usable, Forwards.OverPair(predicate));
        try
        {
            return For(those, new FilteredIndex<TKey, TValue>(index, those));
        }
        finally
        {
            those.LetGo();
        }
    }

    DictionaryHandle<TResultKey, TResultValue> Select<TResultKey, TResultValue>(Expression<Func<TKey, TValue, TResultKey>> keySelector, Expression<Func<TKey, TValue, TResultValue>> valueSelector, IEqualityComparer<TResultKey>? comparer)
        where TResultKey : notnull
    {
        ArgumentNullException.ThrowIfNull(keySelector);
        ArgumentNullException.ThrowIfNull(valueSelector);
        return Pairs.Of(Usable, Forwards.OverPair(keySelector), Forwards.OverPair(valueSelector), comparer);
    }

    /// <summary>
    /// Hands out the same dictionary in place of this handle, which goes by an order of its keys
    /// </summary>
    internal DictionaryHandle<TKey, TValue> SortedBy(IComparer<TKey> order)
    {
        try
        {
            return For(Usable, new SortedIndex<TKey, TValue>(index, Query, order));
        }
        finally
        {
            Dispose();
        }
    }

    internal override void Tell(in Change<KeyValuePair<TKey, TValue>> change, bool isCountChanged)
    {
        if (change.Action == NotifyCollectionChangedAction.Move)
        {
            RaiseReordered();
            return;
        }
        if (isCountChanged)
            Raise(countChanged);
        Raise(indexerChanged);
        if (!IsDisposed && collectionChanged is { } handlers)
            Query.Observer.Call(handlers, this, ToCollectionEventArgs(change), static (handler, sender, e) => handler(sender, e));
        if (!IsDisposed && dictionaryChanged is { } dictionaryHandlers)
            Query.Observer.Call(dictionaryHandlers, this, ToEventArgs<TKey, TValue>(change, static pair => pair), static (handler, sender, e) => handler(sender, e));
        if (!IsDisposed && boxedChanged is { } boxedHandlers)
            Query.Observer.Call(boxedHandlers, this, ToEventArgs<object?, object?>(change, static pair => new(pair.Key, pair.Value)), static (handler, sender, e) => handler(sender, e));
    }

    internal override void TellChanging() =>
        Raise(countChanging);

    internal override void TellFaultChanged() =>
        Raise(faultChanged);

    internal override void TellFaultChanging() =>
        Raise(faultChanging);

    static KeyValuePair<TToldKey, TToldValue>[] Told<TToldKey, TToldValue>(in Few<Link<KeyValuePair<TKey, TValue>>> links, Converter<KeyValuePair<TKey, TValue>, KeyValuePair<TToldKey, TToldValue>> convert)
    {
        var told = new KeyValuePair<TToldKey, TToldValue>[links.Count];
        for (var i = 0; i < told.Length; ++i)
            told[i] = convert(links[i].Root.Element);
        return told;
    }

    /// <summary>
    /// Says what changed but not where, since a dictionary has no places
    /// </summary>
    static NotifyCollectionChangedEventArgs ToCollectionEventArgs(in Change<KeyValuePair<TKey, TValue>> change) =>
        change.Action switch
        {
            NotifyCollectionChangedAction.Add => new(change.Action, Told(change.New, static pair => pair)),
            NotifyCollectionChangedAction.Remove => new(change.Action, Told(change.Old, static pair => pair)),
            NotifyCollectionChangedAction.Replace => new(change.Action, Told(change.New, static pair => pair), Told(change.Old, static pair => pair)),
            _ => new(NotifyCollectionChangedAction.Reset)
        };

    static NotifyDictionaryChangedEventArgs<TToldKey, TToldValue> ToEventArgs<TToldKey, TToldValue>(in Change<KeyValuePair<TKey, TValue>> change, Converter<KeyValuePair<TKey, TValue>, KeyValuePair<TToldKey, TToldValue>> convert) =>
        change.Action switch
        {
            NotifyCollectionChangedAction.Add => new(NotifyDictionaryChangedAction.Add, Told(change.New, convert)),
            NotifyCollectionChangedAction.Remove => new(NotifyDictionaryChangedAction.Remove, Told(change.Old, convert)),
            NotifyCollectionChangedAction.Replace => new(NotifyDictionaryChangedAction.Replace, Told(change.New, convert), Told(change.Old, convert)),
            _ => new(NotifyDictionaryChangedAction.Reset)
        };

    public bool TryGetValue(TKey key, out TValue value)
    {
        var found = index.Find(key);
        value = found is null ? default! : found.Root.Element.Value;
        return found is not null;
    }

    ScalarHandle<TValue> ValueFor(TKey key, bool isDefaultFine)
    {
        ArgumentNullException.ThrowIfNull(key);
        var over = Usable;
        var likeness = !OfNet.Is(typeof(TKey)) ? null : new Likeness(over, typeof(ValueFor<TKey, TValue>), isDefaultFine, null, [key, index]);
        var value = likeness is null ? Make() : over.Observer.Twins.One(likeness, Make);
        try
        {
            return ScalarHandle<TValue>.For(value);
        }
        finally
        {
            value.LetGo();
        }

        Query<TValue> Make()
        {
            var value = new ValueFor<TKey, TValue>(over, index, key, isDefaultFine);
            value.Start();
            value.TryUse();
            return value;
        }
    }

    internal override void WelcomeNewcomers()
    {
        base.WelcomeNewcomers();
        boxedChanged += newBoxedChanged;
        collectionChanged += newCollectionChanged;
        dictionaryChanged += newDictionaryChanged;
        (newBoxedChanged, newCollectionChanged, newDictionaryChanged) = (null, null, null);
    }

    ICollection<TKey> IDictionary<TKey, TValue>.Keys =>
        Array.ConvertAll(Query.ToArray(), static pair => pair.Key);

    ICollection<TValue> IDictionary<TKey, TValue>.Values =>
        Array.ConvertAll(Query.ToArray(), static pair => pair.Value);

    bool ICollection<KeyValuePair<TKey, TValue>>.IsReadOnly =>
        true;

    TValue IDictionary<TKey, TValue>.this[TKey key]
    {
        get => this[key];
        set => throw new NotSupportedException();
    }

    void IDictionary<TKey, TValue>.Add(TKey key, TValue value) =>
        throw new NotSupportedException();

    void ICollection<KeyValuePair<TKey, TValue>>.Add(KeyValuePair<TKey, TValue> item) =>
        throw new NotSupportedException();

    void ICollection<KeyValuePair<TKey, TValue>>.Clear() =>
        throw new NotSupportedException();

    bool ICollection<KeyValuePair<TKey, TValue>>.Contains(KeyValuePair<TKey, TValue> item) =>
        index.Find(item.Key) is { } found && EqualityComparer<TValue>.Default.Equals(found.Root.Element.Value, item.Value);

    void ICollection<KeyValuePair<TKey, TValue>>.CopyTo(KeyValuePair<TKey, TValue>[] array, int arrayIndex) =>
        Query.ToArray().CopyTo(array, arrayIndex);

    bool IDictionary<TKey, TValue>.Remove(TKey key) =>
        throw new NotSupportedException();

    bool ICollection<KeyValuePair<TKey, TValue>>.Remove(KeyValuePair<TKey, TValue> item) =>
        throw new NotSupportedException();

    public IEnumerator<KeyValuePair<TKey, TValue>> GetEnumerator() =>
        ((IEnumerable<KeyValuePair<TKey, TValue>>)Query.ToArray()).GetEnumerator();

    IEnumerator IEnumerable.GetEnumerator() =>
        GetEnumerator();
}
