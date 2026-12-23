namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// A handler of one query makes a change as it is told of another, to the list or to a property the queries read, so that whatever is built over the same query after the one it listens to hears the handler's change before the one it was told of: each holds what it would built afresh over the list as it stands, and a list following its announcements holds what it does
/// </summary>
[TestClass]
public class AHandlerChangesWhatItIsToldOf
{
    public sealed class Item(int id, int value) :
        INotifyPropertyChanged
    {
        readonly ObservableRangeCollection<int> parts = new([id * 100, id * 100 + 1]);
        int value = value;

        public int Id { get; } = id;

        public IEnumerable<int> Kept =>
            value > 5 ? nothing : parts;

        public ObservableRangeCollection<int> Parts =>
            parts;

        public int Value
        {
            get => value;
            set
            {
                if (this.value == value)
                    return;
                this.value = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Value)));
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Kept)));
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged;

        public override string ToString() =>
            $"{Id}:{value}";
    }

    static readonly (string Name, Func<IObservableCollectionQuery<Item>, IObservableCollectionQuery<Item>> Build)[] sources =
    [
        ("the list", list => list),
        ("a filter", list => list.ObserveWhere(item => item.Value > 2)),
        ("a projection", list => list.ObserveSelect(item => item.Value > 2 ? item : null!)),
        ("an ordering", list => list.ObserveOrderBy((item => item.Value, false), (item => item.Id, false))),
        ("a flattening", list => list.ObserveSelectMany(item => item.Value > 2 ? new[] { item, item } : new[] { item })),
        ("a filter of a filter", list => list.ObserveWhere(item => item.Value > 1).ObserveWhere(item => item.Value > 2))
    ];

    static readonly (string Name, Func<IObservableCollectionQuery<Item>, IDisposable> Build)[] queries =
    [
        ("filter", source => source.ObserveWhere(item => item != null && item.Value % 2 == 0)),
        ("projection", source => source.ObserveSelect(item => item == null ? -1 : item.Value * 10)),
        ("flattening", source => source.ObserveSelectMany(item => (item != null ? item.Kept : nothing)!)),
        ("sum", source => source.ObserveSum(item => item == null ? 0 : item.Value)),
        ("average", source => source.ObserveAverage(item => item == null ? 0 : item.Value)),
        ("greatest", source => source.ObserveMax(item => item == null ? 0 : item.Value)),
        ("count of a filter", source => source.ObserveCount(item => item != null && item.Value % 2 == 0)),
        ("any", source => source.ObserveAny(item => item != null && item.Value == 6)),
        ("all", source => source.ObserveAll(item => item == null || item.Value > 2)),
        ("concatenation", source => source.ObserveConcat(source.ObserveWhere(item => item != null && item.Value % 2 == 0))),
        ("individual changes", source => source.ObserveIndividualChanges())
    ];

    static readonly int[] nothing = [];

    static readonly string[] changes = ["property", "add", "remove", "move", "replace", "range", "reset"];

    /// <summary>
    /// Each query which follows its source change by change, or is built on one which does, and three kinds of guard: over an ordering, whose changes come one after another, none is taken for one heard already; a flattening is the same query where elements are observed directly; and a query which always placed its changes follows a flattening
    /// </summary>
    public static IEnumerable<object[]> Cells() =>
        from source in sources
        from query in queries
        from direct in new[] { false, true }
        where (source.Name, query.Name, direct) switch
        {
            ("a flattening", "individual changes", false) => true,
            (_, "individual changes", _) => false,
            ("the list" or "a flattening", "flattening", true) => true,
            (_, _, true) => false,
            ("an ordering", "filter" or "projection" or "flattening", _) => true,
            ("an ordering", _, _) => false,
            _ => true
        }
        select new object[] { source.Name, query.Name, direct };

    static void Change(ObservableRangeCollection<Item> list, string change, ref int id)
    {
        switch (change)
        {
            case "property":
                list[0].Value = list[0].Value > 2 ? 1 : 6;
                break;
            case "add":
                list.Insert(0, new(++id, 6));
                break;
            case "remove":
                list.RemoveAt(list.Count - 1);
                break;
            case "move":
                list.Move(0, list.Count - 1);
                break;
            case "replace":
                list[1] = new(++id, 8);
                break;
            case "range":
                list.InsertRange(1, [new(++id, 6), new(++id, 4)]);
                break;
            default:
                list.Reset([new(++id, 6), new(++id, 3), new(++id, 1)]);
                break;
        }
    }

    static string Held(object? value) =>
        value switch
        {
            null => "null",
            Item item => $"{item}",
            _ when value.GetType().GetProperty("Evaluation") is { } evaluation => $"{(ITuple)evaluation.GetValue(value)!}",
            IEnumerable sequence => string.Join(",", sequence.Cast<object?>().Select(Held)),
            _ => $"{value}"
        };

    static CollectionObserver Observer(bool direct, List<string> reports)
    {
        var observer = new CollectionObserver(new ExpressionObserver(new ExpressionObserverOptions { ObservesElementsDirectly = direct }));
        observer.UnhandledException += (_, e) =>
        {
            reports.Add($"{e.Kind} {e.Exception.GetType().Name}");
            e.Handled = true;
        };
        return observer;
    }

    static ObservableRangeCollection<Item> List(out int id)
    {
        id = 6;
        return new([new(1, 1), new(2, 6), new(3, 3), new(4, 8), new(5, 2), new(6, 5)]);
    }

    [TestMethod]
    [DynamicData(nameof(Cells), DynamicDataSourceType.Method)]
    public void AQueryToldAfterHoldsWhatItWouldBuiltAfresh(string sourceName, string queryName, bool observesElementsDirectly)
    {
        var buildSource = sources.Single(source => source.Name == sourceName).Build;
        var build = queries.Single(query => query.Name == queryName).Build;
        var wrong = new List<string>();
        foreach (var first in changes)
            foreach (var second in changes)
            {
                var list = List(out var id);
                var reports = new List<string>();
                using var source = buildSource(Observer(observesElementsDirectly, reports).ObserveReadOnlyList(list));
                using var earlier = source.ObserveCast<Item>();
                using var query = build(source);
                var isMade = false;
                earlier.CollectionChanged += (_, _) =>
                {
                    if (isMade)
                        return;
                    isMade = true;
                    Change(list, second, ref id);
                };
                Change(list, first, ref id);
                using var afresh = build(buildSource(Observer(observesElementsDirectly, reports).ObserveReadOnlyList(list)));
                var (expected, actual) = (Held(afresh), Held(query));
                if (expected != actual || reports.Count > 0)
                    wrong.Add($"{first}/{second}: {expected} <> {actual} {string.Join(" ", reports)}");
            }
        Assert.AreEqual(0, wrong.Count, $"{wrong.Count} of {changes.Length * changes.Length}: {string.Join("; ", wrong.Take(3))}");
    }

    static void Follow<T>(List<T> mirror, NotifyCollectionChangedEventArgs e, IEnumerable<T> query)
    {
        switch (e.Action)
        {
            case NotifyCollectionChangedAction.Reset:
                mirror.Clear();
                mirror.AddRange(query);
                break;
            case NotifyCollectionChangedAction.Move:
                var moved = mirror.GetRange(e.OldStartingIndex, e.OldItems!.Count);
                mirror.RemoveRange(e.OldStartingIndex, moved.Count);
                mirror.InsertRange(e.NewStartingIndex, moved);
                break;
            default:
                if (e.OldItems is { } oldItems)
                    mirror.RemoveRange(e.OldStartingIndex, oldItems.Count);
                if (e.NewItems is { } newItems)
                    mirror.InsertRange(e.NewStartingIndex, newItems.Cast<T>());
                break;
        }
    }

    void FollowedByAList<T>(Func<IObservableCollectionQuery<Item>, IObservableCollectionQuery<T>> build, Func<IEnumerable<Item>, IEnumerable<T>> expected, bool observesElementsDirectly, int depth)
    {
        var wrong = new List<string>();
        foreach (var first in changes)
            foreach (var second in changes)
            {
                var list = List(out var id);
                var reports = new List<string>();
                using var source = Observer(observesElementsDirectly, reports).ObserveReadOnlyList(list).ObserveWhere(item => item.Value > 2);
                using var earlier = source.ObserveCast<Item>();
                using var query = build(source);
                var mirror = query.ToList();
                var made = 0;
                var read = "";
                earlier.CollectionChanged += (_, _) =>
                {
                    if (made == depth)
                        return;
                    ++made;
                    var before = string.Join(",", source);
                    Change(list, second, ref id);
                    if (string.Join(",", source) == before)
                        return;
                    var (now, right) = (string.Join(",", query), string.Join(",", expected(list.Where(item => item.Value > 2))));
                    if (!observesElementsDirectly && now != right)
                        read = $"the handler reads {now} for {right}";
                };
                query.CollectionChanged += (_, e) => Follow(mirror, e, query);
                Change(list, first, ref id);
                var (held, followed, wanted) = (string.Join(",", query), string.Join(",", mirror), string.Join(",", expected(list.Where(item => item.Value > 2))));
                if (held != wanted || followed != wanted || read.Length > 0 || reports.Count > 0)
                    wrong.Add($"{first}/{second}: {wanted} <> {held} followed as {followed} {read} {string.Join(" ", reports)}");
            }
        Assert.AreEqual(0, wrong.Count, $"{wrong.Count} of {changes.Length * changes.Length}: {string.Join("; ", wrong.Take(3))}");
    }

    [TestMethod]
    [DataRow("filter", false, 1)]
    [DataRow("filter", false, 3)]
    [DataRow("projection", false, 1)]
    [DataRow("projection", false, 3)]
    [DataRow("flattening", false, 1)]
    [DataRow("flattening", false, 3)]
    [DataRow("flattening", true, 1)]
    [DataRow("flattening", true, 3)]
    public void AListFollowingAQueryToldAfterHoldsWhatItDoes(string queryName, bool observesElementsDirectly, int depth)
    {
        switch (queryName)
        {
            case "filter":
                FollowedByAList(source => source.ObserveWhere(item => item.Value % 2 == 0), source => source.Where(item => item.Value % 2 == 0), observesElementsDirectly, depth);
                break;
            case "projection":
                FollowedByAList(source => source.ObserveSelect(item => item.Value * 10), source => source.Select(item => item.Value * 10), observesElementsDirectly, depth);
                break;
            default:
                FollowedByAList(source => source.ObserveSelectMany(item => item.Kept), source => source.SelectMany(item => item.Kept), observesElementsDirectly, depth);
                break;
        }
    }
}
