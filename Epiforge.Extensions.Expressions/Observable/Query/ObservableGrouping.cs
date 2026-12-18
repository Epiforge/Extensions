namespace Epiforge.Extensions.Expressions.Observable.Query;

sealed class ObservableGrouping<TKey, TElement>(CollectionObserver collectionObserver, TKey key, ObservableCollectionQuery<TElement> groupQuery, ObservableQuery owner) :
    ObservableCollectionQuery<TElement>(collectionObserver),
    IObservableGrouping<TKey, TElement>,
    IObservableQueryDependent
{
    ObservableQuerySubscription? groupQuerySubscription;
    TKey key = key;
    bool ownerDisposing;
    static readonly PropertyChangingEventArgs keyChanging = new(nameof(Key));
    static readonly PropertyChangedEventArgs keyChanged = new(nameof(Key));

    public override TElement this[int index]
    {
        get
        {
            using var call = OwedInterrupts.MayThrow(this, "a read");
            BeginRead();
            return call.Done(groupQuery[index]);
        }
    }

    private protected override int CountAsAnnounced
    {
        get
        {
            using var call = OwedInterrupts.MayThrow(this, "a read");
            BeginRead();
            return call.Done(base.CountAsAnnounced);
        }
    }

    private protected override int CurrentCount =>
        groupQuery.HeldCount;

    internal override bool ChangesThroughOthers =>
        true;

    public TKey Key
    {
        get
        {
            ObserverReports.Reads(collectionObserver.Engine.Values);
            return key;
        }
    }

    public override Exception? OperationFault
    {
        get
        {
            ObserverReports.Reads(collectionObserver.Engine.Values);
            return base.OperationFault;
        }
    }

    private protected override ObservableQuery? ChangeLockHolder =>
        owner;

    internal override void CollectChangeLocks(List<ObservableQuery> queries) =>
        owner.CollectChangeLocks(queries);

    protected override bool Dispose(bool disposing)
    {
        if (!ownerDisposing)
            return false;
        if (disposing)
        {
            if (groupQuerySubscription is { } subscription)
                groupQuery.UnsubscribeDependent(subscription);
            groupQuery.Dispose();
        }
        return true;
    }

    public override IEnumerator<TElement> GetEnumerator()
    {
        using var call = OwedInterrupts.MayThrow(this, "a read");
        BeginRead();
        return call.Done(groupQuery.GetEnumerator());
    }

    void IObservableQueryDependent.OnDependencyCollectionChanged(ObservableQuerySubscription subscription, NotifyCollectionChangedEventArgs e) =>
        OnCollectionChanged(e);

    void IObservableQueryDependent.OnDependencyPropertyChanged(ObservableQuerySubscription subscription, PropertyChangedEventArgs e) =>
        OnPropertyChanged(e);

    void IObservableQueryDependent.OnDependencyPropertyChanging(ObservableQuerySubscription subscription, PropertyChangingEventArgs e) =>
        OnPropertyChanging(e);

    internal void InheritOwnerFault(Exception? fault) =>
        InheritOperationFault(fault);

    /// <summary>
    /// Stands the grouping on another instance of its key, the one it stood on having been let go of, announcing the change of its key
    /// </summary>
    internal void ReplaceKey(TKey replacement)
    {
        OnPropertyChanging(keyChanging);
        key = replacement;
        OnPropertyChanged(keyChanged);
    }

    internal void InternalDispose()
    {
        ownerDisposing = true;
        Dispose();
    }

    protected override void OnInitialization()
    {
        groupQuerySubscription = groupQuery.SubscribeDependent(this);
    }
}
