namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// What a consumer's code throws as a query keeps its own state, an accessor of an event of something the consumer owns, is reported as the consumer's, of the kind its code is and naming the object whose code threw, never as a defect of the library; and a query keeping the faults of its elements never calls an element's code to do it
/// </summary>
[TestClass]
public class ConsumerCodeInHousekeeping
{
    /// <summary>
    /// The events a source subscribed to, the removals of them tried, and whether the accessors refuse
    /// </summary>
    public sealed class Accessors
    {
        readonly object access = new();
        readonly List<string> subscribed = [];
        readonly List<string> removalsTried = [];
        ThrownOnPurpose? onPurpose;
        object? owner;
        string? refusesAdding;
        bool refusesRemoval;

        public IReadOnlyList<string> Subscribed
        {
            get
            {
                lock (access)
                    return [.. subscribed];
            }
        }

        public IReadOnlyList<string> RemovalsTried
        {
            get
            {
                lock (access)
                    return [.. removalsTried];
            }
        }

        internal void Own(object owner) =>
            this.owner = owner;

        internal void RefuseAdding(string @event, ThrownOnPurpose keeping)
        {
            lock (access)
            {
                onPurpose = keeping;
                refusesAdding = @event;
            }
        }

        internal void RefuseRemoval(ThrownOnPurpose keeping)
        {
            lock (access)
            {
                onPurpose = keeping;
                refusesRemoval = true;
            }
        }

        internal void Adding(string @event)
        {
            lock (access)
            {
                if (refusesAdding == @event)
                    throw onPurpose!.Keep(new InvalidOperationException($"{@event} refuses a handler"), owner);
                subscribed.Add(@event);
            }
        }

        internal void Removing(string @event)
        {
            lock (access)
            {
                removalsTried.Add(@event);
                if (refusesRemoval)
                    throw onPurpose!.Keep(new InvalidOperationException($"{@event} refuses to let go of a handler"), owner);
                subscribed.Remove(@event);
            }
        }
    }

    /// <summary>
    /// A list announcing its changes by the change of a collection
    /// </summary>
    public sealed class AnnouncingCollection :
        Collection<int>,
        INotifyCollectionChanged
    {
        public AnnouncingCollection(IList<int> items) :
            base(items) =>
            Accessors.Own(this);

        public Accessors Accessors { get; } = new();

        public event NotifyCollectionChangedEventHandler? CollectionChanged
        {
            add => Accessors.Adding(nameof(CollectionChanged));
            remove => Accessors.Removing(nameof(CollectionChanged));
        }
    }

    /// <summary>
    /// A list announcing its changes only by the changing and change of its properties
    /// </summary>
    public sealed class AnnouncingProperties :
        Collection<int>,
        INotifyPropertyChanging,
        INotifyPropertyChanged
    {
        public AnnouncingProperties(IList<int> items) :
            base(items) =>
            Accessors.Own(this);

        public Accessors Accessors { get; } = new();

        public event PropertyChangingEventHandler? PropertyChanging
        {
            add => Accessors.Adding(nameof(PropertyChanging));
            remove => Accessors.Removing(nameof(PropertyChanging));
        }

        public event PropertyChangedEventHandler? PropertyChanged
        {
            add => Accessors.Adding(nameof(PropertyChanged));
            remove => Accessors.Removing(nameof(PropertyChanged));
        }
    }

    /// <summary>
    /// A read-only dictionary of numbers whose announcing is left to what derives from it
    /// </summary>
    public abstract class Numbers :
        IReadOnlyDictionary<int, int>
    {
        protected Numbers() =>
            Accessors.Own(this);

        readonly Dictionary<int, int> numbers = new() { [1] = 10, [2] = 20 };

        public Accessors Accessors { get; } = new();

        public int this[int key] =>
            numbers[key];

        public IEnumerable<int> Keys =>
            numbers.Keys;

        public IEnumerable<int> Values =>
            numbers.Values;

        public int Count =>
            numbers.Count;

        public bool ContainsKey(int key) =>
            numbers.ContainsKey(key);

        public IEnumerator<KeyValuePair<int, int>> GetEnumerator() =>
            numbers.GetEnumerator();

        public bool TryGetValue(int key, [MaybeNullWhen(false)] out int value) =>
            numbers.TryGetValue(key, out value);

        IEnumerator IEnumerable.GetEnumerator() =>
            GetEnumerator();
    }

    public sealed class NumbersAnnouncingTheirChanges :
        Numbers,
        INotifyDictionaryChanged<int, int>
    {
        public event EventHandler<NotifyDictionaryChangedEventArgs<int, int>>? DictionaryChanged
        {
            add => Accessors.Adding(nameof(DictionaryChanged));
            remove => Accessors.Removing(nameof(DictionaryChanged));
        }
    }

    public sealed class NumbersAnnouncingTheirChangesBoxed :
        Numbers,
        INotifyDictionaryChanged
    {
        public event EventHandler<NotifyDictionaryChangedEventArgs<object?, object?>>? DictionaryChanged
        {
            add => Accessors.Adding(nameof(DictionaryChanged));
            remove => Accessors.Removing(nameof(DictionaryChanged));
        }
    }

    public sealed class NumbersAnnouncingACollection :
        Numbers,
        INotifyCollectionChanged
    {
        public event NotifyCollectionChangedEventHandler? CollectionChanged
        {
            add => Accessors.Adding(nameof(CollectionChanged));
            remove => Accessors.Removing(nameof(CollectionChanged));
        }
    }

    public sealed class NumbersAnnouncingProperties :
        Numbers,
        INotifyPropertyChanging,
        INotifyPropertyChanged
    {
        public event PropertyChangingEventHandler? PropertyChanging
        {
            add => Accessors.Adding(nameof(PropertyChanging));
            remove => Accessors.Removing(nameof(PropertyChanging));
        }

        public event PropertyChangedEventHandler? PropertyChanged
        {
            add => Accessors.Adding(nameof(PropertyChanged));
            remove => Accessors.Removing(nameof(PropertyChanged));
        }
    }

    static Exception? Caught(Action action)
    {
        try
        {
            action();
            return null;
        }
        catch (Exception ex)
        {
            return ex;
        }
    }

    static (object Source, Accessors Accessors) Source(string shape) =>
        shape switch
        {
            "collection" => Of(new AnnouncingCollection([1, 2])),
            "properties" => Of(new AnnouncingProperties([1, 2])),
            "dictionary" => Of(new NumbersAnnouncingTheirChanges()),
            "boxed dictionary" => Of(new NumbersAnnouncingTheirChangesBoxed()),
            "dictionary collection" => Of(new NumbersAnnouncingACollection()),
            "dictionary properties" => Of(new NumbersAnnouncingProperties()),
            _ => throw new ArgumentOutOfRangeException(nameof(shape), shape, "no such source")
        };

    static (object Source, Accessors Accessors) Of(AnnouncingCollection source) =>
        (source, source.Accessors);

    static (object Source, Accessors Accessors) Of(AnnouncingProperties source) =>
        (source, source.Accessors);

    static (object Source, Accessors Accessors) Of(Numbers source) =>
        (source, source.Accessors);

    static IDisposable Observe(CollectionObserver collectionObserver, string wrapper, object source) =>
        wrapper switch
        {
            "enumerable" => collectionObserver.ObserveEnumerable((IEnumerable)source),
            "generic enumerable" => collectionObserver.ObserveEnumerable((IEnumerable<int>)source),
            "list" => collectionObserver.ObserveList((IList)source),
            "generic list" => collectionObserver.ObserveList((IList<int>)source),
            "read-only list" => collectionObserver.ObserveReadOnlyList((IReadOnlyList<int>)source),
            "read-only dictionary" => collectionObserver.ObserveReadOnlyDictionary((IReadOnlyDictionary<int, int>)source),
            _ => throw new ArgumentOutOfRangeException(nameof(wrapper), wrapper, "no such wrapper")
        };

    /// <summary>
    /// A query over a source whose accessors refuse to let go of a handler, disposed, tries to let go of every event it subscribed to, throws nothing, and reports each refusal as the source's accessor's, naming the source
    /// </summary>
    [TestMethod]
    [DataRow("enumerable", "collection")]
    [DataRow("generic enumerable", "collection")]
    [DataRow("list", "collection")]
    [DataRow("list", "properties")]
    [DataRow("generic list", "collection")]
    [DataRow("generic list", "properties")]
    [DataRow("read-only list", "collection")]
    [DataRow("read-only list", "properties")]
    [DataRow("read-only dictionary", "dictionary")]
    [DataRow("read-only dictionary", "boxed dictionary")]
    [DataRow("read-only dictionary", "dictionary collection")]
    [DataRow("read-only dictionary", "dictionary properties")]
    public void ASourcesRefusalsToLetGoAsItsQueryIsDisposedAreReportedAsItsAccessors(string wrapper, string shape)
    {
        var (source, accessors) = Source(shape);
        var query = Observe(ElementObservation.Observer(false), wrapper, source);
        var subscribed = accessors.Subscribed;
        Assert.AreNotEqual(0, subscribed.Count, "the query subscribed to nothing of its source, so this row does not try what it is for");
        var onPurpose = new ThrownOnPurpose(ObserverFaultKind.EventAccessor);
        accessors.RefuseRemoval(onPurpose);
        using (var reported = onPurpose.Expect())
            onPurpose.AssertReported(reported, Caught(query.Dispose), "the disposal", subscribed.Count);
        CollectionAssert.AreEquivalent(subscribed.ToList(), accessors.RemovalsTried.ToList(), "the query did not try to let go of every event of its source it subscribed to");
    }

    /// <summary>
    /// A query over a source announcing only the changing and change of its properties, whose second accessor refuses a handler as the query is built, throws what it refused to the call building it and is left holding no handler of the source
    /// </summary>
    [TestMethod]
    [DataRow("list", "properties")]
    [DataRow("generic list", "properties")]
    [DataRow("read-only list", "properties")]
    [DataRow("read-only dictionary", "dictionary properties")]
    public void ASourceRefusingItsSecondHandlerAsTheQueryIsBuiltIsLeftHoldingNone(string wrapper, string shape)
    {
        var (source, accessors) = Source(shape);
        var onPurpose = new ThrownOnPurpose(ObserverFaultKind.EventAccessor);
        accessors.RefuseAdding(nameof(INotifyPropertyChanged.PropertyChanged), onPurpose);
        var thrown = Caught(() => Observe(ElementObservation.Observer(false), wrapper, source).Dispose());
        Assert.AreEqual(1, onPurpose.Thrown.Count, "the source refused no handler, so this row does not try what it is for");
        Assert.AreSame(onPurpose.Thrown[0], thrown, $"the build did not throw what the source refused: {thrown?.GetType().Name}: {thrown?.Message}");
        Assert.AreEqual(0, accessors.Subscribed.Count, $"the source was left holding handlers of a query whose build failed: {string.Join(", ", accessors.Subscribed)}");
    }

    /// <summary>
    /// An inner collection refusing a handler
    /// </summary>
    public sealed class RefusingInner :
        Collection<int>,
        INotifyCollectionChanged
    {
        internal RefusingInner(ThrownOnPurpose onPurpose) :
            base([7]) =>
            this.onPurpose = onPurpose;

        readonly ThrownOnPurpose onPurpose;

        public event NotifyCollectionChangedEventHandler? CollectionChanged
        {
            add => throw onPurpose.Keep(new InvalidOperationException("the inner collection refuses a handler"), this);
            remove { }
        }
    }

    /// <summary>
    /// A flattening whose source gains an inner collection refusing a handler reports each refusal as that collection's accessor's, naming it, throws nothing into the change, and holds what the inner collection does; the flattening and the observation of the projection each ask the collection for a handler
    /// </summary>
    [TestMethod]
    public void AFlatteningGainingAnInnerCollectionRefusingAHandlerReportsItAsItsAccessors()
    {
        var source = new ObservableRangeCollection<IEnumerable<int>>([new List<int> { 1 }]);
        using var sourceQuery = ElementObservation.Observer(false).ObserveReadOnlyList(source);
        using var query = sourceQuery.ObserveSelectMany(inner => inner);
        var onPurpose = new ThrownOnPurpose(ObserverFaultKind.EventAccessor);
        using (var reported = onPurpose.Expect())
            onPurpose.AssertReported(reported, Caught(() => source.Add(new RefusingInner(onPurpose))), "the addition");
        Assert.AreEqual("1,7", string.Join(",", query), "the flattening does not hold what its source does");
    }

    /// <summary>
    /// An element counting the times it is asked whether it equals another, whose reading faults while its number is negative
    /// </summary>
    public sealed class Counted(string label, int number) :
        INotifyPropertyChanged
    {
        int equalsCalls;
        int number = number;

        public int EqualsCalls =>
            Volatile.Read(ref equalsCalls);

        public string Label { get; } = label;

        public int Number
        {
            get => number;
            set
            {
                number = value;
                PropertyChanged?.Invoke(this, new(nameof(Number)));
                PropertyChanged?.Invoke(this, new(nameof(Reading)));
            }
        }

        public int Reading =>
            number < 0 ? throw new InvalidOperationException($"{Label} is negative") : number;

        public event PropertyChangedEventHandler? PropertyChanged;

        public override bool Equals(object? obj)
        {
            Interlocked.Increment(ref equalsCalls);
            return ReferenceEquals(this, obj);
        }

        public override int GetHashCode() =>
            Label.GetHashCode(StringComparison.Ordinal);

        public override string ToString() =>
            Label;
    }

    /// <summary>
    /// An element no element can be cast to <see cref="Counted"/> from, counting the times it is asked whether it equals another
    /// </summary>
    public sealed class Uncastable
    {
        int equalsCalls;

        public int EqualsCalls =>
            Volatile.Read(ref equalsCalls);

        public override bool Equals(object? obj)
        {
            Interlocked.Increment(ref equalsCalls);
            return ReferenceEquals(this, obj);
        }

        public override int GetHashCode() =>
            0;
    }

    /// <summary>
    /// A query whose elements fault, change their faults, stop faulting and leave, keeps its fault right, holding no fault once none of its elements faults, without ever asking an element whether it equals another
    /// </summary>
    [TestMethod]
    [DataRow("where", false)]
    [DataRow("where", true)]
    [DataRow("select", false)]
    [DataRow("select", true)]
    public void AQueryKeepingTheFaultsOfItsElementsNeverAsksOneWhetherItEqualsAnother(string kind, bool observesElementsDirectly)
    {
        var a = new Counted("a", 1);
        var p = new Counted("p", -1);
        var q = new Counted("q", -2);
        var source = new ObservableRangeCollection<Counted>([a, p, q]);
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        IObservableQuery query = kind == "where" ? sourceQuery.ObserveWhere(counted => counted.Reading > 0) : sourceQuery.ObserveSelect(counted => counted.Reading);
        using (query)
        {
            Exception? fault() =>
                query is IObservableCollectionQuery<Counted> filtered ? filtered.OperationFault : ((IObservableCollectionQuery<int>)query).OperationFault;
            Assert.IsNotNull(fault(), "no element faulted, so this row does not try what it is for");
            var r = new Counted("r", -4);
            var elements = new[] { a, p, q, r };
            var before = elements.Sum(element => element.EqualsCalls);
            p.Number = 2;
            q.Number = -3;
            source.Add(r);
            source.RemoveAt(3);
            source.RemoveAt(2);
            var asked = elements.Sum(element => element.EqualsCalls) - before;
            Assert.AreEqual(0, asked, "the query asked its elements whether they equal another as it kept their faults");
            Assert.IsNull(fault(), "the query kept a fault though none of its elements faults");
            Assert.AreEqual(kind == "where" ? "a,p" : "1,2", kind == "where" ? string.Join(",", (IEnumerable<Counted>)query) : string.Join(",", (IEnumerable<int>)query), "the query does not hold what its source does");
        }
    }

    /// <summary>
    /// A cast whose source loses an element which could not be cast keeps its fault right, holding none once no element faults, without asking that element whether it equals another
    /// </summary>
    [TestMethod]
    public void ACastLosingAnElementItCouldNotCastNeverAsksItWhetherItEqualsAnother()
    {
        var uncastable = new Uncastable();
        var source = new ObservableRangeCollection<object>([new Counted("a", 1), uncastable]);
        using var sourceQuery = ElementObservation.Observer(false).ObserveReadOnlyList(source);
        using var query = sourceQuery.ObserveCast<Counted>();
        Assert.IsNotNull(query.OperationFault, "no element faulted, so this row does not try what it is for");
        var before = uncastable.EqualsCalls;
        source.RemoveAt(1);
        Assert.AreEqual(0, uncastable.EqualsCalls - before, "the cast asked an element whether it equals another as it kept its fault");
        Assert.IsNull(query.OperationFault, "the cast kept a fault though none of its elements faults");
    }

    /// <summary>
    /// A key whose hashing, equality and ordering throw once it is armed, keeping each throw
    /// </summary>
    public sealed class Touchy(int value) :
        IComparable
    {
        readonly List<Exception> thrown = [];

        public bool Armed { get; set; }

        public IReadOnlyList<Exception> Thrown
        {
            get
            {
                lock (thrown)
                    return [.. thrown];
            }
        }

        public int Value { get; } = value;

        Exception Throw(string what)
        {
            var exception = new InvalidOperationException($"{Value}'s {what} threw");
            lock (thrown)
                thrown.Add(exception);
            return exception;
        }

        public int CompareTo(object? obj) =>
            Armed || obj is Touchy { Armed: true } ? throw Throw(nameof(CompareTo)) : Value.CompareTo((obj as Touchy)?.Value ?? 0);

        public override bool Equals(object? obj) =>
            Armed || obj is Touchy { Armed: true } ? throw Throw(nameof(Equals)) : obj is Touchy other && other.Value == Value;

        public override int GetHashCode() =>
            Armed ? throw Throw(nameof(GetHashCode)) : Value;
    }

    /// <summary>
    /// An element holding a key
    /// </summary>
    public sealed class Holding(Touchy key)
    {
        public Touchy Key { get; } = key;
    }

    static bool FaultsElement(Exception? fault, Func<object?, bool> isElement, IReadOnlyList<Exception> thrown) =>
        fault switch
        {
            EvaluationFaultException evaluationFault => isElement(evaluationFault.Element) && thrown.Any(exception => ReferenceEquals(exception, evaluationFault.InnerException)),
            AggregateException aggregateException => aggregateException.InnerExceptions.Any(inner => FaultsElement(inner, isElement, thrown)),
            _ => false
        };

    /// <summary>
    /// A query keeping a table keyed by what the consumer's code hashes, compares or orders, whose source gains an element whose key's code throws there, faults that element rather than throwing into the change or reporting what the key's code threw; a cache of child queries keyed by the consumer's object lets go of the child without asking the object again
    /// </summary>
    [TestMethod]
    [DataRow("group by", IgnoreMessage = "waits for 10.0, which removes the queries observing each element, and for groupings, lookups and queries of dictionaries to be rebuilt to observe their elements themselves")]
    [DataRow("to lookup", IgnoreMessage = "waits for 10.0, which removes the queries observing each element, and for groupings, lookups and queries of dictionaries to be rebuilt to observe their elements themselves")]
    [DataRow("distinct", IgnoreMessage = "waits for the release which has every query fault the element whose own equality, hashing or comparison throws")]
    [DataRow("max", IgnoreMessage = "waits for the release which has every query fault the element whose own equality, hashing or comparison throws")]
    [DataRow("to dictionary", IgnoreMessage = "waits for 10.0, which removes the queries observing each element, and for groupings, lookups and queries of dictionaries to be rebuilt to observe their elements themselves")]
    [DataRow("dictionary select", IgnoreMessage = "waits for 10.0, which removes the queries observing each element, and for groupings, lookups and queries of dictionaries to be rebuilt to observe their elements themselves")]
    [DataRow("append cache", IgnoreMessage = "waits for the release whose caches of queries let go of an object without running its code")]
    public void ATableKeyedByWhatTheConsumersCodeHashesFaultsTheElementWhoseCodeThrew(string kind)
    {
        var collectionObserver = ElementObservation.Observer(false);
        var touchy = new Touchy(3);
        if (kind == "append cache")
        {
            var appended = new ObservableRangeCollection<Touchy>([new Touchy(1)]);
            using var appendedQuery = collectionObserver.ObserveReadOnlyList(appended);
            var appending = appendedQuery.ObserveAppend(touchy);
            touchy.Armed = true;
            var disposalThrew = Caught(appending.Dispose);
            Assert.IsNull(disposalThrew, $"letting go of the appending threw {disposalThrew?.GetType().Name}: {disposalThrew?.Message}");
            Assert.AreEqual(0, touchy.Thrown.Count, "the cache asked the appended element's code again as it let go of the appending");
            return;
        }
        if (kind == "dictionary select")
        {
            var dictionary = new ObservableDictionary<int, Touchy>(new Dictionary<int, Touchy> { [1] = new(1), [2] = new(2) });
            using var dictionaryQuery = collectionObserver.ObserveReadOnlyDictionary(dictionary);
            using var selected = dictionaryQuery.ObserveSelect((key, value) => value, (key, value) => key);
            touchy.Armed = true;
            var threw = Caught(() => dictionary.Add(3, touchy));
            Assert.IsNull(threw, $"the source's change threw {threw?.GetType().Name}: {threw?.Message}");
            Assert.AreNotEqual(0, touchy.Thrown.Count, "the key's code was never asked, so this row does not try what it is for");
            Assert.IsTrue(FaultsElement(selected.OperationFault, element => element is 3 || element is KeyValuePair<int, Touchy> { Key: 3 }, touchy.Thrown), $"the query did not fault the entry whose projected key's code threw: {selected.OperationFault}");
            Assert.AreEqual(2, selected.Count, "the query does not hold the entries whose code did not throw");
            return;
        }
        if (kind == "distinct")
        {
            var keys = new ObservableRangeCollection<Touchy>([new Touchy(1), new Touchy(2)]);
            using var keysQuery = collectionObserver.ObserveReadOnlyList(keys);
            using var distinct = keysQuery.ObserveDistinct();
            touchy.Armed = true;
            var threw = Caught(() => keys.Add(touchy));
            Assert.IsNull(threw, $"the source's change threw {threw?.GetType().Name}: {threw?.Message}");
            Assert.AreNotEqual(0, touchy.Thrown.Count, "the element's code was never asked, so this row does not try what it is for");
            Assert.IsTrue(FaultsElement(distinct.OperationFault, element => ReferenceEquals(element, touchy), touchy.Thrown), $"the query did not fault the element whose code threw: {distinct.OperationFault}");
            return;
        }
        var source = new ObservableRangeCollection<Holding>([new Holding(new Touchy(1)), new Holding(new Touchy(2))]);
        using var sourceQuery = collectionObserver.ObserveReadOnlyList(source);
        var arriving = new Holding(touchy);
        Func<Exception?> fault;
        IDisposable query;
        switch (kind)
        {
            case "group by":
                var grouped = sourceQuery.ObserveGroupBy(holding => holding.Key);
                (query, fault) = (grouped, () => grouped.OperationFault);
                break;
            case "to lookup":
                var lookup = sourceQuery.ObserveToLookup(holding => holding.Key);
                (query, fault) = (lookup, () => lookup.OperationFault);
                break;
            case "max":
                var max = sourceQuery.ObserveMax(holding => holding.Key);
                (query, fault) = (max, () => max.Evaluation.Fault);
                break;
            case "to dictionary":
                var keyed = sourceQuery.ObserveToDictionary(holding => holding.Key);
                (query, fault) = (keyed, () => keyed.OperationFault);
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(kind), kind, "no such kind");
        }
        using (query)
        {
            touchy.Armed = true;
            var threw = Caught(() => source.Add(arriving));
            Assert.IsNull(threw, $"the source's change threw {threw?.GetType().Name}: {threw?.Message}");
            Assert.AreNotEqual(0, touchy.Thrown.Count, "the key's code was never asked, so this row does not try what it is for");
            Assert.IsTrue(FaultsElement(fault(), element => ReferenceEquals(element, arriving), touchy.Thrown), $"the query did not fault the element whose key's code threw: {fault()}");
        }
    }

    /// <summary>
    /// A query building an observation of each element which keeps one entry for every occurrence of an element, whose element refused its handler as it first arrived and changed while unheard, follows the element once another occurrence of it arrives and its handler is added, as design 13.3(d) has it: the arrival tries the refused handler again though the query builds nothing for the occurrence
    /// </summary>
    [TestMethod]
    [DataRow("group by")]
    [DataRow("to lookup")]
    [DataRow("order by")]
    public void AQueryKeepingOneEntryForEveryOccurrenceHearsARefusingElementOnceAnotherOccurrenceArrives(string kind)
    {
        using var reported = UnhandledReports.Expect(report => report.Kind == ObserverFaultKind.EventAccessor);
        var source = new ObservableRangeCollection<QueryConstructionPastThrows.Fragile>([new QueryConstructionPastThrows.Fragile(5)]);
        using var sourceQuery = ElementObservation.Observer(false).ObserveReadOnlyList(source);
        IDisposable query = kind switch
        {
            "group by" => sourceQuery.ObserveGroupBy(fragile => fragile.Rank > 3),
            "to lookup" => sourceQuery.ObserveToLookup(fragile => fragile.Rank > 3),
            _ => sourceQuery.ObserveOrderBy(fragile => (IComparable)fragile.Rank)
        };
        string Held() =>
            kind switch
            {
                "group by" => string.Join(";", ((IEnumerable<IObservableGrouping<bool, QueryConstructionPastThrows.Fragile>>)query).OrderBy(grouping => grouping.Key).Select(grouping => $"{grouping.Key}:{string.Join(",", grouping.Select(fragile => fragile.Rank))}")),
                "to lookup" => string.Join(";", new[] { false, true }.Select(key => $"{key}:{string.Join(",", (((IObservableLookupQuery<bool, QueryConstructionPastThrows.Fragile>)query).TryGetValue(key, out var grouping) ? grouping.Select(fragile => fragile.Rank) : []))}")),
                _ => string.Join(",", ((IEnumerable<QueryConstructionPastThrows.Fragile>)query).Select(fragile => fragile.Rank))
            };
        string Expected() =>
            kind switch
            {
                "group by" => string.Join(";", source.GroupBy(fragile => fragile.Rank > 3).OrderBy(grouping => grouping.Key).Select(grouping => $"{grouping.Key}:{string.Join(",", grouping.Select(fragile => fragile.Rank))}")),
                "to lookup" => string.Join(";", new[] { false, true }.Select(key => $"{key}:{string.Join(",", source.Where(fragile => fragile.Rank > 3 == key).Select(fragile => fragile.Rank))}")),
                _ => string.Join(",", source.Select(fragile => fragile.Rank).OrderBy(rank => rank))
            };
        try
        {
            var refusing = new QueryConstructionPastThrows.Fragile(1);
            refusing.ThrowOnNextAdd();
            source.Add(refusing);
            Assert.AreEqual(1, refusing.Refusals.Count, "the element did not refuse its handler, so this row does not try what it is for");
            refusing.Rank = 7;
            source.Add(refusing);
            Assert.AreEqual(Expected(), Held(), "the query does not hold what the element reads once another occurrence arrived and its handler was added");
            refusing.Rank = 2;
            Assert.AreEqual(Expected(), Held(), "the query does not follow the element once its handler was added");
        }
        finally
        {
            query.Dispose();
        }
    }

    /// <summary>
    /// What elements of a value type wrapping one element share: whether their equality and their hash codes throw, and how often each was asked
    /// </summary>
    public sealed class Switches
    {
        int equalsCalls;
        int equalsThrows;
        int hashCalls;
        int hashThrows;

        public int EqualsCalls =>
            Volatile.Read(ref equalsCalls);

        public int HashCalls =>
            Volatile.Read(ref hashCalls);

        public bool EqualsThrows
        {
            get => Volatile.Read(ref equalsThrows) != 0;
            set => Volatile.Write(ref equalsThrows, value ? 1 : 0);
        }

        public bool HashThrows
        {
            get => Volatile.Read(ref hashThrows) != 0;
            set => Volatile.Write(ref hashThrows, value ? 1 : 0);
        }

        internal void Equated()
        {
            Interlocked.Increment(ref equalsCalls);
            if (EqualsThrows)
                throw new InvalidOperationException("the wrapped element's equality threw");
        }

        internal void Hashed()
        {
            Interlocked.Increment(ref hashCalls);
            if (HashThrows)
                throw new InvalidOperationException("the wrapped element's hash code threw");
        }
    }

    /// <summary>
    /// An element of a value type wrapping an element which announces its changes, equal to another wrapping the same element, whose equality and hash code are counted and throw while its switches say
    /// </summary>
    public readonly struct Wrapped(Counted counted, Switches switches) :
        INotifyPropertyChanged,
        IEquatable<Wrapped>
    {
        public Counted Counted { get; } = counted;

        public int Number =>
            Counted?.Number ?? 0;

        public event PropertyChangedEventHandler? PropertyChanged
        {
            add => Counted.PropertyChanged += value;
            remove => Counted.PropertyChanged -= value;
        }

        public bool Equals(Wrapped other)
        {
            switches?.Equated();
            return ReferenceEquals(Counted, other.Counted);
        }

        public override bool Equals(object? obj) =>
            obj is Wrapped other && Equals(other);

        public override int GetHashCode()
        {
            switches?.Hashed();
            return Counted is null ? 0 : RuntimeHelpers.GetHashCode(Counted);
        }
    }

    static IEnumerable<Exception> FaultsOf(Exception? fault) =>
        fault switch
        {
            EvaluationFaultException { InnerException: { } inner } => [inner],
            AggregateException aggregate => aggregate.InnerExceptions.SelectMany(FaultsOf),
            _ => []
        };

    /// <summary>
    /// A projection of elements of a value type, whose element's equality or hash code throws as an occurrence of it arrives and is attached to what it announces, faults that occurrence and throws nothing into the change, whether its observation of each element subscribes directly or through the graph
    /// </summary>
    [TestMethod]
    [DataRow("equality", true)]
    [DataRow("hash code", true)]
    [DataRow("equality", false)]
    [DataRow("hash code", false)]
    public void AValueTypeElementWhoseCodeThrowsAsAnOccurrenceAttachesFaultsThatOccurrence(string code, bool useDirectSubscription)
    {
        var switches = new Switches();
        var counted = new Counted("w", 3);
        var source = new ObservableRangeCollection<Wrapped>([new Wrapped(counted, switches)]);
        using var sourceQuery = new CollectionObserver(ExpressionObserverHelpers.Create(useDirectSubscription, new ExpressionObserverOptions { ObservesElementsDirectly = false })).ObserveReadOnlyList(source);
        using var query = sourceQuery.ObserveSelect(wrapped => wrapped.Number);
        var asked = code == "equality" ? switches.EqualsCalls : switches.HashCalls;
        if (code == "equality")
            switches.EqualsThrows = true;
        else
            switches.HashThrows = true;
        var thrown = Caught(() => source.Add(new Wrapped(counted, switches)));
        switches.EqualsThrows = false;
        switches.HashThrows = false;
        Assert.IsNull(thrown, $"the change threw {thrown?.GetType().Name}: {thrown?.Message}");
        Assert.AreNotEqual(asked, code == "equality" ? switches.EqualsCalls : switches.HashCalls, $"the element's {code} was never asked, so this row does not try what it is for");
        Assert.IsTrue(FaultsElement(query.OperationFault, element => element is Wrapped, [.. FaultsOf(query.OperationFault)]), $"the query did not fault the occurrence whose {code} threw: {query.OperationFault}");
    }

    /// <summary>
    /// A projection of elements of a value type, two occurrences of whose element are heard, lets go of what it attached to the element without asking the element for its equality or its hash code, so that code of the consumer's which throws by then runs nowhere in the teardown
    /// </summary>
    [TestMethod]
    public void AValueTypeElementsRecordIsLetGoOfWithoutRunningTheElementsEqualityOrHashCode()
    {
        var switches = new Switches();
        var counted = new Counted("w", 3);
        var source = new ObservableRangeCollection<Wrapped>([new Wrapped(counted, switches), new Wrapped(counted, switches)]);
        var sourceQuery = ElementObservation.Observer(false).ObserveReadOnlyList(source);
        var query = sourceQuery.ObserveSelect(wrapped => wrapped.Number);
        counted.Number = 4;
        Assert.AreEqual("4,4", string.Join(",", query), "the projection does not follow both occurrences, so this row does not try what it is for");
        switches.EqualsThrows = true;
        switches.HashThrows = true;
        var equalsBefore = switches.EqualsCalls;
        var hashBefore = switches.HashCalls;
        var thrown = Caught(() =>
        {
            query.Dispose();
            sourceQuery.Dispose();
        });
        switches.EqualsThrows = false;
        switches.HashThrows = false;
        Assert.IsNull(thrown, $"the teardown threw {thrown?.GetType().Name}: {thrown?.Message}");
        Assert.AreEqual(equalsBefore, switches.EqualsCalls, "the teardown asked the element whether it equals another");
        Assert.AreEqual(hashBefore, switches.HashCalls, "the teardown asked the element for its hash code");
    }

    /// <summary>
    /// An element of a value type whose equality casts what it is given, as such equality commonly does
    /// </summary>
    public readonly struct Casting(int value) :
        IEquatable<Casting>
    {
        public int Value { get; } = value;

        public bool Equals(Casting other) =>
            other.Value == Value;

        public override bool Equals(object? obj) =>
            Equals((Casting)obj!);

        public override int GetHashCode() =>
            Value;
    }

    /// <summary>
    /// A projection observing its elements through the graph, beside a query on the same observer whose element refused its handler, takes the arrival of an element of a value type whose equality casts what it is given, throwing nothing and reporting nothing, as no record the registries keep of a refused object of another type is compared with it (R3)
    /// </summary>
    [TestMethod]
    public void AValueTypeElementArrivingWhileAnotherObjectIsRefusedIsNotComparedWithIt()
    {
        var collectionObserver = new CollectionObserver(ExpressionObserverHelpers.Create(false, new ExpressionObserverOptions { ObservesElementsDirectly = false }));
        var refusing = new QueryConstructionPastThrows.Fragile(1);
        var fragiles = new ObservableRangeCollection<QueryConstructionPastThrows.Fragile>();
        using var fragilesQuery = collectionObserver.ObserveReadOnlyList(fragiles);
        using var ranks = fragilesQuery.ObserveSelect(fragile => fragile.Rank);
        using (UnhandledReports.Expect(report => report.Kind == ObserverFaultKind.EventAccessor))
        {
            refusing.ThrowOnNextAdd();
            fragiles.Add(refusing);
        }
        Assert.AreEqual(1, refusing.Refusals.Count, "the element did not refuse its handler, so this row does not try what it is for");
        var castings = new ObservableRangeCollection<Casting>([new Casting(1)]);
        using var castingsQuery = collectionObserver.ObserveReadOnlyList(castings);
        using var values = castingsQuery.ObserveSelect(casting => casting.Value);
        var thrown = Caught(() => castings.Add(new Casting(2)));
        Assert.IsNull(thrown, $"the arrival threw {thrown?.GetType().Name}: {thrown?.Message}");
        Assert.AreEqual("1,2", string.Join(",", values), "the projection does not hold what its source does");
    }

    /// <summary>
    /// An element whose reading throws one exception shared by every such element while its number is negative
    /// </summary>
    public sealed class Sharing(string label, int number) :
        INotifyPropertyChanged
    {
        static readonly InvalidOperationException shared = new("a shared fault");

        public string Label { get; } = label;

        public int Reading =>
            number < 0 ? throw shared : number;

        public event PropertyChangedEventHandler? PropertyChanged
        {
            add { }
            remove { }
        }

        public override string ToString() =>
            Label;
    }

    /// <summary>
    /// A query two of whose elements fault with one exception instance, losing the second, keeps the first's fault as its own, since an entry of the fault list is the fault of the element it names and not of whichever element threw the same instance (R8)
    /// </summary>
    [TestMethod]
    [DataRow("where", false)]
    [DataRow("where", true)]
    [DataRow("select", false)]
    [DataRow("select", true)]
    public void AQueryLosingOneOfTwoElementsFaultingWithOneExceptionKeepsTheOthersFault(string kind, bool observesElementsDirectly)
    {
        var first = new Sharing("first", -1);
        var second = new Sharing("second", -2);
        var source = new ObservableRangeCollection<Sharing>([first, second]);
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        IObservableQuery query = kind == "where" ? sourceQuery.ObserveWhere(sharing => sharing.Reading > 0) : sourceQuery.ObserveSelect(sharing => sharing.Reading);
        using (query)
        {
            Exception? fault() =>
                query is IObservableCollectionQuery<Sharing> filtered ? filtered.OperationFault : ((IObservableCollectionQuery<int>)query).OperationFault;
            source.RemoveAt(1);
            Assert.IsTrue(fault() is EvaluationFaultException { Element: Sharing remaining } && ReferenceEquals(remaining, first), $"the query does not hold the remaining element's fault: {fault()}");
        }
    }

    /// <summary>
    /// An element of a value type whose reading throws one exception shared by every such element while its number is negative, and whose equality throws
    /// </summary>
    public readonly struct SharingValue(string label, int number) :
        INotifyPropertyChanged
    {
        static readonly InvalidOperationException shared = new("a shared fault");

        public string Label { get; } = label;

        public int Reading =>
            number < 0 ? throw shared : number;

        public event PropertyChangedEventHandler? PropertyChanged
        {
            add { }
            remove { }
        }

        public override bool Equals(object? obj) =>
            throw new InvalidOperationException($"{Label}'s Equals threw");

        public override int GetHashCode() =>
            number;

        public override string ToString() =>
            Label;
    }

    /// <summary>
    /// A query two of whose elements of a value type fault with one exception instance, losing the second, keeps the first's fault as its own without running the elements' equality, since an entry of the fault list is found by the occurrence the query owns and not by comparing elements (R8)
    /// </summary>
    [TestMethod]
    [DataRow("where", false)]
    [DataRow("where", true)]
    [DataRow("select", false)]
    [DataRow("select", true)]
    public void AQueryLosingOneOfTwoValueTypeElementsFaultingWithOneExceptionKeepsTheOthersFaultWithoutComparingThem(string kind, bool observesElementsDirectly)
    {
        var source = new ObservableRangeCollection<SharingValue>([new SharingValue("first", -1), new SharingValue("second", -2)]);
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        IObservableQuery query = kind == "where" ? sourceQuery.ObserveWhere(sharing => sharing.Reading > 0) : sourceQuery.ObserveSelect(sharing => sharing.Reading);
        using (query)
        {
            Exception? fault() =>
                query is IObservableCollectionQuery<SharingValue> filtered ? filtered.OperationFault : ((IObservableCollectionQuery<int>)query).OperationFault;
            var thrown = Caught(() => source.RemoveAt(1));
            Assert.IsNull(thrown, $"losing the element threw {thrown?.GetType().Name}: {thrown?.Message}");
            Assert.IsTrue(fault() is EvaluationFaultException { Element: SharingValue remaining } && remaining.Label == "first", $"the query does not hold the remaining element's fault: {fault()}");
        }
    }

    /// <summary>
    /// An element which raises nothing itself and leads to the object it carries, which is what notifies
    /// </summary>
    public sealed class Carrier(QueryConstructionPastThrows.Fragile owner, string label)
    {
        public string Label { get; } = label;

        public QueryConstructionPastThrows.Fragile Owner { get; } = owner;
    }

    /// <summary>
    /// A query keeping one entry for every occurrence of an element, of a value type, which refused its handler as it first arrived and changed while unheard, follows the element once another occurrence of it arrives, as design 13.3(d) has it, though the registries hold the record of a value-type object apart from the others (R1)
    /// </summary>
    [TestMethod]
    [DataRow("group by", false)]
    [DataRow("group by", true)]
    [DataRow("to lookup", false)]
    [DataRow("to lookup", true)]
    [DataRow("order by", false)]
    [DataRow("order by", true)]
    [DataRow("to dictionary", false)]
    [DataRow("to dictionary", true)]
    public void AQueryKeepingOneEntryForEveryOccurrenceHearsARefusingValueTypeElementOnceAnotherOccurrenceArrives(string kind, bool useDirectSubscription) =>
        HearsARefusingObjectOnceAnotherOccurrenceArrives(kind, useDirectSubscription, (owner, label) => new QueryConstructionPastThrows.Labeled(owner, label), labeled => labeled.Label, labeled => labeled.Owner, sourceQuery => kind switch
        {
            "group by" => sourceQuery.ObserveGroupBy(labeled => labeled.Rank > 3),
            "to lookup" => sourceQuery.ObserveToLookup(labeled => labeled.Rank > 3),
            "order by" => sourceQuery.ObserveOrderBy(labeled => (IComparable)labeled.Rank),
            _ => sourceQuery.ObserveToDictionary(labeled => labeled.Label, labeled => labeled.Rank)
        });

    /// <summary>
    /// A query keeping one entry for every occurrence of an element, whose key reads an object the element leads to which refused its handler as the element first arrived and changed while unheard, follows that object once another occurrence of the element arrives, as design 13.3(d) has it, though the object which refused is not the element (R2)
    /// </summary>
    [TestMethod]
    [DataRow("group by", false)]
    [DataRow("group by", true)]
    [DataRow("to lookup", false)]
    [DataRow("to lookup", true)]
    [DataRow("order by", false)]
    [DataRow("order by", true)]
    [DataRow("to dictionary", false)]
    [DataRow("to dictionary", true)]
    public void AQueryKeepingOneEntryForEveryOccurrenceHearsARefusingObjectTheElementLeadsToOnceAnotherOccurrenceArrives(string kind, bool useDirectSubscription) =>
        HearsARefusingObjectOnceAnotherOccurrenceArrives(kind, useDirectSubscription, (owner, label) => new Carrier(owner, label), carrier => carrier.Label, carrier => carrier.Owner, sourceQuery => kind switch
        {
            "group by" => sourceQuery.ObserveGroupBy(carrier => carrier.Owner.Rank > 3),
            "to lookup" => sourceQuery.ObserveToLookup(carrier => carrier.Owner.Rank > 3),
            "order by" => sourceQuery.ObserveOrderBy(carrier => (IComparable)carrier.Owner.Rank),
            _ => sourceQuery.ObserveToDictionary(carrier => carrier.Label, carrier => carrier.Owner.Rank)
        });

    static void HearsARefusingObjectOnceAnotherOccurrenceArrives<T>(string kind, bool useDirectSubscription, Func<QueryConstructionPastThrows.Fragile, string, T> make, Func<T, string> label, Func<T, QueryConstructionPastThrows.Fragile> owner, Func<IObservableCollectionQuery<T>, IDisposable> observe)
    {
        using var reported = UnhandledReports.Expect(report => report.Kind == ObserverFaultKind.EventAccessor);
        var source = new ObservableRangeCollection<T>([make(new QueryConstructionPastThrows.Fragile(5), "a")]);
        using var sourceQuery = new CollectionObserver(ExpressionObserverHelpers.Create(useDirectSubscription)).ObserveReadOnlyList(source);
        var query = observe(sourceQuery);
        string Held() =>
            kind switch
            {
                "group by" => string.Join(";", ((IEnumerable<IObservableGrouping<bool, T>>)query).OrderBy(grouping => grouping.Key).Select(grouping => $"{grouping.Key}:{string.Join(",", grouping.Select(element => owner(element).Rank))}")),
                "to lookup" => string.Join(";", new[] { false, true }.Select(key => $"{key}:{string.Join(",", (((IObservableLookupQuery<bool, T>)query).TryGetValue(key, out var grouping) ? grouping.Select(element => owner(element).Rank) : []))}")),
                "order by" => string.Join(",", ((IEnumerable<T>)query).Select(element => owner(element).Rank)),
                _ => string.Join(",", ((IEnumerable<KeyValuePair<string, int>>)query).OrderBy(pair => pair.Key, StringComparer.Ordinal).Select(pair => $"{pair.Key}:{pair.Value}"))
            };
        string Expected() =>
            kind switch
            {
                "group by" => string.Join(";", source.GroupBy(element => owner(element).Rank > 3).OrderBy(grouping => grouping.Key).Select(grouping => $"{grouping.Key}:{string.Join(",", grouping.Select(element => owner(element).Rank))}")),
                "to lookup" => string.Join(";", new[] { false, true }.Select(key => $"{key}:{string.Join(",", source.Where(element => owner(element).Rank > 3 == key).Select(element => owner(element).Rank))}")),
                "order by" => string.Join(",", source.Select(element => owner(element).Rank).OrderBy(rank => rank)),
                _ => string.Join(",", source.GroupBy(label).OrderBy(grouping => grouping.Key, StringComparer.Ordinal).Select(grouping => $"{grouping.Key}:{owner(grouping.First()).Rank}"))
            };
        try
        {
            var refusingOwner = new QueryConstructionPastThrows.Fragile(1);
            var refusing = make(refusingOwner, "b");
            refusingOwner.ThrowOnNextAdd();
            source.Add(refusing);
            Assert.AreEqual(1, refusingOwner.Refusals.Count, "the object did not refuse its handler, so this row does not try what it is for");
            refusingOwner.Rank = 7;
            source.Add(refusing);
            Assert.AreEqual(Expected(), Held(), "the query does not hold what the element reads once another occurrence arrived and its handler was added");
            refusingOwner.Rank = 2;
            Assert.AreEqual(Expected(), Held(), "the query does not follow the element once its handler was added");
        }
        finally
        {
            query.Dispose();
        }
    }

    /// <summary>
    /// An ordering or a dictionary of elements of a value type lets an element leave without running its equality or hash code, finding the leaving element's entry by its place, since neither query's meaning needs the element's equality and finding a leaving element's bookkeeping is the query's own business
    /// </summary>
    [TestMethod]
    [DataRow("order by", false)]
    [DataRow("order by", true)]
    [DataRow("to dictionary", false)]
    [DataRow("to dictionary", true)]
    public void AQueryKeepingAnEntryForEachElementOfAValueTypeLetsAnElementLeaveWithoutRunningItsEqualityOrHashCode(string kind, bool useDirectSubscription)
    {
        var switches = new Switches();
        var staying = new Counted("s", 3);
        var leaving = new Counted("l", 5);
        var source = new ObservableRangeCollection<Wrapped>([new Wrapped(staying, switches), new Wrapped(leaving, switches)]);
        using var sourceQuery = new CollectionObserver(ExpressionObserverHelpers.Create(useDirectSubscription)).ObserveReadOnlyList(source);
        IDisposable query = kind == "order by" ? sourceQuery.ObserveOrderBy(wrapped => (IComparable)wrapped.Number) : sourceQuery.ObserveToDictionary(wrapped => wrapped.Number);
        string Held() =>
            kind == "order by" ? string.Join(",", ((IEnumerable<Wrapped>)query).Select(wrapped => wrapped.Number)) : string.Join(",", ((IEnumerable<KeyValuePair<int, Wrapped>>)query).Select(pair => pair.Key).OrderBy(key => key));
        using (query)
        {
            Assert.AreEqual("3,5", Held(), "the query does not hold both elements, so this row does not try what it is for");
            switches.EqualsThrows = true;
            switches.HashThrows = true;
            var equalsBefore = switches.EqualsCalls;
            var hashBefore = switches.HashCalls;
            var thrown = Caught(() => source.RemoveAt(1));
            switches.EqualsThrows = false;
            switches.HashThrows = false;
            Assert.IsNull(thrown, $"the removal threw {thrown?.GetType().Name}: {thrown?.Message}");
            Assert.AreEqual(equalsBefore, switches.EqualsCalls, "letting the element leave asked it whether it equals another");
            Assert.AreEqual(hashBefore, switches.HashCalls, "letting the element leave asked it for its hash code");
            Assert.AreEqual("3", Held(), "the query does not hold what its source does once the element left");
        }
    }
}
