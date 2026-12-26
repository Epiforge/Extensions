namespace Epiforge.Extensions.Collections.ObjectModel;

/// <inheritdoc/>
public class ObservableRangeCollection<T> :
    ObservableCollection<T>,
    IObservableRangeCollection<T>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ObservableRangeCollection{T}"/>
    /// </summary>
    public ObservableRangeCollection() :
        base()
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="ObservableRangeCollection{T}"/>
    /// </summary>
    /// <param name="logger">The logger with which to trace library logic</param>
    public ObservableRangeCollection(ILogger logger) :
        this() =>
        this.logger = logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="ObservableRangeCollection{T}"/>
    /// </summary>
    /// <param name="raiseCollectionChangedEventsForIndividualElements">Whether to raise individual <see cref="INotifyCollectionChanged.CollectionChanged"/> events for each element operated upon by range methods</param>
    public ObservableRangeCollection(bool raiseCollectionChangedEventsForIndividualElements) :
        base() =>
        RaiseCollectionChangedEventsForIndividualElements = raiseCollectionChangedEventsForIndividualElements;

    /// <summary>
    /// Initializes a new instance of the <see cref="ObservableRangeCollection{T}"/>
    /// </summary>
    /// <param name="logger">The logger with which to trace library logic</param>
    /// <param name="raiseCollectionChangedEventsForIndividualElements">Whether to raise individual <see cref="INotifyCollectionChanged.CollectionChanged"/> events for each element operated upon by range methods</param>
    public ObservableRangeCollection(ILogger logger, bool raiseCollectionChangedEventsForIndividualElements) :
        this(raiseCollectionChangedEventsForIndividualElements) =>
        this.logger = logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="ObservableRangeCollection{T}"/> class that contains elements copied from the specified collection
    /// </summary>
    /// <param name="collection">The collection from which the elements are copied</param>
    public ObservableRangeCollection(IEnumerable<T> collection) :
        base(collection)
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="ObservableRangeCollection{T}"/> class that contains elements copied from the specified collection
    /// </summary>
    /// <param name="logger">The logger with which to trace library logic</param>
    /// <param name="collection">The collection from which the elements are copied</param>
    public ObservableRangeCollection(ILogger logger, IEnumerable<T> collection) :
        this(collection) =>
        this.logger = logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="ObservableRangeCollection{T}"/> class that contains elements copied from the specified collection
    /// </summary>
    /// <param name="collection">The collection from which the elements are copied</param>
    /// <param name="raiseCollectionChangedEventsForIndividualElements">Whether to raise individual <see cref="INotifyCollectionChanged.CollectionChanged"/> events for each element operated upon by range methods</param>
    public ObservableRangeCollection(IEnumerable<T> collection, bool raiseCollectionChangedEventsForIndividualElements) :
        base(collection) =>
        RaiseCollectionChangedEventsForIndividualElements = raiseCollectionChangedEventsForIndividualElements;

    /// <summary>
    /// Initializes a new instance of the <see cref="ObservableRangeCollection{T}"/> class that contains elements copied from the specified collection
    /// </summary>
    /// <param name="logger">The logger with which to trace library logic</param>
    /// <param name="collection">The collection from which the elements are copied</param>
    /// <param name="raiseCollectionChangedEventsForIndividualElements">Whether to raise individual <see cref="INotifyCollectionChanged.CollectionChanged"/> events for each element operated upon by range methods</param>
    public ObservableRangeCollection(ILogger logger, IEnumerable<T> collection, bool raiseCollectionChangedEventsForIndividualElements) :
        this(collection, raiseCollectionChangedEventsForIndividualElements) =>
        this.logger = logger;

    readonly ILogger? logger;

    /// <summary>
    /// Gets whether this <see cref="ObservableRangeCollection{T}"/> will raise individual <see cref="INotifyCollectionChanged.CollectionChanged"/> events for each element operated upon by range methods
    /// </summary>
    public bool RaiseCollectionChangedEventsForIndividualElements { get; }

    /// <summary>
    /// Gets the list holding the elements, which <see cref="ObservableCollection{T}"/> always constructs as a <see cref="List{T}"/>, so that a range is copied, shifted or removed in one pass rather than by shifting the rest of the list once for each element
    /// </summary>
    List<T> BackingList =>
        (List<T>)Items;

    /// <inheritdoc/>
    public void AddRange(IEnumerable<T> items) =>
        InsertRange(Items.Count, items);

    /// <inheritdoc/>
    public void AddRange(IList<T> items) =>
        AddRange((IEnumerable<T>)items);

    /// <summary>
    /// Copies a sequence, by enumerating it and nothing else, before this collection lets go of elements, since the sequence may read this collection, or a handler told of the elements let go of may change it
    /// </summary>
    static List<T> Copied(IEnumerable<T> items)
    {
        var copy = new List<T>();
        foreach (var item in items)
            copy.Add(item);
        return copy;
    }

    /// <inheritdoc/>
    public IReadOnlyList<T> GetAndRemoveAll(Func<T, bool> predicate)
    {
        ArgumentNullException.ThrowIfNull(predicate);
        var removed = new List<T>();
        RemoveAllCore(predicate, removed);
        return [..removed];
    }

    /// <inheritdoc/>
    public virtual T GetAndRemoveAt(int index)
    {
        var item = Items[index];
        RemoveAt(index);
        return item;
    }

    /// <inheritdoc/>
    public IReadOnlyList<T> GetRange(int index, int count)
    {
        var result = new List<T>();
        for (int i = index, ii = index + count; i < ii; ++i)
            result.Add(this[i]);
        return [..result];
    }

    /// <inheritdoc/>
    public void InsertRange(int index, IEnumerable<T> items)
    {
        ArgumentNullException.ThrowIfNull(items);
        var originalIndex = index;
        --index;
        if (RaiseCollectionChangedEventsForIndividualElements)
            foreach (var item in items)
                InsertItem(++index, item);
        else if (items is IList<T> { Count: 1 } single)
        {
            var item = single[0];
            CheckReentrancy();
            BackingList.Insert(originalIndex, item);
            NotifyCountChanged();
            NotifyIndexerChanged();
            OnCollectionChanged(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Add, (object?)item, originalIndex));
        }
        else if (items is ICollection<T> collection)
        {
            if (collection.Count > 0)
            {
                var array = new T[collection.Count];
                collection.CopyTo(array, 0);
                CheckReentrancy();
                BackingList.InsertRange(originalIndex, array);
                NotifyCountChanged();
                NotifyIndexerChanged();
                OnCollectionChanged(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Add, array, originalIndex));
            }
        }
        else
        {
            var list = new List<T>(items);
            if (list.Count > 0)
            {
                CheckReentrancy();
                BackingList.InsertRange(originalIndex, list);
                NotifyCountChanged();
                NotifyIndexerChanged();
                OnCollectionChanged(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Add, list, originalIndex));
            }
        }
    }

    /// <inheritdoc/>
    public void InsertRange(int index, IList<T> items) =>
        InsertRange(index, (IEnumerable<T>)items);

    /// <inheritdoc/>
    public void MoveRange(int oldStartIndex, int newStartIndex, int count)
    {
        if (oldStartIndex != newStartIndex && count > 0)
        {
            if (oldStartIndex < 0 || oldStartIndex > Items.Count - count)
                throw new ArgumentOutOfRangeException(nameof(oldStartIndex));
            if (newStartIndex < 0 || newStartIndex > Items.Count - count)
                throw new ArgumentOutOfRangeException(nameof(newStartIndex));
            if (RaiseCollectionChangedEventsForIndividualElements)
            {
                if (oldStartIndex < newStartIndex)
                {
                    var insertionIndex = newStartIndex + count - 1;
                    for (var i = 0; i < count; ++i)
                        Move(oldStartIndex, insertionIndex);
                }
                else
                {
                    for (var i = 0; i < count; ++i)
                        Move(oldStartIndex + i, newStartIndex + i);
                }
            }
            else if (count == 1 && Items is List<T> list)
            {
                CheckReentrancy();
                var items = CollectionsMarshal.AsSpan(list);
                var item = items[oldStartIndex];
                if (oldStartIndex < newStartIndex)
                    items.Slice(oldStartIndex + 1, newStartIndex - oldStartIndex).CopyTo(items[oldStartIndex..]);
                else
                    items.Slice(newStartIndex, oldStartIndex - newStartIndex).CopyTo(items[(newStartIndex + 1)..]);
                items[newStartIndex] = item;
                NotifyIndexerChanged();
                OnCollectionChanged(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Move, (object?)item, newStartIndex, oldStartIndex));
            }
            else
            {
                CheckReentrancy();
                var items = CollectionsMarshal.AsSpan(BackingList);
                var movedItems = items.Slice(oldStartIndex, count).ToArray();
                if (oldStartIndex < newStartIndex)
                    items.Slice(oldStartIndex + count, newStartIndex - oldStartIndex).CopyTo(items[oldStartIndex..]);
                else
                    items.Slice(newStartIndex, oldStartIndex - newStartIndex).CopyTo(items[(newStartIndex + count)..]);
                movedItems.CopyTo(items[newStartIndex..]);
                NotifyIndexerChanged();
                OnCollectionChanged(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Move, movedItems, newStartIndex, oldStartIndex));
            }
        }
    }

    void NotifyCountChanged() =>
        OnPropertyChanged(CommonPropertyChangeNotificationEventArgs.CountChanged);

    void NotifyIndexerChanged() =>
        OnPropertyChanged(CommonPropertyChangeNotificationEventArgs.IndexerChanged);

    /// <summary>
    /// Replaces the elements at an index with others, replacing as many as both have and then removing or inserting the rest, and announcing each step once it is taken, so that a subscriber finds the collection as each notification leaves it
    /// </summary>
    void ReplaceInSteps(int index, T[] oldItems, List<T> newItems)
    {
        if (oldItems.Length is 0 && newItems.Count is 0)
            return;
        var backingList = BackingList;
        var replaced = Math.Min(oldItems.Length, newItems.Count);
        if (replaced > 0)
        {
            CollectionsMarshal.AsSpan(newItems)[..replaced].CopyTo(CollectionsMarshal.AsSpan(backingList).Slice(index, replaced));
            NotifyIndexerChanged();
            if (oldItems.Length == newItems.Count)
            {
                OnCollectionChanged(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Replace, newItems, oldItems, index));
                return;
            }
            OnCollectionChanged(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Replace, newItems.GetRange(0, replaced), oldItems[..replaced], index));
        }
        if (oldItems.Length > replaced)
        {
            backingList.RemoveRange(index + replaced, oldItems.Length - replaced);
            NotifyCountChanged();
            NotifyIndexerChanged();
            OnCollectionChanged(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Remove, oldItems[replaced..], index + replaced));
        }
        else
        {
            var inserted = newItems.GetRange(replaced, newItems.Count - replaced);
            backingList.InsertRange(index + replaced, inserted);
            NotifyCountChanged();
            NotifyIndexerChanged();
            OnCollectionChanged(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Add, inserted, index + replaced));
        }
    }

    /// <inheritdoc/>
    protected override void OnCollectionChanged(NotifyCollectionChangedEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        var eventArgs = logger.WhenTracing() is not null ? e.ToStringForLogging() : null;
        logger.WhenTracing()?.LogTrace(EventIds.Epiforge_Extensions_Collections_RaisingCollectionChanged, "Raising CollectionChanged: {EventArgs}", eventArgs);
        base.OnCollectionChanged(e);
        logger.WhenTracing()?.LogTrace(EventIds.Epiforge_Extensions_Collections_RaisedCollectionChanged, "Raised CollectionChanged: {EventArgs}", eventArgs);
    }

    /// <inheritdoc/>
    public int RemoveAll(Func<T, bool> predicate)
    {
        ArgumentNullException.ThrowIfNull(predicate);
        return RemoveAllCore(predicate, null);
    }

    int RemoveAllCore(Func<T, bool> predicate, List<T>? removed)
    {
        var removedCount = 0;
        if (RaiseCollectionChangedEventsForIndividualElements)
        {
            for (var i = 0; i < Items.Count;)
                if (predicate(Items[i]))
                {
                    var item = GetAndRemoveAt(i);
                    removed?.Add(item);
                    ++removedCount;
                }
                else
                    ++i;
            return removedCount;
        }
        var index = 0;
        while (index < Items.Count)
        {
            if (!predicate(Items[index]))
            {
                ++index;
                continue;
            }
            var runLength = 1;
            while (index + runLength < Items.Count && predicate(Items[index + runLength]))
                ++runLength;
            CheckReentrancy();
            NotifyCollectionChangedEventArgs eventArgs;
            if (runLength == 1)
            {
                var item = Items[index];
                Items.RemoveAt(index);
                removed?.Add(item);
                eventArgs = new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Remove, (object?)item, index);
            }
            else
            {
                var backingList = BackingList;
                var run = CollectionsMarshal.AsSpan(backingList).Slice(index, runLength).ToArray();
                backingList.RemoveRange(index, runLength);
                removed?.AddRange(run);
                eventArgs = new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Remove, run, index);
            }
            removedCount += runLength;
            NotifyCountChanged();
            NotifyIndexerChanged();
            OnCollectionChanged(eventArgs);
            ++index;
        }
        return removedCount;
    }

    /// <inheritdoc/>
    public void RemoveRange(IEnumerable<T> items)
    {
        ArgumentNullException.ThrowIfNull(items);
        if (RaiseCollectionChangedEventsForIndividualElements)
        {
            foreach (var item in items)
            {
                var index = Items.IndexOf(item);
                if (index >= 0)
                {
                    CheckReentrancy();
                    var removedItem = Items[index];
                    Items.RemoveAt(index);
                    NotifyCountChanged();
                    NotifyIndexerChanged();
                    OnCollectionChanged(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Remove, (object?)removedItem, index));
                }
            }
            return;
        }
        var wanted = new NullableKeyDictionary<T, int>();
        var any = false;
        foreach (var item in items)
        {
            wanted[item] = wanted.TryGetValue(item, out var sought) ? sought + 1 : 1;
            any = true;
        }
        if (!any)
            return;
        RemoveAllCore(item =>
        {
            if (!wanted.TryGetValue(item, out var sought) || sought is 0)
                return false;
            wanted[item] = sought - 1;
            return true;
        }, null);
    }

    /// <inheritdoc/>
    public void RemoveRange(IList<T> items) =>
        RemoveRange((IEnumerable<T>)items);

    /// <inheritdoc/>
    public void RemoveRange(int index, int count)
    {
        if (count > 0)
            if (RaiseCollectionChangedEventsForIndividualElements)
                for (var i = 0; i < count; ++i)
                    RemoveAt(index);
            else if (count == 1)
            {
                CheckReentrancy();
                var backingList = BackingList;
                var removedItem = backingList[index];
                backingList.RemoveAt(index);
                NotifyCountChanged();
                NotifyIndexerChanged();
                OnCollectionChanged(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Remove, (object?)removedItem, index));
            }
            else
            {
                CheckReentrancy();
                var backingList = BackingList;
                var removedItems = CollectionsMarshal.AsSpan(backingList).Slice(index, count).ToArray();
                backingList.RemoveRange(index, count);
                NotifyCountChanged();
                NotifyIndexerChanged();
                OnCollectionChanged(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Remove, removedItems, index));
            }
    }

    /// <inheritdoc/>
    public void ReplaceAll(IEnumerable<T> items)
    {
        ArgumentNullException.ThrowIfNull(items);
        if (RaiseCollectionChangedEventsForIndividualElements)
        {
            var copy = Copied(items);
            Clear();
            AddRange(copy);
        }
        else
        {
            CheckReentrancy();
            var list = new List<T>(items);
            ReplaceInSteps(0, [.. BackingList], list);
        }
    }

    /// <inheritdoc/>
    public void ReplaceAll(IList<T> items) =>
        ReplaceAll((IEnumerable<T>)items);

    /// <inheritdoc/>
    public IReadOnlyList<T> ReplaceRange(int index, int count, IEnumerable<T>? collection = null)
    {
        if (RaiseCollectionChangedEventsForIndividualElements)
        {
            var oldItems = GetRange(index, count);
            var copy = collection is null ? null : Copied(collection);
            RemoveRange(index, count);
            if (copy is not null)
                InsertRange(index, copy);
            return oldItems;
        }
        else
        {
            var list = collection is null ? [] : new List<T>(collection);
            if (count > 0 || list.Count > 0)
                CheckReentrancy();
            var oldItems = CollectionsMarshal.AsSpan(BackingList).Slice(index, count).ToArray();
            ReplaceInSteps(index, oldItems, list);
            return Array.AsReadOnly(oldItems);
        }
    }

    /// <inheritdoc/>
    public IReadOnlyList<T> ReplaceRange(int index, int count, IList<T> list) =>
        ReplaceRange(index, count, (IEnumerable<T>)list);

    /// <inheritdoc/>
    public void Reset(IEnumerable<T> newCollection)
    {
        ArgumentNullException.ThrowIfNull(newCollection);
        CheckReentrancy();
        var elements = ReadableOnceCleared(newCollection);
        var previousCount = Items.Count;
        Items.Clear();
        foreach (var element in elements)
            Items.Add(element);
        if (previousCount != Items.Count)
            NotifyCountChanged();
        NotifyIndexerChanged();
        OnCollectionChanged(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Reset));
    }

    /// <summary>
    /// Yields what a reset reads once it has cleared this collection: the sequence specified where clearing cannot change it, as an array, or a list other than the one holding the elements, which no handler can change either, since a reset raises nothing before it has read; and otherwise a copy
    /// </summary>
    IEnumerable<T> ReadableOnceCleared(IEnumerable<T> items) =>
        items is T[] || items.GetType() == typeof(List<T>) && !ReferenceEquals(items, Items) ? items : Copied(items);

    /// <inheritdoc/>
    public int ResetRemovingAll(Func<T, bool> predicate)
    {
        ArgumentNullException.ThrowIfNull(predicate);
        var count = Items.Count;
        var firstRemoved = -1;
        for (var i = 0; i < count; ++i)
            if (predicate(Items[i]))
            {
                firstRemoved = i;
                break;
            }
        if (firstRemoved < 0)
            return 0;
        CheckReentrancy();
        var survivors = new List<T>(count - 1);
        for (var i = 0; i < firstRemoved; ++i)
            survivors.Add(Items[i]);
        for (var i = firstRemoved + 1; i < count; ++i)
        {
            var item = Items[i];
            if (!predicate(item))
                survivors.Add(item);
        }
        Items.Clear();
        for (var i = 0; i < survivors.Count; ++i)
            Items.Add(survivors[i]);
        NotifyCountChanged();
        NotifyIndexerChanged();
        OnCollectionChanged(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Reset));
        return count - survivors.Count;
    }
}
