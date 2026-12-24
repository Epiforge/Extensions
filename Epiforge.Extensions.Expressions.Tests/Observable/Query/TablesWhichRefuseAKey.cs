namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// A key one of the library's own tables refuses, as it holds it already, is a defect of the library where no comparison of the consumer's throws, and is never reported as the consumer's comparison
/// </summary>
[TestClass]
public class TablesWhichRefuseAKey
{
    sealed class Key(int value)
    {
        [ThreadStatic]
        internal static int PassedBeforeThrowing;

        readonly int value = value;

        public override bool Equals(object? obj) =>
            obj is Key other && other.value == value;

        public override int GetHashCode()
        {
            if (PassedBeforeThrowing > 0 && --PassedBeforeThrowing == 0)
                throw new InvalidOperationException("the key's hashing threw");
            return value;
        }
    }

    /// <summary>
    /// Tells numbers apart until it takes every one for the same, throwing nothing
    /// </summary>
    sealed class Wavering :
        IEqualityComparer<int>
    {
        internal int AnswersLeft = int.MaxValue;
        internal bool HasWavered;

        public bool Equals(int x, int y)
        {
            if (x != y && --AnswersLeft < 0)
                return HasWavered = true;
            return x == y;
        }

        public int GetHashCode(int obj) =>
            0;
    }

    sealed class Inline :
        SynchronizationContext
    {
        public override void Post(SendOrPostCallback d, object? state) =>
            d(state);

        public override void Send(SendOrPostCallback d, object? state) =>
            d(state);
    }

    static (CollectionObserver Observer, List<string> Reports) Observer()
    {
        var reports = new List<string>();
        var expressionObserver = new ExpressionObserver();
        expressionObserver.UnhandledException += (_, e) =>
        {
            reports.Add($"{e.Kind} on the expression observer: {e.Exception.Message}");
            e.Handled = true;
        };
        var observer = new CollectionObserver(expressionObserver);
        observer.UnhandledException += (_, e) =>
        {
            reports.Add($"{e.Kind}: {e.Exception.Message}");
            e.Handled = true;
        };
        return (observer, reports);
    }

    /// <summary>
    /// A key a query kept as its comparison threw as it left is refused as it is added again, when nothing of the consumer's throws, which is reported as the defect it is
    /// </summary>
    [TestMethod]
    [DataRow("where")]
    [DataRow("select")]
    [DataRow("to collection")]
    [DataRow("cast")]
    public void AKeyLeftBehindByAComparisonWhichThrewIsRefusedAsADefect(string kind)
    {
        var refusals = 0;
        for (var passed = 1; ; ++passed)
        {
            Assert.IsTrue(passed < 1000);
            var (observer, reports) = Observer();
            var source = new ObservableDictionary<Key, int> { [new(1)] = 1, [new(2)] = 2 };
            using var sourceQuery = observer.ObserveReadOnlyDictionary(source);
            using IDisposable query = kind switch
            {
                "where" => sourceQuery.ObserveWhere((key, value) => value > 0),
                "select" => sourceQuery.ObserveSelect((key, value) => key, (key, value) => value),
                "to collection" => sourceQuery.ObserveToCollection((key, value) => value),
                _ => sourceQuery.ObserveCast<object>()
            };
            Key.PassedBeforeThrowing = passed;
            try
            {
                source.Remove(new Key(2));
            }
            catch (InvalidOperationException)
            {
            }
            var isPast = Key.PassedBeforeThrowing > 0;
            Key.PassedBeforeThrowing = 0;
            if (isPast)
                break;
            reports.Clear();
            source.Remove(new Key(2));
            reports.Clear();
            source.Add(new(2), 2);
            refusals += reports.Count;
            Assert.IsTrue(reports.All(report => report.StartsWith(nameof(ObserverFaultKind.LibraryDefect), StringComparison.Ordinal)), string.Join("; ", reports));
        }
        Assert.AreNotEqual(0, refusals, "no key was refused, so this row does not try what it is for");
    }

    /// <summary>
    /// A comparer which throws nothing is never reported as having thrown, whatever a table refuses because of what it answers
    /// </summary>
    [TestMethod]
    [DataRow("where")]
    [DataRow("select")]
    [DataRow("to collection")]
    [DataRow("cast")]
    [DataRow("concurrently")]
    [DataRow("synchronized")]
    [DataRow("synchronized eventually")]
    [DataRow("over another")]
    [DataRow("to dictionary")]
    [DataRow("to lookup")]
    [DataRow("group by")]
    [DataRow("distinct")]
    public void AComparerWhichThrowsNothingIsNeverReportedAsAComparison(string kind)
    {
        foreach (var change in new[] { "add", "remove", "replace", "reset" })
            for (var answers = 0; ; ++answers)
            {
                Assert.IsTrue(answers < 1000);
                var (observer, reports) = Observer();
                var comparer = new Wavering();
                var dictionary = new ObservableDictionary<int, int>(comparer) { [1] = 1, [2] = 2, [3] = 3 };
                var list = new ObservableRangeCollection<int>([1, 2, 3]);
                using var dictionaryQuery = observer.ObserveReadOnlyDictionary(dictionary);
                using var listQuery = observer.ObserveReadOnlyList(list);
                using IDisposable query = kind switch
                {
                    "where" => dictionaryQuery.ObserveWhere((key, value) => value > 0),
                    "select" => dictionaryQuery.ObserveSelect((key, value) => key, (key, value) => value, comparer),
                    "to collection" => dictionaryQuery.ObserveToCollection((key, value) => value),
                    "cast" => dictionaryQuery.ObserveCast<object>(),
                    "concurrently" => dictionaryQuery.ObserveConcurrently(),
                    "synchronized" => dictionaryQuery.ObserveUsingSynchronizationContext(new Inline()),
                    "synchronized eventually" => dictionaryQuery.ObserveUsingSynchronizationContextEventually(new Inline()),
                    "over another" => observer.ObserveReadOnlyDictionary(dictionaryQuery),
                    "to dictionary" => listQuery.ObserveToDictionary(element => element, comparer),
                    "to lookup" => listQuery.ObserveToLookup(element => element, comparer),
                    "group by" => listQuery.ObserveGroupBy(element => element, comparer),
                    _ => listQuery.ObserveDistinct(comparer)
                };
                comparer.AnswersLeft = answers;
                try
                {
                    switch (change)
                    {
                        case "add":
                            dictionary.Add(4, 4);
                            list.Add(4);
                            break;
                        case "remove":
                            dictionary.Remove(2);
                            list.Remove(2);
                            break;
                        case "replace":
                            dictionary.ReplaceRange([2], [new(5, 5)]);
                            list[1] = 5;
                            break;
                        default:
                            dictionary.Reset(new Dictionary<int, int> { [5] = 5, [6] = 6, [7] = 7 });
                            list.Reset([5, 6, 7]);
                            break;
                    }
                }
                catch (ArgumentException)
                {
                }
                comparer.AnswersLeft = int.MaxValue;
                Assert.IsFalse(reports.Any(report => report.StartsWith(nameof(ObserverFaultKind.ConsumerComparison), StringComparison.Ordinal)), $"{change} after {answers} answers: {string.Join("; ", reports)}");
                if (!comparer.HasWavered)
                    break;
            }
    }

    /// <summary>
    /// A key whose hashing throws, once, what a table refusing a key throws, after as many hashings as it is told
    /// </summary>
    sealed class Refusing(int value)
    {
        [ThreadStatic]
        internal static int PassedBeforeThrowing;

        internal int Value { get; } = value;

        public override bool Equals(object? obj) =>
            obj is Refusing other && other.Value == Value;

        public override int GetHashCode()
        {
            if (PassedBeforeThrowing > 0 && --PassedBeforeThrowing == 0)
                throw new ArgumentException("the key's hashing threw");
            return Value;
        }
    }

    /// <summary>
    /// An exception of the kind a table refusing a key throws, which a comparison throws where no key is refused, is reported once as the comparison by the query, whichever way the query changes its table
    /// </summary>
    [TestMethod]
    [DataRow("where", "add")]
    [DataRow("where", "reset")]
    [DataRow("concurrently", "reset")]
    [DataRow("synchronized", "add")]
    [DataRow("synchronized", "replace")]
    [DataRow("synchronized", "reset")]
    [DataRow("synchronized eventually", "add")]
    [DataRow("synchronized eventually", "replace")]
    [DataRow("synchronized eventually", "reset")]
    [DataRow("over another", "reset")]
    [DataRow("to dictionary", "reset")]
    public void AComparisonThrowingWhatARefusalThrowsIsReportedOnceAsOne(string kind, string change)
    {
        var reported = 0;
        for (var passed = 1; ; ++passed)
        {
            Assert.IsTrue(passed < 1000);
            var reports = new List<string>();
            var observer = new CollectionObserver(new ExpressionObserver());
            observer.UnhandledException += (_, e) =>
            {
                reports.Add($"{e.Kind} by {e.Query}");
                e.Handled = true;
            };
            var dictionary = new ObservableDictionary<Refusing, int> { [new(1)] = 1, [new(2)] = 2 };
            var list = new ObservableRangeCollection<Refusing>([new(1), new(2)]);
            using var dictionaryQuery = observer.ObserveReadOnlyDictionary(dictionary);
            using var listQuery = observer.ObserveReadOnlyList(list);
            using IDisposable query = kind switch
            {
                "where" => dictionaryQuery.ObserveWhere((key, value) => value > 0),
                "concurrently" => dictionaryQuery.ObserveConcurrently(),
                "synchronized" => dictionaryQuery.ObserveUsingSynchronizationContext(new Inline()),
                "synchronized eventually" => dictionaryQuery.ObserveUsingSynchronizationContextEventually(new Inline()),
                "over another" => observer.ObserveReadOnlyDictionary(dictionaryQuery),
                _ => listQuery.ObserveToDictionary(element => element)
            };
            Refusing.PassedBeforeThrowing = passed;
            try
            {
                switch (change)
                {
                    case "add":
                        dictionary.Add(new(5), 5);
                        break;
                    case "replace":
                        dictionary[new(2)] = 5;
                        break;
                    default:
                        dictionary.Reset(new Dictionary<Refusing, int> { [new(5)] = 5, [new(6)] = 6 });
                        list.Reset([new(5), new(6)]);
                        break;
                }
            }
            catch (ArgumentException) when (reports.Count == 0)
            {
            }
            var isPast = Refusing.PassedBeforeThrowing > 0;
            Refusing.PassedBeforeThrowing = 0;
            if (isPast)
                break;
            if (reports.Count == 0)
                continue;
            ++reported;
            Assert.AreEqual($"{nameof(ObserverFaultKind.ConsumerComparison)} by {query}", string.Join("; ", reports), $"hashing {passed}");
        }
        Assert.AreNotEqual(0, reported, "nothing which threw was reported, so this row does not try what it is for");
    }
}