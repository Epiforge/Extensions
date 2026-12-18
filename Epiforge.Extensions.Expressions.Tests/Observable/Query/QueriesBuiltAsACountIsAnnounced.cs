namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// Queries built over another as it announces its count as changing, when it already holds what the change leaves while its count still reads what it was, hold what queries built at any other time do
/// </summary>
[TestClass]
public class QueriesBuiltAsACountIsAnnounced
{
    public sealed class Item(string label, int rank) :
        INotifyPropertyChanged
    {
        int rank = rank;

        public string Label { get; } = label;

        public int Rank
        {
            get => rank;
            set
            {
                rank = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Rank)));
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged;

        public override string ToString() =>
            Label;
    }

    public sealed class Holder(IEnumerable<Item> inner)
    {
        public IEnumerable<Item> Inner { get; } = inner;
    }

    sealed class AtOnce :
        SynchronizationContext
    {
        public override void Post(SendOrPostCallback d, object? state) =>
            d(state);

        public override void Send(SendOrPostCallback d, object? state) =>
            d(state);
    }

    static readonly AtOnce atOnce = new();
    static readonly object syncRoot = new();

    static void Synchronize(IEnumerable collection, object context, Action accessMethod, bool writeAccess)
    {
        lock (context)
            accessMethod();
    }

    static readonly Dictionary<string, Func<CollectionObserver, IObservableCollectionQuery<Item>, object>> overCollections = new()
    {
        ["Aggregate"] = (_, source) => source.ObserveAggregate(() => "", (joined, item) => joined + item.Label, joined => joined),
        ["All"] = (_, source) => source.ObserveAll(item => item.Rank < 9),
        ["Any"] = (_, source) => source.ObserveAny(),
        ["AnyMatching"] = (_, source) => source.ObserveAny(item => item.Rank > 3),
        ["Append"] = (_, source) => source.ObserveAppend(new("appended", 0)),
        ["Average"] = (_, source) => source.ObserveAverage(item => (double)item.Rank),
        ["Cast"] = (_, source) => source.ObserveCast<object>(),
        ["ConcatFirst"] = (observer, source) => source.ObserveConcat(observer.ObserveReadOnlyList<Item>([new("other", 0)])),
        ["ConcatSecond"] = (observer, source) => observer.ObserveReadOnlyList<Item>([new("other", 0)]).ObserveConcat(source),
        ["Count"] = (_, source) => source.ObserveCount(),
        ["CountMatching"] = (_, source) => source.ObserveCount(item => item.Rank > 3),
        ["Distinct"] = (_, source) => source.ObserveDistinct(),
        ["ElementAt"] = (_, source) => source.ObserveElementAt(1),
        ["ElementAtForCount"] = (_, source) => source.ObserveElementAt(count => count - 1),
        ["First"] = (_, source) => source.ObserveFirst(),
        ["GroupBy"] = (_, source) => source.ObserveGroupBy(item => item.Rank % 2),
        ["IndividualChanges"] = (_, source) => source.ObserveIndividualChanges(),
        ["Last"] = (_, source) => source.ObserveLast(),
        ["LastOrDefault"] = (_, source) => source.ObserveLastOrDefault(),
        ["Max"] = (_, source) => source.ObserveMax(item => item.Rank),
        ["MinBy"] = (_, source) => source.ObserveMinBy(item => item.Rank),
        ["OfType"] = (_, source) => source.ObserveOfType<Item>(),
        ["OrderBy"] = (_, source) => source.ObserveOrderBy(item => item.Label),
        ["Prepend"] = (_, source) => source.ObservePrepend(new("prepended", 0)),
        ["ReadOnlyList"] = (observer, source) => observer.ObserveReadOnlyList(source),
        ["Select"] = (_, source) => source.ObserveSelect(item => item.Label),
        ["SelectMany"] = (_, source) => source.ObserveSelectMany(item => new[] { item.Label, item.Label }),
        ["SelectManyWithin"] = (observer, source) => observer.ObserveReadOnlyList<Holder>([new(source)]).ObserveSelectMany(holder => holder.Inner),
        ["Single"] = (_, source) => source.ObserveSingle(),
        ["Skip"] = (_, source) => source.ObserveSkip(1),
        ["SliceFromEnd"] = (_, source) => source.ObserveSlice(^1..),
        ["Sum"] = (_, source) => source.ObserveSum(item => item.Rank),
        ["SyncCallback"] = (_, source) => source.ObserveUsingSynchronizationCallback(syncRoot, Synchronize),
        ["SyncCallbackEventually"] = (_, source) => source.ObserveUsingSynchronizationCallbackEventually(syncRoot, Synchronize),
        ["SyncContext"] = (_, source) => source.ObserveUsingSynchronizationContext(atOnce),
        ["SyncContextEventually"] = (_, source) => source.ObserveUsingSynchronizationContextEventually(atOnce),
        ["SyncRoot"] = (_, source) => source.ObserveUsingSyncRoot(syncRoot),
        ["SyncRootEventually"] = (_, source) => source.ObserveUsingSyncRootEventually(syncRoot),
        ["Take"] = (_, source) => source.ObserveTake(3),
        ["ToDictionary"] = (_, source) => source.ObserveToDictionary(item => item.Label),
        ["ToLookup"] = (_, source) => source.ObserveToLookup(item => item.Rank % 2),
        ["Where"] = (_, source) => source.ObserveWhere(item => item.Rank > 3)
    };

    static readonly Dictionary<string, Func<IObservableDictionaryQuery<int, Item>, object>> overDictionaries = new()
    {
        ["All"] = source => source.ObserveAll((key, item) => item.Rank < 9),
        ["Any"] = source => source.ObserveAny(),
        ["AnyMatching"] = source => source.ObserveAny((key, item) => item.Rank > 3),
        ["Average"] = source => source.ObserveAverage((key, item) => (double)item.Rank),
        ["Cast"] = source => source.ObserveCast<object>(),
        ["Concurrently"] = source => source.ObserveConcurrently(),
        ["Count"] = source => source.ObserveCount(),
        ["FirstByKey"] = source => source.ObserveFirst(Comparer<int>.Default),
        ["OfType"] = source => source.ObserveOfType<Item>(),
        ["Single"] = source => source.ObserveSingle(),
        ["SingleOrDefault"] = source => source.ObserveSingleOrDefault(),
        ["Sum"] = source => source.ObserveSum((key, item) => item.Rank),
        ["SyncContext"] = source => source.ObserveUsingSynchronizationContext(atOnce),
        ["SyncContextEventually"] = source => source.ObserveUsingSynchronizationContextEventually(atOnce),
        ["ToCollection"] = source => source.ObserveToCollection((key, item) => item.Label),
        ["ValueFor"] = source => source.ObserveValueForOrDefault(3),
        ["Where"] = source => source.ObserveWhere((key, item) => item.Rank > 3)
    };

    public static IEnumerable<object[]> CollectionRows =>
        from name in overCollections.Keys from direct in new[] { true, false } select new object[] { name, direct };

    public static IEnumerable<object[]> DictionaryRows =>
        from name in overDictionaries.Keys select new object[] { name };

    static string Describe(object? what) =>
        what switch
        {
            null => "null",
            string text => text,
            Item item => item.Label,
            IGrouping<int, Item> grouping => $"{grouping.Key}:[{string.Join(",", grouping.Select(Describe))}]",
            KeyValuePair<int, Item> pair => $"{pair.Key}={Describe(pair.Value)}",
            KeyValuePair<int, object> pair => $"{pair.Key}={Describe(pair.Value)}",
            KeyValuePair<string, Item> pair => $"{pair.Key}={Describe(pair.Value)}",
            IEnumerable many => string.Join(",", many.Cast<object?>().Select(Describe)),
            _ => what.ToString()!
        };

    /// <summary>
    /// Describes what a query holds, which of a dictionary is told in the order of its keys, since a dictionary promises none
    /// </summary>
    static string Holds(object query)
    {
        var evaluation = query.GetType().GetInterfaces().FirstOrDefault(type => type.IsGenericType && type.GetGenericTypeDefinition() == typeof(IObservableScalarQuery<>))?.GetProperty("Evaluation");
        if (evaluation is not null)
        {
            var value = (ITuple)evaluation.GetValue(query)!;
            return value[0] is Exception fault ? fault.GetType().Name : Describe(value[1]);
        }
        var held = ((IEnumerable)query).Cast<object?>().Select(Describe);
        return string.Join(",", query is IObservableCollectionQuery<Item> or IObservableCollectionQuery<object> ? held : held.OrderBy(text => text, StringComparer.Ordinal)) + (query.GetType().GetProperty("OperationFault")?.GetValue(query) is { } operationFault ? $" faulted {operationFault.GetType().Name}" : "");
    }

    /// <summary>
    /// Makes changes and tells what a query holds after each, the query being built as the source's count is announced as changing by the first of them, on the thread told, or, where told none, once the first has ended; one which settles takes what its source holds eventually, which is waited for
    /// </summary>
    static List<string> Play(bool settles, bool? onAnotherThread, object source, Func<object> build, params Action[] changes)
    {
        object? query = null;
        string? threw = null;
        var building = 0;
        void Build()
        {
            try
            {
                query = build();
            }
            catch (Exception ex)
            {
                threw = $"building threw {ex.GetType().Name}: {ex.Message}";
            }
        }
        ((INotifyPropertyChanging)source).PropertyChanging += (_, e) =>
        {
            if (e.PropertyName != "Count" || Interlocked.Exchange(ref building, 1) != 0 || onAnotherThread is not { } another)
                return;
            if (!another)
            {
                Build();
                return;
            }
            var builder = new Thread(Build) { IsBackground = true };
            builder.Start();
            if (!builder.Join(10000))
                threw = "the builder was left waiting";
        };
        var held = new List<string>();
        for (var i = 0; i < changes.Length; ++i)
        {
            changes[i]();
            Assert.AreEqual(1, Volatile.Read(ref building), "no count was announced, so this row does not try what it is for");
            if (i == 0 && onAnotherThread is null)
                Build();
            if (settles && threw is null)
                SpinWait.SpinUntil(() =>
                {
                    lock (syncRoot)
                        return Holds(query!) == Holds(source);
                }, 10000);
            held.Add(threw ?? Holds(query!));
        }
        (query as IDisposable)?.Dispose();
        return held;
    }

    static void Check(List<string> wrong, string at, List<string> held, List<string> expected)
    {
        for (var i = 0; i < expected.Count; ++i)
            if (held[i] != expected[i])
                wrong.Add($"{at}, after change {i}: {held[i]} where one built once the change had ended holds {expected[i]}");
    }

    static List<string> PlayOverACollection(string name, bool direct, bool fewer, bool observed, bool? onAnotherThread)
    {
        var observer = ElementObservation.Observer(direct);
        var items = Enumerable.Range(0, 4).Select(i => new Item($"i{i}", i + 1)).ToArray();
        var contents = new ObservableRangeCollection<Item>(items);
        using var root = observer.ObserveReadOnlyList(contents);
        using var where = root.ObserveWhere(item => item.Rank > 2);
        ElementObservation.AssertObserves(where, direct);
        if (observed)
            ((INotifyCollectionChanged)where).CollectionChanged += (_, _) => { };
        return Play(name.EndsWith("Eventually", StringComparison.Ordinal), onAnotherThread, where,
            () => overCollections[name](observer, where),
            () => items[fewer ? 3 : 0].Rank = fewer ? 0 : 9,
            () => items[2].Rank = 8,
            () => items[1].Rank = 8,
            () => contents.RemoveAt(2),
            () => contents.Add(new("last", 7)));
    }

    static List<string> PlayOverADictionary(string name, bool fewer, bool observed, bool? onAnotherThread)
    {
        var observer = ElementObservation.Observer(true);
        var contents = new ObservableDictionary<int, Item>();
        for (var i = 0; i < 4; ++i)
            contents.Add(i, new($"i{i}", i + 1));
        using var root = observer.ObserveReadOnlyDictionary(contents);
        using var where = root.ObserveWhere((key, item) => item.Rank > 2);
        if (observed)
            ((INotifyDictionaryChanged<int, Item>)where).DictionaryChanged += (_, _) => { };
        return Play(false, onAnotherThread, where,
            () => overDictionaries[name](where),
            () => contents[fewer ? 3 : 0].Rank = fewer ? 0 : 9,
            () => contents[2].Rank = 8,
            () => contents[1].Rank = 8,
            () => contents.Remove(2),
            () => contents.Add(9, new("last", 7)));
    }

    /// <remarks>
    /// Only a query observing its elements itself announces with no lock held, so only over one can another thread build as it does. A query handed back to the library as any other collection is, or within a sequence to flatten, is listened to by its event, as a consumer listens, and so a query built over it there hears the change its contents already show; a row for one leaves out that case where the change adds
    /// </remarks>
    [TestMethod]
    [DynamicData(nameof(CollectionRows))]
    public void OverACollection(string name, bool direct)
    {
        var wrong = new List<string>();
        foreach (var fewer in new[] { true, false })
            foreach (var observed in new[] { true, false })
                foreach (var onAnotherThread in direct ? new[] { false, true } : [false])
                {
                    if (name is "ReadOnlyList" or "SelectManyWithin" && !fewer && observed)
                        continue;
                    Check(wrong, $"{(fewer ? "fewer" : "more")}, {(observed ? "observed" : "unobserved")}, {(onAnotherThread ? "another thread" : "same thread")}", PlayOverACollection(name, direct, fewer, observed, onAnotherThread), PlayOverACollection(name, direct, fewer, observed, null));
                }
        Assert.AreEqual(0, wrong.Count, string.Join(Environment.NewLine, wrong));
    }

    [TestMethod]
    [DynamicData(nameof(DictionaryRows))]
    public void OverADictionary(string name)
    {
        var wrong = new List<string>();
        foreach (var fewer in new[] { true, false })
            foreach (var observed in new[] { true, false })
                Check(wrong, $"{(fewer ? "fewer" : "more")}, {(observed ? "observed" : "unobserved")}", PlayOverADictionary(name, fewer, observed, false), PlayOverADictionary(name, fewer, observed, null));
        Assert.AreEqual(0, wrong.Count, string.Join(Environment.NewLine, wrong));
    }

    static readonly Dictionary<string, Func<IObservableCollectionQuery<Item>, IObservableCollectionQuery<Item>>> applyingCollections = new()
    {
        ["Append"] = source => source.ObserveWhere(item => item.Rank != 3).ObserveAppend(new("appended", 0)),
        ["Cast"] = source => source.ObserveWhere(item => item.Rank != 3).ObserveCast<Item>(),
        ["Concat"] = source => source.ObserveWhere(item => item.Rank != 3).ObserveConcat(source.CollectionObserver.ObserveReadOnlyList<Item>([new("other", 4)])),
        ["ReadOnlyList"] = source => source,
        ["Skip"] = source => source.ObserveWhere(item => item.Rank != 3).ObserveSkip(1),
        ["SyncCallback"] = source => source.ObserveWhere(item => item.Rank != 3).ObserveUsingSynchronizationCallback(syncRoot, Synchronize),
        ["SyncContext"] = source => source.ObserveWhere(item => item.Rank != 3).ObserveUsingSynchronizationContext(atOnce),
        ["SyncContextEventually"] = source => source.ObserveWhere(item => item.Rank != 3).ObserveUsingSynchronizationContextEventually(atOnce),
        ["SyncRoot"] = source => source.ObserveWhere(item => item.Rank != 3).ObserveUsingSyncRoot(syncRoot)
    };

    static readonly Dictionary<string, Func<IObservableDictionaryQuery<int, Item>, IObservableDictionaryQuery<int, Item>>> applyingDictionaries = new()
    {
        ["Concurrently"] = source => source.ObserveConcurrently(),
        ["SyncContext"] = source => source.ObserveUsingSynchronizationContext(atOnce),
        ["SyncContextEventually"] = source => source.ObserveUsingSynchronizationContextEventually(atOnce)
    };

    public static IEnumerable<object[]> ApplyingCollectionRows =>
        from applying in applyingCollections.Keys from name in overCollections.Keys where name is not ("ReadOnlyList" or "SelectManyWithin") from direct in new[] { true, false } select new object[] { applying, name, direct };

    public static IEnumerable<object[]> ApplyingDictionaryRows =>
        from applying in applyingDictionaries.Keys from name in overDictionaries.Keys select new object[] { applying, name };

    static readonly Dictionary<string, Action<ObservableRangeCollection<Item>>> collectionChanges = new()
    {
        ["add"] = contents => contents.Add(new("new", 6)),
        ["insert two"] = contents => contents.InsertRange(0, [new("new", 6), new("newer", 2)]),
        ["remove"] = contents => contents.RemoveAt(1),
        ["remove two"] = contents => contents.RemoveRange(0, 2),
        ["replace"] = contents => contents[1] = new("new", 6),
        ["replace two by three"] = contents => contents.ReplaceRange(1, 2, [new("new", 6), new("newer", 2), new("newest", 8)]),
        ["replace three by one"] = contents => contents.ReplaceRange(0, 3, [new("new", 6)]),
        ["move"] = contents => contents.Move(0, 3),
        ["reset"] = contents => contents.Reset([new("new", 6), new("newer", 2)]),
        ["clear"] = contents => contents.Clear(),
        ["change an element"] = contents => contents[2].Rank = 8
    };

    static readonly Dictionary<string, Action<ObservableDictionary<int, Item>>> dictionaryChanges = new()
    {
        ["add"] = contents => contents.Add(9, new("new", 6)),
        ["add two"] = contents => contents.AddRange([new(8, new("new", 6)), new(9, new("newer", 2))]),
        ["remove"] = contents => contents.Remove(1),
        ["remove two"] = contents => contents.RemoveRange([0, 1]),
        ["replace"] = contents => contents[1] = new("new", 6),
        ["reset"] = contents => contents.Reset(new Dictionary<int, Item> { [1] = new("new", 6), [7] = new("newer", 2) }),
        ["clear"] = contents => contents.Clear(),
        ["change an element"] = contents => contents[2].Rank = 8
    };

    /// <summary>
    /// Puts what a query holds which keeps the elements it yields in the order it came to hold them, not in that of its source, in an order of its own, leaving out a group of a lookup which no element is in any longer, which a lookup keeps
    /// </summary>
    static string InNoOrder(string name, string held) =>
        name is "Distinct" or "GroupBy" or "ToLookup" ? string.Join(",", held.Split([',', '[', ']', ':'], StringSplitOptions.RemoveEmptyEntries).OrderBy(text => text, StringComparer.Ordinal)) : held;

    /// <summary>
    /// Builds a query as each thing a change has its source announce is announced in turn, and tells where one holds, then or after later changes, what one built once the change had ended does not
    /// </summary>
    /// <remarks>
    /// The other is built over a source of its own, to which the same changes are made, since building an equal query over the same source yields the one already built
    /// </remarks>
    static void CheckEachAnnouncement(List<string> wrong, string name, string change, Func<(object Source, Func<object> Build, Action[] Changes)> start)
    {
        for (var at = 0; ; ++at)
        {
            var (source, build, changes) = start();
            var announced = 0;
            object? query = null;
            var settles = name.EndsWith("Eventually", StringComparison.Ordinal);
            string? during = null;
            string? threw = null;
            void announce(string what)
            {
                if (announced++ != at)
                    return;
                during = what;
                try
                {
                    query = build();
                }
                catch (Exception ex)
                {
                    threw = $"building threw {ex.GetType().Name}: {ex.Message}";
                }
            }
            ((INotifyPropertyChanging)source).PropertyChanging += (_, e) => announce($"{e.PropertyName} changing");
            ((INotifyPropertyChanged)source).PropertyChanged += (_, e) => announce($"{e.PropertyName} changed");
            ((INotifyCollectionChanged)source).CollectionChanged += (_, e) => announce($"{e.Action}");
            changes[0]();
            if (announced <= at)
                return;
            var (_, buildExpected, expectedChanges) = start();
            expectedChanges[0]();
            using var expected = (IDisposable)buildExpected();
            for (var i = 0; i < changes.Length; ++i)
            {
                if (i > 0)
                {
                    changes[i]();
                    expectedChanges[i]();
                }
                if (settles && threw is null)
                    SpinWait.SpinUntil(() =>
                    {
                        lock (syncRoot)
                            return Holds(query!) == Holds(source) && Holds(expected) == Holds(source);
                    }, 10000);
                if (threw is not null || InNoOrder(name, Holds(query!)) != InNoOrder(name, Holds(expected)))
                {
                    wrong.Add($"{change}, built at {during} (#{at}), after change {i}: {threw ?? Holds(query!)} where one built once the change had ended holds {Holds(expected)}");
                    break;
                }
            }
            (query as IDisposable)?.Dispose();
        }
    }

    /// <remarks>
    /// These keep what they hold in a collection of their own, which has changed by the time it announces anything
    /// </remarks>
    [TestMethod]
    [DynamicData(nameof(ApplyingCollectionRows))]
    public void OverACollectionWhichAppliesItsSourcesChanges(string applying, string name, bool direct)
    {
        var wrong = new List<string>();
        foreach (var (description, change) in collectionChanges)
            CheckEachAnnouncement(wrong, name, description, () =>
            {
                var observer = ElementObservation.Observer(direct);
                var contents = new ObservableRangeCollection<Item>(Enumerable.Range(0, 4).Select(i => new Item($"i{i}", i + 1)));
                var source = applyingCollections[applying](observer.ObserveReadOnlyList(contents));
                return (source, () => overCollections[name](observer, source), [() => change(contents), () => contents.Insert(0, new("later", 5)), () => contents[0].Rank = 3, () => contents.RemoveAt(0)]);
            });
        Assert.AreEqual(0, wrong.Count, string.Join(Environment.NewLine, wrong));
    }

    [TestMethod]
    [DynamicData(nameof(ApplyingDictionaryRows))]
    public void OverADictionaryWhichAppliesItsSourcesChanges(string applying, string name)
    {
        var wrong = new List<string>();
        foreach (var (description, change) in dictionaryChanges)
            CheckEachAnnouncement(wrong, name, description, () =>
            {
                var observer = ElementObservation.Observer(true);
                var contents = new ObservableDictionary<int, Item>();
                for (var i = 0; i < 4; ++i)
                    contents.Add(i, new($"i{i}", i + 1));
                var source = applyingDictionaries[applying](observer.ObserveReadOnlyDictionary(contents).ObserveWhere((key, item) => item.Rank != 3));
                return (source, () => overDictionaries[name](source), [() => change(contents), () => contents.Add(11, new("later", 5)), () => contents[11].Rank = 3, () => contents.Remove(11)]);
            });
        Assert.AreEqual(0, wrong.Count, string.Join(Environment.NewLine, wrong));
    }

    static readonly Dictionary<string, Func<IObservableCollectionQuery<Item>, IObservableCollectionQuery<Item>>> viewsWithoutContents = new()
    {
        ["Append"] = source => source.ObserveAppend(new("appended", 0)),
        ["Append of SliceFromEnd"] = source => source.ObserveSlice(^2..).ObserveAppend(new("appended", 0)),
        ["Append of Take"] = source => source.ObserveTake(2).ObserveAppend(new("appended", 0)),
        ["Prepend"] = source => source.ObservePrepend(new("prepended", 0)),
        ["Skip"] = source => source.ObserveSkip(1),
        ["SliceFromEnd"] = source => source.ObserveSlice(^2..),
        ["Take"] = source => source.ObserveTake(2)
    };

    public static IEnumerable<object[]> ViewRows =>
        from view in viewsWithoutContents.Keys from name in overCollections.Keys where name is not ("ReadOnlyList" or "SelectManyWithin") && !name.EndsWith("Eventually", StringComparison.Ordinal) from direct in new[] { true, false } select new object[] { view, name, direct };

    /// <remarks>
    /// These keep no contents but read those of their source, and so show a change of it as soon as it is made, when the source has yet to tell them of it
    /// </remarks>
    [TestMethod]
    [DynamicData(nameof(ViewRows))]
    public void OverAViewWhichHasYetToHearOfTheChange(string view, string name, bool direct)
    {
        var wrong = new List<string>();
        foreach (var (description, change) in collectionChanges)
            CheckEachAnnouncement(wrong, name, description, () =>
            {
                var observer = ElementObservation.Observer(direct);
                var contents = new ObservableRangeCollection<Item>(Enumerable.Range(0, 4).Select(i => new Item($"i{i}", i + 1)));
                var source = observer.ObserveReadOnlyList(contents).ObserveWhere(item => item.Rank != 3);
                var over = viewsWithoutContents[view](source);
                return (source, () => overCollections[name](observer, over), [() => change(contents), () => contents.Insert(0, new("later", 5)), () => contents[0].Rank = 3, () => contents.RemoveAt(0)]);
            });
        Assert.AreEqual(0, wrong.Count, string.Join(Environment.NewLine, wrong));
    }

    static readonly Dictionary<string, Func<IObservableCollectionQuery<Item>, IObservableCollectionQuery<Item>, IObservableCollectionQuery<Item>>> concatenationsOfOneSource = new()
    {
        ["itself"] = (all, _) => all.ObserveConcat(all),
        ["all, filtered"] = (all, filtered) => all.ObserveConcat(filtered),
        ["filtered, all"] = (all, filtered) => filtered.ObserveConcat(all),
        ["ordered, filtered"] = (all, filtered) => all.ObserveOrderBy(item => -item.Rank).ObserveConcat(filtered),
        ["views of each"] = (all, filtered) => all.ObserveSkip(1).ObserveConcat(filtered.ObserveTake(2)),
        ["concatenation, filtered"] = (all, filtered) => filtered.ObserveConcat(all).ObserveConcat(filtered),
        ["concatenation, itself"] = (all, filtered) =>
        {
            var concatenation = all.ObserveConcat(filtered);
            return concatenation.ObserveConcat(concatenation);
        }
    };

    public static IEnumerable<object[]> ConcatenationRows =>
        from concatenation in concatenationsOfOneSource.Keys from name in new[] { "Distinct", "Select", "Sum", "SyncRoot", "Where" } from direct in new[] { true, false } select new object[] { concatenation, name, direct };

    static (CollectionObserver Observer, IObservableCollectionQuery<Item> Source, IObservableCollectionQuery<Item> Concatenation, Action[] Changes) StartConcatenation(string concatenation, bool direct, Action<ObservableRangeCollection<Item>>? change)
    {
        var observer = ElementObservation.Observer(direct);
        var limit = new Item("limit", 3);
        var contents = new ObservableRangeCollection<Item>(Enumerable.Range(0, 4).Select(i => new Item($"i{i}", i + 1)));
        var all = observer.ObserveReadOnlyList(contents);
        var filtered = all.ObserveWhere(item => item.Rank != limit.Rank && item.Rank != limit.Rank + 2);
        return (observer, filtered, concatenationsOfOneSource[concatenation](all, filtered), [() =>
        {
            if (change is null)
                limit.Rank = 1;
            else
                change(contents);
        }, () => contents.Insert(0, new("later", 5)), () => contents[0].Rank = 3, () => contents.RemoveAt(0), () => contents.Add(new("last", 7)), () => contents.Reset([new("r0", 1), new("r1", 2), new("r2", 4)])]);
    }

    static IEnumerable<KeyValuePair<string, Func<IObservableCollectionQuery<Item>, IObservableCollectionQuery<Item>>>> ConcatenationViews =>
        viewsWithoutContents.Append(new("nothing", source => source));

    static IEnumerable<KeyValuePair<string, Action<ObservableRangeCollection<Item>>?>> ConcatenationChanges =>
        collectionChanges.Select(pair => new KeyValuePair<string, Action<ObservableRangeCollection<Item>>?>(pair.Key, pair.Value)).Append(new("change what is kept", null));

    /// <remarks>
    /// Such a concatenation hears of one change once for each of its operands, and a query built between the two holds what both leave once both have been announced
    /// </remarks>
    [TestMethod]
    [DynamicData(nameof(ConcatenationRows))]
    public void OverAConcatenationOfOneSource(string concatenation, string name, bool direct)
    {
        var wrong = new List<string>();
        foreach (var (view, see) in ConcatenationViews)
            foreach (var (description, change) in ConcatenationChanges)
                foreach (var announcedByTheConcatenation in new[] { true, false })
                    CheckEachAnnouncement(wrong, name, $"{view}, {description}, announced by {(announcedByTheConcatenation ? "the concatenation" : "what it is over")}", () =>
                    {
                        var (observer, source, concatenated, changes) = StartConcatenation(concatenation, direct, change);
                        var over = see(concatenated);
                        return (announcedByTheConcatenation ? concatenated : source, () => overCollections[name](observer, over), changes);
                    });
        Assert.AreEqual(0, wrong.Count, $"{wrong.Count} wrong:{Environment.NewLine}{string.Join(Environment.NewLine, wrong.Take(20))}");
    }

    /// <remarks>
    /// The other is built over a source of its own once the same change has been made to it
    /// </remarks>
    [TestMethod]
    [DynamicData(nameof(ConcatenationRows))]
    public void OverAConcatenationOfOneSourceBeforeItChanges(string concatenation, string name, bool direct)
    {
        var wrong = new List<string>();
        foreach (var (view, see) in ConcatenationViews)
            foreach (var (description, change) in ConcatenationChanges)
            {
                var (observer, _, concatenated, changes) = StartConcatenation(concatenation, direct, change);
                var query = overCollections[name](observer, see(concatenated));
                var (expectedObserver, _, expectedConcatenated, expectedChanges) = StartConcatenation(concatenation, direct, change);
                object? expected = null;
                for (var i = 0; i < changes.Length; ++i)
                {
                    changes[i]();
                    expectedChanges[i]();
                    expected ??= overCollections[name](expectedObserver, see(expectedConcatenated));
                    if (InNoOrder(name, Holds(query)) == InNoOrder(name, Holds(expected)))
                        continue;
                    wrong.Add($"{view}, {description}, after change {i}: {Holds(query)} where one built once the change had ended holds {Holds(expected)}");
                    break;
                }
                (query as IDisposable)?.Dispose();
                (expected as IDisposable)?.Dispose();
            }
        Assert.AreEqual(0, wrong.Count, $"{wrong.Count} wrong:{Environment.NewLine}{string.Join(Environment.NewLine, wrong.Take(20))}");
    }

    /// <summary>
    /// A reset is delivered through a view to a query which then reads the view again, as another thread, building over the view, holds the lock of the view's source and waits for the view's own
    /// </summary>
    [TestMethod]
    [DoNotParallelize]
    [DataRow("Append")]
    [DataRow("Append of Take")]
    [DataRow("Skip")]
    [DataRow("Take")]
    public void AResetReadAsAnotherQueryIsBuiltOverTheView(string view)
    {
        var observer = ElementObservation.Observer(true);
        var contents = new ObservableRangeCollection<Item>(Enumerable.Range(0, 4).Select(i => new Item($"i{i}", i + 1)));
        using var source = observer.ObserveReadOnlyList(contents).ObserveWhere(item => item.Rank != 3);
        using var over = viewsWithoutContents[view](source);
        using var first = over.ObserveWhere(item => item.Rank > 1);
        var reading = first.GetType().GetField("query", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(first);
        IObservableCollectionQuery<string>? second = null;
        var builder = new Thread(() => second = over.ObserveSelect(item => item.Label)) { IsBackground = true };
        var seam = typeof(ExpressionObserver).Assembly.GetType("Epiforge.Extensions.Expressions.Observable.Query.ObservableQuerySeams")!.GetField("Delivering", BindingFlags.Static | BindingFlags.NonPublic)!;
        var met = 0;
        seam.SetValue(null, (Action<object>)(dependent =>
        {
            if (!ReferenceEquals(dependent, reading) || Interlocked.Exchange(ref met, 1) != 0)
                return;
            builder.Start();
            SpinWait.SpinUntil(() => (builder.ThreadState & System.Threading.ThreadState.WaitSleepJoin) != 0, 10000);
        }));
        try
        {
            var changing = new Thread(() => contents.Reset([new("a", 4), new("b", 1), new("c", 5)])) { IsBackground = true };
            changing.Start();
            Assert.IsTrue(changing.Join(TimeSpan.FromSeconds(30)), "the thread changing the source and the one building wait for each other");
            Assert.IsTrue(builder.Join(TimeSpan.FromSeconds(30)));
        }
        finally
        {
            seam.SetValue(null, null);
        }
        Assert.AreEqual(1, met);
        Assert.AreEqual(Describe(over.Where(item => item.Rank > 1)), Describe(first));
        Assert.AreEqual(Describe(over), Describe(second));
        second!.Dispose();
    }

    /// <summary>
    /// A handler of what a query which applies its source's changes announces of one changes the source again, on the context the query applies them on, so that the second change is told before the first is described
    /// </summary>
    [TestMethod]
    [DataRow("SyncCallback", "Count")]
    [DataRow("SyncCallback", "Item[]")]
    [DataRow("SyncContext", "Count")]
    [DataRow("SyncContext", "Item[]")]
    [DataRow("SyncRoot", "Count")]
    [DataRow("SyncRoot", "Item[]")]
    public void AChangeWithinTheAnnouncementOfAnotherIsTakenOnce(string applying, string property)
    {
        var observer = ElementObservation.Observer(true);
        var contents = new ObservableRangeCollection<Item>(Enumerable.Range(0, 4).Select(i => new Item($"i{i}", i + 1)));
        var root = observer.ObserveReadOnlyList(contents);
        using var source = applying switch
        {
            "SyncCallback" => root.ObserveUsingSynchronizationCallback(syncRoot, Synchronize),
            "SyncContext" => root.ObserveUsingSynchronizationContext(atOnce),
            _ => root.ObserveUsingSyncRoot(syncRoot)
        };
        using var select = source.ObserveSelect(item => item.Label);
        using var skip = source.ObserveSkip(1);
        using var sum = source.ObserveSum(item => item.Rank);
        using var cast = source.ObserveCast<object>();
        var changed = false;
        source.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName != property || changed)
                return;
            changed = true;
            contents.Insert(0, new("within", 6));
        };
        var context = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(atOnce);
        try
        {
            contents.Insert(1, new("first", 7));
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(context);
        }
        Assert.IsTrue(changed);
        var held = contents.ToArray();
        Assert.AreEqual(Describe(held), Describe(source));
        Assert.AreEqual(Describe(held), Describe(select));
        Assert.AreEqual(Describe(held), Describe(cast));
        Assert.AreEqual(Describe(held.Skip(1)), Describe(skip));
        Assert.AreEqual(held.Sum(item => item.Rank), sum.Evaluation.Result);
    }
}
