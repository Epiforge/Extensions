namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// Queries whose first read of their source runs code of the consumer's, a getter, a key or value selector, a comparer or an accumulator, which changes the source from within that read; each query holds what its source makes once it has been built
/// </summary>
[TestClass]
public class ChangesMadeByTheFirstRead
{
    /// <summary>
    /// An element whose value, the first time it is read once armed, does what the test asks; its weight and name are read without doing anything
    /// </summary>
    public sealed class Item(string name, int value)
    {
        Action? onNextValueRead;

        public string Name =>
            name;

        /// <summary>
        /// Gets or sets what is done each time the value is read
        /// </summary>
        public Action? OnEveryValueRead { get; set; }

        public int Value
        {
            get
            {
                Interlocked.Exchange(ref onNextValueRead, null)?.Invoke();
                OnEveryValueRead?.Invoke();
                return value;
            }
        }

        public int Weight =>
            value;

        public void OnNextValueRead(Action reading) =>
            onNextValueRead = reading;

        public override string ToString() =>
            name;
    }

    /// <summary>
    /// What is armed to happen once, at the next use of whatever holds it
    /// </summary>
    public sealed class Trigger
    {
        Action? onNextUse;

        public int Zero
        {
            get
            {
                Fire();
                return 0;
            }
        }

        public void Fire() =>
            Interlocked.Exchange(ref onNextUse, null)?.Invoke();

        public void OnNextUse(Action use) =>
            onNextUse = use;
    }

    public sealed class TriggeringEqualityComparer(Trigger trigger) :
        IEqualityComparer<Item>
    {
        public bool Equals(Item? x, Item? y)
        {
            trigger.Fire();
            return ReferenceEquals(x, y);
        }

        public int GetHashCode(Item obj)
        {
            trigger.Fire();
            return obj.Name.GetHashCode(StringComparison.Ordinal);
        }
    }

    public sealed class TriggeringComparer(Trigger trigger) :
        IComparer<Item>
    {
        public int Compare(Item? x, Item? y)
        {
            trigger.Fire();
            return string.CompareOrdinal(x?.Name, y?.Name);
        }
    }

    /// <summary>
    /// A sequence of one value, which the first time it is enumerated once armed does what the test asks
    /// </summary>
    public sealed class TriggeringSequence(Trigger trigger, int value) :
        IEnumerable<int>
    {
        public IEnumerator<int> GetEnumerator()
        {
            trigger.Fire();
            yield return value;
        }

        IEnumerator IEnumerable.GetEnumerator() =>
            GetEnumerator();
    }

    /// <summary>
    /// A sequence which announces no change of its own, but which does what the trigger is armed with as it is counted, indexed or enumerated
    /// </summary>
    public sealed class TriggeringList(Trigger trigger, params Item[] items) :
        IReadOnlyList<Item>
    {
        public Item this[int index]
        {
            get
            {
                trigger.Fire();
                return items[index];
            }
        }

        public int Count
        {
            get
            {
                trigger.Fire();
                return items.Length;
            }
        }

        public IEnumerator<Item> GetEnumerator()
        {
            trigger.Fire();
            return ((IEnumerable<Item>)items).GetEnumerator();
        }

        IEnumerator IEnumerable.GetEnumerator() =>
            GetEnumerator();
    }

    /// <summary>
    /// A comparer of keys which does what the trigger is armed with as it hashes or compares the key awaited, or any where none is
    /// </summary>
    public sealed class TriggeringKeyComparer(Trigger trigger) :
        IComparer<string>,
        IEqualityComparer<string>
    {
        public string? Awaited { get; set; }

        public int Compare(string? x, string? y)
        {
            Use(x, y);
            return string.CompareOrdinal(x, y);
        }

        public bool Equals(string? x, string? y)
        {
            Use(x, y);
            return string.Equals(x, y, StringComparison.Ordinal);
        }

        public int GetHashCode(string obj)
        {
            Use(obj, obj);
            return obj.GetHashCode(StringComparison.Ordinal);
        }

        void Use(string? x, string? y)
        {
            if (Awaited is not { } awaited || x == awaited || y == awaited)
                trigger.Fire();
        }
    }

    /// <summary>
    /// An amount whose addition does what the trigger of either addend is armed with
    /// </summary>
    public sealed class Amount(Trigger trigger, int value)
    {
        public int Value =>
            value;

        Trigger Trigger { get; } = trigger;

        public static Amount operator +(Amount? left, Amount? right)
        {
            var trigger = (left ?? right)!.Trigger;
            trigger.Fire();
            return new(trigger, (left?.Value ?? 0) + (right?.Value ?? 0));
        }

        public static Amount operator -(Amount? left, Amount? right)
        {
            var trigger = (left ?? right)!.Trigger;
            return new(trigger, (left?.Value ?? 0) - (right?.Value ?? 0));
        }
    }

    /// <summary>
    /// A key which does what the trigger is armed with as it is compared
    /// </summary>
    public sealed class TriggeringKey(Trigger trigger, int value) :
        IComparable
    {
        int Value { get; } = value;

        public int CompareTo(object? obj)
        {
            trigger.Fire();
            return Value.CompareTo(((TriggeringKey)obj!).Value);
        }
    }

    public sealed class Keyed(Trigger trigger, int value)
    {
        public TriggeringKey Key { get; } = new(trigger, value);
    }

    static readonly FieldInfo firstDependentField = typeof(ExpressionObserver).Assembly.GetType("Epiforge.Extensions.Expressions.Observable.Query.ObservableQuery")!.GetField("firstDependent", BindingFlags.Instance | BindingFlags.NonPublic)!;

    static CollectionObserver Observer(bool observesElementsDirectly) =>
        new(new ExpressionObserver(new ExpressionObserverOptions { ObservesElementsDirectly = observesElementsDirectly }));

    static void AssertAdded(int count, int expected) =>
        Assert.AreEqual(expected, count, "the first read did not add to the source, so this row does not try what it is for");

    static string Described<T>(IEnumerable<T> elements) =>
        string.Join(",", elements);

    static string DescribedInOrder<T>(IEnumerable<T> elements) =>
        string.Join(",", elements.Select(element => $"{element}").OrderBy(element => element, StringComparer.Ordinal));

    [TestMethod]
    public void ATransformWhoseGetterAddsIsWhatItsSourceMakes()
    {
        var trigger = new Trigger();
        var source = new ObservableCollection<Item> { new("a", 1), new("b", 2) };
        using var sourceQuery = Observer(false).ObserveReadOnlyList(source);
        using var count = sourceQuery.ObserveCount();
        trigger.OnNextUse(() => source.Add(new Item("c", 7)));
        using var query = count.ObserveTransform(counted => counted + trigger.Zero);
        AssertAdded(source.Count, 3);
        Assert.AreEqual(source.Count, query.Evaluation.Result, $"the transform is not what its source makes, where it faulted with {query.Evaluation.Fault}");
    }

    /// <summary>
    /// Makes the change named to a source of three elements
    /// </summary>
    static void Change(ObservableCollection<Item> source, string change)
    {
        var x = new Item("x", 7);
        switch (change)
        {
            case "add":
                source.Add(x);
                break;
            case "remove":
                source.RemoveAt(2);
                break;
            case "replace":
                source[0] = x;
                break;
            case "move":
                source.Move(2, 0);
                break;
            case "remove and add":
                var removed = source[1];
                source.RemoveAt(1);
                source.Add(removed);
                break;
            case "reset":
                source.Clear();
                source.Add(x);
                break;
        }
    }

    static string DescribedPairs<TKey, TValue>(IEnumerable<KeyValuePair<TKey, TValue>> pairs) =>
        DescribedInOrder(pairs.Select(pair => $"{pair.Key}:{pair.Value}"));

    static string Described<T>(IObservableScalarQuery<T> query) =>
        query.Evaluation.Fault is { } fault ? fault.GetType().Name : $"{query.Evaluation.Result}";

    /// <summary>
    /// Builds the query named, whose first read of its source fires the trigger or reads an element's value, yielding the query and how to describe what it holds and what its source makes
    /// </summary>
    static (IDisposable Query, Func<string> Held, Func<string> Made) Build(string kind, IObservableCollectionQuery<Item> source, IEnumerable<Item> made, Trigger trigger)
    {
        switch (kind)
        {
            case "filter":
                var filter = source.ObserveWhere(item => item.Value != 2);
                return (filter, () => Described(filter), () => Described(made.Where(item => item.Weight != 2)));
            case "projection":
                var projection = source.ObserveSelect(item => item.Value);
                return (projection, () => Described(projection), () => Described(made.Select(item => item.Weight)));
            case "grouping":
                var grouped = source.ObserveGroupBy(item => item.Value);
                return (grouped, () => DescribedInOrder(grouped.Select(grouping => $"{grouping.Key}:{Described(grouping)}")), () => DescribedInOrder(made.GroupBy(item => item.Weight).Select(grouping => $"{grouping.Key}:{Described(grouping)}")));
            case "lookup":
                var lookup = source.ObserveToLookup(item => item.Value);
                return (lookup, () => DescribedInOrder(lookup.Keys.Where(key => lookup.TryGetValue(key, out var grouping) && grouping.Count > 0)), () => DescribedInOrder(made.Select(item => item.Weight)));
            case "dictionary":
                var dictionary = source.ObserveToDictionary(item => item.Value);
                return (dictionary, () => DescribedPairs(dictionary), () => DescribedPairs(made.ToDictionary(item => item.Weight)));
            case "flattening":
                var flattening = source.ObserveSelectMany(item => new TriggeringSequence(trigger, item.Weight));
                return (flattening, () => Described(flattening), () => Described(made.Select(item => item.Weight)));
            case "distinction":
                var distinction = source.ObserveDistinct(new TriggeringEqualityComparer(trigger));
                return (distinction, () => DescribedInOrder(distinction), () => DescribedInOrder(made));
            case "maximum":
                var maximum = source.ObserveMax(new TriggeringComparer(trigger));
                return (maximum, () => Described(maximum), () => $"{made.OrderBy(item => item.Name, StringComparer.Ordinal).Last()}");
            case "aggregate":
                var aggregate = source.ObserveAggregate(() => string.Empty, (joined, item) => joined + item + (trigger.Zero == 0 ? "," : string.Empty), joined => joined);
                return (aggregate, () => Described(aggregate), () => string.Concat(made.Select(item => $"{item},")));
            case "ordering":
                var ordering = source.ObserveOrderBy(item => item.Value);
                return (ordering, () => Described(ordering), () => Described(made.OrderBy(item => item.Weight)));
            default:
                throw new ArgumentException(kind, nameof(kind));
        }
    }

    /// <summary>
    /// The first read of a query changes the source; a projection is tried with every way a collection changes, each of which its source takes a way of its own, a distinction with a reset too, which it takes a way of its own, and the others with a removal, which leaves less to read than there was
    /// </summary>
    [TestMethod]
    [DataRow("projection", "add", false)]
    [DataRow("projection", "remove", false)]
    [DataRow("projection", "replace", false)]
    [DataRow("projection", "move", false)]
    [DataRow("projection", "reset", false)]
    [DataRow("projection", "remove", true)]
    [DataRow("filter", "remove", false)]
    [DataRow("filter", "remove", true)]
    [DataRow("ordering", "remove", true)]
    [DataRow("projection", "remove and add", false)]
    [DataRow("grouping", "remove", false)]
    [DataRow("lookup", "remove", false)]
    [DataRow("dictionary", "remove", false)]
    [DataRow("flattening", "remove", false)]
    [DataRow("distinction", "remove", false)]
    [DataRow("distinction", "reset", false)]
    [DataRow("maximum", "remove", false)]
    [DataRow("aggregate", "remove", false)]
    public void AQueryWhoseFirstReadChangesTheSourceHoldsWhatTheSourceMakes(string kind, string change, bool observesElementsDirectly)
    {
        var trigger = new Trigger();
        var a = new Item("a", 1);
        var source = new ObservableCollection<Item> { a, new("b", 2), new("c", 3) };
        using var sourceQuery = Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        var changesMade = 0;
        void changeOnce()
        {
            if (Interlocked.Exchange(ref changesMade, 1) == 0)
                Change(source, change);
        }
        a.OnNextValueRead(changeOnce);
        trigger.OnNextUse(changeOnce);
        var (query, held, made) = Build(kind, sourceQuery, source, trigger);
        using (query)
        {
            Assert.AreEqual(1, changesMade, "the first read did not change the source, so this row does not try what it is for");
            Assert.AreEqual(made(), held(), "the query does not hold what its source makes");
            source.Add(new Item("y", 9));
            Assert.AreEqual(made(), held(), "the query does not hold what its source makes once the source has changed again");
        }
    }

    /// <summary>
    /// The first read of a query built over a group, which changes under the lock of the query it is a group of, adds to the group
    /// </summary>
    [TestMethod]
    public void AQueryOfAGroupWhoseFirstReadChangesTheGroupHoldsWhatTheGroupMakes()
    {
        var a = new Item("a", 1);
        var source = new ObservableCollection<Item> { a, new("b", 2) };
        using var sourceQuery = Observer(false).ObserveReadOnlyList(source);
        using var groupings = sourceQuery.ObserveGroupBy(item => item.Name.Length);
        a.OnNextValueRead(() => source.Add(new Item("c", 3)));
        using var query = groupings[0].ObserveSelect(item => item.Value);
        AssertAdded(source.Count, 3);
        Assert.AreEqual("1,2,3", Described(query), "the projection does not hold what the group makes");
        source.Remove(a);
        Assert.AreEqual("2,3", Described(query), "the projection does not hold what the group makes once it has changed again");
    }

    /// <summary>
    /// A query reads a concatenation of a sequence which announces its changes and one which does not but which, as it is read, changes the first
    /// </summary>
    [TestMethod]
    [DataRow("cast", false)]
    [DataRow("of type", false)]
    [DataRow("individual changes", false)]
    [DataRow("sync root", false)]
    [DataRow("sync root eventually", false)]
    [DataRow("callback", false)]
    [DataRow("callback eventually", false)]
    [DataRow("context", false)]
    [DataRow("context eventually", false)]
    [DataRow("filter", true)]
    [DataRow("projection", true)]
    [DataRow("ordering", false)]
    [DataRow("element at", false)]
    public void AQueryOfAConcatenationPartOfWhichChangesTheOtherAsItIsReadHoldsWhatItsSourcesMake(string kind, bool observesElementsDirectly)
    {
        var trigger = new Trigger();
        var changing = new ObservableCollection<Item> { new("a", 1), new("b", 2) };
        var reading = new TriggeringList(trigger, new Item("z", 5));
        var observer = Observer(observesElementsDirectly);
        using var changingQuery = observer.ObserveReadOnlyList(changing);
        using var readingQuery = observer.ObserveReadOnlyList(reading);
        using var source = changingQuery.ObserveConcat(readingQuery);
        using var context = new AsyncSynchronizationContext();
        var root = new object();
        CollectionSynchronizationCallback callback = (collection, synchronizer, access, writes) => access();
        trigger.OnNextUse(() => changing.Insert(0, new Item("x", 7)));
        (IDisposable Query, Func<string> Held) built;
        (IDisposable, Func<string>) overElements<T>(IObservableCollectionQuery<T> query) =>
            (query, () => Described(query));
        (IDisposable, Func<string>) overOne<T>(IObservableScalarQuery<T> query) =>
            (query, () => Described(query));
        built = kind switch
        {
            "cast" => overElements(source.ObserveCast<object>()),
            "of type" => overElements(source.ObserveOfType<object>()),
            "individual changes" => overElements(source.ObserveIndividualChanges()),
            "sync root" => overElements(source.ObserveUsingSyncRoot(root)),
            "sync root eventually" => overElements(source.ObserveUsingSyncRootEventually(root)),
            "callback" => overElements(source.ObserveUsingSynchronizationCallback(root, callback)),
            "callback eventually" => overElements(source.ObserveUsingSynchronizationCallbackEventually(root, callback)),
            "context" => overElements(source.ObserveUsingSynchronizationContext(context)),
            "context eventually" => overElements(source.ObserveUsingSynchronizationContextEventually(context)),
            "filter" => overElements(source.ObserveWhere(item => item.Weight > 0)),
            "projection" => overElements(source.ObserveSelect(item => item.Name)),
            "ordering" => overElements(source.ObserveOrderBy(item => item.Name)),
            _ => overOne(source.ObserveElementAt(2))
        };
        using (built.Query)
        {
            AssertAdded(changing.Count, 3);
            Assert.AreEqual(kind switch
            {
                "ordering" => "a,b,x,z",
                "element at" => "b",
                _ => "x,a,b,z"
            }, built.Held(), "the query does not hold what its sources make");
        }
    }

    /// <summary>
    /// A concatenation counts, as it is built, a sequence which announces nothing but which, as it is counted, changes the other
    /// </summary>
    [TestMethod]
    public void AConcatenationPartOfWhichChangesTheOtherAsItIsCountedHoldsWhatItsSourcesMake()
    {
        var trigger = new Trigger();
        var changing = new ObservableCollection<Item> { new("a", 1), new("b", 2) };
        var observer = Observer(false);
        using var changingQuery = observer.ObserveReadOnlyList(changing);
        using var readingQuery = observer.ObserveReadOnlyList(new TriggeringList(trigger, new Item("z", 5)));
        trigger.OnNextUse(() => changing.Add(new Item("c", 3)));
        using var query = changingQuery.ObserveConcat(readingQuery);
        AssertAdded(changing.Count, 3);
        Assert.AreEqual(4, query.Count, "the concatenation does not count what its sources make");
        var announced = new List<string>();
        query.CollectionChanged += (sender, e) => announced.Add($"{e.Action}@{e.NewStartingIndex}");
        changing.Add(new Item("d", 4));
        Assert.AreEqual("a,b,c,d,z", Described(query), "the concatenation does not hold what its sources make");
        Assert.AreEqual("Add@3", Described(announced), "the concatenation does not announce a later change as its source made it");
    }

    [TestMethod]
    public void ASumWhoseAdditionChangesTheSourceIsWhatItsSourceMakes()
    {
        var trigger = new Trigger();
        var source = new ObservableCollection<Item> { new("a", 1), new("b", 2) };
        using var sourceQuery = Observer(false).ObserveReadOnlyList(source);
        trigger.OnNextUse(() => source.Add(new Item("c", 7)));
        using var query = sourceQuery.ObserveSum(item => new Amount(trigger, item.Weight));
        AssertAdded(source.Count, 3);
        Assert.AreEqual(10, query.Evaluation.Result?.Value, $"the sum is not what its source makes, where it faulted with {query.Evaluation.Fault}");
    }

    [TestMethod]
    public void AnElementWhoseIndexIsFoundByWhatChangesTheSourceIsWhatItsSourceMakes()
    {
        var trigger = new Trigger();
        var source = new ObservableCollection<Item> { new("a", 1), new("b", 2) };
        using var sourceQuery = Observer(false).ObserveReadOnlyList(source);
        trigger.OnNextUse(() => source.Add(new Item("c", 7)));
        using var query = sourceQuery.ObserveElementAt(count => count - 1 + trigger.Zero);
        AssertAdded(source.Count, 3);
        Assert.AreEqual("c", Described(query), "the element is not what its source makes");
    }

    [TestMethod]
    public void ARankWhoseKeysChangeTheSourceAsTheyAreComparedIsWhatItsSourceMakes()
    {
        var trigger = new Trigger();
        var ranked = new Keyed(trigger, 5);
        var source = new ObservableCollection<Keyed> { new(trigger, 1), new(trigger, 2), ranked };
        using var sourceQuery = Observer(false).ObserveReadOnlyList(source);
        using var ordering = sourceQuery.ObserveOrderBy(keyed => keyed.Key);
        trigger.OnNextUse(() => source.Add(new(trigger, 3)));
        using var query = sourceQuery.ObserveRank(ranked, keyed => keyed.Key, false);
        AssertAdded(source.Count, 4);
        Assert.AreEqual("(3, 1)", Described(query), "the rank is not what its source makes");
    }

    /// <summary>
    /// The first read of a query of a dictionary changes the dictionary; a filter is tried with every way a dictionary changes, each of which its source takes a way of its own, and those which read all of it again when it resets with a change as they do
    /// </summary>
    [TestMethod]
    [DataRow("filter", "remove")]
    [DataRow("filter", "replace")]
    [DataRow("filter", "reset")]
    [DataRow("filter", "remove and add")]
    [DataRow("filter", "add")]
    [DataRow("filter", "reset and add")]
    [DataRow("projection", "add")]
    [DataRow("projection", "reset and add")]
    [DataRow("collection", "add")]
    [DataRow("collection", "reset and add")]
    [DataRow("first", "add")]
    [DataRow("first", "reset and add")]
    [DataRow("cast", "add")]
    [DataRow("cast", "reset and add")]
    [DataRow("aggregate", "add")]
    [DataRow("concurrently", "add")]
    [DataRow("context", "add")]
    [DataRow("context eventually", "add")]
    [DataRow("value for", "reset")]
    public void AQueryOfADictionaryWhoseFirstReadChangesItHoldsWhatTheDictionaryMakes(string kind, string change)
    {
        var trigger = new Trigger();
        var comparer = new TriggeringKeyComparer(trigger);
        var b = new Item("b", 2);
        var dictionary = new ObservableDictionary<string, Item>(comparer) { { "b", b }, { "c", new Item("c", 3) } };
        using var source = Observer(false).ObserveReadOnlyDictionary(dictionary);
        using var context = new AsyncSynchronizationContext();
        var changesMade = 0;
        void changeOnce()
        {
            if (Interlocked.Exchange(ref changesMade, 1) != 0)
                return;
            var x = new Item("x", 7);
            switch (change)
            {
                case "add":
                    dictionary.Add("a", x);
                    break;
                case "reset and add":
                    void addAsTheResetIsRead() =>
                        dictionary.TryAdd("0", new Item("0", 8));
                    dictionary.Reset(new Dictionary<string, Item> { ["a"] = x, ["b"] = b });
                    if (kind is "filter" or "projection" or "collection")
                        x.OnNextValueRead(addAsTheResetIsRead);
                    else
                    {
                        comparer.Awaited = "a";
                        trigger.OnNextUse(addAsTheResetIsRead);
                    }
                    break;
                case "remove and add":
                    dictionary.Remove("c");
                    dictionary.Add("c", new Item("c", 3));
                    break;
                case "remove":
                    dictionary.Remove("b");
                    break;
                case "replace":
                    dictionary["b"] = x;
                    break;
                case "reset":
                    dictionary.Reset(new Dictionary<string, Item> { ["a"] = x });
                    dictionary.Add("d", new Item("d", 4));
                    break;
            }
        }
        if (kind is "filter" or "projection" or "collection")
            b.OnNextValueRead(changeOnce);
        else
            trigger.OnNextUse(changeOnce);
        (IDisposable, Func<string>) overPairs<T>(IObservableDictionaryQuery<string, T> query) =>
            (query, () => DescribedPairs(query.Keys.Select(key => new KeyValuePair<string, T>(key, query[key]))));
        (IDisposable Query, Func<string> Held) overElements<T>(IObservableCollectionQuery<T> query) =>
            (query, () => DescribedInOrder(query));
        (IDisposable Query, Func<string> Held) overOne<T>(IObservableScalarQuery<T> query) =>
            (query, () => Described(query));
        var (query, held) = kind switch
        {
            "filter" => overPairs(source.ObserveWhere((key, item) => item.Value > 0)),
            "projection" => overPairs(source.ObserveSelect((key, item) => key, (key, item) => item.Value)),
            "collection" => overElements(source.ObserveToCollection((key, item) => item.Value)),
            "aggregate" => overOne(source.ObserveAggregate(() => 0, (total, key, item) => total + item.Weight + trigger.Zero, total => total)),
            "first" => overOne(source.ObserveFirst(comparer)),
            "cast" => overPairs(source.ObserveCast<object>()),
            "concurrently" => overPairs(source.ObserveConcurrently()),
            "context" => overPairs(source.ObserveUsingSynchronizationContext(context)),
            "context eventually" => overPairs(source.ObserveUsingSynchronizationContextEventually(context)),
            _ => overOne(source.ObserveValueForOrDefault("b"))
        };
        using (query)
        {
            Assert.AreEqual(1, changesMade, "the first read did not change the dictionary, so this row does not try what it is for");
            Assert.AreEqual(change == "reset and add", dictionary.ContainsKey("0"), "the reading of what the reset left did not change the dictionary, so this row does not try what it is for");
            Assert.AreEqual(kind switch
            {
                "projection" => DescribedInOrder(dictionary.Select(pair => $"{pair.Key}:{pair.Value.Weight}")),
                "collection" => DescribedInOrder(dictionary.Values.Select(item => item.Weight)),
                "aggregate" => $"{dictionary.Values.Sum(item => item.Weight)}",
                "first" => $"{dictionary.OrderBy(pair => pair.Key, StringComparer.Ordinal).First()}",
                "value for" => dictionary.TryGetValue("b", out var value) ? $"{value}" : string.Empty,
                _ => DescribedPairs(dictionary)
            }, held(), "the query does not hold what the dictionary makes");
        }
    }

    /// <summary>
    /// Another thread changes the source while the first read is held, for as long as it takes the change to be made or, where the change waits for the build as it may, for a bounded wait; the query holds what the source makes once both are done
    /// </summary>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AQueryWhoseSourceAnotherThreadChangesDuringItsFirstReadHoldsWhatItsSourceMakes(bool observesElementsDirectly)
    {
        var a = new Item("a", 1);
        var source = new ObservableCollection<Item> { a, new("b", 2), new("c", 3) };
        using var reading = new ManualResetEventSlim();
        using var changed = new ManualResetEventSlim();
        using var root = Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        ExceptionDispatchInfo? thrown = null;
        var changing = new Thread(() =>
        {
            try
            {
                if (!reading.Wait(TimeSpan.FromSeconds(30)))
                    throw new TimeoutException("the first read never began");
                source.RemoveAt(2);
                source.RemoveAt(0);
                changed.Set();
            }
            catch (Exception ex)
            {
                thrown = ExceptionDispatchInfo.Capture(ex);
            }
        }) { IsBackground = true };
        var held = 0;
        void hold()
        {
            if (Interlocked.Exchange(ref held, 1) != 0)
                return;
            reading.Set();
            changed.Wait(TimeSpan.FromMilliseconds(250));
        }
        a.OnNextValueRead(hold);
        changing.Start();
        using (var query = root.ObserveSelect(item => item.Value))
        {
            Assert.IsTrue(changing.Join(TimeSpan.FromSeconds(30)), "the change was never made");
            thrown?.Throw();
            Assert.AreEqual(1, held, "the first read was not held, so this row does not try what it is for");
            Assert.AreEqual("2", Described(query), "the query does not hold what its source makes");
        }
    }

    /// <summary>
    /// A getter changes the source each time it is read, and the query, which reads it once for each time its element arrives, takes each change once and is built
    /// </summary>
    [TestMethod]
    [Timeout(60000)]
    [DataRow("filter", false)]
    [DataRow("filter", true)]
    [DataRow("projection", false)]
    [DataRow("projection", true)]
    [DataRow("ordering", false)]
    [DataRow("grouping", false)]
    [DataRow("lookup", false)]
    [DataRow("dictionary", false)]
    public void AQueryWhoseGetterChangesTheSourceOnEveryReadIsBuiltHoldingWhatTheSourceMakes(string kind, bool observesElementsDirectly)
    {
        var a = new Item("a", 1);
        var source = new ObservableCollection<Item> { a, new("b", 2), new("c", 3) };
        using var sourceQuery = Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        a.OnEveryValueRead = () => source.Add(new Item($"x{source.Count}", 10 + source.Count));
        var (query, held, made) = Build(kind, sourceQuery, source, new Trigger());
        using (query)
        {
            Assert.IsTrue(source.Count > 3, "the getter did not change the source, so this row does not try what it is for");
            Assert.AreEqual(made(), held(), "the query does not hold what its source makes");
        }
    }

    [TestMethod]
    [Timeout(60000)]
    [DataRow("filter")]
    [DataRow("projection")]
    [DataRow("collection")]
    public void AQueryOfADictionaryWhoseGetterChangesItOnEveryReadIsBuiltHoldingWhatTheDictionaryMakes(string kind)
    {
        var a = new Item("a", 1);
        var dictionary = new ObservableDictionary<string, Item> { { "a", a }, { "b", new Item("b", 2) } };
        using var source = Observer(false).ObserveReadOnlyDictionary(dictionary);
        a.OnEveryValueRead = () => dictionary.Add($"x{dictionary.Count}", new Item("x", 10 + dictionary.Count));
        using var query = kind switch
        {
            "filter" => (IDisposable)source.ObserveWhere((key, item) => item.Value > 0),
            "projection" => source.ObserveSelect((key, item) => key, (key, item) => item.Value),
            _ => source.ObserveToCollection((key, item) => item.Value)
        };
        Assert.IsTrue(dictionary.Count > 2, "the getter did not change the dictionary, so this row does not try what it is for");
        Assert.AreEqual(DescribedInOrder(dictionary.Values.Select(item => item.Weight)), query switch
        {
            IObservableDictionaryQuery<string, Item> filter => DescribedInOrder(filter.Values.Select(item => item.Weight)),
            IObservableDictionaryQuery<string, int> projection => DescribedInOrder(projection.Values),
            _ => DescribedInOrder((IObservableCollectionQuery<int>)query)
        }, "the query does not hold what the dictionary makes");
    }

    /// <summary>
    /// What a query runs changes the source each time it runs, and runs again for each change, whether as the query reads its source again, takes the change or copies its source; the build, which would never end, ends in an error which says so, and leaves nothing subscribed
    /// </summary>
    [TestMethod]
    [Timeout(60000)]
    [DataRow("aggregate")]
    [DataRow("distinction")]
    [DataRow("individual changes")]
    [DataRow("cast")]
    public void AQueryWhoseEveryReadMakesAnotherIsNotBuiltAndSaysWhy(string kind)
    {
        var changing = new ObservableCollection<Item> { new("a", 1), new("b", 2) };
        var trigger = new Trigger();
        void changeAlways()
        {
            trigger.OnNextUse(changeAlways);
            changing.Add(new Item($"x{changing.Count}", 0));
        }
        var observer = Observer(false);
        using var changingQuery = observer.ObserveReadOnlyList(changing);
        using var readingQuery = observer.ObserveReadOnlyList(new TriggeringList(trigger, new Item("z", 5)));
        using var concatenation = kind is "individual changes" or "cast" ? readingQuery.ObserveConcat(changingQuery) : null;
        var source = concatenation ?? changingQuery;
        trigger.OnNextUse(changeAlways);
        var thrown = Assert.ThrowsExactly<InvalidOperationException>(() => _ = kind switch
        {
            "aggregate" => source.ObserveAggregate(() => 0, (total, item) => total + trigger.Zero, total => total),
            "distinction" => source.ObserveDistinct(new TriggeringEqualityComparer(trigger)),
            "individual changes" => source.ObserveIndividualChanges(),
            _ => (IDisposable)source.ObserveCast<object>()
        });
        StringAssert.Contains(thrown.Message, "cannot be built", "the error does not say that the build would never end");
        Assert.IsNull(firstDependentField.GetValue(source.GetType().GetField("query", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(source)), "the query is still subscribed");
    }

    /// <summary>
    /// Another thread changes the source without pause while queries are built over it, one after another; it is held between one build and the next only for what was built to be compared with what it left
    /// </summary>
    [TestMethod]
    [Timeout(120000)]
    [DataRow("filter", false)]
    [DataRow("filter", true)]
    [DataRow("aggregate", false)]
    [DataRow("conversion", false)]
    public void QueriesBuiltWhileAnotherThreadChangesTheSourceWithoutPauseHoldWhatTheSourceMakes(string kind, bool observesElementsDirectly)
    {
        const int builds = 200;
        var list = new ObservableCollection<Item>(Enumerable.Range(0, 20).Select(number => new Item($"{number}", number)));
        var dictionary = new ObservableDictionary<int, Item>(list.ToDictionary(item => item.Weight));
        var observer = Observer(observesElementsDirectly);
        using var listQuery = observer.ObserveReadOnlyList(list);
        using var dictionaryQuery = observer.ObserveReadOnlyDictionary(dictionary);
        using var isToPause = new SemaphoreSlim(0);
        using var paused = new SemaphoreSlim(0);
        using var resumed = new SemaphoreSlim(0);
        using var stopping = new CancellationTokenSource();
        ExceptionDispatchInfo? thrown = null;
        var writes = 0;
        var writer = new Thread(() =>
        {
            try
            {
                for (var number = 20; !stopping.IsCancellationRequested; ++number)
                {
                    var item = new Item($"{number}", number);
                    if (kind == "conversion")
                    {
                        dictionary.Remove(number - 20);
                        dictionary.Add(number, item);
                    }
                    else
                    {
                        list.RemoveAt(0);
                        list.Add(item);
                    }
                    Volatile.Write(ref writes, writes + 1);
                    if (isToPause.Wait(0))
                    {
                        paused.Release();
                        if (!resumed.Wait(TimeSpan.FromSeconds(30)))
                            throw new TimeoutException("the test never let the writer go on");
                    }
                }
            }
            catch (Exception ex)
            {
                thrown = ExceptionDispatchInfo.Capture(ex);
                paused.Release();
            }
        }) { IsBackground = true };
        writer.Start();
        try
        {
            for (var build = 0; build < builds; ++build)
            {
                using var query = kind switch
                {
                    "filter" => (IDisposable)listQuery.ObserveWhere(item => item.Value % 2 == 0),
                    "aggregate" => listQuery.ObserveAggregate(() => 0, (total, item) => total + item.Weight, total => total),
                    _ => dictionaryQuery.ObserveCast<object>()
                };
                isToPause.Release();
                Assert.IsTrue(paused.Wait(TimeSpan.FromSeconds(30)), "the writer never paused");
                thrown?.Throw();
                var (made, held) = query switch
                {
                    IObservableCollectionQuery<Item> filter => (Described(list.Where(item => item.Weight % 2 == 0)), Described(filter)),
                    IObservableScalarQuery<int> aggregate => ($"{list.Sum(item => item.Weight)}", Described(aggregate)),
                    _ => (DescribedPairs(dictionary), DescribedPairs(((IObservableDictionaryQuery<int, object>)query).Keys.Select(key => new KeyValuePair<int, object>(key, ((IObservableDictionaryQuery<int, object>)query)[key]))))
                };
                Assert.AreEqual(made, held, $"build {build} does not hold what the source makes");
                resumed.Release();
            }
        }
        finally
        {
            stopping.Cancel();
            resumed.Release();
        }
        Assert.IsTrue(writer.Join(TimeSpan.FromSeconds(30)), "the writer never stopped");
        thrown?.Throw();
        Assert.IsTrue(writes > builds, "the source was not changed between builds, so this row does not try what it is for");
    }

    /// <summary>
    /// A sequence throws part way through the first read of a query built over a concatenation of it, and the query, which has subscribed by then, is left subscribed to nothing
    /// </summary>
    [TestMethod]
    [DataRow("filter", false)]
    [DataRow("filter", true)]
    [DataRow("projection", false)]
    [DataRow("projection", true)]
    [DataRow("ordering", false)]
    public void AQueryWhoseFirstReadThrowsIsLeftSubscribedToNothing(string kind, bool observesElementsDirectly)
    {
        var trigger = new Trigger();
        var changing = new ObservableCollection<Item> { new("a", 1), new("b", 2) };
        var observer = Observer(observesElementsDirectly);
        using var changingQuery = observer.ObserveReadOnlyList(changing);
        using var readingQuery = observer.ObserveReadOnlyList(new TriggeringList(trigger, new Item("z", 5)));
        using var source = changingQuery.ObserveConcat(readingQuery);
        trigger.OnNextUse(() => throw new InvalidOperationException("the sequence cannot be read"));
        Assert.ThrowsExactly<InvalidOperationException>(() => _ = kind switch
        {
            "filter" => source.ObserveWhere(item => item.Value > 0),
            "projection" => source.ObserveSelect(item => item.Value),
            _ => (IDisposable)source.ObserveOrderBy(item => item.Value)
        });
        Assert.IsNull(firstDependentField.GetValue(source.GetType().GetField("query", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(source)), "the query is still subscribed");
        Assert.AreEqual(0, source.CachedObservableQueries, "the query is still cached");
    }
}
