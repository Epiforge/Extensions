namespace Epiforge.Extensions.Expressions.Tests;

[TestClass]
public class ExceptionsStayWithWhoeverThrew
{
#if !RELEASED_EXPRESSIONS
#if NET10_0_OR_GREATER
    static readonly ConcurrentQueue<Exception> unhandled = [];

    [ClassInitialize]
    public static void Initialize(TestContext _) =>
        System.Runtime.ExceptionServices.ExceptionHandling.SetUnhandledExceptionHandler(static ex =>
        {
            unhandled.Enqueue(ex);
            return ex.GetBaseException() is InvalidOperationException { Message: "from a report" } || ex is AggregateException { InnerExceptions: [_, { Message: "from a report" }] };
        });

    /// <summary>
    /// A report which was marked as handled says nothing of what a later handler throws
    /// </summary>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void WhereALaterHandlerOfAReportThrows(bool isOfExpression)
    {
        var runner = new Runner("one", 1);
        var (queries, expressions) = (new CollectionObserver(), new ExpressionObserver());
        queries.UnhandledException += (_, e) => e.Handled = true;
        queries.UnhandledException += (_, _) => throw new InvalidOperationException("from a report");
        expressions.UnhandledException += (_, e) => e.Handled = true;
        expressions.UnhandledException += (_, _) => throw new InvalidOperationException("from a report");
        using var query = queries.ObserveReadOnlyList<Runner>([runner]).ObserveSelect(one => one.Minutes);
        using var expression = expressions.Observe(one => one.Minutes, runner);
        unhandled.Clear();
        if (isOfExpression)
            expression.PropertyChanged += (_, _) => throw new InvalidOperationException("first");
        else
            query.CollectionChanged += (_, _) => throw new InvalidOperationException("first");
        runner.Minutes = 2;
        Assert.IsTrue(SpinWait.SpinUntil(() => !unhandled.IsEmpty, 10_000));
    }
#endif

    [TestMethod]
    public void WhereAHandlerThrows()
    {
        var race = new Race(50, 70, 40);
        var second = 0;
        race.Fast.CollectionChanged += (_, _) => throw new InvalidOperationException("no");
        race.Fast.CollectionChanged += (_, _) => ++second;
        race.Fast.PropertyChanged += (_, _) => throw new InvalidOperationException("never");
        race.Fast.Disposing += (_, _) => throw new InvalidOperationException("not even now");
        race.Runners[1].Minutes = 55;
        race.Runners.Add(new("late", 45));
        Assert.AreEqual(2, second);
        race.Fast.Dispose();
        Assert.AreEqual("never, never, no, never, never, no, not even now", string.Join(", ", race.Reports.Select(report => report.Message)));
        race.Reports.Clear();
        race.AssertIsRight();
    }

    [TestMethod]
    public void WhereAnElementRefusesToBeHeard()
    {
        var reports = 0;
        var elements = new ObservableCollection<object> { "one", new Stubborn(), "three" };
        var observer = new CollectionObserver();
        observer.UnhandledException += (_, e) =>
        {
            ++reports;
            e.Handled = true;
        };
        var strings = observer.ObserveReadOnlyList(elements).ObserveWhere(element => element is string);
        elements.Add("four");
        Assert.AreEqual("one, three, four", string.Join(", ", strings));
        strings.Dispose();
        Assert.AreEqual(2, reports);
    }
#endif

    [TestMethod]
    public void WhereAGetterThrows()
    {
        var race = new Race(50, 70, 40);
        var first = race.Runners[0];
        first.Asked = () => throw new InvalidOperationException("no");
        first.Minutes = 45;
        Assert.AreEqual("runner 2 40", string.Join(", ", race.Fast));
        Assert.AreEqual("runner 2 40", string.Join(", ", race.Ranked));
        Assert.AreEqual("no", race.Fast.OperationFault!.GetBaseException().Message);
        Assert.AreEqual("no", race.Ranked.OperationFault!.GetBaseException().Message);
        first.Asked = null;
        first.Minutes = 48;
        Assert.IsNull(race.Fast.OperationFault);
        Assert.IsNull(race.Ranked.OperationFault);
        race.AssertIsRight();
    }

    [TestMethod]
    public void WhereAnElementWhichIsThereTwiceThrows()
    {
        var twice = new Runner("twice", 50);
        var runners = new ObservableCollection<Runner> { twice, new("once", 40), twice };
        var fast = Race.Observe(runners).ObserveWhere(runner => runner.Minutes < 60);
        twice.Asked = () => throw new InvalidOperationException("no");
        twice.Minutes = 45;
        Assert.AreEqual(2, ((AggregateException)fast.OperationFault!).InnerExceptions.Count);
        runners.RemoveAt(2);
        Assert.IsNotNull(fast.OperationFault);
        Assert.IsNotInstanceOfType<AggregateException>(fast.OperationFault);
        runners.RemoveAt(0);
        Assert.IsNull(fast.OperationFault);
    }

    [TestMethod]
    public void WhereKeysCannotBeCompared()
    {
        var keys = new ObservableRangeCollection<IComparable> { 5, 3 };
        var ordered = Race.Observe(keys).ObserveOrderBy(key => key);
        var follower = new Follower<IComparable>(ordered);
        keys.Insert(1, "four");
        keys.Add(4);
        Assert.IsNotNull(ordered.OperationFault);
        Assert.AreEqual("3, 4, 5", string.Join(", ", ordered.OfType<int>()));
        CollectionAssert.AreEqual(ordered.ToList(), follower.Copy);
        keys.RemoveAt(1);
        Assert.IsNull(ordered.OperationFault);
        Assert.AreEqual("3, 4, 5", string.Join(", ", ordered));
        keys.Reset(["four", 5, 3]);
        Assert.AreEqual("four", string.Join(", ", ordered));
        keys.RemoveAt(0);
        Assert.AreEqual("3, 5", string.Join(", ", ordered));
        Assert.IsNull(ordered.OperationFault);
        var runners = new ObservableCollection<Runner> { new("a", 60), new("b", 5), new("c", 3) };
        var mixed = Race.Observe(runners).ObserveOrderBy(runner => runner.Minutes > 50 ? (IComparable)"slow" : runner.Minutes);
        Assert.AreEqual("a 60", string.Join(", ", mixed));
        runners[0].Minutes = 4;
        Assert.AreEqual("c 3, a 4, b 5", string.Join(", ", mixed));
        var others = new ObservableCollection<Runner> { new("a", 60), new("b", 5), new("c", 3) };
        mixed = Race.Observe(others).ObserveOrderBy(runner => runner.Minutes > 50 ? (IComparable)(60 / (runner.Minutes - 60 + runner.Name!.Length)).ToString() : runner.Minutes);
        Assert.AreEqual("a 60", string.Join(", ", mixed));
        others[0].Minutes = 59;
        Assert.AreEqual("c 3, b 5", string.Join(", ", mixed));
        CollectionAssert.AreEqual(ordered.ToList(), follower.Copy);
    }

    [TestMethod]
    public void WhereAKeyThrowsForAWhile()
    {
        var race = new Race(50, 30, 40, 20);
        var ranked = race.All.ObserveOrderBy(runner => runner.Minutes);
        var follower = new Follower<Runner>(ranked);
        var first = race.Runners[0];
        first.Asked = () => throw new InvalidOperationException("no");
        first.Minutes = 10;
        Assert.AreEqual("runner 3 20, runner 1 30, runner 2 40", string.Join(", ", ranked));
        race.Runners[1].Minutes = 99;
        first.Asked = null;
        first.Minutes = 25;
        Assert.AreEqual("runner 3 20, runner 0 25, runner 2 40, runner 1 99", string.Join(", ", ranked));
        CollectionAssert.AreEqual(ranked.ToList(), follower.Copy);
        Assert.IsNull(ranked.OperationFault);
    }

    [TestMethod]
    public void WhereAListCannotBeReadYet()
    {
        var list = new Shy { IsShut = true };
        Assert.ThrowsExactly<InvalidOperationException>(() => Race.Observe(list));
        Assert.AreEqual(0, list.Handlers);
        list.IsShut = false;
        using (var query = Race.Observe(list))
            Assert.AreEqual(3, query.Count);
        Assert.AreEqual(0, list.Handlers);
    }

    sealed class Shy :
        IReadOnlyList<int>,
        INotifyCollectionChanged
    {
        NotifyCollectionChangedEventHandler? handlers;

        public event NotifyCollectionChangedEventHandler? CollectionChanged
        {
            add => handlers += value;
            remove => handlers -= value;
        }

        public int Count =>
            3;

        public int Handlers =>
            handlers?.GetInvocationList().Length ?? 0;

        public bool IsShut { get; set; }

        public int this[int index] =>
            index;

        public IEnumerator<int> GetEnumerator() =>
            IsShut ? throw new InvalidOperationException("no") : Enumerable.Range(0, Count).GetEnumerator();

        IEnumerator IEnumerable.GetEnumerator() =>
            GetEnumerator();
    }

#if !RELEASED_EXPRESSIONS
    sealed class Stubborn :
        INotifyPropertyChanged
    {
        public event PropertyChangedEventHandler? PropertyChanged
        {
            add => throw new InvalidOperationException("no");
            remove => throw new InvalidOperationException("no");
        }
    }
#endif
}
