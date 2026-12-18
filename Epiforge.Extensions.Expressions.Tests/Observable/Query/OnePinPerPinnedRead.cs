namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// A value nothing announces is pinned once for a unit, by what is read rather than where: the lambda's own read of it and every shared part reading it take the value the unit first read, wherever the unit first reached it
/// </summary>
[TestClass]
[DoNotParallelize]
public class OnePinPerPinnedRead
{
    public sealed class Target(int rank) :
        INotifyPropertyChanged
    {
        int rank = rank;

        public int Rank
        {
            get => rank;
            set
            {
                rank = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Rank)));
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged;
    }

    /// <summary>
    /// Holds a target in a field nothing announces a change of
    /// </summary>
    public sealed class Pins(Target target)
    {
        public Target TargetA = target;
    }

    public sealed class Item(string label) :
        INotifyPropertyChanged
    {
        bool flag;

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

        public event PropertyChangedEventHandler? PropertyChanged;

        public override string ToString() =>
            Label;
    }

    /// <summary>
    /// The lambda of a shape, over captured pins and targets: the lambda reading the pinned target itself in a branch and a part reading it outside, the part reading it in a branch and the lambda outside, or two parts reading it, one in a branch
    /// </summary>
    static Expression<Func<Item, int>> Lambda(string shape, Pins pins, Target t0, Target t1) =>
        shape switch
        {
            "own in a branch" => x => (x.Flag ? pins.TargetA.Rank : 0) + (pins.TargetA.Rank + t0.Rank),
            "part in a branch" => x => pins.TargetA.Rank + (x.Flag ? pins.TargetA.Rank + t0.Rank : 0),
            _ => x => (pins.TargetA.Rank + t0.Rank) + (x.Flag ? pins.TargetA.Rank * t1.Rank : 0)
        };

    /// <summary>
    /// A unit which first reaches a second place reading a pinned value after the value moved, unannounced, reads it as it pinned it at the first place, and goes on hearing the target it pinned and not the one the value moved to
    /// </summary>
    [TestMethod]
    [DataRow("own in a branch", true, 14, 22)]
    [DataRow("own in a branch", false, 14, 22)]
    [DataRow("part in a branch", true, 8, 22)]
    [DataRow("part in a branch", false, 8, 22)]
    [DataRow("two parts", true, 14, 94)]
    [DataRow("two parts", false, 14, 94)]
    public void AValueFirstReachedAtASecondPlaceAfterItMovedIsReadAsTheUnitPinnedIt(string shape, bool observesElementsDirectly, int arrived, int entered)
    {
        var pinned = new Target(8);
        var moved = new Target(4);
        var pins = new Pins(pinned);
        var t0 = new Target(6);
        var t1 = new Target(10);
        var a = new Item("a");
        var items = new ObservableRangeCollection<Item>([a]);
        using var source = new CollectionObserver(new ExpressionObserver(new ExpressionObserverOptions { ObservesElementsDirectly = observesElementsDirectly })).ObserveReadOnlyList(items);
        using var query = source.ObserveSelect(Lambda(shape, pins, t0, t1));
        ElementObservation.AssertObserves(query, observesElementsDirectly);
        Assert.AreEqual(arrived, query[0], "the unit did not give what its lambda gives as it arrived");
        pins.TargetA = moved;
        a.Flag = true;
        Assert.AreEqual(entered, query[0], "the unit read the moved value at the place it first reached after the move, rather than the value it pinned");
        moved.Rank = 5;
        Assert.AreEqual(entered, query[0], "the unit heard the target the value moved to, which it never pinned");
    }

    static readonly FieldInfo attachingSeam = typeof(ExpressionObserverOptions).Assembly.GetType("Epiforge.Extensions.Expressions.Observable.ObservationSeams")!.GetField("Attaching", BindingFlags.Static | BindingFlags.NonPublic)!;

    /// <summary>
    /// Holds a list in a field nothing announces a change of
    /// </summary>
    public sealed class ListPins(ObservableCollection<int> list)
    {
        public ObservableCollection<int> List = list;
    }

    /// <summary>
    /// An element's observation whose shared subexpression pinned a value nothing announces as it was built, and which reads that value itself, reads it as the subexpression pinned it when the value moves before the observation attaches to what it reads, and goes on hearing the list it pinned
    /// </summary>
    [TestMethod]
    public void AValueMovedBetweenAPartPinningItAndTheObservationAttachingIsReadAsThePartPinnedIt()
    {
        var pinned = new ObservableCollection<int>([10, 20]);
        var moved = new ObservableCollection<int>([1, 2, 3]);
        var pins = new ListPins(pinned);
        var held = 0;
        attachingSeam.SetValue(null, (Action<object>)(_ =>
        {
            ++held;
            pins.List = moved;
        }));
        try
        {
            var items = new ObservableRangeCollection<Item>([new Item("a")]);
            using var source = new CollectionObserver(new ExpressionObserver(new ExpressionObserverOptions { ObservesElementsDirectly = false })).ObserveReadOnlyList(items);
            using var query = source.ObserveSelect(x => pins.List.Count + pins.List[x.Flag ? 1 : 0]);
            attachingSeam.SetValue(null, null);
            Assert.AreNotEqual(0, held, "the element's observation was not held open between its part pinning and its attaching");
            Assert.AreEqual(12, query[0], "the element's observation read the moved value itself, rather than the value its part pinned");
            moved.Add(4);
            Assert.AreEqual(12, query[0], "the element's observation heard the list the value moved to, which it never pinned");
            pinned.Add(30);
            Assert.AreEqual(13, query[0], "the element's observation did not hear the list it pinned");
        }
        finally
        {
            attachingSeam.SetValue(null, null);
        }
    }
}
