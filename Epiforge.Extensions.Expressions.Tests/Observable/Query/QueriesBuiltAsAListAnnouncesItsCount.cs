namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// Queries over a list built by a handler of the list's own properties, which is called once the list has changed and before it announces the change, and queries built at any other time, hold what the list does and announce no change twice
/// </summary>
[TestClass]
[DoNotParallelize]
public class QueriesBuiltAsAListAnnouncesItsCount
{
    static readonly string[] kinds = ["read-only list", "generic list", "list", "generic enumerable", "enumerable"];
    static readonly FieldInfo readSeam = typeof(ExpressionObserverOptions).Assembly.GetType("Epiforge.Extensions.Expressions.Observable.Query.ObservableQuerySeams")!.GetField("Read", BindingFlags.Static | BindingFlags.NonPublic)!;
    static readonly string[] changes = ["add an equal", "add another", "insert in the middle", "insert an equal in the middle", "remove", "remove an equal", "replace", "replace by itself", "replace with more", "move", "move among equals", "move onto itself", "add a range", "remove a range", "move a range", "reset"];

    sealed class Element(string name)
    {
        public override string ToString() =>
            name;
    }

    /// <summary>
    /// A list which counts how many times it is enumerated and how many elements that reads
    /// </summary>
    sealed class CountingList(IEnumerable<object> items) :
        IReadOnlyList<object>,
        INotifyCollectionChanged
    {
        readonly List<object> items = [.. items];

        public object this[int index] =>
            items[index];

        public int Count =>
            items.Count;

        public int Reads { get; private set; }

        public Action? Reading { get; set; }

        public event NotifyCollectionChangedEventHandler? CollectionChanged;

        public void Insert(int index, object item)
        {
            items.Insert(index, item);
            CollectionChanged?.Invoke(this, new(NotifyCollectionChangedAction.Add, item, index));
        }

        public void Move(int from, int to)
        {
            var item = items[from];
            items.RemoveAt(from);
            items.Insert(to, item);
            CollectionChanged?.Invoke(this, new(NotifyCollectionChangedAction.Move, item, to, from));
        }

        public IEnumerator<object> GetEnumerator()
        {
            Reading?.Invoke();
            for (var i = 0; i < items.Count; ++i)
            {
                ++Reads;
                yield return items[i];
            }
        }

        IEnumerator IEnumerable.GetEnumerator() =>
            GetEnumerator();
    }

    public static IEnumerable<object[]> Rows =>
        from kind in kinds from change in changes from ofValues in new[] { false, true } select new object[] { kind, change, ofValues };

    public static IEnumerable<object[]> Kinds =>
        from kind in kinds select new object[] { kind };

    static (IDisposable Query, IEnumerable Holds, INotifyCollectionChanged Announces, IDisposable Over, IEnumerable OverHolds, INotifyCollectionChanged OverAnnounces) Build<T>(string kind, ObservableRangeCollection<T> list)
    {
        var observer = new CollectionObserver();
        static (IDisposable, IEnumerable, INotifyCollectionChanged, IDisposable, IEnumerable, INotifyCollectionChanged) With<TElement>(IObservableCollectionQuery<TElement> query)
        {
            var over = query.ObserveSelect(element => element!.ToString());
            return (query, query, query, over, over, over);
        }
        return kind switch
        {
            "read-only list" => With(observer.ObserveReadOnlyList(list)),
            "generic list" => With(observer.ObserveList((IList<T>)list)),
            "list" => With(observer.ObserveList((IList)list)),
            "generic enumerable" => With(observer.ObserveEnumerable((IEnumerable<T>)list)),
            "enumerable" => With(observer.ObserveEnumerable((IEnumerable)list)),
            _ => throw new ArgumentOutOfRangeException(nameof(kind))
        };
    }

    static void Make<T>(ObservableRangeCollection<T> list, string change, T another)
    {
        switch (change)
        {
            case "add an equal":
                list.Add(list[^1]);
                break;
            case "add another":
                list.Add(another);
                break;
            case "insert in the middle":
                list.Insert(1, another);
                break;
            case "insert an equal in the middle":
                list.Insert(1, list[1]);
                break;
            case "remove":
                list.RemoveAt(list.Count - 1);
                break;
            case "remove an equal":
                list.RemoveAt(0);
                break;
            case "replace":
                list[2] = another;
                break;
            case "replace by itself":
                list[1] = list[1];
                break;
            case "replace with more":
                list.ReplaceRange(1, 1, [another, another]);
                break;
            case "move":
                list.Move(2, 0);
                break;
            case "move among equals":
                list.Move(0, 1);
                break;
            case "move onto itself":
                list.Move(2, 2);
                break;
            case "add a range":
                list.AddRange([another, list[^1]]);
                break;
            case "remove a range":
                list.RemoveRange(0, 2);
                break;
            case "move a range":
                list.MoveRange(0, 1, 2);
                break;
            case "reset":
                list.Reset([another, another]);
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(change));
        }
    }

    static string Show(IEnumerable items) =>
        string.Join(",", items.Cast<object>());

    static List<object> Replay(INotifyCollectionChanged announces, IEnumerable holds, List<string> heard)
    {
        var mirror = holds.Cast<object>().ToList();
        announces.CollectionChanged += (_, e) =>
        {
            heard.Add(e.Action.ToString());
            if (e.Action is NotifyCollectionChangedAction.Reset)
            {
                mirror.Clear();
                mirror.AddRange(holds.Cast<object>());
                return;
            }
            if (e.OldItems is { } oldItems)
                mirror.RemoveRange(e.OldStartingIndex, oldItems.Count);
            if (e.NewItems is { } newItems)
                mirror.InsertRange(e.NewStartingIndex, newItems.Cast<object>());
        };
        return mirror;
    }

    /// <summary>
    /// Makes the change with a query built as a property is announced, or once the change has ended where none is named, then makes two others
    /// </summary>
    static void Play<T>(string kind, string change, string? property, T one, T other, T another)
    {
        var list = new ObservableRangeCollection<T>([one, one, other, other]);
        (IDisposable Query, IEnumerable Holds, INotifyCollectionChanged Announces, IDisposable Over, IEnumerable OverHolds, INotifyCollectionChanged OverAnnounces)? built = null;
        var (heard, overHeard) = (new List<string>(), new List<string>());
        List<object>? mirror = null, overMirror = null;
        void BuildOnce()
        {
            if (built is not null)
                return;
            built = Build(kind, list);
            mirror = Replay(built.Value.Announces, built.Value.Holds, heard);
            overMirror = Replay(built.Value.OverAnnounces, built.Value.OverHolds, overHeard);
        }
        ((INotifyPropertyChanged)list).PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == property)
                BuildOnce();
        };
        void Agrees(string after)
        {
            var expected = Show(list);
            Assert.AreEqual(expected, Show(built!.Value.Holds), $"after {after}");
            Assert.AreEqual(expected, Show(built.Value.OverHolds), $"over it, after {after}");
            Assert.AreEqual(expected, Show(mirror!), $"the announcements, after {after}");
            Assert.AreEqual(expected, Show(overMirror!), $"the announcements over it, after {after}");
        }
        if (property is not null)
        {
            Make(list, change, another);
            if (built is null)
                BuildOnce();
            else if (change is not ("reset" or "replace by itself" or "move among equals" or "move onto itself" or "replace with more"))
                Assert.IsEmpty(heard, $"a change held already was announced: {string.Join(",", heard)}");
        }
        else
        {
            BuildOnce();
            Make(list, change, another);
            Assert.AreEqual(change is "replace with more" ? 2 : 1, heard.Count, $"announced {string.Join(",", heard)}");
            if (change is not ("reset" or "replace with more"))
                Assert.AreEqual(change[..3], heard[0].ToLowerInvariant() is var action && change.StartsWith("insert", StringComparison.Ordinal) && action == "add" ? "ins" : action[..3]);
        }
        Agrees(change);
        list.Add(list[^1]);
        Agrees("adding an element equal to the last");
        list.Move(0, 1);
        Agrees("a move");
        built!.Value.Over.Dispose();
        built.Value.Query.Dispose();
    }

    static void PlayEither(string kind, string change, bool ofValues, string? property)
    {
        if (ofValues)
            Play(kind, change, property, 1000, 2000, 3000);
        else
            Play(kind, change, property, new Element("a"), new Element("b"), new Element("c"));
    }

    [TestMethod]
    [DynamicData(nameof(Rows))]
    public void AQueryBuiltAsTheCountIsAnnouncedHoldsWhatTheListDoes(string kind, string change, bool ofValues) =>
        PlayEither(kind, change, ofValues, "Count");

    [TestMethod]
    [DynamicData(nameof(Rows))]
    public void AQueryBuiltAsTheIndexerIsAnnouncedHoldsWhatTheListDoes(string kind, string change, bool ofValues) =>
        PlayEither(kind, change, ofValues, "Item[]");

    [TestMethod]
    [DynamicData(nameof(Rows))]
    public void TheFirstChangeOfAQueryBuiltAtAnyOtherTimeIsMadeAndAnnounced(string kind, string change, bool ofValues) =>
        PlayEither(kind, change, ofValues, null);

    /// <summary>
    /// A list another thread changes from when it is read until the query over it is built, and once more after
    /// </summary>
    [TestMethod]
    [Timeout(120000)]
    [DynamicData(nameof(Kinds))]
    public void AListChangedByAnotherThreadAfterItIsReadIsFollowed(string kind)
    {
        for (var play = 0; play < 4; ++play)
        {
            var list = new ObservableRangeCollection<int>([1, 1, 2, 2]);
            void Change()
            {
                switch (play)
                {
                    case 0:
                        list.Add(list[^1]);
                        break;
                    case 1:
                        list.Move(0, 3);
                        break;
                    case 2:
                        list[0] = 2;
                        break;
                    default:
                        list.Add(3);
                        list.RemoveAt(list.Count - 1);
                        list.Insert(0, 1);
                        break;
                }
            }
            var changed = false;
            var building = Thread.CurrentThread;
            readSeam.SetValue(null, (Action<object>)(sequence =>
            {
                if (changed || Thread.CurrentThread != building)
                    return;
                changed = true;
                var thread = new Thread(Change) { IsBackground = true };
                thread.Start();
                Assert.IsTrue(thread.Join(10000), "the change never ended");
            }));
            try
            {
                var (query, holds, announces, over, overHolds, _) = Build(kind, list);
                Assert.IsTrue(changed, "the list was not changed as it was read, so this row does not try what it is for");
                var mirror = Replay(announces, holds, []);
                Assert.AreEqual(Show(list), Show(holds), $"play {play}");
                var later = new Thread(Change) { IsBackground = true };
                later.Start();
                Assert.IsTrue(later.Join(10000), "the later change never ended");
                Assert.AreEqual(Show(list), Show(holds), $"play {play}, later");
                Assert.AreEqual(Show(list), Show(overHolds), $"play {play}, over it, later");
                Assert.AreEqual(Show(list), Show(mirror), $"play {play}, the announcements");
                over.Dispose();
                query.Dispose();
            }
            finally
            {
                readSeam.SetValue(null, null);
            }
        }
    }

    [TestMethod]
    public void TheListIsReadOnceMoreForTheFirstChangeAndNotAgain()
    {
        const int size = 1000;
        var list = new CountingList(Enumerable.Range(0, size).Select(index => (object)new Element($"{index}")));
        using var query = new CollectionObserver().ObserveReadOnlyList(list);
        var before = list.Reads;
        list.Insert(size, new Element("first"));
        var first = list.Reads - before;
        for (var i = 0; i < size; ++i)
        {
            list.Move(i, i);
            list.Insert(0, new Element("later"));
        }
        Assert.IsTrue(first <= size + 1, $"the first change read {first} elements");
        Assert.AreEqual(first, list.Reads - before, "a later change read the list");
        Assert.AreEqual(Show(list), Show(query));
    }

    /// <summary>
    /// The list cannot be read as it announces, or reading it then has it change and announce that
    /// </summary>
    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void AListWhichReadingAsItAnnouncesFailsOrChangesIsFollowed(bool fails)
    {
        var list = new CountingList(["a", "b"]);
        using var query = new CollectionObserver().ObserveReadOnlyList(list);
        using var over = query.ObserveSelect(element => element);
        var heard = new List<string>();
        var mirror = Replay(query, query, heard);
        list.Reading = () =>
        {
            list.Reading = null;
            if (fails)
                throw new InvalidOperationException();
            list.Insert(0, "read");
        };
        list.Move(0, 1);
        list.Insert(0, "c");
        Assert.IsNull(list.Reading, "the list was not read as it announced, so this row does not try what it is for");
        Assert.AreEqual(Show(list), Show(query));
        Assert.AreEqual(Show(list), Show(over));
        Assert.AreEqual(Show(list), Show(mirror));
        if (fails)
            Assert.AreEqual("Move,Add", string.Join(",", heard));
    }
}
