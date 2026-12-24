namespace Epiforge.Extensions.Expressions.Observable.Query;

/// <summary>
/// Observes the key of each distinct element of a source, once however many times the element occurs, and tells its owner as occurrences take and give up keys, leaving an element out while its key faults
/// </summary>
/// <remarks>
/// A grouping or a lookup reads only which key each element has, where a projection pairing every occurrence with its key keeps its results in source order, allocates a pair for every evaluation and raises a replacement for every occurrence of an element whose key changes. A reference type is told apart by identity, as that projection's observations were, so that an element equal to another but distinct from it keeps a key of its own, and so is a value type which holds another instance of what could be disposed of (see <see cref="ElementIdentity{TElement}"/>). Every member is called with the owner's lock held, and a key is subscribed to before it is read and read only once its element is recorded, so that a change made on another thread in between waits on that lock and then finds itself already taken up rather than going unheard
/// </remarks>
sealed class ObservedElementKeys<TElement, TKey>(ObservedElementKeys<TElement, TKey>.IOwner owner, CollectionObserver collectionObserver, Expression<Func<TElement, TKey>> keySelector, IEqualityComparer<TKey> keyComparer, bool nullKeysFault)
{
    internal interface IOwner :
        IHousekeepingReporter
    {
        /// <summary>
        /// Gets whether the owner has been let go of, as from within the building of an observation of a key by a getter, after which an observation built is let go of rather than kept
        /// </summary>
        bool IsReleased { get; }

        PropertyChangedEventHandler KeyEvaluationChangedHandler { get; }

        void ElementGainedKey(TElement element, TKey key);

        void ElementLostKey(TElement element, TKey key, bool isOnlyOccurrence);

        /// <summary>
        /// Lets go of the observation of a key no element holds any longer, disposing of it once the change letting go of it has been announced; the key it last observed is specified where it observed one, so that an owner keeping that instance can take it over
        /// </summary>
        void LetGoOf(IObservableExpression observation, TKey key, bool observedKey);

        /// <summary>
        /// Tells the owner an element keeps its key but holds another instance of it, the one it held having been let go of, so that a group standing on that instance can stand on another
        /// </summary>
        void ElementKeyReplaced(TElement element, TKey replaced, TKey key);

        /// <summary>
        /// Tries again what the objects an observation of a key is attached to refused before, as another occurrence of its element arrives (13.3(d))
        /// </summary>
        void TryAgainRefusedBy(IObservableExpression observation);
    }

    sealed class Entry(IObservableExpression<TElement, TKey> observation)
    {
        internal Exception? Fault;
        internal TKey Key = default!;
        internal readonly IObservableExpression<TElement, TKey> Observation = observation;
        internal int Occurrences;
    }

    static readonly IEqualityComparer<TElement> elementComparer = ElementIdentity<TElement>.Comparer;
    static readonly Exception nullKey = OwedInterrupts.Once(static () => ExceptionHelper.KeyNull);
    static readonly bool keepsKeysApart = OwedInterrupts.Once(static () => DirectRemake.KeepsApart<TKey>());

    /// <summary>
    /// The owner's comparer where it is not the default one, by which a key is then told apart from the one before it, both here and by the observation of the key, and otherwise nothing, so that keys the owner compares by default equality are observed and compared as they are for any consumer
    /// </summary>
    readonly IEqualityComparer<TKey>? comparer = ReferenceEquals(keyComparer, EqualityComparer<TKey>.Default) ? null : keyComparer;
    DirectEvaluator? comparingEvaluator;
    readonly NullableKeyDictionary<TElement, Entry> entries = new(elementComparer);
    readonly FaultList faults = new();
    bool faultsChanged;
    /// <summary>
    /// The key selector, refused as the keys are first made where the observer refuses a part of it, so that the owner refuses it as it is built rather than for each element
    /// </summary>
    readonly Expression<Func<TElement, TKey>> observedKeySelector = collectionObserver.Engine.Observable(keySelector);

    /// <summary>
    /// Gets how many occurrences of elements are observed, counting each occurrence of an element which occurs more than once
    /// </summary>
    internal int Occurrences { get; private set; }

    internal void Add(TElement element)
    {
        if (!entries.TryGetKeyed(element, out var entry))
        {
            IObservableExpression<TElement, TKey> observation;
            using (new BuildingFor(owner))
                observation = comparer is null ? collectionObserver.ExpressionObserver.ObserveWithoutOptimization(observedKeySelector, element) : ObserveComparing(element);
            if (owner.IsReleased)
            {
                observation.Dispose();
                return;
            }
            observation.PropertyChanged += owner.KeyEvaluationChangedHandler;
            entry = new(observation);
            entries.AddKeyed(element, entry);
            (entry.Fault, entry.Key) = observation.Evaluation;
            if (nullKeysFault && entry.Fault is null && entry.Key is null)
                entry.Fault = nullKey;
            if (entry.Fault is { } fault)
            {
                faults.Add(new EvaluationFaultException(element, fault, entry));
                faultsChanged = true;
            }
        }
        else
            owner.TryAgainRefusedBy(entry.Observation);
        ++entry.Occurrences;
        ++Occurrences;
        if (entry.Fault is null)
            owner.ElementGainedKey(element, entry.Key);
    }

    /// <summary>
    /// Stops observing every element without telling the owner, which is how the owner starts over or stops altogether
    /// </summary>
    /// <summary>
    /// Keeps an exception in the place specified where none is kept there, and otherwise reports it, by the role noted for it, through the owner, so that past the first one kept to be thrown, none is lost (R2-4)
    /// </summary>
    void Keep(ref ExceptionDispatchInfo? thrown, Exception exception)
    {
        if (thrown is null)
        {
            thrown = ExceptionDispatchInfo.Capture(exception);
            return;
        }
        if (exception is ThreadInterruptedException && thrown.SourceException is not ThreadInterruptedException)
        {
            var kept = thrown.SourceException;
            thrown = ExceptionDispatchInfo.Capture(exception);
            exception = kept;
        }
        var (kind, subject) = HousekeepingFaults.RoleOf(exception, ObserverFaultKind.LibraryDefect);
        owner.ReportHousekeeping(exception, kind, subject);
    }

    /// <summary>
    /// Stops observing the key of every element as a change of the source empties or rebuilds the owner, letting go of each observation through the owner, which disposes of it once the change has been announced
    /// </summary>
    internal void LetGoOfAll()
    {
        foreach (var entry in entries.Values)
            owner.LetGoOf(entry.Observation, entry.Key, entry.Fault is null);
        entries.Clear();
        Occurrences = 0;
        faults.Clear();
        faultsChanged = true;
    }

    /// <summary>
    /// Stops observing the key of every element; one whose letting go throws does not keep the others from being let go of, and the first exception is kept in the place specified for the caller to throw once it has finished
    /// </summary>
    internal void Clear(ref ExceptionDispatchInfo? thrown)
    {
        foreach (var entry in entries.Values)
            try
            {
                entry.Observation.Dispose();
            }
            catch (Exception ex)
            {
                Keep(ref thrown, ex);
            }
        entries.Clear();
        Occurrences = 0;
        faults.Clear();
        faultsChanged = true;
    }

    internal void EvaluationChanged(IObservableExpression<TElement, TKey> observation)
    {
        var element = observation.Argument;
        if (!entries.TryGetKeyed(element, out var entry) || !ReferenceEquals(entry.Observation, observation))
            return;
        var (fault, key) = observation.Evaluation;
        if (nullKeysFault && fault is null && key is null)
            fault = nullKey;
        var oldFault = entry.Fault;
        var oldKey = entry.Key;
        if (!ReferenceEquals(oldFault, fault))
        {
            if (oldFault is not null)
                faults.RemoveOccurrence(entry);
            if (fault is not null)
                faults.Add(new EvaluationFaultException(element, fault, entry));
            faultsChanged = true;
        }
        else if (fault is not null)
            return;
        else if (KeysEqual(oldKey, key))
        {
            if (keepsKeysApart && !DirectRemake.IsSameInstance(oldKey, key))
            {
                entry.Key = key;
                owner.ElementKeyReplaced(element, oldKey, key);
            }
            return;
        }
        entry.Fault = fault;
        entry.Key = key;
        if (oldFault is null && fault is null)
            for (var i = 0; i < entry.Occurrences; ++i)
            {
                owner.ElementLostKey(element, oldKey, entry.Occurrences == 1);
                owner.ElementGainedKey(element, key);
            }
        else if (oldFault is null)
            for (var i = 0; i < entry.Occurrences; ++i)
                owner.ElementLostKey(element, oldKey, entry.Occurrences == 1);
        else if (fault is null)
            for (var i = 0; i < entry.Occurrences; ++i)
                owner.ElementGainedKey(element, key);
    }

    /// <summary>
    /// Finds the key a group may stand on in place of one an element let go of: that of another of its elements, of a type whose instances are told apart, as those of a type which could be disposed of are, and those of a tuple a part of which could be
    /// </summary>
    internal bool TryGetStandingKey(TElement leaving, TKey standing, bool isOnlyOccurrence, IReadOnlyList<TElement> remaining, out TKey replacement)
    {
        replacement = default!;
        if (!keepsKeysApart || !isOnlyOccurrence && entries.TryGetKeyed(leaving, out var still) && DirectRemake.IsSameInstance(still.Key, standing))
            return false;
        for (var i = 0; i < remaining.Count; ++i)
            if (!ConsumerKeyedTables.AreEqual(elementComparer, remaining[i], leaving) && entries.TryGetKeyed(remaining[i], out var entry) && entry.Fault is null)
            {
                replacement = entry.Key;
                return true;
            }
        return false;
    }

    /// <summary>
    /// Hands over to the owner the instance of the key specified which the observation of an element's key made, where it made it, so that a group left standing on it keeps it undisposed
    /// </summary>
    internal RelinquishedValues? Relinquish(TElement element, TKey key) =>
        key is not null && entries.TryGetKeyed(element, out var entry) && entry.Observation is IRelinquishesMade relinquishing ? relinquishing.Relinquish(key) : null;

    /// <summary>
    /// Marks as retiring the instance of the key specified which the observation of an element's key made, as a group stops standing on it ahead of the observation being let go of
    /// </summary>
    internal void MarkRetiring(TElement element, TKey key)
    {
        if (key is not null && entries.TryGetKeyed(element, out var entry) && entry.Observation is IRelinquishesMade relinquishing)
            relinquishing.MarkRetiring(key);
    }

    bool KeysEqual(TKey x, TKey y)
    {
        var noted = HousekeepingFaults.Noted;
        try
        {
            return comparer is null ? EqualityComparer<TKey>.Default.Equals(x, y) : x is null || y is null ? x is null && y is null : comparer.Equals(x, y);
        }
        catch (Exception ex) when (HousekeepingFaults.Note(ex, ObserverFaultKind.ConsumerComparison, null, noted))
        {
            throw;
        }
    }

    /// <summary>
    /// Observes the key of an element so that the observation announces every key the owner's comparer tells apart from the one before it and none it holds equal to it, which an expression observer other than the library's cannot do, and so observes as it does for any consumer
    /// </summary>
    IObservableExpression<TElement, TKey> ObserveComparing(TElement element) =>
        collectionObserver.ObserveComparingBy(observedKeySelector, element, comparer!, ref comparingEvaluator);

    /// <summary>
    /// Forgets an occurrence of an element, stopping the observation of its key where none is left, what letting go throws being kept in the place specified for the caller to throw once it has finished
    /// </summary>
    internal void Remove(TElement element, ref ExceptionDispatchInfo? thrown)
    {
        if (!entries.TryGetKeyed(element, out var entry) && !TryGetEqual(ref element, out entry))
            return;
        --Occurrences;
        if (entry.Fault is null)
            owner.ElementLostKey(element, entry.Key, entry.Occurrences == 1);
        if (--entry.Occurrences > 0)
            return;
        entries.RemoveKeyed(element);
        owner.LetGoOf(entry.Observation, entry.Key, entry.Fault is null);
        if (entry.Fault is not null)
        {
            faults.RemoveOccurrence(entry);
            faultsChanged = true;
        }
    }

    /// <summary>
    /// Finds the entry of an element equal to one a change names which none was kept for, as a source of the consumer's can name an element by an equal one, and puts the element it was kept for in its place
    /// </summary>
    bool TryGetEqual(ref TElement element, [NotNullWhen(true)] out Entry? entry)
    {
        if (ElementIdentity<TElement>.TellsEqualElementsApart)
            foreach (var (kept, keptEntry) in entries)
                if (ConsumerKeyedTables.AreEqual(EqualityComparer<TElement>.Default, kept, element))
                {
                    element = kept;
                    entry = keptEntry;
                    return true;
                }
        entry = null;
        return false;
    }

    /// <summary>
    /// Takes the fault of the keys observed where it has changed since it was last taken
    /// </summary>
    /// <returns><c>true</c> if the fault has changed; otherwise, <c>false</c></returns>
    internal bool TryTakeFault(out Exception? fault)
    {
        if (!faultsChanged)
        {
            fault = null;
            return false;
        }
        faultsChanged = false;
        fault = faults.Fault;
        return true;
    }
}
