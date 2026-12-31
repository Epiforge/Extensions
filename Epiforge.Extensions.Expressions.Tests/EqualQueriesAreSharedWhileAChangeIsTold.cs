namespace Epiforge.Extensions.Expressions.Tests;

/// <summary>
/// Many views of one list each make the same query for an element as it arrives, which is to be one for all of them, but never one which hasn't heard of the change yet
/// </summary>
[TestClass]
public class EqualQueriesAreSharedWhileAChangeIsTold
{
    const int QueriesOfAll = 6;
    const int Views = 25;

    readonly IObservableCollectionQuery<int> alone;
    readonly IObservableCollectionQuery<int> followed;
    readonly ObservableCollection<int> list = [];
    Action? maker;
    readonly IObservableCollectionQuery<int> numbers;
    readonly ObservableDictionary<int, Part> byNumber = new() { [1] = new(), [2] = new() };
    int evaluations;
    readonly CollectionObserver observer = new();
    readonly IObservableDictionaryQuery<int, Part> stepping;

    IObservableCollectionQuery<Part> Flattened { get; set; } = null!;

    IObservableGrouping<int, Part> Its { get; set; } = null!;

    public EqualQueriesAreSharedWhileAChangeIsTold()
    {
        alone = observer.ObserveReadOnlyList(new ObservableCollection<int> { 0 });
        numbers = observer.ObserveReadOnlyList(list);
        var making = numbers.ObserveCount();
        making.PropertyChanged += (_, _) => maker?.Invoke();
        followed = numbers.ObserveWhere(number => number > 0);
        stepping = observer.ObserveReadOnlyDictionary(byNumber);
    }

    IObservableCollectionQuery<int> ByCountOfFlattened() =>
        alone.ObserveWhere(number => Flattened.Count > 1);

    IObservableCollectionQuery<int> ByCountOfIts() =>
        alone.ObserveWhere(number => Its.Count > 1);

    [return: DisposeWhenDiscarded]
    IObservableCollectionQuery<int> Asking(int count) =>
        count >= 0 ? alone.ObserveWhere(number => followed.Count > 0) : throw new ArgumentOutOfRangeException(nameof(count));

    [return: DisposeWhenDiscarded]
    IObservableCollectionQuery<int> Asked(int count) =>
        count >= 0 ? alone.ObserveWhere(number => stepping.Count > 0) : throw new ArgumentOutOfRangeException(nameof(count));

    int Seen(int number)
    {
        ++evaluations;
        return number;
    }

    [return: DisposeWhenDiscarded]
    IObservableCollectionQuery<Part> Of(Slice slice, string kind)
    {
        using var parts = observer.ObserveReadOnlyList(slice.Parts);
        if (kind is "a filter")
            return parts.ObserveWhere(part => Seen(part.Number) >= 0);
        if (kind is "a flattening")
            return parts.ObserveSelectMany(part => part.Selves(part.Number));
        using var ordered = parts.ObserveOrderBy(part => Seen(part.Number));
        return ordered.ObserveSelectMany(part => part.Selves(part.Number));
    }

    int TimesAPartIsReadIn(Slice slice)
    {
        evaluations = 0;
        slice.Parts[0].Count = () => ++evaluations;
        ++slice.Parts[0].Number;
        slice.Parts[0].Count = null;
        return evaluations;
    }

    [TestMethod]
    [DataRow("a filter", 1, false)]
    [DataRow("a filter", 1, true)]
    [DataRow("a flattening", 1, false)]
    [DataRow("a flattening", 1, true)]
    [DataRow("a flattening of an ordering", 2, false)]
    [DataRow("a flattening of an ordering", 2, true)]
    public void HoweverAnElementArrives(string kind, int once, bool isFilteredByEach)
    {
        var slices = new Slices { new(), new() };
        using var all = observer.ObserveReadOnlyList(slices);
        IObservableCollectionQuery<Part> Open(int view)
        {
            using var those = isFilteredByEach ? all.ObserveWhere(slice => slice.Parts.Count > -view) : null;
            return (those ?? all).ObserveSelectMany(slice => Of(slice, kind).ObserveWhere(part => part.Number >= -view));
        }
        var views = Enumerable.Range(0, Views).Select(Open).ToList();
        Assert.AreEqual(once, TimesAPartIsReadIn(slices[0]), "as they were opened");
        slices.Exchange([new(), new()]);
        Assert.AreEqual(once, TimesAPartIsReadIn(slices[0]), "after a reset");
        slices.Exchange([.. slices]);
        Assert.AreEqual(once, TimesAPartIsReadIn(slices[1]), "after a reset to the same");
        slices.Add(new());
        slices.Add(new());
        Assert.AreEqual(once, TimesAPartIsReadIn(slices[2]), "after one was added");
        Assert.AreEqual(once, TimesAPartIsReadIn(slices[3]), "after another was");
        slices[1] = new();
        Assert.AreEqual(once, TimesAPartIsReadIn(slices[1]), "after one was replaced");
        views.Add(Open(Views));
        Assert.AreEqual(once, TimesAPartIsReadIn(slices[1]), "with one view more");
        foreach (var view in views)
        {
            CollectionAssert.AreEquivalent(slices.SelectMany(static slice => slice.Parts).ToList(), view.ToList());
            view.Dispose();
        }
        Assert.AreEqual(0, TimesAPartIsReadIn(slices[1]));
        Assert.IsFalse(slices[1].Parts[0].IsHeard);
        Assert.AreEqual(QueriesOfAll, observer.QueriesHeld);
    }

    /// <summary>
    /// Whoever hears first and asks for a query which hears later gets one which shows what is there
    /// </summary>
    [NotByTheGraph("The graph shares nothing while a change is told")]
    [TestMethod]
    [DataRow("an observation")]
    [DataRow("another query")]
    [DataRow("a query of the same kind")]
    public void ButNoHandlerIsShownWhatWas(string first)
    {
        var part = new Part();
        using var all = observer.ObserveReadOnlyList(new ObservableCollection<Part> { part });
        INotifyPropertyChanged early = first switch
        {
            "an observation" => observer.ExpressionObserver.Observe(() => part.Number),
            "another query" => all.ObserveSum(one => one.Number),
            _ => all.ObserveSelectMany(one => one.Selves(one.Number + 1)).ObserveSum(one => one.Number)
        };
        using var held = all.ObserveWhere(one => one.Number > 5);
        using var heldParts = all.ObserveSelectMany(one => one.Above(one.Number));
        var seen = new List<string>();
        early.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is not "Evaluation")
                return;
            using var anew = all.ObserveWhere(one => one.Number > 5);
            using var anewParts = all.ObserveSelectMany(one => one.Above(one.Number));
            seen.Add($"{anew.Count} {anewParts.Count}");
        };
        part.Number = 10;
        part.Number = 2;
        Assert.AreEqual("1 1, 0 0", string.Join(", ", seen));
    }

    /// <summary>
    /// What was made in the handler of one change isn't used in that of another which came inside it
    /// </summary>
    [NotByTheGraph("The graph shares nothing while a change is told")]
    [TestMethod]
    public void NorInsideAnotherChange()
    {
        var part = new Part();
        using var all = observer.ObserveReadOnlyList(new ObservableCollection<Part> { part });
        IObservableCollectionQuery<Part>? held = null;
        var seen = new List<string>();
        void Look(string who)
        {
            using var anew = all.ObserveWhere(one => one.Number > 5);
            seen.Add($"{who} {anew.Count}");
        }
        using var first = observer.ExpressionObserver.Observe(() => part.Number);
        using var second = observer.ExpressionObserver.Observe(() => part.Number + 1);
        first.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is not nameof(first.Evaluation) || held is not null)
                return;
            held = all.ObserveWhere(one => one.Number > 5);
            Look("first");
            part.Number = 3;
            Look("first");
        };
        second.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(second.Evaluation))
                Look("second");
        };
        part.Number = 10;
        Assert.AreEqual("first 1, second 0, first 0", string.Join(", ", seen));
        Assert.IsEmpty(held!);
        held!.Dispose();
    }

    /// <summary>
    /// The query below tells one after the other who are over it, and who isn't told yet isn't found
    /// </summary>
    [TestMethod]
    public void NorOverAQueryWhichIsTelling()
    {
        var parts = new ObservableCollection<Part> { new() };
        using var all = observer.ObserveReadOnlyList(parts);
        using var first = all.ObserveWhere(one => one.Number > -1);
        using var second = all.ObserveWhere(one => one.Number > -2);
        using var overSecond = second.ObserveWhere(one => one.Number > -3);
        IObservableCollectionQuery<Part>? held = null;
        var seen = new List<int>();
        first.CollectionChanged += (_, _) => held ??= second.ObserveWhere(one => one.Number > -4);
        overSecond.CollectionChanged += (_, _) =>
        {
            using var anew = second.ObserveWhere(one => one.Number > -4);
            seen.Add(anew.Count);
        };
        parts.Add(new());
        Assert.AreEqual("2", string.Join(' ', seen));
        Assert.HasCount(2, held!);
        held!.Dispose();
    }

    /// <summary>
    /// Whose lambda reads a query has yet to hear it while others have
    /// </summary>
    [NotByTheGraph("The graph shares nothing while a change is told")]
    [TestMethod]
    public void NorOneWhichReadsAQueryThatIsTelling()
    {
        IObservableCollectionQuery<int>? held = null;
        var seen = new List<int>();
        using var over = alone.ObserveSelect(number => 10 * followed.Count + Asking(followed.Count).Count);
        over.CollectionChanged += (_, _) => seen.Add(over[0]);
        maker = () => held ??= Asking(0);
        list.Add(1);
        Assert.AreEqual("11", string.Join(' ', seen));
        held!.Dispose();
    }

    /// <summary>
    /// When a change gets to several groupings, all show it before the first tells
    /// </summary>
    [NotByTheGraph("The graph shares nothing while a change is told")]
    [TestMethod]
    public void NorOverAGroupingWhichIsYetToTell()
    {
        var part = new Part();
        var parts = new ObservableCollection<Part> { part, new() { Number = 1 }, new() };
        using var all = observer.ObserveReadOnlyList(parts);
        using var groups = all.ObserveGroupBy(one => one.Number);
        using var first = all.ObserveSelect(one => one.Number);
        var (from, to) = (groups[0], groups[1]);
        Its = to;
        var held = new List<IDisposable>();
        var seen = new List<string>();
        first.CollectionChanged += (_, _) =>
        {
            seen.Add($"first {Its.Count}");
            held.AddRange([from.ObserveWhere(one => one.Number > -1), to.ObserveWhere(one => one.Number > -1), ByCountOfIts()]);
        };
        void Look(string who)
        {
            using var ofFrom = from.ObserveWhere(one => one.Number > -1);
            using var ofTo = to.ObserveWhere(one => one.Number > -1);
            using var byCount = ByCountOfIts();
            seen.Add($"{who} {ofFrom.Count} {ofTo.Count} {byCount.Count}");
        }
        from.CollectionChanged += (_, _) => Look("from");
        to.CollectionChanged += (_, _) => Look("to");
        part.Number = 1;
        Assert.AreEqual("first 1, from 1 2 1, to 1 2 1", string.Join(", ", seen));
        foreach (var one in held)
            one.Dispose();
    }

    /// <summary>
    /// Whose lambda reads a query which changes in several steps waits for the last of them
    /// </summary>
    [TestMethod]
    public void NorOneWhichWaitsForTheLastStep()
    {
        var part = new Part();
        var parts = new ObservableCollection<Part> { part, new() };
        using var all = observer.ObserveReadOnlyList(parts);
        using var groups = all.ObserveGroupBy(one => one.Number);
        using var flattened = groups.ObserveSelectMany(group => group);
        Flattened = flattened;
        IObservableCollectionQuery<int>? held = null;
        var seen = new List<string>();
        flattened.CollectionChanged += (_, _) => held ??= ByCountOfFlattened();
        groups.CollectionChanged += (_, _) =>
        {
            using var anew = ByCountOfFlattened();
            seen.Add($"{flattened.Count} {anew.Count}");
        };
        part.Number = 1;
        Assert.AreEqual("2 1", string.Join(", ", seen));
        held!.Dispose();
    }

    /// <summary>
    /// A dictionary tells of a change in steps, after which some have been told and others not
    /// </summary>
    [NotByTheGraph("The graph shares nothing while a change is told")]
    [TestMethod]
    public void NorAfterTheStepsOfOne()
    {
        IObservableCollectionQuery<int>? held = null;
        using var early = alone.ObserveSelect(number => 10 * stepping.Count + Asked(stepping.Count).Count);
        var seen = new List<string>();
        stepping.CollectionChanged += (_, _) =>
        {
            held ??= Asked(0);
            seen.Add($"step {stepping.Count} {held.Count}");
        };
        early.CollectionChanged += (_, _) => seen.Add($"after {early[0]}");
        byNumber.ReplaceRange([1, 2], new Dictionary<int, Part> { [3] = new() { Number = 5 } });
        Assert.AreEqual("step 0 0, step 1 0, after 11", string.Join(", ", seen));
        held!.Dispose();
    }

    /// <summary>
    /// Another thread may change the element while one tells of the list
    /// </summary>
    [TestMethod]
    [Timeout(60_000)]
    public void AlsoWhileAnotherThreadChangesAnElement()
    {
        var slices = new Slices { new() };
        using var all = observer.ObserveReadOnlyList(slices);
        using var first = all.ObserveSelectMany(slice => Of(slice, "a filter").ObserveWhere(part => part.Number > 5));
        using var second = all.ObserveSelectMany(slice => Of(slice, "a filter").ObserveWhere(part => part.Number > 5).ObserveWhere(part => part.Number > 6));
        var added = new Slice();
        first.CollectionChanged += (_, _) =>
        {
        };
        using var between = all.ObserveCount();
        between.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is not nameof(between.Evaluation) || added.Parts[0].Number > 0)
                return;
            var thread = new Thread(() => added.Parts[0].Number = 10);
            thread.Start();
            thread.Join();
        };
        using var third = all.ObserveSelectMany(slice => Of(slice, "a filter").ObserveWhere(part => part.Number > 5).ObserveWhere(part => part.Number > 7));
        slices.Add(added);
        Assert.HasCount(1, first);
        Assert.HasCount(1, second);
        Assert.HasCount(1, third);
        added.Parts[0].Number = 0;
        Assert.AreEqual(0, first.Count + second.Count + third.Count);
    }

    sealed class Slices :
        ObservableCollection<Slice>
    {
        internal void Exchange(Slice[] others)
        {
            Items.Clear();
            foreach (var other in others)
                Items.Add(other);
            OnCollectionChanged(new(NotifyCollectionChangedAction.Reset));
        }
    }

    sealed class Slice
    {
        public ObservableCollection<Part> Parts { get; } = [new(), new()];
    }

    sealed class Part :
        INotifyPropertyChanged
    {
        int number;
        readonly Part[] selves;

        public Part() =>
            selves = [this];

        public event PropertyChangedEventHandler? PropertyChanged;

        internal Action? Count { get; set; }

        internal bool IsHeard =>
            PropertyChanged is not null;

        public int Number
        {
            get => number;
            set
            {
                number = value;
                PropertyChanged?.Invoke(this, new(nameof(Number)));
            }
        }

        public Part[] Above(int value) =>
            value > 5 ? selves : [];

        public Part[] Selves(int value)
        {
            Count?.Invoke();
            return value > int.MinValue ? selves : [];
        }
    }
}
