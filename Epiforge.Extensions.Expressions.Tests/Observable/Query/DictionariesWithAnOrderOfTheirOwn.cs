namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// The first and last pairs of a dictionary which sorts its keys by a comparer of its own are, where no comparer is passed, those LINQ finds at the ends of that dictionary, through every query which keeps its keys and whatever changes
/// </summary>
[TestClass]
public class DictionariesWithAnOrderOfTheirOwn
{
    public sealed class Closed(int rank)
    {
        public int Rank { get; } = rank;
    }

    public sealed class Holder(int number, bool isIn = true) :
        INotifyPropertyChanged
    {
        public event PropertyChangedEventHandler? PropertyChanged;

        public bool IsIn
        {
            get => isIn;
            set
            {
                isIn = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsIn)));
            }
        }

        public int Number { get; } = number;
    }

    sealed class ImmediateSynchronizationContext :
        SynchronizationContext
    {
        public override void Post(SendOrPostCallback d, object? state) =>
            d(state);

        public override void Send(SendOrPostCallback d, object? state) =>
            d(state);
    }

    /// <summary>
    /// A dictionary of a consumer's own which tells what it sorts by and announces its changes only as a collection does
    /// </summary>
    sealed class OwnSorted(IComparer<string> comparer) :
        INotifyCollectionChanged,
        IReadOnlyDictionary<string, Holder>,
        Epiforge.Extensions.Collections.Generic.ISortKeys<string>
    {
        readonly SortedDictionary<string, Holder> pairs = new(comparer);

        public Holder this[string key] =>
            pairs[key];

        public IComparer<string> Comparer =>
            comparer;

        public int Count =>
            pairs.Count;

        public IEnumerable<string> Keys =>
            pairs.Keys;

        public IEnumerable<Holder> Values =>
            pairs.Values;

        public event NotifyCollectionChangedEventHandler? CollectionChanged;

        public bool ContainsKey(string key) =>
            pairs.ContainsKey(key);

        public IEnumerator<KeyValuePair<string, Holder>> GetEnumerator() =>
            pairs.GetEnumerator();

        IEnumerator IEnumerable.GetEnumerator() =>
            GetEnumerator();

        public void Set(string key, Holder value)
        {
            var isHeld = pairs.TryGetValue(key, out var old);
            pairs[key] = value;
            var pair = new KeyValuePair<string, Holder>(key, value);
            CollectionChanged?.Invoke(this, isHeld ? new(NotifyCollectionChangedAction.Replace, pair, new KeyValuePair<string, Holder>(key, old!)) : new(NotifyCollectionChangedAction.Add, pair));
        }

        public bool TryGetValue(string key, [MaybeNullWhen(false)] out Holder value) =>
            pairs.TryGetValue(key, out value);
    }

    static readonly IComparer<string> backwards = Comparer<string>.Create((x, y) => StringComparer.OrdinalIgnoreCase.Compare(y, x));
    static readonly string[] kinds = ["first", "first or default", "last", "last or default"];
    static readonly string[] routes = ["itself", "where", "cast", "of type", "concurrently", "synchronization context", "synchronization context eventually", "where of cast", "cast of where"];
    static readonly string[] sources = ["sorted dictionary", "sorted list", "immutable sorted dictionary", "immutable sorted dictionary builder", "nullable key sorted dictionary", "observable sorted dictionary", "own"];

    public static IEnumerable<object[]> Changing =>
        from route in routes
        from observesElementsDirectly in new[] { false, true }
        select new object[] { route, observesElementsDirectly };

    public static IEnumerable<object[]> Built =>
        from source in sources
        from route in routes
        from observesElementsDirectly in new[] { false, true }
        select new object[] { source, route, observesElementsDirectly };

    static CollectionObserver Observer(bool observesElementsDirectly) =>
        new(new ExpressionObserver(new ExpressionObserverOptions { ObservesElementsDirectly = observesElementsDirectly }));

    static List<IDisposable> Follow(IObservableDictionaryQuery<string, Holder> query, string route, out IObservableDictionaryQuery<string, Holder> followed)
    {
        var made = new List<IDisposable>();
        IObservableDictionaryQuery<string, Holder> Keep(IObservableDictionaryQuery<string, Holder> kept)
        {
            made.Add(kept);
            return kept;
        }
        followed = route switch
        {
            "itself" => query,
            "where" => Keep(query.ObserveWhere((_, holder) => holder.IsIn)),
            "cast" => Keep(query.ObserveCast<Holder>()),
            "of type" => Keep(query.ObserveOfType<Holder>()),
            "concurrently" => Keep(query.ObserveConcurrently()),
            "synchronization context" => Keep(query.ObserveUsingSynchronizationContext(new ImmediateSynchronizationContext())),
            "synchronization context eventually" => Keep(query.ObserveUsingSynchronizationContextEventually(new ImmediateSynchronizationContext())),
            "where of cast" => Keep(Keep(query.ObserveCast<Holder>()).ObserveWhere((_, holder) => holder.IsIn)),
            _ => Keep(Keep(query.ObserveWhere((_, holder) => holder.IsIn)).ObserveCast<Holder>())
        };
        return made;
    }

    static IObservableScalarQuery<KeyValuePair<string, Holder>> Observe(IObservableDictionaryQuery<string, Holder> query, string kind, bool isOfThoseIn) =>
        (kind, isOfThoseIn) switch
        {
            ("first", false) => query.ObserveFirst(),
            ("first", true) => query.ObserveFirst((_, holder) => holder.IsIn),
            ("first or default", false) => query.ObserveFirstOrDefault(),
            ("first or default", true) => query.ObserveFirstOrDefault((_, holder) => holder.IsIn),
            ("last", false) => query.ObserveLast(),
            ("last", true) => query.ObserveLast((_, holder) => holder.IsIn),
            (_, false) => query.ObserveLastOrDefault(),
            _ => query.ObserveLastOrDefault((_, holder) => holder.IsIn)
        };

    static string Linq(IEnumerable<KeyValuePair<string, Holder>> pairs, string kind)
    {
        try
        {
            return Shown(kind switch { "first" => pairs.First(), "first or default" => pairs.FirstOrDefault(), "last" => pairs.Last(), _ => pairs.LastOrDefault() });
        }
        catch (InvalidOperationException)
        {
            return "nothing";
        }
    }

    static string Shown(KeyValuePair<string, Holder> pair) =>
        $"{pair.Key?.ToUpperInvariant()} {pair.Value?.Number}";

    static string Shown((Exception? Fault, KeyValuePair<string, Holder> Result) evaluation) =>
        evaluation.Fault switch
        {
            null => Shown(evaluation.Result),
            InvalidOperationException => "nothing",
            { } fault => $"{fault}"
        };

    static string Wrong(IReadOnlyDictionary<string, Holder> source, string route, Dictionary<(string Kind, bool IsOfThoseIn), IObservableScalarQuery<KeyValuePair<string, Holder>>> ends)
    {
        var wrong = new List<string>();
        foreach (var ((kind, isOfThoseIn), end) in ends)
        {
            var expected = Linq(isOfThoseIn || route.Contains("where") ? source.Where(pair => pair.Value.IsIn) : source, kind);
            var actual = Shown(end.Evaluation);
            if (expected != actual)
                wrong.Add($"{kind}{(isOfThoseIn ? " of those in" : string.Empty)} is {actual} where LINQ finds {expected}");
        }
        return string.Join("; ", wrong);
    }

    static Dictionary<(string Kind, bool IsOfThoseIn), IObservableScalarQuery<KeyValuePair<string, Holder>>> Ends(IObservableDictionaryQuery<string, Holder> query) =>
        (from kind in kinds from isOfThoseIn in new[] { false, true } select (kind, isOfThoseIn)).ToDictionary(end => end, end => Observe(query, end.kind, end.isOfThoseIn));

    static Dictionary<string, Holder> Pairs() =>
        new() { ["alpha"] = new(1, false), ["Bravo"] = new(2), ["charlie"] = new(3), ["Delta"] = new(4), ["echo"] = new(5, false) };

    static IReadOnlyDictionary<string, Holder> Source(string kind)
    {
        switch (kind)
        {
            case "sorted dictionary":
                return new SortedDictionary<string, Holder>(Pairs(), backwards);
            case "sorted list":
                return new SortedList<string, Holder>(Pairs(), backwards);
            case "immutable sorted dictionary":
                return ImmutableSortedDictionary.CreateRange(backwards, Pairs());
            case "immutable sorted dictionary builder":
                return ImmutableSortedDictionary.CreateRange(backwards, Pairs()).ToBuilder();
            case "nullable key sorted dictionary":
                return new NullableKeySortedDictionary<string, Holder>(Pairs(), backwards);
            case "observable sorted dictionary":
                return new ObservableSortedDictionary<string, Holder>(Pairs(), backwards);
            default:
                var own = new OwnSorted(backwards);
                foreach (var (key, value) in Pairs())
                    own.Set(key, value);
                return own;
        }
    }

    [TestMethod]
    [DynamicData(nameof(Built))]
    public void TheEndsAreTheDictionarysOwnAsTheyAreBuilt(string sourceKind, string route, bool observesElementsDirectly)
    {
        var source = Source(sourceKind);
        var observer = Observer(observesElementsDirectly);
        using (var query = observer.ObserveReadOnlyDictionary(source))
        {
            var made = Follow(query, route, out var followed);
            var ends = Ends(followed);
            Assert.AreEqual(string.Empty, Wrong(source, route, ends));
            foreach (var end in ends.Values)
                end.Dispose();
            made.Reverse();
            foreach (var each in made)
                each.Dispose();
            Assert.AreEqual(0, query.CachedObservableQueries);
        }
        Assert.AreEqual(0, observer.CachedObservableQueries);
        Assert.AreEqual(0, observer.ExpressionObserver.CachedObservableExpressions);
    }

    [TestMethod]
    [DynamicData(nameof(Changing))]
    public void TheEndsStayTheDictionarysOwnThroughEachKindOfChange(string route, bool observesElementsDirectly)
    {
        var source = new ObservableSortedDictionary<string, Holder>(Pairs(), backwards);
        var observer = Observer(observesElementsDirectly);
        using var query = observer.ObserveReadOnlyDictionary(source);
        var made = Follow(query, route, out var followed);
        var ends = Ends(followed);
        var wrong = new List<string>();
        void Change(string name, Action change)
        {
            change();
            if (Wrong(source, route, ends) is { Length: > 0 } found)
                wrong.Add($"after {name}: {found}");
        }
        Change("adding a first", () => source.Add("Zulu", new(6)));
        Change("adding a last", () => source.Add("aardvark", new(7)));
        Change("replacing the first", () => source["Zulu"] = new(8));
        Change("replacing the last by a key differing only in case", () => source["AARDVARK"] = new(9));
        Change("filtering out the first", () => source["Zulu"].IsIn = false);
        Change("filtering out the last", () => source["aardvark"].IsIn = false);
        Change("filtering in the first", () => source["Zulu"].IsIn = true);
        Change("removing the first by a key differing only in case", () => source.Remove("zulu"));
        Change("removing the last", () => source.Remove("aardvark"));
        Change("adding a range", () => source.AddRange([new("yankee", new(10)), new("Able", new(11))]));
        Change("removing a range", () => source.RemoveRange(["YANKEE", "able"]));
        Change("resetting to others", () => source.Reset(new Dictionary<string, Holder> { ["mike"] = new(12), ["Lima"] = new(13), ["november"] = new(14) }));
        Change("clearing", () => source.Clear());
        Change("adding to none", () => source.Add("oscar", new(15)));
        Change("adding before it", () => source.Add("Papa", new(16)));
        Assert.AreEqual(string.Empty, string.Join(Environment.NewLine, wrong));
        foreach (var end in ends.Values)
            end.Dispose();
        foreach (var each in made)
            each.Dispose();
    }

    [TestMethod]
    [DynamicData(nameof(Changing))]
    public void TheEndsStayTheDictionarysOwnThroughRandomChanges(string route, bool observesElementsDirectly)
    {
        for (var seed = 0; seed < 40; ++seed)
        {
            var random = new Random(seed);
            var number = 0;
            string Key() => $"{(char)((random.Next(2) == 0 ? 'a' : 'A') + random.Next(8))}";
            var source = new ObservableSortedDictionary<string, Holder>(backwards);
            using var query = Observer(observesElementsDirectly).ObserveReadOnlyDictionary(source);
            var made = Follow(query, route, out var followed);
            var ends = Ends(followed);
            for (var step = 0; step < 40; ++step)
            {
                var key = Key();
                switch (random.Next(8))
                {
                    case 0:
                        source.Remove(key);
                        break;
                    case 1 when source.TryGetValue(key, out var holder):
                        holder.IsIn = !holder.IsIn;
                        break;
                    case 2 when step % 5 == 0:
                        source.Reset(new Dictionary<string, Holder> { ["b"] = new(++number), ["C"] = new(++number, false), ["d"] = new(++number) });
                        break;
                    case 3:
                        source.RemoveRange([key, Key()]);
                        break;
                    default:
                        source[key] = new(++number, random.Next(3) > 0);
                        break;
                }
                Assert.AreEqual(string.Empty, Wrong(source, route, ends), $"seed {seed}, step {step}");
            }
            foreach (var end in ends.Values)
                end.Dispose();
            foreach (var each in made)
                each.Dispose();
        }
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AConsumersOwnSortedDictionaryIsFollowedByItsOwnOrderAndEquality(bool observesElementsDirectly)
    {
        var source = (OwnSorted)Source("own");
        using var query = Observer(observesElementsDirectly).ObserveReadOnlyDictionary(source);
        var ends = Ends(query);
        source.Set("ECHO", new(6));
        source.Set("ALPHA", new(7));
        source.Set("Zulu", new(8));
        source.Set("zulu", new(9));
        Assert.AreEqual(source.Count, query.Count);
        Assert.AreEqual(string.Empty, Wrong(source, "itself", ends));
        foreach (var end in ends.Values)
            end.Dispose();
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void KeysWhichCanNeverBeComparedByDefaultAreInTheDictionarysOwnOrder(bool observesElementsDirectly)
    {
        var source = new ObservableSortedDictionary<Closed, int>(Comparer<Closed>.Create((x, y) => y.Rank.CompareTo(x.Rank))) { [new(1)] = 1, [new(3)] = 3, [new(2)] = 2 };
        using var query = Observer(observesElementsDirectly).ObserveReadOnlyDictionary(source);
        using var first = query.ObserveFirst();
        using var last = query.ObserveLast((_, value) => value > 1);
        Assert.AreEqual(source.First(), first.Evaluation.Result);
        Assert.AreEqual(source.Last(pair => pair.Value > 1), last.Evaluation.Result);
        source.Add(new(4), 4);
        source.Remove(source.Keys.Single(key => key.Rank == 2));
        Assert.AreEqual(source.First(), first.Evaluation.Result);
        Assert.AreEqual(source.Last(pair => pair.Value > 1), last.Evaluation.Result);
    }

    [TestMethod]
    [DynamicData(nameof(Changing))]
    public void AComparerPassedIsUsedInsteadOfTheDictionarysOwn(string route, bool observesElementsDirectly)
    {
        var source = new ObservableSortedDictionary<string, Holder>(Pairs(), backwards);
        using var query = Observer(observesElementsDirectly).ObserveReadOnlyDictionary(source);
        var made = Follow(query, route, out var followed);
        var comparer = StringComparer.OrdinalIgnoreCase;
        using (var first = followed.ObserveFirst(comparer))
        using (var firstOrDefault = followed.ObserveFirstOrDefault((_, holder) => holder.IsIn, comparer))
        using (var last = followed.ObserveLast((_, holder) => holder.IsIn, comparer))
        using (var lastOrDefault = followed.ObserveLastOrDefault(comparer))
            foreach (var change in new Action[] { () => { }, () => source.Add("Aardvark", new(6)), () => source.Add("zulu", new(7)) })
            {
                change();
                var isFiltered = route.Contains("where");
                var held = source.Where(pair => !isFiltered || pair.Value.IsIn).OrderBy(pair => pair.Key, comparer).ToArray();
                var heldIn = held.Where(pair => pair.Value.IsIn).ToArray();
                Assert.AreEqual(Shown(held.First()), Shown(first.Evaluation));
                Assert.AreEqual(Shown(heldIn.First()), Shown(firstOrDefault.Evaluation));
                Assert.AreEqual(Shown(heldIn.Last()), Shown(last.Evaluation));
                Assert.AreEqual(Shown(held.Last()), Shown(lastOrDefault.Evaluation));
            }
        foreach (var each in made)
            each.Dispose();
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AProjectionOntoOtherKeysHasNoOrderOfItsOwn(bool observesElementsDirectly)
    {
        var source = new ObservableSortedDictionary<string, Holder>(Pairs(), backwards);
        using var query = Observer(observesElementsDirectly).ObserveReadOnlyDictionary(source);
        using var select = query.ObserveSelect((key, _) => key, (_, holder) => holder);
        using var first = select.ObserveFirst();
        using var last = select.ObserveLast();
        Assert.AreEqual("ALPHA 1", Shown(first.Evaluation));
        Assert.AreEqual("ECHO 5", Shown(last.Evaluation));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ADictionaryBehindAReadOnlyWrapperIsTakenForOneWithNoOrderOfItsOwn(bool observesElementsDirectly)
    {
        using var wrapper = new ReadOnlyObservableRangeDictionary<string, Holder>(new ObservableSortedDictionary<string, Holder>(Pairs(), backwards));
        using var query = Observer(observesElementsDirectly).ObserveReadOnlyDictionary(wrapper);
        using var first = query.ObserveFirst();
        using var firstPassed = query.ObserveFirst(backwards);
        Assert.AreEqual("ALPHA 1", Shown(first.Evaluation));
        Assert.AreEqual("ECHO 5", Shown(firstPassed.Evaluation));
    }
}