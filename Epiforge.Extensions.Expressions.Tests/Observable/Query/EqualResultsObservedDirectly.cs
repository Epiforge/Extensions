namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// A projection observing its elements itself, given a result equal to the one it holds, goes on holding that one and announces nothing, except where either could be disposed of or announces its own changes, itself or as a part of a tuple or a structure, in which case it announces the one given and holds it from then on
/// </summary>
[TestClass]
public class EqualResultsObservedDirectly
{
    /// <summary>
    /// A name equal to another by its text, which can neither be disposed of nor announce anything
    /// </summary>
    public class Name(string text)
    {
        public string Text { get; } = text;

        public override bool Equals(object? obj) =>
            obj is Name other && other.Text == Text;

        public override int GetHashCode() =>
            Text.GetHashCode(StringComparison.Ordinal);

        public override string ToString() =>
            Text;
    }

    /// <summary>
    /// A name the library makes and disposes of
    /// </summary>
    public sealed class Made(Item item, int way) :
        Name(item.Text),
        IDisposable
    {
        public Made(Item item) :
            this(item, 0)
        {
        }

        public int Disposals { get; private set; }

        public int Way { get; } = way;

        public void Dispose() =>
            ++Disposals;
    }

    /// <summary>
    /// A sequence the library makes and disposes of, which announces its changes, equal to another by its label
    /// </summary>
    public sealed class MadeLabeled(Item item, int way) :
        ObservableCollection<int>([way]),
        IDisposable
    {
        public int Disposals { get; private set; }

        public string Label { get; } = item.Text;

        public void Dispose() =>
            ++Disposals;

        public override bool Equals(object? obj) =>
            obj is MadeLabeled other && other.Label == Label;

        public override int GetHashCode() =>
            Label.GetHashCode(StringComparison.Ordinal);
    }

    /// <summary>
    /// A sequence which announces its changes, equal to another by its label
    /// </summary>
    public sealed class Labeled(string label, params int[] values) :
        ObservableCollection<int>(values)
    {
        public string Label { get; } = label;

        public override bool Equals(object? obj) =>
            obj is Labeled other && other.Label == Label;

        public override int GetHashCode() =>
            Label.GetHashCode(StringComparison.Ordinal);

        public override string ToString() =>
            Label;
    }

    /// <summary>
    /// A structure with parts of its own, the last of which can be another structure or nothing
    /// </summary>
    public readonly record struct Pair<T>(int Number, T Part);

    public sealed class Item(string text, Labeled numbers) :
        INotifyPropertyChanged
    {
        Labeled numbers = numbers;
        string text = text;

        public Labeled Numbers
        {
            get => numbers;
            set
            {
                numbers = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Numbers)));
            }
        }

        public string Text
        {
            get => text;
            set
            {
                text = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Text)));
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged;
    }

    static CollectionObserver Observer()
    {
        var options = new ExpressionObserverOptions { ObservesElementsDirectly = true };
        options.AddConstructedTypeDisposal(typeof(Made), typeof(Item));
        options.AddConstructedTypeDisposal(typeof(Made), typeof(Item), typeof(int));
        options.AddConstructedTypeDisposal(typeof(MadeLabeled), typeof(Item), typeof(int));
        return new(new ExpressionObserver(options));
    }

    static Item Of(string text) =>
        new(text, new Labeled(text, 1, 2));

    static List<string> Announcements<T>(IObservableCollectionQuery<T> query)
    {
        var announced = new List<string>();
        query.CollectionChanged += (_, e) => announced.Add($"{e.Action} {e.OldStartingIndex}: {string.Join(",", e.OldItems?.Cast<object?>() ?? [])} > {string.Join(",", e.NewItems?.Cast<object?>() ?? [])}");
        return announced;
    }

    static string Joined(IEnumerable<string> announced) =>
        string.Join("; ", announced);

    /// <summary>
    /// Gives the element at the second index an equal sequence, by another element in its place, alone or among others, or by its own change, yielding the sequence
    /// </summary>
    static Labeled Give(ObservableRangeCollection<Item> source, string how)
    {
        var given = new Labeled("b", 1, 2);
        switch (how)
        {
            case "replaced":
                source[1] = new("b", given);
                break;
            case "replaced among others":
                source.ReplaceRange(0, 3, [source[0], new("b", given), Of("x")]);
                break;
            default:
                source[1].Numbers = given;
                break;
        }
        return given;
    }

    static readonly string[] ways = ["replaced", "replaced among others", "changed itself"];

    static IEnumerable<object[]> Ways =>
        ways.Select(how => new object[] { how });

    static IEnumerable<object[]> Holders =>
        from how in ways from holder in new[] { "itself", "object", "tuple", "tuple of a class", "pair", "nested", "nullable" } select new object[] { how, holder };

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AProjectionOfWhatAnotherMadeNeverHoldsAValueTheOtherDisposedOf(bool amongOthers)
    {
        var source = new ObservableRangeCollection<Item>([Of("a"), Of("b"), Of("c")]);
        using var sourceQuery = Observer().ObserveReadOnlyList(source);
        using var made = sourceQuery.ObserveSelect(item => new Made(item));
        using var query = made.ObserveSelect(each => each);
        ElementObservation.AssertObserves(made, true);
        ElementObservation.AssertObserves(query, true);
        var before = made.ToArray();
        if (amongOthers)
            source.ReplaceRange(0, 3, [Of("a"), Of("b"), Of("x")]);
        else
            source[1] = Of("b");
        Assert.IsTrue(query.All(each => each.Disposals == 0), "the query holds a value disposed of");
        for (var i = 0; i < 3; ++i)
            Assert.AreSame(made[i], query[i]);
        Assert.IsTrue(before.All(each => each.Disposals == (made.Any(held => ReferenceEquals(held, each)) ? 0 : 1)), "a value let go of was not disposed of once");
    }

    [TestMethod]
    [DynamicData(nameof(Ways))]
    public void AFlatteningFollowsTheEqualSequenceGiven(string how)
    {
        var source = new ObservableRangeCollection<Item>([Of("a"), Of("b"), Of("c")]);
        using var sourceQuery = Observer().ObserveReadOnlyList(source);
        using var query = sourceQuery.ObserveSelectMany(item => item.Numbers);
        Give(source, how).Add(3);
        Assert.AreEqual(string.Join(",", source.SelectMany(item => item.Numbers)), string.Join(",", query));
    }

    [TestMethod]
    [DynamicData(nameof(Ways))]
    public void AFilterAndACountFollowTheEqualSequenceGiven(string how)
    {
        var source = new ObservableRangeCollection<Item>([Of("a"), Of("b"), Of("c")]);
        using var sourceQuery = Observer().ObserveReadOnlyList(source);
        using var numbers = sourceQuery.ObserveSelect(item => item.Numbers);
        ElementObservation.AssertObserves(numbers, true);
        using var filter = numbers.ObserveWhere(each => each.Count > 2);
        using var counts = numbers.ObserveSelect(each => each.Count);
        var given = Give(source, how);
        given.Add(3);
        Assert.AreEqual(1, filter.Count);
        Assert.AreSame(given, filter[0]);
        Assert.AreEqual("2,3,2", string.Join(",", counts));
    }

    /// <summary>
    /// The sequence given is held in place of the one it equals wherever a tuple or a structure holds it, and is announced
    /// </summary>
    [TestMethod]
    [DynamicData(nameof(Holders))]
    public void TheEqualSequenceGivenIsHeldWhereverATupleOrAStructureHoldsIt(string how, string holder)
    {
        var source = new ObservableRangeCollection<Item>([Of("a"), Of("b"), Of("c")]);
        using var sourceQuery = Observer().ObserveReadOnlyList(source);
        void Check<T>(IObservableCollectionQuery<T> query, Func<T, object?> within)
        {
            using (query)
            {
                ElementObservation.AssertObserves(query, true);
                var replaced = new List<int>();
                query.CollectionChanged += (_, e) => replaced.AddRange(Enumerable.Range(e.NewStartingIndex, e.NewItems!.Count));
                var given = Give(source, how);
                Assert.AreSame(given, within(query[1]));
                Assert.AreSame(given, within(query.ElementAt(1)));
                Assert.AreEqual(how == "replaced among others" ? "1,2" : "1", string.Join(",", replaced));
            }
        }
        switch (holder)
        {
            case "itself":
                Check(sourceQuery.ObserveSelect(item => item.Numbers), held => held);
                break;
            case "object":
                Check(sourceQuery.ObserveSelect(item => (object)item.Numbers), held => held);
                break;
            case "tuple":
                Check(sourceQuery.ObserveSelect(item => new ValueTuple<int, Labeled>(1, item.Numbers)), held => held.Item2);
                break;
            case "tuple of a class":
                Check(sourceQuery.ObserveSelect(item => new Tuple<int, Labeled>(1, item.Numbers)), held => held.Item2);
                break;
            case "pair":
                Check(sourceQuery.ObserveSelect(item => new KeyValuePair<int, Labeled>(1, item.Numbers)), held => held.Value);
                break;
            case "nested":
                Check(sourceQuery.ObserveSelect(item => new Pair<ValueTuple<Pair<Labeled>>>(1, new ValueTuple<Pair<Labeled>>(new Pair<Labeled>(2, item.Numbers)))), held => held.Part.Item1.Part);
                break;
            default:
                Check(sourceQuery.ObserveSelect(item => (Pair<Labeled>?)new Pair<Labeled>(1, item.Numbers)), held => held!.Value.Part);
                break;
        }
    }

    /// <summary>
    /// An equal result which can neither be disposed of nor announce anything is not announced, itself or held by a tuple or a structure, and the instance held stays
    /// </summary>
    [TestMethod]
    [DataRow("itself")]
    [DataRow("object")]
    [DataRow("tuple")]
    [DataRow("pair")]
    [DataRow("boxed pair")]
    public void AnEqualResultWhichNothingCanHappenToIsNotAnnounced(string holder)
    {
        var source = new ObservableRangeCollection<Item>([Of("a"), Of("b"), Of("c")]);
        using var sourceQuery = Observer().ObserveReadOnlyList(source);
        void Check<T>(IObservableCollectionQuery<T> query, Func<T, object?> within)
        {
            using (query)
            {
                ElementObservation.AssertObserves(query, true);
                var held = within(query[1]);
                var announced = Announcements(query);
                source[1] = Of("b");
                source[1].Text = "b";
                source.ReplaceRange(0, 2, [Of("a"), Of("b")]);
                Assert.AreEqual("", Joined(announced));
                Assert.AreSame(held, within(query[1]));
            }
        }
        switch (holder)
        {
            case "itself":
                Check(sourceQuery.ObserveSelect(item => new Name(item.Text)), held => held);
                break;
            case "object":
                Check(sourceQuery.ObserveSelect(item => (object)new Name(item.Text)), held => held);
                break;
            case "tuple":
                Check(sourceQuery.ObserveSelect(item => new ValueTuple<Name, int>(new Name(item.Text), 1)), held => held.Item1);
                break;
            case "pair":
                Check(sourceQuery.ObserveSelect(item => new KeyValuePair<Name, int>(new Name(item.Text), 1)), held => held.Key);
                break;
            default:
                Check(sourceQuery.ObserveSelect(item => (object)new KeyValuePair<Name, int>(new Name(item.Text), 1)), held => ((KeyValuePair<Name, int>)held).Key);
                break;
        }
    }

    /// <summary>
    /// A value the element's own unit made stays without an announcement as the unit makes an equal one another way, and is not disposed of until the element leaves, except as a part of a tuple, which gives way, since the unit lets go of the part
    /// </summary>
    [TestMethod]
    [DataRow("itself")]
    [DataRow("object")]
    [DataRow("tuple")]
    [DataRow("beside a sequence")]
    public void AValueItsOwnUnitMadeStandsForAnEqualOneItMakesAnotherWay(string holder)
    {
        var source = new ObservableRangeCollection<Item>([Of("a"), Of("b")]);
        using var sourceQuery = Observer().ObserveReadOnlyList(source);
        void Check<T>(IObservableCollectionQuery<T> query, Func<T, Made> within, bool gives = false)
        {
            using (query)
            using (var following = query.ObserveSelect(each => each))
            {
                ElementObservation.AssertObserves(query, true);
                var first = within(query[1]);
                var announced = Announcements(query);
                source[1].Numbers = new("b", 1, 2, 3);
                Assert.AreEqual(gives ? 1 : 0, announced.Count);
                var second = within(query[1]);
                Assert.AreEqual(gives, !ReferenceEquals(first, second));
                Assert.AreEqual(0, second.Disposals, "the query holds a value disposed of");
                Assert.AreSame(second, within(following[1]));
                Assert.AreEqual(gives ? 1 : 2, second.Way);
                source.RemoveAt(1);
                Assert.AreEqual(1, first.Disposals, "a value let go of was not disposed of once");
                Assert.AreEqual(1, second.Disposals, "a value let go of was not disposed of once");
            }
        }
        switch (holder)
        {
            case "itself":
                Check(sourceQuery.ObserveSelect(item => item.Numbers.Count > 2 ? new Made(item, 1) : new Made(item, 2)), held => held);
                break;
            case "object":
                Check(sourceQuery.ObserveSelect(item => item.Numbers.Count > 2 ? (object)new Made(item, 1) : (object)new Made(item, 2)), held => (Made)held);
                break;
            case "tuple":
                Check(sourceQuery.ObserveSelect(item => item.Numbers.Count > 2 ? new ValueTuple<int, Made>(1, new Made(item, 1)) : new ValueTuple<int, Made>(1, new Made(item, 2))), held => held.Item2, true);
                break;
            default:
                Check(sourceQuery.ObserveSelect(item => item.Numbers.Count > 2 ? new ValueTuple<Labeled, Made>(item.Numbers, new Made(item, 1)) : new ValueTuple<Labeled, Made>(item.Numbers, new Made(item, 2))), held => held.Item2, true);
                break;
        }
    }

    /// <summary>
    /// A sequence the element's own unit made gives way to an equal one it makes another way, since only that one is what the selector yields now, and is disposed of once nothing holds it
    /// </summary>
    [TestMethod]
    public void ASequenceItsOwnUnitMadeGivesWayToAnEqualOneItMakesAnotherWay()
    {
        var source = new ObservableRangeCollection<Item>([Of("a"), Of("b")]);
        using var sourceQuery = Observer().ObserveReadOnlyList(source);
        using var query = sourceQuery.ObserveSelect(item => item.Numbers.Count > 2 ? new MadeLabeled(item, 1) : new MadeLabeled(item, 2));
        ElementObservation.AssertObserves(query, true);
        using var sums = query.ObserveSelect(each => each.Count);
        using var flattened = query.ObserveSelectMany(each => each);
        var first = query[1];
        source[1].Numbers = new("b", 1, 2, 3);
        var second = query[1];
        Assert.AreNotSame(first, second);
        Assert.AreEqual(1, first.Disposals);
        Assert.AreEqual(0, second.Disposals);
        second.Add(5);
        Assert.AreEqual("1,2", string.Join(",", sums));
        Assert.AreEqual("2,1,5", string.Join(",", flattened));
    }

    /// <summary>
    /// A range some of whose results stand for those held is announced a run at a time, each as the query then stands, so that a handler which changes the source as it hears of the first leaves what follows the announcements holding what the query does
    /// </summary>
    [TestMethod]
    [DataRow("nothing")]
    [DataRow("remove")]
    [DataRow("replace")]
    [DataRow("insert")]
    [DataRow("change")]
    public void AHandlerChangingTheSourceAsItHearsOfTheFirstRunLeavesAMirrorRight(string meddling)
    {
        var kept = new Labeled("a", 1);
        var source = new ObservableRangeCollection<Item>([new("a", kept), Of("b"), new("c", kept), Of("d"), Of("e")]);
        using var sourceQuery = Observer().ObserveReadOnlyList(source);
        using var query = sourceQuery.ObserveSelect(item => item.Numbers);
        ElementObservation.AssertObserves(query, true);
        var mirror = query.ToList();
        var events = 0;
        var isMeddling = false;
        query.CollectionChanged += (_, e) =>
        {
            ++events;
            for (var i = 0; i < (e.OldItems?.Count ?? 0); ++i)
            {
                Assert.AreSame(e.OldItems![i], mirror[e.OldStartingIndex]);
                mirror.RemoveAt(e.OldStartingIndex);
            }
            for (var i = 0; i < (e.NewItems?.Count ?? 0); ++i)
                mirror.Insert(e.NewStartingIndex + i, (Labeled)e.NewItems![i]!);
            if (isMeddling)
                return;
            isMeddling = true;
            switch (meddling)
            {
                case "remove":
                    source.RemoveAt(3);
                    break;
                case "replace":
                    source[3] = Of("d");
                    break;
                case "insert":
                    source.Insert(0, Of("i"));
                    break;
                case "change":
                    source[3].Numbers = new Labeled("d", 4);
                    break;
            }
        };
        source.ReplaceRange(0, 5, [new("a", kept), Of("b"), new("c", kept), Of("d"), Of("x")]);
        Assert.AreEqual(meddling == "nothing" ? 2 : 3, events);
        var expected = source.Select(item => item.Numbers).ToArray();
        Assert.AreEqual(expected.Length, query.Count);
        Assert.AreEqual(expected.Length, mirror.Count);
        for (var i = 0; i < expected.Length; ++i)
        {
            Assert.AreSame(expected[i], query[i]);
            Assert.AreSame(expected[i], mirror[i]);
        }
    }
}
