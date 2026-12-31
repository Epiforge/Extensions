namespace Epiforge.Extensions.Expressions.Tests;

/// <summary>
/// A lambda takes one branch and then the other: the queries it made in the one it left are there when it comes back, up to date, and need not read all elements again
/// </summary>
[TestClass]
public class QueriesOfABranchStay
{
    public QueriesOfABranchStay()
    {
        shop = new(observer);
        for (var i = 0; i < 1_000; ++i)
            shop.Goods.Add(new() { Price = i });
        shop.Last = shop.Goods[^1];
        shops = observer.ObserveReadOnlyList(new ObservableCollection<Shop> { shop });
    }

    readonly CollectionObserver observer = new();
    readonly Shop shop;
    readonly IObservableCollectionQuery<Shop> shops;

    [TestMethod]
    public void WhenTheLambdaComesBack()
    {
        using var shown = shops.ObserveSelect(one => one.IsOpen ? one.All.ObserveWhere(good => good.Price % 2 == 0).ObserveCount().Evaluation.Result : -1);
        for (var i = 0; i < 10; ++i)
        {
            shop.IsOpen = false;
            Assert.AreEqual(-1, shown[0]);
            shop.Goods[1].Price = i % 2 == 0 ? 0 : 1;
            Good.Reads = 0;
            shop.IsOpen = true;
            Assert.AreEqual(i % 2 == 0 ? 501 : 500, shown[0]);
            Assert.IsLessThan(10, Good.Reads);
        }
    }

    /// <summary>
    /// The lambda hears of the price before the query it made does, and takes the other branch until that has heard of it too
    /// </summary>
    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void WhileAQueryHasYetToHear(bool isHeardBefore)
    {
        using var early = isHeardBefore ? shop.All.ObserveMax(good => good.Price) : null;
        using var shown = shops.ObserveSelect(one => one.Last!.Price == one.All.ObserveMax(good => good.Price).Evaluation.Result ? one.All.ObserveWhere(good => good.Price % 2 == 0).ObserveCount().Evaluation.Result : -1);
        for (var i = 0; i < 10; ++i)
        {
            Good.Reads = 0;
            ++shop.Last!.Price;
            Assert.AreEqual(i % 2 == 0 ? 501 : 500, shown[0]);
            Assert.IsLessThan(20, Good.Reads);
        }
    }

    /// <summary>
    /// The method which makes the query is given a condition which another method writes anew each time, also while the query has yet to hear what the lambda has
    /// </summary>
    [TestMethod]
    public void WhenItIsMadeFromACondition()
    {
        using var shown = shops.ObserveSelect(one => (one.Last!.Price > 0 ? one.Limit : 0) + Among(one.All, Cheaper(one.IsOpen ? 10 : 20)).Evaluation.Result);
        Good.Reads = 0;
        shop.Limit = 1;
        ++shop.Last!.Price;
        Assert.AreEqual(11, shown[0]);
        Assert.IsLessThan(10, Good.Reads);
        shop.IsOpen = false;
        Assert.AreEqual(21, shown[0]);
    }

    /// <summary>
    /// What a condition captured may change without a word, by which a new query shows something else
    /// </summary>
    [NotByTheGraph("The graph doesn't read a captured local again which changed without a word")]
    [TestMethod]
    public void UnlessTheConditionMayHaveChanged()
    {
        var most = 10;
        Func<Expression<Func<Good, bool>>> cheaper = () => good => good.Price < most;
        using var shown = shops.ObserveSelect(one => one.Limit + Among(one.All, cheaper()).Evaluation.Result);
        most = 20;
        shop.Limit = 1;
        Assert.AreEqual(21, shown[0]);
    }

    [TestMethod]
    public void WhenItIsOneForAll()
    {
        var goods = shop.All;
        using var shown = shop.All.ObserveSelect(good => good.IsSold ? 0 : shop.IsOpen ? goods.ObserveWhere(other => other.Price < 10).ObserveCount().Evaluation.Result : -1);
        for (var i = 0; i < 4; ++i)
        {
            shop.IsOpen = false;
            Good.Reads = 0;
            shop.IsOpen = true;
            Assert.IsTrue(shown.All(count => count == 10));
            Assert.AreEqual(0, Good.Reads);
        }
    }

    /// <summary>
    /// What it is made from is another once the lambda comes back
    /// </summary>
    [TestMethod]
    public void UnlessTheyAreOverSomethingElse()
    {
        using var shown = shops.ObserveSelect(one => one.IsOpen ? one.All.ObserveCount(good => good.Price < one.Limit).Evaluation.Result : -1);
        shop.Limit = 5;
        Assert.AreEqual(5, shown[0]);
        shop.IsOpen = false;
        shop.All = observer.ObserveReadOnlyList(new ObservableCollection<Good> { new(), new() });
        shop.Limit = 1;
        shop.IsOpen = true;
        Assert.AreEqual(2, shown[0]);
        shop.Limit = 0;
        Assert.AreEqual(0, shown[0]);
    }

    /// <summary>
    /// What the lambda itself makes stays as well, and is disposed of when the element leaves
    /// </summary>
    [TestMethod]
    public void WithWhatTheyRead()
    {
        using (var shown = shops.ObserveSelect(one => one.IsOpen ? CountOver(one.All, Tag.Of(one)).Evaluation.Result : -1))
        using (var direct = shops.ObserveSelect(one => one.IsOpen ? one.All.ObserveCount(good => Tag.Of(one).IsOn(good.Price)).Evaluation.Result : -1))
        using (var invoked = shops.ObserveSelect(ByInvocation(shop => Tag.Of(shop))))
            for (var i = 0; i < 3; ++i)
            {
                Assert.AreEqual(1_000, invoked[0]);
                Assert.AreEqual(1_000, shown[0]);
                Assert.AreEqual(1_000, direct[0]);
                var alive = Tag.Alive;
                shop.IsOpen = false;
                Tag.UsedLate = 0;
                shop.Goods[3].Price = i;
                Assert.AreEqual(0, Tag.UsedLate);
                Assert.AreEqual(alive, Tag.Alive);
                shop.IsOpen = true;
            }
        Assert.AreEqual(0, Tag.Alive);
    }

    /// <summary>
    /// What a query was made from is made anew outside the branch which made the query, or can't be, by which the one before is disposed of
    /// </summary>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void UnlessWhatTheyReadIsReplaced(bool isThrown)
    {
        using var shown = isThrown
            ? shops.ObserveSelect(one => one.IsOpen ? CountOver(one.All, Tag.At(one.Limit)).Evaluation.Result : -1)
            : shops.ObserveSelect(ByInvocationAround(shop => Tag.At(shop.Limit)));
        Assert.AreEqual(1_000, shown[0]);
        if (!isThrown)
            shop.IsOpen = false;
        Tag.UsedLate = 0;
        shop.Limit = isThrown ? -1 : 1;
        shop.Goods[3].Price = 7;
        Assert.AreEqual((isThrown ? 0 : -1, 0), (shown[0], Tag.UsedLate));
        shop.IsOpen = false;
        shop.Goods[3].Price = 8;
        shop.Limit = 2;
        shop.IsOpen = true;
        Assert.AreEqual((1_000, 0), (shown[0], Tag.UsedLate));
    }

    /// <summary>
    /// Nobody listens in a branch which isn't taken, so what changed there meanwhile shows once the lambda comes back
    /// </summary>
    [TestMethod]
    public void UnlessWhatTheyAreMadeFromChangedMeanwhile()
    {
        var numbers = new ObservableCollection<int> { 1 };
        var sums = new Sums();
        using var made = shops.ObserveSelect(one => one.IsOpen ? new Sum(numbers).Value : -1);
        using var got = shops.ObserveSelect(one => one.IsOpen ? sums.Now.Value : -1);
        Assert.AreEqual((1, 0), (made[0], got[0]));
        shop.IsOpen = false;
        numbers.Add(2);
        sums.Raise();
        Assert.AreEqual((-1, -1), (made[0], got[0]));
        shop.IsOpen = true;
        Assert.AreEqual((3, 1), (made[0], got[0]));
    }

    [TestMethod]
    public void UntilTheElementLeaves()
    {
        var held = observer.QueriesHeld;
        var list = new ObservableCollection<Shop> { shop };
        using (var all = observer.ObserveReadOnlyList(list))
        using (var shown = all.ObserveSelect(one => one.IsOpen ? one.All.ObserveCount(good => good.Price < 7).Evaluation.Result : one.All.ObserveSum(good => good.Price).Evaluation.Result))
        {
            shop.IsOpen = false;
            shop.IsOpen = true;
            list.Clear();
            Good.Reads = 0;
            shop.Goods[3].Price = 4;
            Assert.AreEqual(0, Good.Reads);
        }
        Assert.AreEqual(held, observer.QueriesHeld);
    }

    static Expression<Func<Shop, int>> ByInvocation(Expression<Func<Shop, Tag>> tagOf)
    {
        Expression<Func<Shop, Tag, int>> count = (shop, tag) => shop.All.ObserveCount(good => tag.IsOn(good.Price)).Evaluation.Result;
        var one = tagOf.Parameters[0];
        return Expression.Lambda<Func<Shop, int>>(Expression.Condition(Expression.Property(one, nameof(Shop.IsOpen)), Expression.Invoke(count, one, tagOf.Body), Expression.Constant(-1)), one);
    }

    static Expression<Func<Shop, int>> ByInvocationAround(Expression<Func<Shop, Tag>> tagOf)
    {
        Expression<Func<Shop, Tag, int>> count = (shop, tag) => shop.IsOpen ? shop.All.ObserveCount(good => tag.IsOn(good.Price)).Evaluation.Result : -1;
        return Expression.Lambda<Func<Shop, int>>(Expression.Invoke(count, tagOf.Parameters[0], tagOf.Body), tagOf.Parameters);
    }

    [return: DisposeWhenDiscarded]
    static IObservableScalarQuery<int> Among(IObservableCollectionQuery<Good> goods, Expression<Func<Good, bool>> condition) =>
        goods.ObserveCount(condition);

    static Expression<Func<Good, bool>> Cheaper(int most)
    {
        var good = Expression.Parameter(typeof(Good));
        return Expression.Lambda<Func<Good, bool>>(Expression.LessThan(Expression.Property(good, nameof(Good.Price)), Expression.Constant(most)), good);
    }

    [return: DisposeWhenDiscarded]
    static IObservableScalarQuery<int> CountOver(IObservableCollectionQuery<Good> goods, Tag tag) =>
        goods.ObserveCount(good => tag.IsOn(good.Price));

    sealed class Good :
        INotifyPropertyChanged
    {
        [ThreadStatic]
        internal static int Reads;

        public bool IsSold =>
            false;

        public int Price
        {
            get
            {
                ++Reads;
                return field;
            }
            set
            {
                field = value;
                PropertyChanged?.Invoke(this, new(nameof(Price)));
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged;
    }

    sealed class Shop :
        INotifyPropertyChanged
    {
        internal Shop(CollectionObserver observer) =>
            All = observer.ObserveReadOnlyList(Goods);

        public IObservableCollectionQuery<Good> All
        {
            get;
            set
            {
                field = value;
                Tell(nameof(All));
            }
        }

        internal ObservableCollection<Good> Goods { get; } = [];

        public bool IsOpen
        {
            get;
            set
            {
                field = value;
                Tell(nameof(IsOpen));
            }
        } = true;

        public Good? Last { get; set; }

        public int Limit
        {
            get;
            set
            {
                field = value;
                Tell(nameof(Limit));
            }
        }

        void Tell(string name) =>
            PropertyChanged?.Invoke(this, new(name));

        public event PropertyChangedEventHandler? PropertyChanged;
    }

    sealed class Sum(IEnumerable<int> numbers) :
        IDisposable
    {
        public int Value { get; } = numbers.Sum();

        public void Dispose()
        {
        }
    }

    sealed class Sums :
        INotifyPropertyChanged
    {
        int now;

        public Sum Now
        {
            [return: DisposeWhenDiscarded]
            get => new([now]);
        }

        internal void Raise()
        {
            ++now;
            PropertyChanged?.Invoke(this, new(nameof(Now)));
        }

        public event PropertyChangedEventHandler? PropertyChanged;
    }

    sealed class Tag :
        IDisposable
    {
        [ThreadStatic]
        internal static int Alive;

        [ThreadStatic]
        internal static int UsedLate;

        Tag() =>
            ++Alive;

        bool isGone;

        public void Dispose()
        {
            if (isGone)
                return;
            isGone = true;
            --Alive;
        }

        public bool IsOn(int price)
        {
            if (isGone)
                ++UsedLate;
            return price >= 0;
        }

        [return: DisposeWhenDiscarded]
        public static Tag At(int limit) =>
            limit < 0 ? throw new ArgumentOutOfRangeException(nameof(limit)) : new();

        [return: DisposeWhenDiscarded]
        public static Tag Of(Shop shop) =>
            new();
    }
}
