namespace Epiforge.Extensions.Expressions.Observable.Query;

sealed class ObservableCollectionQueryGenericList<TElement>(CollectionObserver collectionObserver, IList<TElement> list) :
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
    internal readonly IList<TElement> List = list;

    public override TElement this[int index] =>
        copy is { } kept ? kept.ElementAt(index, HoldsOwnChanges) : List[index];

    private protected override bool AnnouncesCount =>
        copy is not null;

    private protected override int CurrentCount =>
        copy?.Count ?? List.Count;

    internal override bool HasEnumerationPenalty =>
        false;

    internal override bool HasIndexerPenalty =>
        false;

    void CollectionChangedNotifierCollectionChangedWithinCall(object? sender, NotifyCollectionChangedEventArgs e)
    {
        FollowChange(copy!, e);
    }

    void CollectionChangedNotifierCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        using var call = OwedInterrupts.ThrowFree(this, "a change of its source");
        CollectionChangedNotifierCollectionChangedWithinCall(sender, e);
        call.Done();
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

    public override IEnumerator<TElement> GetEnumerator() =>
        copy is { } kept ? kept.GetEnumerator() : List.GetEnumerator();

    protected override void OnInitialization()
    {
        try
        {
            if (List is INotifyCollectionChanged collectionChangedNotifier)
            {
                copy = new(this, List);
                collectionChangedHandler = CollectionChangedNotifierCollectionChanged;
                Subscribe(List, () =>
                {
                    collectionChangedNotifier.CollectionChanged += collectionChangedHandler;
                    collectionChangedSubscribed = true;
                });
                ObservableQuerySeams.TakingUp?.Invoke(List);
                copy.Take();
            }
            else
            {
                if (List is INotifyPropertyChanging propertyChangingNotifier)
                    Subscribe(List, () =>
                    {
                        propertyChangingNotifier.PropertyChanging += PropertyChangingNotifierPropertyChanging;
                        propertyChangingSubscribed = true;
                    });
                if (List is INotifyPropertyChanged propertyChangedNotifier)
                    Subscribe(List, () =>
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
        if (collectionChangedSubscribed && List is INotifyCollectionChanged collectionChangedNotifier)
            LetGoOf(List, () => collectionChangedNotifier.CollectionChanged -= collectionChangedHandler, ref thrown);
        if (propertyChangingSubscribed && List is INotifyPropertyChanging propertyChangingNotifier)
            LetGoOf(List, () => propertyChangingNotifier.PropertyChanging -= PropertyChangingNotifierPropertyChanging, ref thrown);
        if (propertyChangedSubscribed && List is INotifyPropertyChanged propertyChangedNotifier)
            LetGoOf(List, () => propertyChangedNotifier.PropertyChanged -= PropertyChangedNotifierPropertyChanged, ref thrown);
    }

    void PropertyChangedNotifierPropertyChangedWithinCall(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(IList<>.Count))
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
        if (e.PropertyName == nameof(IList<>.Count))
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

    public override string ToString() =>
        $"list of {typeof(TElement).FullName} elements (hash code {List.GetHashCode()})";

    private protected override bool TryCopyTo(TElement[] array, int arrayIndex) =>
        copy?.TryCopyTo(array, arrayIndex) ?? base.TryCopyTo(array, arrayIndex);
}
