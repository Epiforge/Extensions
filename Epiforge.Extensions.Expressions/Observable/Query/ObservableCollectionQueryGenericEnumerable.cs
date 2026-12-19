namespace Epiforge.Extensions.Expressions.Observable.Query;

sealed class ObservableCollectionQueryGenericEnumerable<TElement>(CollectionObserver collectionObserver, IEnumerable<TElement> enumerable) :
    ObservableCollectionQuery<TElement>(collectionObserver)
{
    /// <summary>
    /// The handler subscribed to the collection, which is the one unsubscribed, since unsubscribing another made from the same method would allocate it
    /// </summary>
    NotifyCollectionChangedEventHandler? collectionChangedHandler;
    SequenceCopy<TElement>? copy;
    bool collectionChangedSubscribed;
    internal readonly IEnumerable<TElement> Enumerable = enumerable;

    public override TElement this[int index] =>
        copy is { } kept ? kept.ElementAt(index, HoldsOwnChanges) : Enumerable.ElementAt(index);

    private protected override bool AnnouncesCount =>
        copy is not null;

    private protected override int CurrentCount =>
        copy?.Count ?? Enumerable.Count();

    internal override bool HasEnumerationPenalty =>
        false;

    internal override bool HasIndexerPenalty =>
        true;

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
        copy is { } kept ? kept.GetEnumerator() : Enumerable.GetEnumerator();

    protected override void OnInitialization()
    {
        try
        {
            if (Enumerable is INotifyCollectionChanged collectionChangedNotifier)
            {
                copy = new(this, Enumerable);
                collectionChangedHandler = CollectionChangedNotifierCollectionChanged;
                Subscribe(Enumerable, () =>
                {
                    collectionChangedNotifier.CollectionChanged += collectionChangedHandler;
                    collectionChangedSubscribed = true;
                });
                ObservableQuerySeams.TakingUp?.Invoke(Enumerable);
                copy.Take();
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
        if (collectionChangedSubscribed && Enumerable is INotifyCollectionChanged collectionChangedNotifier)
            LetGoOf(Enumerable, () => collectionChangedNotifier.CollectionChanged -= collectionChangedHandler, ref thrown);
    }

    public override string ToString() =>
        $"enumerable of {typeof(TElement).FullName} elements (hash code {Enumerable.GetHashCode()})";

    private protected override bool TryCopyTo(TElement[] array, int arrayIndex) =>
        copy?.TryCopyTo(array, arrayIndex) ?? base.TryCopyTo(array, arrayIndex);
}