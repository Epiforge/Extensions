namespace Epiforge.Extensions.Expressions.Observable.Query;

sealed class ObservableDictionaryQueryReadOnlyDictionary<TKey, TValue>(CollectionObserver collectionObserver, IReadOnlyDictionary<TKey, TValue> readOnlyDictionary) :
    ObservableDictionaryQuery<TKey, TValue>(collectionObserver)
    where TKey : notnull
{
    /// <summary>
    /// Whether the dictionary changed as it was being read for the first time
    /// </summary>
    sealed class TakingUp
    {
        internal bool IsToBeReadAgain;
    }

    static readonly bool isValueType = typeof(TValue).IsValueType;

    Dictionary<TKey, TValue>? copy;
    bool dictionaryChangedSubscribed;
    bool boxedDictionaryChangedSubscribed;
    bool collectionChangedSubscribed;
    /// <summary>
    /// Whether a change the dictionary announced was not made to the copy, reading the change or the dictionary having thrown, so that all of the dictionary is to be read for the next
    /// </summary>
    volatile bool isBehind;
    bool propertyChangingSubscribed;
    bool propertyChangedSubscribed;
    /// <summary>
    /// What a thread holds to note that the dictionary changed as it was being read for the first time, and the thread reading it to see whether one did, or a null reference once it has been read
    /// </summary>
    TakingUp? takingUp = new();
    internal readonly IReadOnlyDictionary<TKey, TValue> ReadOnlyDictionary = readOnlyDictionary;

    public override TValue this[TKey key] =>
        copy is { } kept ? kept[key] : ReadOnlyDictionary[key];

    private protected override bool AnnouncesCount =>
        copy is not null;

    private protected override int CurrentCount =>
        copy?.Count ?? ReadOnlyDictionary.Count;

    internal override IEqualityComparer<TKey> KeyComparer =>
        ReadOnlyDictionary switch
        {
            IHashKeys<TKey> hashKeys => hashKeys.Comparer,
            Dictionary<TKey, TValue> dictionary => dictionary.Comparer,
            ConcurrentDictionary<TKey, TValue> concurrentDictionary => concurrentDictionary.Comparer,
            ImmutableDictionary<TKey, TValue> immutableDictionary => immutableDictionary.KeyComparer,
#if IS_NET_8_0_OR_GREATER
            FrozenDictionary<TKey, TValue> frozenDictionary => frozenDictionary.Comparer,
#endif
            SortedDictionary<TKey, TValue> sortedDictionary => OrderedKeyEquality<TKey>.For(sortedDictionary.Comparer),
            SortedList<TKey, TValue> sortedList => OrderedKeyEquality<TKey>.For(sortedList.Comparer),
            ImmutableSortedDictionary<TKey, TValue> immutableSortedDictionary => OrderedKeyEquality<TKey>.For(immutableSortedDictionary.KeyComparer),
            ObservableSortedDictionary<TKey, TValue> observableSortedDictionary => OrderedKeyEquality<TKey>.For(observableSortedDictionary.Comparer),
            _ => EqualityComparer<TKey>.Default
        };

    public override IEnumerable<TKey> Keys =>
        copy is { } kept ? kept.Keys : ReadOnlyDictionary.Keys;

    public override IEnumerable<TValue> Values =>
        copy is { } kept ? kept.Values : ReadOnlyDictionary.Values;

    void CollectionChangedNotifierCollectionChangedWithinCall(object? sender, NotifyCollectionChangedEventArgs e)
    {
        try
        {
            FollowCollectionChange(e);
        }
        catch (ThreadInterruptedException ex) when (OweBehind(ex))
        {
        }
    }

    void CollectionChangedNotifierCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        using var call = OwedInterrupts.ThrowFree(this, "a change of its source");
        CollectionChangedNotifierCollectionChangedWithinCall(sender, e);
        call.Done();
    }

    void FollowCollectionChange(NotifyCollectionChangedEventArgs e)
    {
        if (IsHeardEarly())
            return;
        if (isBehind || e.Action is NotifyCollectionChangedAction.Reset || (e.NewItems is null && e.OldItems is null))
        {
            Reconcile();
            return;
        }
        var isMade = false;
        try
        {
            if (KeysNamed(e) is { } keys)
                Reconcile(keys, ref isMade);
            else
                Reconcile();
        }
        catch (Exception ex) when (FallsBehind(isMade, ex))
        {
            Reconcile();
            throw;
        }
    }

    /// <summary>
    /// Notes, where a change the dictionary announced was yet to be made to the copy as an exception was thrown, that all of the dictionary is to be read for the next, whatever was being read of the change or of the dictionary, yielding whether it is to be read at once, which it is unless the exception is an interrupt, for which it is owed
    /// </summary>
    bool FallsBehind(bool isMade, Exception exception)
    {
        if (isMade)
            return false;
        isBehind = true;
        return OwedInterrupts.IsFault(exception);
    }

    /// <summary>
    /// Owes the thread the interrupt which cut short following a change of the dictionary, leaving the copy behind, so that all of the dictionary is read as its next change is announced, on the thread announcing it, which may read it then; only a dictionary of this library, which is read under its own locks, is read again sooner, when the engine is next used
    /// </summary>
    /// <remarks>
    /// Any other thread may be using the engine while the dictionary's owner changes it, and reading a dictionary of the consumer's then could read it torn; until the dictionary next changes, the query holds what it held before the change it missed
    /// </remarks>
    bool OweBehind(Exception exception)
    {
        if (ReadOnlyDictionary is IObservableQuery)
            return OweAgain(exception, Reconcile);
        if (!OwedInterrupts.Owe(exception))
            return false;
        isBehind = true;
        return true;
    }

    /// <summary>
    /// Yields the keys a change the dictionary announced as a collection does names, or nothing where it names something which is none of the dictionary's pairs
    /// </summary>
    static List<TKey>? KeysNamed(NotifyCollectionChangedEventArgs e)
    {
        var keys = new List<TKey>();
        foreach (var items in new[] { e.OldItems, e.NewItems })
            if (items is not null)
                foreach (var item in items)
                    if (item is KeyValuePair<TKey, TValue> keyValuePair)
                        keys.Add(keyValuePair.Key);
                    else
                        return null;
        return keys;
    }

    public override bool Contains(KeyValuePair<TKey, TValue> item) =>
        copy is { } kept ? ((ICollection<KeyValuePair<TKey, TValue>>)kept).Contains(item) : ReadOnlyDictionary.Contains(item);

    public override bool ContainsKey(TKey key) =>
        copy is { } kept ? kept.ContainsKey(key) : ReadOnlyDictionary.ContainsKey(key);

    public override void CopyTo(KeyValuePair<TKey, TValue>[] array, int arrayIndex)
    {
        if (copy is { } kept)
            ((ICollection<KeyValuePair<TKey, TValue>>)kept).CopyTo(array, arrayIndex);
        else if (ReadOnlyDictionary is ICollection<KeyValuePair<TKey, TValue>> collection)
            collection.CopyTo(array, arrayIndex);
        else
            throw new NotSupportedException();
    }

    void DictionaryChangedNotifierDictionaryChangedWithinCall(object? sender, NotifyDictionaryChangedEventArgs<TKey, TValue> e)
    {
        try
        {
            FollowDictionaryChange(e);
        }
        catch (ThreadInterruptedException ex) when (OweBehind(ex))
        {
        }
    }

    void DictionaryChangedNotifierDictionaryChanged(object? sender, NotifyDictionaryChangedEventArgs<TKey, TValue> e)
    {
        using var call = OwedInterrupts.ThrowFree(this, "a change of its source");
        DictionaryChangedNotifierDictionaryChangedWithinCall(sender, e);
        call.Done();
    }

    void FollowDictionaryChange(NotifyDictionaryChangedEventArgs<TKey, TValue> e)
    {
        if (IsHeardEarly())
            return;
        if (isBehind || e.Action is NotifyDictionaryChangedAction.Reset)
        {
            Reconcile();
            return;
        }
        var isMade = false;
        try
        {
            if (Follow(e, ref isMade))
                return;
            var keys = new List<TKey>(e.OldItems.Count + e.NewItems.Count);
            foreach (var keyValuePair in e.OldItems)
                keys.Add(keyValuePair.Key);
            foreach (var keyValuePair in e.NewItems)
                keys.Add(keyValuePair.Key);
            Reconcile(keys, ref isMade);
        }
        catch (Exception ex) when (FallsBehind(isMade, ex))
        {
            Reconcile();
            throw;
        }
    }

    void DictionaryChangedNotifierDictionaryChangedBoxedWithinCall(object? sender, NotifyDictionaryChangedEventArgs<object?, object?> e)
    {
        try
        {
            FollowBoxedChange(e);
        }
        catch (ThreadInterruptedException ex) when (OweBehind(ex))
        {
        }
    }

    void DictionaryChangedNotifierDictionaryChangedBoxed(object? sender, NotifyDictionaryChangedEventArgs<object?, object?> e)
    {
        using var call = OwedInterrupts.ThrowFree(this, "a change of its source");
        DictionaryChangedNotifierDictionaryChangedBoxedWithinCall(sender, e);
        call.Done();
    }

    void FollowBoxedChange(NotifyDictionaryChangedEventArgs<object?, object?> e)
    {
        if (IsHeardEarly())
            return;
        if (isBehind || e.Action is NotifyDictionaryChangedAction.Reset)
        {
            Reconcile();
            return;
        }
        var isMade = false;
        try
        {
            var keys = new List<TKey>(e.OldItems.Count + e.NewItems.Count);
            foreach (var keyValuePair in e.OldItems)
                keys.Add((TKey)keyValuePair.Key!);
            foreach (var keyValuePair in e.NewItems)
                keys.Add((TKey)keyValuePair.Key!);
            Reconcile(keys, ref isMade);
        }
        catch (Exception ex) when (FallsBehind(isMade, ex))
        {
            Reconcile();
            throw;
        }
    }

    protected override bool Dispose(bool disposing)
    {
        if (disposing)
        {
            var removedFromCache = collectionObserver.QueryDisposed(this);
            if (removedFromCache)
            {
                ExceptionDispatchInfo? thrown = null;
                LetGoOfSource(ref thrown);
                thrown?.Throw();
            }
            return removedFromCache;
        }
        return true;
    }

    /// <summary>
    /// Applies a change naming one key to the copy and announces it as the dictionary did, provided the dictionary and the copy agree that it is the change still outstanding for that key, which they do whenever notifications arrive in the order of the changes they describe
    /// </summary>
    /// <returns><c>true</c> if the change was applied; otherwise, <c>false</c>, and the key must be reconciled instead</returns>
    bool Follow(NotifyDictionaryChangedEventArgs<TKey, TValue> e, ref bool isMade)
    {
        using var changeHold = HoldOwnChanges();
        var kept = copy!;
        switch (e.Action)
        {
            case NotifyDictionaryChangedAction.Add when e.NewItems.Count is 1 && e.OldItems.Count is 0:
                {
                    var (key, value) = e.NewItems[0];
                    if (kept.ContainsKey(key) || !ReadOnlyDictionary.TryGetValue(key, out var present) || !IsSame(present, value))
                        return false;
                    kept.Add(key, value);
                    break;
                }
            case NotifyDictionaryChangedAction.Remove when e.OldItems.Count is 1 && e.NewItems.Count is 0:
                {
                    var (key, value) = e.OldItems[0];
                    if (ReadOnlyDictionary.TryGetValue(key, out _) || !kept.TryGetValue(key, out var keptValue) || !IsSame(keptValue, value))
                        return false;
                    kept.Remove(key);
                    break;
                }
            case NotifyDictionaryChangedAction.Replace when e.NewItems.Count is 1 && e.OldItems.Count is 1:
                {
                    var (key, value) = e.NewItems[0];
                    var (oldKey, oldValue) = e.OldItems[0];
                    if (!KeyComparer.Equals(key, oldKey) || IsSame(value, oldValue) || !ReadOnlyDictionary.TryGetValue(key, out var present) || !IsSame(present, value) || !kept.TryGetValue(key, out var keptValue) || !IsSame(keptValue, oldValue))
                        return false;
                    kept[key] = value;
                    break;
                }
            default:
                return false;
        }
        isMade = true;
        OnChanged(e);
        return true;
    }

    public override IEnumerator<KeyValuePair<TKey, TValue>> GetEnumerator() =>
        copy is { } kept ? ((IEnumerable<KeyValuePair<TKey, TValue>>)kept).GetEnumerator() : ReadOnlyDictionary.GetEnumerator();

    public override IReadOnlyList<KeyValuePair<TKey, TValue>> GetRange(IEnumerable<TKey> keys)
    {
        if (copy is { } kept)
        {
            var range = new List<KeyValuePair<TKey, TValue>>();
            foreach (var key in keys)
                if (kept.TryGetValue(key, out var value))
                    range.Add(new KeyValuePair<TKey, TValue>(key, value));
            return range.AsReadOnly();
        }
        if (ReadOnlyDictionary is IReadOnlyRangeDictionary<TKey, TValue> rangeDictionary)
            return rangeDictionary.GetRange(keys);
        else
            throw new NotSupportedException();
    }

    static bool IsSame(TValue value, TValue otherValue) =>
        isValueType ? EqualityComparer<TValue>.Default.Equals(value, otherValue) : ReferenceEquals(value, otherValue);

    protected override void OnInitialization()
    {
        try
        {
            if (ReadOnlyDictionary is INotifyDictionaryChanged<TKey, TValue> dictionaryChangedNotifier)
            {
                Subscribe(ReadOnlyDictionary, () =>
                {
                    dictionaryChangedNotifier.DictionaryChanged += DictionaryChangedNotifierDictionaryChanged;
                    dictionaryChangedSubscribed = true;
                });
                Take();
            }
            else if (ReadOnlyDictionary is INotifyDictionaryChanged dictionaryChangedNotifierBoxed)
            {
                Subscribe(ReadOnlyDictionary, () =>
                {
                    dictionaryChangedNotifierBoxed.DictionaryChanged += DictionaryChangedNotifierDictionaryChangedBoxed;
                    boxedDictionaryChangedSubscribed = true;
                });
                Take();
            }
            else if (ReadOnlyDictionary is INotifyCollectionChanged collectionChangedNotifier)
            {
                Subscribe(ReadOnlyDictionary, () =>
                {
                    collectionChangedNotifier.CollectionChanged += CollectionChangedNotifierCollectionChanged;
                    collectionChangedSubscribed = true;
                });
                Take();
            }
            else
            {
                if (ReadOnlyDictionary is INotifyPropertyChanging propertyChangingNotifier)
                    Subscribe(ReadOnlyDictionary, () =>
                    {
                        propertyChangingNotifier.PropertyChanging += PropertyChangingNotifierPropertyChanging;
                        propertyChangingSubscribed = true;
                    });
                if (ReadOnlyDictionary is INotifyPropertyChanged propertyChangedNotifier)
                    Subscribe(ReadOnlyDictionary, () =>
                    {
                        propertyChangedNotifier.PropertyChanged += PropertyChangedNotifierPropertyChanged;
                        propertyChangedSubscribed = true;
                    });
            }
        }
        catch
        {
            ExceptionDispatchInfo? thrown = null;
            LetGoOfSource(ref thrown);
            if (thrown is not null)
                Report(thrown.SourceException, ObserverFaultKind.LibraryDefect);
            throw;
        }
    }

    /// <summary>
    /// Lets go of the handlers this query subscribed to its source's events, past what any of the source's accessors throws
    /// </summary>
    void LetGoOfSource(ref ExceptionDispatchInfo? thrown)
    {
        if (dictionaryChangedSubscribed && ReadOnlyDictionary is INotifyDictionaryChanged<TKey, TValue> dictionaryChangedNotifier)
            LetGoOf(ReadOnlyDictionary, () => dictionaryChangedNotifier.DictionaryChanged -= DictionaryChangedNotifierDictionaryChanged, ref thrown);
        if (boxedDictionaryChangedSubscribed && ReadOnlyDictionary is INotifyDictionaryChanged dictionaryChangedNotifierBoxed)
            LetGoOf(ReadOnlyDictionary, () => dictionaryChangedNotifierBoxed.DictionaryChanged -= DictionaryChangedNotifierDictionaryChangedBoxed, ref thrown);
        if (collectionChangedSubscribed && ReadOnlyDictionary is INotifyCollectionChanged collectionChangedNotifier)
            LetGoOf(ReadOnlyDictionary, () => collectionChangedNotifier.CollectionChanged -= CollectionChangedNotifierCollectionChanged, ref thrown);
        if (propertyChangingSubscribed && ReadOnlyDictionary is INotifyPropertyChanging propertyChangingNotifier)
            LetGoOf(ReadOnlyDictionary, () => propertyChangingNotifier.PropertyChanging -= PropertyChangingNotifierPropertyChanging, ref thrown);
        if (propertyChangedSubscribed && ReadOnlyDictionary is INotifyPropertyChanged propertyChangedNotifier)
            LetGoOf(ReadOnlyDictionary, () => propertyChangedNotifier.PropertyChanged -= PropertyChangedNotifierPropertyChanged, ref thrown);
    }

    /// <summary>
    /// Determines whether the dictionary changed before it had been read for the first time, in which case it is read again
    /// </summary>
    bool IsHeardEarly()
    {
        if (Volatile.Read(ref takingUp) is not { } taking)
            return false;
        using (ObservedLock.Enter(taking, this, LockKind.Access))
        {
            if (takingUp is null)
                return false;
            taking.IsToBeReadAgain = true;
            return true;
        }
    }

    /// <summary>
    /// Reads the dictionary for the first time, once its changes are heard, and again for as long as one is heard meanwhile
    /// </summary>
    /// <remarks>
    /// The change lock of the query is not held, since a thread changing a dictionary of the consumer's may hold a lock of its own as it waits for that one, and reading the dictionary may need that lock. A change which what was read holds already is found to be no change once it is compared with the dictionary
    /// </remarks>
    void Take()
    {
        ObservableQuerySeams.TakingUp?.Invoke(ReadOnlyDictionary);
        var taking = takingUp!;
        while (true)
        {
            var read = new Dictionary<TKey, TValue>(ReadOnlyDictionary, KeyComparer);
            ObservableQuerySeams.Read?.Invoke(ReadOnlyDictionary);
            using (ObservedLock.Enter(taking, this, LockKind.Access))
            {
                if (!taking.IsToBeReadAgain)
                {
                    copy = read;
                    Volatile.Write(ref takingUp, null);
                    return;
                }
                taking.IsToBeReadAgain = false;
            }
        }
    }

    void PropertyChangedNotifierPropertyChangedWithinCall(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(IReadOnlyDictionary<,>.Count))
        {
            using var changeHold = HoldOwnChanges();
            OnPropertyChanged(e);
        }
    }

    void PropertyChangedNotifierPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        using var call = OwedInterrupts.ThrowFree(this, "a change of its source");
        try
        {
            PropertyChangedNotifierPropertyChangedWithinCall(sender, e);
        }
        catch (ThreadInterruptedException ex) when (OwedInterrupts.Owe(ex))
        {
        }
        call.Done();
    }

    void PropertyChangingNotifierPropertyChangingWithinCall(object? sender, PropertyChangingEventArgs e)
    {
        if (e.PropertyName == nameof(IReadOnlyDictionary<,>.Count))
        {
            using var changeHold = HoldOwnChanges();
            OnPropertyChanging(e);
        }
    }

    void PropertyChangingNotifierPropertyChanging(object? sender, PropertyChangingEventArgs e)
    {
        using var call = OwedInterrupts.ThrowFree(this, "a change of its source");
        try
        {
            PropertyChangingNotifierPropertyChangingWithinCall(sender, e);
        }
        catch (ThreadInterruptedException ex) when (OwedInterrupts.Owe(ex))
        {
        }
        call.Done();
    }

    /// <summary>
    /// Brings the copy into agreement with the dictionary for each key a change named, reading each from the dictionary rather than from the change, so that changes announced out of the order they were made still leave the copy agreeing with the dictionary
    /// </summary>
    void Reconcile(List<TKey> keys, ref bool isMade)
    {
        using var changeHold = HoldOwnChanges();
        var kept = copy!;
        List<KeyValuePair<TKey, TValue>>? added = null, removed = null, replacements = null, replaced = null;
        HashSet<TKey>? seen = keys.Count > 1 ? new(KeyComparer) : null;
        foreach (var key in keys)
        {
            if (seen is not null && !seen.Add(key))
                continue;
            var isPresent = ReadOnlyDictionary.TryGetValue(key, out var value);
            var wasPresent = kept.TryGetValue(key, out var keptValue);
            if (isPresent && !wasPresent)
                (added ??= []).Add(new(key, value!));
            else if (isPresent && !IsSame(value!, keptValue!))
            {
                (replacements ??= []).Add(new(key, value!));
                (replaced ??= []).Add(new(key, keptValue!));
            }
            else if (!isPresent && wasPresent)
                (removed ??= []).Add(new(key, keptValue!));
        }
        isMade = true;
        if (removed is not null)
        {
            foreach (var keyValuePair in removed)
                kept.Remove(keyValuePair.Key);
            OnChanged(new NotifyDictionaryChangedEventArgs<TKey, TValue>(NotifyDictionaryChangedAction.Remove, removed));
        }
        if (replacements is not null)
        {
            foreach (var keyValuePair in replacements)
                kept[keyValuePair.Key] = keyValuePair.Value;
            OnChanged(new NotifyDictionaryChangedEventArgs<TKey, TValue>(NotifyDictionaryChangedAction.Replace, replacements, replaced));
        }
        if (added is not null)
        {
            foreach (var keyValuePair in added)
                kept.Add(keyValuePair.Key, keyValuePair.Value);
            OnChanged(new NotifyDictionaryChangedEventArgs<TKey, TValue>(NotifyDictionaryChangedAction.Add, added));
        }
    }

    void Reconcile()
    {
        using var changeHold = HoldOwnChanges();
        isBehind = true;
        copy = new Dictionary<TKey, TValue>(ReadOnlyDictionary, KeyComparer);
        isBehind = false;
        OnChanged(new NotifyDictionaryChangedEventArgs<TKey, TValue>(NotifyDictionaryChangedAction.Reset));
    }

    public override string ToString() =>
        $"read-only dictionary of {typeof(TKey).FullName}/{typeof(TValue).FullName} key/value pairs (hash code {ReadOnlyDictionary.GetHashCode()})";

    public override bool TryGetValue(TKey key, out TValue value) =>
        copy is { } kept ? kept.TryGetValue(key, out value!) : ReadOnlyDictionary.TryGetValue(key, out value!);
}
