namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// Groupings, aggregates with a function of the consumer's, and filters, projections and lookups of dictionaries call the consumer's code as they first read without holding what they are built over, so that threads building them over each other's sources end; what changes meanwhile is taken once, and a build whose own reads change its source ends where those changes do
/// </summary>
[TestClass]
public class QueriesBuiltAtOnceOverEachOthersSources
{
    /// <summary>
    /// An element which does something once, as its value is next read
    /// </summary>
    public sealed class Element(string name, int value) :
        INotifyPropertyChanged
    {
        Action? onNextRead;
        int value = value;

        public int Current =>
            Volatile.Read(ref value);

        public string Name =>
            name;

        public int Value
        {
            get
            {
                Interlocked.Exchange(ref onNextRead, null)?.Invoke();
                return Current;
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged;

        public void Change(int changed)
        {
            Interlocked.Exchange(ref value, changed);
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Value)));
        }

        public void OnNextRead(Action action) =>
            onNextRead = action;

        public override string ToString() =>
            name;
    }

    /// <summary>
    /// A list and a dictionary of the same elements, each with the query observing it
    /// </summary>
    sealed class Side(CollectionObserver observer, string name, int count)
    {
        internal readonly ObservableDictionary<string, Element> Dictionary = new(Enumerable.Range(0, count).ToDictionary(i => $"{name}{i}", i => new Element($"{name}{i}", i)));
        internal readonly ObservableCollection<Element> List = [];
        IObservableDictionaryQuery<string, Element>? dictionaryQuery;
        IObservableCollectionQuery<Element>? listQuery;

        internal Element this[int index] =>
            Dictionary[$"{name}{index}"];

        internal Side Observed()
        {
            foreach (var key in Dictionary.Keys.OrderBy(key => key, StringComparer.Ordinal))
                List.Add(Dictionary[key]);
            listQuery = observer.ObserveReadOnlyList(List);
            dictionaryQuery = observer.ObserveReadOnlyDictionary(Dictionary);
            return this;
        }

        /// <summary>
        /// Builds a query over the side's list or dictionary, yielding what shows what it holds
        /// </summary>
        internal Func<string> Build(string kind)
        {
            switch (kind)
            {
                case grouping:
                    var groups = listQuery!.ObserveGroupBy(element => element.Value % 3);
                    return () => In(groups.Where(group => group.Count > 0).Select(group => $"{group.Key}:{In(group)}"));
                case aggregate:
                    var ofList = listQuery!.ObserveAggregate(() => 0, (total, element) => total + element.Value, total => total);
                    return () => $"{ofList.Evaluation.Fault?.Message}{ofList.Evaluation.Result}";
                case dictionaryAggregate:
                    var ofDictionary = dictionaryQuery!.ObserveAggregate(() => 0, (total, key, element) => total + element.Value, total => total);
                    return () => $"{ofDictionary.Evaluation.Fault?.Message}{ofDictionary.Evaluation.Result}";
                case dictionaryFilter:
                    var where = dictionaryQuery!.ObserveWhere((key, element) => element.Value % 3 != 1);
                    return () => In(where.Keys);
                case dictionaryProjection:
                    var select = dictionaryQuery!.ObserveSelect((key, element) => key, (key, element) => element.Value);
                    return () => In(select.Keys.Select(key => $"{key}:{select[key]}"));
                case dictionaryLookup:
                    var lookup = dictionaryQuery!.ObserveToCollection((key, element) => element.Value).ObserveToLookup(value => value % 3);
                    return () => In(lookup.Keys.Select(key => lookup.TryGetValue(key, out var group) && group.Count > 0 ? $"{key}:{In(group)}" : null).OfType<string>());
                default:
                    var filtered = listQuery!.ObserveWhere(element => element.Value % 3 != 1);
                    return () => In(filtered);
            }
        }

        internal string Makes(string kind)
        {
            var elements = kind.StartsWith("dictionary", StringComparison.Ordinal) ? Dictionary.Values : (IEnumerable<Element>)List;
            return kind switch
            {
                grouping => In(elements.GroupBy(element => element.Current % 3).Select(group => $"{group.Key}:{In(group)}")),
                aggregate or dictionaryAggregate => $"{elements.Sum(element => element.Current)}",
                dictionaryFilter or filter => In(elements.Where(element => element.Current % 3 != 1)),
                dictionaryProjection => In(elements.Select(element => $"{element}:{element.Current}")),
                _ => In(elements.GroupBy(element => element.Current % 3).Select(group => $"{group.Key}:{In(group.Select(element => $"{element.Current}"))}"))
            };
        }

        /// <summary>
        /// Takes up and lets go of a query over the list or the dictionary, as code of the consumer's reading it does
        /// </summary>
        internal void Read(bool isOfDictionary)
        {
            if (isOfDictionary)
                dictionaryQuery!.ObserveCount().Dispose();
            else
                listQuery!.ObserveCount().Dispose();
        }

        internal void Change(string kind, string change)
        {
            var isOfDictionary = kind.StartsWith("dictionary", StringComparison.Ordinal);
            var added = new Element($"{name}9", 20);
            switch (change)
            {
                case "add" when isOfDictionary:
                    Dictionary.Add(added.Name, added);
                    break;
                case "add":
                    List.Add(added);
                    break;
                case "remove" when isOfDictionary:
                    Dictionary.Remove($"{name}0");
                    break;
                case "remove":
                    List.RemoveAt(0);
                    break;
                case "replace" when isOfDictionary:
                    Dictionary[$"{name}0"] = new($"{name}0", 22);
                    break;
                case "replace":
                    List[0] = added;
                    break;
                case "clear" when isOfDictionary:
                    Dictionary.Clear();
                    break;
                case "clear":
                    List.Clear();
                    break;
                default:
                    this[0].Change(25);
                    break;
            }
        }
    }

    const string aggregate = "aggregate";
    const string dictionaryAggregate = "dictionary aggregate";
    const string dictionaryFilter = "dictionary filter";
    const string dictionaryLookup = "dictionary lookup";
    const string dictionaryProjection = "dictionary projection";
    const string filter = "filter";
    const string grouping = "grouping";

    static readonly string[] kinds = [grouping, aggregate, dictionaryAggregate, dictionaryFilter, dictionaryProjection, dictionaryLookup];

    static CollectionObserver Observer(bool observesElementsDirectly, ConcurrentQueue<string> reports)
    {
        var observer = new CollectionObserver(new ExpressionObserver(new ExpressionObserverOptions { ObservesElementsDirectly = observesElementsDirectly }));
        observer.UnhandledException += (_, e) =>
        {
            e.Handled = true;
            reports.Enqueue($"{e.Kind}: {e.Exception.Message}");
        };
        return observer;
    }

    static string In<T>(IEnumerable<T> elements) =>
        string.Join(",", elements.Select(element => $"{element}").OrderBy(text => text, StringComparer.Ordinal));

    public static IEnumerable<object[]> Pairs =>
        kinds.SelectMany((left, index) => kinds.Skip(index).Append(filter).Select(right => new object[] { left, right, false })).Append([grouping, grouping, true]);

    /// <summary>
    /// Each thread, as its query reads an element, waits for the other to be reading one and then takes up a query of what the other is building over
    /// </summary>
    [TestMethod]
    [Timeout(60000)]
    [DynamicData(nameof(Pairs))]
    public void ThreadsBuildOverEachOthersSources(string leftKind, string rightKind, bool observesElementsDirectly)
    {
        var reports = new ConcurrentQueue<string>();
        var observer = Observer(observesElementsDirectly, reports);
        var left = new Side(observer, "l", 3).Observed();
        var right = new Side(observer, "r", 4).Observed();
        var met = new Barrier(2);
        var meetings = 0;
        void cross(Element element, Side other, string otherKind) =>
            element.OnNextRead(() =>
            {
                if (met.SignalAndWait(FrozenThreads.Bound))
                    Interlocked.Increment(ref meetings);
                other.Read(otherKind.StartsWith("dictionary", StringComparison.Ordinal));
            });
        cross(left[1], right, rightKind);
        cross(right[1], left, leftKind);
        Func<string> ofLeft = null!, ofRight = null!;
        Assert.AreEqual("", FrozenThreads.Run(() => ofLeft = left.Build(leftKind), () => ofRight = right.Build(rightKind)));
        Assert.AreEqual(2, meetings);
        Assert.AreEqual(left.Makes(leftKind), ofLeft());
        Assert.AreEqual(right.Makes(rightKind), ofRight());
        Assert.AreEqual("", string.Join("; ", reports));
    }

    public static IEnumerable<object[]> Changes =>
        from kind in kinds
        from change in new[] { "add", "remove", "replace", "clear", "element" }
        from observesElementsDirectly in new[] { false, true }
        select new object[] { kind, change, observesElementsDirectly };

    /// <summary>
    /// Another thread changes the source as the query reads an element of it, which the read waits a moment for, since that thread may have to wait for the build; the query then holds the change, whichever of the two ended first
    /// </summary>
    [TestMethod]
    [Timeout(60000)]
    [DynamicData(nameof(Changes))]
    public void AChangeMadeAsAQueryIsBuiltIsTakenOnce(string kind, string change, bool observesElementsDirectly)
    {
        var reports = new ConcurrentQueue<string>();
        var side = new Side(Observer(observesElementsDirectly, reports), "e", 4).Observed();
        var overlapping = new FrozenThreads.Overlap(() => side.Change(kind, change));
        side[1].OnNextRead(overlapping.Meet);
        Func<string> held = null!;
        Assert.AreEqual("", overlapping.Run(() => held = side.Build(kind)));
        if (kind is not (aggregate or dictionaryAggregate) || change is not "element")
            Assert.AreEqual(side.Makes(kind), held());
        side.Change(kind, "clear");
        Assert.AreEqual(side.Makes(kind), held());
        Assert.AreEqual("", string.Join("; ", reports));
    }

    /// <summary>
    /// Each of the first elements adds another as the build reads it, on the thread building
    /// </summary>
    [TestMethod]
    [Timeout(60000)]
    [DataRow(grouping, false)]
    [DataRow(grouping, true)]
    [DataRow(aggregate, false)]
    [DataRow(dictionaryAggregate, false)]
    [DataRow(dictionaryFilter, false)]
    [DataRow(dictionaryProjection, false)]
    [DataRow(dictionaryLookup, false)]
    public void ABuildWhichChangesItsOwnSourceEndsWithEveryChange(string kind, bool observesElementsDirectly)
    {
        const int count = 4;
        const int generations = 3;
        var reports = new ConcurrentQueue<string>();
        var side = new Side(Observer(observesElementsDirectly, reports), "e", count).Observed();
        var made = 0;
        void multiply(Element element, int generation) =>
            element.OnNextRead(() =>
            {
                var added = new Element($"n{++made}", 30 + made);
                if (generation < generations)
                    multiply(added, generation + 1);
                if (kind.StartsWith("dictionary", StringComparison.Ordinal))
                    side.Dictionary.Add(added.Name, added);
                else
                    side.List.Add(added);
            });
        for (var i = 0; i < count; ++i)
            multiply(side[i], 1);
        Func<string> held = null!;
        Assert.AreEqual("", FrozenThreads.Run(() => held = side.Build(kind)));
        Assert.AreEqual(count * generations, made);
        Assert.AreEqual(side.Makes(kind), held());
        side.Change(kind, "add");
        Assert.AreEqual(side.Makes(kind), held());
        Assert.AreEqual("", string.Join("; ", reports));
    }
}
