namespace Epiforge.Extensions.Expressions.Tests;

/// <summary>
/// One node may stand in several places of a lambda, and what one place gets to or makes is never taken for what another does
/// </summary>
[TestClass]
public class NodesAreToldApartByTheirPlace
{
    sealed class Lamp(string? color) :
        INotifyPropertyChanged,
        IDisposable
    {
        public event PropertyChangedEventHandler? PropertyChanged;

        public string? Color
        {
            get => color;
            set
            {
                color = value;
                PropertyChanged?.Invoke(this, new(nameof(Color)));
            }
        }

        public void Dispose()
        {
        }

        public static string Of(Lamp first, Lamp second) =>
            $"{first.Color} {second.Color}";
    }

    /// <summary>
    /// Counts who listens
    /// </summary>
    sealed class Counted :
        INotifyPropertyChanged
    {
        internal int Listeners { get; private set; }

        public int One =>
            1;

        public int Two =>
            2;

        public event PropertyChangedEventHandler? PropertyChanged
        {
            add => ++Listeners;
            remove => --Listeners;
        }
    }

    sealed class Stand(List<Lamp> made) :
        INotifyPropertyChanged
    {
        static readonly ConditionalWeakTable<IEnumerable<int>, Stand> stands = [];

        public static Stand Of(IEnumerable<int> those, List<Lamp> made) =>
            stands.GetValue(those, _ => new(made));

        public event PropertyChangedEventHandler? PropertyChanged;

        public void Announce(object? sender) =>
            PropertyChanged?.Invoke(sender, new(nameof(Lamp)));

        public Lamp Lamp
        {
            [return: DisposeWhenDiscarded]
            get
            {
                var lamp = new Lamp("white");
                made.Add(lamp);
                return lamp;
            }
        }
    }

    sealed class Porch :
        INotifyPropertyChanged
    {
        string? lamp;

        public event PropertyChangedEventHandler? PropertyChanged;

        public string? Lamp
        {
            get => lamp;
            set
            {
                lamp = value;
                PropertyChanged?.Invoke(this, new(nameof(Lamp)));
            }
        }
    }

    sealed class Shadow(int minutes) :
        INotifyPropertyChanged
    {
        int minutes = minutes;

        public event PropertyChangedEventHandler? PropertyChanged;

        public int Minutes
        {
            get => minutes;
            set
            {
                minutes = value;
                PropertyChanged?.Invoke(this, new(nameof(Minutes)));
            }
        }

        static readonly ConditionalWeakTable<Runner, Shadow> shadows = [];

        public static explicit operator Shadow(Runner runner) =>
            shadows.GetValue(runner, static runner => new(runner.Minutes));
    }

    [TestMethod]
    public void WhereAConversionYieldsAnotherObject()
    {
        var runner = new Runner("one", 3);
        using var minutes = new CollectionObserver().ObserveReadOnlyList<Runner>([runner]).ObserveSelect(one => ((Shadow)one).Minutes);
        ((Shadow)runner).Minutes = 8;
        Assert.AreEqual(8, minutes[0]);
    }

    [NotByTheGraph("The graph has equal parts share one node, and so one object made")]
    [TestMethod]
    public void WhereAGetterMakesOneForEachPlace()
    {
        var made = new List<Lamp>();
        var stand = new Stand(made);
        using var colors = new ExpressionObserver().Observe(() => stand.Lamp.Color + " " + stand.Lamp.Color);
        Assert.HasCount(2, made);
        made[0].Color = "red";
        Assert.AreEqual("red white", colors.Evaluation.Result);
        made[1].Color = "blue";
        Assert.AreEqual("red blue", colors.Evaluation.Result);
        Assert.HasCount(2, made);
    }

    /// <summary>
    /// Another object may have a property of the same name, and one which nobody knows speaks for all
    /// </summary>
    [TestMethod]
    public void WhereAnotherObjectAnnouncesTheSameName()
    {
        var made = new List<Lamp>();
        var (stand, porch, shed) = (new Stand(made), new Porch { Lamp = "new" }, new Porch());
        using var both = new ExpressionObserver().Observe(() => (porch.Lamp ?? shed.Lamp) + " " + stand.Lamp.Color);
        porch.Lamp = "lit";
        Assert.AreEqual("lit white", both.Evaluation.Result);
        Assert.HasCount(1, made);
        stand.Announce(stand);
        Assert.HasCount(2, made);
        stand.Announce(new());
        Assert.HasCount(3, made);
        porch.Lamp = "out";
        stand.Announce(null);
        Assert.HasCount(4, made);
    }

    [TestMethod]
    public void WhereACollectionOnlyLeadsToTheGetter()
    {
        var made = new List<Lamp>();
        var splits = new ObservableCollection<int>();
        using var color = new ExpressionObserver().Observe(() => Stand.Of(splits, made).Lamp.Color + splits.Count());
        splits.Add(1);
        Assert.AreEqual("white1", color.Evaluation.Result);
        Assert.HasCount(1, made);
    }

    [TestMethod]
    public void ButWhatIsReadTwiceTheSameWayIsHeardOnce()
    {
        var carrier = new { Counted = new Counted() };
        using var sum = new ExpressionObserver().Observe(() => carrier.Counted.One + carrier.Counted.Two);
        Assert.AreEqual(3, sum.Evaluation.Result);
        Assert.AreEqual(1, carrier.Counted.Listeners);
    }

    [TestMethod]
    public void WhereAPredicateIsUsedTwice()
    {
        var all = new ObservableCollection<Runner> { new("one", 0), new("one", 0), new("three", 0) };
        var query = new CollectionObserver().ObserveReadOnlyList(all);
        Expression<Func<Runner, bool>> condition = one => query.ObserveGroupBy(other => other.Name).Count > one.Minutes;
        var runner = new Runner("here", 2) { Friend = new("there", 2) };
        var given = Expression.Parameter(typeof(Runner));
        var both = Expression.Lambda<Func<Runner, string>>(Expression.Call(new Func<bool, bool, string>(Said).Method, Expression.Invoke(condition, given), Expression.Invoke(condition, Expression.Property(given, nameof(Runner.Friend)))), given);
        using var observed = new ExpressionObserver().Observe(both, runner);
        Assert.AreEqual("False False", observed.Evaluation.Result);
        all[0].Name = "nine";
        Assert.AreEqual("True True", observed.Evaluation.Result);
        all[0].Name = "one";
        Assert.AreEqual("False False", observed.Evaluation.Result);
    }

    [TestMethod]
    public void WhereTheSameNodeStandsTwiceInASum()
    {
        var race = new ObservableCollection<Runner> { new("one", 1), new("two", 2) };
        var all = new CollectionObserver().ObserveReadOnlyList(race);
        Expression<Func<int>> count = () => all.ObserveWhere(one => one.Minutes > 0).Count;
        using var sum = new ExpressionObserver().Observe(Expression.Lambda<Func<int>>(Expression.Add(Expression.Multiply(count.Body, Expression.Constant(10)), count.Body)));
        race.Add(new("three", 3));
        Assert.AreEqual(33, sum.Evaluation.Result);
        race[0].Minutes = 0;
        Assert.AreEqual(22, sum.Evaluation.Result);
    }

    static string Said(bool one, bool other) =>
        $"{one} {other}";
}
