namespace Epiforge.Extensions.Expressions.Tests;

/// <summary>
/// What is looked into, kept and disposed of goes by what something holds and where it came from, not by how the lambda writes it
/// </summary>
[TestClass]
public class WhereItCameFromDecides
{
    static int asked;
    static int boxes;
    static readonly Dictionary<int, Inner> leases = [];

    static object? AddedTo(ObservableCollection<int> rows)
    {
        if (++asked > 50_000)
            throw new InvalidOperationException("asked without end");
        rows.Add(0);
        return rows.Count;
    }

    static ObservableCollection<int> CopyOf(IEnumerable<int> rows) =>
        new(rows);

    static int CountOf(object? holder)
    {
        ++asked;
        return holder switch
        {
            DictionaryEntry { Value: ICollection<int> rows } => rows.Count,
            ICollection<int> rows => rows.Count,
            _ => -1
        };
    }

    [return: DisposeWhenDiscarded]
    static Inner HandedBack(Inner inner, int number) =>
        number < 0 ? new() : inner;

    static (IDisposable, Func<IEnumerable<Key>>) KeysOf<T>(IObservableCollectionQuery<IObservableGrouping<Key, T>> query) =>
        (query, () => query.Where(grouping => grouping.Count > 0).Select(grouping => grouping.Key));

    /// <summary>
    /// A lambda which gives what another yields to a third
    /// </summary>
    static Expression<Func<Item, Key>> GivenAsAnArgument(Expression<Func<Item, Key>> yielding)
    {
        Expression<Func<Item, Key, Key>> second = (_, key) => key;
        return Expression.Lambda<Func<Item, Key>>(Expression.Invoke(second, yielding.Parameters[0], yielding.Body), yielding.Parameters);
    }

    [return: DisposeWhenDiscarded]
    static Inner Lease(int number) =>
        leases.TryGetValue(number, out var one) ? one : leases[number] = new();

    static int AddedForBoth(Item item, Item last, ObservableCollection<int> rows)
    {
        if (item == last || item.A > 0)
            return 0;
        item.A = 1;
        rows.Add(2);
        return 0;
    }

    static int LoadedBy(ObservableCollection<int> rows, int most)
    {
        if (rows.Count < most)
            rows.Add(0);
        return 0;
    }

    static int LoadedInto(ObservableCollection<int> rows)
    {
        if (rows[0] != 7)
            rows[0] = 7;
        return rows.Count;
    }

    static int BothCountedUp(Item item)
    {
        ++item.B;
        return CountedUp(item);
    }

    static int Matched(Item item, int number)
    {
        if (item.A != number)
            item.A = number;
        return 0;
    }

    static int Climbed(Item item)
    {
        if (item.B < 4)
            ++item.B;
        return 0;
    }

    static int HandedOver(Item item)
    {
        if (item is { A: 1, Other: { A: 0 } other })
            other.A = 1;
        return 0;
    }

    static int CountedUp(Item item) =>
        ++asked > 50_000 ? throw new InvalidOperationException("asked without end") : ++item.A;

    static (IDisposable, Func<IEnumerable<Key>>) Between<T>(IObservableCollectionQuery<T> query, Func<IObservableCollectionQuery<T>, (IDisposable, Func<IEnumerable<Key>>)> over)
    {
        using (query)
            return over(query);
    }

    static Box NextBox() =>
        new(++boxes);

    static CollectionObserver Patient()
    {
        var observer = new CollectionObserver();
        observer.UnhandledException += (_, e) => e.Handled = true;
        return observer;
    }

    static IObservableCollectionQuery<object?> Shown<T>(IReadOnlyList<T> all, Expression<Func<T, object?>> way) =>
        Patient().ObserveReadOnlyList(all).ObserveSelect(way);

    static object? ToldTwice(ObservableCollection<int> rows)
    {
        rows.Move(0, rows.Count - 1);
        return AddedTo(rows);
    }

    [return: DisposeWhenDiscarded]
    static View ViewAddingTo(ObservableCollection<int> rows)
    {
        AddedTo(rows);
        return new(rows);
    }

    static void Stays<T>(bool stays, T one, Action change, params Expression<Func<T, object?>>[] ways)
    {
        foreach (var way in ways)
        {
            using var views = Shown([one], way);
            var before = views[0];
            Assert.IsNotNull(before, $"{way}");
            change();
            Assert.AreEqual(stays, ReferenceEquals(before, views[0]), $"{way}");
        }
    }

    /// <summary>
    /// How often a lambda is read which never settles: once, and once more for each of its readings which may call for others
    /// </summary>
    const int most = 10_001;

    [NotByTheGraph("The graph doesn't look for a collection inside a structure the lambda makes")]
    [TestMethod]
    public void AStructureIsLookedIntoWhoeverWroteIt()
    {
        var item = new Item();
        using var counts = Shown([item], t => CountOf(new DictionaryEntry(1, t.Rows)));
        item.Rows.Add(2);
        Assert.AreEqual(2, counts[0]);
        var rows = new ObservableCollection<int> { 1 };
        Stays(false, item, () => rows.Add(2), t => new View(new DictionaryEntry(1, rows)));
    }

    [TestMethod]
    public void AndWhatIsMadeForItStays()
    {
        var item = new Item();
        Stays(true, item, () => item.A = item.A, t => new View(new ArraySegment<int>(new[] { t.A })), t => new View(new Memory<int>(new[] { t.A })), t => new View(new DictionaryEntry(1, new Options { A = t.A })));
        Stays(false, item, () => ++item.A, t => new View(new ArraySegment<int>(new[] { t.A })));
    }

    [NotByTheGraph("The graph makes what needs no disposal anew at other times")]
    [TestMethod]
    public void AQueryWhichSomebodyElseHoldsIsHisToAnnounce()
    {
        var item = new Item();
        var rows = new ObservableCollection<int> { 1 };
        using var active = new CollectionObserver().ObserveReadOnlyList(rows).ObserveWhere(row => row > 0);
        item.Active = active;
        Stays(true, item, () => rows.Add(2), t => new View(t.Active));
        Stays(false, item, () => rows.Add(2), t => new View(active));
    }

    [NotByTheGraph("The graph refuses nodes which C# doesn't write")]
    [TestMethod]
    public void AnEntryIsAsOldAsItsArray()
    {
        var rows = new ObservableCollection<int> { 1 };
        var (row, table) = (new[] { rows }, new[,] { { rows } });
        void add() =>
            rows.Add(2);
        Stays(false, new Item(), add, t => new View(row[0]), t => new View(table[0, 0]));
        Stays(false, table, add, t => new View(t[0, 0]));
        var element = Expression.Parameter(typeof(ObservableCollection<int>[]), "t");
        Stays(false, row, add, t => new View(t[0]), Expression.Lambda<Func<ObservableCollection<int>[], object?>>(Expression.New(typeof(View).GetConstructors().Single(), Expression.ArrayAccess(element, Expression.Constant(0))), element));
    }

    [TestMethod]
    public void WhatAnotherAnswerMayFollowIsNotTheSameForAll()
    {
        var element = Expression.Parameter(typeof(Item), "t");
        var next = Expression.Call(typeof(WhereItCameFromDecides).GetMethod(nameof(NextBox), BindingFlags.NonPublic | BindingFlags.Static)!);
        Expression<Func<Box, object?>> both = box => new KeyValuePair<Box, int>(box, box.Number);
        using var pairs = Shown([new Item(), new Item(), new Item()], Expression.Lambda<Func<Item, object?>>(Expression.Invoke(both, next), element));
        Assert.IsTrue(pairs.Cast<KeyValuePair<Box, int>>().All(pair => pair.Key.Number == pair.Value));
    }

    [NotByTheGraph("The graph keeps a part it made for a whole which threw, for the next try")]
    [TestMethod]
    public void WhatWasMadeForSomethingWhichThrewIsDisposedOf()
    {
        Inner.All.Clear();
        var item = new Item();
        using (var made = Shown([item], t => new Outer(new Inner(), t.A)))
        {
            Assert.IsNull(made[0]);
            Assert.AreEqual((1, 1), (Inner.All.Count, Inner.All[0].TimesDisposed));
            item.A = 1;
            Assert.IsNotNull(made[0]);
            Assert.AreEqual((2, 0), (Inner.All.Count, Inner.All[1].TimesDisposed));
        }
        Assert.IsTrue(Inner.All.All(inner => inner.TimesDisposed == 1));
    }

    [TestMethod]
    public void AndNothingElseIs()
    {
        foreach (var way in new Expression<Func<Item, object?>>[] { t => new KeyValuePair<Inner, int>(new Inner(), 1 / t.A), t => new KeyValuePair<int, Inner>(1 / t.A, new Inner()) })
        {
            Inner.All.Clear();
            var item = new Item { A = 1 };
            using (var made = Shown([item], way))
            {
                var before = made[0];
                item.A = 0;
                Assert.IsNull(made[0], $"{way}");
                item.A = 1;
                Assert.AreEqual(before, made[0], $"{way}");
                Assert.AreEqual((1, 0), (Inner.All.Count, Inner.All[0].TimesDisposed), $"{way}");
            }
            Assert.AreEqual(1, Inner.All[0].TimesDisposed, $"{way}");
        }
    }

    [TestMethod]
    public void WhatStandsInTwoPlacesIsDisposedOfAsItLeavesEach()
    {
        leases.Clear();
        var item = new Item { A = 1, B = 1 };
        using (var pairs = Shown([item], t => new KeyValuePair<Inner, Inner>(Lease(t.A), Lease(t.B))))
        {
            item.A = 2;
            Assert.AreEqual((new KeyValuePair<Inner, Inner>(leases[2], leases[1]), 1), (pairs[0], leases[1].TimesDisposed));
            item.B = 2;
            Assert.AreEqual((2, 0), (leases[1].TimesDisposed, leases[2].TimesDisposed));
        }
        Assert.AreEqual((2, 2), (leases[1].TimesDisposed, leases[2].TimesDisposed));
        Inner.All.Clear();
        Shown([item], t => HandedBack(new Inner(), t.A)).Dispose();
        Assert.AreEqual(2, Inner.All.Single().TimesDisposed);
    }

    [NotByTheGraph("The graph doesn't read again because a reading changed what had been read")]
    [TestMethod]
    public void AReadingAnswersItselfNotWithoutEnd()
    {
        ObservableCollection<int> rows = [];
        foreach (var way in new Expression<Func<Item, object?>>[] { t => AddedTo(CopyOf(t.Rows)), t => AddedTo(t.Rows), t => ViewAddingTo(CopyOf(t.Rows)), t => ToldTwice(CopyOf(t.Rows)), t => ToldTwice(CopyOf(rows)), t => AddedTo(rows) })
        {
            asked = 0;
            rows = [1];
            var item = new Item();
            using var added = Shown([item], way);
            Assert.AreEqual((most, true), (asked, added[0] is not null), $"{way}");
            ($"{way}".Contains(nameof(Item.Rows)) ? item.Rows : rows).Add(2);
            Assert.AreEqual(most * 2, asked, $"{way}");
        }
    }

    [NotByTheGraph("The graph doesn't read again because a reading changed what had been read")]
    [TestMethod]
    public void NorDoesOneWhichSetsAPropertyItReads()
    {
        foreach (var way in new Expression<Func<Item, object?>>[] { t => CountedUp(t) + t.A, t => CountedUp(t.Same) + t.Same.A })
        {
            asked = 0;
            var item = new Item();
            using var counted = Shown([item], way);
            Assert.AreEqual((most, most * 2), (asked, counted[0]), $"{way}");
            item.A = 7;
            Assert.AreEqual((most * 2, (most + 7) * 2), (asked, counted[0]), $"{way}");
            (asked, var same) = (0, new Item());
            using var twice = new CollectionObserver().ObserveReadOnlyList<Item>([same, same]).ObserveSelect(way);
            Assert.AreEqual(most * 2, asked, $"{way}");
        }
    }

    /// <summary>
    /// What a marked method yields may be of another type each time, also one which has an equality of its own
    /// </summary>
    [TestMethod]
    public void WhatAMarkedMethodYieldsMayBeOfAnotherType()
    {
        var item = new Item();
        using var shown = Shown([item], t => KeyOrRows(t.A));
        Assert.IsInstanceOfType<int[]>(shown[0]);
        item.A = 1;
        Assert.IsInstanceOfType<Key>(shown[0]);
        item.A = 0;
        Assert.IsInstanceOfType<int[]>(shown[0]);
    }

    [return: DisposeWhenDiscarded]
    static object KeyOrRows(int number) =>
        number == 0 ? Array.Empty<int>() : new Key(number);

    [TestMethod]
    public void AGroupingHoldsItsKey()
    {
        foreach (var query in new Func<IObservableCollectionQuery<Item>, (IDisposable Query, Func<IEnumerable<Key>> Keys)>[]
        {
            all => KeysOf(all.ObserveGroupBy(t => new Key(t.A))),
            all => KeysOf(all.ObserveToLookup(t => new Key(t.A))),
            all => KeysOf(all.ObserveGroupBy(GivenAsAnArgument(t => new Key(t.A)))),
            all => Between(all.ObserveSelect(t => new Key(t.A)), keys => keys.ObserveDistinct() is var query ? (query, () => query) : default)
        })
        {
            Key.All.Clear();
            var items = new ObservableCollection<Item> { new(), new(), new() };
            var (first, second) = (items[0], items[1]);
            var (keyed, keysNow) = query(Patient().ObserveReadOnlyList(items));
            using (keyed)
            {
                void isRight(params int[] numbers)
                {
                    var keys = keysNow().ToArray();
                    Assert.IsTrue(keys.All(key => key.TimesDisposed == 0));
                    CollectionAssert.AreEquivalent(numbers, Array.ConvertAll(keys, key => key.Number));
                }
                isRight(0);
                items.RemoveAt(0);
                isRight(0);
                second.A = 1;
                isRight(0, 1);
                items.Add(first);
                items.Move(2, 0);
                second.A = 0;
                isRight(0);
            }
            Assert.IsTrue(Key.All.All(key => key.TimesDisposed == 1));
        }
    }

    [TestMethod]
    public void ButNotAKeyWhichItWasAskedFor()
    {
        Key.All.Clear();
        var item = new Item { A = 1 };
        var asked = new Key(0);
        using (var lookup = Patient().ObserveReadOnlyList<Item>([item]).ObserveToLookup(t => new Key(t.A)))
        {
            var grouping = lookup[asked];
            item.A = 0;
            Assert.AreEqual((1, asked), (grouping.Count, grouping.Key));
        }
        CollectionAssert.AreEqual(new[] { 0, 1, 1 }, Key.All.Select(key => key.TimesDisposed).ToArray());
    }

    [NotByTheGraph("The graph doesn't read again because a reading changed what had been read")]
    [TestMethod]
    public void AndIsRightIfItEndsByItself()
    {
        asked = 0;
        using var loaded = Shown([new Item()], t => t.Rows.Count + LoadedBy(t.Rows, 5) - LoadedBy(t.Rows, 5));
        Assert.AreEqual(5, loaded[0]);
    }

    [TestMethod]
    public void AndTellsAllOthersOfWhatTheyRead()
    {
        var rows = new ObservableCollection<int> { 1 };
        var (one, other) = (new Item(), new Item());
        using var counts = Shown([other, one], t => t.A + rows.Count + AddedForBoth(t, other, rows));
        Assert.AreEqual((2, 3), (counts[0], counts[1]));
    }

    [NotByTheGraph("The graph doesn't read again because a reading changed what had been read")]
    [TestMethod]
    public void AndDoesSoAsOftenAsItIsToldToAnew()
    {
        var item = new Item();
        using var climbed = Shown([item], t => Climbed(t) + t.B);
        Assert.AreEqual(4, climbed[0]);
        foreach (var from in new[] { 1, 0, 3, 2 })
        {
            item.B = from;
            Assert.AreEqual(4, climbed[0]);
        }
    }

    [TestMethod]
    public void AndComesToAnEndWhereTwoAnswerEachOther()
    {
        asked = 0;
        var (one, other) = (new Item(), new Item());
        (one.Other, other.Other) = (other, one);
        using var pushed = Shown([one, other], t => CountedUp(t.Other!) + t.A);
        Assert.IsTrue(asked <= most * 2, $"asked {asked} times");
    }

    [NotByTheGraph("The graph doesn't read again because a reading changed what had been read")]
    [TestMethod]
    public void AndIsRightHoweverManyFollowOneAnother()
    {
        var items = Enumerable.Range(0, 30).Select(_ => new Item()).ToArray();
        for (var i = 1; i < items.Length; ++i)
            items[i].Other = items[i - 1];
        using var last = Shown(items, t => HandedOver(t) + t.A);
        items[^1].A = 1;
        Assert.IsTrue(last.All(shown => shown is 1));
    }

    [TestMethod]
    public void AndEachChangeFromElsewhereBeginsAnew()
    {
        var (list, dictionary, later) = (new ObservableCollection<int>(), new ObservableDictionary<int, int>(), new Later());
        var observer = Patient();
        using var ofList = observer.ObserveReadOnlyList(list);
        using var ofDictionary = observer.ObserveReadOnlyDictionary(dictionary);
        using var copy = ofList.ObserveUsingSynchronizationContextEventually(later);
        void addElsewhere(int number)
        {
            var thread = new Thread(() => list.Add(number));
            thread.Start();
            thread.Join();
            later.Run();
        }
        foreach (var (way, add) in new (Expression<Func<Item, object?>>, Action<int>)[] { (t => t.A + Matched(t, ofList.Count), list.Add), (t => t.A + Matched(t, ofDictionary.Count), number => dictionary.Add(number, 0)), (t => t.A + Matched(t, copy.Count), addElsewhere) })
        {
            using var matched = Shown([new Item()], way);
            var before = (int)matched[0]!;
            for (var i = 1; i <= 20; ++i)
            {
                add(i);
                Assert.AreEqual(before + i, matched[0], $"{way}");
            }
            later.Run();
        }
    }

    [NotByTheGraph("The graph doesn't read again because a reading changed what had been read")]
    [TestMethod]
    public void AndAnotherQueryWhichIsReadMeanwhileEndsNoChainAndBeginsNone()
    {
        asked = 0;
        var item = new Item();
        using var ofB = Shown([item], t => t.B);
        using var counted = Shown([item], t => BothCountedUp(t) + t.A);
        Assert.AreEqual((most, most), (asked, ofB[0]));
    }

    [NotByTheGraph("The graph doesn't read again because a reading changed what had been read")]
    [TestMethod]
    public void AndWhoeverChangesNothingIsRightInTheEnd()
    {
        asked = 0;
        var rows = new ObservableCollection<int>();
        var (one, other) = (new Item { A = 1 }, new Item());
        using var counts = Shown([other, one], t => t.A == 1 ? AddedTo(rows) : rows.Count);
        using var ofOther = Shown([other], t => rows.Count);
        Assert.AreEqual((most, most, most), (asked, counts[0], ofOther[0]));
        asked = 0;
        other = new();
        one = new() { Other = other };
        using var ofProperty = Shown([other, one], t => t.Other != null ? CountedUp(t.Other) + t.Other.A : t.A);
        Assert.AreEqual((most, most), (asked, ofProperty[0]));
    }

    [TestMethod]
    [DataRow(false, 40)]
    [DataRow(false, most + 1000)]
    [DataRow(true, 40)]
    public void ButWhatSettlesIsNotEndedHoweverManyCallForIt(bool isOneAfterAnother, int many)
    {
        var first = new Item { A = 1 };
        var workers = Enumerable.Range(0, many).Select(_ => new Item()).ToArray();
        if (isOneAfterAnother)
            for (var i = 1; i < workers.Length; ++i)
                workers[i].Other = workers[i - 1];
        var total = new Item();
        var observer = Patient();
        var of = observer.ObserveReadOnlyList<Item>(new ObservableCollection<Item>(workers));
        using var working = of.ObserveSelect(t => Matched(t, t.Other == null ? first.A : t.Other.A));
        using var sum = of.ObserveSum(t => t.A);
        var end = new Item();
        using var passedOn = Shown([total], t => Matched(t, sum.Evaluation.Result));
        using var passedOnAgain = Shown([end], t => Matched(t, total.A));
        using var shown = Shown([end], t => t.A);
        Assert.AreEqual(many, shown[0]);
        first.A = 2;
        Assert.AreEqual(many * 2, shown[0]);
    }

    [TestMethod]
    public void AKeyHoldsWhatItContains()
    {
        var (one, other) = (new Item { A = 1 }, new Item { A = 1 });
        var rows = new ObservableCollection<Item> { one, other };
        var made = new List<Leased>();
        using (var groups = Patient().ObserveReadOnlyList<Item>(rows).ObserveGroupBy(t => new KeyWith(t.A, MadeInto(made))))
        {
            var held = groups[0].Key.Held;
            rows.RemoveAt(0);
            Assert.AreEqual((0, true), (groups[0].Key.Held.TimesDisposed, ReferenceEquals(held, groups[0].Key.Held)));
        }
        Assert.IsTrue(made.TrueForAll(one => one.TimesDisposed == 1));
    }

    [TestMethod]
    public void AndWhatItsReadingNoLongerMakes()
    {
        var item = new Item { A = 2 };
        var made = new List<Leased>();
        var items = new ObservableCollection<Item> { item };
        using var groups = Patient().ObserveReadOnlyList<Item>(items).ObserveGroupBy(t => t.A > 1 ? new KeyWith(t.A, MadeInto(made)) : new KeyWith(t.A, null!));
        Assert.AreEqual(0, made[0].TimesDisposed);
        item.A = 1;
        Assert.AreEqual((1, 1, 0), (groups[0].Key.Number, made.Count, made[0].TimesDisposed));
        items.Clear();
        Assert.AreEqual((1, 1), (made.Count, made[0].TimesDisposed));
    }

    internal sealed class Leased :
        IDisposable
    {
        internal int TimesDisposed { get; private set; }

        public void Dispose() =>
            ++TimesDisposed;
    }

    internal sealed class KeyWith(int number, Leased held) :
        IEquatable<KeyWith>
    {
        internal Leased Held => held;

        internal int Number => number;

        public bool Equals(KeyWith? other) =>
            other?.Number == number;

        public override bool Equals(object? obj) =>
            Equals(obj as KeyWith);

        public override int GetHashCode() =>
            number;
    }

    [return: DisposeWhenDiscarded]
    static Leased MadeInto(List<Leased> made)
    {
        var one = new Leased();
        made.Add(one);
        return one;
    }

    [TestMethod]
    public void AThrowLetsNoQueryGoWhichIsForAll()
    {
        var rows = new ObservableCollection<int> { 1 };
        var (item, number) = (new Item(), new Item { A = 1 });
        using var all = Patient().ObserveReadOnlyList(rows);
        Expression<Func<Item, object?>> way = t => new KeyValuePair<int, object>(1 / number.A, all.ObserveWhere(row => row > 0));
        using var shown = Shown([item], way);
        using var alone = new ExpressionObserver().Observe(way, item);
        var before = (shown[0], alone.Evaluation.Result);
        number.A = 0;
        Assert.AreEqual((null, true), (shown[0], alone.Evaluation.Fault is not null));
        number.A = 1;
        Assert.AreEqual(before, (shown[0], alone.Evaluation.Result));
    }

    [TestMethod]
    public void AndShowsWhatItChanged()
    {
        using var loaded = Shown([new Item()], t => t.Rows[0] + LoadedInto(t.Rows));
        Assert.AreEqual(8, loaded[0]);
    }

    [TestMethod]
    public void AnIndexerMayBeAnnouncedWithoutTheContents()
    {
        var item = new Item();
        using var texts = Shown([item], t => t.Texts["key"]);
        using var ofMarked = Shown([item], t => t.Texts[1]);
        using var ofItself = Shown([item.Texts], t => t["key"]);
        foreach (var name in new[] { "Item[]", null })
        {
            var before = ofMarked[0];
            item.Texts.Translate($"to {name}", name);
            Assert.AreEqual(($"key to {name}", $"key to {name}", false, 1), (texts[0], ofItself[0], ReferenceEquals(before, ofMarked[0]), ((Inner)before!).TimesDisposed));
        }
    }

    [NotByTheGraph("The graph reads as often as it needs to, which is not as often")]
    [TestMethod]
    public void AndWhatDotNetAnnouncesTwiceIsReadOnce()
    {
        var (item, told) = (new Item(), 0);
        using var firsts = Shown([item], t => CountOf(t.Rows[0]));
        using var ofItself = Shown([item.Rows], t => CountOf(t[0]));
        asked = 0;
        item.Rows[0] = 5;
        Assert.AreEqual(2, asked);
        using var ofOther = Shown([item], t => CountOf(t.Derived[0]) + t.Derived[0]);
        ofOther.CollectionChanged += (_, _) => ++told;
        asked = 0;
        item.Derived[0] = 5;
        Assert.AreEqual((2, 1, 4), (asked, told, ofOther[0]));
    }

    class Box(int number)
    {
        public int Number { get; } = number;
    }

    class Derived :
        ObservableCollection<int>
    {
    }

    sealed class Inner :
        IDisposable
    {
        internal Inner() =>
            All.Add(this);

        internal static List<Inner> All { get; } = [];
        internal int TimesDisposed { get; private set; }

        public void Dispose() =>
            ++TimesDisposed;
    }

    sealed class Item :
        INotifyPropertyChanged
    {
        public int A
        {
            get;
            set
            {
                field = value;
                if (!isQuiet)
                    PropertyChanged?.Invoke(this, new(nameof(A)));
            }
        }

        public IObservableCollectionQuery<int>? Active { get; set; }

        public int B
        {
            get;
            set
            {
                field = value;
                if (!isQuiet)
                    PropertyChanged?.Invoke(this, new(nameof(B)));
            }
        }

        public Derived Derived { get; } = [1];
        public Item? Other { get; set; }
        public ObservableCollection<int> Rows { get; } = [1];

        public Item Same =>
            this;

        public Texts Texts { get; } = [];

        public event PropertyChangedEventHandler? PropertyChanged;

        internal void Swap()
        {
            (isQuiet, var (a, b)) = (true, (A, B));
            (A, B, isQuiet) = (b, a, false);
            PropertyChanged?.Invoke(this, new(null));
        }

        bool isQuiet;
    }

    sealed class Holder(Key key)
    {
        public Key Key { get; } = key;
    }

    /// <summary>
    /// Can't be compared any more once it was disposed of
    /// </summary>
    sealed class Key :
        IDisposable
    {
        public Key(int number)
        {
            Number = number;
            All.Add(this);
        }

        internal static List<Key> All { get; } = [];
        internal int Number { get; }
        internal int TimesDisposed { get; private set; }

        public void Dispose() =>
            ++TimesDisposed;

        public override bool Equals(object? obj) =>
            obj is Key key && Living.Number == key.Living.Number;

        public override int GetHashCode() =>
            Living.Number;

        Key Living =>
            TimesDisposed > 0 ? throw new ObjectDisposedException(nameof(Key)) : this;
    }

    sealed class Options
    {
        public int A { get; set; }
    }

    sealed class Outer :
        IDisposable
    {
        public Outer(Inner inner, int number)
        {
            Inner = inner;
            Share = 1 / number;
        }

        public Inner Inner { get; }
        public int Share { get; }

        public void Dispose()
        {
        }
    }

    sealed class Texts :
        List<int>,
        INotifyCollectionChanged,
        INotifyPropertyChanged
    {
        string language = "";

        public string this[string key] =>
            $"{key} {language}";

        public new object this[int index]
        {
            [return: DisposeWhenDiscarded]
            get => new Inner();
        }

        public event NotifyCollectionChangedEventHandler? CollectionChanged
        {
            add { }
            remove { }
        }

        public event PropertyChangedEventHandler? PropertyChanged;

        internal void Translate(string to, string? name)
        {
            language = to;
            PropertyChanged?.Invoke(this, new(name));
        }
    }

    sealed class View(object? of) :
        IDisposable
    {
        public object? Of { get; } = of;

        public void Dispose()
        {
        }
    }
}
