namespace Epiforge.Extensions.Expressions.Tests;

/// <summary>
/// Where the lambda is a single call or property which is given its element, what that has and constants, since then nothing is made on the way which might be shown to two
/// </summary>
[TestClass]
public class EqualFlatteningsAreShared
{
    static readonly Expression<Func<int, bool>> aboveLimit = number => number > Home.Limit;

    readonly ObservableCollection<Home> homes = [new()];
    readonly CollectionObserver observer = new();

    (IObservableCollectionQuery<T> First, IObservableCollectionQuery<T> Second) Two<T>(Expression<Func<Home, IEnumerable<T>>> lambda)
    {
        using var all = observer.ObserveReadOnlyList(homes);
        return (all.ObserveSelectMany(lambda), all.ObserveSelectMany(lambda));
    }

    /// <summary>
    /// Whether the lambda is evaluated once for both, which a method it calls or a property it reads tells
    /// </summary>
    void Expect<T>(bool areOne, Expression<Func<Home, IEnumerable<T>>> lambda)
    {
        homes[0].Reads = 0;
        var (first, second) = Two(lambda);
        Assert.AreEqual(areOne ? 1 : 2, homes[0].Reads, lambda.ToString());
        CollectionAssert.AreEqual(first.Select(static one => $"{one}").ToList(), second.Select(static one => $"{one}").ToList());
        first.Dispose();
        ++homes[0].Mode;
        second.Dispose();
        Assert.IsFalse(homes[0].IsHeard);
        Assert.AreEqual(0, observer.QueriesHeld);
    }

    [TestMethod]
    public void OfAPropertyOrACall()
    {
        var plain = new Home();
        Expect(true, home => home.Numbers);
        Expect(true, home => home.Upto(3));
        Expect(true, home => home.Upto(home.Mode));
        Expect(true, home => home.Upto(home.Next.Mode));
        Expect(true, home => (IEnumerable<int>)home.Boxed);
        Expect(true, home => Home.UptoIn(home, home.Mode));
        Expect(true, home => home[home.Mode]);
        var parameter = Expression.Parameter(typeof(Home));
        Expect(true, Expression.Lambda<Func<Home, IEnumerable<int>>>(Expression.Call(Expression.Constant(plain), nameof(Home.UptoOf), null, parameter), parameter));
    }

    /// <summary>
    /// What such a method makes is the same for all who ask alike, and is let go of once, by the last of them
    /// </summary>
    [TestMethod]
    public void AndSoIsWhatAMethodMakes()
    {
        var (first, second) = Two(home => home.RowsOf());
        Assert.AreSame(first[0], second[0]);
        homes[0].Announced.Add(2);
        Assert.AreSame(first[1], second[1]);
        var rows = second.ToArray();
        first.Dispose();
        Assert.AreEqual("0 0", string.Join(' ', rows.Select(static row => row.TimesDisposed)));
        homes[0].Announced.Add(3);
        Assert.HasCount(3, second);
        second.Dispose();
        Assert.AreEqual("1 1", string.Join(' ', rows.Select(static row => row.TimesDisposed)));
        Assert.AreEqual(0, observer.QueriesHeld);
    }

    static void AreApart(IObservableCollectionQuery<Row> first, IObservableCollectionQuery<Row> second)
    {
        Assert.HasCount(1, first);
        Assert.HasCount(1, second);
        Assert.AreNotSame(first[0], second[0]);
        var others = second[0];
        first.Dispose();
        Assert.AreEqual(0, others.TimesDisposed);
        second.Dispose();
    }

    /// <summary>
    /// Each consumer has objects of their own where the lambda itself makes them or hands them on
    /// </summary>
    [NotByTheGraph("The graph has equal parts share one node, and so one object made")]
    [TestMethod]
    [DataRow("an argument")]
    [DataRow("an argument of another call")]
    [DataRow("an argument read by a marked property")]
    [DataRow("an array")]
    [DataRow("an array of new ones")]
    [DataRow("a lambda inside")]
    [DataRow("a lambda inside with new")]
    [DataRow("what a call yielded")]
    public void ButNotWhereTheLambdaMakesOrHandsOn(string where)
    {
        var (first, second) = where switch
        {
            "an argument" => Two(home => Enumerable.Repeat(Home.Hand(home.Mode), 1)),
            "an argument of another call" => Two(home => home.Rows.Append(Home.Hand(home.Mode))),
            "an argument read by a marked property" => Two(home => Enumerable.Repeat(home.Handed, 1)),
            "an array" => Two(home => new[] { Home.Hand(home.Mode) }),
            "an array of new ones" => Two(home => new[] { new Row(home.Mode) }),
            "a lambda inside" => Two(home => home.Observer.ObserveReadOnlyList(home.Announced).ObserveSelect(number => Home.Hand(number))),
            "a lambda inside with new" => Two(home => home.Observer.ObserveReadOnlyList(home.Announced).ObserveSelect(number => new Row(number))),
            _ => Two(home => home.Open().Itself)
        };
        AreApart(first, second);
    }

    /// <summary>
    /// A lambda which can't be looked into, or an element of an array of arrays, may read what changed without a word
    /// </summary>
    [NotByTheGraph("The graph has equal parts share one node, and so one object made")]
    [TestMethod]
    public void NorWhereItMayReadWhatChangesUnsaid()
    {
        Home.Limit = 0;
        Expect(false, home => home.Those(aboveLimit));
        Expect(false, home => home.ThoseOfAny(new[] { aboveLimit }));
        Expect(false, home => home.Told(new[] { aboveLimit }));
        var table = new[,] { { new[] { 1 } } };
        var parameter = Expression.Parameter(typeof(Home));
        var lambda = Expression.Lambda<Func<Home, IEnumerable<int>>>(Expression.Call(Expression.Constant(table), "Get", null, Expression.Constant(0), Expression.Constant(0)), parameter);
        using var all = observer.ObserveReadOnlyList(homes);
        using var first = all.ObserveSelectMany(lambda);
        table[0, 0] = [2];
        using var second = all.ObserveSelectMany(lambda);
        Assert.AreEqual(2, second[0]);
    }

    /// <summary>
    /// What two are shown follows the list for both
    /// </summary>
    [TestMethod]
    public void AndBothFollowTheList()
    {
        var (first, second) = Two(home => home.Announced);
        using (first)
        using (second)
        {
            var told = new List<string>();
            first.CollectionChanged += (_, e) => told.Add($"first {e.Action} {second.Count}");
            second.CollectionChanged += (_, e) => told.Add($"second {e.Action} {first.Count}");
            homes[0].Announced.Add(2);
            homes.Add(new());
            homes.RemoveAt(0);
            Assert.AreEqual("first Add 2, second Add 2, first Add 3, second Add 3, first Remove 1, second Remove 1", string.Join(", ", told));
        }
    }

    public sealed class Home :
        INotifyPropertyChanged
    {
        int mode = 1;

        public event PropertyChangedEventHandler? PropertyChanged;

        public static int Limit { get; set; }

        public ObservableCollection<int> Announced { get; } = [1];

        public object Boxed =>
            Numbers;

        public Row Handed
        {
            [return: DisposeWhenDiscarded]
            get => new(mode);
        }

        internal bool IsHeard =>
            PropertyChanged is not null;

        public int Mode
        {
            get => mode;
            set
            {
                mode = value;
                PropertyChanged?.Invoke(this, new(nameof(Mode)));
            }
        }

        public Home Next =>
            this;

        public int[] Numbers =>
            Upto(1);

        public CollectionObserver Observer { get; } = new();

        internal int Reads { get; set; }

        public Row[] Rows =>
            [];

        public int[] this[int number] =>
            Upto(number);

        [return: DisposeWhenDiscarded]
        public static Row Hand(int number) =>
            new(number);

        [return: DisposeWhenDiscarded]
        public Opened Open() =>
            new();

        [return: DisposeWhenDiscarded]
        public IObservableCollectionQuery<Row> RowsOf()
        {
            using var numbers = Observer.ObserveReadOnlyList(Announced);
            return numbers.ObserveSelect(number => new Row(number));
        }

        public int[] Those(Expression<Func<int, bool>> condition) =>
            [.. Upto(3).Where(condition.Compile())];

        /// <summary>
        /// Those which a condition holds for by now, in a list which announces its changes
        /// </summary>
        public ObservableCollection<int> Told(Expression<Func<int, bool>>[] conditions) =>
            [.. ThoseOfAny(conditions)];

        public int[] ThoseOfAny(Expression<Func<int, bool>>[] conditions) =>
            Those(conditions[0]);

        public int[] Upto(int number)
        {
            ++Reads;
            return [.. Enumerable.Range(0, number)];
        }

        public static int[] UptoIn(Home home, int number) =>
            home.Upto(number);

        public int[] UptoOf(Home home) =>
            home.Upto(1);
    }

    public sealed class Opened :
        IDisposable
    {
        readonly Row row = new(0);

        public ObservableCollection<Row> Itself =>
            [row];

        public void Dispose() =>
            row.Dispose();
    }

    public sealed class Row(int number) :
        IDisposable
    {
        public int Number =>
            number;

        internal int TimesDisposed { get; private set; }

        public void Dispose() =>
            ++TimesDisposed;
    }
}
