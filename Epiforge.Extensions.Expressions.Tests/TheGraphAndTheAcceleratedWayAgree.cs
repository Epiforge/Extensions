namespace Epiforge.Extensions.Expressions.Tests;

/// <summary>
/// Gives the same lambda and the same changes to an observer which accelerates and to one which observes by the graph, and compares what a consumer sees after each change
/// </summary>
[TestClass]
public class TheGraphAndTheAcceleratedWayAgree
{
    sealed class Ticket(List<Ticket> gone, string name) :
        IDisposable
    {
        public string Name { get; } =
            name;

        public void Dispose() =>
            gone.Add(this);
    }

    interface ISkips
    {
        int Number { get; }

        int Skip(int by);
    }

    struct Spot :
        ISkips
    {
        public int Number { get; set; }

        public int Next =>
            ++Number;

        public int this[int by] =>
            Number += by;

        public int Skip(int by) =>
            Number += by;
    }

    sealed class Frame
    {
        public Spot Corner;

        public Spot[] Edges { get; } =
            [new() { Number = 1 }];

        public object Kept =>
            throw new InvalidOperationException();

        public Ticket Nothing =>
            null!;
    }

    class Clerk
    {
        public virtual int Of(int number) =>
            number;
    }

    sealed class Chief :
        Clerk
    {
        public Func<int, int> OfClerk =>
            base.Of;

        public override int Of(int number) =>
            -number;
    }

    sealed class Shelf(List<Ticket> gone) :
        ObservableCollection<int>
    {
        public Ticket Label
        {
            [return: DisposeWhenDiscarded]
            get => new(gone, "label");
        }
    }

    sealed class Order :
        INotifyPropertyChanged
    {
        bool isOpen = true;
        int lines = 1;
        int total = 10;

        public event PropertyChangedEventHandler? PropertyChanged;

        public bool IsOpen
        {
            get => isOpen;
            set => Set(ref isOpen, value);
        }

        public int Lines
        {
            get => lines;
            set => Set(ref lines, value);
        }

        /// <summary>
        /// Counts the lines, which puts the total right as well
        /// </summary>
        public int LinesOfTotal
        {
            get
            {
                Total = lines * 30;
                return lines;
            }
        }

        public Spot Spot { get; } =
            new() { Number = 1 };

        public ISkips Boxed { get; } =
            new Spot() { Number = 1 };

        public Frame Frame { get; } =
            new() { Corner = new() { Number = 1 } };

        public int LinesWith(Order other) =>
            lines + other.lines;

        public bool IsHeard =>
            PropertyChanged is not null;

        public void Become(int lines, int total)
        {
            (this.lines, this.total) = (lines, total);
            PropertyChanged?.Invoke(this, new(null));
        }

        public int Total
        {
            get => total;
            set => Set(ref total, value);
        }

        void Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
        {
            if (EqualityComparer<T>.Default.Equals(field, value))
                return;
            field = value;
            PropertyChanged?.Invoke(this, new(name));
        }
    }

    /// <summary>
    /// Says what a consumer sees of a lambda: its value or fault at first and after each change, and how often it was told of that
    /// </summary>
    static string Seen<T>(bool isAccelerated, Func<Order> make, Expression<Func<Order, T>> lambda, Action<Order>[] changes)
    {
        var order = make();
        var told = 0;
        using var observed = new ExpressionObserver(new ExpressionObserverOptions { UseObservationAcceleration = isAccelerated }).Observe(lambda, order);
        observed.PropertyChanged += (_, _) => ++told;
        string now() =>
            observed.Evaluation is (null, var result) ? $"{result}" : observed.Evaluation.Fault!.GetType().Name;
        var seen = new List<string> { now() };
        foreach (var change in changes)
        {
            told = 0;
            change(order);
            seen.Add($"{now()} told {told}");
        }
        return string.Join(", ", seen);
    }

    static string Described(Order order) =>
        $"{order.Lines} of {order.Total}";

    static void AssertBothSee<T>(string expected, Expression<Func<Order, T>> lambda, params Action<Order>[] changes)
    {
        Assert.AreEqual(expected, Seen(true, () => new(), lambda, changes), "accelerated");
        Assert.AreEqual(expected, Seen(false, () => new(), lambda, changes), "by the graph");
    }

    [TestMethod]
    public void AboutASum() =>
        AssertBothSee("11, 12 told 1, 22 told 1", order => order.Total + order.Lines, order => order.Lines = 2, order => order.Total = 20);

    [TestMethod]
    public void AboutAFaultWhichComesAndGoes() =>
        AssertBothSee("10, DivideByZeroException told 1, 5 told 1", order => order.Total / order.Lines, order => order.Lines = 0, order => order.Lines = 2);

    [TestMethod]
    public void AboutAConditionWhichReadingItsOwnBranchChanges() =>
        AssertBothSee("100, -1 told 1, 100 told 1", order => order.IsOpen ? order.Total > 20 ? 100 : order.LinesOfTotal : -1, order => order.IsOpen = false, order => order.IsOpen = true);

    [TestMethod]
    public void AboutAChangeInABranchWhichIsNotTaken() =>
        AssertBothSee("10, 1 told 1, 1 told 0, 2 told 1", order => order.IsOpen ? order.Total : order.Lines, order => order.IsOpen = false, order => order.Total = 20, order => order.Lines = 2);

    [TestMethod]
    public void AboutWhatStandsInForNothingAndIsOfAnotherType() =>
        AssertBothSee("1, 2 told 1, 0.5 told 1, 0.5 told 0", order => (order.IsOpen ? order.Lines : (int?)null) ?? 0.5, order => order.Lines = 2, order => order.IsOpen = false, order => order.Lines = 3);

    [TestMethod]
    public void AboutAnElementWhichSaysThatAllOfItChanged() =>
        AssertBothSee("1 of 10, 5 of 50 told 1", order => Described(order), order => order.Become(5, 50));

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void AboutACollectionWhereverItComesFrom(bool isAccelerated)
    {
        var numbers = new ObservableCollection<int> { 1 };
        var (all, byName) = (new[] { numbers }, new ObservableDictionary<string, int> { { "one", 1 } });
        var observer = new ExpressionObserver(new ExpressionObserverOptions { UseObservationAcceleration = isAccelerated });
        using var ofCaptured = observer.Observe(() => numbers.Sum());
        using var ofEntry = observer.Observe(those => those[0].Sum(), all);
        using var ofValues = observer.Observe(those => those.Values.Sum(), byName);
        numbers.Add(2);
        byName.Add("two", 2);
        Assert.AreEqual((3, 3, 3), (ofCaptured.Evaluation.Result, ofEntry.Evaluation.Result, ofValues.Evaluation.Result));
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void AboutAListWhichIsOnlyHandedToAQuery(bool isAccelerated)
    {
        var numbers = new ObservableCollection<int> { 1, 2 };
        var observer = new CollectionObserver(new ExpressionObserverOptions { UseObservationAcceleration = isAccelerated });
        using var least = observer.ObserveReadOnlyList(numbers).ObserveWhere(number => number > observer.ObserveReadOnlyList(numbers).ObserveCount().Evaluation.Result);
        least.CollectionChanged += (_, _) =>
        {
            if (numbers.Count < 4)
                numbers.Add(9);
        };
        numbers.Add(5);
        Assert.AreEqual("5, 9", string.Join(", ", least));
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void AboutALambdaWithinAnotherWhichIsGivenACountEqualToItsOwn(bool isAccelerated)
    {
        var options = new ExpressionObserverOptions { UseObservationAcceleration = isAccelerated };
        var orders = new ObservableCollection<Order> { new() { Lines = 1 }, new() { Lines = 2 }, new() { Lines = 4 } };
        var all = new CollectionObserver(options).ObserveReadOnlyList(orders);
        Expression<Func<int, int>> atLeast = least => all.ObserveCount(order => order.Lines >= least).Evaluation.Result;
        Expression<Func<int>> atLeastTwo = () => all.ObserveCount(order => order.Lines >= 2).Evaluation.Result;
        using var observed = new ExpressionObserver(options).Observe(Expression.Lambda<Func<int>>(Expression.Invoke(atLeast, atLeastTwo.Body)));
        Assert.AreEqual(2, observed.Evaluation.Result);
        orders[0].Lines = 5;
        Assert.AreEqual(2, observed.Evaluation.Result);
        orders[1].Lines = 1;
        Assert.AreEqual(2, observed.Evaluation.Result);
    }

    [TestMethod]
    public void AboutALambdaWithinAnotherWhichReadsWhatItIsGiven()
    {
        var order = Expression.Parameter(typeof(Order));
        Expression<Func<Order, int, int>> larger = (one, lines) => one.Lines > lines ? one.Total : one.Lines;
        AssertBothSee("1, 2 told 1, 3 told 1", Expression.Lambda<Func<Order, int>>(Expression.Invoke(larger, order, Expression.Property(order, nameof(Order.Lines))), order), one => one.Lines = 2, one => one.Lines = 3);
        Expression<Func<Order, int, int>> own = (one, _) => one.Lines;
        Expression<Func<int, Order, int>> ownToo = (_, one) => one.Lines;
        var lines = Expression.Property(order, nameof(Order.Lines));
        AssertBothSee("2, 4 told 1, 6 told 1", Expression.Lambda<Func<Order, int>>(Expression.Add(Expression.Invoke(own, order, lines), Expression.Invoke(ownToo, lines, order)), order), one => one.Lines = 2, one => one.Lines = 3);
    }

    [TestMethod]
    public void AboutAStructureWhichAMethodChanges()
    {
        AssertBothSee("5", order => order.Spot.Skip(1) + order.Spot.Skip(2));
        AssertBothSee("2, 3 told 1, 4 told 1", order => order.Spot.Skip(order.Lines), order => order.Lines = 2, order => order.Lines = 3);
    }

    [TestMethod]
    public void AboutAStructureWhichAGetterChanges()
    {
        AssertBothSee("21", order => order.Spot.Next * 10 + order.Spot.Number);
        AssertBothSee("2, 3 told 1, 4 told 1", order => order.Spot[order.Lines], order => order.Lines = 2, order => order.Lines = 3);
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void AboutStructuresOfEqualValues(bool isAccelerated)
    {
        var observer = new ExpressionObserver(new ExpressionObserverOptions { UseObservationAcceleration = isAccelerated });
        using var next = observer.Observe(spot => spot.Next, new Spot());
        using var number = observer.Observe(spot => spot.Number, new Spot());
        Assert.AreEqual("1, 0", $"{next.Evaluation.Result}, {number.Evaluation.Result}");
        using var nexts = new CollectionObserver(observer).ObserveReadOnlyList(new ObservableCollection<Spot> { new(), new() { Number = 1 }, new() { Number = 2 } }).ObserveSelect(spot => spot.Next);
        Assert.AreEqual("1, 2, 3", string.Join(", ", nexts));
    }

    [TestMethod]
    public void AboutAStructureWhichIsChangedWhereItStands()
    {
        AssertBothSee("22", order => order.Boxed.Skip(1) * 10 + order.Boxed.Number);
        AssertBothSee("22", order => order.Frame.Corner.Skip(1) * 10 + order.Frame.Corner.Number);
        AssertBothSee("22", order => order.Frame.Edges[0].Skip(1) * 10 + order.Frame.Edges[0].Number);
    }

    [TestMethod]
    public void AboutAnInitializerWithinAnother()
    {
        if (RuntimeFeature.IsDynamicCodeSupported)
            AssertBothSee("1, 2 told 1", order => new Frame { Corner = { Number = order.Lines } }.Corner.Number, order => order.Lines = 2);
        AssertBothSee("InvalidOperationException", order => new Frame { Kept = { } }.Edges.Length);
        AssertBothSee("1", order => new Frame { Nothing = { } }.Edges.Length);
    }

    [TestMethod]
    public void AboutAStructureWithAnInitializer() =>
        AssertBothSee("1, 2 told 1", order => new Spot { Number = order.Lines }.Number, order => order.Lines = 2);

    [TestMethod]
    public void AboutADelegate()
    {
        Expression<Func<int, int>> twice = number => number * 2;
        var compiled = twice.Compile();
        Func<int, bool> isOneOfThem = new[] { 1, 3 }.Contains;
        AssertBothSee("2, 4 told 1", order => compiled(order.Lines), order => order.Lines = 2);
        AssertBothSee("True, False told 1, True told 1", order => isOneOfThem(order.Lines), order => order.Lines = 2, order => order.Lines = 3);
        var last = 0;
        Func<int, int> both = number => last = number;
        both += number => last * 10;
        AssertBothSee("10, 20 told 1", order => both(order.Lines), order => order.Lines = 2);
        var ofClerk = new Chief().OfClerk;
        AssertBothSee("1, 2 told 1", order => ofClerk(order.Lines), order => order.Lines = 2);
        var ofAny = typeof(Clerk).GetMethod(nameof(Clerk.Of))!.CreateDelegate<Func<Clerk, int, int>>();
        var chief = new Chief();
        AssertBothSee("-1, -2 told 1", order => ofAny(chief, order.Lines), order => order.Lines = 2);
        var others = new Order();
        Func<Order, int> linesOf = others.LinesWith;
        Assert.AreEqual("2, 3 told 1", Seen(false, () => new(), order => linesOf(order), [order => others.Become(2, 20)]));
        var numbers = new ObservableCollection<int> { 2 };
        Func<int, bool> isAmongThem = numbers.Contains;
        Assert.AreEqual("False, True told 1", Seen(false, () => new(), order => isAmongThem(order.Lines), [order => numbers.Add(1)]));
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void AboutWhatAMarkedGetterYieldedWhichStaysUntilThatIsAnnounced(bool isAccelerated)
    {
        var gone = new List<Ticket>();
        var shelf = new Shelf(gone);
        using (var label = new ExpressionObserver(new ExpressionObserverOptions { UseObservationAcceleration = isAccelerated }).Observe(one => one.Label, shelf))
        {
            shelf.Add(1);
            Assert.IsEmpty(gone);
        }
        Assert.HasCount(1, gone);
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void ButForABranchWhichIsNotTakenAnyMoreAndWhichTheGraphGoesOnHearing(bool isAccelerated)
    {
        var (first, second) = (new Order { IsOpen = true }, new Order());
        using var observed = new ExpressionObserver(new ExpressionObserverOptions { UseObservationAcceleration = isAccelerated }).Observe((one, other) => one.IsOpen ? other.Total : 0, first, second);
        Assert.IsTrue(second.IsHeard);
        first.IsOpen = false;
        Assert.AreNotEqual(isAccelerated, second.IsHeard);
        first.IsOpen = true;
        Assert.IsTrue(second.IsHeard);
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void AboutWhatIsDisposedOfAndThatOnce(bool isAccelerated)
    {
        var gone = new List<Ticket>();
        var order = new Order();
        var observed = new ExpressionObserver(new ExpressionObserverOptions { UseObservationAcceleration = isAccelerated }).Observe(one => one.IsOpen ? new Ticket(gone, one.Lines.ToString()) : null, order);
        order.Lines = 2;
        Assert.AreEqual("1", string.Join(", ", gone.Select(one => one.Name)));
        order.IsOpen = false;
        order.IsOpen = true;
        Assert.AreEqual("1", string.Join(", ", gone.Select(one => one.Name)));
        observed.Dispose();
        Assert.AreEqual("1, 2", string.Join(", ", gone.Select(one => one.Name)));
        Assert.HasCount(2, gone.Distinct());
    }
}
