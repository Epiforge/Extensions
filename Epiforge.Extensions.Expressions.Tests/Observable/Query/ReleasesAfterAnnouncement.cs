namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// A query observing its elements itself releases, disposes of and stops hearing nothing it published before the raise that announces its replacement, and lets go of a shared part before it takes its handler off the part, so that what a subscriber hears of is live as it hears of it and what the part meets as it is torn down still has the query to be reported through
/// </summary>
[TestClass]
[DoNotParallelize]
public class ReleasesAfterAnnouncement
{
    public sealed class Item(string label) :
        INotifyPropertyChanged
    {
        bool flag = true;

        public bool Flag
        {
            get => flag;
            set
            {
                flag = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Flag)));
            }
        }

        public string Label { get; } = label;

        public List<string>? Log { get; set; }

        public int Rank { get; init; }

        public event PropertyChangedEventHandler? PropertyChanged;

        public override string ToString() =>
            Label;
    }

    /// <summary>
    /// A captured object whose value announces its changes
    /// </summary>
    public sealed class Holder :
        INotifyPropertyChanged
    {
        string value = "h";

        public string Value
        {
            get => value;
            set
            {
                this.value = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Value)));
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged;
    }

    /// <summary>
    /// A key the lambda makes for an element, ordered by the element's label, which records its disposal in the element's log
    /// </summary>
    public sealed class Stamp(Item item) :
        IComparable,
        IDisposable
    {
        public string Label { get; } = item.Label;

        public int CompareTo(object? obj) =>
            string.CompareOrdinal(Label, (obj as Stamp)?.Label);

        public void Dispose() =>
            item.Log!.Add($"disposed {Label}");

        public override string ToString() =>
            Label;
    }

    /// <summary>
    /// A captured object with a value nothing changes, which records each handler added to it and removed from it in the log it is given
    /// </summary>
    public sealed class Listened(string label, List<string> log) :
        INotifyPropertyChanged
    {
        public int Value { get; init; }

        public event PropertyChangedEventHandler? PropertyChanged
        {
            add => log.Add($"{label} added");
            remove => log.Add($"{label} removed");
        }
    }

    /// <summary>
    /// A captured object with a value nothing changes, the removal of whose handler throws once when told to
    /// </summary>
    public sealed class Refusing :
        INotifyPropertyChanged
    {
        public bool RemoveThrows { get; set; }

        public int Value { get; init; }

        public event PropertyChangedEventHandler? PropertyChanged
        {
            add { }
            remove
            {
                if (RemoveThrows)
                {
                    RemoveThrows = false;
                    throw new InvalidOperationException("removing a handler throws");
                }
            }
        }
    }

    /// <summary>
    /// The query a scope of a query hands out was built as
    /// </summary>
    static object Built(object query) =>
        query.GetType().GetField("query", BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(query) ?? query;

    /// <summary>
    /// An observer with no optimizer, so that a capture reaches the query as a read of the closure rather than as a constant, disposing of the stamps the lambdas make
    /// </summary>
    static CollectionObserver Observer()
    {
        var options = new ExpressionObserverOptions { ObservesElementsDirectly = true };
        options.AddConstructedTypeDisposal(typeof(Stamp), typeof(Item));
        return new(new ExpressionObserver(options));
    }

    /// <summary>
    /// A key made in a branch for an ordering is disposed of once the move its replacement makes has been announced
    /// </summary>
    [TestMethod]
    public void AKeyMadeInABranchIsDisposedOfOnceTheMoveItsReplacementMakesHasBeenAnnounced()
    {
        var log = new List<string>();
        var a = new Item("a") { Log = log };
        var b = new Item("b") { Log = log };
        var items = new ObservableRangeCollection<Item>([a, b]);
        using var source = Observer().ObserveReadOnlyList(items);
        using var ordered = source.ObserveOrderBy(x => x.Flag ? new Stamp(x) : null!);
        OrderingObservedDirectly.AssertObserves(ordered, true);
        Assert.AreEqual("a,b", string.Join(",", ordered));
        ordered.CollectionChanged += (_, e) => log.Add($"{e.Action} {string.Join(",", ordered)}");
        b.Flag = false;
        Assert.AreEqual("Move b,a, disposed b", string.Join(", ", log), "the key the unit decided against was disposed of before the move its replacement makes was announced");
    }

    /// <summary>
    /// A value made for an element and published by a projection is disposed of once the change of the source which takes the element away has been announced
    /// </summary>
    [TestMethod]
    [DataRow("remove")]
    [DataRow("reset")]
    public void AValuePublishedForAnElementIsDisposedOfOnceTheChangeTakingItAwayHasBeenAnnounced(string change)
    {
        var log = new List<string>();
        var a = new Item("a") { Log = log };
        var items = new ObservableRangeCollection<Item>([a]);
        using var source = Observer().ObserveReadOnlyList(items);
        using var projected = source.ObserveSelect(x => x.Flag ? new Stamp(x) : null);
        ElementObservation.AssertObserves(projected, true);
        projected.CollectionChanged += (_, e) => log.Add(e.Action.ToString());
        if (change == "remove")
            items.RemoveAt(0);
        else
            items.Reset([]);
        Assert.AreEqual(0, projected.Count, "the projection does not hold what the source does");
        Assert.AreEqual($"{(change == "remove" ? "Remove" : "Reset")}, disposed a", string.Join(", ", log), "the value published for the element taken away was disposed of before the change was announced");
    }

    /// <summary>
    /// A shared part an arrival replaces as the source is reset with a pin moved, whose units are all gone with the reset, takes its handler off what it reads once the Reset has been announced, as every part the take lets go of does
    /// </summary>
    [TestMethod]
    public void APartAResetReplacesStopsListeningOnceTheResetHasBeenAnnounced()
    {
        var log = new List<string>();
        var first = new Listened("first", log) { Value = 10 };
        var second = new Listened("second", log) { Value = 20 };
        var key = 1;
        var a = new Item("a") { Rank = 1 };
        var items = new ObservableRangeCollection<Item>([a]);
        using var source = Observer().ObserveReadOnlyList(items);
        using var projected = source.ObserveSelect(x => x.Rank + (key == 1 ? first.Value : second.Value));
        ElementObservation.AssertObserves(projected, true);
        Assert.AreEqual(11, projected[0]);
        projected.CollectionChanged += (_, e) => log.Add(e.Action.ToString());
        log.Clear();
        key = 2;
        items.Reset([a]);
        Assert.AreEqual(21, projected[0], "the projection does not hold what the moved pin gives");
        Assert.AreEqual("second added, Reset, first removed", string.Join(", ", log), "the part the reset replaced took its handler off before the Reset was announced");
    }

    /// <summary>
    /// A shared part let go of once the last unit reading it left its branch, the removal of whose handler from what it read throws, is reported once on the query's collection observer, naming the query
    /// </summary>
    [TestMethod]
    public void APartWhoseTeardownThrowsIsReportedThroughTheQuery()
    {
        var observer = Observer();
        var reports = new List<CollectionObserverUnhandledExceptionEventArgs>();
        observer.UnhandledException += (_, e) =>
        {
            reports.Add(e);
            e.Handled = true;
        };
        var refusing = new Refusing { Value = 7 };
        var a = new Item("a") { Rank = 1 };
        var items = new ObservableRangeCollection<Item>([a]);
        using var source = observer.ObserveReadOnlyList(items);
        using var projected = source.ObserveSelect(x => x.Flag ? x.Rank + refusing.Value : 0);
        ElementObservation.AssertObserves(projected, true);
        Assert.AreEqual(8, projected[0]);
        refusing.RemoveThrows = true;
        a.Flag = false;
        Assert.AreEqual(0, projected[0], "the projection does not hold what the unit gives once it left the branch");
        Assert.IsFalse(refusing.RemoveThrows, "the part never took its handler off what it read, so the row tests nothing");
        Assert.AreEqual(1, reports.Count, $"the throw was reported {reports.Count} times on the query's collection observer rather than once");
        Assert.AreEqual(ObserverFaultKind.EventAccessor, reports[0].Kind, "the throw was not reported as an accessor's");
        Assert.AreSame(Built(projected), reports[0].Query is { } named ? Built(named) : null, $"the throw was reported naming {(ReferenceEquals(reports[0].Query, source) ? "the source" : reports[0].Query?.GetType().Name ?? "no query")} rather than the query");
    }
}
