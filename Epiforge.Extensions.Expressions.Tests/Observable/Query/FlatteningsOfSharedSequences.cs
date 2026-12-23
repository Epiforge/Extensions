namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// Flattenings, and flattenings of those, in which one sequence sits in several places, at one level or at more, following every kind of change to it, each compared with a flattening computed afresh and with a list kept by replaying what was announced
/// </summary>
[TestClass]
public class FlatteningsOfSharedSequences
{
    sealed class Node(string name) :
        PropertyChangeNotifier
    {
        ObservableRangeCollection<Node>? kids;

        public ObservableRangeCollection<Node>? Kids
        {
            get => kids;
            set
            {
                if (SetBackedProperty(ref kids, in value))
                    OnPropertyChanged(nameof(Shown));
            }
        }

        public string Name { get; } = name;

        /// <summary>
        /// Gets a live query of the children, made once for each list
        /// </summary>
        public IEnumerable<Node>? Shown =>
            kids is { } shown ? Queries![shown] : null;

        public Dictionary<ObservableRangeCollection<Node>, IObservableCollectionQuery<Node>>? Queries { get; init; }
    }

    static IEnumerable<Node> Flatten(IEnumerable<Node> nodes) =>
        nodes.SelectMany(node => (IEnumerable<Node>?)node.Kids ?? []);

    static string Names(IEnumerable<Node> nodes) =>
        string.Join(",", nodes.Select(node => node.Name));

    static (IObservableCollectionQuery<Node> Query, Func<List<Node>> Afresh) Build(IObservableCollectionQuery<Node> root, IEnumerable<Node> source, string shape) =>
        shape switch
        {
            "one level" => (root.ObserveSelectMany(node => node.Kids!), () => [.. Flatten(source)]),
            "two levels" => (root.ObserveSelectMany(node => node.Kids!).ObserveSelectMany(node => node.Kids!), () => [.. Flatten(Flatten(source))]),
            "three levels" => (root.ObserveSelectMany(node => node.Kids!).ObserveSelectMany(node => node.Kids!).ObserveSelectMany(node => node.Kids!), () => [.. Flatten(Flatten(Flatten(source)))]),
            "two levels with a filter between" => (root.ObserveSelectMany(node => node.Kids!).ObserveWhere(node => node.Name != "3").ObserveSelectMany(node => node.Kids!), () => [.. Flatten(Flatten(source).Where(node => node.Name != "3"))]),
            "a filter by the sequence" => (root.ObserveWhere(node => node.Kids != null && node.Kids.Count > 1).ObserveSelectMany(node => node.Kids!), () => [.. Flatten(source.Where(node => node.Kids is { Count: > 1 }))]),
            "two levels with a filter by the sequence" => (root.ObserveSelectMany(node => node.Kids!).ObserveWhere(node => node.Kids != null && node.Kids.Count > 1).ObserveSelectMany(node => node.Kids!), () => [.. Flatten(Flatten(source).Where(node => node.Kids is { Count: > 1 }))]),
            "two levels of queries" => (root.ObserveSelectMany(node => node.Shown!).ObserveSelectMany(node => node.Shown!), () => [.. Flatten(Flatten(source))]),
            "a query within a sequence" => (root.ObserveSelectMany(node => node.Kids!).ObserveSelectMany(node => node.Shown!), () => [.. Flatten(Flatten(source))]),
            "a sequence within a query" => (root.ObserveSelectMany(node => node.Shown!).ObserveSelectMany(node => node.Kids!), () => [.. Flatten(Flatten(source))]),
            _ => throw new ArgumentOutOfRangeException(nameof(shape))
        };

    static string Change(Random random, ObservableRangeCollection<Node> list, Node[] nodes)
    {
        List<Node> Some(int least, int most) =>
            [.. Enumerable.Range(0, random.Next(least, most + 1)).Select(_ => nodes[random.Next(nodes.Length)])];
        var count = list.Count;
        var choice = random.Next(9);
        if (count == 0 || count < 5 && choice < 2)
        {
            var index = random.Next(count + 1);
            var added = Some(1, 2);
            list.InsertRange(index, added);
            return $"insert {Names(added)} at {index}";
        }
        if (choice < 4)
        {
            var index = random.Next(count);
            var removed = random.Next(1, Math.Min(2, count - index) + 1);
            list.RemoveRange(index, removed);
            return $"remove {removed} at {index}";
        }
        if (choice < 6)
        {
            var index = random.Next(count);
            var replaced = random.Next(1, Math.Min(2, count - index) + 1);
            var replacements = Some(1, 2);
            list.ReplaceRange(index, replaced, replacements);
            return $"replace {replaced} at {index} with {Names(replacements)}";
        }
        if (choice < 8)
        {
            var moved = random.Next(1, Math.Min(2, count) + 1);
            var from = random.Next(count - moved + 1);
            var to = random.Next(count - moved + 1);
            list.MoveRange(from, to, moved);
            return $"move {moved} from {from} to {to}";
        }
        var contents = Some(0, 3);
        list.Reset(contents);
        return $"reset to {Names(contents)}";
    }

    static string? Play(int seed, string shape, bool observesElementsDirectly)
    {
        var random = new Random(seed);
        var queries = new Dictionary<ObservableRangeCollection<Node>, IObservableCollectionQuery<Node>>();
        var nodes = Enumerable.Range(0, 5).Select(index => new Node(index.ToString()) { Queries = queries }).ToArray();
        var lists = Enumerable.Range(0, 3).Select(_ => new ObservableRangeCollection<Node>(Enumerable.Range(0, random.Next(0, 4)).Select(_ => nodes[random.Next(nodes.Length)]))).ToArray();
        var shower = ElementObservation.Observer(observesElementsDirectly);
        foreach (var list in lists)
            queries.Add(list, shower.ObserveReadOnlyList(list));
        foreach (var node in nodes)
            node.Kids = random.Next(8) == 0 ? null : lists[random.Next(lists.Length)];
        var source = new ObservableRangeCollection<Node>(Enumerable.Range(0, 3).Select(_ => nodes[random.Next(nodes.Length)]));
        var observer = ElementObservation.Observer(observesElementsDirectly);
        using (var root = observer.ObserveReadOnlyList(source))
        {
            var (query, afresh) = Build(root, source, shape);
            using (query)
            {
                var mirror = new AnnouncementMirror<Node>(query, node => node.Name);
                query.CollectionChanged += (_, e) => mirror.Apply(e, query);
                for (var step = 0; step < 30; ++step)
                {
                    var before = $"source {Names(source)}; lists {string.Join(" ", lists.Select(list => $"[{Names(list)}]"))}; kids {string.Join(" ", nodes.Select(node => node.Kids is { } kids ? Array.IndexOf(lists, kids).ToString() : "-"))}";
                    string change;
                    var choice = random.Next(10);
                    if (choice < 2)
                        change = $"source: {Change(random, source, nodes)}";
                    else if (choice < 3)
                    {
                        var node = nodes[random.Next(nodes.Length)];
                        var index = random.Next(-1, lists.Length);
                        node.Kids = index < 0 ? null : lists[index];
                        change = $"kids of {node.Name} to list {index}";
                    }
                    else
                    {
                        var index = random.Next(lists.Length);
                        change = $"list {index}: {Change(random, lists[index], nodes)}";
                    }
                    var context = $"seed {seed}, step {step}, {before}; {change}";
                    var expected = afresh();
                    if (!expected.SequenceEqual(query))
                        return $"{context}: holds {Names(query)} rather than {Names(expected)}";
                    if (mirror.Divergence is { } divergence)
                        return $"{context}: {divergence}";
                    if (!expected.SequenceEqual(mirror.Items))
                        return $"{context}: the announcements leave {mirror.Held} rather than {Names(expected)}";
                    if (query.Count != expected.Count || expected.Where((node, index) => query[index] != node).Any())
                        return $"{context}: the count or the indexer differs";
                }
            }
        }
        foreach (var shown in queries.Values)
            shown.Dispose();
        return observer.CachedObservableQueries == 0 ? null : $"seed {seed}: queries were left";
    }

    [TestMethod]
    [Timeout(300000)]
    [DataRow("one level", false)]
    [DataRow("one level", true)]
    [DataRow("two levels", false)]
    [DataRow("two levels", true)]
    [DataRow("two levels of queries", false)]
    [DataRow("two levels of queries", true)]
    [DataRow("a query within a sequence", false)]
    [DataRow("a query within a sequence", true)]
    [DataRow("a sequence within a query", false)]
    [DataRow("a sequence within a query", true)]
    [DataRow("three levels", false)]
    [DataRow("three levels", true)]
    [DataRow("two levels with a filter between", false)]
    [DataRow("two levels with a filter between", true)]
    [DataRow("a filter by the sequence", false)]
    [DataRow("a filter by the sequence", true)]
    [DataRow("two levels with a filter by the sequence", false)]
    [DataRow("two levels with a filter by the sequence", true)]
    public void RandomChangesLeaveWhatAFlatteningComputedAfreshHolds(string shape, bool observesElementsDirectly)
    {
        var wrong = Enumerable.Range(0, 300).Select(seed => Play(seed, shape, observesElementsDirectly)).OfType<string>().ToList();
        Assert.IsEmpty(wrong, $"{wrong.Count} plays: {wrong.MinBy(play => play.Length)}");
    }

    static void Make(string change, ObservableRangeCollection<Node> list, Node one, Node other)
    {
        switch (change)
        {
            case "add":
                list.Add(one);
                break;
            case "add a range":
                list.InsertRange(1, [one, other]);
                break;
            case "remove":
                list.RemoveAt(0);
                break;
            case "replace":
                list[0] = one;
                break;
            case "replace with more":
                list.ReplaceRange(0, 1, [one, other]);
                break;
            case "move":
                list.Move(0, 1);
                break;
            case "reset":
                list.Reset([one]);
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(change));
        }
    }

    /// <summary>
    /// One list is the children of two elements of the source, so that the inner flattening answers a change of it with a reset, and of an element a third has, so that the outer flattening hears it as well
    /// </summary>
    [TestMethod]
    [DataRow("add", false)]
    [DataRow("add", true)]
    [DataRow("add a range", false)]
    [DataRow("add a range", true)]
    [DataRow("remove", false)]
    [DataRow("remove", true)]
    [DataRow("replace", false)]
    [DataRow("replace", true)]
    [DataRow("replace with more", false)]
    [DataRow("replace with more", true)]
    [DataRow("move", false)]
    [DataRow("move", true)]
    [DataRow("reset", false)]
    [DataRow("reset", true)]
    public void AChangeOfASequenceHeldAtTwoLevelsIsMadeOnce(string change, bool observesElementsDirectly)
    {
        var leaves = Enumerable.Range(0, 5).Select(index => new Node($"leaf {index}")).ToArray();
        var shared = new ObservableRangeCollection<Node>([leaves[0], leaves[1], leaves[2]]);
        var first = new Node("first") { Kids = shared };
        var source = new ObservableRangeCollection<Node>([first, new("second") { Kids = shared }, new("third") { Kids = [first] }]);
        using var root = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        using var query = root.ObserveSelectMany(node => node.Kids!).ObserveSelectMany(node => node.Kids!);
        var mirror = new AnnouncementMirror<Node>(query, node => node.Name);
        query.CollectionChanged += (_, e) => mirror.Apply(e, query);
        for (var time = 0; time < 2; ++time)
        {
            Make(change, shared, leaves[3], leaves[4]);
            Assert.AreEqual(Names(shared), Names(query));
            Assert.IsNull(mirror.Divergence, mirror.Divergence);
            Assert.AreEqual(Names(shared), mirror.Held);
        }
    }

    /// <summary>
    /// A list's change first lets its holder through a filter, so that the flattening reads the list once it has changed and before it is announced
    /// </summary>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AChangeWhichBringsASequenceInIsMadeOnce(bool observesElementsDirectly)
    {
        var kids = new ObservableRangeCollection<Node>();
        using var root = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(new[] { new Node("parent") { Kids = kids } });
        using var query = root.ObserveWhere(node => node.Kids!.Count > 0).ObserveSelectMany(node => node.Kids!);
        var mirror = new AnnouncementMirror<Node>(query, node => node.Name);
        var announcements = new List<NotifyCollectionChangedAction>();
        query.CollectionChanged += (_, e) =>
        {
            announcements.Add(e.Action);
            mirror.Apply(e, query);
        };
        kids.Add(new("a"));
        Assert.AreEqual("a", Names(query));
        kids.Add(new("b"));
        Assert.AreEqual("a,b", Names(query));
        Assert.AreEqual("a,b", mirror.Held);
        Assert.AreEqual("Add,Add", string.Join(",", announcements));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ReplacingAnElementWithItselfIsAnnounced(bool observesElementsDirectly)
    {
        var kids = new ObservableRangeCollection<Node>([new("a"), new("b")]);
        using var root = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(new[] { new Node("parent") { Kids = kids } });
        using var query = root.ObserveSelectMany(node => node.Kids!);
        var announcements = new List<NotifyCollectionChangedAction>();
        query.CollectionChanged += (_, e) => announcements.Add(e.Action);
        kids[1] = kids[1];
        kids[1] = kids[1];
        Assert.AreEqual("Replace,Replace", string.Join(",", announcements));
    }

    /// <summary>
    /// A value which compares as equal to another by its number alone
    /// </summary>
    readonly struct Value(int number, int mark) :
        IEquatable<Value>
    {
        public int Mark { get; } = mark;

        public int Number { get; } = number;

        public bool Equals(Value other) =>
            Number == other.Number;

        public override bool Equals(object? obj) =>
            obj is Value other && Equals(other);

        public override int GetHashCode() =>
            Number;
    }

    sealed class Holder(ObservableRangeCollection<Value> values)
    {
        public ObservableRangeCollection<Value> Values { get; } = values;
    }

    /// <summary>
    /// Lists of values, which are told apart only by what they compare, let through a filter by what they begin with
    /// </summary>
    [TestMethod]
    [Timeout(300000)]
    [DataRow(false, false)]
    [DataRow(false, true)]
    [DataRow(true, false)]
    [DataRow(true, true)]
    public void SequencesOfValuesAreFollowedAsAnyOther(bool filters, bool observesElementsDirectly)
    {
        var marks = 0;
        for (var seed = 0; seed < 300; ++seed)
        {
            var random = new Random(seed);
            Value[] Some(int least, int most) =>
                [.. Enumerable.Range(0, random.Next(least, most)).Select(_ => new Value(random.Next(2), ++marks))];
            var lists = Enumerable.Range(0, 2).Select(_ => new ObservableRangeCollection<Value>(Some(0, 4))).ToArray();
            Holder[] source = [new(lists[0]), new(lists[1]), new(lists[random.Next(2)])];
            using var root = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
            using var query = filters ? root.ObserveWhere(holder => holder.Values.Count > 0 && holder.Values[0].Number > 0).ObserveSelectMany(holder => holder.Values) : root.ObserveSelectMany(holder => holder.Values);
            var mirror = new List<Value>(query);
            query.CollectionChanged += (_, e) =>
            {
                if (e.Action is NotifyCollectionChangedAction.Reset)
                {
                    mirror.Clear();
                    mirror.AddRange(query);
                    return;
                }
                if (e.OldItems is { } oldItems)
                    mirror.RemoveRange(e.OldStartingIndex, oldItems.Count);
                if (e.NewItems is { } newItems)
                    mirror.InsertRange(e.NewStartingIndex, newItems.Cast<Value>());
            };
            for (var step = 0; step < 20; ++step)
            {
                var list = lists[random.Next(2)];
                switch (list.Count == 0 ? 0 : random.Next(5))
                {
                    case 0:
                        list.InsertRange(random.Next(list.Count + 1), Some(1, 3));
                        break;
                    case 1:
                        list.RemoveAt(random.Next(list.Count));
                        break;
                    case 2:
                        list[random.Next(list.Count)] = Some(1, 2)[0];
                        break;
                    case 3:
                        list.Move(random.Next(list.Count), random.Next(list.Count));
                        break;
                    default:
                        list.Reset(Some(0, 4));
                        break;
                }
                var expected = string.Join(",", source.Where(holder => !filters || holder.Values.Count > 0 && holder.Values[0].Number > 0).SelectMany(holder => holder.Values).Select(value => value.Mark));
                Assert.AreEqual(expected, string.Join(",", query.Select(value => value.Mark)), $"seed {seed}, step {step}");
                Assert.AreEqual(expected, string.Join(",", mirror.Select(value => value.Mark)), $"seed {seed}, step {step}: the announcements");
            }
        }
    }

    /// <summary>
    /// A sequence which is no collection, counts the elements read of it, and does something as it is enumerated
    /// </summary>
    sealed class Sequence<T>(params T[] elements) :
        IEnumerable<T>,
        INotifyCollectionChanged
    {
        public List<T> Elements { get; } = [.. elements];

        /// <summary>
        /// Gets or sets what is done before each element is read, given its index, and once more after the last
        /// </summary>
        public Action<int>? Reading { get; set; }

        public int Reads { get; private set; }

        public event NotifyCollectionChangedEventHandler? CollectionChanged;

        public void Announce(NotifyCollectionChangedAction action, T element, int index) =>
            CollectionChanged?.Invoke(this, new(action, element, index));

        public void Insert(int index, T element)
        {
            Elements.Insert(index, element);
            Announce(NotifyCollectionChangedAction.Add, element, index);
        }

        public void Move(int from, int to)
        {
            var element = Elements[from];
            Elements.RemoveAt(from);
            Elements.Insert(to, element);
            CollectionChanged?.Invoke(this, new(NotifyCollectionChangedAction.Move, element, to, from));
        }

        public IEnumerator<T> GetEnumerator()
        {
            for (var i = 0; ; ++i)
            {
                Reading?.Invoke(i);
                if (i >= Elements.Count)
                    yield break;
                ++Reads;
                yield return Elements[i];
            }
        }

        IEnumerator IEnumerable.GetEnumerator() =>
            GetEnumerator();
    }

    /// <summary>
    /// A number which counts how many times it is compared
    /// </summary>
    readonly struct Counted(int number, StrongBox<int> comparisons) :
        IEquatable<Counted>
    {
        readonly int number = number;

        public bool Equals(Counted other)
        {
            ++comparisons.Value;
            return number == other.number;
        }

        public override bool Equals(object? obj) =>
            obj is Counted other && Equals(other);

        public override int GetHashCode() =>
            number;
    }

    static (IDisposable Root, IObservableCollectionQuery<T> Query, List<string> Heard, List<T> Mirror) Follow<T>(bool observesElementsDirectly, params IEnumerable<T>[] sequences)
    {
        var root = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(sequences);
        var query = root.ObserveSelectMany(sequence => sequence);
        var heard = new List<string>();
        var mirror = new List<T>(query);
        query.CollectionChanged += (_, e) =>
        {
            lock (heard)
            {
                heard.Add(e.Action.ToString());
                if (e.Action is NotifyCollectionChangedAction.Reset)
                {
                    mirror.Clear();
                    mirror.AddRange(query);
                    return;
                }
                if (e.OldItems is { } oldItems)
                    mirror.RemoveRange(e.OldStartingIndex, oldItems.Count);
                if (e.NewItems is { } newItems)
                    mirror.InsertRange(e.NewStartingIndex, newItems.Cast<T>());
            }
        };
        return (root, query, heard, mirror);
    }

    static void MovesAmongEqualsAreAnnounced<T>(bool observesElementsDirectly, T one, T other)
    {
        var list = new ObservableCollection<T>([one, one, other]);
        var (root, query, heard, mirror) = Follow<T>(observesElementsDirectly, list);
        list.Move(0, 1);
        list.Move(2, 2);
        list.Move(0, 1);
        list.Move(0, 2);
        Assert.AreEqual("Move,Move,Move,Move", string.Join(",", heard));
        CollectionAssert.AreEqual(list, query.ToList());
        CollectionAssert.AreEqual(list, mirror);
        query.Dispose();
        root.Dispose();
    }

    [TestMethod]
    [DataRow(false, false)]
    [DataRow(false, true)]
    [DataRow(true, false)]
    [DataRow(true, true)]
    public void AMoveWhichLeavesTheSequenceAsItWasIsAnnounced(bool ofValues, bool observesElementsDirectly)
    {
        if (ofValues)
            MovesAmongEqualsAreAnnounced(observesElementsDirectly, 1, 2);
        else
            MovesAmongEqualsAreAnnounced(observesElementsDirectly, new Node("a"), new Node("b"));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void MovesWhichLeaveTheSequenceAsItWasAreNotEachCompared(bool observesElementsDirectly)
    {
        const int size = 300;
        var comparisons = new StrongBox<int>();
        var values = new Sequence<Counted>([.. Enumerable.Range(0, size).Select(_ => new Counted(1, comparisons))]);
        var references = new Sequence<Node>([.. Enumerable.Range(0, size).Select(index => new Node($"{index}"))]);
        var (valuesRoot, valuesQuery, valuesHeard, _) = Follow<Counted>(observesElementsDirectly, values);
        var (referencesRoot, referencesQuery, referencesHeard, _) = Follow<Node>(observesElementsDirectly, references);
        comparisons.Value = 0;
        var (valuesRead, referencesRead) = (values.Reads, references.Reads);
        for (var i = 0; i < size; ++i)
        {
            values.Move(i, Math.Min(i + 1, size - 1));
            references.Move(i, i);
        }
        Assert.IsTrue(comparisons.Value <= 2 * size, $"{comparisons.Value} comparisons");
        Assert.IsTrue(values.Reads - valuesRead <= 2 * size, $"{values.Reads - valuesRead} values read");
        Assert.IsTrue(references.Reads - referencesRead <= 2 * size, $"{references.Reads - referencesRead} references read");
        Assert.AreEqual(size, valuesHeard.Count(action => action == "Move"));
        Assert.AreEqual(size, referencesHeard.Count(action => action == "Move"));
        valuesQuery.Dispose();
        valuesRoot.Dispose();
        referencesQuery.Dispose();
        referencesRoot.Dispose();
    }

    /// <summary>
    /// Reading the sequence as it announces a change throws, at once or part way, or meets an interrupt of the thread, and the change is made from what it says of itself
    /// </summary>
    [TestMethod]
    [DataRow("at once", false)]
    [DataRow("at once", true)]
    [DataRow("part way", false)]
    [DataRow("part way", true)]
    [DataRow("interrupted", false)]
    [DataRow("interrupted", true)]
    public void ASequenceWhichCannotBeReadAsItAnnouncesIsFollowed(string how, bool observesElementsDirectly)
    {
        var sequence = new Sequence<string>("a", "b");
        var (root, query, heard, mirror) = Follow<string>(observesElementsDirectly, sequence);
        sequence.Reading = index =>
        {
            if (how == "interrupted" && index == 0)
            {
                Thread.CurrentThread.Interrupt();
                Thread.Sleep(Timeout.Infinite);
            }
            if (index == (how == "part way" ? 1 : 0))
                throw new InvalidOperationException();
        };
        var (threw, met) = InterruptedPlays.OnAThread(() =>
        {
            sequence.Insert(2, "c");
            sequence.Insert(3, "d");
            sequence.Insert(0, "e");
        });
        sequence.Reading = null;
        Assert.IsNull(threw, $"the changes threw {threw}");
        Assert.AreEqual(how == "interrupted", met);
        Assert.AreEqual("e,a,b,c,d", string.Join(",", query));
        Assert.AreEqual("e,a,b,c,d", string.Join(",", mirror));
        Assert.AreEqual("Add,Add,Add", string.Join(",", heard));
        query.Dispose();
        root.Dispose();
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ASequenceWhichAnnouncesItsChangesTogetherIsShownRight(bool observesElementsDirectly)
    {
        var sequence = new Sequence<string>("a", "b");
        var (root, query, _, mirror) = Follow<string>(observesElementsDirectly, sequence);
        sequence.Announce(NotifyCollectionChangedAction.Add, "x", 0);
        sequence.Announce(NotifyCollectionChangedAction.Remove, "x", 0);
        Assert.AreEqual("a,b", string.Join(",", query));
        Assert.AreEqual("a,b", string.Join(",", mirror));
        query.Dispose();
        root.Dispose();
    }

    /// <summary>
    /// Reading the sequence as it announces a change has it make and announce another
    /// </summary>
    [TestMethod]
    [DataRow(1, false)]
    [DataRow(1, true)]
    [DataRow(3, false)]
    [DataRow(3, true)]
    public void ASequenceWhichReadingChangesIsFollowed(int times, bool observesElementsDirectly)
    {
        var sequence = new Sequence<string>("a", "b");
        var (root, query, _, mirror) = Follow<string>(observesElementsDirectly, sequence);
        var left = times;
        sequence.Reading = index =>
        {
            if (index == 0 && left > 0)
                sequence.Insert(0, $"read {--left}");
        };
        sequence.Insert(0, "c");
        sequence.Insert(1, "d");
        var expected = string.Join(",", sequence.Elements);
        Assert.AreEqual(expected, string.Join(",", query));
        Assert.AreEqual(expected, string.Join(",", mirror));
        query.Dispose();
        root.Dispose();
    }
}
