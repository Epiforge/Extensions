namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// What a consumer's comparer, or the equality or hashing of a key, an element or a result, throws as any query takes a change is reported once, on the query's collection observer, as the consumer's comparison naming that query, and never on the expression observer, as a defect of the library or as the throw of a handler
/// </summary>
[TestClass]
public class QueriesWhoseComparisonsThrow
{
    [ThreadStatic]
    static string? armed;
    [ThreadStatic]
    static int passed;
    [ThreadStatic]
    static bool threw;
    [ThreadStatic]
    static Exception? thrown;

    static void ThrowIfArmed(string what)
    {
        if (armed != what || --passed >= 0)
            return;
        armed = null;
        threw = true;
        throw thrown = new InvalidOperationException($"{what} threw");
    }

    public sealed class Key(int value)
    {
        public int Value { get; } = value;

        public override bool Equals(object? obj)
        {
            ThrowIfArmed("Equals");
            return obj is Key other && other.Value == Value;
        }

        public override int GetHashCode()
        {
            ThrowIfArmed("GetHashCode");
            return Value;
        }
    }

    /// <summary>
    /// A value announcing the changes of its key
    /// </summary>
    public sealed class Holder(int key) :
        INotifyPropertyChanged
    {
        Key key = new(key);

        public int Id { get; } = key;

        public Key Key
        {
            get => key;
            set
            {
                key = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Key)));
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged;
    }

    /// <summary>
    /// An element of a value type whose own equality and hashing can throw
    /// </summary>
    public readonly struct Place(Holder holder) :
        IEquatable<Place>
    {
        public Holder Holder { get; } = holder;

        public bool Equals(Place other)
        {
            ThrowIfArmed("Equals");
            return ReferenceEquals(other.Holder, Holder);
        }

        public override bool Equals(object? obj) =>
            obj is Place other && Equals(other);

        public override int GetHashCode()
        {
            ThrowIfArmed("GetHashCode");
            return Holder.Id;
        }
    }

    sealed class Reports
    {
        public Reports(bool observesElementsDirectly = false, string observer = "")
        {
            var expressionObserver = new ExpressionObserver(new ExpressionObserverOptions { ObservesElementsDirectly = observesElementsDirectly });
            expressionObserver.UnhandledException += (_, e) =>
            {
                reports.Add($"{e.Kind} on the expression observer{observer}");
                e.Handled = true;
            };
            Observer = new CollectionObserver(expressionObserver);
            Observer.UnhandledException += (_, e) =>
            {
                reports.Add($"{e.Kind} by {e.Query}{observer}");
                e.Handled = true;
            };
        }

        readonly List<string> reports = [];

        public CollectionObserver Observer { get; }

        public IReadOnlyList<string> Made =>
            reports;
    }

    [TestInitialize]
    public void Initialize()
    {
        armed = null;
        passed = 0;
        threw = false;
    }

    [TestCleanup]
    public void Cleanup() =>
        armed = null;

    /// <summary>
    /// Determines whether what threw is among what a query shows as its fault
    /// </summary>
    static bool IsShownBy(object query)
    {
        static bool isWithin(Exception? fault) =>
            fault is not null && (ReferenceEquals(fault, thrown) || isWithin(fault.InnerException) || fault is AggregateException { InnerExceptions: { } faults } && faults.Any(isWithin));
        return query is IObservableScalarQuery<Holder> { Evaluation.Fault: { } evaluationFault } && isWithin(evaluationFault) || query.GetType().GetProperty(nameof(IObservableCollectionQuery<>.OperationFault))?.GetValue(query) is Exception operationFault && isWithin(operationFault);
    }

    /// <summary>
    /// Has each comparison of a change throw in turn, asserting that whatever reports it does so once, as the comparison by the query, that one which nothing reports is thrown to whoever made the change, shown as the query's fault, or was asked only whether a result had changed, which leaves the query holding what it should, and that one is reported at all
    /// </summary>
    static void ThrowFromEachInTurn(string throwing, bool observesElementsDirectly, Func<CollectionObserver, (IDisposable Query, Action Change, Func<bool> IsRight)> make, bool sourceCompares)
    {
        var reported = 0;
        for (var passing = 0; ; ++passing)
        {
            Assert.IsTrue(passing < 1000);
            threw = false;
            var reports = new Reports(observesElementsDirectly);
            var (query, change, isRight) = make(reports.Observer);
            using var queried = query;
            var isShown = false;
            if (queried is INotifyPropertyChanged showing)
                showing.PropertyChanged += (_, _) => isShown |= threw && IsShownBy(queried);
            passed = passing;
            armed = throwing;
            try
            {
                change();
            }
            catch (InvalidOperationException) when (sourceCompares && threw && reports.Made.Count == 0)
            {
                isShown = true;
            }
            armed = null;
            if (!threw)
                break;
            Assert.IsTrue(reports.Made.Count <= 1, string.Join("; ", reports.Made));
            if (reports.Made.Count == 0)
            {
                Assert.IsTrue(isShown || IsShownBy(queried) || isRight(), $"comparison {passing + 1} threw, nothing tells of it, and the query is wrong");
                continue;
            }
            ++reported;
            Assert.AreEqual($"{ObserverFaultKind.ConsumerComparison} by {queried}", reports.Made[0]);
        }
        Assert.AreNotEqual(0, reported, "nothing which threw was reported, so this row does not try what it is for");
    }

    /// <summary>
    /// Each comparison made as a query over a dictionary takes a change of the dictionary, or of a value it holds, thrown from in turn, is shown as a fault or reported once as the comparison by that query, save one the dictionary itself makes, which it throws to whoever changes it
    /// </summary>
    [TestMethod]
    [DataRow("where", "a removal", "GetHashCode")]
    [DataRow("where", "an addition", "GetHashCode")]
    [DataRow("where", "a reset", "GetHashCode")]
    [DataRow("select", "a removal", "GetHashCode")]
    [DataRow("select", "an addition", "GetHashCode")]
    [DataRow("select", "a reset", "GetHashCode")]
    [DataRow("select", "a value", "GetHashCode")]
    [DataRow("select", "a value", "Equals")]
    [DataRow("to collection", "a removal", "GetHashCode")]
    [DataRow("to collection", "an addition", "GetHashCode")]
    [DataRow("to collection", "a reset", "GetHashCode")]
    [DataRow("to collection", "a value", "GetHashCode")]
    [DataRow("to collection", "a value", "Equals")]
    [DataRow("cast", "a removal", "GetHashCode")]
    [DataRow("cast", "an addition", "GetHashCode")]
    [DataRow("cast", "a reset", "GetHashCode")]
    [DataRow("concurrently", "a removal", "GetHashCode")]
    [DataRow("concurrently", "an addition", "GetHashCode")]
    [DataRow("concurrently", "a reset", "GetHashCode")]
    [DataRow("synchronized", "a removal", "Equals")]
    [DataRow("synchronized", "a removal", "GetHashCode")]
    [DataRow("synchronized", "an addition", "GetHashCode")]
    [DataRow("synchronized", "a replacement", "Equals")]
    [DataRow("synchronized", "a replacement", "GetHashCode")]
    [DataRow("synchronized", "a reset", "GetHashCode")]
    [DataRow("synchronized eventually", "a removal", "Equals")]
    [DataRow("synchronized eventually", "a removal", "GetHashCode")]
    [DataRow("synchronized eventually", "an addition", "GetHashCode")]
    [DataRow("synchronized eventually", "a replacement", "Equals")]
    [DataRow("synchronized eventually", "a replacement", "GetHashCode")]
    [DataRow("synchronized eventually", "a reset", "GetHashCode")]
    [DataRow("value for", "a removal", "Equals")]
    [DataRow("value for", "a removal", "GetHashCode")]
    [DataRow("value for", "an addition", "Equals")]
    [DataRow("value for", "a reset", "GetHashCode")]
    public void AQueryOverADictionaryReportsEachComparisonWhichThrowsOnceAsOne(string query, string change, string throwing) =>
        ThrowFromEachInTurn(throwing, false, observer =>
        {
            var held = new Holder(2);
            var source = new ObservableDictionary<Key, Holder> { [new(1)] = new(1), [new(2)] = held };
            var sourceQuery = observer.ObserveReadOnlyDictionary(source);
            var replacement = new Dictionary<Key, Holder> { [new(2)] = new(5) };
            IDisposable made = query switch
            {
                "where" => sourceQuery.ObserveWhere((key, value) => value.Id > 0),
                "select" => sourceQuery.ObserveSelect((key, value) => value.Key, (key, value) => value.Id),
                "to collection" => sourceQuery.ObserveToCollection((key, value) => value.Key),
                "cast" => sourceQuery.ObserveCast<object>(),
                "concurrently" => sourceQuery.ObserveConcurrently(),
                "synchronized" => sourceQuery.ObserveUsingSynchronizationContext(new Inline()),
                "synchronized eventually" => sourceQuery.ObserveUsingSynchronizationContextEventually(new Inline()),
                _ => sourceQuery.ObserveValueFor(new Key(2))
            };
            return (made, change switch
            {
                "a removal" => () => source.Remove(new Key(2)),
                "an addition" => () => source.Add(new(3), new(3)),
                "a replacement" => () => source[new(2)] = new(5),
                "a reset" => () => source.Reset(replacement),
                _ => () => held.Key = new(4)
            }, () => change == "a value" && (made is IObservableDictionaryQuery<Key, int> selected ? selected.Keys : (IEnumerable<Key>)made).Select(key => key.Value).OrderBy(value => value).SequenceEqual([1, 4]));
        }, true);

    /// <summary>
    /// What the equality of a result throws as the result is compared with the one before it is shown as a fault or reported once as the comparison by the query whose result it is
    /// </summary>
    [TestMethod]
    [DataRow("a replacement")]
    [DataRow("a reset")]
    public void AValueReportsTheComparisonWithTheOneBeforeItWhichThrowsOnceAsOne(string change) =>
        ThrowFromEachInTurn("Equals", false, observer =>
        {
            var source = new ObservableDictionary<int, Place> { [1] = new(new(1)), [2] = new(new(2)) };
            var replacement = new Dictionary<int, Place> { [2] = new(new(5)) };
            return (observer.ObserveReadOnlyDictionary(source).ObserveValueFor(2), change == "a replacement" ? () => source[2] = new(new(5)) : () => source.Reset(replacement), () => false);
        }, true);

    /// <summary>
    /// Each comparison a query makes as it takes a change of a collection, thrown from in turn, is shown as a fault or reported once as the comparison by that query
    /// </summary>
    [TestMethod]
    [DataRow("select", "a key", "Equals", false)]
    [DataRow("order by", "an addition", "Equals", false)]
    [DataRow("order by", "an addition", "GetHashCode", false)]
    [DataRow("order by", "an addition", "GetHashCode", true)]
    [DataRow("order by", "a reset", "GetHashCode", false)]
    [DataRow("to dictionary", "an addition", "GetHashCode", false)]
    [DataRow("to dictionary", "a reset", "GetHashCode", false)]
    public void AQueryOverACollectionReportsEachComparisonWhichThrowsOnceAsOne(string query, string change, string throwing, bool observesElementsDirectly) =>
        ThrowFromEachInTurn(throwing, observesElementsDirectly, observer =>
        {
            var holder = new Holder(2);
            var source = new ObservableRangeCollection<Place>([new(new(1)), new(holder), new(new(3))]);
            var sourceQuery = observer.ObserveReadOnlyList(source);
            return (query switch
            {
                "select" => sourceQuery.ObserveSelect(place => place.Holder.Key),
                "order by" => sourceQuery.ObserveOrderBy(place => place.Holder.Id),
                _ => sourceQuery.ObserveToDictionary(place => place.Holder.Key)
            }, change switch
            {
                "a key" => () => holder.Key = new(4),
                "an addition" => () => source.Add(new(new(2))),
                _ => () => source.Reset([new(new(5)), new(new(6))])
            }, () => query == "select" && sourceQuery.ObserveSelect(place => place.Holder.Id).Count == source.Count && holder.Key.Value == 4);
        }, false);

    /// <summary>
    /// Each comparison a grouping or a lookup makes as it takes a change, those of the elements sharing a group and those of the parts a lookup is made of among them, thrown from in turn, is shown as a fault or reported once as the comparison by that query, or leaves the groups as they should be
    /// </summary>
    [TestMethod]
    [DataRow("group by", "a key", "Equals")]
    [DataRow("group by", "a key", "GetHashCode")]
    [DataRow("group by", "an addition", "GetHashCode")]
    [DataRow("group by", "a removal", "Equals")]
    [DataRow("group by", "a removal", "GetHashCode")]
    [DataRow("to lookup", "a key", "Equals")]
    [DataRow("to lookup", "a key", "GetHashCode")]
    [DataRow("to lookup", "an addition", "Equals")]
    [DataRow("to lookup", "an addition", "GetHashCode")]
    [DataRow("to lookup", "a removal", "Equals")]
    [DataRow("to lookup", "a removal", "GetHashCode")]
    public void AGroupingReportsEachComparisonWhichThrowsOnceAsOne(string query, string change, string throwing) =>
        ThrowFromEachInTurn(throwing, false, observer =>
        {
            var holder = new Holder(2);
            var source = new ObservableRangeCollection<Place>([new(new(1)), new(new(2)), new(new(2)), new(holder), new(new(2)), new(new(2)), new(new(3))]);
            var sourceQuery = observer.ObserveReadOnlyList(source);
            IDisposable made = query == "group by" ? sourceQuery.ObserveGroupBy(place => place.Holder.Key) : sourceQuery.ObserveToLookup(place => place.Holder.Key);
            static string describe(IEnumerable<(int Key, int Count)> groups) =>
                string.Join(",", groups.OrderBy(group => group));
            return (made, change switch
            {
                "a key" => () => holder.Key = new(4),
                "an addition" => () => source.Add(new(new(5))),
                _ => () => source.RemoveAt(3)
            }, () => describe((made is IObservableDictionaryQuery<Key, IObservableGrouping<Key, Place>> lookup ? lookup.Values : (IEnumerable<IObservableGrouping<Key, Place>>)made).Select(group => (group.Key.Value, group.Count))) == describe(source.GroupBy(place => place.Holder.Key.Value).Select(group => (group.Key, group.Count()))));
        }, false);

    /// <summary>
    /// A context which runs at once what it is given
    /// </summary>
    sealed class Inline :
        SynchronizationContext
    {
        public override void Post(SendOrPostCallback d, object? state) =>
            d(state);

        public override void Send(SendOrPostCallback d, object? state) =>
            d(state);
    }

    /// <summary>
    /// What the comparisons of a dictionary queried through another query throw as that one changes is reported once, as the comparison by the query over it and on that query's observer, and not as the throw of a handler of the one it reads
    /// </summary>
    [TestMethod]
    [DataRow("a removal", "Equals", true)]
    [DataRow("a removal", "Equals", false)]
    [DataRow("a removal", "GetHashCode", true)]
    [DataRow("a removal", "GetHashCode", false)]
    [DataRow("an addition", "GetHashCode", true)]
    [DataRow("an addition", "GetHashCode", false)]
    [DataRow("a replacement", "Equals", true)]
    [DataRow("a replacement", "Equals", false)]
    [DataRow("a reset", "GetHashCode", true)]
    [DataRow("a reset", "GetHashCode", false)]
    public void ADictionaryQueriedThroughAnotherReportsEachComparisonWhichThrowsOnceAsItsOwn(string change, string throwing, bool isOfTheSameObserver)
    {
        var reported = 0;
        for (var passing = 0; ; ++passing)
        {
            Assert.IsTrue(passing < 1000);
            threw = false;
            var reports = new Reports(observer: " of the first");
            var others = isOfTheSameObserver ? reports : new Reports(observer: " of the second");
            var source = new ObservableDictionary<Key, Holder> { [new(1)] = new(1), [new(2)] = new(2) };
            var replacement = new Dictionary<Key, Holder> { [new(2)] = new(5) };
            using var first = reports.Observer.ObserveReadOnlyDictionary(source);
            using var second = others.Observer.ObserveReadOnlyDictionary(first);
            passed = passing;
            armed = throwing;
            var isThrownToTheChanger = false;
            try
            {
                switch (change)
                {
                    case "a removal":
                        source.Remove(new Key(2));
                        break;
                    case "an addition":
                        source.Add(new(3), new(3));
                        break;
                    case "a replacement":
                        source[new(2)] = new(5);
                        break;
                    default:
                        source.Reset(replacement);
                        break;
                }
            }
            catch (InvalidOperationException) when (threw)
            {
                isThrownToTheChanger = true;
            }
            armed = null;
            if (!threw)
                break;
            string[] made = [.. reports.Made.Concat(isOfTheSameObserver ? [] : others.Made)];
            if (isThrownToTheChanger)
            {
                Assert.AreEqual(0, made.Length, string.Join("; ", made));
                continue;
            }
            Assert.AreEqual($"{ObserverFaultKind.ConsumerComparison} by {second}{(isOfTheSameObserver ? " of the first" : " of the second")}", string.Join("; ", made));
            ++reported;
        }
        Assert.AreNotEqual(0, reported, "nothing which threw was reported, so this row does not try what it is for");
    }

    /// <summary>
    /// A value the library makes and is to dispose of
    /// </summary>
    public sealed class Made :
        IDisposable
    {
        public static Made Of(Holder holder) =>
            new();

        public void Dispose()
        {
        }
    }

    /// <summary>
    /// Each comparison made as a query which applies its changes later finds which values the library made a change takes away, thrown from in turn, is reported once as the comparison
    /// </summary>
    [TestMethod]
    [DataRow("a removal")]
    [DataRow("a replacement")]
    public void AQueryLettingGoOfMadeValuesReportsEachComparisonWhichThrowsOnceAsOne(string change)
    {
        var reported = 0;
        for (var passing = 0; ; ++passing)
        {
            Assert.IsTrue(passing < 1000);
            threw = false;
            var reports = new List<string>();
            var options = new ExpressionObserverOptions();
            options.AddMethodReturnValueDisposal(typeof(Made).GetMethod(nameof(Made.Of))!);
            var observer = new CollectionObserver(new ExpressionObserver(options));
            observer.UnhandledException += (_, e) =>
            {
                reports.Add($"{e.Kind} by {e.Query}");
                e.Handled = true;
            };
            var source = new ObservableDictionary<Key, Holder> { [new(1)] = new(1), [new(2)] = new(2) };
            using var sourceQuery = observer.ObserveReadOnlyDictionary(source);
            using var made = sourceQuery.ObserveSelect((key, value) => key, (key, value) => Made.Of(value));
            using var view = made.ObserveUsingSynchronizationContextEventually(new Inline());
            passed = passing;
            armed = "GetHashCode";
            try
            {
                if (change == "a removal")
                    source.Remove(new Key(2));
                else
                    source[new(2)] = new(5);
            }
            catch (InvalidOperationException) when (threw && reports.Count == 0)
            {
            }
            armed = null;
            if (!threw)
                break;
            Assert.IsTrue(reports.Count <= 1, string.Join("; ", reports));
            if (reports.Count == 0)
                continue;
            if (reports[0].EndsWith($" by {view}", StringComparison.Ordinal))
                ++reported;
            Assert.IsTrue(reports[0].StartsWith($"{nameof(ObserverFaultKind.ConsumerComparison)} by ", StringComparison.Ordinal), $"comparison {passing + 1}: {reports[0]}");
        }
        Assert.AreNotEqual(0, reported, "nothing which threw was reported by the query, so this row does not try what it is for");
    }
}