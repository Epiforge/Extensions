namespace Epiforge.Extensions.Expressions.Tests;

/// <summary>
/// A handler asks for a query of which there is an equal one that was made before the change being told: it gets that one, unless something that one is built on, at any depth, hears the change and may have yet to be told
/// </summary>
[TestClass]
public class OlderQueriesAreSharedUnlessTheyAreBehind
{
    public OlderQueriesAreSharedUnlessTheyAreBehind()
    {
        all = observer.ObserveReadOnlyList(parts);
        alone = observer.ObserveReadOnlyList(new ObservableCollection<int> { 1 });
        heard = all.ObserveSelect(part => part.Number + 1);
        both = observer.ObserveReadOnlyList(new ObservableCollection<Part> { parts[0], new() });
        allElsewhere = new CollectionObserver().ObserveReadOnlyList(parts);
        none = observer.ObserveReadOnlyList(new ObservableCollection<Part>());
        many = observer.ObserveReadOnlyList(others);
    }

    const string rightly = "older 0, anew 1, last 1";

    readonly IObservableCollectionQuery<Part> all;
    readonly IObservableCollectionQuery<Part> allElsewhere;
    readonly IObservableCollectionQuery<int> alone;
    readonly Bag bag = new();
    readonly IObservableCollectionQuery<Part> both;

    readonly ExpressionObserver expressions = new();

    /// <summary>
    /// Has the list of all hear the part before any other list does
    /// </summary>
    readonly IObservableCollectionQuery<int> heard;
    readonly IObservableCollectionQuery<Part> many;
    readonly IObservableCollectionQuery<Part> none;
    readonly CollectionObserver observer = new();
    readonly ObservableCollection<Part> others = new(Enumerable.Range(0, 50).Select(number => new Part { Number = number }));
    readonly ObservableCollection<Part> parts = [new()];

    /// <summary>
    /// Yields how many elements an older query and an equal one asked for anew show to a handler which hears the part before the older one does, and what one shows when all is over
    /// </summary>
    string Seen<T>(Func<IObservableCollectionQuery<T>> ask, int before = 0)
    {
        using var older = ask();
        Assert.HasCount(before, older);
        using var first = all.ObserveSelect(part => part.Number);
        var seen = new List<string>();
        first.CollectionChanged += (_, _) =>
        {
            using var anew = ask();
            seen.Add($"older {older.Count}, anew {anew.Count}");
        };
        parts[0].Number = 1;
        Assert.HasCount(before + 1, older);
        using var last = ask();
        seen.Add($"last {last.Count}");
        return string.Join(", ", seen);
    }

    [NotByTheGraph("In a handler which is told of a change, a query the graph builds may still show what was before")]
    [TestMethod]
    public void NotDirectlyOverWhatIsTold() =>
        Assert.AreEqual(rightly, Seen(Positive));

    [NotByTheGraph("In a handler which is told of a change, a query the graph builds may still show what was before")]
    [TestMethod]
    public void NorThroughAnotherQuery() =>
        Assert.AreEqual(rightly, Seen(() =>
        {
            using var positive = Positive();
            return positive.ObserveOrderBy(part => part.Id);
        }));

    [NotByTheGraph("In a handler which is told of a change, a query the graph builds may still show what was before")]
    [TestMethod]
    public void NorThroughListsPutTogether() =>
        Assert.AreEqual(rightly, Seen(() =>
        {
            using var positive = Positive();
            using var before = none.ObserveConcat(positive);
            using var after = before.ObserveConcat(none);
            return after.ObserveConcat(none);
        }));

    [NotByTheGraph("In a handler which is told of a change, a query the graph builds may still show what was before")]
    [TestMethod]
    public void NorThroughWhatIsPutAroundThem() =>
        Assert.AreEqual("older 2, anew 3, last 3", Seen(() =>
        {
            using var positive = Positive();
            using var before = positive.ObservePrepend(others[0]);
            using var after = before.ObserveAppend(others[1]);
            using var both = after.ObserveConcat(none);
            using var distinct = both.ObserveDistinct();
            return distinct.ObserveSkip(0);
        }, 2));

    [NotByTheGraph("In a handler which is told of a change, a query the graph builds may still show what was before")]
    [TestMethod]
    public void NorThroughAFlattening() =>
        Assert.AreEqual(rightly, Seen(() => alone.ObserveSelectMany(number => PositiveFor(number))));

    [NotByTheGraph("In a handler which is told of a change, a query the graph builds may still show what was before")]
    [TestMethod]
    public void NorThroughALambda() =>
        Assert.AreEqual(rightly, Seen(() => alone.ObserveWhere(number => PositiveFor(number).Count > 0)));

    [NotByTheGraph("In a handler which is told of a change, a query the graph builds may still show what was before")]
    [TestMethod]
    public void NorThroughTwoLambdas() =>
        Assert.AreEqual(rightly, Seen(() => alone.ObserveWhere(number => ThoseWithPositive(number).Count > 0)));

    [NotByTheGraph("In a handler which is told of a change, a query the graph builds may still show what was before")]
    [TestMethod]
    public void NorThroughAGrouping() =>
        Assert.AreEqual(rightly, Seen(() => alone.ObserveWhere(number => Grouped(number).Count > 1)));

    [NotByTheGraph("In a handler which is told of a change, a query the graph builds may still show what was before")]
    [TestMethod]
    public void NorThroughAQueryOfAnotherObserver() =>
        Assert.AreEqual(rightly, Seen(() => alone.ObserveWhere(number => PositiveElsewhere(number).Count > 0)));

    [NotByTheGraph("In a handler which is told of a change, a query the graph builds may still show what was before")]
    [TestMethod]
    public void NorThroughAFlatteningOfAnotherObserver() =>
        Assert.AreEqual(rightly, Seen(() => alone.ObserveSelectMany(number => PositiveElsewhere(number))));

    [NotByTheGraph("In a handler which is told of a change, a query the graph builds may still show what was before")]
    [TestMethod]
    public void NorThroughAConcatWithAnotherObserver() =>
        Assert.AreEqual(rightly, Seen(() => alone.ObserveWhere(number => WithPositiveElsewhere(number).Count > 0)));

    [NotByTheGraph("In a handler which is told of a change, a query the graph builds may still show what was before")]
    [TestMethod]
    public void NorThroughAnObservation() =>
        Assert.AreEqual(rightly, Seen(() => alone.ObserveWhere(number => IsPositive(number).Evaluation.Result)));

    /// <summary>
    /// Another observer hears the part by a handler of its own, of which this one doesn't know whether it ran
    /// </summary>
    [NotByTheGraph("In a handler which is told of a change, a query the graph builds may still show what was before")]
    [TestMethod]
    public void NorOneOfAnotherObserver()
    {
        var another = new CollectionObserver();
        using var elsewhere = another.ObserveReadOnlyList(parts);
        using var first = all.ObserveSelect(part => part.Number);
        using var older = elsewhere.ObserveWhere(part => part.Number > 0);
        var seen = new List<string>();
        first.CollectionChanged += (_, _) =>
        {
            using var anew = elsewhere.ObserveWhere(part => part.Number > 0);
            seen.Add($"older {older.Count}, anew {anew.Count}");
        };
        parts[0].Number = 1;
        Assert.AreEqual("older 0, anew 1", string.Join(", ", seen));
    }

    /// <summary>
    /// A sequence which announces its changes and isn't a list is heard through an object of the library's own, and by a lambda directly
    /// </summary>
    [NotByTheGraph("In a handler which is told of a change, a query the graph builds may still show what was before")]
    [TestMethod]
    public void NorOneWhichReadsASequenceThatIsNoList()
    {
        using var first = observer.ObserveEnumerable(bag);
        using var older = alone.ObserveWhere(number => bag.Contains(number));
        var seen = new List<int>();
        first.CollectionChanged += (_, _) =>
        {
            using var anew = alone.ObserveWhere(number => bag.Contains(number));
            seen.Add(anew.Count);
        };
        bag.Add(1);
        CollectionAssert.AreEqual(new[] { 1 }, seen);
        Assert.HasCount(1, older);
    }

#if NET9_0_OR_GREATER
    /// <summary>
    /// Whoever looks for those who are behind passes by groupings which nobody follows, and uses the same memory for each telling
    /// </summary>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ManyGroupsCostNothingToLookThrough(bool areFollowed)
    {
        var list = new ObservableCollection<int>(Enumerable.Range(0, 40_000));
        using var numbers = observer.ObserveReadOnlyList(list);
        using var groups = numbers.ObserveGroupBy(number => number);
        using var counts = areFollowed ? groups.ObserveSelect(group => group.Count) : null;
        using var older = alone.ObserveWhere(number => number > 0);
        numbers.CollectionChanged += (_, _) =>
        {
            using var anew = alone.ObserveWhere(number => number > 0);
            Assert.HasCount(1, anew);
        };
        long BytesOfOne()
        {
            var before = GC.GetAllocatedBytesForCurrentThread();
            list.Add(1);
            list.RemoveAt(list.Count - 1);
            return GC.GetAllocatedBytesForCurrentThread() - before;
        }
        BytesOfOne();
        BytesOfOne();
        Assert.IsLessThan(100_000, BytesOfOne());
    }
#endif

    /// <summary>
    /// One part tells, and a lambda which reads it asks again for a query over many others, which is there and up to date
    /// </summary>
    [TestMethod]
    public void ButOneOverWhatIsQuiet()
    {
        using var held = NumbersFor(0);
        using var ordered = all.ObserveOrderBy(part => NumbersFor(part.Number).Count);
        Part.Reads = 0;
        parts[0].Number = 1;
        Assert.IsLessThan(10, Part.Reads);
        Assert.HasCount(1, ordered);
    }

    IObservableCollectionQuery<Part> Positive() =>
        all.ObserveWhere(part => part.Number > 0);

    [return: DisposeWhenDiscarded]
    IObservableCollectionQuery<IObservableGrouping<bool, Part>> Grouped(int number) =>
        number > 0 ? both.ObserveGroupBy(part => part.Number > 0) : throw new ArgumentOutOfRangeException(nameof(number));

    [return: DisposeWhenDiscarded]
    IObservableCollectionQuery<int> NumbersFor(int number) =>
        number >= 0 ? many.ObserveSelect(part => part.Number) : throw new ArgumentOutOfRangeException(nameof(number));

    [return: DisposeWhenDiscarded]
    IObservableExpression<Part, bool> IsPositive(int number) =>
        number > 0 ? expressions.Observe((Part part) => part.Number > 0, parts[0]) : throw new ArgumentOutOfRangeException(nameof(number));

    [return: DisposeWhenDiscarded]
    IObservableCollectionQuery<Part> WithPositiveElsewhere(int number)
    {
        using var positive = PositiveElsewhere(number);
        return none.ObserveConcat(positive);
    }

    [return: DisposeWhenDiscarded]
    IObservableCollectionQuery<Part> PositiveElsewhere(int number) =>
        number > 0 ? allElsewhere.ObserveWhere(part => part.Number > 0) : throw new ArgumentOutOfRangeException(nameof(number));

    [return: DisposeWhenDiscarded]
    IObservableCollectionQuery<Part> PositiveFor(int number) =>
        number > 0 ? Positive() : throw new ArgumentOutOfRangeException(nameof(number));

    [return: DisposeWhenDiscarded]
    IObservableCollectionQuery<int> ThoseWithPositive(int number) =>
        number > 0 ? alone.ObserveWhere(one => PositiveFor(one).Count > 0) : throw new ArgumentOutOfRangeException(nameof(number));

    sealed class Bag :
        IEnumerable<int>,
        INotifyCollectionChanged
    {
        readonly List<int> numbers = [];

        public event NotifyCollectionChangedEventHandler? CollectionChanged;

        internal void Add(int number)
        {
            numbers.Add(number);
            CollectionChanged?.Invoke(this, new(NotifyCollectionChangedAction.Add, number, numbers.Count - 1));
        }

        public IEnumerator<int> GetEnumerator() =>
            numbers.GetEnumerator();

        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() =>
            GetEnumerator();
    }

    sealed class Part :
        INotifyPropertyChanged
    {
        internal static int Reads;

        public int Id { get; init; }

        public int Number
        {
            get
            {
                ++Reads;
                return field;
            }
            set
            {
                field = value;
                PropertyChanged?.Invoke(this, new(nameof(Number)));
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged;
    }
}
