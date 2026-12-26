namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// An observed list announces a change whose description fails as a query reads it
/// </summary>
[TestClass]
public class ChangesWhichFailAsTheyAreRead
{
    /// <summary>
    /// A list which fails to yield an element the first time it has been asked for a number of them
    /// </summary>
    sealed class FailingOnce(int readsBeforeFailing, params int[] items) :
        ArrayList(items)
    {
        int reads = readsBeforeFailing;

        public override object? this[int index]
        {
            get => reads-- == 0 ? throw new NotSupportedException() : base[index];
            set => base[index] = value;
        }
    }

    /// <summary>
    /// A list which fails to say how many elements it has the first time it has been asked for that a number of times
    /// </summary>
    sealed class UncountedOnce(int countsBeforeFailing, params int[] items) :
        ArrayList(items)
    {
        int counts = countsBeforeFailing;

        public override int Count =>
            counts-- == 0 ? throw new NotSupportedException() : base.Count;
    }

    /// <summary>
    /// A collection which describes the change it makes with a list of its own
    /// </summary>
    sealed class Describing(IEnumerable<int> items) :
        ObservableCollection<int>(items)
    {
        public void Remove(int index, IList removed)
        {
            Items.RemoveAt(index);
            OnCollectionChanged(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Remove, removed, index));
        }

        public void Replace(int index, IList replacements, params int[] items)
        {
            var replaced = Items[index];
            Items.RemoveAt(index);
            for (var i = 0; i < items.Length; ++i)
                Items.Insert(index + i, items[i]);
            OnCollectionChanged(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Replace, replacements, new[] { replaced }, index));
        }
    }

    static CollectionObserver Observer(bool direct)
    {
        var observer = ElementObservation.Observer(direct);
        observer.UnhandledException += (_, e) => e.Handled = true;
        return observer;
    }

    static string Show(IEnumerable items) =>
        string.Join(",", items.Cast<object>());

    /// <summary>
    /// A list describing a change fails once as the query observing the list reads it; the query holds what the list does, then and after a further change, as does one built over it
    /// </summary>
    [TestMethod]
    [DataRow(0)]
    [DataRow(1)]
    public void AQueryHoldsWhatTheListDoesThoughAChangeFailsAsItIsRead(int readsBeforeFailing)
    {
        var contents = new Describing([4, 5, 6]);
        using var query = Observer(true).ObserveReadOnlyList(contents);
        using var over = query.ObserveWhere(item => item > 0);
        try
        {
            contents.Replace(1, new FailingOnce(readsBeforeFailing, 7, 8), 7, 8);
        }
        catch (NotSupportedException)
        {
        }
        Assert.AreEqual("4,7,8,6", Show(query));
        Assert.AreEqual("4,7,8,6", Show(over));
        contents.Add(9);
        Assert.AreEqual("4,7,8,6,9", Show(query));
        Assert.AreEqual("4,7,8,6,9", Show(over));
    }

    /// <summary>
    /// A list describing a removal fails once to say how many elements it names; the query holds what the list does, then and after a further change, as does one built over it
    /// </summary>
    [TestMethod]
    [DataRow(0)]
    [DataRow(1)]
    public void AQueryHoldsWhatTheListDoesThoughARemovalFailsAsItIsCounted(int countsBeforeFailing)
    {
        var contents = new Describing([4, 5, 6]);
        using var query = Observer(true).ObserveReadOnlyList(contents);
        using var over = query.ObserveWhere(item => item > 0);
        try
        {
            contents.Remove(1, new UncountedOnce(countsBeforeFailing, 5));
        }
        catch (NotSupportedException)
        {
        }
        Assert.AreEqual("4,6", Show(query));
        Assert.AreEqual("4,6", Show(over));
        contents.Add(9);
        Assert.AreEqual("4,6,9", Show(query));
        Assert.AreEqual("4,6,9", Show(over));
    }

    /// <summary>
    /// An element of a list, or a part of one
    /// </summary>
    sealed class Item(int size) :
        INotifyPropertyChanged
    {
        public int Size { get; } = size;

        public IEnumerable<Item> Parts { get; init; } = [];

        public event PropertyChangedEventHandler? PropertyChanged
        {
            add
            {
            }
            remove
            {
            }
        }

        public override string ToString() =>
            $"{Size}";
    }

    /// <summary>
    /// A list of what changed which fails once, as it is read or counted for the time of the number specified from when it is armed
    /// </summary>
    sealed class Failing(IEnumerable items, int failsAt) :
        ArrayList(items.Cast<object>().ToArray())
    {
        int asked;

        public bool HasFailed { get; private set; }

        T Asked<T>(T answer)
        {
            if (++asked != failsAt)
                return answer;
            HasFailed = true;
            throw new NotSupportedException("this is not told");
        }

        public override int Count =>
            Asked(base.Count);

        public override object? this[int index]
        {
            get => Asked(base[index]);
            set => base[index] = value;
        }

        public override IEnumerator GetEnumerator() =>
            Asked(base.GetEnumerator());
    }

    /// <summary>
    /// A list which describes each change it makes with lists which fail
    /// </summary>
    sealed class FailingToDescribe(IEnumerable<Item> items) :
        ObservableCollection<Item>(items)
    {
        NotifyCollectionChangedEventArgs? e;

        /// <summary>
        /// Makes a change of the kind specified, the description failing at the time of the number specified it is asked for something, yielding whether it did
        /// </summary>
        public bool Change(string kind, int failsAt)
        {
            Failing failing(params Item[] named) =>
                new(named, failsAt);
            List<Failing> lists = [];
            IList listed(Failing one)
            {
                lists.Add(one);
                return one;
            }
            switch (kind)
            {
                case "Add":
                    var added = New(7);
                    Items.Insert(1, added);
                    e = new(NotifyCollectionChangedAction.Add, listed(failing(added)), 1);
                    break;
                case "Remove":
                    var removed = Items[1];
                    Items.RemoveAt(1);
                    e = new(NotifyCollectionChangedAction.Remove, listed(failing(removed)), 1);
                    break;
                case "Replace by new":
                case "Replace of old":
                    var replaced = Items[1];
                    var replacement = New(8);
                    Items[1] = replacement;
                    e = kind is "Replace by new" ? new(NotifyCollectionChangedAction.Replace, listed(failing(replacement)), new[] { replaced }, 1) : new(NotifyCollectionChangedAction.Replace, new[] { replacement }, listed(failing(replaced)), 1);
                    break;
                default:
                    var moved = Items[2];
                    Items.RemoveAt(2);
                    Items.Insert(0, moved);
                    e = new(NotifyCollectionChangedAction.Move, listed(failing(moved)), 0, 2);
                    break;
            }
            try
            {
                OnCollectionChanged(e);
            }
            catch (NotSupportedException)
            {
            }
            return lists.Any(list => list.HasFailed);
        }

        public static Item New(int size) =>
            new(size) { Parts = [new(size * 10), new(size * 10 + 1)] };
    }

    static readonly Dictionary<string, (Func<IObservableCollectionQuery<Item>, IEnumerable> Query, Func<IReadOnlyList<Item>, IEnumerable> Model)> shapes = new()
    {
        ["Append"] = (items => items.ObserveAppend(tail!), items => items.Append(tail)),
        ["Cast"] = (items => items.ObserveCast<object>(), items => items),
        ["Concat"] = (items => items.ObserveConcat(items.ObserveWhere(item => item.Size > 4)), items => items.Concat(items.Where(item => item.Size > 4))),
        ["Distinct"] = (items => items.ObserveDistinct(), items => items),
        ["GroupBy"] = (items => items.ObserveGroupBy(item => item.Size % 2).ObserveSelectMany(group => group).ObserveOrderBy(item => item.Size), items => items.OrderBy(item => item.Size)),
        ["IndividualChanges"] = (items => items.ObserveIndividualChanges(), items => items),
        ["itself"] = (items => items, items => items),
        ["OfType"] = (items => items.ObserveOfType<Item>(), items => items),
        ["OrderBy"] = (items => items.ObserveOrderBy(item => item.Size), items => items.OrderBy(item => item.Size)),
        ["Prepend"] = (items => items.ObservePrepend(tail!), items => items.Prepend(tail)),
        ["Select"] = (items => items.ObserveSelect(item => item.Size * 2), items => items.Select(item => item.Size * 2)),
        ["SelectMany"] = (items => items.ObserveSelectMany(item => item.Parts), items => items.SelectMany(item => item.Parts)),
        ["Slice"] = (items => items.ObserveSkip(1), items => items.Skip(1)),
        ["ToDictionary"] = (items => items.ObserveToDictionary(item => item.Size).ObserveToCollection().ObserveOrderBy(item => item.Size), items => items.OrderBy(item => item.Size)),
        ["ToLookup"] = (items => items.ObserveToLookup(item => item.Size % 2)[0], items => items.Where(item => item.Size % 2 == 0)),
        ["Where"] = (items => items.ObserveWhere(item => item.Size > 4), items => items.Where(item => item.Size > 4))
    };

    static readonly Item tail = new(99);

    static string Sorted(string shape, IEnumerable items) =>
        shape is "Distinct" or "ToLookup" ? Show(items.Cast<object>().OrderBy(item => int.Parse(item.ToString()!))) : Show(items);

    static IEnumerable<object[]> Failures =>
        from shape in shapes.Keys from kind in new[] { "Add", "Remove", "Replace by new", "Replace of old", "Move" } from direct in new[] { true, false } select new object[] { shape, kind, direct };

    /// <summary>
    /// The description of a change fails once, at whichever time it is asked for something by whatever reads it; each query over the list holds what it would of the list as it is, then and after a further change, and so does a query over that
    /// </summary>
    [TestMethod]
    [DynamicData(nameof(Failures))]
    public void AQueryHoldsWhatItWouldWheneverADescriptionFails(string shape, string kind, bool direct) =>
        AssertHoldsWheneverADescriptionFails(shape, kind, direct, source => source);

    /// <summary>
    /// The same of a sequence an element yields, the description of whose change fails
    /// </summary>
    [TestMethod]
    [DynamicData(nameof(FailuresWithin))]
    public void AQueryHoldsWhatItWouldWheneverADescriptionOfAnInnerChangeFails(string kind, bool direct, bool isTwice) =>
        AssertHoldsWheneverADescriptionFails("itself", kind, direct, inner =>
        {
            var one = new Item(1) { Parts = inner };
            var outer = new ObservableCollection<Item>(isTwice ? [new(0), one, new(2) { Parts = [new(50)] }, one] : [new(0), one, new(2) { Parts = [new(50)] }]);
            return outer;
        });

    /// <summary>
    /// A sequence an element yields announces a change without saying where; the query answers with a reset, and holds what the sequence does, as does a query over it
    /// </summary>
    [TestMethod]
    [DataRow("Add", true)]
    [DataRow("Add", false)]
    [DataRow("Remove", true)]
    [DataRow("Remove", false)]
    [DataRow("Replace", true)]
    [DataRow("Replace", false)]
    public void AnInnerChangeWithNoIndexIsAnsweredWithAReset(string kind, bool direct)
    {
        var inner = new Indexless(new[] { 4, 5, 6 }.Select(FailingToDescribe.New));
        var outer = new ObservableCollection<Item>([new(0) { Parts = [new(1), new(2)] }, new(3) { Parts = inner }]);
        using var items = Observer(direct).ObserveReadOnlyList(outer);
        using var query = items.ObserveSelectMany(item => item.Parts);
        using var over = query.ObserveWhere(item => item.Size > 0);
        var announced = new List<NotifyCollectionChangedAction>();
        ((INotifyCollectionChanged)query).CollectionChanged += (_, e) => announced.Add(e.Action);
        inner.Change(kind);
        Assert.AreEqual(Show(outer.SelectMany(item => item.Parts)), Show(query));
        Assert.AreEqual(Show(query), Show(over));
        Assert.AreEqual("Reset", string.Join(",", announced));
        inner.Add(FailingToDescribe.New(12));
        Assert.AreEqual(Show(outer.SelectMany(item => item.Parts)), Show(query));
        Assert.AreEqual(Show(query), Show(over));
    }

    /// <summary>
    /// A list names something which is none of its elements, nor of their type, in a change it announces; the query holds what the list does, then and after a further change, as does a query over it
    /// </summary>
    [TestMethod]
    [DataRow(true, true)]
    [DataRow(true, false)]
    [DataRow(false, true)]
    [DataRow(false, false)]
    public void AQueryHoldsWhatTheListDoesThoughAChangeNamesWhatIsOfAnotherType(bool isWithin, bool isOneItem)
    {
        var source = new Indexless(new[] { 4, 5, 6 }.Select(FailingToDescribe.New));
        var outer = isWithin ? new ObservableCollection<Item>([new(0) { Parts = [new(1), new(2)] }, new(3) { Parts = source }]) : source;
        using var items = Observer(true).ObserveReadOnlyList(outer);
        var query = isWithin ? items.ObserveSelectMany(item => item.Parts) : items;
        using var over = query.ObserveWhere(item => item.Size > 0);
        string wanted() =>
            Show(isWithin ? outer.SelectMany(item => item.Parts) : source);
        Assert.Throws<InvalidCastException>(() => source.ChangeNaming("another", isOneItem));
        Assert.AreEqual(wanted(), Show(query));
        Assert.AreEqual(wanted(), Show(over));
        source.Add(FailingToDescribe.New(12));
        Assert.AreEqual(wanted(), Show(query));
        Assert.AreEqual(wanted(), Show(over));
    }

    /// <summary>
    /// A list names as what went, or as what moved, something which is not of its elements' type; the query holds what the list does, then and after a further change, as does every query over it, and what the query announces names nothing but elements
    /// </summary>
    [TestMethod]
    [DynamicData(nameof(WrongOldItems))]
    public void EveryQueryHoldsWhatTheListDoesThoughAChangeNamesAsGoneWhatIsOfAnotherType(string kind, string named, bool isWithin, bool isOneItem, bool direct)
    {
        var source = new Renaming([4, 5, 6]);
        var outer = new[] { new[] { 1, 2 }, (IEnumerable<int>)source };
        using var lists = Observer(direct).ObserveReadOnlyList(outer);
        using var query = isWithin ? lists.ObserveSelectMany(list => list) : Observer(direct).ObserveReadOnlyList(source);
        using var where = query.ObserveWhere(item => item > 0);
        using var select = query.ObserveSelect(item => item);
        using var distinct = query.ObserveDistinct();
        using var ordered = query.ObserveOrderBy(item => item);
        using var sum = query.ObserveSum();
        IEnumerable<int> wanted() =>
            isWithin ? outer.SelectMany(list => list) : source;
        void assert()
        {
            Assert.AreEqual(string.Join(",", wanted()), string.Join(",", query));
            Assert.AreEqual(string.Join(",", wanted()), string.Join(",", where));
            Assert.AreEqual(string.Join(",", wanted()), string.Join(",", select));
            Assert.AreEqual(string.Join(",", wanted().OrderBy(each => each)), string.Join(",", distinct.OrderBy(each => each)));
            Assert.AreEqual(string.Join(",", wanted().OrderBy(each => each)), string.Join(",", ordered));
            Assert.AreEqual(wanted().Sum(), sum.Evaluation.Result);
        }
        var strangers = 0;
        ((INotifyCollectionChanged)query).CollectionChanged += (_, e) => strangers += (e.OldItems?.Cast<object?>() ?? []).Concat(e.NewItems?.Cast<object?>() ?? []).Count(item => item is not int);
        try
        {
            source.ChangeNaming(kind, named is "nothing" ? null : named, isOneItem);
        }
        catch (Exception ex) when (ex is InvalidCastException or NullReferenceException)
        {
        }
        assert();
        source.Add(12);
        assert();
        Assert.AreEqual(0, strangers);
    }

    static IEnumerable<object[]> WrongOldItems =>
        from kind in new[] { "Remove", "Replace", "Move" } from named in new[] { "another", "nothing" } from isWithin in new[] { true, false } from isOneItem in new[] { true, false } from direct in new[] { true, false } select new object[] { kind, named, isWithin, isOneItem, direct };

    /// <summary>
    /// A list which names as what went, or as what moved, what it is told to
    /// </summary>
    sealed class Renaming(IEnumerable<int> items) :
        ObservableCollection<int>(items)
    {
        public void ChangeNaming(string kind, object? named, bool isOneItem)
        {
            var one = Items[1];
            Items.RemoveAt(1);
            switch (kind)
            {
                case "Remove":
                    OnCollectionChanged(isOneItem ? new(NotifyCollectionChangedAction.Remove, named, 1) : new(NotifyCollectionChangedAction.Remove, new[] { named }, 1));
                    break;
                case "Replace":
                    Items.Insert(1, 7);
                    OnCollectionChanged(isOneItem ? new(NotifyCollectionChangedAction.Replace, 7, named, 1) : new(NotifyCollectionChangedAction.Replace, new[] { 7 }, new[] { named }, 1));
                    break;
                default:
                    Items.Insert(2, one);
                    OnCollectionChanged(isOneItem ? new(NotifyCollectionChangedAction.Move, named, 2, 1) : new(NotifyCollectionChangedAction.Move, new[] { named }, 2, 1));
                    break;
            }
        }
    }

    sealed class BoxedDictionary :
        Dictionary<string, int>,
        INotifyDictionaryChanged
    {
        public event EventHandler<NotifyDictionaryChangedEventArgs<object?, object?>>? DictionaryChanged;

        public void Announce(NotifyDictionaryChangedAction action, object? named) =>
            DictionaryChanged?.Invoke(this, new(action, new KeyValuePair<object?, object?>(named, 1)));
    }

    sealed class TypedDictionary :
        Dictionary<string, int>,
        INotifyDictionaryChanged<string, int>
    {
        public event EventHandler<NotifyDictionaryChangedEventArgs<string, int>>? DictionaryChanged;

        public void Announce(NotifyDictionaryChangedAction action, object? named) =>
            DictionaryChanged?.Invoke(this, new(action, new KeyValuePair<string, int>((string)named!, 1)));
    }

    sealed class CollectionDictionary :
        Dictionary<string, int>,
        INotifyCollectionChanged
    {
        public event NotifyCollectionChangedEventHandler? CollectionChanged;

        public void Announce(NotifyDictionaryChangedAction action, object? named) =>
            CollectionChanged?.Invoke(this, new(action is NotifyDictionaryChangedAction.Add ? NotifyCollectionChangedAction.Add : NotifyCollectionChangedAction.Remove, new[] { new KeyValuePair<string, int>((string)named!, 1) }));
    }

    /// <summary>
    /// A dictionary names in a change what can't be a key of it; the query holds what the dictionary does, then and after a further change, as does a query over it
    /// </summary>
    [TestMethod]
    [DataRow("boxed", true, 5)]
    [DataRow("boxed", true, null)]
    [DataRow("boxed", false, 5)]
    [DataRow("boxed", false, null)]
    [DataRow("typed", true, null)]
    [DataRow("typed", false, null)]
    [DataRow("collection", true, null)]
    [DataRow("collection", false, null)]
    public void ADictionaryQueryHoldsWhatTheDictionaryDoesThoughAChangeNamesWhatIsNoKey(string how, bool isAdding, object? named)
    {
        Dictionary<string, int> source = how switch
        {
            "boxed" => new BoxedDictionary(),
            "typed" => new TypedDictionary(),
            _ => new CollectionDictionary()
        };
        void announce(NotifyDictionaryChangedAction action, object? key)
        {
            switch (source)
            {
                case BoxedDictionary boxed:
                    boxed.Announce(action, key);
                    break;
                case TypedDictionary typed:
                    typed.Announce(action, key);
                    break;
                case CollectionDictionary collection:
                    collection.Announce(action, key);
                    break;
            }
        }
        source.Add("a", 1);
        source.Add("b", 1);
        using var query = Observer(true).ObserveReadOnlyDictionary(source);
        using var over = query.ObserveWhere((key, value) => value > 0);
        void assert()
        {
            Assert.AreEqual(string.Join(",", source.Keys.OrderBy(each => each)), string.Join(",", query.Keys.OrderBy(each => each)));
            Assert.AreEqual(string.Join(",", source.Keys.OrderBy(each => each)), string.Join(",", over.Keys.OrderBy(each => each)));
        }
        if (isAdding)
            source.Add("c", 1);
        else
            source.Remove("b");
        try
        {
            announce(isAdding ? NotifyDictionaryChangedAction.Add : NotifyDictionaryChangedAction.Remove, named);
        }
        catch (Exception ex) when (ex is InvalidCastException or ArgumentNullException)
        {
        }
        assert();
        source.Add("d", 1);
        announce(NotifyDictionaryChangedAction.Add, "d");
        assert();
    }

    /// <summary>
    /// A list which announces changes it makes without saying where
    /// </summary>
    sealed class Indexless(IEnumerable<Item> items) :
        ObservableCollection<Item>(items)
    {
        public void ChangeNaming(object named, bool isOneItem)
        {
            Items.Insert(1, FailingToDescribe.New(7));
            OnCollectionChanged(isOneItem ? new(NotifyCollectionChangedAction.Add, named, 1) : new(NotifyCollectionChangedAction.Add, new[] { named }, 1));
        }

        public void Change(string kind)
        {
            var (one, other) = (Items[1], FailingToDescribe.New(7));
            switch (kind)
            {
                case "Add":
                    Items.Insert(1, other);
                    OnCollectionChanged(new(NotifyCollectionChangedAction.Add, other));
                    break;
                case "Remove":
                    Items.RemoveAt(1);
                    OnCollectionChanged(new(NotifyCollectionChangedAction.Remove, one));
                    break;
                default:
                    Items[1] = other;
                    OnCollectionChanged(new(NotifyCollectionChangedAction.Replace, other, one));
                    break;
            }
        }
    }

    /// <summary>
    /// A dictionary which announces its changes as a collection does, with lists which fail
    /// </summary>
    sealed class FailingDictionary :
        Dictionary<int, int>,
        INotifyCollectionChanged
    {
        public event NotifyCollectionChangedEventHandler? CollectionChanged;

        public bool Change(string kind, int failsAt)
        {
            var failing = new Failing(new[] { KeyValuePair.Create(kind is "Add" ? 7 : 5, 1) }, failsAt);
            if (kind is "Add")
                Add(7, 1);
            else
                Remove(5);
            try
            {
                CollectionChanged?.Invoke(this, new(kind is "Add" ? NotifyCollectionChangedAction.Add : NotifyCollectionChangedAction.Remove, failing));
            }
            catch (NotSupportedException)
            {
            }
            return failing.HasFailed;
        }
    }

    /// <summary>
    /// The same of a dictionary
    /// </summary>
    [TestMethod]
    [DataRow("Add")]
    [DataRow("Remove")]
    public void ADictionaryQueryHoldsWhatItWouldWheneverADescriptionFails(string kind)
    {
        var wrong = new List<string>();
        var failed = 0;
        for (var failsAt = 1; failsAt < 200; ++failsAt)
        {
            var source = new FailingDictionary { [4] = 1, [5] = 1, [6] = 1 };
            using var query = Observer(true).ObserveReadOnlyDictionary(source);
            using var over = query.ObserveWhere((key, value) => value > 0);
            var hasFailed = source.Change(kind, failsAt);
            var wanted = Show(source.Keys.OrderBy(key => key));
            if (Show(query.Keys.OrderBy(key => key)) is var held && held != wanted)
                wrong.Add($"at {failsAt} holds {held}, not {wanted}");
            else if (Show(over.Keys.OrderBy(key => key)) is var heldOver && heldOver != wanted)
                wrong.Add($"at {failsAt} what is over it holds {heldOver}, not {wanted}");
            if (!hasFailed)
                break;
            ++failed;
        }
        Assert.IsTrue(failed > 0, "no description failed");
        Assert.AreEqual("", string.Join("; ", wrong));
    }

    static IEnumerable<object[]> FailuresWithin =>
        from kind in new[] { "Add", "Remove", "Replace by new", "Replace of old", "Move" } from direct in new[] { true, false } from isTwice in new[] { true, false } select new object[] { kind, direct, isTwice };

    static void AssertHoldsWheneverADescriptionFails(string shape, string kind, bool direct, Func<FailingToDescribe, ObservableCollection<Item>> outerOf)
    {
        var wrong = new List<string>();
        var failed = 0;
        for (var failsAt = 1; failsAt < 200; ++failsAt)
        {
            var source = new FailingToDescribe(new[] { 4, 5, 6 }.Select(FailingToDescribe.New));
            var outer = outerOf(source);
            var isWithin = !ReferenceEquals(outer, source);
            using var items = Observer(direct).ObserveReadOnlyList(outer);
            var query = isWithin ? items.ObserveSelectMany(item => item.Parts) : shapes[shape].Query(items);
            string wanted() =>
                Sorted(shape, isWithin ? outer.SelectMany(item => item.Parts) : shapes[shape].Model(source));
            var over = query is IObservableCollectionQuery<Item> itemsOver ? itemsOver.ObserveWhere(item => item.Size > 0) : null;
            Assert.AreEqual(wanted(), Sorted(shape, query));
            var hasFailed = source.Change(kind, failsAt);
            if (Sorted(shape, query) is var held && held != wanted())
                wrong.Add($"at {failsAt} holds {held}, not {wanted()}");
            else if (over is not null && Sorted(shape, over) is var heldOver && heldOver != wanted())
                wrong.Add($"at {failsAt} what is over it holds {heldOver}, not {wanted()}");
            source.Add(FailingToDescribe.New(12));
            if (Sorted(shape, query) is var later && later != wanted())
                wrong.Add($"at {failsAt} holds {later} after another change, not {wanted()}");
            else if (over is not null && Sorted(shape, over) is var laterOver && laterOver != wanted())
                wrong.Add($"at {failsAt} what is over it holds {laterOver} after another change, not {wanted()}");
            over?.Dispose();
            (query as IDisposable)?.Dispose();
            if (!hasFailed)
                break;
            ++failed;
        }
        Assert.IsTrue(failed > 0, "no description failed");
        Assert.AreEqual("", string.Join("; ", wrong));
    }
}
