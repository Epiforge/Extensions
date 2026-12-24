namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// What a consumer's comparer, or the equality or hashing of a key or an element, throws as a grouping or a lookup takes a change is reported once, on its collection observer, as the consumer's comparison naming that query, and never on the expression observer, as a defect of the library or as the throw of a handler
/// </summary>
[TestClass]
public class GroupingsWhoseKeysComparisonsThrow
{
    [ThreadStatic]
    static string? armed;
    [ThreadStatic]
    static List<Exception>? thrown;

    static void ThrowIfArmed(string what)
    {
        if (armed != what)
            return;
        var exception = new InvalidOperationException($"{what} threw");
        (thrown ??= []).Add(exception);
        throw exception;
    }

    public sealed class Key(int value)
    {
        public int Value { get; } = value;

        public override bool Equals(object? obj)
        {
            ThrowIfArmed("a key's Equals");
            return obj is Key other && other.Value == Value;
        }

        public override int GetHashCode()
        {
            ThrowIfArmed("a key's GetHashCode");
            return Value;
        }
    }

    public sealed class KeyComparer :
        IEqualityComparer<Key>
    {
        public bool Equals(Key? x, Key? y)
        {
            ThrowIfArmed("the comparer's Equals");
            return x?.Value == y?.Value;
        }

        public int GetHashCode(Key obj)
        {
            ThrowIfArmed("the comparer's GetHashCode");
            return obj.Value;
        }
    }

    /// <summary>
    /// An element announcing the changes of its key
    /// </summary>
    public sealed class Holder(int key) :
        INotifyPropertyChanged
    {
        Key key = new(key);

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
    public readonly struct Place(int id, Holder holder) :
        IEquatable<Place>
    {
        public Holder Holder { get; } = holder;

        public int Id { get; } = id;

        public bool Equals(Place other)
        {
            ThrowIfArmed("an element's Equals");
            return other.Id == Id;
        }

        public override bool Equals(object? obj) =>
            obj is Place other && Equals(other);

        public override int GetHashCode()
        {
            ThrowIfArmed("an element's GetHashCode");
            return Id;
        }
    }

    sealed class Reports
    {
        public Reports(bool observesElementsDirectly)
        {
            var expressionObserver = new ExpressionObserver(new ExpressionObserverOptions { ObservesElementsDirectly = observesElementsDirectly });
            expressionObserver.UnhandledException += (_, e) =>
            {
                onExpressionObserver.Add($"{e.Kind}: {e.Exception.Message}");
                e.Handled = true;
            };
            Observer = new CollectionObserver(expressionObserver);
            Observer.UnhandledException += (_, e) =>
            {
                onCollectionObserver.Add((e.Kind, e.Subject, e.Exception, e.Query?.ToString()));
                e.Handled = true;
            };
        }

        readonly List<(ObserverFaultKind Kind, object? Subject, Exception Exception, string? Query)> onCollectionObserver = [];
        readonly List<string> onExpressionObserver = [];

        public CollectionObserver Observer { get; }

        public void AssertOneComparisonOf(string? query)
        {
            Assert.IsNotNull(thrown, "nothing which threw ran, so this row does not try what it is for");
            Assert.AreEqual(string.Empty, string.Join("; ", onExpressionObserver), "the expression observer was told");
            Assert.AreEqual(nameof(ObserverFaultKind.ConsumerComparison), string.Join("; ", onCollectionObserver.Select(report => report.Kind)));
            var (_, subject, exception, reported) = onCollectionObserver[0];
            Assert.IsNull(subject);
            Assert.IsTrue(thrown.Any(one => ReferenceEquals(one, exception)));
            Assert.AreEqual(query, reported);
        }
    }

    static IObservableCollectionQuery<IObservableGrouping<Key, TElement>> Group<TElement>(IObservableCollectionQuery<TElement> source, Expression<Func<TElement, Key>> keySelector, string query, string throwing) =>
        (query, throwing.StartsWith("the comparer", StringComparison.Ordinal)) switch
        {
            ("group by", false) => source.ObserveGroupBy(keySelector),
            ("group by", true) => source.ObserveGroupBy(keySelector, new KeyComparer()),
            (_, false) => source.ObserveToLookup(keySelector),
            _ => source.ObserveToLookup(keySelector, new KeyComparer())
        };

    public static IEnumerable<object[]> KeyRows =>
        from query in new[] { "group by", "to lookup" }
        from change in new[] { "a key", "an addition", "additions", "a removal", "a replacement", "a reset" }
        from throwing in new[] { "a key's Equals", "a key's GetHashCode", "the comparer's Equals", "the comparer's GetHashCode" }
        from observesElementsDirectly in new[] { false, true }
        select new object[] { query, change, throwing, observesElementsDirectly };

    public static IEnumerable<object[]> ElementRows =>
        from query in new[] { "group by", "to lookup" }
        from change in new[] { "a key", "an addition", "a removal" }
        from throwing in new[] { "an element's Equals", "an element's GetHashCode" }
        from observesElementsDirectly in new[] { false, true }
        select new object[] { query, change, throwing, observesElementsDirectly };

    [TestInitialize]
    public void Initialize()
    {
        armed = null;
        thrown = null;
    }

    [TestCleanup]
    public void Cleanup() =>
        armed = null;

    /// <summary>
    /// A comparison of keys which throws as a grouping or a lookup takes a change is reported once as the comparison, the change returning to whoever made it and what else hears of it being told
    /// </summary>
    [TestMethod]
    [DynamicData(nameof(KeyRows))]
    public void AComparisonOfKeysWhichThrowsIsReportedOnceAsOne(string query, string change, string throwing, bool observesElementsDirectly)
    {
        var reports = new Reports(observesElementsDirectly);
        var source = new ObservableRangeCollection<Holder>([new(1), new(2), new(3)]);
        using var sourceQuery = reports.Observer.ObserveReadOnlyList(source);
        using var groups = Group(sourceQuery, holder => holder.Key, query, throwing);
        using var values = sourceQuery.ObserveSelect(holder => holder.Key.Value);
        var described = groups.ToString();
        var told = 0;
        source[1].PropertyChanged += (_, _) => ++told;
        source.CollectionChanged += (_, _) => ++told;
        armed = throwing;
        switch (change)
        {
            case "a key":
                source[1].Key = new(3);
                break;
            case "an addition":
                source.Add(new(2));
                break;
            case "additions":
                source.AddRange([new(2), new(2), new(3)]);
                break;
            case "a removal":
                source.RemoveAt(1);
                break;
            case "a replacement":
                source[1] = new(3);
                break;
            default:
                source.Reset([new(2), new(2), new(3)]);
                break;
        }
        armed = null;
        reports.AssertOneComparisonOf(described);
        Assert.AreEqual(1, told);
        CollectionAssert.AreEqual(source.Select(holder => holder.Key.Value).ToList(), values.ToList());
    }

    /// <summary>
    /// A comparison of elements of a value type which throws as a grouping or a lookup takes a change is reported once as the comparison
    /// </summary>
    [TestMethod]
    [DynamicData(nameof(ElementRows))]
    public void AComparisonOfElementsWhichThrowsIsReportedOnceAsOne(string query, string change, string throwing, bool observesElementsDirectly)
    {
        var reports = new Reports(observesElementsDirectly);
        var holders = new Holder[] { new(1), new(2), new(2) };
        var source = new ObservableCollection<Place>([new(1, holders[0]), new(2, holders[1]), new(3, holders[2])]);
        using var sourceQuery = reports.Observer.ObserveReadOnlyList(source);
        using var groups = Group(sourceQuery, place => place.Holder.Key, query, throwing);
        var described = groups.ToString();
        armed = throwing;
        switch (change)
        {
            case "a key":
                holders[1].Key = new(3);
                break;
            case "an addition":
                source.Add(new(2, holders[1]));
                break;
            default:
                source.RemoveAt(1);
                break;
        }
        armed = null;
        reports.AssertOneComparisonOf(described);
    }
}