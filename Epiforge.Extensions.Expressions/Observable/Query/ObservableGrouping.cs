namespace Epiforge.Extensions.Expressions.Observable.Query;

sealed class ObservableGrouping<TKey, TElement>(CollectionObserver collectionObserver, TKey key, ObservableCollectionQuery<TElement> groupQuery, ObservableQuery owner) :
    ObservableCollectionQuery<TElement>(collectionObserver),
    IObservableGrouping<TKey, TElement>,
    IObservableQueryDependent,
    INotifyDisposalOverridden,
    IHandlerFaultReporter
{
    /// <summary>
    /// The handlers consumers subscribed to a grouping's events, which its own events call through one handler each, since a grouping is handed out itself rather than behind a reference, so that what a consumer's handler throws is reported and keeps neither the handlers after it from being called nor the change from being made
    /// </summary>
    sealed class ConsumersHandlers(ObservableGrouping<TKey, TElement> grouping)
    {
        internal NotifyCollectionChangedEventHandler[]? CollectionChanged;
        internal EventHandler[]? DisposalOverridden;
        internal EventHandler[]? Disposed;
        internal EventHandler[]? Disposing;
        internal PropertyChangedEventHandler[]? PropertyChanged;
        internal PropertyChangingEventHandler[]? PropertyChanging;

        internal void RaiseCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e) =>
            EventHandlers.Raise(Volatile.Read(ref CollectionChanged), grouping, e, grouping);

        internal void RaiseDisposalOverridden(object? sender, EventArgs e) =>
            RaiseOfDisposal(Volatile.Read(ref DisposalOverridden), e);

        internal void RaiseDisposed(object? sender, EventArgs e) =>
            RaiseOfDisposal(Volatile.Read(ref Disposed), e);

        internal void RaiseDisposing(object? sender, EventArgs e) =>
            RaiseOfDisposal(Volatile.Read(ref Disposing), e);

        /// <summary>
        /// Raises an event of a disposal, which a consumer can ask for outside every other call into the library
        /// </summary>
        void RaiseOfDisposal(EventHandler[]? handlers, EventArgs e)
        {
            using var call = OwedInterrupts.ThrowFree(grouping, "a disposal");
            EventHandlers.Raise(handlers, grouping, e, grouping);
            call.Done();
        }

        internal void RaisePropertyChanged(object? sender, PropertyChangedEventArgs e) =>
            EventHandlers.Raise(Volatile.Read(ref PropertyChanged), grouping, e, grouping);

        internal void RaisePropertyChanging(object? sender, PropertyChangingEventArgs e) =>
            EventHandlers.Raise(Volatile.Read(ref PropertyChanging), grouping, e, grouping);
    }

    ConsumersHandlers? consumersHandlers;
    ObservableQuerySubscription? groupQuerySubscription;
    TKey key = key;
    bool ownerDisposing;
    static readonly PropertyChangingEventArgs keyChanging = new(nameof(Key));
    static readonly PropertyChangedEventArgs keyChanged = new(nameof(Key));

    /// <summary>
    /// Gets the handlers consumers subscribed, made as the first is, and heard by the grouping's own events before they are found by anyone; those of a thread another was ahead of are left with no handler for good
    /// </summary>
    ConsumersHandlers Consumers
    {
        get
        {
            if (Volatile.Read(ref consumersHandlers) is { } made)
                return made;
            var making = new ConsumersHandlers(this);
            base.CollectionChanged += making.RaiseCollectionChanged;
            base.DisposalOverridden += making.RaiseDisposalOverridden;
            base.Disposed += making.RaiseDisposed;
            base.Disposing += making.RaiseDisposing;
            base.PropertyChanged += making.RaisePropertyChanged;
            base.PropertyChanging += making.RaisePropertyChanging;
            return Interlocked.CompareExchange(ref consumersHandlers, making, null) ?? making;
        }
    }

    public new event NotifyCollectionChangedEventHandler? CollectionChanged
    {
        add => EventHandlers.Add(ref Consumers.CollectionChanged, value);
        remove => EventHandlers.Remove(ref Consumers.CollectionChanged, value);
    }

    public new event EventHandler? DisposalOverridden
    {
        add => EventHandlers.Add(ref Consumers.DisposalOverridden, value);
        remove => EventHandlers.Remove(ref Consumers.DisposalOverridden, value);
    }

    public new event EventHandler? Disposed
    {
        add => EventHandlers.Add(ref Consumers.Disposed, value);
        remove => EventHandlers.Remove(ref Consumers.Disposed, value);
    }

    public new event EventHandler? Disposing
    {
        add => EventHandlers.Add(ref Consumers.Disposing, value);
        remove => EventHandlers.Remove(ref Consumers.Disposing, value);
    }

    public new event PropertyChangedEventHandler? PropertyChanged
    {
        add => EventHandlers.Add(ref Consumers.PropertyChanged, value);
        remove => EventHandlers.Remove(ref Consumers.PropertyChanged, value);
    }

    public new event PropertyChangingEventHandler? PropertyChanging
    {
        add => EventHandlers.Add(ref Consumers.PropertyChanging, value);
        remove => EventHandlers.Remove(ref Consumers.PropertyChanging, value);
    }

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

    void IHandlerFaultReporter.ReportHandlerFault(Exception exception, Delegate handler) =>
        ReportHandlerFault(exception, handler.Target, this);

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
