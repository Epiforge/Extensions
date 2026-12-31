namespace Epiforge.Extensions.Expressions.Tests;

/// <summary>
/// Where something equal comes from another place or element, what is shown is still there, and it is told if it is another
/// </summary>
[TestClass]
public class WhatIsShownIsStillThere
{
    static IEnumerable<object[]> Ways()
    {
        static object[] way(string name, Func<Stand, IDisposable> ask, Func<object, IEnumerable<Tag?>> shown) =>
            [name, ask, shown];
        static object[] value<T>(string name, Func<Stand, IObservableScalarQuery<T>> ask, Func<T, Tag?> tag) =>
            way(name, ask, one => [tag(((IObservableScalarQuery<T>)one).Evaluation.Result!)]);
        static object[] list<T>(string name, Func<Stand, IObservableCollectionQuery<T>> ask, Func<T, Tag?> tag) =>
            way(name, ask, all => ((IEnumerable<T>)all).Select(tag));
        yield return value("the first", stand => stand.Tags.ObserveFirst(), tag => tag);
        yield return value("one at a place", stand => stand.Tags.ObserveElementAt(0), tag => tag);
        yield return value("the greatest", stand => stand.All.ObserveMax(one => new Tag(one.Minutes)), tag => tag);
        yield return value("the greatest of those below", stand => stand.Tags.ObserveMax(), tag => tag);
        yield return value("the first behind a condition", stand => stand.Tags.ObserveWhere(tag => tag.Number > 0).ObserveFirst(), tag => tag);
        yield return value("the first behind others", stand => stand.Observer.ObserveEnumerable(Array.Empty<Tag>()).ObserveConcat(stand.Tags).ObserveFirst(), tag => tag);
        yield return value("the first of a grouping", stand => stand.Tags.ObserveGroupBy(tag => tag.Number)[0].ObserveFirst(), tag => tag);
        yield return value("the first in something", stand => stand.All.ObserveSelect(one => new { Held = new Tag(one.Minutes) }).ObserveFirst(), one => one.Held);
        yield return value("the first in a structure", stand => stand.All.ObserveSelect(one => new KeyValuePair<int, Tag>(1, new Tag(one.Minutes))).ObserveFirst(), pair => pair.Value);
        yield return value("the first of a copy", stand => stand.Tags.ObserveUsingSynchronizationContextEventually(new AtOnce()).ObserveFirst(), tag => tag);
        yield return value("the greatest of a copy of a copy", stand => stand.Tags.ObserveUsingSynchronizationContextEventually(new AtOnce()).ObserveUsingSynchronizationContextEventually(new AtOnce()).ObserveMax(), tag => tag);
        yield return value("the first of a query which another observer took for a list", stand => new CollectionObserver().ObserveReadOnlyList<Tag>(stand.Tags).ObserveFirst(), tag => tag);
        yield return value("the first of a query which another observer took for a sequence", stand => new CollectionObserver().ObserveEnumerable<Tag>(stand.Tags).ObserveFirst(), tag => tag);
        yield return value("the first of a query taken for a list of objects", stand => stand.Observer.ObserveReadOnlyList<object>(stand.Tags).ObserveFirst(), tag => (Tag?)tag);
        yield return value("the first of a dictionary taken for a sequence", stand => stand.Observer.ObserveEnumerable<KeyValuePair<int, Tag>>(stand.All.ObserveToDictionary(one => stand.Runners.IndexOf(one), one => new Tag(one.Minutes))).ObserveFirst(), pair => pair.Value);
        yield return value("one at a key of a lookup taken for a dictionary", stand => stand.Observer.ObserveReadOnlyDictionary<int, IObservableGrouping<int, Tag>>(stand.Tags.ObserveToLookup(tag => 1)).ObserveValueFor(1).ObserveTransform(grouping => grouping!.First()), tag => tag);
        yield return value("the first of queries which look like lists", stand => stand.Shelves.ObserveSelectMany(shelf => shelf.List).ObserveFirst(), tag => tag);
        yield return value("the greatest of queries which look like sequences", stand => stand.Shelves.ObserveSelectMany(shelf => shelf.Those).ObserveMax(), tag => tag);
        yield return value("the first of a copy of queries which look like lists", stand => stand.Shelves.ObserveSelectMany(shelf => shelf.List).ObserveUsingSynchronizationContextEventually(new AtOnce()).ObserveFirst(), tag => tag);
        yield return value("one at a key of a copy", stand => stand.All.ObserveToDictionary(one => stand.Runners.IndexOf(one), one => new Tag(one.Minutes)).ObserveUsingSynchronizationContextEventually(new AtOnce()).ObserveValueForOrDefault(0), tag => tag);
        yield return value("transformed", stand => stand.Tags.ObserveFirst().ObserveTransform(tag => tag), tag => tag);
        yield return list("read in a lambda", stand => stand.Alone.ObserveSelect(_ => stand.Tags.ObserveFirst().Evaluation.Result), tag => tag);
        yield return list("read at a place in a lambda", stand => stand.Alone.ObserveSelect(at => stand.Tags[at]), tag => tag);
        yield return list("read in a lambda which captured it", stand =>
        {
            var first = stand.Tags.ObserveFirst();
            return stand.Alone.ObserveSelect(_ => first.Evaluation.Result);
        }, tag => tag);
        yield return list("read of an expression in a lambda", stand =>
        {
            var tag = new ExpressionObserver().Observe(one => one.Friend == null ? One(one.Minutes) : Other(one.Minutes), stand.Runners[0]);
            return stand.Alone.ObserveSelect(_ => tag.Evaluation.Result);
        }, tag => tag);
        yield return list("given to a constructor in a lambda", stand => stand.Alone.ObserveSelect(_ => new Frame(stand.Tags.ObserveFirst().Evaluation.Result, 0)), frame => frame.Tag);
        yield return list("from another place", stand => stand.All.ObserveSelect(one => one.Friend == null ? One(one.Minutes) : Other(one.Minutes)), tag => tag);
        yield return list("from another place, for a constructor", stand => stand.All.ObserveSelect(one => new Frame(one.Friend == null ? One(one.Minutes) : Other(one.Minutes), 0)), frame => frame.Tag);
        yield return list("from another place, in a structure for a constructor", stand => stand.All.ObserveSelect(one => new Frame(new KeyValuePair<int, Tag?>(0, one.Friend == null ? One(one.Minutes) : Other(one.Minutes)))), frame => frame.Tag);
        yield return list("from another place, by a lambda which is invoked", stand =>
        {
            Expression<Func<Runner, Tag>> tag = one => one.Friend == null ? One(one.Minutes) : Other(one.Minutes);
            Expression<Func<Tag, Frame>> frame = one => new Frame(one, 0);
            return stand.All.ObserveSelect(Expression.Lambda<Func<Runner, Frame>>(Expression.Invoke(frame, tag.Body), tag.Parameters));
        }, frame => frame.Tag);
        yield return list("from another place, for a query of a lambda which is invoked", stand =>
        {
            Expression<Func<Runner, Tag>> tag = one => one.Friend == null ? One(one.Minutes) : Other(one.Minutes);
            Expression<Func<Tag, IEnumerable<Frame>>> frames = one => stand.Alone.ObserveSelect(_ => new Frame(one, 0));
            return stand.All.ObserveSelectMany(Expression.Lambda<Func<Runner, IEnumerable<Frame>>>(Expression.Invoke(frames, tag.Body), tag.Parameters));
        }, frame => frame.Tag);
        yield return list("in an array from another place", stand => stand.All.ObserveSelectMany(one => one.Friend == null ? new[] { One(one.Minutes) } : new[] { Other(one.Minutes), Other(9) }), tag => tag);
        yield return list("in a query from another place", stand => stand.All.ObserveSelectMany(one => one.Friend == null ? stand.Alone.ObserveSelect(_ => One(one.Minutes)) : stand.Alone.ObserveSelect(_ => Other(one.Minutes))), tag => tag);
        yield return value("the first in a private field of a base class", stand => stand.All.ObserveSelect(one => new Heir(1, new Tag(one.Minutes))).ObserveFirst(), heir => heir.Inherited);
        yield return value("the first made for a list which one of our queries is over", stand => stand.All.ObserveSelectMany(one => stand.Observer.ObserveReadOnlyList<Tag>(new[] { new Tag(one.Minutes) })).ObserveFirst(), tag => tag);
        yield return value("the first given on to one of our queries", stand => stand.Tags.ObserveSelectMany(tag => stand.Observer.ObserveReadOnlyList<Tag>(new[] { tag })).ObserveFirst(), tag => tag);
        yield return value("the first made for one of our queries to append", stand => stand.All.ObserveSelectMany(one => stand.None.ObserveAppend(new Tag(one.Minutes))).ObserveFirst(), tag => tag);
        yield return value("the first structure which is to be disposed of", stand => stand.All.ObserveSelect(one => new Seal(one.Minutes)).ObserveFirst(), seal => seal.Held);
        yield return value("the first such structure, or nothing", stand => stand.All.ObserveSelect(one => (Seal?)new Seal(one.Minutes)).ObserveFirst(), seal => seal!.Value.Held);
        yield return value("the first structure with such a structure", stand => stand.All.ObserveSelect(one => new KeyValuePair<int, Seal>(1, new Seal(one.Minutes))).ObserveFirst(), pair => pair.Value.Held);
        yield return value("the first with such a structure in it", stand => stand.All.ObserveSelect(one => new { Seal = new Seal(one.Minutes) }).ObserveFirst(), one => one.Seal.Held);
        yield return list("such a structure from another place", stand => stand.All.ObserveSelect(one => one.Friend == null ? new Seal(one.Minutes) : new Seal(4)), seal => seal.Held);
        yield return list("in a query for all", stand => stand.Alone.ObserveSelectMany(_ => stand.Tags), tag => tag);
        yield return list("in a query of an element", stand =>
        {
            var (some, others) = (new Shelf(stand.Tags), new Shelf(stand.All.ObserveSelect(one => new Tag(one.Minutes))));
            stand.Leaving = () => some.Tags.Dispose();
            return stand.All.ObserveSelectMany(one => (one.Friend == null ? some : others).Those);
        }, tag => tag);
    }

    [TestMethod]
    [DynamicData(nameof(Ways))]
    public void WhateverChanges(string name, Delegate ask, Delegate shown)
    {
        foreach (var change in new[] { "one leaves", "all are others", "friends" })
        {
            Tag.All.Clear();
            var stand = new Stand();
            var query = ((Func<Stand, IDisposable>)ask)(stand);
            Tag?[] now() =>
                [.. ((Func<object, IEnumerable<Tag?>>)shown)(query)];
            var told = 0;
            ((INotifyPropertyChanged)query).PropertyChanged += (_, _) => ++told;
            if (query is INotifyCollectionChanged list)
                list.CollectionChanged += (_, _) => ++told;
            void check(string what, Action make)
            {
                (var before, told) = (now(), 0);
                make();
                var after = now();
                Assert.IsFalse(after.Any(tag => tag is null || tag.TimesDisposed > 0), $"{name}: {what} leaves what is gone");
                Assert.IsTrue(told > 0 || Enumerable.SequenceEqual(before, after, ReferenceEqualityComparer.Instance), $"{name}: {what} isn't told");
            }
            if (change == "one leaves")
                check(change, () => stand.Runners.RemoveAt(0));
            else if (change == "all are others")
                check(change, () => stand.Runners.Reset([new("three", 4), new("four", 4)]));
            else
            {
                check("a friend", () => stand.Runners[0].Friend = new("friend", 1));
                stand.Leaving?.Invoke();
                check("nothing", () => { });
                check("no friend", () => stand.Runners[1].Friend = new("friend", 1));
            }
        }
    }

    [TestMethod]
    public void AndNothingIsToldOfWhatIsEqualAndNobodysToEnd()
    {
        var stand = new Stand();
        var told = 0;
        void count(INotifyPropertyChanged query) =>
            query.PropertyChanged += (_, _) => ++told;
        count(stand.Tags.ObserveSelect(tag => tag.Number).ObserveFirst());
        count(stand.Tags.ObserveSelect(tag => $"{tag.Number}").ObserveFirst());
        count(stand.Tags.ObserveSelect(tag => $"{tag.Number}").ObserveUsingSynchronizationContextEventually(new AtOnce()).ObserveFirst());
        if (RuntimeFeature.IsDynamicCodeSupported)
        {
            count(stand.Tags.ObserveSelect(tag => new KeyValuePair<int, string>(1, $"{tag.Number}")).ObserveFirst());
            count(stand.Tags.ObserveSelect(tag => new { tag.Number, Text = $"{tag.Number}" }).ObserveFirst());
        }
        stand.Runners.RemoveAt(0);
        Assert.AreEqual(0, told);
    }

    [TestMethod]
    public void AnEqualRecordFromAnotherPlaceIsToldOnce()
    {
        var stand = new Stand();
        var notes = stand.All.ObserveSelect(one => new Note($"{one.Minutes}"));
        var first = notes.ObserveFirst();
        var told = 0;
        first.PropertyChanged += (_, e) => told += e.PropertyName == nameof(first.Evaluation) ? 1 : 0;
        stand.Runners.Add(new("behind", 4));
        Assert.AreEqual(0, told);
        stand.Runners.RemoveAt(0);
        Assert.AreEqual(1, told);
        Assert.AreSame(notes[0], first.Evaluation.Result);
    }

    [TestMethod]
    public void NorOfAStructureWhichHoldsTheSame()
    {
        var stand = new Stand();
        var told = new Dictionary<string, int>();
        void count(string name, INotifyPropertyChanged query)
        {
            void tell() =>
                told[name] = told.GetValueOrDefault(name) + 1;
            if (query is INotifyCollectionChanged list)
                list.CollectionChanged += (_, _) => tell();
            else
                query.PropertyChanged += (_, _) => tell();
        }
        count("a dictionary", stand.All.ObserveToDictionary(one => one.Name, one => new Tag(one.Minutes / 2)));
        count("a pair", stand.All.ObserveSelect(one => new KeyValuePair<int, Tag>(one.Minutes / 2, new Tag(one.Minutes / 2))));
        count("a tuple", stand.All.ObserveSelect(one => ValueTuple.Create(one.Minutes / 2, one, new Tag(one.Minutes / 2))));
        count("an anonymous one", stand.All.ObserveSelect(one => new { Half = one.Minutes / 2, Tag = new Tag(one.Minutes / 2) }));
        count("no structure", stand.All.ObserveSelect(one => one.Minutes > 9 ? (Seal?)new Seal(4) : null));
        count("a number as an object", stand.All.ObserveSelect(one => one.Friend == null ? (object)(new Tag(one.Minutes / 2).Number + 1) : new Tag(one.Minutes / 2)));
        count("a pair as an object", stand.All.ObserveSelect(one => (object)new KeyValuePair<int, Tag>(one.Minutes / 2, new Tag(one.Minutes / 2))));
        count("one made from a pair", stand.All.ObserveSelect(one => new Frame(new KeyValuePair<int, Tag?>(one.Minutes / 2, new Tag(one.Minutes / 2)))));
        stand.Runners[0].Minutes = 5;
        Assert.AreEqual(RuntimeFeature.IsDynamicCodeSupported ? "" : "an anonymous one", string.Join(", ", told.Keys));
        stand.Runners[0].Minutes = 6;
        Assert.AreEqual(7, told.Count);
    }

    [TestMethod]
    public void ItsOwnEqualityHasTheFirstWordAboutAStructure()
    {
        var stand = new Stand();
        var (toldOfNumber, toldOfTag) = (0, 0);
        var numbers = stand.All.ObserveSelect(one => new Sign(one.Minutes, new Tag(4)));
        var tags = stand.All.ObserveSelect(one => new Sign(4, new Tag(one.Minutes)));
        numbers.CollectionChanged += (_, _) => ++toldOfNumber;
        tags.CollectionChanged += (_, _) => ++toldOfTag;
        stand.Runners[0].Minutes = 5;
        Assert.AreEqual(RuntimeFeature.IsDynamicCodeSupported ? 0 : 1, toldOfNumber);
        Assert.AreEqual(1, toldOfTag);
        Assert.AreEqual(0, tags[0].Tag.TimesDisposed);
    }

#if NET10_0_OR_GREATER
    [TestMethod]
    public void AnElementWhichGoesToAnotherGroupAllocatesLittle()
    {
        var runners = new ObservableCollection<Runner>(Enumerable.Range(0, 20).Select(i => new Runner($"{i}", i % 2)));
        var groups = new CollectionObserver().ObserveReadOnlyList<Runner>(runners).ObserveGroupBy(one => one.Minutes);
        void change(int times)
        {
            for (var i = 0; i < times; ++i)
                runners[10].Minutes ^= 1;
        }
        change(1000);
        var before = GC.GetAllocatedBytesForCurrentThread();
        change(1000);
        var bytes = GC.GetAllocatedBytesForCurrentThread() - before;
        if (RuntimeFeature.IsDynamicCodeSupported)
            Assert.IsLessThan(150_000, bytes);
        Assert.HasCount(10, groups[0]);
    }

    [TestMethod]
    public void AndToFindThatOutAllocatesNothing()
    {
        var runners = new ObservableCollection<Runner> { new("one", 4), new("two", 4) };
        var tags = new CollectionObserver().ObserveReadOnlyList<Runner>(runners).ObserveToDictionary(one => one.Name, one => new Tag(one.Minutes / 2));
        void change(int times)
        {
            for (var i = 0; i < times; ++i)
                runners[0].Minutes = 4 + i % 2;
        }
        change(1000);
        var before = GC.GetAllocatedBytesForCurrentThread();
        change(1000);
        var bytes = GC.GetAllocatedBytesForCurrentThread() - before;
        if (RuntimeFeature.IsDynamicCodeSupported)
            Assert.IsLessThan(100_000, bytes);
        Assert.HasCount(2, tags);
    }
#endif

    [TestMethod]
    public void ABareObjectIsOnlyItself()
    {
        var objects = new ObservableCollection<object> { new(), new() };
        var all = new CollectionObserver().ObserveReadOnlyList<object>(objects);
        var first = all.ObserveFirst();
        objects.RemoveAt(0);
        Assert.AreSame(objects[0], first.Evaluation.Result);
    }

#if NET8_0_OR_GREATER
    [TestMethod]
    public void WhatHoldsSeveralUnderOneFieldIsToldAnew()
    {
        var stand = new Stand();
        var rows = stand.All.ObserveSelect(one => new Holding(RowOf(new Tag(4), new Tag(one.Minutes))));
        stand.Runners[0].Minutes = 5;
        Assert.AreEqual(5, rows[0].Row[1].Number);
        Assert.AreEqual(0, rows[0].Row[1].TimesDisposed);
    }

    static TwoTags RowOf(Tag one, Tag other)
    {
        var row = new TwoTags();
        (row[0], row[1]) = (one, other);
        return row;
    }

    /// <summary>
    /// Leaves the comparison to what it holds
    /// </summary>
    readonly struct Holding(TwoTags row) :
        IEquatable<Holding>
    {
        internal TwoTags Row =>
            row;

        public bool Equals(Holding other) =>
            true;

        public override bool Equals(object? obj) =>
            obj is Holding;

        public override int GetHashCode() =>
            0;
    }

    [InlineArray(2)]
    struct TwoTags
    {
        Tag first;
    }
#endif

    [TestMethod]
    public void ATupleWhichIsDisposedOfItselfIsToldAnew()
    {
        var stand = new Stand();
        var first = stand.All.ObserveSelect(one => new SealedTuple(one.Minutes)).ObserveFirst();
        stand.Runners.RemoveAt(0);
        Assert.AreEqual(0, first.Evaluation.Result.Held.TimesDisposed);
    }

    /// <summary>
    /// A structure with places which is to be disposed of itself
    /// </summary>
    readonly struct SealedTuple(int number) :
        IDisposable,
        ITuple
    {
        readonly Seal seal = new(number);

        internal Tag Held =>
            seal.Held;

        public object? this[int index] =>
            seal.GetHashCode();

        public int Length =>
            1;

        public void Dispose() =>
            seal.Dispose();
    }

    [TestMethod]
    public void AnEqualityWhichThrowsLeavesNothingGoneInASequence()
    {
        var stand = new Stand();
        var all = stand.All.ObserveSelectMany(one => new[] { new Loud(new Tag(one.Minutes)) });
        stand.Runners[0].Minutes = 5;
        Assert.AreEqual(5, all[0].Held!.Number);
        Assert.AreEqual(0, all[0].Held!.TimesDisposed);
        Assert.IsNull(all.OperationFault);
        var plain = stand.All.ObserveSelectMany(one => new[] { new LoudNumber(one.Minutes) });
        stand.Runners[0].Minutes = 6;
        Assert.AreEqual(6, plain[0].Number);
    }

    readonly record struct Loud(Tag? Held)
    {
        public bool Equals(Loud other) =>
            throw new InvalidOperationException("loud");

        public override int GetHashCode() =>
            0;
    }

    readonly record struct LoudNumber(int Number)
    {
        public bool Equals(LoudNumber other) =>
            throw new InvalidOperationException("loud");

        public override int GetHashCode() =>
            0;
    }

    [TestMethod]
    public void AStructureAtAPlaceIsToldOnlyWhenAnotherElementComesThere()
    {
        var stand = new Stand();
        var byName = stand.All.ObserveToDictionary(one => one.Name, one => one);
        var (first, value) = (byName.ObserveFirst(), stand.All.ObserveToDictionary(one => one.Name, one => new KeyValuePair<int, Runner>(1, one)).ObserveValueFor(stand.Runners[0].Name));
        var told = 0;
        first.PropertyChanged += (_, _) => ++told;
        value.PropertyChanged += (_, _) => ++told;
        stand.Runners.Add(new("zebra", 4));
        Assert.AreEqual(0, told);
        stand.Runners.RemoveAt(0);
        Assert.AreNotEqual(0, told);
    }

    [TestMethod]
    public void NorOfWhatHasOnlyANumberOfAQueryOrOfWhatIsMade()
    {
        var stand = new Stand();
        var told = new Dictionary<string, int>();
        void count<T>(string name, IObservableCollectionQuery<T> query) =>
            query.CollectionChanged += (_, _) => told[name] = told.GetValueOrDefault(name) + 1;
        count("a query's count", stand.All.ObserveSelect(one => new Entry(one.Minutes / 2, stand.Tags.Count)));
        count("a condition on it", stand.All.ObserveSelect(one => new { Half = one.Minutes / 2, Many = stand.Tags.Count > 9 }));
        count("the number of something made", stand.All.ObserveSelect(one => new Entry(one.Minutes / 2, new Tag(one.Minutes / 2).Number)));
        count("a sum", stand.All.ObserveSelect(one => new Entry(one.Minutes / 2, stand.Alone.ObserveSum().Evaluation.Result)));
        stand.Runners[0].Minutes = 5;
        Assert.AreEqual("", string.Join(", ", told.Keys));
        var groups = stand.All.ObserveGroupBy(one => one.Minutes / 2);
        count("groups", groups.ObserveSelect(group => new { group.Key, Many = group.Count > 9 }));
        stand.Runners.Add(new("three", 4));
        Assert.IsFalse(told.ContainsKey("groups"));
    }

    [TestMethod]
    public void AnEqualOneInFrontIsToldAlthoughTheOtherIsStillThere()
    {
        var stand = new Stand();
        var first = stand.Tags.ObserveFirst();
        var before = first.Evaluation.Result;
        var told = 0;
        first.PropertyChanged += (_, _) => ++told;
        stand.Runners.Insert(0, new("front", 4));
        Assert.AreNotEqual(0, told);
        Assert.AreSame(stand.Tags[0], first.Evaluation.Result);
        Assert.AreNotSame(before, first.Evaluation.Result);
        Assert.AreEqual(0, before!.TimesDisposed);
    }

    [TestMethod]
    public void NorOfWhatIsTheSame()
    {
        var stand = new Stand();
        var told = 0;
        void count(INotifyPropertyChanged query) =>
            query.PropertyChanged += (_, _) => ++told;
        count(stand.Tags.ObserveFirst());
        count(stand.All.ObserveSelect(one => new KeyValuePair<int, Tag>(1, new Tag(one.Minutes))).ObserveFirst());
        stand.Runners.RemoveAt(1);
        Assert.AreEqual(0, told);
        var frames = stand.All.ObserveSelect(one => new Frame(new KeyValuePair<int, Tag?>(one.Minutes / 2, new Tag(one.Minutes / 2))));
        stand.Runners[0].Minutes = 5;
        Assert.IsFalse(frames[0].Tag!.TimesDisposed > 0);
    }

    [return: DisposeWhenDiscarded]
    static Tag One(int number) =>
        new(number);

    [return: DisposeWhenDiscarded]
    static Tag Other(int number) =>
        new(number);

    /// <summary>
    /// A structure of numbers alone which is to be disposed of itself, and stands for the thing it made
    /// </summary>
    readonly struct Seal :
        IDisposable
    {
        public Seal(int number)
        {
            this.number = number;
            place = Tag.All.Count;
            _ = new Tag(number);
        }

        readonly int number;
        readonly int place;

        public Tag Held =>
            Tag.All[place];

        public void Dispose() =>
            Held.Dispose();

        public override bool Equals(object? obj) =>
            obj is Seal other && other.number == number;

        public override int GetHashCode() =>
            number;
    }

    /// <summary>
    /// A structure which equals any other
    /// </summary>
    readonly struct Sign(int number, Tag tag) :
        IEquatable<Sign>
    {
        internal int Number =>
            number;

        internal Tag Tag =>
            tag;

        public bool Equals(Sign other) =>
            true;

        public override bool Equals(object? obj) =>
            obj is Sign;

        public override int GetHashCode() =>
            0;
    }

    sealed record Note(string Text);

    sealed record Entry(int Half, int Other);

    /// <summary>
    /// Takes what is posted at once
    /// </summary>
    sealed class AtOnce :
        SynchronizationContext
    {
        public override void Post(SendOrPostCallback d, object? state) =>
            d(state);
    }

    /// <summary>
    /// Something with properties which nobody can see are queries
    /// </summary>
    sealed class Shelf(IObservableCollectionQuery<Tag> tags)
    {
        internal IObservableCollectionQuery<Tag> Tags =>
            tags;

        public IReadOnlyList<Tag> List =>
            tags;

        public IEnumerable<Tag> Those =>
            tags;
    }

    sealed class Stand
    {
        internal Stand()
        {
            All = Observer.ObserveReadOnlyList(Runners);
            Alone = Observer.ObserveReadOnlyList<int>([0]);
            None = Observer.ObserveReadOnlyList<Tag>([]);
            Tags = All.ObserveSelect(one => new Tag(one.Minutes));
            Shelves = Observer.ObserveReadOnlyList<Shelf>([new(Tags)]);
        }

        internal IObservableCollectionQuery<Runner> All { get; }

        internal IObservableCollectionQuery<int> Alone { get; }

        internal Action? Leaving { get; set; }

        internal IObservableCollectionQuery<Tag> None { get; }

        internal CollectionObserver Observer { get; } = new();

        internal ObservableRangeCollection<Runner> Runners { get; } = [new("one", 4), new("two", 4)];

        internal IObservableCollectionQuery<Shelf> Shelves { get; }

        internal IObservableCollectionQuery<Tag> Tags { get; }
    }

    /// <summary>
    /// Something to be disposed of, which equals any other with its number
    /// </summary>
    sealed class Tag :
        IComparable<Tag>,
        IDisposable
    {
        internal Tag(int number)
        {
            Number = number;
            All.Add(this);
        }

        internal static List<Tag> All { get; } = [];

        internal int Number { get; }

        internal int TimesDisposed { get; private set; }

        public int CompareTo(Tag? other) =>
            Number.CompareTo(other?.Number);

        public void Dispose() =>
            ++TimesDisposed;

        public override bool Equals(object? obj) =>
            obj is Tag { Number: var number } && number == Number;

        public override int GetHashCode() =>
            Number;
    }

    abstract class Base(Tag held)
    {
        internal Tag Inherited =>
            held;

        public override bool Equals(object? obj) =>
            obj is Base other && other.Inherited.Equals(held);

        public override int GetHashCode() =>
            held.GetHashCode();
    }

    sealed class Heir(int number, Tag held) :
        Base(held)
    {
        readonly int number = number;

        public override string ToString() =>
            $"{number}";
    }

    sealed class Frame(Tag? tag, int width) :
        IDisposable
    {
        internal Frame(KeyValuePair<int, Tag?> pair) :
            this(pair.Value, pair.Key)
        {
        }

        internal Tag? Tag =>
            tag;

        internal int Width =>
            width;

        public void Dispose()
        {
        }
    }
}
