namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// A dictionary of a consumer's own whose comparer orders two of the keys it holds alike is refused as it is observed, and is shown as a fault for as long as it holds them where a change brings them, the fault and the refusal naming both
/// </summary>
[TestClass]
public class KeysADictionarysComparerOrdersAlike
{
    /// <summary>
    /// A comparer which can be told to throw for one key, or once after so many comparisons
    /// </summary>
    sealed class Touchy(IComparer<string> inner) :
        IComparer<string>
    {
        public IComparer<string> Inner { get; } = inner;

        public bool GoesOnThrowing { get; set; }

        public bool IsThrown { get; set; }

        public string? Refused { get; set; }

        public int? UntilItThrowsOnce { get; set; }

        public int Compare(string? x, string? y)
        {
            var isToThrow = UntilItThrowsOnce is 0 || Refused is { } refused && (x == refused || y == refused);
            IsThrown |= isToThrow;
            UntilItThrowsOnce = UntilItThrowsOnce is > 0 ? UntilItThrowsOnce - 1 : isToThrow && GoesOnThrowing ? UntilItThrowsOnce : null;
            return isToThrow ? throw new NotSupportedException("these cannot be compared") : Inner.Compare(x, y);
        }
    }

    /// <summary>
    /// A list of one item which calls back each time it begins to be enumerated
    /// </summary>
    sealed class CallingBack(object item, Action callback) :
        ArrayList(new[] { item })
    {
        public override IEnumerator GetEnumerator()
        {
            callback();
            return base.GetEnumerator();
        }
    }

    /// <summary>
    /// A dictionary which tells keys apart by their own equality but sorts them by a comparer which may not, announcing nothing
    /// </summary>
    class Tied<TKey>(IComparer<TKey> comparer, IEqualityComparer<TKey>? equality = null) :
        IReadOnlyDictionary<TKey, int>,
        Epiforge.Extensions.Collections.Generic.ISortKeys<TKey>
        where TKey : notnull
    {
        protected readonly Dictionary<TKey, int> Pairs = new(equality);

        public int this[TKey key] =>
            Pairs[key];

        public IComparer<TKey> Comparer =>
            comparer;

        public int Count =>
            Pairs.Count;

        public IEnumerable<TKey> Keys =>
            this.Select(pair => pair.Key);

        public IEnumerable<int> Values =>
            this.Select(pair => pair.Value);

        public virtual void Add(params (TKey Key, int Value)[] added)
        {
            foreach (var (key, value) in added)
                Pairs.Add(key, value);
        }

        protected virtual void Announce(IReadOnlyList<KeyValuePair<TKey, int>> added, IReadOnlyList<KeyValuePair<TKey, int>> removed)
        {
        }

        /// <summary>
        /// Adds a pair and removes it, and only then announces both
        /// </summary>
        public void ComeAndGo(TKey key, int value)
        {
            Pairs.Add(key, value);
            Pairs.Remove(key);
            Announce([new(key, value)], []);
            Announce([], [new(key, value)]);
        }

        public bool ContainsKey(TKey key) =>
            Pairs.ContainsKey(key);

        /// <summary>
        /// Exchanges one pair for another in one change
        /// </summary>
        public void Exchange(TKey oldKey, TKey newKey, int value)
        {
            var oldValue = Pairs[oldKey];
            Pairs.Remove(oldKey);
            Pairs.Add(newKey, value);
            Announce([new(newKey, value)], [new(oldKey, oldValue)]);
        }

        /// <summary>
        /// Removes a pair and adds another, and only then announces each by itself, the addition first where so specified, calling back between them
        /// </summary>
        public void ExchangeAnnouncingLate(TKey oldKey, TKey newKey, int value, bool announcesAdditionFirst = false, Action? between = null)
        {
            var oldValue = Pairs[oldKey];
            Pairs.Remove(oldKey);
            Pairs.Add(newKey, value);
            if (announcesAdditionFirst)
                Announce([new(newKey, value)], []);
            else
                Announce([], [new(oldKey, oldValue)]);
            between?.Invoke();
            if (announcesAdditionFirst)
                Announce([], [new(oldKey, oldValue)]);
            else
                Announce([new(newKey, value)], []);
        }

        public IEnumerator<KeyValuePair<TKey, int>> GetEnumerator() =>
            Pairs.OrderBy(pair => pair.Key, comparer is Touchy touchy ? (IComparer<TKey>)touchy.Inner : comparer).GetEnumerator();

        IEnumerator IEnumerable.GetEnumerator() =>
            GetEnumerator();

        public virtual void Remove(TKey key) =>
            Pairs.Remove(key);

        public void RemoveRange(params TKey[] keys)
        {
            var removed = keys.Select(key => new KeyValuePair<TKey, int>(key, Pairs[key])).ToList();
            foreach (var key in keys)
                Pairs.Remove(key);
            Announce([], removed);
        }

        /// <summary>
        /// Removes a pair and sets the value of another in one change
        /// </summary>
        public void RemoveAndSet(TKey removedKey, TKey key, int value)
        {
            var removedValue = Pairs[removedKey];
            var oldValue = Pairs[key];
            Pairs.Remove(removedKey);
            Pairs[key] = value;
            Announce([new(key, value)], [new(removedKey, removedValue), new(key, oldValue)]);
        }

        public void Set(TKey key, int value)
        {
            var oldValue = Pairs[key];
            Pairs[key] = value;
            Announce([new(key, value)], [new(key, oldValue)]);
        }

        public virtual void Reset(params (TKey Key, int Value)[] pairs)
        {
            Pairs.Clear();
            foreach (var (key, value) in pairs)
                Pairs.Add(key, value);
        }

        public bool TryGetValue(TKey key, out int value) =>
            Pairs.TryGetValue(key, out value);
    }

    sealed class TiedAnnouncingAsACollection<TKey>(IComparer<TKey> comparer, IEqualityComparer<TKey>? equality = null) :
        Tied<TKey>(comparer, equality),
        INotifyCollectionChanged
        where TKey : notnull
    {
        public event NotifyCollectionChangedEventHandler? CollectionChanged;

        public bool IsHeard =>
            CollectionChanged is not null;

        public override void Add(params (TKey Key, int Value)[] added)
        {
            base.Add(added);
            CollectionChanged?.Invoke(this, new(NotifyCollectionChangedAction.Add, added.Select(pair => new KeyValuePair<TKey, int>(pair.Key, pair.Value)).ToList()));
        }

        protected override void Announce(IReadOnlyList<KeyValuePair<TKey, int>> added, IReadOnlyList<KeyValuePair<TKey, int>> removed) =>
            CollectionChanged?.Invoke(this, (added.Count, removed.Count) switch
            {
                (_, 0) => new(NotifyCollectionChangedAction.Add, added.ToList()),
                (0, _) => new(NotifyCollectionChangedAction.Remove, removed.ToList()),
                _ => new(NotifyCollectionChangedAction.Replace, added.ToList(), removed.ToList())
            });

        /// <summary>
        /// Adds a pair, calling back as what is announced of it is read
        /// </summary>
        public void AddCallingBack(TKey key, int value, Action callback)
        {
            base.Add((key, value));
            CollectionChanged?.Invoke(this, new(NotifyCollectionChangedAction.Add, new CallingBack(new KeyValuePair<TKey, int>(key, value), callback)));
        }

        /// <summary>
        /// Adds pairs and only then announces each by itself
        /// </summary>
        public void AddAnnouncingLate(params (TKey Key, int Value)[] added)
        {
            base.Add(added);
            foreach (var (key, value) in added)
                CollectionChanged?.Invoke(this, new(NotifyCollectionChangedAction.Add, new KeyValuePair<TKey, int>(key, value)));
        }

        public override void Remove(TKey key)
        {
            var value = Pairs[key];
            base.Remove(key);
            CollectionChanged?.Invoke(this, new(NotifyCollectionChangedAction.Remove, new KeyValuePair<TKey, int>(key, value)));
        }

        public override void Reset(params (TKey Key, int Value)[] pairs)
        {
            base.Reset(pairs);
            CollectionChanged?.Invoke(this, new(NotifyCollectionChangedAction.Reset));
        }
    }

    sealed class TiedAnnouncingAsADictionary<TKey>(IComparer<TKey> comparer, IEqualityComparer<TKey>? equality = null) :
        Tied<TKey>(comparer, equality),
        INotifyDictionaryChanged<TKey, int>
        where TKey : notnull
    {
        public event EventHandler<NotifyDictionaryChangedEventArgs<TKey, int>>? DictionaryChanged;

        public bool IsHeard =>
            DictionaryChanged is not null;

        protected override void Announce(IReadOnlyList<KeyValuePair<TKey, int>> added, IReadOnlyList<KeyValuePair<TKey, int>> removed) =>
            DictionaryChanged?.Invoke(this, (added.Count, removed.Count) switch
            {
                (_, 0) => new(NotifyDictionaryChangedAction.Add, added),
                (0, _) => new(NotifyDictionaryChangedAction.Remove, removed),
                _ => new(NotifyDictionaryChangedAction.Replace, added, removed)
            });

        public override void Add(params (TKey Key, int Value)[] added)
        {
            base.Add(added);
            DictionaryChanged?.Invoke(this, new(NotifyDictionaryChangedAction.Add, added.Select(pair => new KeyValuePair<TKey, int>(pair.Key, pair.Value)).ToList()));
        }

        public override void Remove(TKey key)
        {
            var value = Pairs[key];
            base.Remove(key);
            DictionaryChanged?.Invoke(this, new(NotifyDictionaryChangedAction.Remove, new List<KeyValuePair<TKey, int>> { new(key, value) }));
        }

        public override void Reset(params (TKey Key, int Value)[] pairs)
        {
            base.Reset(pairs);
            DictionaryChanged?.Invoke(this, new(NotifyDictionaryChangedAction.Reset));
        }
    }

    public sealed class Mute(int rank)
    {
        public int Rank { get; } = rank;

        public override string ToString() =>
            throw new InvalidOperationException("this key has no text");
    }

    sealed class ImmediateSynchronizationContext :
        SynchronizationContext
    {
        public override void Post(SendOrPostCallback d, object? state) =>
            d(state);

        public override void Send(SendOrPostCallback d, object? state) =>
            d(state);
    }

    static readonly string[] announcing = ["as a collection", "as a dictionary"];
    static readonly IComparer<string> byLength = Comparer<string>.Create((x, y) => x.Length.CompareTo(y.Length));
    static readonly string[] changes = ["adding one", "adding one of the same value", "adding a range of one tied with one held", "adding a range tied within itself", "resetting"];
    static readonly string[] routes = ["itself", "where", "cast", "concurrently", "synchronization context", "synchronization context eventually", "select"];

    public static IEnumerable<object[]> Changes =>
        from change in changes
        from announces in announcing
        from route in routes
        from observesElementsDirectly in new[] { false, true }
        select new object[] { change, announces, route, observesElementsDirectly };

    static void AssertNames(Exception? fault, params string[] names)
    {
        while (fault is AggregateException { InnerExceptions.Count: 1 } aggregate)
            fault = aggregate.InnerException;
        Assert.IsNotNull(fault, "nothing is said of the keys ordered alike");
        Assert.AreEqual(typeof(ArgumentException), fault.GetType(), $"{fault}");
        StringAssert.Contains(fault.Message, "ISortKeys");
        StringAssert.Contains(fault.Message, "alike");
        foreach (var name in names)
            StringAssert.Contains(fault.Message, name);
    }

    static Tied<TKey> Create<TKey>(string announces, IComparer<TKey> comparer, IEqualityComparer<TKey>? equality = null)
        where TKey : notnull =>
        announces switch
        {
            "nothing" => new(comparer, equality),
            "as a collection" => new TiedAnnouncingAsACollection<TKey>(comparer, equality),
            _ => new TiedAnnouncingAsADictionary<TKey>(comparer, equality)
        };

    static (CollectionObserver Observer, List<Exception> Reports) Observer(bool observesElementsDirectly)
    {
        var reports = new List<Exception>();
        var observer = new CollectionObserver(new ExpressionObserver(new ExpressionObserverOptions { ObservesElementsDirectly = observesElementsDirectly }));
        observer.UnhandledException += (_, e) =>
        {
            reports.Add(e.Exception);
            e.Handled = true;
        };
        return (observer, reports);
    }

    static bool IsHeard<TKey>(Tied<TKey> source)
        where TKey : notnull =>
        source is TiedAnnouncingAsACollection<TKey> { IsHeard: true } or TiedAnnouncingAsADictionary<TKey> { IsHeard: true };

    static IObservableDictionaryQuery<string, int> Follow(IObservableDictionaryQuery<string, int> query, string route) =>
        route switch
        {
            "where" => query.ObserveWhere((_, value) => value > 0),
            "cast" => query.ObserveCast<int>(),
            "concurrently" => query.ObserveConcurrently(),
            "synchronization context" => query.ObserveUsingSynchronizationContext(new ImmediateSynchronizationContext()),
            "synchronization context eventually" => query.ObserveUsingSynchronizationContextEventually(new ImmediateSynchronizationContext()),
            "select" => query.ObserveSelect((key, _) => key, (_, value) => value),
            _ => query
        };

    [TestMethod]
    [DataRow("nothing", false)]
    [DataRow("nothing", true)]
    [DataRow("as a collection", false)]
    [DataRow("as a collection", true)]
    [DataRow("as a dictionary", false)]
    [DataRow("as a dictionary", true)]
    public void ADictionaryHoldingThemIsRefused(string announces, bool observesElementsDirectly)
    {
        var source = Create(announces, byLength);
        source.Add(("ab", 1), ("c", 2), ("de", 3));
        var (observer, _) = Observer(observesElementsDirectly);
        ArgumentException? refusal = null;
        try
        {
            using var query = observer.ObserveReadOnlyDictionary(source);
        }
        catch (ArgumentException ex)
        {
            refusal = ex;
        }
        AssertNames(refusal, "ab", "de");
        Assert.IsFalse(IsHeard(source));
        Assert.AreEqual(0, observer.CachedObservableQueries);
        source.Remove("de");
        using var made = observer.ObserveReadOnlyDictionary(source);
        Assert.AreEqual(2, made.Count);
    }

    [TestMethod]
    [DataRow("nothing", false)]
    [DataRow("nothing", true)]
    [DataRow("as a collection", false)]
    [DataRow("as a collection", true)]
    [DataRow("as a dictionary", false)]
    [DataRow("as a dictionary", true)]
    public void AKeyWhoseTextCannotBeMadeIsNamedByItsType(string announces, bool observesElementsDirectly)
    {
        var source = Create(announces, Comparer<Mute>.Create((x, y) => x.Rank.CompareTo(y.Rank)));
        source.Add((new(1), 1), (new(1), 2));
        var (observer, _) = Observer(observesElementsDirectly);
        ArgumentException? refusal = null;
        try
        {
            using var query = observer.ObserveReadOnlyDictionary(source);
        }
        catch (ArgumentException ex)
        {
            refusal = ex;
        }
        AssertNames(refusal, typeof(Mute).ToString());
    }

    [TestMethod]
    [DynamicData(nameof(Changes))]
    public void AChangeWhichBringsThemIsShownAsAFaultUntilTheyAreGone(string change, string announces, string route, bool observesElementsDirectly)
    {
        var source = Create(announces, byLength);
        source.Add(("ab", 1), ("c", 2));
        var (observer, reports) = Observer(observesElementsDirectly);
        using var query = observer.ObserveReadOnlyDictionary(source);
        var followed = Follow(query, route);
        using (var first = followed.ObserveFirst(byLength))
        using (var lastOrDefault = followed.ObserveLastOrDefault((_, value) => value > 0, byLength))
        using (var count = followed.ObserveCount())
        {
            void AssertFaulted(params string[] names)
            {
                AssertNames(query.OperationFault, names);
                AssertNames(followed.OperationFault, names);
                AssertNames(first.Evaluation.Fault, names);
                AssertNames(lastOrDefault.Evaluation.Fault, names);
                AssertNames(count.Evaluation.Fault, names);
                using var madeMeanwhile = followed.ObserveFirstOrDefault(byLength);
                AssertNames(madeMeanwhile.Evaluation.Fault, names);
            }
            void AssertRight()
            {
                Assert.IsNull(query.OperationFault);
                Assert.IsNull(followed.OperationFault);
                CollectionAssert.AreEquivalent(source.ToList(), query.ToList());
                CollectionAssert.AreEquivalent(source.ToList(), followed.ToList());
                Assert.AreEqual((null, source.First()), first.Evaluation);
                Assert.AreEqual((null, source.LastOrDefault()), lastOrDefault.Evaluation);
                Assert.AreEqual((null, source.Count), count.Evaluation);
            }
            AssertRight();
            var (one, other) = ("ab", "de");
            switch (change)
            {
                case "adding one":
                    source.Add(("de", 3));
                    break;
                case "adding one of the same value":
                    source.Add(("de", 1));
                    break;
                case "adding a range of one tied with one held":
                    source.Add(("fgh", 3), ("de", 4));
                    break;
                case "adding a range tied within itself":
                    (one, other) = ("fgh", "ijk");
                    source.Add(("fgh", 3), ("ijk", 4));
                    break;
                default:
                    source.Reset(("ab", 5), ("lmno", 6), ("de", 7));
                    break;
            }
            AssertFaulted(one, other);
            source.Add(("pqrst", 8));
            AssertFaulted(one, other);
            source.Remove(one);
            AssertRight();
            source.Add(("uvwxyz", 9));
            AssertRight();
            source.Remove(other);
            source.Add((one, 10));
            AssertRight();
        }
        if (!ReferenceEquals(followed, query))
            followed.Dispose();
        Assert.AreEqual(0, reports.Count, string.Join(Environment.NewLine, reports));
        Assert.AreEqual(0, query.CachedObservableQueries);
    }

    [TestMethod]
    [DataRow("as a collection", false)]
    [DataRow("as a collection", true)]
    [DataRow("as a dictionary", false)]
    [DataRow("as a dictionary", true)]
    public void AHandlerWhichBringsOthersAsTheFirstAreGoneLeavesTheFaultOfThose(string announces, bool observesElementsDirectly)
    {
        var source = Create(announces, byLength);
        source.Add(("ab", 1), ("c", 2));
        var (observer, _) = Observer(observesElementsDirectly);
        using var query = observer.ObserveReadOnlyDictionary(source);
        source.Add(("de", 3));
        var isToBring = true;
        ((INotifyDictionaryChanged<string, int>)query).DictionaryChanged += (_, _) =>
        {
            if (!isToBring)
                return;
            isToBring = false;
            source.Add(("f", 4));
        };
        source.Remove("de");
        Assert.IsFalse(isToBring);
        AssertNames(query.OperationFault, "\"c\"", "\"f\"");
        source.Remove("c");
        Assert.IsNull(query.OperationFault);
        CollectionAssert.AreEquivalent(source.ToList(), query.ToList());
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void PairsAnnouncedAfterOthersWereAddedAreNoFault(bool observesElementsDirectly)
    {
        var source = new TiedAnnouncingAsACollection<string>(byLength);
        source.Add(("ab", 1));
        var (observer, reports) = Observer(observesElementsDirectly);
        using var query = observer.ObserveReadOnlyDictionary(source);
        var faults = 0;
        query.PropertyChanged += (_, e) => faults += e.PropertyName == nameof(query.OperationFault) ? 1 : 0;

        source.AddAnnouncingLate(("c", 2), ("def", 3), ("ghij", 4));
        Assert.AreEqual(0, faults);
        Assert.AreEqual(0, reports.Count);
        CollectionAssert.AreEquivalent(source.ToList(), query.ToList());
    }

    static readonly IComparer<string> ignoringCase = Comparer<string>.Create(StringComparer.OrdinalIgnoreCase.Compare);
    static readonly string[] exchanges = ["exchange", "exchange keeping the value", "exchange announced late", "come and go", "come and go of the same value", "exchange of one yet to be seen"];

    public static IEnumerable<object[]> Exchanges =>
        from exchange in exchanges
        from announces in announcing
        from route in routes
        from observesElementsDirectly in new[] { false, true }
        select new object[] { exchange, announces, route, observesElementsDirectly };

    static readonly string[] refusals = ["adding", "adding a range", "an exchange", "resetting"];

    public static IEnumerable<object[]> Refusals =>
        from refusal in refusals
        from announces in announcing
        from route in routes
        from observesElementsDirectly in new[] { false, true }
        select new object[] { refusal, announces, route, observesElementsDirectly };

    public static IEnumerable<object[]> Plays =>
        from comparer in new[] { "a comparison", "a string comparer", "a comparison which throws at times" }
        from isKeyedByCase in new[] { false, true }
        from announces in announcing
        from route in routes
        from observesElementsDirectly in new[] { false, true }
        select new object[] { comparer, isKeyedByCase, announces, route, observesElementsDirectly };

    [TestMethod]
    [DynamicData(nameof(Exchanges))]
    public void AKeyExchangedForOneOrderedAlikeIsNotLost(string exchange, string announces, string route, bool observesElementsDirectly)
    {
        var source = Create(announces, ignoringCase);
        source.Add(("a", 1), ("b", 2), ("c", 3));
        var (observer, reports) = Observer(observesElementsDirectly);
        using var query = observer.ObserveReadOnlyDictionary(source);
        var followed = Follow(query, route);
        using (var first = followed.ObserveFirst(ignoringCase))
        using (var count = followed.ObserveCount())
        {
            switch (exchange)
            {
                case "exchange":
                    source.Exchange("a", "A", 11);
                    break;
                case "exchange keeping the value":
                    source.Exchange("a", "A", 1);
                    break;
                case "exchange announced late":
                    source.ExchangeAnnouncingLate("a", "A", 11);
                    break;
                case "come and go":
                    source.ComeAndGo("A", 11);
                    break;
                case "come and go of the same value":
                    source.ComeAndGo("A", 1);
                    break;
                default:
                    source.Remove("a");
                    source.Add(("d", 4), ("a", 5));
                    source.Exchange("a", "A", 5);
                    break;
            }
            foreach (var change in new Action[] { () => { }, () => source.Add(("e", 6)) })
            {
                change();
                Assert.IsNull(query.OperationFault);
                Assert.IsNull(followed.OperationFault);
                CollectionAssert.AreEquivalent(source.ToList(), query.ToList());
                CollectionAssert.AreEquivalent(source.ToList(), followed.ToList());
                Assert.AreEqual((null, source.First()), first.Evaluation);
                Assert.AreEqual((null, source.Count), count.Evaluation);
            }
        }
        if (!ReferenceEquals(followed, query))
            followed.Dispose();
        Assert.AreEqual(0, reports.Count, string.Join(Environment.NewLine, reports));
    }

    [TestMethod]
    [DynamicData(nameof(Plays))]
    public void AtRestTheQueryIsRightOrShowsTheFaultWhateverChanges(string comparerKind, bool isKeyedByCase, string announces, string route, bool observesElementsDirectly)
    {
        var isTiedSeen = false;
        var isThrownSeen = false;
        for (var seed = 0; seed < 30; ++seed)
        {
            var random = new Random(seed);
            var touchy = comparerKind == "a comparison which throws at times" ? new Touchy(ignoringCase) : null;
            var comparer = touchy ?? (comparerKind == "a comparison" ? ignoringCase : StringComparer.OrdinalIgnoreCase);
            var source = Create(announces, comparer, isKeyedByCase ? null : StringComparer.OrdinalIgnoreCase);
            string Key() => $"{(char)((random.Next(2) == 0 ? 'a' : 'A') + random.Next(5))}";
            string Held() => source.Keys.ElementAt(random.Next(source.Count));
            int Value() => random.Next(1, 4);
            bool IsNew(string key) => !source.ContainsKey(key);
            var (observer, reports) = Observer(observesElementsDirectly);
            using var query = observer.ObserveReadOnlyDictionary(source);
            var followed = Follow(query, route);
            using (var first = followed.ObserveFirstOrDefault())
            using (var last = followed.ObserveLastOrDefault(comparer))
            using (var count = followed.ObserveCount())
                for (var step = 0; step < 60; ++step)
                {
                    var (key, other) = (Key(), Key());
                    var change = random.Next(9);
                    var before = source.ToList();
                    if (touchy is not null)
                    {
                        touchy.Refused = random.Next(4) == 0 ? Key() : random.Next(2) == 0 ? touchy.Refused : null;
                        touchy.UntilItThrowsOnce = random.Next(4) == 0 ? random.Next(40) : null;
                    }
                    switch (change)
                    {
                        case 0 or 1 when IsNew(key):
                            source.Add((key, Value()));
                            break;
                        case 2 when source.Count > 0:
                            source.Remove(Held());
                            break;
                        case 3 when source.Count > 0 && Held() is var held && (IsNew(key) || StringComparer.OrdinalIgnoreCase.Equals(key, held) && !isKeyedByCase):
                            source.Exchange(held, key, Value());
                            break;
                        case 4 when source.Count > 0 && Held() is var held && (IsNew(key) || StringComparer.OrdinalIgnoreCase.Equals(key, held) && !isKeyedByCase):
                            source.ExchangeAnnouncingLate(held, key, Value());
                            break;
                        case 5 when IsNew(key):
                            source.ComeAndGo(key, Value());
                            break;
                        case 6 when IsNew(key) && IsNew(other) && !StringComparer.OrdinalIgnoreCase.Equals(key, other) || isKeyedByCase && IsNew(key) && IsNew(other) && key != other:
                            source.Add((key, Value()), (other, Value()));
                            break;
                        case 7 when source.Count > 2:
                            source.RemoveRange([.. source.Keys.Take(random.Next(1, 3))]);
                            break;
                        case 8 when step % 4 == 0:
                            source.Reset(("a", Value()), ("C", Value()));
                            break;
                        default:
                            if (source.Count > 0)
                                source.Set(Held(), Value());
                            break;
                    }
                    if (source.Count == 0)
                        source.Add((key, Value()));
                    var at = $"seed {seed}, step {step}, change {change}";
                    var isThrowing = touchy is { UntilItThrowsOnce: null, IsThrown: true } || touchy?.Refused is { } refused && source.ContainsKey(refused);
                    if (touchy is not null)
                    {
                        touchy.UntilItThrowsOnce = null;
                        touchy.IsThrown = false;
                    }
                    if (source.GroupBy(pair => pair.Key, StringComparer.OrdinalIgnoreCase).Any(group => group.Count() > 1))
                    {
                        isTiedSeen = true;
                        foreach (var fault in new[] { query.OperationFault, followed.OperationFault, first.Evaluation.Fault, last.Evaluation.Fault, count.Evaluation.Fault })
                            if (touchy is null)
                                AssertNames(fault);
                            else
                                Assert.IsNotNull(fault, at);
                        continue;
                    }
                    bool IsToBeRight(Exception? fault)
                    {
                        isThrownSeen |= isThrowing && fault is not null;
                        if (!isThrowing && (touchy is null || !before.SequenceEqual(source)))
                            Assert.IsNull(fault, $"{at}: {fault}");
                        return fault is null;
                    }
                    KeyValuePair<string, int> AsTheDictionaryTellsKeysApart(KeyValuePair<string, int> pair) =>
                        isKeyedByCase ? pair : new(pair.Key?.ToUpperInvariant()!, pair.Value);
                    List<KeyValuePair<string, int>> Pairs(IEnumerable<KeyValuePair<string, int>> pairs) =>
                        [.. pairs.Select(AsTheDictionaryTellsKeysApart).OrderBy(pair => pair.Key, StringComparer.Ordinal)];
                    foreach (var held in new[] { query, followed })
                        if (IsToBeRight(held.OperationFault))
                            CollectionAssert.AreEqual(Pairs(source), Pairs(held), at);
                    if (route != "select" && IsToBeRight(first.Evaluation.Fault))
                        Assert.AreEqual((null, AsTheDictionaryTellsKeysApart(source.FirstOrDefault())), (first.Evaluation.Fault, AsTheDictionaryTellsKeysApart(first.Evaluation.Result)), at);
                    if (IsToBeRight(last.Evaluation.Fault))
                        Assert.AreEqual((null, AsTheDictionaryTellsKeysApart(source.LastOrDefault())), (last.Evaluation.Fault, AsTheDictionaryTellsKeysApart(last.Evaluation.Result)), at);
                    if (IsToBeRight(count.Evaluation.Fault))
                        Assert.AreEqual((null, source.Count), count.Evaluation, at);
                }
            if (!ReferenceEquals(followed, query))
                followed.Dispose();
            if (touchy is null)
                Assert.AreEqual(0, reports.Count, string.Join(Environment.NewLine, reports));
        }
        Assert.AreEqual(isKeyedByCase, isTiedSeen);
        Assert.AreEqual(comparerKind == "a comparison which throws at times", isThrownSeen);
    }

    static void AssertRefused(Exception? fault)
    {
        while (fault is AggregateException { InnerExceptions.Count: 1 } or EvaluationFaultException)
            fault = fault.InnerException;
        Assert.IsInstanceOfType<NotSupportedException>(fault);
    }

    [TestMethod]
    [DynamicData(nameof(Refusals))]
    public void AComparerWhichThrowsForAKeyIsShownAsAFaultUntilTheKeyIsGone(string refusal, string announces, string route, bool observesElementsDirectly)
    {
        var comparer = new Touchy(StringComparer.Ordinal) { Refused = "x" };
        var source = Create(announces, comparer);
        source.Add(("a", 1), ("b", 2));
        var (observer, reports) = Observer(observesElementsDirectly);
        using var query = observer.ObserveReadOnlyDictionary(source);
        var followed = Follow(query, route);
        using (var first = followed.ObserveFirst(comparer))
        using (var count = followed.ObserveCount())
        {
            void AssertFaulted()
            {
                foreach (var fault in new[] { query.OperationFault, followed.OperationFault, first.Evaluation.Fault, count.Evaluation.Fault })
                    AssertRefused(fault);
                CollectionAssert.AreEquivalent(new KeyValuePair<string, int>[] { new("a", 1), new("b", 2) }, query.ToList());
            }
            switch (refusal)
            {
                case "adding":
                    source.Add(("x", 3));
                    break;
                case "adding a range":
                    source.Add(("c", 3), ("x", 4));
                    break;
                case "an exchange":
                    source.Exchange("a", "x", 3);
                    break;
                default:
                    source.Reset(("d", 3), ("x", 4));
                    break;
            }
            AssertFaulted();
            source.Add(("e", 5));
            AssertFaulted();
            source.Remove("x");
            foreach (var change in new Action[] { () => { }, () => source.Add(("f", 6)) })
            {
                change();
                Assert.IsNull(query.OperationFault);
                Assert.IsNull(followed.OperationFault);
                CollectionAssert.AreEquivalent(source.ToList(), query.ToList());
                CollectionAssert.AreEquivalent(source.ToList(), followed.ToList());
                Assert.AreEqual((null, source.First()), first.Evaluation);
                Assert.AreEqual((null, source.Count), count.Evaluation);
            }
        }
        if (!ReferenceEquals(followed, query))
            followed.Dispose();
        Assert.AreEqual(0, reports.Count, string.Join(Environment.NewLine, reports));
    }

    [TestMethod]
    [DynamicData(nameof(Refusals))]
    public void AComparerWhichThrowsOnceLeavesNothingWrongInSilence(string refusal, string announces, string route, bool observesElementsDirectly)
    {
        var kinds = new HashSet<ObserverFaultKind>();
        for (var comparisons = 0; comparisons < 80; ++comparisons)
        {
            var comparer = new Touchy(StringComparer.Ordinal);
            var source = Create(announces, comparer);
            source.Add(("a", 1), ("b", 2), ("c", 3));
            var (observer, _) = Observer(observesElementsDirectly);
            observer.UnhandledException += (_, e) => kinds.Add(e.Kind);
            using var query = observer.ObserveReadOnlyDictionary(source);
            var followed = Follow(query, route);
            using (var first = followed.ObserveFirst(comparer))
            using (var count = followed.ObserveCount())
            {
                comparer.UntilItThrowsOnce = comparisons;
                switch (refusal)
                {
                    case "adding":
                        source.Add(("d", 4));
                        break;
                    case "adding a range":
                        source.Add(("d", 4), ("e", 5));
                        break;
                    case "an exchange":
                        source.Exchange("a", "d", 4);
                        break;
                    default:
                        source.Reset(("d", 4), ("e", 5));
                        break;
                }
                var isThrown = comparer.UntilItThrowsOnce is null;
                comparer.UntilItThrowsOnce = null;
                var at = $"thrown after {comparisons} comparisons";
                foreach (var held in new[] { query, followed })
                    if (held.OperationFault is null)
                        CollectionAssert.AreEquivalent(source.ToList(), held.ToList(), at);
                if (first.Evaluation.Fault is null)
                    Assert.AreEqual(source.First(), first.Evaluation.Result, at);
                if (count.Evaluation.Fault is null)
                    Assert.AreEqual(source.Count, count.Evaluation.Result, at);
                source.Add(("f", 6));
                foreach (var held in new[] { query, followed })
                {
                    Assert.IsNull(held.OperationFault, at);
                    CollectionAssert.AreEquivalent(source.ToList(), held.ToList(), at);
                }
                Assert.AreEqual((null, source.First()), first.Evaluation, at);
                Assert.AreEqual((null, source.Count), count.Evaluation, at);
                if (!isThrown)
                    comparisons = 80;
            }
            if (!ReferenceEquals(followed, query))
                followed.Dispose();
        }
        Assert.IsFalse(kinds.Contains(ObserverFaultKind.LibraryDefect), "the comparer's exception was reported as a defect of the library");
    }

    [TestMethod]
    [DataRow("as a collection", false)]
    [DataRow("as a collection", true)]
    [DataRow("as a dictionary", false)]
    [DataRow("as a dictionary", true)]
    public void AHandlerWhichHasAllReadAgainPartwayThroughAChangeLeavesTheQueryRight(string announces, bool observesElementsDirectly)
    {
        var source = Create(announces, ignoringCase);
        source.Add(("a", 1), ("b", 2));
        var (observer, reports) = Observer(observesElementsDirectly);
        using var query = observer.ObserveReadOnlyDictionary(source);
        using var where = query.ObserveWhere((_, value) => value > 0);
        var isToChange = true;
        ((INotifyDictionaryChanged<string, int>)query).DictionaryChanged += (_, _) =>
        {
            if (!isToChange)
                return;
            isToChange = false;
            source.Exchange("b", "B", 3);
        };
        source.Exchange("a", "c", 4);
        Assert.IsFalse(isToChange);
        CollectionAssert.AreEquivalent(source.ToList(), query.ToList());
        CollectionAssert.AreEquivalent(source.ToList(), where.ToList());
        Assert.IsNull(where.OperationFault);
        Assert.AreEqual(0, reports.Count, string.Join(Environment.NewLine, reports));
    }

    [TestMethod]
    [DataRow("setting", "as a collection")]
    [DataRow("setting", "as a dictionary")]
    [DataRow("adding", "as a collection")]
    [DataRow("adding", "as a dictionary")]
    [DataRow("removing", "as a collection")]
    [DataRow("removing", "as a dictionary")]
    [DataRow("setting back", "as a collection")]
    [DataRow("setting back", "as a dictionary")]
    [DataRow("removing what is yet to join", "as a collection")]
    [DataRow("removing what is yet to join", "as a dictionary")]
    public void AHandlerWhichChangesTheDictionaryPartwayThroughAChangeLeavesTheQueryRight(string change, string announces)
    {
        var source = Create(announces, ignoringCase);
        source.Add(("a", 1), ("b", 2));
        var (observer, reports) = Observer(false);
        using var query = observer.ObserveReadOnlyDictionary(source);
        using var where = query.ObserveWhere((_, value) => value > 0);
        var isToChange = true;
        ((INotifyDictionaryChanged<string, int>)query).DictionaryChanged += (_, _) =>
        {
            if (!isToChange)
                return;
            isToChange = false;
            switch (change)
            {
                case "setting":
                    source.Set("b", 7);
                    break;
                case "adding":
                    source.Add(("e", 5));
                    break;
                case "removing":
                    source.Remove("b");
                    break;
                case "setting back":
                    source.Set("b", 2);
                    break;
                default:
                    source.Remove("c");
                    break;
            }
        };
        if (change == "setting back")
            source.RemoveAndSet("a", "b", 8);
        else
            source.Exchange("a", "c", 4);
        Assert.IsFalse(isToChange);
        CollectionAssert.AreEquivalent(source.ToList(), query.ToList());
        CollectionAssert.AreEquivalent(source.ToList(), where.ToList());
        Assert.IsNull(where.OperationFault);
        Assert.AreEqual(0, reports.Count, string.Join(Environment.NewLine, reports));
    }

    [TestMethod]
    [DataRow("adding a range", "as a collection")]
    [DataRow("adding a range", "as a dictionary")]
    [DataRow("removing a range", "as a collection")]
    [DataRow("removing a range", "as a dictionary")]
    [DataRow("an exchange", "as a collection")]
    [DataRow("an exchange", "as a dictionary")]
    public void AChangeInWhichTheComparerThrowsIsHeldWholeOrNotAtAll(string change, string announces)
    {
        foreach (var goesOnThrowing in new[] { false, true })
            for (var comparisons = 0; comparisons < 120; ++comparisons)
            {
                var comparer = new Touchy(StringComparer.Ordinal);
                var source = Create(announces, comparer);
                source.Add(("a", 1), ("b", 2), ("c", 3), ("d", 4));
                var (observer, _) = Observer(false);
                using var query = observer.ObserveReadOnlyDictionary(source);
                var before = query.ToList();
                var told = query.ToDictionary(pair => pair.Key, pair => pair.Value);
                ((INotifyDictionaryChanged<string, int>)query).DictionaryChanged += (_, e) =>
                {
                    if (e.Action is NotifyDictionaryChangedAction.Reset)
                        told = query.ToDictionary(pair => pair.Key, pair => pair.Value);
                    else
                    {
                        foreach (var (key, _) in e.OldItems)
                            told.Remove(key);
                        foreach (var (key, value) in e.NewItems)
                            told.Add(key, value);
                    }
                };
                comparer.GoesOnThrowing = goesOnThrowing;
                comparer.UntilItThrowsOnce = comparisons;
                switch (change)
                {
                    case "adding a range":
                        source.Add(("e", 5), ("f", 6), ("g", 7));
                        break;
                    case "removing a range":
                        source.RemoveRange("a", "c");
                        break;
                    default:
                        source.Exchange("a", "e", 5);
                        break;
                }
                comparer.UntilItThrowsOnce = null;
                var at = $"thrown after {comparisons} comparisons, {(goesOnThrowing ? "and from then on" : "once")}";
                CollectionAssert.AreEquivalent(query.OperationFault is null ? source.ToList() : before, query.ToList(), at);
                CollectionAssert.AreEquivalent(query.ToList(), told.ToList(), at);
                source.Add(("x", 9));
                Assert.IsNull(query.OperationFault, at);
                CollectionAssert.AreEquivalent(source.ToList(), query.ToList(), at);
                CollectionAssert.AreEquivalent(source.ToList(), told.ToList(), at);
            }
    }

    [TestMethod]
    [DataRow("as a collection")]
    [DataRow("as a dictionary")]
    public void ATieAnnouncedBeforeTheRemovalMadeWithItIsShownAsAFault(string announces)
    {
        var source = Create(announces, ignoringCase);
        source.Add(("a", 1), ("b", 2));
        var before = source.ToList();
        var (observer, _) = Observer(false);
        using var query = observer.ObserveReadOnlyDictionary(source);
        void AssertHeld()
        {
            AssertNames(query.OperationFault, "a", "A");
            CollectionAssert.AreEquivalent(before, query.ToList());
        }
        source.ExchangeAnnouncingLate("b", "A", 3, true, AssertHeld);
        AssertHeld();
        source.Remove("a");
        Assert.IsNull(query.OperationFault);
        CollectionAssert.AreEquivalent(source.ToList(), query.ToList());
    }

    [TestMethod]
    public void AChangeReadAsAnotherThreadsReadOfTheWholeFaultsIsNotDropped()
    {
        var comparer = new Touchy(StringComparer.Ordinal);
        var source = new TiedAnnouncingAsACollection<string>(comparer);
        source.Add(("a", 1));
        var (observer, _) = Observer(false);
        using var query = observer.ObserveReadOnlyDictionary(source);
        using var isPaused = new ManualResetEventSlim();
        using var goesOn = new ManualResetEventSlim();
        var adding = new Thread(() => source.AddCallingBack("b", 2, () =>
        {
            isPaused.Set();
            goesOn.Wait(TimeSpan.FromMinutes(1));
        }));
        adding.Start();
        Assert.IsTrue(isPaused.Wait(TimeSpan.FromMinutes(1)));
        comparer.UntilItThrowsOnce = 0;
        comparer.GoesOnThrowing = true;
        source.Reset(("a", 1), ("b", 2));
        comparer.UntilItThrowsOnce = null;
        AssertRefused(query.OperationFault);
        goesOn.Set();
        Assert.IsTrue(adding.Join(TimeSpan.FromMinutes(1)));
        Assert.IsNull(query.OperationFault);
        CollectionAssert.AreEquivalent(source.ToList(), query.ToList());
    }

    [TestMethod]
    [DataRow("as a collection")]
    [DataRow("as a dictionary")]
    public void ALookUpWhichThrowsWithinAResetLeavesTheFaultWhichNamesATie(string announces)
    {
        var comparer = new Touchy(ignoringCase);
        var source = Create(announces, comparer);
        source.Add(("a", 1), ("b", 2));
        var (observer, _) = Observer(false);
        using var query = observer.ObserveReadOnlyDictionary(source);
        var isToChange = true;
        ((INotifyDictionaryChanged<string, int>)query).DictionaryChanged += (_, _) =>
        {
            if (!isToChange)
                return;
            isToChange = false;
            comparer.UntilItThrowsOnce = 0;
            Assert.ThrowsExactly<NotSupportedException>(() => query.ContainsKey("z"));
            source.Add(("A", 3));
        };
        source.Reset(("a", 1), ("b", 2));
        Assert.IsFalse(isToChange);
        AssertNames(query.OperationFault, "a", "A");
    }
}