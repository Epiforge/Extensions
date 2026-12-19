namespace Epiforge.Extensions.Expressions.Observable.Query;

sealed class ObservableCollectionQueryReadOnlyList<TElement>(CollectionObserver collectionObserver, IReadOnlyList<TElement> readOnlyList, ObservableQuery? changeLockHolder) :
    ObservableCollectionQuery<TElement>(collectionObserver)
{
    /// <summary>
    /// The handler subscribed to the collection, which is the one unsubscribed, since unsubscribing another made from the same method would allocate it
    /// </summary>
    NotifyCollectionChangedEventHandler? collectionChangedHandler;
    SequenceCopy<TElement>? copy;
    bool collectionChangedSubscribed;
    bool propertyChangingSubscribed;
    bool propertyChangedSubscribed;
    internal readonly IReadOnlyList<TElement> ReadOnlyList = readOnlyList;

    public override TElement this[int index] =>
        copy is { } kept ? kept.ElementAt(index, HoldsOwnChanges) : ReadOnlyList[index];

    private protected override bool AnnouncesCount =>
        ReadOnlyList is INotifyCollectionChanged;

    private protected override int CurrentCount =>
        copy?.Count ?? ReadOnlyList.Count;

    private protected override ObservableQuery? ChangeLockHolder =>
        changeLockHolder;

    internal override bool HasEnumerationPenalty =>
        false;

    internal override bool HasIndexerPenalty =>
        false;

    void CollectionChangedNotifierCollectionChangedWithinCall(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (changeLockHolder is not null)
        {
            OnCollectionChanged(e);
            return;
        }
        if (copy is not null)
        {
            FollowChange(copy, e);
            return;
        }
        using var changeHold = HoldOwnChanges();
        OnCollectionChanged(e);
    }

    void CollectionChangedNotifierCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        using var call = OwedInterrupts.ThrowFree(this, "a change of its source");
        CollectionChangedNotifierCollectionChangedWithinCall(sender, e);
        call.Done();
    }

    public override IEnumerator<TElement> GetEnumerator() =>
        copy is { } kept ? kept.GetEnumerator() : ReadOnlyList.GetEnumerator();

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

    protected override void OnInitialization()
    {
        try
        {
            if (ReadOnlyList is INotifyCollectionChanged collectionChangedNotifier)
            {
                if (changeLockHolder is null)
                    copy = new(this, ReadOnlyList);
                collectionChangedHandler = CollectionChangedNotifierCollectionChanged;
                Subscribe(ReadOnlyList, () =>
                {
                    collectionChangedNotifier.CollectionChanged += collectionChangedHandler;
                    collectionChangedSubscribed = true;
                });
                ObservableQuerySeams.TakingUp?.Invoke(ReadOnlyList);
                copy?.Take();
            }
            if (copy is null)
            {
                if (ReadOnlyList is INotifyPropertyChanging propertyChangingNotifier)
                    Subscribe(ReadOnlyList, () =>
                    {
                        propertyChangingNotifier.PropertyChanging += PropertyChangingNotifierPropertyChanging;
                        propertyChangingSubscribed = true;
                    });
                if (ReadOnlyList is INotifyPropertyChanged propertyChangedNotifier)
                    Subscribe(ReadOnlyList, () =>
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
        if (collectionChangedSubscribed && ReadOnlyList is INotifyCollectionChanged collectionChangedNotifier)
            LetGoOf(ReadOnlyList, () => collectionChangedNotifier.CollectionChanged -= collectionChangedHandler, ref thrown);
        if (propertyChangingSubscribed && ReadOnlyList is INotifyPropertyChanging propertyChangingNotifier)
            LetGoOf(ReadOnlyList, () => propertyChangingNotifier.PropertyChanging -= PropertyChangingNotifierPropertyChanging, ref thrown);
        if (propertyChangedSubscribed && ReadOnlyList is INotifyPropertyChanged propertyChangedNotifier)
            LetGoOf(ReadOnlyList, () => propertyChangedNotifier.PropertyChanged -= PropertyChangedNotifierPropertyChanged, ref thrown);
    }

    void PropertyChangedNotifierPropertyChangedWithinCall(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(IReadOnlyList<>.Count))
        {
            if (changeLockHolder is not null)
            {
                OnPropertyChanged(e);
                return;
            }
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
        if (e.PropertyName == nameof(IReadOnlyList<>.Count))
        {
            if (changeLockHolder is not null)
            {
                OnPropertyChanging(e);
                return;
            }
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

    public override string ToString() =>
        $"read-only list of {typeof(TElement).FullName} elements (hash code {ReadOnlyList.GetHashCode()})";

    private protected override bool TryCopyTo(TElement[] array, int arrayIndex) =>
        copy?.TryCopyTo(array, arrayIndex) ?? base.TryCopyTo(array, arrayIndex);
}
